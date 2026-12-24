using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class Hud : Control
{
    private const string DataCredit="© HKSAR Govt · CSDI · HAD/TD/LandsD/HyD/CEDD/LCSD · 23 Dec 2026";
    public Main Game = null!;
    public readonly UiKit Kit=new();
    private SystemFont _font=>Kit.Font;
    private static readonly Color _paper=UiKit.Paper,_muted=UiKit.Muted,_mint=UiKit.Mint,_panel=UiKit.Card,_edge=UiKit.Edge;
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

    private static Rect2 MapArea(bool expanded)=>expanded?new(135,190,1170,540):new(1106,607,288,218);
    public static Rect2 ExpandedMapArea=>MapArea(true);
    private static readonly Rect2 ExpandedMapPanel=new(80,100,1280,700);
    private const float MapShortcutLeft=112,MapShortcutFirstBaseline=773,MapShortcutSecondBaseline=792;
    private const float MapInfillShortcutBaseline=811;
    private const int MapShortcutFontSize=13;

    // Expanded-map stop labels list the terminus first in the clear north-east corner, away from district names and the footer.
    public static Vector2 MapStopLabelAt(int count,int i)=>new(1105,228+(count-1-i)*(count>8?20:count>4?22:28));
    private string MapStopLabel(ServiceRoute route,int i)=>Elide($"{route.Number} · {route.Stops[i].Name}",196,13);

    private static readonly (string Label,Vector3 At,Vector2 LabelAt)[] MapDistricts={
        ("KOWLOON CITY",new Vector3(1750,0,-3900),new Vector2(912,394)),
        ("TO KWA WAN",new Vector3(1900,0,-2700),new Vector2(1108,433)),
        ("HUNG HOM",new Vector3(1300,0,-1400),new Vector2(903,626)),
        ("WHAMPOA",new Vector3(1850,0,-1100),new Vector2(884,647)),
        ("WONG TAI SIN",new Vector3(1740,0,-5920),new Vector2(695,477)),
        ("SHAM TSENG",new Vector3(-11720,0,-7940),new Vector2(274,450)),
        ("TING KAU",new Vector3(-9400,0,-8260),new Vector2(388,476)),
        ("TSUEN WAN",new Vector3(-6250,0,-8870),new Vector2(463,367)),
        ("KWAI CHUNG",new Vector3(-4630,0,-7300),new Vector2(469,403)),
        ("LAI KING",new Vector3(-4400,0,-6250),new Vector2(532,444)),
        ("MEI FOO",new Vector3(-3500,0,-5100),new Vector2(530,467)),
        ("LAI CHI KOK",new Vector3(-3370,0,-4830),new Vector2(518,489)),
        ("CHEUNG SHA WAN",new Vector3(-2190,0,-4770),new Vector2(468,525)),
        ("SHAM SHUI PO",new Vector3(-1180,0,-4000),new Vector2(499,546)),
        ("TAI KOK TSUI",new Vector3(-1000,0,-2850),new Vector2(518,588)),
        ("WEST KOWLOON",new Vector3(-1420,0,-870),new Vector2(506,646)),
        ("MONG KOK",new Vector3(-300,0,-2930),new Vector2(661,575)),
        ("YAU MA TEI",new Vector3(-140,0,-1940),new Vector2(649,599)),
        ("JORDAN",new Vector3(-70,0,-1110),new Vector2(678,621)),
        ("TSIM SHA TSUI",new Vector3(-180,0,-470),new Vector2(587,667)),
        ("TSIM SHA TSUI EAST",new Vector3(590,0,-460),new Vector2(840,668)),
        ("CROSS-HARBOUR TUNNEL · 1.86 km",new Vector3(975,0,400),new Vector2(810,689)),
        ("CENTRAL",new Vector3(-1700,0,1680),new Vector2(591,721)),
        ("ADMIRALTY",new Vector3(-850,0,1680),new Vector2(670,696)),
        ("WAN CHAI",new Vector3(150,0,1680),new Vector2(873,711)),
        ("CAUSEWAY BAY",new Vector3(1570,0,1680),new Vector2(962,723))};

    private IEnumerable<(string Label,Vector3 At,Vector2 LabelAt)> DistrictLabels()
    {
        foreach(var district in MapDistricts)yield return district;
        if(Game.HasKaiTakDrive)
        {
            yield return ("KAI TAK",new Vector3(2600,0,-3130),new Vector2(1108,412));
            yield return ("KAI TAK CRUISE TERMINAL",Game.KaiTakDriveStart,new Vector2(1108,496));
        }
        if(Game.HasDiamondHillDrive)
            yield return ("DIAMOND HILL",Game.DiamondHillDriveStart,new Vector2(912,416));
        if(Game.HasChoiHungDrive)
            yield return ("CHOI HUNG",Game.ChoiHungDriveEnd,new Vector2(912,438));
        if(Game.HasKwunTongDrive)
            yield return ("NGAU TAU KOK",Game.KwunTongDriveEnd,new Vector2(1108,475));
        if(Game.HasKwunTongTownCentreDrive)
            yield return ("KWUN TONG",new Vector3(5579,0,-1908),new Vector2(1108,517));
        if(Game.HasKowloonInfillDrive(Main.WestKowloonInfillIndex))
            yield return ("WEST KOWLOON STATION",new Vector3(-699,0,-1037),new Vector2(448,625));
        if(Game.HasKowloonInfillDrive(Main.TszWanShanInfillIndex))
            yield return ("TSZ WAN SHAN",Game.KowloonInfillDriveStart(Main.TszWanShanInfillIndex),new Vector2(709,453));
        if(Game.HasKowloonInfillDrive(Main.EastKowloonInfillIndex))
            yield return ("KOWLOON BAY",new Vector3(4297,0,-3208),new Vector2(1108,454));
        if(Game.HasKowloonInfillDrive(Main.ChoiWanInfillIndex))
            yield return ("CHOI WAN",new Vector3(4287,0,-4465),new Vector2(912,460));
        if(Game.HasShamShuiPoWaterfront)
            yield return ("STONECUTTERS ISLAND",new Vector3(-3550,0,-3550),new Vector2(461,567));
        if(Game.HasShaTinDistrict)
        {
            yield return ("TAI WAI",new Vector3(910,0,-8630),new Vector2(710,401));
            yield return ("SHA TIN",new Vector3(1970,0,-9700),new Vector2(755,363));
            yield return ("FO TAN",new Vector3(1950,0,-11640),new Vector2(743,309));
            yield return ("SCIENCE PARK",new Vector3(4140,0,-14300),new Vector2(773,215));
            yield return ("UNIVERSITY STATION",new Vector3(3933,0,-13178),new Vector2(698,252));
            yield return ("SHA TIN RACECOURSE",new Vector3(3540,0,-11643),new Vector2(693,280));
            yield return ("SHEK MUN",new Vector3(3494,0,-10448),new Vector2(1007,322));
            yield return ("SHA TIN WAI",new Vector3(2570,0,-9305),new Vector2(991,369));
            yield return ("WU KAI SHA",new Vector3(7240,0,-15100),new Vector2(1085,207));
            yield return ("MA ON SHAN",new Vector3(6020,0,-14400),new Vector2(1007,275));
        }
        if(Game.HasTseungKwanO)
        {
            yield return ("PO LAM",new Vector3(8810,0,-3130),new Vector2(1108,538));
            yield return ("HANG HAU",new Vector3(9670,0,-2290),new Vector2(1108,559));
            yield return ("TSEUNG KWAN O",new Vector3(8960,0,-1360),new Vector2(1108,601));
            yield return ("TIU KENG LENG",new Vector3(8270,0,-1240),new Vector2(1108,580));
            yield return ("CROSS BAY LINK",new Vector3(9250,0,240),new Vector2(1108,685));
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

    private void Panel(float x,float y,float w,float h)=>DrawStyleBox(UiKit.Box(_panel),new(x,y,w,h));

    // A Lucide icon tinted to the colour asked for.
    private void Symbol(string icon,float x,float y,int size,Color color)=>
        DrawTextureRect(Kit.Icon(icon,size),new(x,y,size,size),false,color);

    public override void _Draw()
    {
        var viewport=GetViewportRect().Size;
        DrawSetTransform(Vector2.Zero,0,new(viewport.X/1440,viewport.Y/900));
        if(Game.IsLoading){DrawLoading();return;}
        switch(Game.Screen)
        {
            case AppScreen.Main:DrawMainBackdrop();break;
            case AppScreen.Lobby:case AppScreen.Config:DrawBackdrop();break;
            case AppScreen.Routes:DrawRouteList();break;
            case AppScreen.Briefing:DrawBriefing(Game.Route);break;
            case AppScreen.FreeDrive:DrawFreeDrive();break;
            default:DrawDrive();return;
        }
        Text(DataCredit,28,890,10,_muted); // on every screen before the drive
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
                MapShortcutSecondBaseline+descent>ExpandedMapPanel.End.Y)
                throw new InvalidOperationException($"Expanded-map shortcuts do not fit the panel in {font.GetFontName()}");
            GD.Print($"ANTILA_MAP_SHORTCUT_FOOTER_OK: {font.GetFontName()}, widest row {widest:0.#}/{available:0.#} px");
            if(Game.HasShaTinDistrict && font.GetStringSize(DistrictShortcutRow,HorizontalAlignment.Left,-1,14).X>ExpandedMapPanel.End.X-675)
                throw new InvalidOperationException("The Sha Tin shortcuts must fit the regional map");
            if(Game.HasTseungKwanO && font.GetStringSize(EasternShortcutRow,HorizontalAlignment.Left,-1,14).X>630-MapShortcutLeft)
                throw new InvalidOperationException("The Tseung Kwan O shortcuts must fit the regional map");
            float longest=Game.FreeDrivePlaces.Max(place=>font.GetStringSize(place,HorizontalAlignment.Left,-1,14).X);
            if(longest>PlaceButton(0).Size.X-44 || PlaceButton(Game.FreeDrivePlaces.Count-1).End.Y>GuidedHintY-16 ||
                Main.FreeDriveVehicles.Any(v=>font.GetStringSize(VehicleLabel(v),HorizontalAlignment.Left,-1,15).X+
                    font.GetStringSize($" {v.TopKmh:0}",HorizontalAlignment.Left,-1,12).X>VehicleChip(0).Size.X-16) ||
                font.GetStringSize(GuidedHint,HorizontalAlignment.Left,-1,13).X>FreeStartButton.Position.X-92 ||
                VehicleChip(Main.FreeDriveVehicles.Length-1).End.X>FreeCardArea.Position.X-10 || VehicleChip(0).End.Y>PlaceButton(0).Position.Y ||
                PlaceButton(3).End.X>FreeCardArea.Position.X-10 || FreeCardArea.End.Y>FreeStartButton.Position.Y)
                throw new InvalidOperationException($"Free drive picker does not fit in {font.GetFontName()}");
            if(infill.Length>0)
            {
                float extraRow=Width(infill);
                if(extraRow>available || MapShortcutSecondBaseline+descent>MapInfillShortcutBaseline-ascent ||
                    MapInfillShortcutBaseline+descent>ExpandedMapPanel.End.Y+20)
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
        Panel(ExpandedMapPanel.Position.X,ExpandedMapPanel.Position.Y,ExpandedMapPanel.Size.X,ExpandedMapPanel.Size.Y+(Game.HasKowloonInfill?20:0));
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
                var labelAt=MapStopLabelAt(rows,i-listed);
                DrawLine(p,labelAt+new Vector2(-8,-4),new Color(.55f,.66f,.62f,.43f),1,true);
                Text(MapStopLabel(Game.Route,i),labelAt.X,labelAt.Y,13,IsNextStop(i)?_paper:_muted);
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
        if(Game.HasShaTinDistrict)Text(DistrictShortcutRow,650,752,14,_mint);
        if(Game.HasTseungKwanO)Text(EasternShortcutRow,MapShortcutLeft,752,14,_mint);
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
