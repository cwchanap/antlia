using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

public partial class Main
{
    private const string ChingCheungAreaName="Lung Cheung Road and Ching Cheung Road";
    private const string ChingCheungDriveName="Ching Cheung Road westbound";
    private const int ChingCheungLaunchSample=3;
    private string[]? _chingCheungWestbound;
    public bool HasChingCheungDrive=>_chingCheungWestbound!=null;

    private void LoadChingCheungDrive()
    {
        var area=_kowloonAreas.SingleOrDefault(group=>group.Name==ChingCheungAreaName);
        if(area.Connections==null)return;
        _chingCheungWestbound=area.Connections.SingleOrDefault(path=>path.Length==17 &&
            path[0]=="-TD_107143" && path[^1]=="-TD_9013" && path.All(id=>id.StartsWith('-')))
            ??throw new InvalidOperationException("Ching Cheung Road needs the signed westbound path from Lung Cheung Road to Butterfly Valley Road");
    }

    private void StartChingCheungDrive()
    {
        if(!CanStartHarbourDrive || _chingCheungWestbound is not {} sections)return;
        var points=SourcePath(sections).ToArray();
        _freeDriveGuide=new("/",ChingCheungDriveName,points,Array.Empty<Vector3>(),
            "Lung Cheung Road","Butterfly Valley Road",IsInfill:true);
        // Place the full bus beyond the Nam Cheong Street overlap on the retained approach.
        EnterHarbourCab(points,ChingCheungLaunchSample,sections[0],-1);
        _streetName=null;
        ShowNotice(ChingCheungDriveName+" • M route guide");
    }

