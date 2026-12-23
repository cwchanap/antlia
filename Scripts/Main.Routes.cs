using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

// One franchised route from Data/bus-routes.json. The catalog fields serve the menu; the line, stops and
// queues are built only when the route is first selected, so adding routes does not slow loading.
public sealed class ServiceRoute
{
    public string Number="",Operator="",Area="",File="";
    public string Origin="",OriginChinese="",Destination="",DestinationChinese="";
    public string[] StopNames=Array.Empty<string>(),StopNamesChinese=Array.Empty<string>();
    public bool Circular;
    public float Length; // catalog metres
    public Color Color;
    public string Name=>$"{Origin} → {Destination}";
    public string Chinese=>$"{OriginChinese} {(Circular?"↻":"→")} {DestinationChinese}";
    public string Difficulty=>Length<5000?"Easy":Length<8000?"Medium":"Hard";
    public string Summary=>$"{Operator}   •   {Area}"+(Circular?"   •   Circular":"");
    public string Heading=>Name.ToUpper().Replace(" → ","  →  ");
    public int StopCount=>StopNames.Length;

    // Filled by Main.LoadLine.
    public readonly RoutePath Path=new();
    public readonly List<(string Name,string Chinese,float Distance,float Lane,int Passengers)> Stops=new();
    public float Start;
    public int TotalPassengers=>Stops.Sum(s=>s.Passengers);

    // Filled by Main.BuildStops once the world exists.
    public Node3D? Furniture;
    public readonly List<Node3D> Waiting=new();
    public readonly List<(bool Pole,bool Clear)> Sites=new();
    // How far left of the bay the queue waits. Without clear pavement it stays on the kerb edge.
    public float QueueOffset(int stop)=>Sites[stop].Clear?Sites[stop].Pole?3.3f:3.8f:2.8f;

    // Bays draw the bus from its running lane to the kerb over the approach, then back after departure.
    public float LaneAt(float distance)
    {
        float lane=Path.BaseLane(distance);
        foreach(var stop in Stops)
        {
            float d=distance-stop.Distance;
            float weight=d< -60 || d>45?0:d< -12?Mathf.SmoothStep(-60,-12,d):d>10?1-Mathf.SmoothStep(10,45,d):1;
            lane=Mathf.Lerp(lane,stop.Lane,weight);
        }
        return lane;
    }
}

public partial class Main
{
    public readonly List<ServiceRoute> Routes=new();
    public ServiceRoute Route=null!;
    public int RouteIndex;
    public bool Menu,Briefing,Abandoned,BriefingCab;
    public readonly List<(string Name,float Time,float Offset,int Boarded,bool Missed)> StopLog=new();
    private int _tripContacts,_tripRedLights;
    private double _tripDistance;
    private float _menuOrbit;
    private float _progress; // how far along Route the bus was last seen
    private static int _pendingRoute=-1;
    private readonly Dictionary<string,int> _harbourRoadIndex=new();
    private readonly List<string[]> _harbourRouteSources=new();
    public int TripContacts=>Bus.Collisions-_tripContacts;
    public int TripRedLights=>RedLightCrossings-_tripRedLights;
    public double TripDistance=>Bus.DistanceDriven-_tripDistance;
    public int StopsServed=>StopLog.Count(s=>!s.Missed);
    public int StopsMissed=>StopLog.Count(s=>s.Missed);
    private static readonly (string Action,Key Key,int Drive)[] FreeDriveShortcuts={
        ("tunnel",Key.T,0),("island",Key.I,3),("central",Key.J,4),("kowloon",Key.K,5),("west",Key.L,6),
        ("northwest",Key.N,8),("kwai_chung",Key.B,9),("tsuen_wan",Key.U,10),("west_coast",Key.O,11),
        ("east_kowloon",Key.P,12),("wong_tai_sin",Key.Y,13),("kai_tak",Key.F,KaiTakDriveIndex),("diamond_hill",Key.G,DiamondHillDriveIndex),
        ("choi_hung",Key.X,ChoiHungDriveIndex),("stonecutters",Key.Z,StonecuttersDriveIndex),
        ("diamond_hill_interchange",Key.Key4,DiamondHillInterchangeDriveIndex),("prince_edward_road_east",Key.Key5,PrinceEdwardRoadEastDriveIndex),
        ("kwun_tong",Key.Key6,KwunTongDriveIndex),("kwun_tong_town_centre",Key.Key7,KwunTongTownCentreDriveIndex),
        ("west_kowloon_infill",Key.Key8,WestKowloonInfillIndex),("tsz_wan_shan",Key.Key9,TszWanShanInfillIndex),
        ("east_kowloon_infill",Key.Key0,EastKowloonInfillIndex),("choi_wan",Key.Minus,ChoiWanInfillIndex),
        ("sha_tin",Key.Equal,ShaTinDriveIndex),("sun_tin_wai",Key.Comma,SunTinWaiIndex),
        ("sha_tin_centre",Key.F5,ShaTinCentreIndex),("fo_tan",Key.F6,FoTanIndex),
        ("university_station",Key.F7,UniversityIndex),("ma_on_shan",Key.F8,MaOnShanIndex),
        ("sha_tin_loop",Key.F9,DistrictLoopIndex),
        ("tseung_kwan_o",Key.F1,TseungKwanOIndex),("hang_hau",Key.F2,HangHauIndex),
        ("tiu_keng_leng",Key.F3,TiuKengLengIndex),("po_lam",Key.F4,PoLamIndex)};

