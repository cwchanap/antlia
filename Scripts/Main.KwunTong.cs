using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;

public partial class Main
{
    private const int KwunTongDriveIndex=20;
    private const string KwunTongDriveName="Choi Hung → Kowloon Bay → Ngau Tau Kok";
    private const string KwunTongReturnName="Hoi Yuen Road → Choi Hung";
    private string[] _kwunTongReturnSourceIds=Array.Empty<string>();
    public bool HasKwunTongStarter {get;private set;}
    public bool HasKwunTongDrive=>HasHarbourDrive(KwunTongDriveIndex);
    public Vector3 KwunTongDriveEnd=>_harbourRoutes[KwunTongDriveIndex].Points[^1];

    internal sealed record FreeDriveBranch(string Legend,string ForkLabel,Vector3[] Points);
    internal sealed record FreeDriveGuide(string Shortcut,string Title,Vector3[] Outward,Vector3[] Return,
        string StartLabel,string FinishLabel,string? ReturnLabel=null,bool IsInfill=false,string? CabTitle=null,
        string SecondaryLegend="Return",FreeDriveBranch? Branch=null,Vector3? SecondaryLandmark=null)
    {
        internal string KeyLabel=>Shortcut==","?"Comma":Shortcut;
    }
    private FreeDriveGuide? _freeDriveGuide;
    internal FreeDriveGuide? ActiveFreeDriveGuide=>HarbourDrive?_freeDriveGuide:null;

    private FreeDriveGuide? BuildFreeDriveGuide(int drive)
    {
        if(drive is >=ShaTinCentreIndex and <=LastDistrictIndex)return BuildDistrictGuide(drive);
        if(drive==ShaTinDriveIndex)return BuildShaTinGuide();
        if(drive==SunTinWaiIndex)return new(",",SunTinWaiName,_harbourRoutes[drive].Points.ToArray(),
            SourcePath(_sunTinWaiBack).ToArray(),"Tai Wai roundabout","Sun Tin Wai Bus Terminus","Back to Tai Wai roundabout",
            CabTitle:"Tai Wai → Sun Tin Wai");
        if(drive==StonecuttersDriveIndex)return BuildWaterfrontGuide();
        if(drive is not (KwunTongDriveIndex or KwunTongTownCentreDriveIndex))
        {
            var guide=BuildNorthwestDriveGuide(drive)??BuildKowloonInfillGuide(drive);
            if(guide!=null)return guide;
            var (start,finish,caption)=drive switch
            {
                0=>("Hung Hom","Hong Kong Island","T"),
                3=>("Wan Chai","Wan Chai via Causeway Bay","I"),
                4=>("Admiralty","Admiralty via Central","J"),
                5=>("Mong Kok","Jordan","K"),
                6 when HasKowloonInfill=>("Yen Chow Street","Austin Road West","L"),
                6=>("Austin Road West","Yen Chow Street","L"),
                12=>("Kowloon City","Hung Hom","P"),
                13=>("Wong Tai Sin Road","Carpenter Road","Y"),
                KaiTakDriveIndex=>("Cruise Terminal","Kai Tak","F"),
                DiamondHillDriveIndex=>("Diamond Hill","Wong Tai Sin","G"),
                ChoiHungDriveIndex=>("Hammer Hill","Choi Hung","X"),
                DiamondHillInterchangeDriveIndex=>("Interchange","Diamond Hill Station","4"),
                PrinceEdwardRoadEastDriveIndex=>("Prince Edward Road East","Choi Hung","5"),
                _=>("","","")
            };
            if(caption.Length==0)return null;
            var route=_harbourRoutes[drive];
            return new(caption,route.Name,route.Points.ToArray(),Array.Empty<Vector3>(),start,finish,
                IsInfill:true,CabTitle:drive==12?"Kowloon City → Hung Hom":drive==6?"West Kowloon":null);
        }
        var (title,points)=_harbourRoutes[drive];
        if(drive==KwunTongDriveIndex)
        {
            var returnPath=_kwunTongReturnSourceIds.Length==0?Array.Empty<Vector3>():SourcePath(_kwunTongReturnSourceIds).ToArray();
            return new("6",title,points.ToArray(),returnPath,"Choi Hung","Ngau Tau Kok","Choi Hung via Hoi Yuen Road");
        }

        // Split the existing loop on its signed outbound-to-return arc at Hoi Yuen Road.
        if(points.Count<3 || !_harbourRoadIndex.TryGetValue("TD_100123",out int arcIndex))
            return new("7",title,points.ToArray(),Array.Empty<Vector3>(),"Ngau Tau Kok","Hoi Yuen Road roundabout");
        var arc=HarbourRoads[arcIndex].Points;
        var turn=arc[arc.Count/2];
        int split=Enumerable.Range(1,points.Count-2).MinBy(i=>points[i].DistanceSquaredTo(turn));
        return new("7",title,points.Take(split+1).ToArray(),points.Skip(split).ToArray(),
            "Ngau Tau Kok","Hoi Yuen Road roundabout","Ngau Tau Kok westbound");
    }

