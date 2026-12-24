using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

public partial class Main
{
    private const int ChoiHungDriveIndex=16;
    private const string ChoiHungDriveName="Hammer Hill → Choi Hung";
    private const int DiamondHillInterchangeDriveIndex=18,PrinceEdwardRoadEastDriveIndex=19;
    private const string DiamondHillInterchangeDriveName="Diamond Hill Station interchange";
    private const string PrinceEdwardRoadEastDriveName="Prince Edward Road East → Choi Hung";
    private const string WongTaiSinReliefPath="res://Data/wong-tai-sin-relief.json";
    private bool _fullWongTaiSinDistrict;
    public bool HasChoiHungDrive=>HasHarbourDrive(ChoiHungDriveIndex);
    public Vector3 ChoiHungDriveEnd=>_harbourRoutes[ChoiHungDriveIndex].Points[^1];
    public bool HasWongTaiSinConnections {get;private set;}
    public bool HasDiamondHillInterchangeDrive=>HasHarbourDrive(DiamondHillInterchangeDriveIndex);
    public bool HasPrinceEdwardRoadEastDrive=>HasHarbourDrive(PrinceEdwardRoadEastDriveIndex);
    private static bool HasWongTaiSinRelief=>FileAccess.FileExists(WongTaiSinReliefPath);

    private static List<Vector3> DiamondHillInterchangeTestPath(List<Vector3> points)
    {
        var source=new RoutePath();
        foreach(var point in points)source.Add(point,0,"");
        var samples=new List<Vector3>();
        for(float metre=0;metre<source.Length;metre++)samples.Add(source.At(metre));
        samples.Add(source.At(source.Length));

        var guidance=new List<Vector3>(samples.Count);
        for(int i=0;i<samples.Count;i++)
        {
            var tangent=(samples[Math.Min(i+1,samples.Count-1)]-samples[Math.Max(i-1,0)]).Normalized();
            // Use the outside of both one-way lanes through the covered bus turn.
            float station=source.Length-i;
            float outward=Mathf.Clamp(Mathf.Min(Mathf.InverseLerp(130.82f,182.68f,station),
                Mathf.InverseLerp(269.31f,222.07f,station)),0,1);
            guidance.Add(samples[i]+tangent.Cross(Vector3.Up)*Mathf.Lerp(-1.8f,-4f,outward));
        }
        return guidance;
    }

    private static void RequireWongTaiSinRelief()
    {
        if(!HasWongTaiSinRelief)
            throw new Exception($"Full Wong Tai Sin district requires {WongTaiSinReliefPath}. Run Tools/import_wong_tai_sin_relief.py before exporting the harbour model.");
    }

    private int CheckChoiHungDistrictDrive()
    {
        void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        Check(HasChoiHungDrive,"The district needs a Choi Hung to Hammer Hill drive");
        var start=_harbourRoutes[ChoiHungDriveIndex].Points[0];
        int selected=RouteIndex;
        using var shortcut=new InputEventKey {Keycode=Key.I,PhysicalKeycode=Key.X,Pressed=true};
        ShowFreeDriveCard();_UnhandledInput(shortcut);
        Check(!Menu && HarbourDrive && Bus.Position.DistanceTo(start)<3 && !Hud.MapShowsService,
            "Physical X must start Choi Hung from the free drive card");
        using var tab=new InputEventKey {Keycode=Key.Tab,PhysicalKeycode=Key.Tab,Pressed=true};
        _UnhandledInput(tab);
        Check(Menu && RouteIndex==selected && Hud.MapShowsService,"Tab from Choi Hung must return to the selected service");
        BeginRoute(selected);_UnhandledInput(shortcut);
        Check(HarbourDrive && Bus.Position.DistanceTo(start)<3 && _frontBlind!.Text=="NOT IN SERVICE",
            "Physical X must start Choi Hung while stopped");
        BeginRoute(selected);
        int support=CheckSourceDriveLanes(ChoiHungDriveIndex);
        GD.Print($"ANTILA_CHOI_HUNG_READY_OK: physical X from the free drive card and stopped driving; {_harbourRouteSources[ChoiHungDriveIndex].Length} signed sections; {support} lane-support probes");
        return ChoiHungDriveIndex;
    }

