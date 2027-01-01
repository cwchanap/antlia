using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

// One franchised route from Data/bus-routes.json. The catalog fields serve the menu; the line is built
// when the route is first selected and the stops and queues when it is first driven, so adding routes
// does not slow loading.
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
    public string Title=>Circular?$"{Name} (circular)":Name;
    public string OperatorName=>Operator=="CTB"?"Citybus":Operator;
    public string Heading=>Name.ToUpper().Replace(" → ","  →  ");
    public int StopCount=>StopNames.Length;

    // Filled by Main.LoadLine.
    public readonly RoutePath Path=new();
    public readonly List<(string Name,string Chinese,float Distance,float Lane,int Passengers)> Stops=new();
    public float Start;
    public int TotalPassengers=>Stops.Sum(s=>s.Passengers);

    // Filled by Main.BuildStops: with the world for the route selected then, else on the first drive.
    // Sites comes from Main.FitStops, which the Nathan Road services need with the world.
    public Node3D? Furniture;
    public readonly List<Node3D> Waiting=new();
    public readonly List<(bool Pole,bool Clear)> Sites=new();
    // How far left of the bay the queue waits. Without clear pavement it stays on the kerb edge.
    public float QueueOffset(int stop)=>Sites[stop].Clear?Sites[stop].Pole?3.3f:3.8f:2.8f;

    // Follow the kerb around the bend into a stop. The absolute lane at the bay
    // can lie several metres off the carriageway farther along the approach.
    public const float BayOffset=.4f;
    public float LaneAt(float distance)
    {
        float pull=0;
        foreach(var stop in Stops)
        {
            float d=distance-stop.Distance;
            if(d< -60 || d>45)continue;
            pull=Mathf.Max(pull,d< -12?Mathf.SmoothStep(-60,-12,d):d>10?1-Mathf.SmoothStep(10,45,d):1);
        }
        return Path.BaseLane(distance)-BayOffset*pull;
    }
}