    private async Task CheckKwunTong()
    {
        void Check(bool valid,string message){if(!valid)throw new Exception(message);}
        Check(HasKwunTongDrive,"The Kwun Tong starter requires its source-backed Ngau Tau Kok drive");
        var itinerary=_harbourRoutes[KwunTongDriveIndex];
        var ids=_harbourRouteSources[KwunTongDriveIndex];
        var points=itinerary.Points;
        Check(ids.Length==21 && ids[0]=="-TD_265782" && ids[^1]=="-TD_101192" &&
            points.All(p=>Mathf.Abs(p.Y)<.05f) && points[^1].X>4700 && points[^1].Z>-2300,
            "The Kwun Tong drive must follow the 21 reviewed at-grade sections from Choi Hung to Ngau Tau Kok");
        Check(_kwunTongReturnSourceIds.Length==47 && _kwunTongReturnSourceIds[0]=="-TD_101742" &&
            _kwunTongReturnSourceIds[^1]=="-TD_103850",
            "The Kwun Tong corridor requires the 47 reviewed sections via Hoi Yuen Road back to Choi Hung");
        var returnPath=SourcePath(_kwunTongReturnSourceIds);
        Check(points[^1].DistanceTo(returnPath[0])<.12f && returnPath.All(p=>Mathf.Abs(p.Y)<.05f),"The reviewed Hoi Yuen Road return must stay at grade");
        int support=CheckSourceDriveLanes(KwunTongDriveIndex);
        int returnSupport=CheckSourceDriveLanes((KwunTongReturnName,returnPath),_kwunTongReturnSourceIds);
        GD.Print($"ANTILA_KWUN_TONG_RETURN_READY_OK: {_kwunTongReturnSourceIds.Length} signed sections; {returnSupport} lane-support probes");
        Hud.CheckExpandedMapFooter();
        await CheckKwunTongShortcut(KwunTongDriveIndex,Key.Key6);
        GD.Print($"ANTILA_KWUN_TONG_READY_OK: physical 6 from menu and stopped driving; {ids.Length} signed sections; {support} lane-support probes; map, pause, completed-service and motion guards");
    }

