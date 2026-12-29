using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

public partial class Main
{
    private string[][]? WaterfrontConnections=>ShamShuiPoWaterfrontArea.Connections;
    private bool HasShamShuiPoWaterfrontStreets=>WaterfrontConnections!=null;
    private string[]? _hingWahLink;
    public bool HasHingWahLinkDrive=>_hingWahLink!=null;
    private bool _hasNativeWaterfrontDirections;
    private string[]? LinCheungWaterfrontPath=>WaterfrontConnections?.FirstOrDefault(path=>
        _hasNativeWaterfrontDirections?path[^1]=="-TD_9619":path[0]=="TD_9619");
    public bool HasLinCheungWaterfrontDrive=>HasStonecuttersDrive && LinCheungWaterfrontPath!=null;
    private const int StonecuttersDriveIndex=17;
    private const int StonecuttersStartSample=2;
    private const int LinCheungStartSample=4;
    private const string StonecuttersApproach="-TD_7415";
    private const string StonecuttersDriveName="Stonecutters Island return loop";
    public bool HasShamShuiPoWaterfront {get;private set;}
    public bool HasStonecuttersDrive=>HasHarbourDrive(StonecuttersDriveIndex);

    private void LoadWaterfrontDirections(JsonElement metadata)
    {
        _hasNativeWaterfrontDirections=metadata.TryGetProperty("waterfront_native_directions",out var native) && native.GetBoolean();
        if(!_hasNativeWaterfrontDirections)return;
        if(!HasStonecuttersDrive || WaterfrontConnections is not {Length:4})
            throw new InvalidOperationException("Native waterfront directions require the reviewed Stonecutters drive and four connections");
        var corrected=metadata.GetProperty("stonecutters_route").EnumerateArray().Select(id=>id.GetString()!).ToArray();
        var original=_harbourRouteSources[StonecuttersDriveIndex];
        if(!corrected.SequenceEqual(original.Reverse().Select(id=>id.StartsWith('-')?id[1..]:"-"+id)))
            throw new InvalidOperationException("The corrected Stonecutters route must reverse the archived itinerary");
        _harbourRoutes[StonecuttersDriveIndex]=(StonecuttersDriveName,SourcePath(corrected));
        _harbourRouteSources[StonecuttersDriveIndex]=corrected;
    }

    private string[] StonecuttersLaunchRoute()=>new[]{StonecuttersApproach}.Concat(_harbourRouteSources[StonecuttersDriveIndex]).ToArray();

    private string[] StonecuttersLaiPoRoute()=>new[]{StonecuttersApproach,"-TD_8040"}.Concat(
        WaterfrontConnections!.Single(path=>path[^1]=="-TD_266883")).ToArray();

    private string[] StonecuttersShipyardRoute()=>WaterfrontConnections!.Single(path=>path[0]=="-TD_7997");

    private List<Vector3> WaterfrontLaunchPath(string[] sections,float metresBeforeJunction=100)
    {
        var approach=SourcePath(sections[0]);
        int start=approach.Count-1;
        for(float remaining=metresBeforeJunction;start>0 && remaining>0;start--)
            remaining-=approach[start].DistanceTo(approach[start-1]);
        return SourcePath(sections).Skip(start).ToList();
    }

    private void StartHingWahLinkDrive()
    {
        if(!CanStartHarbourDrive || _hingWahLink is not {} sections)return;
        var points=WaterfrontLaunchPath(sections,50).ToArray();
        _freeDriveGuide=new("\\","Lai Po Road to Hing Wah Street West",points,Array.Empty<Vector3>(),
            "Lai Po Road approach","Hing Wah Street West eastbound",IsInfill:true);
        EnterHarbourCab(points,0,sections,-1);
        ShowNotice(_freeDriveGuide.Title,"route");
    }