    private void CheckWongTaiSinConnectionDrives()
    {
        if(!HasWongTaiSinConnections && _harbourRoutes.Count<=DiamondHillInterchangeDriveIndex)return;
        if(!HasDiamondHillInterchangeDrive || !HasPrinceEdwardRoadEastDrive)
            throw new Exception("Wong Tai Sin connections require the Diamond Hill interchange and Prince Edward Road East drives");

        int selected=RouteIndex;
        foreach(var (index,key) in new[]{(DiamondHillInterchangeDriveIndex,Key.Key4),(PrinceEdwardRoadEastDriveIndex,Key.Key5)})
        {
            var (name,points)=_harbourRoutes[index];
            int support=CheckSourceDriveLanes(index);
            using var shortcut=new InputEventKey {Keycode=Key.Key1,PhysicalKeycode=key,Pressed=true};
            using var tab=new InputEventKey {Keycode=Key.Tab,PhysicalKeycode=Key.Tab,Pressed=true};
            bool Started()=>!Menu && HarbourDrive && CabView && Bus.Position.DistanceTo(points[0])<3 &&
                _frontBlind!.Text=="NOT IN SERVICE" && !Hud.MapShowsService;

            using var freeDrive=new InputEventKey {Keycode=Key.Space,PhysicalKeycode=Key.Space,Pressed=true};
            ShowRouteSelect();_UnhandledInput(freeDrive);_UnhandledInput(shortcut);
            if(!Started())throw new Exception($"Physical {key} must start {name} from the free drive screen");
            _UnhandledInput(tab);
            if(!Menu || RouteIndex!=selected || !Hud.MapShowsService)
                throw new Exception($"Tab from {name} must return to the selected service");
            BeginRoute(selected);_UnhandledInput(shortcut);
            if(!Started())throw new Exception($"Physical {key} must start {name} while stopped");
            BeginRoute(selected);
            GD.Print($"ANTILA_WONG_TAI_SIN_CONNECTION_READY_OK: {name}; physical {key} from the free drive screen and stopped driving; {_harbourRouteSources[index].Length} signed sections; {support} lane-support probes");
        }
    }

    private async Task CheckDiamondHillInterchangePodium()
    {
        // TD_104067 runs below the surveyed Plaza Hollywood outline.
        var at=new Vector3(3077.0058f,0,-5104.4257f);
        bool previous=_buildingStreamingCheck;_buildingStreamingCheck=true;
        try
        {
            if(PrepareBuildingProbe(at))await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
            var space=GetWorld3D().DirectSpaceState;
            using var floorRay=PhysicsRayQueryParameters3D.Create(at+Vector3.Up,at+Vector3.Down,1);
            using var soffitRay=PhysicsRayQueryParameters3D.Create(at+Vector3.Up*4.25f,at+Vector3.Up*9,1);
            using var roofRay=PhysicsRayQueryParameters3D.Create(at+Vector3.Up*42,at+Vector3.Up*24,1);
            using var floor=space.IntersectRay(floorRay);
            using var soffit=space.IntersectRay(soffitRay);
            using var roof=space.IntersectRay(roofRay);
            bool MeetsHeight(Godot.Collections.Dictionary hit,float height,string mesh)=>hit.Count>0 &&
                Mathf.Abs(hit["position"].AsVector3().Y-height)<.1f &&
                (hit["collider"].AsGodotObject() as Node)?.GetParent()?.Name==mesh;
            if(!MeetsHeight(floor,0,"HarbourGround") || !MeetsHeight(soffit,5.8f,"Collision_23_-40") ||
                !MeetsHeight(roof,31.8f,"Collision_23_-40"))
                throw new Exception("Diamond Hill interchange needs street-level ground, 5.8 m headroom and the retained Plaza Hollywood roof");

            using var shape=new BoxShape3D {Size=new(1,4.2f,1)};
            using var opening=new PhysicsShapeQueryParameters3D {Shape=shape,CollisionMask=1};
            foreach(var portal in new[]{new Vector3(2990.9572f,2.12f,-5160.1261f),new Vector3(2995.6874f,2.12f,-5167.6293f)})
            {
                opening.Transform=new Transform3D(Basis.Identity,portal);
                if(space.IntersectShape(opening,1).Count!=0)
                    throw new Exception($"Diamond Hill interchange portal blocks the bus at {portal}");
            }
        }
        finally{PrepareWorldAt(Bus.Position);_buildingStreamingCheck=previous;}
        GD.Print("ANTILA_DIAMOND_HILL_INTERCHANGE_PODIUM_OK: two open portals, supported ground, 5.8 m soffit and 31.8 m retained roof");
    }

