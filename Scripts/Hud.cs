using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class Hud : Control
{
    private const string DataCredit="Map data © HKSAR Govt · HAD / TD / LandsD / HyD / CEDD / LCSD · 13 Dec 2026";
    public Main Game = null!;
    private readonly SystemFont _font = new() { FontNames = new[] { "Avenir Next", "Noto Sans", "sans-serif" } };
    private readonly Color _paper = new("f4edda"), _muted = new("afc0b8"), _mint = new("95dbc0");
    private readonly Color _panel = new(.047f,.095f,.102f,.94f);
    private SubViewport _miniMap = null!, _fullMap = null!;

    public override void _Ready()
    {
        MouseFilter=MouseFilterEnum.Ignore;SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _miniMap=BuildMapRoads(false);_fullMap=BuildMapRoads(true);
        BuildRouteMap();
        GetViewport().SizeChanged+=RefreshMapCanvases;
    }

    private void RefreshMapCanvases()
    {
        foreach(var map in new[]{_miniMap,_fullMap,_routeMap})
        {
            map.GetChild<Control>(0).QueueRedraw();
            map.RenderTargetUpdateMode=SubViewport.UpdateMode.Once;
        }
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
            var bus=Game.Bus;var route=Game.Route;var projection=route.Path.Project(bus.GlobalPosition);
            var stop=route.Stops[Game.StopIndex];
            float metres=Mathf.Max(0,stop.Distance-projection.Distance);
            string street=TitleCase(route.Path.StreetAt(projection.Distance));
            return !Game.NearRoute(projection.Distance,20) ? $"Exploring • M map • R returns to {route.Number}" :
                Game.IsAtStop() ? bus.DoorsOpen ? "Boarding passengers…" : "Stop & press E to open doors" :
                projection.Distance>stop.Distance+7 ? "Stop missed — reverse carefully or press R" :
                $"{metres:0} m   •   "+(street==""?"Follow the route line":$"Keep left on {street}");
        }
    }

    private static Rect2 MapArea(bool expanded)=>expanded?new(135,190,1170,540):new(1106,607,288,218);
    public static Rect2 ExpandedMapArea=>MapArea(true);
    private static readonly Rect2 ExpandedMapPanel=new(80,100,1280,700);
    private const float MapShortcutLeft=112,MapShortcutFirstBaseline=773,MapShortcutSecondBaseline=792;
    private const float MapInfillShortcutBaseline=811;
    private const int MapShortcutFontSize=13;

    // Expanded-map stop labels list the terminus first in the clear north-east corner, away from district names and the footer.
    public static Vector2 MapStopLabelAt(int count,int i)=>new(1105,228+(count-1-i)*(count>4?22:28));

    private static readonly (string Label,Vector3 At,Vector2 Offset)[] MapDistricts={
        ("KOWLOON CITY",new Vector3(1750,0,-3900),new Vector2(160,-60)),
        ("TO KWA WAN",new Vector3(1900,0,-2700),new Vector2(155,-65)),
        ("HUNG HOM",new Vector3(1300,0,-1400),new Vector2(180,-80)),
        ("WHAMPOA",new Vector3(1850,0,-1100),new Vector2(160,-65)),
        ("WONG TAI SIN",new Vector3(1740,0,-5920),new Vector2(-30,-46)),
        ("SHAM TSENG",new Vector3(-11720,0,-7940),new Vector2(-100,65)),
        ("TING KAU",new Vector3(-9400,0,-8260),new Vector2(-110,50)),
        ("TSUEN WAN",new Vector3(-6250,0,-8870),new Vector2(-150,-5)),
        ("KWAI CHUNG",new Vector3(-4630,0,-7300),new Vector2(80,-10)),
        ("LAI KING",new Vector3(-4400,0,-6250),new Vector2(-202,-17)),
        ("MEI FOO",new Vector3(-3500,0,-5100),new Vector2(-239,-29)),
        ("LAI CHI KOK",new Vector3(-3370,0,-4830),new Vector2(-244,-5)),
        ("CHEUNG SHA WAN",new Vector3(-2190,0,-4770),new Vector2(80,-50)),
        ("SHAM SHUI PO",new Vector3(-1180,0,-4000),new Vector2(-255,-12)),
        ("TAI KOK TSUI",new Vector3(-1000,0,-2850),new Vector2(-245,0)),
        ("WEST KOWLOON",new Vector3(-1420,0,-870),new Vector2(-265,-8)),
        ("MONG KOK",new Vector3(-300,0,-2930),new Vector2(120,-5)),
        ("YAU MA TEI",new Vector3(-140,0,-1940),new Vector2(135,0)),
        ("JORDAN",new Vector3(-70,0,-1110),new Vector2(205,4)),
        ("TSIM SHA TSUI",new Vector3(-180,0,-470),new Vector2(-200,10)),
        ("TSIM SHA TSUI EAST",new Vector3(590,0,-460),new Vector2(170,62)),
        ("CROSS-HARBOUR TUNNEL · 1.86 km",new Vector3(975,0,400),new Vector2(100,55)),
        ("CENTRAL",new Vector3(-1700,0,1680),new Vector2(-125,32)),
        ("ADMIRALTY",new Vector3(-850,0,1680),new Vector2(-65,32)),
        ("WAN CHAI",new Vector3(150,0,1680),new Vector2(35,32)),
        ("CAUSEWAY BAY",new Vector3(1570,0,1680),new Vector2(65,32))};

    private IEnumerable<(string Label,Vector3 At,Vector2 Offset)> DistrictLabels()
    {
        foreach(var district in MapDistricts)yield return district;
        if(Game.HasKaiTakDrive)
        {
            yield return ("KAI TAK",new Vector3(2600,0,-3130),new Vector2(146,-114));
            yield return ("KAI TAK CRUISE TERMINAL",Game.KaiTakDriveStart,new Vector2(55,-23));
        }
        if(Game.HasDiamondHillDrive)
            yield return ("DIAMOND HILL",Game.DiamondHillDriveStart,new Vector2(-125,-4));
        if(Game.HasChoiHungDrive)
            yield return ("CHOI HUNG",Game.ChoiHungDriveEnd,new Vector2(26,31));
        if(Game.HasKwunTongDrive)
            yield return ("NGAU TAU KOK",Game.KwunTongDriveEnd,new Vector2(74,30));
        if(Game.HasKwunTongTownCentreDrive)
            yield return ("KWUN TONG",new Vector3(5579,0,-1908),new Vector2(58,46));
        if(Game.HasKowloonInfillDrive(Main.WestKowloonInfillIndex))
            yield return ("WEST KOWLOON STATION",new Vector3(-699,0,-1037),new Vector2(-25,-35));
        if(Game.HasKowloonInfillDrive(Main.TszWanShanInfillIndex))
            yield return ("TSZ WAN SHAN",Game.KowloonInfillDriveStart(Main.TszWanShanInfillIndex),new Vector2(-10,-70));
        if(Game.HasKowloonInfillDrive(Main.EastKowloonInfillIndex))
            yield return ("KOWLOON BAY",new Vector3(4297,0,-3208),new Vector2(-60,-65));
        if(Game.HasKowloonInfillDrive(Main.ChoiWanInfillIndex))
            yield return ("CHOI WAN",new Vector3(4287,0,-4465),new Vector2(-35,-50));
        if(Game.HasShamShuiPoWaterfront)
            yield return ("STONECUTTERS ISLAND",new Vector3(-3550,0,-3550),new Vector2(-218,65));
        if(Game.HasShaTinCountryside)
            yield return ("SHA TIN",new Vector3(1000,0,-8850),new Vector2(42,-30));
    }

    // Text boxes on the expanded map: district names, then a route's stop labels; the route check keeps them apart.
    public (Rect2[] Districts,Rect2[] Stops) ExpandedMapLabels(ServiceRoute route)
    {
        var (origin,scale)=MapTransform(true);
        Rect2 Box(Vector2 at,string text)=>new(at.X,at.Y-13,_font.GetStringSize(text,HorizontalAlignment.Left,-1,13).X,17);
        return (DistrictLabels().Select(d=>Box(origin+new Vector2(d.At.X,d.At.Z)*scale+d.Offset,d.Label)).ToArray(),
            route.Stops.Select((stop,i)=>Box(MapStopLabelAt(route.Stops.Count,i),$"{route.Number} · {stop.Name}")).ToArray());
    }

    private (Vector2 Origin,float Scale) MapTransform(bool expanded)
    {
        var area=MapArea(expanded);
        var bounds=Game.HarbourBounds;
        float scale=Mathf.Min(area.Size.X/bounds.Size.X,area.Size.Y/bounds.Size.Y);
        return (area.GetCenter()-bounds.Size*scale/2-bounds.Position*scale,scale);
    }

    private SubViewport BuildMapRoads(bool expanded)
    {
        var area=MapArea(expanded);var colors=new[]{new Color("72a9aa"),new Color("526e67"),new Color("d4b26e"),new Color("7ed8dc")};
        var widths=new[]{expanded?1.8f:1.2f,expanded?1.6f:1.5f,expanded?1.35f:1.3f,expanded?3f:2f};
        var viewport=new SubViewport {Size=(Vector2I)area.Size,TransparentBg=true,Disable3D=true,
            RenderTargetUpdateMode=SubViewport.UpdateMode.Once};
        AddChild(viewport);
        var canvas=new Control();viewport.AddChild(canvas);
        canvas.Draw+=()=>
        {
            var pixels=(Vector2)viewport.Size/area.Size;
            canvas.DrawSetTransform(-area.Position*pixels,0,pixels);
            var batches=BuildMapViewGeometry(expanded,viewport.Size);
            for(int i=0;i<batches.Length;i++)if(batches[i].Points.Length>1)
                canvas.DrawMultiline(batches[i].Points,colors[i],widths[i],true);
            var (origin,scale)=MapTransform(expanded);
            DrawMapBridgeMarks(canvas,(origin-area.Position)*pixels,scale*pixels,viewport.Size,
                Mathf.Min(pixels.X,pixels.Y),colors[2]);
        };
        return viewport;
    }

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
        if(Game.Bus==null)return;
        var viewport=GetViewportRect().Size;
        DrawSetTransform(Vector2.Zero,0,new(viewport.X/1440,viewport.Y/900));
        if(Game.Menu){DrawRouteSelect();return;}
        var bus=Game.Bus;
        var projection=Game.Route.Path.Project(bus.GlobalPosition);
        string street=Game.HarbourDrive || !Game.MapOpen?Game.CurrentStreet():"";
        Panel(30,28,382,80);
        DrawRect(new(30,28,76,80),Game.HarbourDrive?new Color("c75236"):Game.Route.Color);
        Text(Game.HarbourDrive?"HK":Game.Route.Number,Game.HarbourDrive?34:44,81,Game.HarbourDrive?26:37);
        Text(Game.HarbourDrive?"FREE DRIVE":Game.Route.Area,123,61,22);
        Text(Game.HarbourDrive?"KOWLOON · WEST COAST · HK ISLAND":Game.Route.Heading,124,87,13,_muted);
        Panel(1118,28,292,60);
        Text("ANTILA  /  BUS DRIVING",1135,51,16);
        Text("10:24 AM     •     HONG KONG",1135,73,12,_muted);
        if(Game.HarbourDrive)
        {
            var guide=Game.ActiveFreeDriveGuide;
            Panel(30,121,382,95);
            Text(guide==null?"FREE DRIVE  /  REAL-SCALE ALIGNMENT":FreeDriveCabLabel(guide),48,149,12,_mint);
            Text(street,48,178,15);
            Text(guide==null?$"Follow signs • M map • R returns to {Game.Route.Number}":$"M Route guide • R returns to {Game.Route.Number}",48,200,14,_muted);
        }
        else if(!Game.Complete)
        {
            var stop=Game.Route.Stops[Game.StopIndex];
            Panel(30,121,382,113);
            Text($"NEXT STOP   {Game.StopIndex+1} / {Game.Route.Stops.Count}",48,149,12,_mint);
            Text(stop.Name,48,180,25);
            Text(ServiceInstruction,48,208,14,_muted);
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
        Text($"{bus.Kmh:00}",48,800,57);
        Text("km/h",140,798,17,_muted);
        if(SpeedLimitBadge is int speedLimit)
        {
            DrawCircle(new(262,770),23,_paper);
            DrawArc(new(262,770),23,0,Mathf.Tau,48,new Color("c75236"),4,true);
            string limit=speedLimit.ToString();
            float width=_font.GetStringSize(limit,HorizontalAlignment.Left,-1,20).X;
            Text(limit,262-width/2,778,20,new Color("253735"));
        }
        Text(bus.Reverse?"R":"D",51,837,23,_mint);
        Text(bus.DoorStatus,87,834,12,bus.DoorInterlock?_mint:_muted);
        Text($"{Game.OnBoard} aboard  /  {Game.Passengers} carried",87,852,12,_muted);
        if(!Game.MapOpen)DrawMap(projection.Distance,street);
        Panel(330,823,722,44);
        Chip("W","Throttle",346,851);Chip("S","Brake",464,851);Chip("A/D","Steer",568,851);
        Chip("E","Doors",684,851);Chip("C","Camera",788,851);Chip("Q","Gear",912,851);
        Text("SPACE Handbrake    H Horn    V "+(AudioServer.IsBusMute(0)?"Unmute":"Sound")+"    M Map & free drives    "+(Game.HarbourDrive?"TAB Routes":"TAB End route")+"    R Restart    ESC Pause",382,889,11,_paper);
        if(!Game.HarbourDrive && !Game.Complete && !Game.MapOpen)DrawTurnBanner(projection.Distance);
        if(Game.NoticeTime>0 && !Game.Complete)
        {
            float x=Game.CabView?438:350;
            float y=Game.CabView?130:753;
            Panel(x,y,Game.CabView?654:702,50);
            Text(Game.Notice,x+20,y+31,16,_paper);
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
        Text(DataCredit,31,889,9,_muted);
        if(Game.Complete)DrawResults();
        else if(Game.Paused)
        {
            DrawRect(new(0,0,1440,900),new Color(.03f,.08f,.08f,.65f));
            Panel(460,282,520,302);
            Text("TAKE A BREATHER",495,330,14,_mint);
            Text("Service paused.",495,377,32);
            Text("Your bus is safely paused.",495,417,17,_muted);
            Text("ESC   Resume     R   Restart",495,462,19,_paper);
            Text(Game.HarbourDrive?"TAB   Back to route select":$"TAB   End {Game.Route.Number} and see your stats",495,496,15,_paper);
            Text("W / S  Throttle / brake     A / D  Steer",495,530,14,_muted);
            Text("E  Doors    C  Camera    Q  Gear    H  Horn",495,557,14,_muted);
        }
        if(Game.MapOpen)DrawMap(projection.Distance,street,true);
    }

    // Free drives have no stops or scoring, so the map leaves the last previewed service off.
    public bool MapShowsService=>!Game.HarbourDrive;
    internal int? SpeedLimitBadge=>Game.PostedRoadLimit(Game.Bus.GlobalPosition,-Game.Bus.GlobalTransform.Basis.Z);

    private string RouteSelectFirstShortcuts()=>"T Tunnel   I Island   J Central   K Nathan   L West"+
        (Game.HasKwunTongTownCentreDrive?"   7 Town Centre":"");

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

    private string RegionalDriveShortcuts(string separator,bool compact=false)
    {
        var shortcuts=new List<string>(4);
        if(Game.HasShaTinDrive)shortcuts.Add(compact && Game.HasBeaconHillDrives?"= Sha Tin":"= Sha Tin via Lion Rock");
        bool shortNames=compact && Game.HasHingWahLinkDrive;
        if(Game.HasLinCheungWaterfrontDrive)shortcuts.Add(shortNames?"Shift+Z Lin Cheung":"Shift+Z Lin Cheung Road");
        if(Game.HasBeaconHillDrives)shortcuts.Add(shortNames?"Beacon Hill [ East ] West":"Beacon Hill  [ East  ] West");
        if(Game.HasHingWahLinkDrive)shortcuts.Add("\\ Hing Wah");
        return string.Join(separator,shortcuts);
    }

    private string NorthernDriveShortcuts(bool compact=false)=>string.Join("   ",new[]{
        Game.HasChingCheungDrive?"/ Ching Cheung":"",
        Game.HasSunTinWaiDrive?(compact?"[,] Sun Tin Wai":"Comma  Tai Wai to Sun Tin Wai"):""
    }.Where(s=>s.Length>0));

    private string ExpandedMapNorthernShortcuts()=>string.Join(" • ",
        new[]{KowloonInfillShortcutRow(" • "),RegionalDriveShortcuts(" • ",compact:true),NorthernDriveShortcuts(compact:true)}.Where(row=>row.Length>0));

    internal void CheckExpandedMapFooter()
    {
        var (first,second)=ExpandedMapShortcuts();
        var connections=DistrictConnectionShortcuts("   ");
        var infill=ExpandedMapNorthernShortcuts();
        string regional=RegionalDriveShortcuts("   ",compact:true);
        float available=ExpandedMapPanel.End.X-MapShortcutLeft-(MapShortcutLeft-ExpandedMapPanel.Position.X);
        void CheckFont(Font font)
        {
            float Width(string value)=>font.GetStringSize(value,HorizontalAlignment.Left,-1,MapShortcutFontSize).X;
            float widest=Mathf.Max(Width(first),Width(second));
            float ascent=font.GetAscent(MapShortcutFontSize),descent=font.GetDescent(MapShortcutFontSize);
            if(widest>available || MapShortcutFirstBaseline+descent>MapShortcutSecondBaseline-ascent ||
                MapShortcutSecondBaseline+descent>ExpandedMapPanel.End.Y)
                throw new InvalidOperationException($"Expanded-map shortcuts do not fit the panel in {font.GetFontName()}");
            GD.Print($"ANTILA_MAP_SHORTCUT_FOOTER_OK: {font.GetFontName()}, widest row {widest:0.#}/{available:0.#} px");
            if(connections.Length>0)
            {
                const float menuWidth=520-96-12;
                float menuRow=font.GetStringSize(connections,HorizontalAlignment.Left,-1,11).X;
                if(menuRow>menuWidth || 123+font.GetDescent(11)>136)
                    throw new InvalidOperationException($"District shortcuts do not fit the route select card in {font.GetFontName()}");
                GD.Print($"ANTILA_DISTRICT_SHORTCUT_CARD_OK: {font.GetFontName()}, {menuRow:0.#}/{menuWidth} px");
            }
            if(Game.HasKwunTongTownCentreDrive)
            {
                const float menuWidth=520-96-12;
                float firstMenuRow=font.GetStringSize(RouteSelectFirstShortcuts(),HorizontalAlignment.Left,-1,12).X;
                if(firstMenuRow>menuWidth)
                    throw new InvalidOperationException($"Town Centre shortcut does not fit the route select card in {font.GetFontName()}");
                GD.Print($"ANTILA_TOWN_CENTRE_SHORTCUT_CARD_OK: {font.GetFontName()}, {firstMenuRow:0.#}/{menuWidth} px");
            }
            if(infill.Length>0)
            {
                float extraRow=Width(infill);
                float menuRow=font.GetStringSize(KowloonInfillShortcutRow("   "),HorizontalAlignment.Left,-1,11).X;
                if(extraRow>available || menuRow>412 || MapShortcutSecondBaseline+descent>MapInfillShortcutBaseline-ascent ||
                    MapInfillShortcutBaseline+descent>ExpandedMapPanel.End.Y+20 || 139+font.GetDescent(11)>152)
                    throw new InvalidOperationException($"Kowloon infill shortcuts do not fit the route select card or expanded map in {font.GetFontName()}");
                GD.Print($"ANTILA_KOWLOON_INFILL_SHORTCUTS_OK: {font.GetFontName()}, map {extraRow:0.#}/{available:0.#} px and menu {menuRow:0.#}/412 px");
            }
            if(regional.Length>0)
            {
                float menuRow=font.GetStringSize(regional,HorizontalAlignment.Left,-1,11).X;
                if(menuRow>412 || font.GetDescent(11)>13)
                    throw new InvalidOperationException($"Regional shortcuts do not fit the route select card in {font.GetFontName()}");
                GD.Print($"ANTILA_REGIONAL_SHORTCUT_CARD_OK: {font.GetFontName()}, {regional}, {menuRow:0.#}/412 px");
            }
            if(Game.HasChingCheungDrive && (font.GetStringSize(NorthernDriveShortcuts(),HorizontalAlignment.Left,-1,11).X>412 ||
                font.GetDescent(11)>13))
                throw new InvalidOperationException($"The northern shortcut row does not fit the route select card in {font.GetFontName()}");
        }
        CheckFont(_font);
        using var fallback=new SystemFont {FontNames=new[]{"DejaVu Sans","sans-serif"}};
        if(fallback.GetFontName()!=_font.GetFontName())CheckFont(fallback);
    }

    private void DrawMap(float distance,string street,bool expanded=false)
    {
        if(expanded && !Game.MapOverview && MapShowsService)
        {
            DrawServiceGuide(distance);
            return;
        }
        if(expanded && !Game.MapOverview && Game.ActiveFreeDriveGuide is {} guide)
        {
            DrawFreeDriveGuide(guide);
            return;
        }
        if(expanded)
        {
            DrawRect(new(0,0,1440,900),new Color(.03f,.08f,.08f,.78f));
            Panel(ExpandedMapPanel.Position.X,ExpandedMapPanel.Position.Y,ExpandedMapPanel.Size.X,ExpandedMapPanel.Size.Y+(Game.HasKowloonInfill?20:0));
            Text("KOWLOON · TSUEN WAN · WEST COAST · HONG KONG ISLAND",112,147,24,_paper);
            Text("M / ESC  Close map • Driving paused",995,146,15,_muted);
            Text("Close the map and stop before using a free-drive shortcut",112,169,13,_muted);
            if(Game.MapOverview)Text("Shift+M  Route guide",995,169,13,_mint);
        }
        else
        {
            Panel(1090,553,320,314);
            Text("HONG KONG   /   M MAP",1109,583,14,_paper);
        }
        var bounds=Game.HarbourBounds;
        var (origin,scale)=MapTransform(expanded);
        Vector2 Point(Vector3 p)=>origin+new Vector2(p.X,p.Z)*scale;
        Text("N ↑",expanded?1292:1363,expanded?179:606,13,_mint);
        var area=MapArea(expanded);var map=expanded?_fullMap:_miniMap;
        var pixels=(Vector2I)(area.Size*GetViewportRect().Size/new Vector2(1440,900)).Ceil();
        if(map.Size!=pixels)
        {
            map.Size=pixels;map.GetChild<Control>(0).QueueRedraw();
            map.RenderTargetUpdateMode=SubViewport.UpdateMode.Once;
        }
        DrawTextureRect(map.GetTexture(),area,false);
        var path=Game.Route.Path;var stops=Game.Route.Stops;
        if(MapShowsService)
        {
            var line=path.Points.Select(Point).ToArray();
            int reached=path.Along.FindLastIndex(a=>a<distance);
            DrawPolyline(line,new Color("5e897c"),expanded?6:3,true);
            if(reached>0)DrawPolyline(line[..(reached+1)],_mint,expanded?3:2,true);
            for(int i=0;i<stops.Count;i++)
            {
                var stop=stops[i];var p=Point(path.At(stop.Distance));
                DrawCircle(p,expanded?2:1,i<Game.StopIndex?_mint:_paper);
                if(expanded)
                {
                    var labelAt=MapStopLabelAt(stops.Count,i);
                    DrawLine(p,labelAt+new Vector2(-8,-4),new Color(.55f,.66f,.62f,.6f),1,true);
                    Text($"{Game.Route.Number} · {stop.Name}",labelAt.X,labelAt.Y,13,i==Game.StopIndex?_paper:_muted);
                }
            }
        }
        if(Game.ActiveFreeDriveGuide is {} active)
        {
            DrawPolyline(active.Outward.Select(Point).ToArray(),_mint,expanded?3:2,true);
            if(active.Return.Length>1)DrawPolyline(active.Return.Select(Point).ToArray(),FreeDriveReturnColor,expanded?2:1,true);
        }
        if(expanded)
        {
            foreach(var (label,at,offset) in DistrictLabels())
            {
                var p=Point(at);var labelAt=p+offset;
                float width=_font.GetStringSize(label,HorizontalAlignment.Left,-1,13).X;
                DrawLine(p,labelAt+new Vector2(offset.X<0?width+6:-6,-4),new Color(.55f,.66f,.62f,.6f),1,true);
                // A panel-coloured halo keeps stop leader lines from striking through district names.
                DrawRect(new(labelAt.X-3,labelAt.Y-13,width+6,17),new Color(_panel,1));
                Text(label,labelAt.X,labelAt.Y,13,_muted);
            }
            Text($"Approx. {bounds.Size.X/1000:0.00} km east–west  ×  {bounds.Size.Y/1000:0.00} km north–south",MapShortcutLeft,752,16,_paper);
            var (first,second)=ExpandedMapShortcuts();
            Text(first,MapShortcutLeft,MapShortcutFirstBaseline,MapShortcutFontSize,_mint);
            Text(second,MapShortcutLeft,MapShortcutSecondBaseline,MapShortcutFontSize,_mint);
            if(Game.HasKowloonInfill)Text(ExpandedMapNorthernShortcuts(),MapShortcutLeft,MapInfillShortcutBaseline,MapShortcutFontSize,_mint);
        }
        var bus=Point(Game.Bus.GlobalPosition);
        DrawMapBus(bus);
        if(!expanded)Text(street,1109,850,12,_muted);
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