    private void CheckHingWahLinkDrive()
    {
        int selected=RouteIndex;
        using var shortcut=new InputEventKey {PhysicalKeycode=Key.Backslash,Pressed=true};
        using var map=new InputEventKey {PhysicalKeycode=Key.M,Pressed=true};
        using var overview=new InputEventKey {PhysicalKeycode=Key.M,Pressed=true,ShiftPressed=true};
        using var leave=new InputEventKey {PhysicalKeycode=Key.Tab,Pressed=true};
        ShowScreen(AppScreen.FreeDrive);_UnhandledInput(shortcut);
        var guide=ActiveFreeDriveGuide??throw new InvalidOperationException("The Hing Wah link shortcut must open its signed drive");
        var points=WaterfrontLaunchPath(_hingWahLink!,50);
        var forward=(points[1]-points[0]).Normalized();
        var lane=points[0]-forward.Cross(Vector3.Up)*BusLaneCenterOffset(12,false);
        if(Menu || !CabView || CurrentStreet()!="LAI PO ROAD" || Hud.SpeedLimitBadge!=50 ||
            Bus.Position.DistanceTo(lane+Vector3.Up*.1f)>.05f || (-Bus.GlobalBasis.Z).Dot(forward)<.99f ||
            !guide.Outward.SequenceEqual(points) || points[^1].X-points[0].X<250)
            throw new InvalidOperationException("The Hing Wah link must start in the left lane of Lai Po Road and follow the signed eastbound connector");
        _UnhandledInput(map);_UnhandledInput(shortcut);
        if(!MapOpen || Bus.IsPhysicsProcessing() || !ReferenceEquals(guide,ActiveFreeDriveGuide))
            throw new InvalidOperationException("The Hing Wah map must pause and preserve the active drive");
        Hud.CheckFreeDriveGuideMap(guide);
        _UnhandledInput(overview);
        if(!MapOverview || Bus.IsPhysicsProcessing())
            throw new InvalidOperationException("The Hing Wah overview must keep the bus paused");
        _UnhandledInput(map);_UnhandledInput(leave);
        if(!Menu || RouteIndex!=selected || ActiveFreeDriveGuide!=null)
            throw new InvalidOperationException("The Hing Wah drive must return to the selected service");
        BeginRoute(selected);
        GD.Print("ANTILA_HING_WAH_LINK_GUIDE_OK: physical shortcut, signed left lane and paused local map");
    }

    private void StartNativeWaterfrontDrive(bool linCheung)
    {
        if(linCheung)
        {
            if(LinCheungWaterfrontPath is not {} sections)return;
            var points=WaterfrontLaunchPath(sections).ToArray();
            _freeDriveGuide=new("Shift+Z","Lin Cheung Road westbound",points,Array.Empty<Vector3>(),
                "Lin Cheung Road approach","Westbound Lin Cheung Road",IsInfill:true);
            EnterHarbourCab(points,0,sections,-1);
        }
        else
        {
            var main=WaterfrontLaunchPath(StonecuttersLaunchRoute()).ToArray();
            var laiPo=SourcePath(StonecuttersLaiPoRoute()[1..^1]).ToArray();
            // The small connector after TD_7997 is shared with the main drive.
            var shipyard=SourcePath(StonecuttersShipyardRoute()[2..^1]).ToArray();
            var laiPoRoad=HarbourRoads[_harbourRoadIndex["TD_8316"]].Points;
            _freeDriveGuide=new("Z","Stonecutters Island drive",main,laiPo,"Lin Cheung Road start","Lai Po Road finish","Lai Po Road detour",
                IsInfill:true,SecondaryLegend:"Via Lai Po Road",SecondaryLandmark:laiPoRoad[laiPoRoad.Count/2],
                Branch:new("Via the shipyards","Hing Wah shipyard fork",shipyard));
            EnterHarbourCab(main,0,new[]{StonecuttersApproach},-1);
        }
        ShowNotice(_freeDriveGuide.Title,"route");
    }

    private async Task CheckWaterfrontDrives()
    {
        if(!_hasNativeWaterfrontDirections)
        {
            await CheckHarbourDrives(StonecuttersDriveIndex);
            return;
        }
        var main=StonecuttersLaunchRoute();
        var laiPo=StonecuttersLaiPoRoute();
        var shipyard=StonecuttersShipyardRoute();
        var merge=Array.IndexOf(main,shipyard[^1]);
        var branches=new Dictionary<string,(string[] SourceIds,float LaneSide,List<Vector3>? Guide)>
        {
            ["Z via Hing Wah Street West"]=(main,-1,null),
            ["Z via Lai Po Road"]=(laiPo.Concat(main.Skip(Array.IndexOf(main,laiPo[^1])+1)).ToArray(),-1,null),
            ["Z via the shipyards"]=(main.Take(Array.IndexOf(main,shipyard[0])).Concat(shipyard).Concat(main.Skip(merge+1)).ToArray(),-1,null),
            ["Shift+Z westbound Lin Cheung Road"]=(LinCheungWaterfrontPath!,-1,null)
        };
        await CheckHarbourDrives(signedDrives:branches);
    }