    private void CheckWongTaiSinNorthBackdrop()
    {
        var backdrop=_harbour.FindChild("WongTaiSinNorthBackdrop",true,false) as MeshInstance3D;
        if(backdrop?.Mesh==null || !backdrop.IsVisibleInTree() || (backdrop.Layers&Camera.CullMask)==0)
            throw new Exception("Wong Tai Sin requires the visible surveyed northern backdrop");
        var start=new Vector3(3900,1,-7150);var end=new Vector3(3900,-1,-7150);
        var faces=backdrop.Mesh.GetFaces();
        var localStart=backdrop.ToLocal(start);var localEnd=backdrop.ToLocal(end);
        if(!Enumerable.Range(0,faces.Length/3).Any(i=>Geometry3D.SegmentIntersectsTriangle(localStart,localEnd,
            faces[3*i],faces[3*i+1],faces[3*i+2]).VariantType!=Variant.Type.Nil))
            throw new Exception("Surveyed Wong Tai Sin backdrop does not cover the reviewed northern viewpoint");
        // The district ground is the playable surface above it now.
        if(faces.Select(backdrop.ToGlobal).Any(v=>!DistrictGroundAt(new(v.X,v.Z)) || ShaTinGroundHeight(new(v.X,v.Z))<=v.Y))
            throw new Exception("The Wong Tai Sin northern backdrop must stay below the district ground");
        CheckDistrictGroundContinues(new(3900,-7150));
        GD.Print("ANTILA_WONG_TAI_SIN_BACKDROP_OK: visible northern mesh coverage, wholly below the district ground");
    }

    private void CheckWongTaiSinTerrain()
    {
        using var survey=new RoadSurvey(this);
        RequireWongTaiSinRelief();
        var space=GetWorld3D().DirectSpaceState;
        foreach(var id in new[]{"TD_103871","TD_103672"})
            if(!_harbourRoadIndex.ContainsKey(id))
                throw new Exception($"Hammer Hill grade check requires district road {id}");
        using(var mask=HarbourSurveyImage())
        {
            foreach(var at in new[]{new Vector3(3353.723f,0,-4768.874f),new Vector3(3364.130f,0,-4762.624f)})
            {
                using var upper=PhysicsRayQueryParameters3D.Create(at+Vector3.Up*9,at+Vector3.Up*5,1);
                using var lower=PhysicsRayQueryParameters3D.Create(at+Vector3.Up*.3f,at+Vector3.Down*.3f,1);
                var deck=space.IntersectRay(upper);var ground=space.IntersectRay(lower);
                if(deck.Count==0 || Mathf.Abs(deck["position"].AsVector3().Y-7)>.15f ||
                   ground.Count==0 || Mathf.Abs(ground["position"].AsVector3().Y)>.05f ||
                   SampleHarbourSurface(mask,HarbourBounds,at).R<.9f)
                    throw new Exception($"Hammer Hill lacks separate raised and surface carriageways at {at}");
            }
            GD.Print("ANTILA_HAMMER_HILL_GRADE_OK: both raised crossings retain paved lower carriageways");
        }
        var hillsideProbe=new Vector3(4026.6667f,0,-6410.6667f);
        using var hillsideRay=PhysicsRayQueryParameters3D.Create(hillsideProbe+Vector3.Up*155,hillsideProbe+Vector3.Up*60,1);
        using var belowHillside=PhysicsRayQueryParameters3D.Create(hillsideProbe+Vector3.Up*2,hillsideProbe+Vector3.Down*2,1);
        var hillside=space.IntersectRay(hillsideRay);
        if(hillside.Count==0 || Mathf.Abs(hillside["position"].AsVector3().Y-121.1651f)>.15f ||
           (hillside["collider"].AsGodotObject() as Node)?.GetParent()?.Name!="HarbourGround" ||
           space.IntersectRay(belowHillside).Count!=0)
            throw new Exception("Tsz Wan Shan requires raised hillside collision and no hidden flat floor");
        // The district hill now covers the raised patch and the old seam.
        foreach(var p in new[]{new Vector2(hillsideProbe.X,hillsideProbe.Z),new Vector2(3769.1706f,-6712.8057f)})
            CheckDistrictGroundContinues(p);
        foreach(var p in new[]{new Vector3(3769.1706f,0,-6712.8057f),new Vector3(3769.1442f,0,-6712.8358f),
            new Vector3(3350.1595f,0,-5949.979f)})
        {
            using var ray=PhysicsRayQueryParameters3D.Create(p+Vector3.Up*.15f,p+Vector3.Down*.15f,1);
            var hit=space.IntersectRay(ray);
            if(hit.Count==0 || Mathf.Abs(hit["position"].AsVector3().Y)>.025f)
                throw new Exception($"Tsz Wan Shan needs continuous ground at {p}");
        }
        GD.Print($"ANTILA_TSZ_WAN_SHAN_RELIEF_OK: hillside collision at {hillside["position"].AsVector3().Y:0.00} m, with supported seam and nearby road");
        if(HasWongTaiSinConnections)CheckWongTaiSinNorthBackdrop();
    }