    private static string StreetName(string name)=>string.IsNullOrWhiteSpace(name) || name is "-99" or "<Null>" or "&lt;Null&gt;"?"":name;

    private void LoadRoutes()
    {
        using var doc=JsonDocument.Parse(FileAccess.GetFileAsString("res://Data/bus-routes.json"));
        foreach(var row in doc.RootElement.GetProperty("routes").EnumerateArray())
        {
            string Text(string key)=>row.GetProperty(key).GetString()!;
            var from=row.GetProperty("from");var to=row.GetProperty("to");var stops=row.GetProperty("stops").EnumerateArray().ToArray();
            Routes.Add(new() {Number=Text("number"),Operator=Text("operator"),Area=Text("area"),File=Text("file"),
                Origin=from[0].GetString()!,OriginChinese=from[1].GetString()!,Destination=to[0].GetString()!,DestinationChinese=to[1].GetString()!,
                Circular=row.GetProperty("circular").GetBoolean(),Length=row.GetProperty("length").GetSingle(),Color=new Color(Text("color")),
                StopNames=stops.Select(s=>s[0].GetString()!).ToArray(),StopNamesChinese=stops.Select(s=>s[1].GetString()!).ToArray()});
        }
        RouteIndex=Math.Clamp(_pendingRoute,0,Routes.Count-1);
        Route=Routes[RouteIndex];
        LoadLine(Route);
    }

    // Progress follows the bus from where it last was: routes cross and repeat their own roads, so the
    // nearest point of the whole line can belong to another part of the trip.
    private static (float Distance,float Lateral,float Gap) Track(ServiceRoute route,Vector3 position,Vector3 forward,ref float progress)
    {
        var near=route.Path.Project(position,progress-60,progress+160);
        if(near.Gap>25)
        {
            // Lost after a reset or a shortcut: rejoin where the bus is back on the line, heading the right way.
            var any=route.Path.Project(position);
            if(any.Gap>=10 || forward.Dot(route.Path.Forward(any.Distance))<.9f)return near;
            near=any;
        }
        progress=near.Distance;
        return near;
    }

    public (float Distance,float Lateral,float Gap) TrackRoute()=>Track(Route,Bus.GlobalPosition,-Bus.GlobalBasis.Z,ref _progress);

    private static bool AtStop(ServiceRoute route,int index,float distance,float lateral,Vector3 forward)
    {
        var stop=route.Stops[index];
        return Mathf.Abs(distance-stop.Distance)<7 && Mathf.Abs(lateral-stop.Lane)<1.6f && forward.Dot(route.Path.Forward(stop.Distance))>.94f;
    }

    public bool NearRoute(float distance,float clearance)=>Bus.GlobalPosition.DistanceTo(Route.Path.At(distance,Route.LaneAt(distance)))<clearance;

    // Only the selected service's stops are out. A free drive keeps its furniture but nobody waits.
    private void ShowStops(bool queues)
    {
        foreach(var route in Routes)
            if(route.Furniture is {} furniture)
            {
                furniture.Visible=route==Route;
                furniture.ProcessMode=route==Route?ProcessModeEnum.Inherit:ProcessModeEnum.Disabled; // its colliders go too
                foreach(var group in route.Waiting)group.Visible=queues && route==Route;
            }
    }

