using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class Hud : Control
{
    private const string DataCredit="© HKSAR Govt · CSDI · HAD/TD/LandsD/HyD/CEDD/LCSD · 23 Dec 2026";
    public Main Game = null!;
    private readonly SystemFont _font = new() { FontNames = new[] { "Avenir Next", "Noto Sans", "sans-serif" } };
    private readonly Color _paper = new("f4edda"), _muted = new("afc0b8"), _mint = new("95dbc0");
    private readonly Color _panel = new(.047f,.095f,.102f,.94f);
    private SubViewport? _guideInset, _regionalMap;

    public override void _Ready()
    {
        MouseFilter=MouseFilterEnum.Ignore;SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        EnsureRawMapLines();
        _routeMap=CreateMapViewport(RouteMapArea);
        RefreshRouteMap();
        CreateSearchBox();
        GetViewport().SizeChanged+=RefreshMapCanvases;
    }

    // GPS draws local streets directly. Only the regional overview and
    // the inset on a guided drive need whole-map textures.
    internal SubViewport Overview(bool expanded)=>expanded
        ? _regionalMap??=BuildMapRoads(true)
        : _guideInset??=BuildMapRoads(false);

    private void RefreshMapCanvases()
    {
        RefreshRouteMap();
        if(_guideInset!=null)RenderOverview(_guideInset,false);
        if(_regionalMap!=null)RenderOverview(_regionalMap,true);
        if(_plottedFreeDriveGuide!=null)RefreshFreeDriveGuideMap();
    }

    public bool OncomingLaneWarning
    {
        get
        {
            var p=Game.Bus.GlobalPosition;var projection=Game.Map.Project(p);
            float heading=(-Game.Bus.GlobalBasis.Z).Dot(Game.Map.Forward(projection.Distance));
            float lane=projection.Lateral*Mathf.Sign(heading);
            return Game.NoticeTime<=0 && !Game.Complete && Mathf.Abs(heading)>.5f && lane>1 && lane<10 &&
                NearServiceCorridor(projection.Distance,12) && !Game.Map.NearSideRoad(p,12);
        }
    }

    // Lateral projection alone extends the Nathan Road strip beyond its endpoints.
    private bool NearServiceCorridor(float distance,float clearance)
        => Game.Bus.GlobalPosition.DistanceTo(Game.Map.At(distance))<clearance;

    public string ServiceInstruction
    {
        get
        {
            if(Game.Complete)return "";
            var bus=Game.Bus;var route=Game.Route;var projection=Game.TrackRoute();
            var stop=route.Stops[Game.StopIndex];
            float metres=Mathf.Max(0,stop.Distance-projection.Distance);
            string street=TitleCase(route.Path.StreetAt(projection.Distance));
            return !Game.NearRoute(projection.Distance,20) ? $"Exploring • M map • R returns to Route {route.Number}" :
                Game.IsAtStop() ? bus.DoorsOpen ? "Boarding passengers…" : "Stop & press E to open doors" :
                projection.Distance>stop.Distance+7 ? "Stop missed — reverse carefully or press R" :
                $"{metres:0} m   •   "+(street==""?"Follow the route line":$"Keep left on {street}");
        }
    }

    private static Rect2 MapArea(bool expanded)=>expanded?new(135,190,1170,540):new(1106,607,288,218);
    public static Rect2 ExpandedMapArea=>MapArea(true);
    private static readonly Rect2 ExpandedMapPanel=new(80,100,1280,700);
    // The regional overview carries one more footer row than the guide maps.
    private static readonly Rect2 OverviewPanel=ExpandedMapPanel.GrowIndividual(0,0,0,21);
    private const float MapShortcutLeft=112,MapShortcutFirstBaseline=794,MapShortcutSecondBaseline=813;
    private const float MapDistrictShortcutBaseline=752,MapSaiKungShortcutBaseline=773,MapInfillShortcutBaseline=832;
    private const int MapShortcutFontSize=13;

    // Expanded-map stop labels list the terminus first in the empty south-west corner, away from district names and the footer.
    public static Vector2 MapStopLabelAt(int count,int i)=>new(148,560+(count-1-i)*(count>8?20:count>4?22:28));
    private string MapStopLabel(ServiceRoute route,int i)=>Elide($"{route.Number} · {route.Stops[i].Name}",196,13);

    private static readonly (string Label,Vector3 At,Vector2 LabelAt)[] MapDistricts={
        ("KOWLOON CITY",new Vector3(1750,0,-3900),new Vector2(567,529)),
        ("TO KWA WAN",new Vector3(1900,0,-2700),new Vector2(763,570)),
        ("HUNG HOM",new Vector3(1300,0,-1400),new Vector2(628,607)),
        ("WHAMPOA",new Vector3(1850,0,-1100),new Vector2(688,667)),
        ("WONG TAI SIN",new Vector3(1740,0,-5920),new Vector2(575,482)),
        ("SHAM TSENG",new Vector3(-11720,0,-7940),new Vector2(187,429)),
        ("TING KAU",new Vector3(-9400,0,-8260),new Vector2(277,408)),
        ("TSUEN WAN",new Vector3(-6250,0,-8870),new Vector2(355,402)),
        ("KWAI CHUNG",new Vector3(-4630,0,-7300),new Vector2(364,435)),
        ("LAI KING",new Vector3(-4400,0,-6250),new Vector2(396,457)),
        ("MEI FOO",new Vector3(-3500,0,-5100),new Vector2(418,479)),
        ("LAI CHI KOK",new Vector3(-3370,0,-4830),new Vector2(411,502)),
        ("CHEUNG SHA WAN",new Vector3(-2190,0,-4770),new Vector2(389,524)),
        ("SHAM SHUI PO",new Vector3(-1180,0,-4000),new Vector2(415,547)),
        ("TAI KOK TSUI",new Vector3(-1000,0,-2850),new Vector2(410,592)),
        ("WEST KOWLOON",new Vector3(-1420,0,-870),new Vector2(421,644)),
        ("MONG KOK",new Vector3(-300,0,-2930),new Vector2(537,566)),
        ("YAU MA TEI",new Vector3(-140,0,-1940),new Vector2(533,598)),
        ("JORDAN",new Vector3(-70,0,-1110),new Vector2(551,652)),
        ("TSIM SHA TSUI",new Vector3(-180,0,-470),new Vector2(519,673)),
        ("TSIM SHA TSUI EAST",new Vector3(590,0,-460),new Vector2(513,695)),
        ("CROSS-HARBOUR TUNNEL · 1.86 km",new Vector3(975,0,400),new Vector2(664,693)),
        ("CENTRAL",new Vector3(-1700,0,1680),new Vector2(442,706)),
        ("ADMIRALTY",new Vector3(-850,0,1680),new Vector2(514,721)),
        ("WAN CHAI",new Vector3(150,0,1680),new Vector2(630,724)),
        ("CAUSEWAY BAY",new Vector3(1570,0,1680),new Vector2(715,715))};

    private IEnumerable<(string Label,Vector3 At,Vector2 LabelAt)> DistrictLabels()
    {
        foreach(var district in MapDistricts)yield return district;
        if(Game.HasKaiTakDrive)
        {
            yield return ("KAI TAK",new Vector3(2600,0,-3130),new Vector2(643,569));
            yield return ("KAI TAK CRUISE TERMINAL",Game.KaiTakDriveStart,new Vector2(741,643));
        }
        if(Game.HasDiamondHillDrive)
            yield return ("DIAMOND HILL",Game.DiamondHillDriveStart,new Vector2(738,478));
        if(Game.HasChoiHungDrive)
            yield return ("CHOI HUNG",Game.ChoiHungDriveEnd,new Vector2(750,501));
        if(Game.HasKwunTongDrive)
            yield return ("NGAU TAU KOK",Game.KwunTongDriveEnd,new Vector2(767,594));
        if(Game.HasKwunTongTownCentreDrive)
            yield return ("KWUN TONG",new Vector3(5579,0,-1908),new Vector2(766,617));
        if(Game.HasKowloonInfillDrive(Main.WestKowloonInfillIndex))
            yield return ("WEST KOWLOON STATION",new Vector3(-699,0,-1037),new Vector2(425,621));
        if(Game.HasKowloonInfillDrive(Main.TszWanShanInfillIndex))
            yield return ("TSZ WAN SHAN",Game.KowloonInfillDriveStart(Main.TszWanShanInfillIndex),new Vector2(599,459));
        if(Game.HasKowloonInfillDrive(Main.EastKowloonInfillIndex))
            yield return ("KOWLOON BAY",new Vector3(4297,0,-3208),new Vector2(765,546));
        if(Game.HasKowloonInfillDrive(Main.ChoiWanInfillIndex))
            yield return ("CHOI WAN",new Vector3(4287,0,-4465),new Vector2(755,524));
        if(Game.HasShamShuiPoWaterfront)
            yield return ("STONECUTTERS ISLAND",new Vector3(-3550,0,-3550),new Vector2(367,569));
        if(Game.HasShaTinDistrict)
        {
            yield return ("TAI WAI",new Vector3(910,0,-8630),new Vector2(562,414));
            yield return ("SHA TIN",new Vector3(1970,0,-9700),new Vector2(610,366));
            yield return ("FO TAN",new Vector3(1950,0,-11640),new Vector2(623,321));
            yield return ("SCIENCE PARK",new Vector3(4140,0,-14300),new Vector2(641,246));
            yield return ("UNIVERSITY STATION",new Vector3(3933,0,-13178),new Vector2(595,276));
            yield return ("SHA TIN RACECOURSE",new Vector3(3540,0,-11643),new Vector2(730,321));
            yield return ("SHEK MUN",new Vector3(3494,0,-10448),new Vector2(742,357));
            yield return ("SHA TIN WAI",new Vector3(2570,0,-9305),new Vector2(712,402));
            yield return ("WU KAI SHA",new Vector3(7240,0,-15100),new Vector2(842,210));
            yield return ("MA ON SHAN",new Vector3(6020,0,-14400),new Vector2(812,255));
        }
        if(Game.HasSaiKung)
        {
            yield return ("PO LAM",new Vector3(8810,0,-3130),new Vector2(893,557));
            yield return ("HANG HAU",new Vector3(9670,0,-2290),new Vector2(924,579));
            yield return ("TSEUNG KWAN O",new Vector3(8960,0,-1360),new Vector2(937,639));
            yield return ("TIU KENG LENG",new Vector3(8270,0,-1240),new Vector2(897,615));
            yield return ("CROSS BAY LINK",new Vector3(9250,0,240),new Vector2(778,667));
            yield return ("LOHAS PARK",new Vector3(10100,0,-150),new Vector2(934,662));
            yield return ("SAI KUNG TOWN",new Vector3(10550,0,-9850),new Vector2(936,372));
            yield return ("PAK SHA WAN",new Vector3(8930,0,-7690),new Vector2(783,435));
            yield return ("HKUST",new Vector3(9320,0,-4340),new Vector2(908,531));
            yield return ("CLEAR WATER BAY",new Vector3(11810,0,840),new Vector2(972,685));
            yield return ("PAK TAM CHUNG",new Vector3(15400,0,-11580),new Vector2(1077,324));
            yield return ("WONG SHEK",new Vector3(16930,0,-15580),new Vector2(1121,207));
            yield return ("HIGH ISLAND RESERVOIR",new Vector3(18680,0,-8990),new Vector2(997,399));
        }
    }

    // Text boxes on the expanded map: district names, then a route's stop labels; the route check keeps them apart.
    public (Rect2[] Districts,Rect2[] Stops) ExpandedMapLabels(ServiceRoute route,int focus=0)
    {
        Rect2 Box(Vector2 at,string text)=>new(at.X,at.Y-13,_font.GetStringSize(text,HorizontalAlignment.Left,-1,13).X,17);
        var (first,count)=StopWindow(route.Stops.Count,focus);
        return (DistrictLabels().Select(d=>Box(d.LabelAt,d.Label)).ToArray(),
            Enumerable.Range(0,count).Select(i=>Box(MapStopLabelAt(count,i),MapStopLabel(route,first+i))).ToArray());
    }

    private (Vector2 Origin,float Scale) MapTransform(bool expanded)
    {
        var area=MapArea(expanded);
        var bounds=Game.NavigationBounds;
        float scale=Mathf.Min(area.Size.X/bounds.Size.X,area.Size.Y/bounds.Size.Y);
        return (area.GetCenter()-bounds.Size*scale/2-bounds.Position*scale,scale);
    }

    private SubViewport CreateMapViewport(Rect2 area)
    {
        var map=new SubViewport {Size=(Vector2I)area.Size,TransparentBg=true,Disable3D=true,
            RenderTargetUpdateMode=SubViewport.UpdateMode.Disabled};
        AddChild(map);
        return map;
    }

    // Keep the texture but release its canvas after drawing. A dense overview
    // can retain tens of MiB in line commands until the canvas is freed.
    private static void RenderMapOnce(SubViewport map,Action<Control> draw)
    {
        map.RenderTargetUpdateMode=SubViewport.UpdateMode.Once;
        // Selection and resize can change in one frame. The pending callback
        // reads the latest bounds and pixel size when it actually draws.
        var pending=map.GetChildCount()==0?null:map.GetChild<Control>(-1);
        if(pending!=null && !pending.IsQueuedForDeletion())
        {
            pending.QueueRedraw();
            return;
        }
        var canvas=new Control();map.AddChild(canvas);
        canvas.Draw+=()=>
        {
            draw(canvas);
            var retire=new Callable(canvas,Node.MethodName.QueueFree);
            var signal=RenderingServer.SignalName.FramePostDraw;
            if(!RenderingServer.Singleton.IsConnected(signal,retire))
                RenderingServer.Singleton.Connect(signal,retire,(uint)ConnectFlags.OneShot);
        };
    }

    private SubViewport BuildMapRoads(bool expanded)
    {
        var viewport=CreateMapViewport(MapArea(expanded));
        RenderOverview(viewport,expanded);
        return viewport;
    }

    private void RenderOverview(SubViewport viewport,bool expanded)=>
        RenderMapOnce(viewport,canvas=>
        {
            var area=MapArea(expanded);var colors=new[]{new Color("72a9aa"),new Color("526e67"),new Color("d4b26e"),new Color("7ed8dc")};
            var widths=new[]{expanded?1.8f:1.2f,expanded?1.6f:1.5f,expanded?1.35f:1.3f,expanded?3f:2f};
            var pixels=(Vector2)viewport.Size/area.Size;
            canvas.DrawSetTransform(-area.Position*pixels,0,pixels);
            var batches=BuildMapViewGeometry(expanded,viewport.Size);
            for(int i=0;i<batches.Length;i++)if(batches[i].Points.Length>1)
                canvas.DrawMultiline(batches[i].Points,colors[i],widths[i],true);
            var (origin,scale)=MapTransform(expanded);
            DrawMapBridgeMarks(canvas,(origin-area.Position)*pixels,scale*pixels,viewport.Size,
                Mathf.Min(pixels.X,pixels.Y),colors[2]);
        });

    private void Text(string value,float x,float y,int size,Color? color=null)
        => DrawString(_font,new(x,y),value,HorizontalAlignment.Left,-1,size,color??_paper);

    private void Panel(float x,float y,float w,float h)
    {
        var style=new StyleBoxFlat {BgColor=_panel,CornerRadiusTopLeft=5,CornerRadiusTopRight=5,CornerRadiusBottomLeft=5,CornerRadiusBottomRight=5};
        DrawStyleBox(style,new(x,y,w,h));
    }

    private void Chip(string key,string caption,float x,float y)
    {
        DrawRect(new(x,y-19,30,26),new Color(.84f,.90f,.83f,.13f));
        Text(key,x+(key.Length>1?2:8),y,key.Length>1?11:14);
        Text(caption,x+38,y,14,_muted);
    }

    public override void _Draw()
    {
        var viewport=GetViewportRect().Size;
        DrawSetTransform(Vector2.Zero,0,new(viewport.X/1440,viewport.Y/900));
        if(Game.IsLoading){DrawLoading();return;}
        if(Game.Menu){DrawRouteSelect();return;}
        if(Game.Bus==null)return;
        var bus=Game.Bus;
        // Free and guided drives keep no service progress: tracking there would search the whole route every draw.
        var projection=Game.HarbourDrive?default:Game.TrackRoute();
        string street=Game.CurrentStreet();
        Panel(30,28,382,80);
        DrawRect(new(30,28,76,80),Game.HarbourDrive?new Color("c75236"):Game.Route.Color);
        string number=Game.HarbourDrive?"HK":Game.Route.Number;
        int numberSize=Game.HarbourDrive?26:37;
        while(TextWidth(number,numberSize)>66)numberSize--; // "296M" and "81K" do not fit at full size
        TextCentered(number,68,81,numberSize);
        Text(Game.HarbourDrive?(Game.Roaming?"FREE DRIVE":"GUIDED DRIVE"):Game.Route.Area,123,61,22);
        Text(Game.HarbourDrive?"EXPLORE HONG KONG":Elide(Game.Route.Heading,280,13),124,87,13,_muted);
        Panel(1118,28,292,60);
        Text("ANTILA  /  BUS DRIVING",1135,51,16);
        Text("10:24 AM     •     HONG KONG",1135,73,12,_muted);
        if(Game.HarbourDrive)
        {
            var guide=Game.ActiveFreeDriveGuide;
            Panel(30,121,382,95);
            Text(guide==null?"CURRENT STREET":FreeDriveCabLabel(guide),48,149,12,_mint);
            Text(street,48,178,15);
            Text(guide==null?"M  Local map    •    R  Reset    •    Tab  Routes":"M  Local map    •    Then Enter for guide",48,200,14,_muted);
        }
        else if(!Game.Complete)
        {
            var stop=Game.Route.Stops[Game.StopIndex];
            Panel(30,121,382,113);
            Text($"NEXT STOP   {Game.StopIndex+1} / {Game.Route.Stops.Count}",48,149,12,_mint);
            TextFit(stop.Name,48,180,350,25);
            Text(Elide(ServiceInstruction,354,14),48,208,14,_muted);
            if(Game.Boarding>0)
            {
                DrawRect(new(48,221,346,3),new Color("354b48"));
                DrawRect(new(48,221,346*Game.Boarding/4,3),_mint);
            }
        }
        Panel(30,733,278,134);
        var (signal,signalDistance)=Game.NextSignal(bus.GlobalTransform);
        if(signal!=null && !Game.Complete)
        {
            Panel(30,247,382,78);
            for(int i=0;i<3;i++)
            {
                bool on=i==0?signal.Aspect is SignalAspect.Red or SignalAspect.RedAmber:
                    i==1?signal.Aspect is SignalAspect.Amber or SignalAspect.RedAmber:signal.Aspect==SignalAspect.Green;
                DrawCircle(new(53,264+i*22),7,on?new Color(new[]{"ff6551","ffc453","71edac"}[i]):new Color("34423e"));
            }
            string action=signal.Aspect switch {SignalAspect.Green=>"PROCEED IF CLEAR",SignalAspect.Amber=>"STOP IF SAFE",
                SignalAspect.RedAmber=>"WAIT • PREPARE TO GO",_=>"STOP AT THE WHITE LINE"};
            Text(action,76,274,13,_paper);
            Text($"{signalDistance:0} m  •  {signal.Name}",76,304,13,_muted);
        }
        string speed=$"{bus.Kmh:00}";
        Text(speed,48,800,57,Game.Overspeeding?new Color("ff6551"):null);
        // Three digits push the unit along.
        Text("km/h",Mathf.Max(140,56+_font.GetStringSize(speed,HorizontalAlignment.Left,-1,57).X),798,17,_muted);
        int? badge=SpeedLimitBadge;
        if(badge is int speedLimit)
        {
            bool over=Game.Overspeeding;
            DrawCircle(new(262,770),23,over?new Color("ffd084"):_paper);
            DrawArc(new(262,770),23,0,Mathf.Tau,48,over?new Color("ff6551"):new Color("c75236"),over?6:4,true);
            string limit=speedLimit.ToString();
            float width=_font.GetStringSize(limit,HorizontalAlignment.Left,-1,20).X;
            Text(limit,262-width/2,778,20,new Color("253735"));
        }
        Text(bus.Reverse?"R":"D",51,837,23,_mint);
        bool doors=bus.Profile.Doors;
        // A vehicle without doors is only ever off duty, so its name and mode take the door status line.
        Text(doors?bus.DoorStatus:$"{bus.Profile.Name.ToUpperInvariant()}  •  {(Game.Roaming?"FREE DRIVE":"GUIDED DRIVE")}",87,834,12,bus.DoorInterlock?_mint:_muted);
        Text(Game.Roaming?$"{Game.TripDistance/1000:0.00} km driven":Game.HarbourDrive?"Not in service":$"{Game.OnBoard} aboard  /  {Game.Passengers} carried",87,852,12,_muted);
        if(!Game.MapOpen)DrawNavigation(street,false);
        Panel(330,823,722,44);
        Chip("W","Throttle",346,851);Chip("S","Brake",464,851);Chip("A/D","Steer",568,851);
        if(doors)Chip("E","Doors",684,851);
        Chip("C","Camera",doors?788:684,851);Chip("Q","Gear",doors?912:808,851);
        Text("SPACE Handbrake    H Horn    V "+(AudioServer.IsBusMute(0)?"Unmute":"Sound")+"    M Map & free drives    "+(Game.HarbourDrive?"TAB Routes":"TAB End route")+"    R Restart    ESC Pause",382,889,11,_paper);
        if(!Game.HarbourDrive && !Game.Complete && !Game.MapOpen)DrawTurnBanner(projection.Distance);
        if(Game.NoticeTime>0 && !Game.Complete)
        {
            float x=Game.CabView?438:350;
            // The route-free cab has no turn banner. Use that top row so
            // the launch notice leaves overhead directions in view.
            float y=Game.CabView?(Game.HarbourDrive?28:130):753;
            float width=Game.CabView?654:702;
            Panel(x,y,width,50);
            TextFit(Game.Notice,x+20,y+31,width-40,16); // a long terminus name shrinks to stay in the panel
        }
        else if(OncomingLaneWarning)
        {
            Panel(420,757,565,46);
            Text("ONCOMING LANE  —  Drive on the left",459,786,17,new Color("f2b16c"));
        }
        else if(Game.HarbourDrive && Game.NearbyMapLimit() is {} limit)
        {
            Panel(372,757,670,46);
            Text("MAP LIMIT    "+limit,392,786,16,new Color("ffd084"));
        }
        else if(Game.Overspeeding && badge is int overLimit)
        {
            float x=Game.CabView?438:350,y=Game.CabView?130:753;
            Panel(x,y,Game.CabView?654:702,50);
            Text($"OVER THE LIMIT  —  {overLimit} km/h on {TitleCase(street)}",x+20,y+31,16,new Color("f2b16c"));
        }
        Text(DataCredit,31,889,9,_muted);
        if(Game.Complete)DrawResults();
        else if(Game.Paused)
        {
            DrawRect(new(0,0,1440,900),new Color(.03f,.08f,.08f,.65f));
            Panel(460,282,520,302);
            Text("TAKE A BREATHER",495,330,14,_mint);
            Text(Game.HarbourDrive?"Drive paused.":"Service paused.",495,377,32);
            Text($"Your {bus.Profile.Name.ToLowerInvariant()} is safely paused.",495,417,17,_muted);
            Text("ESC   Resume     R   Restart",495,462,19,_paper);
            Text(Game.HarbourDrive?"TAB   Back to route select":$"TAB   End Route {Game.Route.Number} and see your stats",495,496,15,_paper);
            Text("W / S  Throttle / brake     A / D  Steer",495,530,14,_muted);
            Text((doors?"E  Doors    ":"")+"C  Camera    Q  Gear    H  Horn",495,557,14,_muted);
        }
        if(Game.MapOpen)DrawExpandedMap(projection.Distance,street);
    }

    // Free drives have no stops or scoring, so the map leaves the last previewed service off.
    public bool MapShowsService=>!Game.HarbourDrive;
    private bool IsNextStop(int index)=>MapShowsService && !Game.Complete && index==Game.StopIndex;
    internal int? SpeedLimitBadge=>Game.PostedRoadLimit(Game.Bus.GlobalPosition,-Game.Bus.GlobalTransform.Basis.Z);

    private string DistrictConnectionShortcuts(string separator)
    {
        var shortcuts=new List<string>(3);
        if(Game.HasDiamondHillInterchangeDrive)shortcuts.Add("4 Diamond Hill interchange");
        if(Game.HasPrinceEdwardRoadEastDrive)shortcuts.Add("5 Prince Edward Rd East");
        if(Game.HasKwunTongDrive)shortcuts.Add("6 Kwun Tong");
        return string.Join(separator,shortcuts);
    }

    private (string First,string Second) ExpandedMapShortcuts()
    {
        string kaiTak=Game.HasKaiTakDrive?" • F Kai Tak":"";
        string diamondHill=Game.HasDiamondHillDrive?" • G Diamond Hill":"";
        string choiHung=Game.HasChoiHungDrive?" • X Choi Hung":"";
        string stonecutters=Game.HasStonecuttersDrive?" • Z Stonecutters":"";
        string connections=DistrictConnectionShortcuts(" • ");
        if(connections.Length>0)connections=" • "+connections;
        var townCentre=Game.HasKwunTongTownCentreDrive?" • 7 Kwun Tong Centre":"";
        return ("T Tunnel • I Island • J Central • K Nathan • L West • N Lai Chi Kok • B Kwai Chung • U Tsuen Wan"+townCentre,
            "O Coast • P East • Y Wong Tai Sin"+kaiTak+diamondHill+choiHung+stonecutters+connections);
    }

    private string KowloonInfillShortcutRow(string separator)
    {
        var shortcuts=new List<string>(4);
        if(Game.HasKowloonInfillDrive(Main.WestKowloonInfillIndex))shortcuts.Add("8 West Kowloon Station");
        if(Game.HasKowloonInfillDrive(Main.TszWanShanInfillIndex))shortcuts.Add("9 Tsz Wan Shan");
        if(Game.HasKowloonInfillDrive(Main.EastKowloonInfillIndex))shortcuts.Add("0 Kowloon Bay");
        if(Game.HasKowloonInfillDrive(Main.ChoiWanInfillIndex))shortcuts.Add("- Choi Wan");
        return string.Join(separator,shortcuts);
    }

    private string RegionalDriveShortcuts(string separator)
    {
        var shortcuts=new List<string>(4);
        if(Game.HasShaTinDrive)shortcuts.Add(Game.HasBeaconHillDrives?"= Sha Tin":"= Sha Tin via Lion Rock");
        bool shortNames=Game.HasHingWahLinkDrive;
        if(Game.HasLinCheungWaterfrontDrive)shortcuts.Add(shortNames?"Shift+Z Lin Cheung":"Shift+Z Lin Cheung Road");
        if(Game.HasBeaconHillDrives)shortcuts.Add(shortNames?"Beacon Hill [ East ] West":"Beacon Hill  [ East  ] West");
        if(Game.HasHingWahLinkDrive)shortcuts.Add("\\ Hing Wah");
        return string.Join(separator,shortcuts);
    }

    private string NorthernDriveShortcuts()=>string.Join("   ",new[]{
        Game.HasChingCheungDrive?"/ Ching Cheung":"",
        Game.HasSunTinWaiDrive?"[,] Sun Tin Wai":""
    }.Where(s=>s.Length>0));

    private string ExpandedMapNorthernShortcuts()=>string.Join(" • ",
        new[]{KowloonInfillShortcutRow(" • "),RegionalDriveShortcuts(" • "),NorthernDriveShortcuts()}.Where(row=>row.Length>0));

    private const string EasternShortcutRow="F1  Tseung Kwan O     F2  Hang Hau     F3  Cross Bay Link     F4  Po Lam";
    private const string DistrictShortcutRow="F5  Sha Tin Centre     F6  Fo Tan     F7  University Station     F8  Ma On Shan     F9  District loop";
    private static string SaiKungShortcutRow
    {
        get
        {
            string alt=Main.KeyName(Key.Alt); // Option on a Mac
            return $"{alt}+1  Sai Kung Town     {alt}+2  HKUST     {alt}+3  Pak Tam Chung     {alt}+4  Pak Sha Wan";
        }
    }

    internal void CheckExpandedMapFooter()
    {
        var (first,second)=ExpandedMapShortcuts();
        var infill=ExpandedMapNorthernShortcuts();
        float available=ExpandedMapPanel.End.X-MapShortcutLeft-(MapShortcutLeft-ExpandedMapPanel.Position.X);
        void CheckFont(Font font)
        {
            float Width(string value)=>font.GetStringSize(value,HorizontalAlignment.Left,-1,MapShortcutFontSize).X;
            float widest=Mathf.Max(Width(first),Width(second));
            float ascent=font.GetAscent(MapShortcutFontSize),descent=font.GetDescent(MapShortcutFontSize);
            if(widest>available || MapShortcutFirstBaseline+descent>MapShortcutSecondBaseline-ascent ||
                MapShortcutSecondBaseline+descent>OverviewPanel.End.Y)
                throw new InvalidOperationException($"Expanded-map shortcuts do not fit the panel in {font.GetFontName()}");
            GD.Print($"ANTILA_MAP_SHORTCUT_FOOTER_OK: {font.GetFontName()}, widest row {widest:0.#}/{available:0.#} px");
            if(Game.HasShaTinDistrict && font.GetStringSize(DistrictShortcutRow,HorizontalAlignment.Left,-1,14).X>ExpandedMapPanel.End.X-675)
                throw new InvalidOperationException("The Sha Tin shortcuts must fit the regional map");
            if(Game.HasSaiKung && font.GetStringSize(EasternShortcutRow,HorizontalAlignment.Left,-1,14).X>630-MapShortcutLeft)
                throw new InvalidOperationException("The Tseung Kwan O shortcuts must fit the regional map");
            if(Game.HasSaiKung && (font.GetStringSize(SaiKungShortcutRow,HorizontalAlignment.Left,-1,14).X>available ||
                MapDistrictShortcutBaseline+font.GetDescent(14)>MapSaiKungShortcutBaseline-font.GetAscent(14) ||
                MapSaiKungShortcutBaseline+font.GetDescent(14)>MapShortcutFirstBaseline-ascent))
                throw new InvalidOperationException("The Sai Kung shortcuts need their own row on the regional map");
            float longest=Game.FreeDrivePlaces.Max(place=>font.GetStringSize(place,HorizontalAlignment.Left,-1,15).X);
            if(longest>PlaceButton(0).Size.X-35 || PlaceButton(Game.FreeDrivePlaces.Count-1).End.Y>GuidedHintY-16 ||
                Main.FreeDriveVehicles.Any(v=>font.GetStringSize(v.Name,HorizontalAlignment.Left,-1,15).X>VehicleChip(0).Size.X-82 ||
                    font.GetStringSize($"ENTER    Start free drive in a {v.Name.ToLowerInvariant()}",HorizontalAlignment.Left,-1,19).X>FreeStartButton.Size.X-30) ||
                VehicleChip(Main.FreeDriveVehicles.Length-1).End.X>1380 || VehicleChip(0).End.Y>PlaceButton(0).Position.Y ||
                760+font.GetStringSize(GuidedShortcutHint,HorizontalAlignment.Left,-1,13).X>1360 ||
                FreeStartButton.Position.Y<GuidedHintY+28)
                throw new InvalidOperationException($"Free drive picker does not fit in {font.GetFontName()}");
            if(infill.Length>0)
            {
                float extraRow=Width(infill);
                if(extraRow>available || MapShortcutSecondBaseline+descent>MapInfillShortcutBaseline-ascent ||
                    MapInfillShortcutBaseline+descent>OverviewPanel.End.Y+20)
                    throw new InvalidOperationException($"Kowloon infill shortcuts do not fit the expanded map in {font.GetFontName()}");
                GD.Print($"ANTILA_KOWLOON_INFILL_SHORTCUTS_OK: {font.GetFontName()}, map {extraRow:0.#}/{available:0.#} px");
            }
        }
        CheckFont(_font);
        using var fallback=new SystemFont {FontNames=new[]{"DejaVu Sans","sans-serif"}};
        if(fallback.GetFontName()!=_font.GetFontName())CheckFont(fallback);
    }

    private void DrawExpandedMap(float distance,string street)
    {
        if(Game.MapOverview)DrawOverview(distance);
        else if(_showGuide && MapShowsService)DrawServiceGuide(distance);
        else if(_showGuide && Game.ActiveFreeDriveGuide is {} guide)DrawFreeDriveGuide(guide);
        else DrawNavigation(street,true);
    }

    private (string Label,Vector2 LabelAt,float Width,Vector2 From,Vector2 To)[] OverviewCaptions()
    {
        var (origin,scale)=MapTransform(true);
        return DistrictLabels().Select(d=>{
            var point=origin+new Vector2(d.At.X,d.At.Z)*scale;
            float width=_font.GetStringSize(d.Label,HorizontalAlignment.Left,-1,13).X;
            var end=d.LabelAt+new Vector2(d.LabelAt.X<point.X?width+6:-6,-4);
            return (d.Label,d.LabelAt,width,point,end);
        }).ToArray();
    }

    private void DrawOverview(float distance)
    {
        DrawRect(new(0,0,1440,900),new Color(.03f,.08f,.08f,.78f));
        Panel(OverviewPanel.Position.X,OverviewPanel.Position.Y,OverviewPanel.Size.X,OverviewPanel.Size.Y+(Game.HasKowloonInfill?20:0));
        Text("HONG KONG   /   REGIONAL OVERVIEW",112,147,24,_paper);
        Text("M / ESC  Close map • Driving paused",995,146,15,_muted);
        Text("Close the map and stop before using a free-drive shortcut",112,169,13,_muted);
        Text("Shift+M  Local map",995,169,13,_mint);
        var bounds=Game.NavigationBounds;
        var (origin,scale)=MapTransform(true);
        Vector2 Point(Vector3 p)=>origin+new Vector2(p.X,p.Z)*scale;
        Text("N ↑",1292,179,13,_mint);
        var area=MapArea(true);var map=Overview(true);
        var pixels=(Vector2I)(area.Size*GetViewportRect().Size/new Vector2(1440,900)).Ceil();
        if(map.Size!=pixels)
        {
            map.Size=pixels;
            RenderOverview(map,true);
        }
        DrawTextureRect(map.GetTexture(),area,false);
        var path=Game.Route.Path;var stops=Game.Route.Stops;
        if(MapShowsService)
        {
            var line=path.Points.Select(Point).ToArray();
            int reached=path.Along.FindLastIndex(a=>a<distance);
            DrawPolyline(line,new Color("5e897c"),6,true);
            if(reached>0)DrawPolyline(line[..(reached+1)],_mint,3,true);
            var (listed,rows)=StopWindow(stops.Count,Game.StopIndex);
            for(int i=0;i<stops.Count;i++)
            {
                var p=Point(path.At(stops[i].Distance));
                DrawCircle(p,2,i<Game.StopIndex?_mint:_paper);
                if(i<listed || i>=listed+rows)continue;
                var labelAt=MapStopLabelAt(rows,i-listed);var name=MapStopLabel(Game.Route,i);
                // The list lies west of the stops, so the leader leaves from the end of the name.
                DrawLine(p,labelAt+new Vector2(TextWidth(name,13)+6,-4),new Color(.55f,.66f,.62f,.43f),1,true);
                Text(name,labelAt.X,labelAt.Y,13,IsNextStop(i)?_paper:_muted);
            }
        }
        if(Game.ActiveFreeDriveGuide is {} active)
        {
            DrawPolyline(active.Outward.Select(Point).ToArray(),_mint,3,true);
            if(active.Return.Length>1)DrawPolyline(active.Return.Select(Point).ToArray(),FreeDriveReturnColor,2,true);
        }
        var districts=OverviewCaptions();
        foreach(var d in districts)DrawLine(d.From,d.To,new Color(.55f,.66f,.62f,.43f),1,true);
        // Paint the captions over all the leader lines.
        foreach(var (label,labelAt,width,_,_) in districts)
        {
            DrawRect(new(labelAt.X-3,labelAt.Y-13,width+6,17),new Color(_panel,1));
            Text(label,labelAt.X,labelAt.Y,13,_muted);
        }
        Text($"{bounds.Size.X/1000:0.00} km east–west  ×  {bounds.Size.Y/1000:0.00} km north–south",612,146,14,_muted);
        var (first,second)=ExpandedMapShortcuts();
        if(Game.HasShaTinDistrict)Text(DistrictShortcutRow,650,MapDistrictShortcutBaseline,14,_mint);
        if(Game.HasSaiKung)Text(EasternShortcutRow,MapShortcutLeft,MapDistrictShortcutBaseline,14,_mint);
        if(Game.HasSaiKung)Text(SaiKungShortcutRow,MapShortcutLeft,MapSaiKungShortcutBaseline,14,_mint);
        Text(first,MapShortcutLeft,MapShortcutFirstBaseline,MapShortcutFontSize,_mint);
        Text(second,MapShortcutLeft,MapShortcutSecondBaseline,MapShortcutFontSize,_mint);
        if(Game.HasKowloonInfill)Text(ExpandedMapNorthernShortcuts(),MapShortcutLeft,MapInfillShortcutBaseline,MapShortcutFontSize,_mint);
        var bus=Point(Game.Bus.GlobalPosition);
        DrawMapBus(bus);
    }

    private void DrawMapBus(Vector2 bus)
    {
        DrawCircle(bus,9,_panel);
        float yaw=Game.Bus.Rotation.Y;
        var f=new Vector2(-Mathf.Sin(yaw),-Mathf.Cos(yaw));
        var r=new Vector2(-f.Y,f.X);
        DrawColoredPolygon(new[]{bus+f*10,bus-f*6+r*6,bus-f*6-r*6},new Color("ffd084"));
    }
}