    private FreeDriveGuide? BuildWaterfrontGuide()
    {
        if(WaterfrontConnections is not {} connections)return null;
        var laiPo=connections.Single(path=>path[0]=="TD_266883" && path[^1]=="TD_8691");
        var shipyard=connections.Single(path=>path[0]=="TD_8666" && path[^1]=="TD_111688");
        // Each trace starts at its fork. The shipyard branch ends where it joins the Lai Po branch.
        var shipyardSections=shipyard.Skip(1).TakeWhile(id=>!laiPo.Contains(id)).ToArray();
        return new("Z",StonecuttersDriveName,_harbourRoutes[StonecuttersDriveIndex].Points.ToArray(),
            SourcePath(laiPo[1..^1]).ToArray(),"Lai Po Road start","Lin Cheung Road finish","Lai Po / Lin Cheung junction",
            IsInfill:true,SecondaryLegend:"Lai Po Road branch",
            Branch:new("Shipyard approach","Hing Wah shipyard fork",SourcePath(shipyardSections).ToArray()));
    }

    private void CheckShamShuiPoWaterfront()
    {
        using var survey=new RoadSurvey(this);
        void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        Check(HasShamShuiPoWaterfront,"The Sham Shui Po waterfront check requires the surveyed waterfront map");
        var space=GetWorld3D().DirectSpaceState;
        Godot.Collections.Dictionary Ray(Vector3 start,Vector3 end)
        {
            using var ray=PhysicsRayQueryParameters3D.Create(start,end,1);
            return space.IntersectRay(ray);
        }
        static StringName? MeshName(Godot.Collections.Dictionary hit)=>(hit["collider"].AsGodotObject() as Node)?.GetParent()?.Name;
        void CheckGround(Vector3 at)
        {
            using var hit=Ray(at+Vector3.Up,at+Vector3.Down);
            Check(hit.Count>0 && Mathf.Abs(hit["position"].AsVector3().Y)<.03f && MeshName(hit) is { } floor &&
                (floor=="HarbourGround" || floor.ToString().StartsWith("DistrictRoad_",StringComparison.Ordinal)),
                $"Sham Shui Po waterfront needs continuous ground at {at}");
        }
        foreach(var at in new[]{new Vector3(-3150,0,-2800),new Vector3(-3600,0,-3300),new Vector3(-2690,0,-3100)})
            CheckGround(at);
        CheckGround(new(-3579.600f,0,-3545f));
        CheckGround(new(-3294.716f,0,-3744.594f));
        CheckGround(new(-3473.409f,0,-3625.920f));
        foreach(float x in new[]{-3130f,-2905f})
        {
            CheckGround(new(x,0,-3910));CheckGround(new(x,0,-3890));
            using var seam=Ray(new(x,.5f,-3910),new(x,.5f,-3890));
            Check(seam.Count==0,$"The former Lai Chi Kok map cut still blocks the waterfront at x={x}");
        }
        var land=new Vector3(-3955.270f,0,-2369.276f);
        var water=new Vector3(-3945.436f,0,-2371.091f);
        CheckGround(land);
        using(var coast=Ray(land+Vector3.Up*.5f,water+Vector3.Up*.5f))
            Check(coast.Count>0 && MeshName(coast)=="KowloonSeawall" && coast["position"].AsVector3().DistanceTo((land+water)/2+Vector3.Up*.5f)<.6f,
                "The charted Stonecutters seawall must block the real shore");
        var seaProbes=new[]{water,new Vector3(-3041.056f,0,-3292.660f),new Vector3(-4514.346f,0,-4783.724f)};
        CheckVisualWaterCoverage(seaProbes);
        foreach(var at in seaProbes)
        {
            using var sea=Ray(at+Vector3.Up,at+Vector3.Down*3);
            Check(sea.Count==0,$"Surveyed water must have no ground or sea-surface collider at {at}");
        }
        int retainedFixtures=_eastRecreationProps.Select(fixture=>fixture.Site).Concat(_eastFixturesOnNewStreets)
            .Count(id=>id!=KwunTongSittingOutArea && WongTaiSinFollowUpSites.All(site=>site.Id!=id));
        Check(_hasShamShuiPoRecreation && retainedFixtures==4752,
            "The waterfront expansion must retain the 4,752 approved recreation fixtures");
        GD.Print("ANTILA_SHAM_SHUI_PO_WATERFRONT_GROUND_OK: three district land probes, public road apron, two repaired dry pockets, two open former wall crossings, charted seawall, three visible collision-free water probes and 4752 retained recreation fixtures");
        if(HasShamShuiPoWaterfrontStreets)CheckWaterfrontStreetPostings();
    }