    private async Task CheckWongTaiSinDistrictScenery()
    {
        CheckWongTaiSinTerrain();
        if(FileAccess.FileExists("res://Data/ma-chai-hang-building-source.geojson"))
        {
            var at=new Vector3(1613.7103f,0,-5529.2389f);
            bool previous=_buildingStreamingCheck;_buildingStreamingCheck=true;
            try
            {
                if(PrepareBuildingProbe(at))await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
                using var ray=PhysicsRayQueryParameters3D.Create(at+Vector3.Up*16,at+Vector3.Up*5,1);
                var roof=GetWorld3D().DirectSpaceState.IntersectRay(ray);
                if(roof.Count==0 || Mathf.Abs(roof["position"].AsVector3().Y-10)>.1f)
                    throw new Exception("Ma Chai Hang expanded surveyed footprint lacks its roof collider");
            }
            finally{PrepareWorldAt(Bus.Position);_buildingStreamingCheck=previous;}
            GD.Print("ANTILA_MA_CHAI_HANG_ROOF_OK: 10 m roof collider on the expanded footprint");
        }
        CheckWongTaiSinConnectionDrives();
        if(HasWongTaiSinConnections)await CheckDiamondHillInterchangePodium();
    }

    public void CheckWongTaiSinReady()
    {
        void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        Check(HarbourRoads.Count>=7275,"Harbour road inventory lost established sections");
        Check(_harbourRoutes.Count>13 && _harbourRouteSources.Count==_harbourRoutes.Count,"Wong Tai Sin drive and source itinerary missing");
        Check(HarbourBounds.Position==new Vector2(-13880,-11280) && HarbourBounds.End.X>=3230 && HarbourBounds.End.Y==2150,"Wong Tai Sin must remain inside the harbour map and mask bounds");
        Check(KowloonEastLand.Min(p=>p.Y)<=-6399,"Wong Tai Sin northern land extension missing");

        var route=_harbourRoutes[13].Points;var ids=_harbourRouteSources[13];
        float routeLength=0;for(int i=1;i<route.Count;i++)routeLength+=route[i-1].DistanceTo(route[i]);
        Check(_harbourRoutes[13].Name=="Wong Tai Sin → Kowloon City" && route.Count==550 && ids.Length==39 && Mathf.Abs(routeLength-2122.1432f)<.1f,
            $"Wong Tai Sin route definition changed: {route.Count} points, {ids.Length} source sections, {routeLength:0.000} m");
        Check(route[^1].DistanceTo(_harbourRoutes[12].Points[0])<.12f,"Wong Tai Sin route must join the Kowloon City endpoint");
        var expected=new System.Collections.Generic.List<Vector3>();
        for(int member=0;member<ids.Length;member++)
        {
            var id=ids[member];Check(_harbourRoadIndex.TryGetValue(id.TrimStart('-'),out int roadIndex),"Wong Tai Sin source road missing: "+id);
            var points=HarbourRoads[roadIndex].Points;
            expected.AddRange((id.StartsWith('-')?points.AsEnumerable().Reverse():points).Skip(member==0?0:1));
        }
        Check(expected.Count==route.Count && expected.Select((p,i)=>p.DistanceTo(route[i])<.02f).All(ok=>ok),"Wong Tai Sin route must follow its signed source roads in order");
        var terminalId=ids[0];var terminal=HarbourRoads[_harbourRoadIndex[terminalId.TrimStart('-')]];
        Check(terminal.Name.Contains("WONG TAI SIN",StringComparison.OrdinalIgnoreCase),"Wong Tai Sin route must start on Wong Tai Sin Road");

        int lots=_lots.Count(l=>l.Center.X>550 && l.Center.X<3150 && l.Center.Z<=-4864);
        Check(lots==(HasDiamondHillDrive?1528:HasKaiTakDrive?1503:1509),$"Wong Tai Sin north-of-4,864 m building-center count changed: {lots} buildings");
        Check(_harbourDistrictTrees[10]>0 && _harbourDistrictLamps[10]>0 && _harbourDistrictPeople[10]>0,
            $"Wong Tai Sin clearance-safe street detail missing: {_harbourDistrictTrees[10]} trees, {_harbourDistrictLamps[10]} lamps, {_harbourDistrictPeople[10]} passengers");
        Check(_islandDetails.Count(d=>d.Position.X>550 && d.Position.X<3150 && d.Position.Z<=-4864)>0,"Wong Tai Sin roadside scenery missing");
        var buildingChunks=_buildingChunks.Where(c=>c.Source=="wong-tai-sin-buildings").ToArray();
        Check(buildingChunks.Length==202 && buildingChunks.All(c=>GodotObject.IsInstanceValid(c.Proxy) && c.Proxy.Visible==(c.Instance==null)) &&
            buildingChunks.Select(c=>c.Proxy.GetInstanceId()).Distinct().Count()==buildingChunks.Length,
            "Wong Tai Sin building manifest chunks need matching visible proxies");
        foreach(var chunk in _buildingChunks.Where(c=>c.Instance!=null))
        {
            var parts=chunk.Instance!.FindChildren("*","MeshInstance3D",true,false).Cast<MeshInstance3D>().ToArray();
            var visual=parts.Count(m=>m.Name.ToString().StartsWith("District"));
            var collision=parts.Where(m=>m.Name.ToString().StartsWith("Collision")).ToArray();
            Check(visual>0 && visual==collision.Length && collision.All(m=>!m.Visible && m.Mesh==null &&
                m.FindChildren("*","CollisionShape3D",true,false).Count==1),
                $"Resident building visual and collision inventory differs for {chunk.Id}");
        }

        using var survey=new RoadSurvey(this);
        if(!HasDiamondHillDrive)
        {
            var north=KowloonEastLand.Min(p=>p.Y);
            var edge=Enumerable.Range(0,KowloonEastLand.Length)
                .Select(i=>(A:KowloonEastLand[i],B:KowloonEastLand[(i+1)%KowloonEastLand.Length]))
                .Where(s=>Mathf.Abs(s.A.Y-north)<.1f && Mathf.Abs(s.B.Y-north)<.1f)
                .OrderByDescending(s=>s.A.DistanceTo(s.B)).FirstOrDefault();
            Check(edge.A.DistanceTo(edge.B)>20,"Wong Tai Sin northern closure edge missing");
            var boundary=(edge.A+edge.B)/2;
            using var wall=PhysicsRayQueryParameters3D.Create(new(boundary.X,2,boundary.Y),new(boundary.X,-1,boundary.Y),1);
            var hit=GetWorld3D().DirectSpaceState.IntersectRay(wall);
            Check(hit.Count>0 && hit["position"].AsVector3().Y>.9f &&
                (hit["collider"].AsGodotObject() as Node)?.GetParent().Name=="KowloonBoundary",
                "Wong Tai Sin northern map cut must have boundary collision");
        }

        using var mask=HarbourSurveyImage();
        var routeLaneData=RouteLaneData(13);
        int support=0;
        for(int i=0;i<route.Count-1;i+=12)
        {
            var forward=(route[i+1]-route[i]).Normalized();var centre=Carriageway(route[i]);
            Check(centre!=null,$"Wong Tai Sin source centerline leaves its carriageway at {route[i]}");
            var raised=centre.GetValueOrDefault().Raised;var width=routeLaneData.TryGetValue(route[i],out var laneData)?laneData.Width:centre.GetValueOrDefault().Width;
            var lane=route[i]-forward.Cross(Vector3.Up)*BusLaneCenterOffset(width,raised);
            Check(Carriageway(lane)!=null,$"Wong Tai Sin lane leaves its source road at {lane}");
            if(!raised)
            {
                var uv=(new Vector2(lane.X,lane.Z)-HarbourBounds.Position)/HarbourBounds.Size;
                int x=Math.Clamp((int)(uv.X*mask.GetWidth()),0,mask.GetWidth()-1),y=Math.Clamp((int)(uv.Y*mask.GetHeight()),0,mask.GetHeight()-1);
                Check(mask.GetPixel(x,y).R>.95f,$"Wong Tai Sin asphalt missing at {lane}");
            }
            using var ground=PhysicsRayQueryParameters3D.Create(lane+Vector3.Up*2,lane-Vector3.Up,1);
            Check(GetWorld3D().DirectSpaceState.IntersectRay(ground).Count>0,$"Wong Tai Sin lane lacks ground support at {lane}");support++;
        }
        _kerbGrid=null;
        GD.Print($"ANTILA_WONG_TAI_SIN_READY_OK: {route.Count} directed route points, {lots} northern buildings and {support} asphalt / road / ground probes");
    }