    public void ShowRouteSelect()
    {
        Menu=true;Briefing=false;Paused=false;MapOpen=false;HarbourDrive=false;Complete=false;Abandoned=false;
        NoticeTime=0;
        if(Bus!=null)SetCab(false);
        PreviewRoute(RouteIndex);
    }

    private Label3D? _frontBlind,_rearBlind;

    // The modelled blinds carry a fixed service; lit overlays show the chosen route and its destination instead.
    private void SetBlinds()
    {
        if(_frontBlind==null || _rearBlind==null)
        {
            Box(Bus.Coach,new(0,2.59f,-5.415f),new(2.15f,.35f,.01f),"0b0d0c");
            Box(Bus.Coach,new(0,3.7f,5.405f),new(.7f,.3f,.01f),"0b0d0c");
            _frontBlind=Label(Bus.Coach,"",new(0,2.59f,-5.425f),.0045f,48);_frontBlind.Rotation=new(0,Mathf.Pi,0);
            _rearBlind=Label(Bus.Coach,"",new(0,3.7f,5.415f),.0048f,48);
            _frontBlind.Modulate=_rearBlind.Modulate=new("f2b53a");
        }
        // A free drive carries no service, so the front blind reads NOT IN SERVICE and the rear one is wound blank.
        _frontBlind.Text=HarbourDrive?"NOT IN SERVICE":$"{Route.Number}  {Route.Destination.ToUpper()}";_rearBlind.Text=HarbourDrive?"":Route.Number;
        float fit=Mathf.Min(1,18f/Math.Max(1,_frontBlind.Text.Length)); // long destinations shrink to the blind
        _frontBlind.PixelSize=.0045f*fit;
        foreach(var blind in _sideBlinds){blind.Text=_frontBlind.Text;blind.PixelSize=.0032f*fit;}
    }

    private void PreviewRoute(int index)
    {
        ChoosingFreeDrive=false;_freeDriveGuide=null;
        if(Bus!=null)ResetPassengers();
        RouteIndex=index;Route=Routes[index];StopIndex=0;Passengers=0;Boarding=0;_arrivedAt=null;
        LoadLine(Route);
        if(Bus!=null)BuildStops(Route);
        Hud.ShowRouteMap(Route);
        if(Bus==null)return;
        Bus.Apply(VehicleProfile.Bus); // services run with the bus
        SetBlinds();ShowStops(queues:true);
        _progress=Route.Start;
        Bus.ResetAt(Route.Path.At(Route.Start,Route.LaneAt(Route.Start)),Route.Path.Heading(Route.Start));
        Bus.SetPaused(true);
    }

    private void ResetTrip()
    {
        StopIndex=0;Elapsed=0;StopLog.Clear();
        _tripContacts=Bus.Collisions;_tripRedLights=RedLightCrossings;_tripDistance=Bus.DistanceDriven;
        _tripSpeedingEvents=_speedingEvents;_tripSpeedingPeak=0;_overspeed=default;
    }

    public void BeginRoute(int index)
    {
        Menu=Briefing=false;Paused=MapOpen=HarbourDrive=Complete=Abandoned=false;
        PreviewRoute(index);_pendingRoute=index;
        ResetTrip();
        Bus.SetPhysicsProcess(true);Bus.SetPaused(false);Bus.RestartAudio();
        SetCab(BriefingCab);
        Notice=$"Welcome aboard {Route.Number}. Pull into {Route.Stops[0].Name}, stop and press E.";NoticeTime=9;
    }

    private void FinishRoute(bool abandoned)
    {
        if(abandoned){CancelBoarding();Boarding=0;}
        Complete=true;Abandoned=abandoned;Paused=false;MapOpen=false;_overspeed=default;
        Bus.SetPhysicsProcess(false);
        Bus.StopAudio();
        ShowNotice(abandoned?$"{Route.Number} ended before the terminus.":$"Service complete. Thank you for driving {Route.Number}.");
    }

    private void StartFreeDrive(int drive,bool linCheung=false)
    {
        if(!HasHarbourDrive(drive) || (linCheung && !HasLinCheungWaterfrontDrive))return;
        StartHarbourDrive(drive,linCheung);
    }

