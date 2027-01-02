using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class Hud : Control
{
    private const string DataCredit="© HKSAR Govt · CSDI · HAD/TD/LandsD/HyD/CEDD/LCSD · 1 Jan 2027";
    public Main Game = null!;
    public readonly UiKit Kit=new();
    private Font _font=>Kit.Font;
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

    // The roads fill the height of the overview. Its names also use the margin east of them.
    private static Rect2 MapArea(bool expanded)=>expanded?new(135,190,966,540):new(1106,607,288,218);
    public static readonly Rect2 ExpandedMapArea=new(135,190,1170,540);
    private static readonly Rect2 ExpandedMapPanel=new(80,100,1280,700);
    // The regional overview carries three more footer rows than the guide maps.
    private static readonly Rect2 OverviewPanel=ExpandedMapPanel.GrowIndividual(0,0,0,66);
    private const float MapDistrictShortcutBaseline=746,MapSaiKungShortcutBaseline=769,MapTaiPoShortcutBaseline=792,MapTuenMunShortcutBaseline=815;
    private const float MapShortcutLeft=112,MapShortcutFirstBaseline=838,MapShortcutSecondBaseline=858;
    // Rows sit 20 apart, 21 in the larger size: Cabin with its Chinese fallback stands that tall.
    private const float MapInfillShortcutBaseline=878;
    private const int MapShortcutFontSize=13;

    // Expanded-map stop labels list the terminus first in the empty south-west corner, away from district names and the footer.
    public static Vector2 MapStopLabelAt(int count,int i)=>new(148,560+(count-1-i)*(count>8?20:count>4?22:28));
    private string MapStopLabel(ServiceRoute route,int i)=>Elide($"{route.Number} · {route.Stops[i].Name}",196,13);

    private static readonly (string Label,Vector3 At,Vector2 LabelAt)[] MapDistricts={
        ("KOWLOON CITY",new Vector3(1750,0,-3900),new Vector2(687,386)),
        ("TO KWA WAN",new Vector3(1900,0,-2700),new Vector2(690,446)),
        ("HUNG HOM",new Vector3(1300,0,-1400),new Vector2(660,560)),
        ("WHAMPOA",new Vector3(1850,0,-1100),new Vector2(714,549)),
        ("WONG TAI SIN",new Vector3(1740,0,-5920),new Vector2(689,406)),
        ("SHAM TSENG",new Vector3(-11720,0,-7940),new Vector2(477,421)),
        ("TING KAU",new Vector3(-9400,0,-8260),new Vector2(423,391)),
        ("TSUEN WAN",new Vector3(-6250,0,-8870),new Vector2(554,399)),
        ("KWAI CHUNG",new Vector3(-4630,0,-7300),new Vector2(553,353)),
        ("LAI KING",new Vector3(-4400,0,-6250),new Vector2(551,374)),
        ("MEI FOO",new Vector3(-3500,0,-5100),new Vector2(632,466)),
        ("LAI CHI KOK",new Vector3(-3370,0,-4830),new Vector2(586,473)),
        ("CHEUNG SHA WAN",new Vector3(-2190,0,-4770),new Vector2(318,484)),
        ("SHAM SHUI PO",new Vector3(-1180,0,-4000),new Vector2(583,493)),
        ("TAI KOK TSUI",new Vector3(-1000,0,-2850),new Vector2(558,518)),
        ("WEST KOWLOON",new Vector3(-1420,0,-870),new Vector2(503,559)),
        ("MONG KOK",new Vector3(-300,0,-2930),new Vector2(644,528)),
        ("YAU MA TEI",new Vector3(-140,0,-1940),new Vector2(662,678)),
        ("JORDAN",new Vector3(-70,0,-1110),new Vector2(673,525)),
        ("TSIM SHA TSUI",new Vector3(-180,0,-470),new Vector2(661,699)),
        ("TSIM SHA TSUI EAST",new Vector3(590,0,-460),new Vector2(941,664)),
        ("CROSS-HARBOUR TUNNEL · 1.86 km",new Vector3(975,0,400),new Vector2(971,689)),
        ("CENTRAL",new Vector3(-1700,0,1680),new Vector2(573,570)),
        ("ADMIRALTY",new Vector3(-850,0,1680),new Vector2(585,591)),
        ("WAN CHAI",new Vector3(150,0,1680),new Vector2(661,622)),
        ("CAUSEWAY BAY",new Vector3(1570,0,1680),new Vector2(791,699))};

    private IEnumerable<(string Label,Vector3 At,Vector2 LabelAt)> DistrictLabels()
    {
        foreach(var district in MapDistricts)yield return district;
        if(Game.HasKaiTakDrive)
        {
            yield return ("KAI TAK",new Vector3(2600,0,-3130),new Vector2(714,423));
            yield return ("KAI TAK CRUISE TERMINAL",new Vector3(4051,0,-1510),new Vector2(1091,541));
        }
        if(Game.HasDiamondHillDrive)
            yield return ("DIAMOND HILL",new Vector3(2954,0,-5124),new Vector2(881,399));
        if(Game.HasChoiHungDrive)
            yield return ("CHOI HUNG",Game.ChoiHungDriveEnd,new Vector2(791,454));
        if(Game.HasKwunTongDrive)
            yield return ("NGAU TAU KOK",Game.KwunTongDriveEnd,new Vector2(1121,494));
        if(Game.HasKwunTongTownCentreDrive)
            yield return ("KWUN TONG",new Vector3(5579,0,-1908),new Vector2(911,529));
        if(Game.HasKowloonInfillDrive(Main.WestKowloonInfillIndex))
            yield return ("WEST KOWLOON STATION",new Vector3(-699,0,-1037),new Vector2(558,538));
        if(Game.HasKowloonInfillDrive(Main.TszWanShanInfillIndex))
            yield return ("TSZ WAN SHAN",new Vector3(2624,0,-6179),new Vector2(941,364));
        if(Game.HasKowloonInfillDrive(Main.EastKowloonInfillIndex))
            yield return ("KOWLOON BAY",new Vector3(4297,0,-3208),new Vector2(1001,474));
        if(Game.HasKowloonInfillDrive(Main.ChoiWanInfillIndex))
            yield return ("CHOI WAN",new Vector3(4287,0,-4465),new Vector2(1001,444));
        if(Game.HasShamShuiPoWaterfront)
            yield return ("STONECUTTERS ISLAND",new Vector3(-3550,0,-3550),new Vector2(318,505));
        if(Game.HasShaTinDistrict)
        {
            yield return ("TAI WAI",new Vector3(910,0,-8630),new Vector2(660,426));
            yield return ("SHA TIN",new Vector3(1970,0,-9700),new Vector2(697,357));
            yield return ("FO TAN",new Vector3(1950,0,-11640),new Vector2(632,366));
            yield return ("SCIENCE PARK",new Vector3(4140,0,-14300),new Vector2(761,294));
            yield return ("UNIVERSITY STATION",new Vector3(3933,0,-13178),new Vector2(704,314));
            yield return ("SHA TIN RACECOURSE",new Vector3(3540,0,-11643),new Vector2(711,334));
            yield return ("SHEK MUN",new Vector3(3494,0,-10448),new Vector2(791,369));
            yield return ("SHA TIN WAI",new Vector3(2570,0,-9305),new Vector2(739,399));
            yield return ("WU KAI SHA",new Vector3(7240,0,-15100),new Vector2(821,319));
            yield return ("MA ON SHAN",new Vector3(6020,0,-14400),new Vector2(791,344));
        }
        if(Game.HasSaiKung)
        {
            yield return ("PO LAM",new Vector3(8810,0,-3130),new Vector2(926,494));
            yield return ("HANG HAU",new Vector3(9670,0,-2290),new Vector2(1016,514));
            yield return ("TSEUNG KWAN O",new Vector3(8960,0,-1360),new Vector2(1121,564));
            yield return ("TIU KENG LENG",new Vector3(8270,0,-1240),new Vector2(941,569));
            yield return ("CROSS BAY LINK",new Vector3(9250,0,240),new Vector2(1091,624));
            yield return ("LOHAS PARK",new Vector3(10100,0,-150),new Vector2(1001,594));
            yield return ("SAI KUNG TOWN",new Vector3(10550,0,-9850),new Vector2(941,339));
            yield return ("PAK SHA WAN",new Vector3(8930,0,-7690),new Vector2(851,424));
            yield return ("HKUST",new Vector3(9320,0,-4340),new Vector2(941,464));
            yield return ("CLEAR WATER BAY",new Vector3(11810,0,840),new Vector2(1121,649));
            yield return ("PAK TAM CHUNG",new Vector3(15400,0,-11580),new Vector2(1001,389));
            yield return ("WONG SHEK",new Vector3(16930,0,-15580),new Vector2(971,314));
            yield return ("HIGH ISLAND RESERVOIR",new Vector3(18680,0,-8990),new Vector2(1001,414));
        }
        if(Game.HasHongKongIsland)
        {
            yield return ("KENNEDY TOWN",new Vector3(-4710,0,1410),new Vector2(493,581));
            yield return ("THE PEAK",new Vector3(-2347,0,2650),new Vector2(564,611));
            yield return ("POK FU LAM",new Vector3(-4180,0,3120),new Vector2(530,636));
            yield return ("ABERDEEN",new Vector3(-1670,0,5270),new Vector2(615,645));
            yield return ("AP LEI CHAU",new Vector3(-1760,0,5880),new Vector2(571,668));
            yield return ("REPULSE BAY",new Vector3(2530,0,6500),new Vector2(651,724));
            yield return ("STANLEY",new Vector3(4140,0,8200),new Vector2(731,723));
            yield return ("NORTH POINT",new Vector3(3000,0,350),new Vector2(881,619));
            yield return ("HAPPY VALLEY",new Vector3(1100,0,2660),new Vector2(761,724));
            yield return ("SHAU KEI WAN",new Vector3(6060,0,1550),new Vector2(911,644));
            yield return ("CHAI WAN",new Vector3(7010,0,3120),new Vector2(1001,714));
            yield return ("TAI TAM",new Vector3(4910,0,5250),new Vector2(761,644));
            yield return ("SHEK O",new Vector3(8270,0,7180),new Vector2(821,674));
        }
        if(Game.HasTaiPo)
        {
            yield return ("TAI PO MARKET",new Vector3(-195,0,-16924),new Vector2(581,289));
            yield return ("TAI WO",new Vector3(-1330,0,-17780),new Vector2(626,259));
            yield return ("TAI PO INDUSTRIAL ESTATE",new Vector3(1182,0,-17890),new Vector2(641,209));
            yield return ("TAI MEI TUK",new Vector3(6254,0,-19554),new Vector2(806,269));
            yield return ("PLOVER COVE RESERVOIR",new Vector3(8300,0,-19000),new Vector2(821,244));
            yield return ("BRIDE'S POOL",new Vector3(7309,0,-21191),new Vector2(821,219));
            yield return ("LAM TSUEN",new Vector3(-3053,0,-17941),new Vector2(564,268));
            yield return ("PAK SHEK KOK",new Vector3(3738,0,-14881),new Vector2(641,234));
            yield return ("HOI HA",new Vector3(15300,0,-17900),new Vector2(941,269));
        }
        if(Game.HasTsuenWanDistrict)
        {
            yield return ("TAI MO SHAN",new Vector3(-4928,0,-12832),new Vector2(528,332));
            yield return ("SHEK KONG",new Vector3(-7000,0,-15194),new Vector2(541,309));
            yield return ("TAI LAM CHUNG",new Vector3(-15200,0,-9900),new Vector2(428,280));
            yield return ("TSING LUNG TAU",new Vector3(-13202,0,-7388),new Vector2(298,442));
            yield return ("MA WAN",new Vector3(-11500,0,-5900),new Vector2(403,451));
            yield return ("TSING MA BRIDGE",new Vector3(-10200,0,-6000),new Vector2(453,472));
            yield return ("TSING YI",new Vector3(-8000,0,-6300),new Vector2(515,451));
            yield return ("SUNNY BAY",new Vector3(-14886,0,-4213),new Vector2(418,493));
        }
        if(Game.HasTuenMun)
        {
            yield return ("TUEN MUN",new Vector3(-20309,0,-10958),new Vector2(343,337));
            yield return ("LAM TEI",new Vector3(-19611,0,-13674),new Vector2(368,358));
            yield return ("HUNG SHUI KIU",new Vector3(-18900,0,-15300),new Vector2(358,310));
            yield return ("SIU LAM",new Vector3(-16500,0,-7900),new Vector2(368,430));
            yield return ("LUNG KWU TAN",new Vector3(-25997,0,-10622),new Vector2(248,385));
            yield return ("TUEN MUN FERRY PIER",new Vector3(-21195,0,-8680),new Vector2(313,406));
            yield return ("CHEK LAP KOK TUNNEL",new Vector3(-22300,0,-5500),new Vector2(303,463));
        }
    }

    // Text boxes on the expanded map: district names, then a route's stop labels; the route check keeps them apart.
    public (Rect2[] Districts,Rect2[] Stops) ExpandedMapLabels(ServiceRoute route,int focus=0)
    {
        Rect2 Box(Vector2 at,string text)=>new(at.X,at.Y-13,_font.Width(text,13),17);
        var (first,count)=StopWindow(route.Stops.Count,focus);
        return (OverviewCaptions().Select(d=>Box(d.LabelAt,d.Label)).ToArray(),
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
        var map=new SubViewport {Size=(Vector2I)area.Size,Disable3D=true,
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
            canvas.DrawRect(new(Vector2.Zero,map.Size),Colors.White); // soft road edges must blend into the card's white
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
            var area=MapArea(expanded);var colors=MapInks;
            var widths=OverviewWidths(expanded);
            var pixels=(Vector2)viewport.Size/area.Size;
            canvas.DrawSetTransform(-area.Position*pixels,0,pixels);
            var batches=BuildMapViewGeometry(expanded,viewport.Size);
            for(int i=0;i<batches.Length;i++)DrawMapStrokes(canvas,batches[i].Points,colors[i],widths[i]);
            var (origin,scale)=MapTransform(expanded);
            DrawMapBridgeMarks(canvas,(origin-area.Position)*pixels,scale*pixels,viewport.Size,
                Mathf.Min(pixels.X,pixels.Y),colors[2]);
        });

    // Grey roads on white: coast, side streets, main streets and tunnels.
    private static readonly Color[] MapInks={UiKit.Sea,UiKit.Road,UiKit.Pending,new("9aa3af")};
    private static float[] OverviewWidths(bool expanded)=>new[]{expanded?3.5f:2.5f,1f,expanded?1.15f:1.2f,expanded?2.2f:1.6f};

    private void Text(string value,float x,float y,int size,Color? color=null)=>this.Print(_font,value,x,y,size,color??UiKit.Ink);
    private void Bold(string text,float x,float y,int size,Color? color=null)=>this.Print(Kit.Bold,text,x,y,size,color??UiKit.Ink);
    private void BoldCentered(string text,float middle,float y,int size,Color? color=null)=>
        this.PrintCentred(Kit.Bold,text,middle,y,size,color??UiKit.Ink);
    // The pointer in HUD units, for the hover look of the drawn controls.
    private bool Hot(Rect2 area)=>area.HasPoint(Virtual(GetViewport().GetMousePosition()));
    private void DrawPaper()=>DrawRect(new(0,0,1440,900),UiKit.Paper);

    // The white sheet of the maps opened over a drive.
    private void DrawSheet(Rect2 sheet)
    {
        DrawRect(new(0,0,1440,900),new Color(UiKit.Paper,.93f));
        this.Plate(sheet,20);
    }

    public override void _Draw()
    {
        var viewport=GetViewportRect().Size;
        DrawSetTransform(Vector2.Zero,0,new(viewport.X/1440,viewport.Y/900));
        if(Game.IsLoading){DrawLoading();return;}
        switch(Game.Screen)
        {
            // The control screens draw over this paper and water.
            case AppScreen.Main:
                DrawPaper();
                this.Fill(UiKit.Sea,new(0,812),new(80,772),new(560,772),new(650,862),new(1440,862),new(1440,900),new(0,900));
                this.Fill(UiKit.Sea,new(1330,0),new(1440,0),new(1440,250),new(1370,180));
                break;
            case AppScreen.Lobby:
                DrawPaper();
                // Two harbour strips between the three choices.
                foreach(float x in new[]{480f,960f})
                    this.Fill(UiKit.Sea,new(x-24,0),new(x+24,0),new(x+24,250),new(x+8,266),new(x+8,634),new(x+24,650),new(x+24,900),
                        new(x-24,900),new(x-24,650),new(x-8,634),new(x-8,266),new(x-24,250));
                break;
            case AppScreen.Config or AppScreen.Stats:DrawPaper();break;
            case AppScreen.Routes:DrawRouteList();break;
            case AppScreen.Briefing:DrawBriefing(Game.Route);break;
            case AppScreen.FreeDrive:DrawFreeDrive();break;
            case AppScreen.Taxi:DrawTaxiRank();break;
            default:DrawDrive();return;
        }
        this.PrintRight(_font,DataCredit,1412,890,13,UiKit.Muted); // on every screen before the drive
    }

    // Free drives have no stops or scoring, so the map leaves the last previewed service off.
    public bool MapShowsService=>!Game.HarbourDrive;
    private bool IsNextStop(int index)=>MapShowsService && !Game.Complete && index==Game.StopIndex;
    internal int? SpeedLimitBadge=>Game.VehicleRoadLimit();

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
    // The key reads Option on a Mac.
    private static string SaiKungShortcutRow=>$"{Main.KeyName(Key.Alt)}   1 Sai Kung Town   2 HKUST   3 Pak Tam Chung   4 Pak Sha Wan";
    private static string IslandShortcutRow=>$"{Main.KeyName(Key.Alt)}+Shift   1 Kennedy Town   2 North Point   3 Aberdeen   4 Stanley   5 Stubbs Road   6 Chai Wan";
    private static string TsuenWanShortcutRow=>$"{Main.KeyName(Key.Alt)}+Shift   7 Route Twisk   8 Tai Lam Tunnel   9 Tsing Lung Tau   0 Sunny Bay";
    private static string TaiPoShortcutRow=>$"{Main.KeyName(Key.Alt)}   5 Tai Po Market   6 Tai Mei Tuk   7 Tai Wo   8 Pak Shek Kok";
    private static string TuenMunShortcutRow=>$"{Main.KeyName(Key.Alt)}   9 Tuen Mun   0 Lam Tei   - Tuen Mun Ferry Pier   = Chek Lap Kok Link";

    internal void CheckExpandedMapFooter()
    {
        var (first,second)=ExpandedMapShortcuts();
        var infill=ExpandedMapNorthernShortcuts();
        float available=ExpandedMapPanel.End.X-MapShortcutLeft-(MapShortcutLeft-ExpandedMapPanel.Position.X);
        void CheckFont(Font font)
        {
            float Width(string value)=>font.GetStringSize(value,HorizontalAlignment.Left,-1,MapShortcutFontSize).X;
            CheckOverviewLabels(font);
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
            if(Game.HasTaiPo && (new[]{SaiKungShortcutRow,TaiPoShortcutRow,TuenMunShortcutRow}.Any(row=>font.GetStringSize(row,HorizontalAlignment.Left,-1,14).X>available) ||
                MapDistrictShortcutBaseline+font.GetDescent(14)>MapSaiKungShortcutBaseline-font.GetAscent(14) ||
                MapSaiKungShortcutBaseline+font.GetDescent(14)>MapTaiPoShortcutBaseline-font.GetAscent(14) ||
                MapTaiPoShortcutBaseline+font.GetDescent(14)>MapTuenMunShortcutBaseline-font.GetAscent(14) ||
                MapTuenMunShortcutBaseline+font.GetDescent(14)>MapShortcutFirstBaseline-ascent))
                throw new InvalidOperationException("The Sai Kung, Tai Po and Tuen Mun shortcuts need their own rows on the regional map");
            if(Game.HasHongKongIsland && (new[]{IslandShortcutRow,TsuenWanShortcutRow}.Any(row=>font.GetStringSize(row,HorizontalAlignment.Left,-1,14).X>688) ||
                new[]{SaiKungShortcutRow,TaiPoShortcutRow}.Any(row=>font.GetStringSize(row,HorizontalAlignment.Left,-1,14).X>510)))
                throw new InvalidOperationException("Shortcuts that share a row overlap or leave the map");
            var bold=font==_font?Kit.Bold:font; // the picker's labels are bold
            float longest=Game.FreeDrivePlaces.Max(place=>bold.Width(place,19));
            if(longest>PlaceButton(0).Size.X-6 || PlaceButton(Game.FreeDrivePlaces.Count-1).End.Y>GuidedHintY-16 ||
                Main.FreeDriveVehicles.Any(v=>bold.Width($"{VehicleLabel(v)} {v.TopKmh:0}",19)>VehicleChip(0).Size.X-16) ||
                font.GetStringSize(GuidedHint,HorizontalAlignment.Left,-1,15).X>FreeStartButton.Position.X-92 ||
                VehicleChip(Main.FreeDriveVehicles.Length-1).End.X>FreeCardArea.Position.X-10 || VehicleChip(0).End.Y>PlaceButton(0).Position.Y ||
                PlaceButton(3).End.X>FreeCardArea.Position.X-10 || FreeCardArea.End.Y>FreeStartButton.Position.Y)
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

    private (string Label,Vector2 LabelAt,float Width,Vector2 From,Vector2 To)[] OverviewCaptions(Font? font=null)
    {
        var (origin,scale)=MapTransform(true);
        return DistrictLabels().Select(d=>{
            var point=origin+new Vector2(d.At.X,d.At.Z)*scale;
            float width=(font??_font).GetStringSize(d.Label,HorizontalAlignment.Left,-1,13).X;
            // Pin the edge nearest the district. A wider fallback font grows away from the map.
            bool left=d.LabelAt.X<point.X;
            var text=left?d.LabelAt-Vector2.Right*width:d.LabelAt;
            var end=d.LabelAt+new Vector2(left?6:-6,-4);
            return (d.Label,text,width,point,end);
        }).ToArray();
    }

    private static Rect2 CaptionBox(Vector2 at,float width)=>new(at.X-3,at.Y-13,width+6,17);

    private void CheckOverviewLabels(Font font)
    {
        var labels=OverviewCaptions(font);
        foreach(var label in labels)
        {
            var box=CaptionBox(label.LabelAt,label.Width);
            if(!ExpandedMapArea.Encloses(box))throw new InvalidOperationException($"Regional map clips {label.Label} in {font.GetFontName()}");
            foreach(var other in labels)
            {
                if(label.Label==other.Label)continue;
                bool Crosses(Vector2 a,Vector2 b)=>Geometry2D.SegmentIntersectsSegment(other.From,other.To,a,b).VariantType!=Variant.Type.Nil;
                // A line passing through a rectangle crosses at least one diagonal unless it ends inside.
                if(box.GrowIndividual(0,3,0,3).Intersects(CaptionBox(other.LabelAt,other.Width)) || box.HasPoint(other.From) || box.HasPoint(other.To) ||
                    Crosses(box.Position,box.End) || Crosses(new(box.Position.X,box.End.Y),new(box.End.X,box.Position.Y)) ||
                    Crosses(label.From,label.To))
                    throw new InvalidOperationException($"Regional map conflict between {label.Label} and {other.Label} in {font.GetFontName()}");
            }
        }
        GD.Print($"ANTILA_OVERVIEW_LABELS_OK: {labels.Length} clear captions and leader lines in {font.GetFontName()}");
    }

    // The region's roads at the window's own resolution.
    private Texture2D RegionalMap()
    {
        var map=Overview(true);
        var pixels=(Vector2I)(MapArea(true).Size*GetViewportRect().Size/new Vector2(1440,900)).Ceil();
        if(map.Size!=pixels)
        {
            map.Size=pixels;
            RenderOverview(map,true);
        }
        return map.GetTexture();
    }

    // The middle of the regional map on another screen's card, and where a place falls on it. It needs no drive.
    internal void PaintRegion(CanvasItem canvas,Rect2 card)
    {
        var map=RegionalMap();var part=RegionPart(card);var pixels=map.GetSize()/MapArea(true).Size;
        canvas.DrawTextureRectRegion(map,card,new((part.Position-MapArea(true).Position)*pixels,part.Size*pixels));
    }
    internal Vector2 RegionPoint(Vector3 place,Rect2 card)
    {
        var (origin,scale)=MapTransform(true);var part=RegionPart(card);
        return card.Position+(origin+Flat(place)*scale-part.Position)*card.Size/part.Size;
    }
    private static Rect2 RegionPart(Rect2 card)
    {
        var size=card.Size*MapArea(true).Size.Y/card.Size.Y;
        return new(MapArea(true).GetCenter()-size/2,size);
    }

    private void DrawOverview(float distance)
    {
        DrawSheet(new(OverviewPanel.Position,OverviewPanel.Size+new Vector2(0,Game.HasKowloonInfill?20:0)));
        Bold("HONG KONG   /   REGIONAL OVERVIEW",112,147,24);
        Text("M / ESC  Close map • Driving paused",995,146,15,UiKit.Muted);
        // A shift has no free-drive shortcuts: it is left from the pause menu.
        bool shortcuts=Game.Shift==null;
        if(shortcuts)Text("Close the map and stop before using a free-drive shortcut",112,169,13,UiKit.Muted);
        Text("Shift+M  Local map",995,169,13,UiKit.Blue);
        var bounds=Game.NavigationBounds;
        var (origin,scale)=MapTransform(true);
        Vector2 Point(Vector3 p)=>origin+new Vector2(p.X,p.Z)*scale;
        Bold("N ↑",1292,179,13);
        DrawTextureRect(RegionalMap(),MapArea(true),false);
        var path=Game.Route.Path;var stops=Game.Route.Stops;
        var leader=new Color(UiKit.Muted,.32f);
        if(MapShowsService)
        {
            var line=path.Points.Select(Point).ToArray();
            int reached=path.Along.FindLastIndex(a=>a<distance);
            this.Trace(Colors.White,9,line);
            this.Trace(Game.Route.Color,5,line);
            if(reached>0)DrawPolyline(line[..(reached+1)],Colors.White,1.6f,true); // the stretch already driven
            var (listed,rows)=StopWindow(stops.Count,Game.StopIndex);
            for(int i=0;i<stops.Count;i++)
            {
                var p=Point(path.At(stops[i].Distance));
                this.Station(p,IsNextStop(i)?5:2.6f,UiKit.Ink,1.6f,IsNextStop(i)?UiKit.Yellow:null);
                if(i<listed || i>=listed+rows)continue;
                var labelAt=MapStopLabelAt(rows,i-listed);var name=MapStopLabel(Game.Route,i);
                // The list lies west of the stops, so the leader leaves from the end of the name.
                DrawLine(p,labelAt+new Vector2(TextWidth(name,13)+6,-4),leader,1,true);
                Text(name,labelAt.X,labelAt.Y,13,IsNextStop(i)?UiKit.Ink:UiKit.Muted);
            }
        }
        if(Game.ActiveFreeDriveGuide is {} active)
        {
            this.Trace(UiKit.Blue,3.5f,active.Outward.Select(Point).ToArray());
            if(active.Return.Length>1)this.Trace(FreeDriveReturnColor,2,active.Return.Select(Point).ToArray());
        }
        var districts=OverviewCaptions();
        foreach(var d in districts)DrawLine(d.From,d.To,leader,1,true);
        // Paint the captions over all the leader lines.
        foreach(var (label,labelAt,width,_,_) in districts)
        {
            DrawRect(CaptionBox(labelAt,width),Colors.White);
            Text(label,labelAt.X,labelAt.Y,13,UiKit.Muted);
        }
        Text($"{bounds.Size.X/1000:0.00} km east–west  ×  {bounds.Size.Y/1000:0.00} km north–south",612,146,14,UiKit.Muted);
        if(shortcuts)
        {
            var (first,second)=ExpandedMapShortcuts();
            if(Game.HasShaTinDistrict)Text(DistrictShortcutRow,650,MapDistrictShortcutBaseline,14);
            if(Game.HasSaiKung)Text(EasternShortcutRow,MapShortcutLeft,MapDistrictShortcutBaseline,14);
            if(Game.HasSaiKung)Text(SaiKungShortcutRow,MapShortcutLeft,MapSaiKungShortcutBaseline,14);
            if(Game.HasTaiPo)Text(TaiPoShortcutRow,MapShortcutLeft,MapTaiPoShortcutBaseline,14);
            if(Game.HasHongKongIsland)Text(IslandShortcutRow,640,MapTaiPoShortcutBaseline,14);
            if(Game.HasTsuenWanDistrict)Text(TsuenWanShortcutRow,640,MapSaiKungShortcutBaseline,14);
            if(Game.HasTuenMun)Text(TuenMunShortcutRow,MapShortcutLeft,MapTuenMunShortcutBaseline,14);
            Text(first,MapShortcutLeft,MapShortcutFirstBaseline,MapShortcutFontSize);
            Text(second,MapShortcutLeft,MapShortcutSecondBaseline,MapShortcutFontSize);
            if(Game.HasKowloonInfill)Text(ExpandedMapNorthernShortcuts(),MapShortcutLeft,MapInfillShortcutBaseline,MapShortcutFontSize);
        }
        var bus=Point(Game.Bus.GlobalPosition);
        if(Game.Shift!=null)DrawPin(Point(Game.FareTarget),9,bus,27);
        DrawMapBus(bus);
    }

    // An ink disc with a white arrow, pointing where the vehicle does.
    private void DrawMapBus(Vector2 bus)
    {
        this.Disc(bus,12,Colors.White);
        this.Disc(bus,10,UiKit.Ink);
        float yaw=Game.Bus.Rotation.Y;
        var f=new Vector2(-Mathf.Sin(yaw),-Mathf.Cos(yaw));
        var r=new Vector2(-f.Y,f.X);
        this.Fill(Colors.White,bus+f*7,bus-f*5+r*4.5f,bus-f*2,bus-f*5-r*4.5f);
    }
}