    private async Task CheckWongTaiSin()
    {
        CheckWongTaiSinReady();
        void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        var initial=Bus.Position;
        foreach(int state in new[]{0,1,2})
        {
            MapOpen=state==0;Paused=state==1;Complete=state==2;
            _UnhandledInput(new InputEventKey {PhysicalKeycode=Key.Y,Pressed=true});
            Check(!HarbourDrive && Bus.Position==initial,"Y shortcut must respect map, pause and completed-service guards");
        }
        MapOpen=Paused=Complete=false;
        Bus.AutomaticTest=true;Bus.TestThrottle=1;
        for(int i=0;i<45;i++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
        Check(Bus.Kmh>.5f,"Wong Tai Sin moving-shortcut check must move the bus");
        var moving=Bus.Position;_UnhandledInput(new InputEventKey {PhysicalKeycode=Key.Y,Pressed=true});
        Check(!HarbourDrive && Bus.Position==moving,"Y shortcut must not teleport a moving bus");
        Bus.TestThrottle=0;Bus.AutomaticTest=false;Bus.ResetAt(Map.At(22,-7.3f),Map.Heading(22));
        _UnhandledInput(new InputEventKey {PhysicalKeycode=Key.Y,Pressed=true});
        Check(HarbourDrive && CabView && Bus.Position.DistanceTo(_harbourRoutes[13].Points[0])<3 &&
            _frontBlind!.Text=="NOT IN SERVICE" && !Hud.MapShowsService,"Y shortcut must start the unscored Wong Tai Sin drive");
        HarbourDrive=false;SetCab(false);SetBlinds();Bus.ResetAt(Map.At(22,-7.3f),Map.Heading(22));
        GD.Print("ANTILA_WONG_TAI_SIN_GUARDS_OK: Y shortcut blocked by map, pause, completion and motion; P remains separate");
    }
}