    private void CheckVisualWaterCoverage(Vector3[] probes,Vector3[]? inlandProbes=null)
    {
        var water=RequireVisibleHarbourSurface("HarbourWater");
        if(water.MaterialOverride is not ShaderMaterial {Shader:not null})
            throw new Exception("HarbourWater requires its sea shader");
        var faces=WorldSurfaceFaces(water);
        foreach(var at in probes)
            if(!CoversHorizontalSurface(faces,at+Vector3.Down*2))throw new Exception($"No visible HarbourWater coverage at {at}");
        if(inlandProbes!=null)
            foreach(var at in inlandProbes)
                if(CoversHorizontalSurface(faces,at+Vector3.Down*2))throw new Exception($"HarbourWater covers surveyed dry ground at {at}");
    }

    private MeshInstance3D RequireVisibleHarbourSurface(string name)
    {
        var mesh=_harbour.FindChild(name,true,false) as MeshInstance3D;
        if(mesh?.Mesh==null || !mesh.IsVisibleInTree() || (mesh.Layers&Camera.CullMask)==0)
            throw new Exception($"Harbour requires a visible {name} mesh");
        return mesh;
    }

    private static Vector3[] WorldSurfaceFaces(MeshInstance3D surface)
    {
        var transform=surface.GlobalTransform;
        var faces=surface.Mesh.GetFaces();
        for(int i=0;i<faces.Length;i++)faces[i]=transform*faces[i];
        return faces;
    }

    // Inspect the imported render triangles without adding a surface collider.
    private static bool CoversHorizontalSurface(Vector3[] faces,Vector3 at)
    {
        var start=at+Vector3.Up*.1f;var end=at+Vector3.Down*.1f;
        for(int i=0;i<faces.Length;i+=3)
        {
            var a=faces[i];var b=faces[i+1];var c=faces[i+2];
            // Godot uses clockwise front faces for visible surfaces.
            if((b-a).Cross(c-a).Y<0 && Geometry3D.SegmentIntersectsTriangle(start,end,a,b,c).VariantType!=Variant.Type.Nil)
                return true;
        }
        return false;
    }