public partial class Main
{
    public readonly List<ServiceRoute> Routes=new();
    public ServiceRoute Route=null!;
    public int RouteIndex;
    public bool Abandoned;
    public readonly List<(string Name,float Time,float Offset,int Boarded,bool Missed)> StopLog=new();
    private int _tripContacts,_tripRedLights;
    private double _tripDistance;
    public float? BeatenTime {get;private set;} // the best time that the trip just finished has beaten
    private float _progress; // how far along Route the bus was last seen
    private readonly Dictionary<string,int> _harbourRoadIndex=new();
    private readonly List<string[]> _harbourRouteSources=new();
    // The results screen is also checked without a world, so these read a missing bus as untouched.
    public int TripContacts=>(Bus?.Collisions??0)-_tripContacts;
    public int TripRedLights=>RedLightCrossings-_tripRedLights;
    public double TripDistance=>(Bus?.DistanceDriven??0)-_tripDistance;
    public int StopsServed=>StopLog.Count(s=>!s.Missed);
    public int StopsMissed=>StopLog.Count(s=>s.Missed);
    // Mean metres from the bus centre to the stop mark over the stops served, if any were.
    public float? BayAccuracy=>StopLog.Where(s=>!s.Missed).Select(s=>(float?)s.Offset).Average();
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
        ("tiu_keng_leng",Key.F3,TiuKengLengIndex),("po_lam",Key.F4,PoLamIndex),
        ("sai_kung_town",Alt|Key.Key1,SaiKungTownIndex),("hkust",Alt|Key.Key2,HkustIndex),
        ("pak_tam_chung",Alt|Key.Key3,PakTamChungIndex),("pak_sha_wan",Alt|Key.Key4,PakShaWanIndex),
        ("tai_po_market",Alt|Key.Key5,TaiPoMarketIndex),("tai_mei_tuk",Alt|Key.Key6,TaiMeiTukIndex),
        ("tai_wo",Alt|Key.Key7,TaiWoIndex),("pak_shek_kok",Alt|Key.Key8,PakShekKokIndex),
        ("kennedy_town",IslandKeys|Key.Key1,KennedyTownIndex),("north_point",IslandKeys|Key.Key2,NorthPointIndex),
        ("aberdeen",IslandKeys|Key.Key3,AberdeenIndex),("stanley",IslandKeys|Key.Key4,StanleyIndex),
        ("peak_road",IslandKeys|Key.Key5,PeakRoadIndex),("shek_o",IslandKeys|Key.Key6,ShekOIndex),
        ("route_twisk",IslandKeys|Key.Key7,RouteTwiskIndex),("tai_lam",IslandKeys|Key.Key8,TaiLamIndex),
        ("tsing_lung_tau",IslandKeys|Key.Key9,TsingLungTauIndex),("sunny_bay",IslandKeys|Key.Key0,SunnyBayIndex)};
    // The plain digits belong to other drives, so these shortcuts carry the modifier.
    private const Key Alt=(Key)KeyModifierMask.MaskAlt;
    private const Key IslandKeys=Alt|(Key)KeyModifierMask.MaskShift;
    internal static string KeyName(Key key)=>OS.GetKeycodeString(key);
    private static InputEventKey Pressing(Key key,bool shift=false)
        =>new() {Pressed=true,Keycode=key&~IslandKeys,PhysicalKeycode=key&~IslandKeys,ShiftPressed=shift || (key&IslandKeys)==IslandKeys,AltPressed=(key&Alt)!=0};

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
        Listed=Enumerable.Range(0,Routes.Count).ToList();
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
            var any=route.Path.Project(position,facing:forward);
            if(any.Gap>=10 || forward.Dot(route.Path.Forward(any.Distance))<.9f)return near;
            // Facing the wrong way on a leg still to be driven must not skip the bus on to the pass coming back.
            var against=route.Path.Project(position,progress,facing:-forward);
            if(against.Gap<10 && against.Distance<any.Distance)return near;
            near=any;
        }
        progress=near.Distance;
        return near;
    }

    public (float Distance,float Lateral,float Gap) TrackRoute()=>Track(Route,Bus.GlobalPosition,-Bus.GlobalBasis.Z,ref _progress);

    private static bool AtStop(ServiceRoute route,int index,float distance,float lateral,Vector3 position,Vector3 forward)
    {
        var stop=route.Stops[index];
        // A bus off the line can project back onto a bay far behind it and look lined up, so it must be near the mark.
        return position.DistanceTo(route.Path.At(stop.Distance,stop.Lane))<10 &&
            Mathf.Abs(distance-stop.Distance)<7 && Mathf.Abs(lateral-stop.Lane)<1.6f && forward.Dot(route.Path.Forward(stop.Distance))>.94f;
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
        _freeDriveGuide=null;
        if(Bus!=null)ResetPassengers();
        RouteIndex=index;Route=Routes[index];StopIndex=StopPage=0;Passengers=0;Boarding=0;_arrivedAt=null;
        LoadLine(Route);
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
        ClearShift();
        Screen=AppScreen.Driving;Paused=MapOpen=HarbourDrive=Abandoned=false;
        // Stops are built for a drive, not while browsing: placing them is slow. Fitting can move a
        // stop, so it comes before the bus is put at the start.
        LoadLine(Routes[index]);BuildStops(Routes[index]);
        PreviewRoute(index);
        ResetTrip();
        Bus.SetPhysicsProcess(true);Bus.SetPaused(false);Bus.RestartAudio();
        SetCab(StartInCab);
        NoticeTime=0;
    }

    private void FinishRoute(bool abandoned)
    {
        BeatenTime=null;
        if(abandoned){CancelBoarding();Boarding=0;}
        else if(Shift==null)RecordTrip(); // a shift's fares are recorded as they are paid
        Abandoned=abandoned;Paused=false;MapOpen=false;_overspeed=default;ResultStop=0;NoticeTime=0;
        Bus.SetPhysicsProcess(false);
        Bus.StopAudio();
        Screen=AppScreen.Results;
    }

    private void RecordTrip()
    {
        var best=new RouteRecord(Route.Number).Best;
        if(StopsMissed==0 && (int)Elapsed<(int?)best)BeatenTime=best; // in whole seconds, as times are shown
        TripLog.Add(new BusTrip(DateTime.UtcNow,Route.Number,Elapsed,(float)TripDistance,StopsMissed,Passengers,BayAccuracy??0,
            TripSpeedingEvents,TripSpeedingPeak,TripContacts,TripRedLights));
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
            using var input=Pressing(key,shift);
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
            for(int i=1;i<=9;i++)
            {
                ShowScreen(AppScreen.FreeDrive);
                Press(Key.Key0+i,true);
                if(ActiveFreeDriveGuide?.Shortcut!=$"F{i}")throw new Exception($"Shift+{i} lost its district circuit");
            }
            ShowScreen(AppScreen.FreeDrive);
            foreach(var digit in new[]{Key.Key0,Key.Key7,Key.Key8,Key.Key9})
            {
                Press(IslandKeys|digit);
                if(Screen!=AppScreen.FreeDrive)throw new Exception($"{KeyName(IslandKeys|digit)} launched an unrelated drive");
            }
            var shortcuts=FreeDriveShortcuts.Select(s=>(s.Key,false))
                .Concat(new[]{(Key.Z,true),(Key.Bracketleft,false),(Key.Bracketright,false),(Key.Slash,false),(Key.Backslash,false)});
            int count=0;
            foreach(var (key,shift) in shortcuts)
            {
                // [ and ] are vehicle keys on the free drive screen, so those drives start from a stopped drive.
                if(key is Key.Bracketleft or Key.Bracketright)BeginRoute(0);else ShowScreen(AppScreen.FreeDrive);
                Press(key,shift);
                if(!HarbourDrive || ActiveFreeDriveGuide is not {Outward.Length:>1} guide)
                    throw new Exception($"Missing guide for {key}, shift={shift}");
                int sample=key==Key.Slash?ChingCheungLaunchSample:0;
                Vector3 from=guide.Outward[sample],to=guide.Outward[sample+1];
                // The drive starts in the left lane, which on a wide road is more than 3 m from the road's line.
                float room=HarbourRoads.Where(r=>r.Points.Contains(from) && r.Points.Contains(to)).Select(r=>r.Width/2).Append(3).Max();
                if(Bus.Position.DistanceTo(from)>=room || (-Bus.GlobalBasis.Z).Dot((to-from).Normalized())<.98f)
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
        if(Shift!=null)return false; // a shift is left from the pause menu, not by jumping to a guided drive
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
        // Match Alt+Shift+0–9, Shift+1–9 and Alt+1–8 before Godot ignores extra modifiers.
        Key circuit=Key.None;
        if(e is InputEventKey {Pressed:true,Echo:false,CtrlPressed:false,MetaPressed:false} chord && (chord.ShiftPressed || chord.AltPressed))
        {
            var digit=chord.PhysicalKeycode==Key.None?chord.Keycode:chord.PhysicalKeycode;
            if(chord.AltPressed && chord.ShiftPressed)
            {
                if(digit is <Key.Key0 or >Key.Key9)return false;
                circuit=IslandKeys|digit;
            }
            else if(chord.AltPressed && digit is >=Key.Key1 and <=Key.Key8)circuit=Alt|digit;
            else if(chord.ShiftPressed && digit is >=Key.Key1 and <=Key.Key9)circuit=Key.F1+(digit-Key.Key1);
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
}