    private async void RunMapGuidesCheck()
    {
        void Press(Key key,bool shift=false)
        {
            using var input=new InputEventKey {Pressed=true,PhysicalKeycode=key,Keycode=key,ShiftPressed=shift};
            _UnhandledInput(input);
        }
        void CheckMaps(string name)
        {
            var start=Bus.Position;
            Press(Key.M);
            if(!MapOpen || MapOverview || Hud.GuideOpen || Bus.IsPhysicsProcessing())throw new Exception(name+" local map failed");
            Press(Key.Enter);
            if(!Hud.GuideOpen || Bus.IsPhysicsProcessing())throw new Exception(name+" itinerary failed");
            Press(Key.Enter);
            if(Hud.GuideOpen || !MapOpen)throw new Exception(name+" local map restore failed");
            Press(Key.M,true);
            if(!MapOverview || Bus.IsPhysicsProcessing())throw new Exception(name+" overview failed");
            Press(Key.M,true);
            if(!MapOpen || MapOverview || Bus.IsPhysicsProcessing())throw new Exception(name+" guide restore failed");
            Press(Key.M);
            if(MapOpen || !Bus.IsPhysicsProcessing() || Bus.Position!=start)throw new Exception(name+" map resume failed");
        }
        try
        {
            SelfTest=true;
            CheckAustinSurfaceWarning();
            CheckHarbourRg8Binding();
            await CheckRoaming();
            for(int i=1;i<=DistrictTours.Length;i++)
            {
                ShowRouteSelect();
                Press(Key.Key0+i,true);
                if(ActiveFreeDriveGuide?.Shortcut!=$"F{i}")throw new Exception($"Shift+{i} lost its district circuit");
            }
            var shortcuts=FreeDriveShortcuts.Select(s=>(s.Key,false))
                .Concat(new[]{(Key.Z,true),(Key.Bracketleft,false),(Key.Bracketright,false),(Key.Slash,false),(Key.Backslash,false)});
            int count=0;
            foreach(var (key,shift) in shortcuts)
            {
                ShowRouteSelect();
                Press(key,shift);
                if(!HarbourDrive || ActiveFreeDriveGuide is not {Outward.Length:>1} guide)
                    throw new Exception($"Missing guide for {key}, shift={shift}");
                int sample=key==Key.Slash?ChingCheungLaunchSample:0;
                var forward=(guide.Outward[sample+1]-guide.Outward[sample]).Normalized();
                if(Bus.Position.DistanceTo(guide.Outward[sample])>=3 || (-Bus.GlobalBasis.Z).Dot(forward)<.98f)
                    throw new Exception($"Start position or heading disagrees with {guide.Shortcut} guide");
                CheckMaps(guide.Shortcut);
                Hud.CheckFreeDriveGuideMap(guide);
                count++;
            }
            for(int i=0;i<Routes.Count;i++)
            {
                BeginRoute(i);
                Hud.CheckServiceMarkerSpacing(Route);
                CheckMaps(Route.Number);
            }
            GD.Print($"ANTILA_MAP_GUIDES_OK: {count} free drives and {Routes.Count} services, local, overview and resume");
            QuitGame();
        }
        catch(Exception error){GD.PushError(error.ToString());QuitGame(1);}
    }