    private async Task CheckStonecuttersDrive()
    {
        void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        bool IsAlignedWithLeftLane(IReadOnlyList<Vector3> path,string signedId)
        {
            var forward=(path[1]-path[0]).Normalized();
            var road=HarbourRoads[_harbourRoadIndex[signedId.TrimStart('-')]];
            var lane=path[0]-forward.Cross(Vector3.Up)*BusLaneCenterOffset(road.Width,road.Elevated);
            // ResetAt lifts the chassis 10 cm before its first physics frame.
            var offset=Bus.GlobalPosition-lane;
            return new Vector2(offset.X,offset.Z).Length()<.1f && Mathf.Abs(offset.Y)<.15f &&
                (-Bus.GlobalBasis.Z).Dot(forward)>.99f;
        }
        Check(HasStonecuttersDrive,"The Sham Shui Po waterfront requires the Stonecutters Island return loop");
        var drive=_harbourRoutes[StonecuttersDriveIndex];
        var sections=_harbourRouteSources[StonecuttersDriveIndex];
        var laiPoEnd=new Vector3(-3303.8830f,0,-4149.3852f);
        var linCheungEnd=new Vector3(-2402.7942f,0,-3776.3562f);
        Check(sections.Length==31 && sections[0]==(_hasNativeWaterfrontDirections?"-TD_8627":"TD_8667") &&
            sections[^1]==(_hasNativeWaterfrontDirections?"-TD_8667":"TD_8627") &&
            drive.Points[0].DistanceTo(_hasNativeWaterfrontDirections?linCheungEnd:laiPoEnd)<.05f &&
            drive.Points[^1].DistanceTo(_hasNativeWaterfrontDirections?laiPoEnd:linCheungEnd)<.05f &&
            drive.Points.All(p=>Mathf.Abs(p.Y)<.05f),"The Stonecutters route must use its 31 at-grade sections in signed order");
        var main=_hasNativeWaterfrontDirections?WaterfrontLaunchPath(StonecuttersLaunchRoute()):drive.Points;
        var start=main[_hasNativeWaterfrontDirections?0:StonecuttersStartSample];
        int selected=RouteIndex;
        using var shortcut=new InputEventKey {Keycode=Key.I,PhysicalKeycode=Key.Z,Pressed=true};
        using var linCheung=new InputEventKey {Keycode=Key.I,PhysicalKeycode=Key.Z,Pressed=true,ShiftPressed=true};
        using var tab=new InputEventKey {Keycode=Key.Tab,PhysicalKeycode=Key.Tab,Pressed=true};

        ShowScreen(AppScreen.FreeDrive);_UnhandledInput(shortcut);
        Check(!Menu && HarbourDrive && CabView && Bus.Position.DistanceTo(start)<3 && !Hud.MapShowsService,
            "Physical Z must start Stonecutters from the free drive screen");
        Check(CurrentStreet()==(_hasNativeWaterfrontDirections?"LIN CHEUNG ROAD":"LAI PO ROAD"),
            "The Stonecutters cab must start on its signed approach");
        if(HasShamShuiPoWaterfrontStreets)
        {
            var guide=ActiveFreeDriveGuide??throw new Exception("The waterfront extension needs a local guide");
            var shipyard=guide.Branch??throw new Exception("The waterfront guide must include the shipyard fork");
            var laiPoPath=_hasNativeWaterfrontDirections?StonecuttersLaiPoRoute()[1..^1]:
                new[]{"TD_9648","TD_9616","TD_7404","TD_111688","TD_8330","TD_7988","TD_112051","TD_9631","TD_8316"};
            var shipyardPath=_hasNativeWaterfrontDirections?StonecuttersShipyardRoute()[2..^1]:
                new[]{"TD_7403","TD_9622","TD_8022","TD_9321"};
            Check(guide.Outward.SequenceEqual(main) && guide.Return.SequenceEqual(SourcePath(laiPoPath)) &&
                shipyard.Points.SequenceEqual(SourcePath(shipyardPath)),
                "Both waterfront branches must follow their directed streets from the fork through the roundabout");
            bool OnMain(Vector3 point)=>main.Any(p=>p.DistanceTo(point)<.12f);
            Check(OnMain(shipyard.Points[0]) && OnMain(guide.Return[0]) &&
                (_hasNativeWaterfrontDirections?OnMain(guide.Return[^1]) && OnMain(shipyard.Points[^1]):
                    guide.Return.Any(p=>p.DistanceTo(shipyard.Points[^1])<.12f)),
                "Both alternatives must join the Stonecutters drive at the surveyed junctions");
            if(_hasNativeWaterfrontDirections)
                Check(IsAlignedWithLeftLane(main,StonecuttersApproach) && Hud.SpeedLimitBadge==80,
                    "Z must start aligned with the westbound Lin Cheung Road approach and its 80 km/h posting");
            using var map=new InputEventKey {Keycode=Key.M,PhysicalKeycode=Key.M,Pressed=true};
            using var overview=new InputEventKey {Keycode=Key.M,PhysicalKeycode=Key.M,Pressed=true,ShiftPressed=true};
            _UnhandledInput(map);
            Check(MapOpen && !MapOverview && !Bus.IsPhysicsProcessing(),"M must open the local waterfront guide");
            Hud.CheckFreeDriveGuideMap(guide);
            _UnhandledInput(overview);
            Check(MapOverview && !Bus.IsPhysicsProcessing(),"Shift+M must show the waterfront overview");
            _UnhandledInput(overview);
            Check(MapOpen && !MapOverview && !Bus.IsPhysicsProcessing() && ReferenceEquals(guide,ActiveFreeDriveGuide),
                "Returning from the overview must keep both waterfront branches on the paused local map");
            _UnhandledInput(map);
            Check(!MapOpen && Bus.IsPhysicsProcessing(),"Closing the waterfront guide must resume driving");
            GD.Print("ANTILA_STONECUTTERS_GUIDE_OK: two signed forks with directed traces, four landmarks and a paused overview round trip");
        }
        _UnhandledInput(tab);
        Check(Menu && RouteIndex==selected && Hud.MapShowsService,"Tab must return to the selected service");
        var menuPreview=Bus.Position;
        ShowScreen(AppScreen.FreeDrive);_UnhandledInput(linCheung);
        if(HasLinCheungWaterfrontDrive)
        {
            var path=_hasNativeWaterfrontDirections?WaterfrontLaunchPath(LinCheungWaterfrontPath!).ToArray():
                SourcePath("TD_9619","TD_8659","TD_8691").Skip(LinCheungStartSample).ToArray();
            var guide=ActiveFreeDriveGuide??throw new Exception("Shift+Z needs its own Lin Cheung Road guide");
            Check(!Menu && HarbourDrive && CabView && guide.Shortcut=="Shift+Z" && guide.Outward.SequenceEqual(path) &&
                guide.Return.Length==0 && IsAlignedWithLeftLane(path,LinCheungWaterfrontPath![0]) &&
                CurrentStreet()=="LIN CHEUNG ROAD" && Hud.SpeedLimitBadge==80,
                "Shift+Z must start in the signed direction on the 80 km/h Lin Cheung approach");
            using var map=new InputEventKey {PhysicalKeycode=Key.M,Pressed=true};
            _UnhandledInput(map);_UnhandledInput(shortcut);
            Check(MapOpen && !Bus.IsPhysicsProcessing() && ReferenceEquals(ActiveFreeDriveGuide,guide),
                "The Lin Cheung map must stay paused on its own route");
            Hud.CheckFreeDriveGuideMap(guide);
            _UnhandledInput(map);_UnhandledInput(tab);
            Check(Menu && RouteIndex==selected && Hud.MapShowsService,"Tab must leave the alternate waterfront drive");
            GD.Print($"ANTILA_LIN_CHEUNG_WATERFRONT_READY_OK: Shift+Z, {(_hasNativeWaterfrontDirections?"westbound":"legacy eastbound")} left lane, 80 km/h and through route");
        }
        else Check(Menu && Bus.Position==menuPreview,"An unavailable Shift+Z shortcut must leave the free drive screen open");
        _harbourRoutes.RemoveAt(StonecuttersDriveIndex);
        try
        {
            ShowScreen(AppScreen.FreeDrive);var preview=Bus.Position;_UnhandledInput(shortcut);
            Check(!HasStonecuttersDrive && Menu && !HarbourDrive && Bus.Position==preview,
                "Z must leave the free drive screen open when the Stonecutters itinerary is missing");
        }
        finally{_harbourRoutes.Insert(StonecuttersDriveIndex,drive);}

        BeginRoute(selected);
        var stopped=Bus.Position;
        foreach(int state in new[]{0,1,2})
        {
            MapOpen=state==0;Paused=state==1;Complete=state==2;
            _UnhandledInput(shortcut);_UnhandledInput(linCheung);
            Check(!HarbourDrive && Bus.Position==stopped,"Waterfront shortcuts must respect map, pause and completed service");
        }
        MapOpen=Paused=Complete=false;
        Bus.AutomaticTest=true;Bus.TestThrottle=1;
        for(int frame=0;frame<45;frame++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
        Check(Bus.Kmh>.5f,"The Stonecutters moving-shortcut check must move the bus");
        var moving=Bus.Position;_UnhandledInput(shortcut);_UnhandledInput(linCheung);
        Check(!HarbourDrive && Bus.Position==moving,"Waterfront shortcuts must keep a moving bus on its course");
        Bus.TestThrottle=0;Bus.AutomaticTest=false;
        BeginRoute(selected);_UnhandledInput(shortcut);
        Check(HarbourDrive && CabView && Bus.Position.DistanceTo(start)<3,"Physical Z must start Stonecutters while stopped");
        if(HasLinCheungWaterfrontDrive)
        {
            _UnhandledInput(linCheung);
            Check(ActiveFreeDriveGuide?.Shortcut=="Shift+Z" && CurrentStreet()=="LIN CHEUNG ROAD",
                "Shift+Z must also work from a stopped bus");
        }
        BeginRoute(selected);

        int support=CheckSourceDriveLanes(StonecuttersDriveIndex);
        GD.Print($"ANTILA_STONECUTTERS_READY_OK: physical Z from the free drive screen and stopped driving, street label, four guards, {sections.Length} signed sections and {support} lane-support probes");
    }
}