    private async Task CheckKwunTongShortcut(int driveIndex,Key key)
    {
        void Check(bool valid,string message){if(!valid)throw new Exception(message);}
        var itinerary=_harbourRoutes[driveIndex];
        var (name,points)=itinerary;
        int selected=RouteIndex;
        using var shortcut=new InputEventKey {Keycode=Key.Key1,PhysicalKeycode=key,Pressed=true};
        using var tab=new InputEventKey {Keycode=Key.Tab,PhysicalKeycode=Key.Tab,Pressed=true};
        using var tunnel=new InputEventKey {Keycode=Key.T,PhysicalKeycode=Key.T,Pressed=true};
        using var map=new InputEventAction {Action="map",Pressed=true};
        bool Started()=>!Menu && HarbourDrive && CabView && Bus.Position.DistanceTo(points[0])<3 && !Hud.MapShowsService &&
            _frontBlind!.Text=="NOT IN SERVICE";
        ShowScreen(AppScreen.FreeDrive);_UnhandledInput(shortcut);
        Check(Started(),$"Physical {key} must start {name} from the free drive screen");
        _UnhandledInput(map);
        Check(MapOpen && !Bus.IsPhysicsProcessing() && ActiveFreeDriveGuide is {Return.Length:>1},
            $"M must show the selected {name} itinerary including its return carriageway");
        var guide=ActiveFreeDriveGuide!;
        if(driveIndex==KwunTongDriveIndex)
        {
            var hoiYuen=SourcePath("-TD_100123")[^1];
            Check(guide.Outward.SequenceEqual(points) && guide.Return.Contains(hoiYuen) &&
                guide.Return[^1]==SourcePath("-TD_103850")[^1],"The 6 map must show the outward line and signed return via Hoi Yuen Road");
        }
        else
        {
            Check(guide.Outward.Concat(guide.Return.Skip(1)).SequenceEqual(points) &&
                guide.Outward[^1].DistanceTo(new Vector3(5584.65f,0,-1954.88f))<8,
                "The 7 map must show the continuous signed loop with its turn at Hoi Yuen Road");
        }
        var beforeMapShortcut=Bus.Position;
        _UnhandledInput(shortcut);
        Check(ReferenceEquals(ActiveFreeDriveGuide,guide) && Bus.Position==beforeMapShortcut,
            "A paused route guide must keep the selected itinerary and vehicle position");
        Hud.CheckFreeDriveGuideMap(guide);
        _UnhandledInput(map);
        Check(!MapOpen && Bus.IsPhysicsProcessing() && ReferenceEquals(ActiveFreeDriveGuide,guide),
            "Closing the route guide must resume the same free drive");
        _UnhandledInput(tunnel);
        Check(HarbourDrive && ActiveFreeDriveGuide is {Shortcut:"T"} && Bus.Position.DistanceTo(_harbourRoutes[0].Points[0])<3,
            "Switching from Kwun Tong to the tunnel must load its own guide");
        _UnhandledInput(shortcut);
        Check(Started() && ActiveFreeDriveGuide?.Shortcut==guide.Shortcut,
            $"Physical {key} must restore its own guide after another free drive");
        _UnhandledInput(tab);
        Check(Menu && RouteIndex==selected && Hud.MapShowsService && ActiveFreeDriveGuide==null,
            $"Tab from {name} must restore the selected service without its free-drive itinerary");
        _harbourRoutes.RemoveAt(driveIndex);
        try
        {
            ShowScreen(AppScreen.FreeDrive);var preview=Bus.Position;_UnhandledInput(shortcut);
            Check(Menu && !HarbourDrive && Bus.Position==preview,
                $"Physical {key} must leave the free drive screen open when {name} is unavailable");
        }
        finally{_harbourRoutes.Insert(driveIndex,itinerary);}

        BeginRoute(selected);
        var stopped=Bus.Position;
        foreach(int state in new[]{0,1,2})
        {
            MapOpen=state==0;Paused=state==1;Complete=state==2;
            _UnhandledInput(shortcut);
            Check(!HarbourDrive && Bus.Position==stopped,$"Physical {key} must respect map, pause and completed-service guards");
        }
        MapOpen=Paused=Complete=false;
        Bus.AutomaticTest=true;Bus.TestThrottle=1;
        for(int frame=0;frame<45;frame++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
        var moving=Bus.Position;_UnhandledInput(shortcut);
        Check(Bus.Kmh>.5f && !HarbourDrive && Bus.Position==moving,$"Physical {key} must not teleport a moving bus");
        Bus.TestThrottle=0;Bus.AutomaticTest=false;
        BeginRoute(0);
        var first=Route.Stops[0];
        Bus.ResetAt(Route.Path.At(first.Distance,first.Lane),Route.Path.Heading(first.Distance));
        using var doors=new InputEventAction {Action="doors",Pressed=true};
        _UnhandledInput(doors);
        AdvanceService(4.1f);
        _UnhandledInput(doors);
        Check(StopIndex==1 && Passengers>0 && !Bus.DoorsOpen,"The first service stop must board passengers before the free-drive transition");
        _UnhandledInput(shortcut);
        Check(Started(),$"Physical {key} must start {name} while stopped");
        Check(Passengers==0,$"Physical {key} must clear the onboard service passengers when starting {name}");
        GD.Print($"ANTILA_FREE_DRIVE_PASSENGERS_OK: physical {key} after boarding at {first.Name} starts with zero passengers");
        BeginRoute(selected);
    }

    private void CheckKwunTongTownStreetScenery()
    {
        var lamps=_lampChecks.Where(p=>p.Box.Size==new Vector3(.12f,8.4f,.12f))
            .Select(p=>p.At-Vector3.Up*4.2f)
            .Where(at=>at.X>4900 && at.X<5670 && at.Z>-2350 && at.Z<-1825).ToHashSet();
        if(lamps.Count==0 || !GetChildren().OfType<Node3D>().Any(node=>lamps.Contains(node.GlobalPosition) &&
            node.GetChildren().OfType<Label3D>().Any(label=>label.IsVisibleInTree() && !string.IsNullOrWhiteSpace(label.Text))))
            throw new Exception("Kwun Tong Town Centre needs visible roadside lamps and street-name signs on the added land");
        var space=GetWorld3D().DirectSpaceState;
        foreach(var at in lamps)
        {
            using var ray=PhysicsRayQueryParameters3D.Create(at+Vector3.Up*.4f,at+Vector3.Down*.4f,1);
            using var hit=space.IntersectRay(ray);
            if(hit.Count==0 || (hit["collider"].AsGodotObject() as Node)?.GetParent()?.Name!="HarbourGround" ||
                !LotClear(new(at.X,at.Z),2.1f))
                throw new Exception($"Kwun Tong Town Centre lamp at {at} needs solid ground and clearance from building shells");
        }
        GD.Print($"ANTILA_KWUN_TONG_TOWN_STREET_SCENERY_OK: {lamps.Count} visible lamps and street-name signs on the added land");
    }

    private void CheckKwunTongTownCentreBackdrop()
    {
        var inland=new[]{new Vector3(5530,0,-1650),new Vector3(5545,0,-1775),new Vector3(5400,0,-2375),
            new Vector3(5545,0,-1320),new Vector3(5530,0,-1020),new Vector3(5545,0,-780)};
        // Past the city's east edge the district ground takes over from the backdrop.
        var past=new Vector3(5725,0,-1910);
        var sea=new[]{new Vector3(4860,0,-1420),new Vector3(4920,0,-1531.47f),new Vector3(5545,0,-770),new Vector3(5320,0,-970)};
        var faces=WorldSurfaceFaces(RequireVisibleHarbourSurface("KwunTongTownBackdrop"));
        var space=GetWorld3D().DirectSpaceState;
        foreach(var at in inland)
        {
            using var ray=PhysicsRayQueryParameters3D.Create(at+Vector3.Up,at+Vector3.Down,1);
            using var hit=space.IntersectRay(ray);
            if(hit.Count!=0 || !CoversHorizontalSurface(faces,at+Vector3.Down*.15f))
                throw new Exception($"Surveyed inland ground at {at} needs a visible backdrop and no new collider");
        }
        foreach(var at in sea)
        {
            using var ray=PhysicsRayQueryParameters3D.Create(at+Vector3.Up,at+Vector3.Down*3,1);
            using var hit=space.IntersectRay(ray);
            if(hit.Count!=0 || CoversHorizontalSurface(faces,at+Vector3.Down*.15f))
                throw new Exception($"Surveyed sea at {at} must stay free of ground and backdrop");
        }
        CheckVisualWaterCoverage(sea,inland.Append(past).ToArray());
        CheckDistrictGroundContinues(new(past.X,past.Z));
        void CheckClear(float x,float z)
        {
            if(DistrictGroundAt(new(x,z)) && CoversHorizontalSurface(faces,new(x,-.15f,z)))
                throw new Exception($"Backdrop remains under the district ground at ({x}, {z})");
        }
        CheckClear(past.X,past.Z);
        var bounds=RequireVisibleHarbourSurface("KwunTongTownBackdrop").GetAabb();
        // Off the lines of the 32 m ground grid: a point on one also touches a cell without ground, where the backdrop stays.
        for(float x=bounds.Position.X+1.3f;x<bounds.End.X;x+=9)
        for(float z=bounds.Position.Z+1.3f;z<bounds.End.Z;z+=9)CheckClear(x,z);
        GD.Print($"ANTILA_KWUN_TONG_TOWN_BACKDROP_OK: {inland.Length} surveyed dry backdrop probes and {sea.Length} surveyed sea probes, all collision-free; none left under the district ground");
    }
}