    private async Task CheckChingCheungGuide()
    {
        var sections=_chingCheungWestbound??throw new InvalidOperationException("Ching Cheung Road needs its surveyed westbound path");
        var path=SourcePath(sections);
        var forward=(path[ChingCheungLaunchSample+1]-path[ChingCheungLaunchSample]).Normalized();
        var road=HarbourRoads[_harbourRoadIndex[sections[0][1..]]];
        var launch=path[ChingCheungLaunchSample]-forward.Cross(Vector3.Up)*BusLaneCenterOffset(road.Width,road.Elevated)+Vector3.Up*.1f;
        int selected=RouteIndex,pending=_pendingRoute;
        bool automatic=Bus.AutomaticTest;
        using var key=new InputEventKey {PhysicalKeycode=Key.Slash,Pressed=true};
        using var logicalKey=new InputEventKey {Keycode=Key.Slash,Pressed=true};
        using var map=new InputEventKey {PhysicalKeycode=Key.M,Pressed=true};
        using var overview=new InputEventKey {PhysicalKeycode=Key.M,Pressed=true,ShiftPressed=true};
        using var leave=new InputEventKey {PhysicalKeycode=Key.Tab,Pressed=true};
        void Check(bool ok,string requirement)
        {
            if(!ok)throw new InvalidOperationException(ChingCheungDriveName+" must "+requirement);
        }
        void CheckStreet(Vector3 position,Vector3 heading,string name,int limit)
        {
            Bus.GlobalTransform=new(Basis.LookingAt(heading,Vector3.Up),position);
            Check(CurrentStreet()==name && Hud.SpeedLimitBadge==limit,$"show {name} and {limit} km/h at {position} facing {heading}");
        }
        bool Launched()=>!Menu && HarbourDrive && CabView && Bus.Position.DistanceTo(launch)<.05f &&
            (-Bus.GlobalBasis.Z).Dot(forward)>.99f && CurrentStreet()==road.Name && _frontBlind!.Text=="NOT IN SERVICE";
        try
        {
            ShowRouteSelect();
            var preview=Bus.Position;
            foreach(var modified in new[]
            {
                new InputEventKey {PhysicalKeycode=Key.Slash,Keycode=Key.Question,ShiftPressed=true,Pressed=true},
                new InputEventKey {PhysicalKeycode=Key.Slash,CtrlPressed=true,Pressed=true},
                new InputEventKey {PhysicalKeycode=Key.Slash,AltPressed=true,Pressed=true},
                new InputEventKey {Keycode=Key.Slash,MetaPressed=true,Pressed=true},
                new InputEventKey {PhysicalKeycode=Key.Slash,Echo=true,Pressed=true}
            })
            {
                using(modified)_UnhandledInput(modified);
                Check(Menu && !HarbourDrive && Bus.Position==preview,"start only on an unmodified initial slash press");
            }
            _UnhandledInput(key);
            var guide=ActiveFreeDriveGuide;
            Check(Launched() && guide is {Shortcut:"/",IsInfill:true},"start from route select facing west in the signed left lane on Lung Cheung Road");
            Check(guide!.Outward.SequenceEqual(path) && guide.Return.Length==0 &&
                guide.Outward[0]==SourcePath(sections[0])[0] && guide.Outward[^1]==SourcePath(sections[^1])[^1],
                "show the full signed path with its two surveyed anchors");
            Check(Hud.SpeedLimitBadge==70,"show the archived 70 km/h posting on the Lung Cheung Road approach");
            foreach(var (id,fraction,limit) in new[]{("TD_9368",.5f,70),("TD_9026",.25f,70),("TD_9026",.75f,50),("TD_8982",.5f,50)})
            {
                var section=HarbourRoads[_harbourRoadIndex[id]];
                var signedRoad=new RoutePath();
                foreach(var point in SourcePath("-"+id))signedRoad.Add(point,0,section.Name);
                float at=signedRoad.Length*fraction;
                float lane=-BusLaneCenterOffset(section.Width,section.Elevated);
                Check(PostedRoadLimit(signedRoad.At(at,lane)+Vector3.Up*.1f,signedRoad.Forward(at))==limit,
                    $"show {limit} km/h at the reviewed left-lane sample on {id}");
            }
            var launchedPose=Bus.GlobalTransform;
            // The adjacent Tai Po centreline is closer at these two positions on Ching Cheung asphalt.
            foreach(var (id,station) in new[]{("-TD_107141",28.5f),("-TD_107128",20.5f)})
            {
                var streetPath=SourcePath(id);
                var centre=GradeReviewPoint(streetPath,station);
                var heading=(GradeReviewPoint(streetPath,station+1)-centre).Normalized();
                CheckStreet(centre-heading.Cross(Vector3.Up)*4.51f+Vector3.Up*.02f,heading,"CHING CHEUNG ROAD",70);
            }
            // Opposite one-way carriageways overlap here and need different names despite sharing a posting.
            var westbound=SourcePath("-TD_107141");
            foreach(float station in new[]{82.5f,84.6f,88.5f})
            {
                var overlapCentre=GradeReviewPoint(westbound,station);
                var westward=(GradeReviewPoint(westbound,station+1)-overlapCentre).Normalized();
                var overlapLane=overlapCentre+westward.Cross(Vector3.Up)*4.51f+Vector3.Up*.02f;
                CheckStreet(overlapLane,westward,"CHING CHEUNG ROAD",70);
                CheckStreet(overlapLane,-westward,"LUNG CHEUNG ROAD",70);
            }
            if(_soUkTaiPoDeckIds.Count>0)
            {
                // The same raised junction needs a different name after the bus pivots onto Yin Ping Road.
                var junction=new Vector3(-759.83264f,2.28340f,-5281.18921f);
                CheckStreet(junction,Vector3.Back,"NAM CHEONG STREET",50);
                CheckStreet(junction,Vector3.Left,"YIN PING ROAD",50);
                CheckStreet(junction,Vector3.Back,"NAM CHEONG STREET",50);
            }
            Bus.GlobalTransform=launchedPose;
            _UnhandledInput(map);_UnhandledInput(key);
            Check(MapOpen && !Bus.IsPhysicsProcessing() && ReferenceEquals(ActiveFreeDriveGuide,guide),"pause and preserve the local route guide");
            Hud.CheckFreeDriveGuideMap(guide);
            _UnhandledInput(overview);
            Check(FreeDriveOverview && !Bus.IsPhysicsProcessing(),"keep driving paused in the Hong Kong overview");
            _UnhandledInput(map);_UnhandledInput(leave);
            Check(Menu && RouteIndex==selected && ActiveFreeDriveGuide==null,"return to the selected scheduled service on Tab");

            BeginRoute(selected);
            var stopped=Bus.Position;
            foreach(int state in new[]{0,1,2})
            {
                MapOpen=state==0;Paused=state==1;Complete=state==2;
                _UnhandledInput(key);
                Check(!HarbourDrive && Bus.Position==stopped,"leave the route alone while the map is open, paused or completed");
            }
            MapOpen=Paused=Complete=false;
            Bus.AutomaticTest=true;Bus.TestThrottle=1;Bus.TestBrake=Bus.TestSteer=0;
            for(int frame=0;frame<30;frame++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
            var moving=Bus.Position;_UnhandledInput(key);
            Check(Bus.Kmh>.5f && Bus.Position==moving && !HarbourDrive,"reject the shortcut while the bus is moving");
            BeginRoute(selected);_UnhandledInput(logicalKey);
            Check(Launched(),"start when the bus is stopped outside route select");

            // A launch from beside Nam Cheong Street can move less than the 3 m street-cache radius.
            Bus.Position=launch-forward-forward.Cross(Vector3.Up)*2.25f;
            _streetName=null;
            Check(CurrentStreet()=="NAM CHEONG STREET","verify the nearby street before relaunching");
            _UnhandledInput(key);
            Check(Launched() && Hud.SpeedLimitBadge==70,"refresh the street and speed panels after relaunching from beside Nam Cheong Street");
            Hud.CheckExpandedMapFooter();
        }
        finally
        {
            Bus.TestThrottle=Bus.TestBrake=Bus.TestSteer=0;
            Bus.AutomaticTest=automatic;
            BeginRoute(selected);_pendingRoute=pending;
        }
        GD.Print("ANTILA_CHING_CHEUNG_GUIDE_OK: physical slash, surveyed endpoints, westbound left lane, street and speed matching and paused local map");
    }

    private async Task CheckChingCheungLowerRoad()
    {
        const string lowerRoadId="-TD_107125";
        var lower=new RoutePath();
        foreach(var point in SourcePath(lowerRoadId))lower.Add(point,0,"TAI PO ROAD");
        var stock=Bus.GetChildren().OfType<CollisionShape3D>().Single();
        using var query=new PhysicsShapeQueryParameters3D {Shape=stock.Shape,CollisionMask=Bus.CollisionMask};
        var original=Bus.Position;
        bool previous=_buildingStreamingCheck;
        _buildingStreamingCheck=true;
        try
        {
            // Source stations are measured in the stored order, opposite the permitted westbound travel.
            foreach(var (sourceStation,offset) in new[]{(52f,4.51f),(55.6f,4f),(56.4f,4.51f),(61f,4.51f)})
            {
                float station=lower.Length-sourceStation;
                var forward=(lower.At(station+.4f)-lower.At(station-.4f)).Normalized();
                var lane=lower.At(station)+forward.Cross(Vector3.Up)*offset;
                if(PrepareBuildingProbe(lane))await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
                var space=GetWorld3D().DirectSpaceState;
                using var ray=PhysicsRayQueryParameters3D.Create(lane+Vector3.Up*.4f,lane+Vector3.Down*.2f,1);
                using var floor=space.IntersectRay(ray);
                if(floor.Count==0 || Mathf.Abs(floor["position"].AsVector3().Y-lane.Y)>.04f)
                    throw new InvalidOperationException($"Tai Po Road {lowerRoadId} has no lower roadway at {lane}");
                var pose=new Transform3D(Basis.LookingAt(forward,Vector3.Up),lane+Vector3.Up*.04f);
                query.Transform=pose*stock.Transform;
                var hits=space.IntersectShape(query,1);
                if(hits.Count>0)
                    throw new InvalidOperationException($"Tai Po Road {lowerRoadId} lacks full-bus headroom at {lane}: {(hits[0]["collider"].AsGodotObject() as Node)?.GetPath()}");
            }
        }
        finally{EnsureBuildingsAt(original);_buildingStreamingCheck=previous;}
        GD.Print("ANTILA_CHING_CHEUNG_LOWER_ROAD_OK: 4 supported westbound bus poses on Tai Po Road beneath the ramp");
    }

    private async Task CheckChingCheungDrive()
    {
        await CheckChingCheungGuide();
        await CheckChingCheungLowerRoad();
        var sections=_chingCheungWestbound!;
        var path=(Name:ChingCheungDriveName,Points:SourcePath(sections));
        using var mask=((Texture2D)_terrain.GetShaderParameter("harbour_mask").AsGodotObject()).GetImage();
        int laneProbes=CheckSourceDriveLanes(path,sections,mask,-1);
        int bodyProbes=await CheckHarbourBusClearance(path,SourceLaneData(sections),-1,true);
        GD.Print($"ANTILA_CHING_CHEUNG_CLEARANCE_OK: {sections.Length} signed roads, {laneProbes} lane and {bodyProbes} chassis probes");
        _kowloonAreaDriveGuides.TryGetValue(string.Join(' ',sections),out var guide);
        await CheckHarbourDrives(signedDrives:new Dictionary<string,(string[] SourceIds,float LaneSide,List<Vector3>? Guide)>
            {{ChingCheungDriveName,(sections,-1,guide)}});
    }
}
