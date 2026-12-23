using Godot;
using System;
using System.Linq;

public partial class Main
{
    private const string BeaconHillAreaName="Lung Cheung Road and Lung Kui Road";
    private string[][]? _beaconHillConnections;
    public bool HasBeaconHillDrives=>_beaconHillConnections!=null;

    private void StartBeaconHillDrive(bool eastbound)
    {
        if(_beaconHillConnections==null || !CanStartHarbourDrive)return;
        string mainline=eastbound?"TD_260864":"TD_260867";
        var through=_beaconHillConnections.Single(path=>path.Any(id=>id.TrimStart('-')==mainline));
        var alternative=_beaconHillConnections.Single(path=>path!=through && path[0]==through[0] && path[^1]==through[^1]);
        // Trace only the diversion between the shared approach and exit.
        var separate=alternative.SkipWhile(through.Contains).TakeWhile(id=>!through.Contains(id)).ToArray();
        var branch=SourcePath(separate).ToArray();
        Vector3? landmark=null;
        if(!eastbound)
        {
            var lookout=HarbourRoads[_harbourRoadIndex["TD_163988"]].Points;
            landmark=lookout[lookout.Count/2];
        }
        // Start one hundred metres before the choice of carriageway, in its signed direction.
        var approach=SourcePath(through[0]);
        int start=approach.Count-1;
        for(float remaining=100;start>0 && remaining>0;start--)remaining-=approach[start].DistanceTo(approach[start-1]);
        var points=SourcePath(through).Skip(start).ToArray();
        string title=eastbound?"Beacon Hill eastbound":"Beacon Hill westbound";
        _freeDriveGuide=new(eastbound?"[":"]",title,points,branch,
            eastbound?"Lung Cheung Road west":"Lung Cheung Road east",eastbound?"Towards Lion Rock Tunnel Road":"Towards Nam Cheong Street",
            eastbound?"Local lanes rejoin":"Lung Cheung Road Lookout",IsInfill:true,
            SecondaryLegend:eastbound?"Local carriageway":"Lookout detour",SecondaryLandmark:landmark);
        EnterHarbourCab(points,0,through[0],-1);
        ShowNotice($"{title} • M route guide");
    }

    private void CheckBeaconHillDrives()
    {
        int selected=RouteIndex,pending=_pendingRoute;
        using var map=new InputEventKey {PhysicalKeycode=Key.M,Pressed=true};
        using var overview=new InputEventKey {PhysicalKeycode=Key.M,Pressed=true,ShiftPressed=true};
        using var leave=new InputEventKey {PhysicalKeycode=Key.Tab,Pressed=true};
        foreach(bool eastbound in new[]{true,false})
        {
            using var key=new InputEventKey {PhysicalKeycode=eastbound?Key.Bracketleft:Key.Bracketright,Pressed=true};
            BeginRoute(selected);_UnhandledInput(key); // [ and ] are vehicle keys on the free drive card
            var guide=ActiveFreeDriveGuide??throw new Exception("Beacon Hill needs its signed local drive guide");
            var heading=(guide.Outward[1]-guide.Outward[0]).Normalized();
            if(Menu || !HarbourDrive || !CabView || CurrentStreet()!="LUNG CHEUNG ROAD" ||
                Bus.Position.DistanceTo(guide.Outward[0])>3 || (-Bus.GlobalBasis.Z).Dot(heading)<.99f ||
                (guide.Outward[^1].X-guide.Outward[0].X)*(eastbound?1:-1)<300)
                throw new Exception("The Beacon Hill shortcut must enter the correct carriageway in its travel direction");
            if(guide.Return.Length<2 || !guide.Outward.Any(p=>p.DistanceTo(guide.Return[0])<.12f) ||
                !guide.Outward.Any(p=>p.DistanceTo(guide.Return[^1])<.12f))
                throw new Exception("The alternative path must meet the main road at its actual fork and merge");
            if(!eastbound && (guide.SecondaryLandmark is not {} pin || !guide.Return.Any(p=>p.DistanceTo(pin)<.12f)))
                throw new Exception("The westbound map must mark the lookout on the detour");
            _UnhandledInput(map);_UnhandledInput(key);
            if(!MapOpen || Bus.IsPhysicsProcessing() || !ReferenceEquals(ActiveFreeDriveGuide,guide))
                throw new Exception("Opening the Beacon Hill guide must pause and preserve the drive");
            Hud.CheckFreeDriveGuideMap(guide);
            _UnhandledInput(overview);
            if(!MapOverview || Bus.IsPhysicsProcessing())throw new Exception("Beacon Hill needs a paused overview");
            _UnhandledInput(map);_UnhandledInput(leave);
            if(!Menu || RouteIndex!=selected || ActiveFreeDriveGuide!=null)throw new Exception("Beacon Hill must return to route select");
        }
        BeginRoute(selected);_pendingRoute=pending;
        CheckBeaconHillSpeedLimits();
        GD.Print("ANTILA_BEACON_HILL_GUIDES_OK: two physical shortcuts, signed carriageways, branch junctions and paused maps");
    }
}