    private bool TryFreeDriveShortcut(InputEvent e)
    {
        // A synthetic key event can omit the physical key; real input uses the registered action.
        var fallback=e is InputEventKey {Pressed:true,Echo:false,PhysicalKeycode:Key.None} keyEvent?keyEvent.Keycode:Key.None;
        if(e.IsActionPressed("ching_cheung_westbound",exactMatch:true) || fallback==Key.Slash &&
            e is InputEventKey {AltPressed:false,CtrlPressed:false,ShiftPressed:false,MetaPressed:false})
        {
            if(HasChingCheungDrive)LaunchDrive(ChingCheungDriveName,StartChingCheungDrive);
            return true;
        }
        if(e.IsActionPressed("hing_wah_link") || fallback==Key.Backslash)
        {
            if(HasHingWahLinkDrive)LaunchDrive("Hing Wah Street",StartHingWahLinkDrive);
            return true;
        }
        bool east=e.IsActionPressed("beacon_hill_east") || fallback==Key.Bracketleft;
        if(east || e.IsActionPressed("beacon_hill_west") || fallback==Key.Bracketright)
        {
            if(HasBeaconHillDrives)LaunchDrive(east?"Beacon Hill East":"Beacon Hill West",()=>StartBeaconHillDrive(east));
            return true;
        }
        // Match Shift+1–9 before Godot matches the same digits without modifiers.
        Key circuit=Key.None;
        if(e is InputEventKey {Pressed:true,Echo:false,ShiftPressed:true,AltPressed:false,CtrlPressed:false,MetaPressed:false} shifted)
        {
            var digit=shifted.PhysicalKeycode==Key.None?shifted.Keycode:shifted.PhysicalKeycode;
            if(digit>=Key.Key1 && digit<=Key.Key9)circuit=Key.F1+(digit-Key.Key1);
        }
        foreach(var (action,key,drive) in FreeDriveShortcuts)
            if(circuit!=Key.None ? key==circuit : e.IsActionPressed(action) || fallback==key)
            {
                bool linCheung=drive==StonecuttersDriveIndex && e is InputEventKey {ShiftPressed:true};
                if(HasHarbourDrive(drive) && (!linCheung || HasLinCheungWaterfrontDrive))
                    LaunchDrive(linCheung?"Lin Cheung Road":_harbourRoutes[drive].Name,()=>StartFreeDrive(drive,linCheung));
                return true;
            }
        return false;
    }

    private void LaunchService()=>LaunchDrive($"{Route.Number}    {Route.Name}",()=>BeginRoute(RouteIndex));
    private void MenuInput(InputEvent e)
    {
        if(e.IsActionPressed("mute")){AudioServer.SetBusMute(0,!AudioServer.IsBusMute(0));return;}
        if(e is InputEventKey {Pressed:true,Keycode:Key.F12}){Capture();return;}
        if(Briefing)
        {
            if(e.IsActionPressed("confirm"))LaunchService();
            else if(e.IsActionPressed("pause") || e.IsActionPressed("routes"))Briefing=false;
            else if(e.IsActionPressed("camera"))BriefingCab=!BriefingCab;
            else if(e is InputEventMouseButton {Pressed:true,ButtonIndex:MouseButton.Left} click && Hud.StartButton.HasPoint(Hud.Virtual(click.Position)))LaunchService();
            return;
        }
        if(FreeDriveMenuInput(e))return;
        // The number keys pick a card on the shown page; higher digits belong to free drive shortcuts.
        int first=Hud.FirstCard,shown=Math.Min(Hud.CardsPerPage,Routes.Count-first);
        if(e.IsActionPressed("menu_up"))SelectDriveCard(-1);
        else if(e.IsActionPressed("menu_down"))SelectDriveCard(1);
        else if(e.IsActionPressed("confirm"))Briefing=true;
        else if(TryFreeDriveShortcut(e))return;
        else if(e is InputEventKey {Pressed:true,Echo:false} key && key.Keycode>=Key.Key1 && key.Keycode<Key.Key1+shown)
            PreviewRoute(first+(int)(key.Keycode-Key.Key1));
        else if(e is InputEventMouseButton {Pressed:true,ButtonIndex:MouseButton.Left} click)
        {
            var at=Hud.Virtual(click.Position);
            for(int i=first;i<first+shown;i++)
                if(Hud.RouteCard(i-first).HasPoint(at)){if(!ChoosingFreeDrive && i==RouteIndex)Briefing=true;else PreviewRoute(i);}
        }
    }

    private void UpdateMenuCamera(float dt)
    {
        _menuOrbit+=dt*.09f;
        var focus=Bus.GlobalPosition+Vector3.Up*2.5f;
        var target=focus+new Vector3(Mathf.Sin(_menuOrbit)*30,13,Mathf.Cos(_menuOrbit)*30);
        _cameraSweep.Transform=new(Basis.Identity,focus+Vector3.Up*3);
        _cameraSweep.Motion=target-_cameraSweep.Transform.Origin;
        float fraction=GetWorld3D().DirectSpaceState.CastMotion(_cameraSweep)[0];
        Camera.GlobalPosition=_cameraSweep.Transform.Origin+_cameraSweep.Motion*fraction;
        Camera.LookAt(focus);
    }
}
