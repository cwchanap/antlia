using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class Hud
{
    private static readonly Rect2 FreeDriveGuideArea=new(112,190,920,545);
    private static readonly Rect2 FreeDriveOverviewArea=new(1044,478,288,218);
    // Both read on white: the way back is purple, a side approach dark orange.
    private static readonly Color FreeDriveReturnColor=UiKit.Purple;
    private static readonly Color FreeDriveBranchColor=new("a85400");
    private SubViewport _freeDriveGuideMap=null!;
    private Main.FreeDriveGuide? _plottedFreeDriveGuide;
    private Rect2 _freeDriveGuideBounds;
    private GuideTrace _freeDriveOutward,_freeDriveReturn,_freeDriveBranch;

    private readonly record struct GuideTrace(Vector2[] Points,Vector2[] Arrows,Vector2[] Dashes);

    private void RefreshFreeDriveGuideMap()=>RenderMapOnce(_freeDriveGuideMap,canvas=>
        {
            var map=_freeDriveGuideMap;
            if(_plottedFreeDriveGuide==null)return;
            var scale=(Vector2)map.Size/_freeDriveGuideBounds.Size;
            canvas.DrawSetTransform(-_freeDriveGuideBounds.Position*scale,0,scale);
            var batches=BuildRouteMapGeometry(_freeDriveGuideBounds,map.Size,FreeDriveGuideArea.Size);
            for(int i=0;i<batches.Length;i++)if(batches[i].Points.Length>1)
                canvas.DrawMultiline(batches[i].Points,MapInks[i],RouteRoadWidths[i]*_freeDriveGuideBounds.Size.X/FreeDriveGuideArea.Size.X,true);
            var pixels=(Vector2)map.Size/FreeDriveGuideArea.Size;
            DrawMapBridgeMarks(canvas,-_freeDriveGuideBounds.Position*scale,scale,map.Size,
                Mathf.Min(pixels.X,pixels.Y),MapInks[2]);
        });

    private Vector2 FreeDriveGuidePoint(Vector3 at)=>FreeDriveGuideArea.Position+(Flat(at)-_freeDriveGuideBounds.Position)*
        (FreeDriveGuideArea.Size.X/_freeDriveGuideBounds.Size.X);

    internal void PrepareFreeDriveGuide(Main.FreeDriveGuide guide)
    {
        Overview(false);
        var map=_freeDriveGuideMap??=CreateMapViewport(FreeDriveGuideArea);
        if(!ReferenceEquals(_plottedFreeDriveGuide,guide))
        {
            var extents=new Rect2(Flat(guide.Outward[0]),Vector2.Zero);
            foreach(var at in guide.Outward.Concat(guide.Return))extents=extents.Expand(Flat(at));
            if(guide.Branch is {} branch)foreach(var at in branch.Points)extents=extents.Expand(Flat(at));
            float aspect=FreeDriveGuideArea.Size.X/FreeDriveGuideArea.Size.Y;
            float width=Mathf.Max(600,Mathf.Max(extents.Size.X,extents.Size.Y*aspect))*1.22f;
            var size=new Vector2(width,width/aspect);
            _freeDriveGuideBounds=new(extents.GetCenter()-size/2,size);
            _freeDriveOutward=BuildGuideTrace(guide.Outward.Select(FreeDriveGuidePoint).ToArray(),false);
            _freeDriveReturn=BuildGuideTrace(guide.Return.Select(FreeDriveGuidePoint).ToArray(),true);
            if(guide.Branch is {} fork)_freeDriveBranch=BuildGuideTrace(fork.Points.Select(FreeDriveGuidePoint).ToArray(),true);
            _plottedFreeDriveGuide=guide;
            RefreshFreeDriveGuideMap();
        }
        var pixels=(Vector2I)(FreeDriveGuideArea.Size*GetViewportRect().Size/new Vector2(1440,900)).Ceil();
        if(map.Size!=pixels)
        {
            map.Size=pixels;
            RefreshFreeDriveGuideMap();
        }
    }

    private static GuideTrace BuildGuideTrace(Vector2[] points,bool dashed)
    {
        if(points.Length<2)return new(points,Array.Empty<Vector2>(),Array.Empty<Vector2>());
        var along=new float[points.Length];
        for(int i=1;i<points.Length;i++)along[i]=along[i-1]+points[i-1].DistanceTo(points[i]);
        Vector2 Sample(float distance)
        {
            int i=Array.BinarySearch(along,distance);
            if(i>=0)return points[i];
            i=~i;
            return points[i-1].Lerp(points[i],(distance-along[i-1])/(along[i]-along[i-1]));
        }
        var arrowPairs=new List<Vector2>();
        for(float distance=dashed?56:35;distance<along[^1]-12;distance+=78)
        {
            var tip=Sample(distance);var tail=Sample(distance-9);
            var side=(tip-tail).Orthogonal().Normalized()*4;
            arrowPairs.AddRange(new[]{tail+side,tip,tip,tail-side});
        }
        var dashes=new List<Vector2>();
        if(dashed)
            for(int i=1;i<points.Length;i++)
            {
                float from=along[i-1],to=along[i];
                for(float run=Mathf.Floor(from/12)*12;run<to;run+=12)
                {
                    float start=Mathf.Max(run,from),end=Mathf.Min(run+7,to);
                    if(start>=end)continue;
                    dashes.Add(points[i-1].Lerp(points[i],(start-from)/(to-from)));
                    dashes.Add(points[i-1].Lerp(points[i],(end-from)/(to-from)));
                }
            }
        return new(points,arrowPairs.ToArray(),dashes.ToArray());
    }

    private void DrawFreeDriveGuide(Main.FreeDriveGuide guide)
    {
        PrepareFreeDriveGuide(guide);
        DrawSheet(ExpandedMapPanel);
        Bold($"{guide.KeyLabel}   {guide.Title}",112,147,24);
        Text("M / ESC  Close map • Driving paused",995,146,15,UiKit.Muted);
        Text("Enter  Local map     Shift+M  Overview",995,169,13,UiKit.Blue);
        DrawTextureRect(_freeDriveGuideMap.GetTexture(),FreeDriveGuideArea,false);
        DrawStyleBox(UiKit.Box(Colors.Transparent,4,UiKit.Hairline),FreeDriveGuideArea);
        Bold("N ↑",FreeDriveGuideArea.End.X-38,214,13);

        this.Trace(Colors.White,8,_freeDriveOutward.Points);
        this.Trace(UiKit.Blue,4,_freeDriveOutward.Points);
        if(_freeDriveOutward.Arrows.Length>0)DrawMultiline(_freeDriveOutward.Arrows,UiKit.Blue,2.1f,true);
        DrawGuideDashes(_freeDriveReturn,FreeDriveReturnColor);
        if(guide.Branch!=null)DrawGuideDashes(_freeDriveBranch,FreeDriveBranchColor);
        var vehicle=FreeDriveGuidePoint(Game.Bus.GlobalPosition);
        if(guide.Shortcut==",")
        {
            Landmark("Tai Wai Station",new(794,0,-8705),new(-130,-36));
            Landmark("Che Kung Temple",new(1097,0,-8740),new(-55,36));
            Landmark("Chun Shek Estate",new(1476,0,-8760),new(12,-14));
        }
        if(guide.Shortcut=="F1")
        {
            Landmark("Po Yap Road",new(9266,0,-1435),new(50,31));
            Landmark("Ngan O Road",new(9704,0,-2180),new(48,-32));
            Landmark("Po Shun Road",new(8729,0,-1943),new(-164,-22));
        }
        if(guide.Shortcut=="F2")
        {
            Landmark("Po Lam Road North",new(9142,0,-3040),new(52,-14));
            Landmark("Yan King Road",new(8953,0,-3118),new(-143,12));
            Landmark("Po Ning Road",new(9430,0,-2701),new(72,-38));
        }
        if(guide.Shortcut=="F3")
        {
            Landmark("Tseung Lam Highway",new(8595,0,-800),new(-203,14));
            Landmark("Cross Bay Link",new(9329,0,269),new(-150,-4));
            Landmark("Wan Po Road",new(10146,0,-1036),new(57,-15));
        }
        if(guide.Shortcut=="F4")
        {
            Landmark("Shun Lee",new(5401,0,-3582),new(51,-39));
            Landmark("Tsui Lam Road",new(7790,0,-3160),new(-78,-45));
            Landmark("Po Lam Road",new(7062,0,-2699),new(-60,62));
        }
        if(guide.Shortcut=="F5")
        {
            Landmark("Tai Wai Station",new(794,0,-8705),new(-225,22));
            Landmark("Che Kung Temple",new(1097,0,-8740),new(44,38));
            Landmark("Shing Mun River",new(1770,0,-9130),new(62,36));
        }
        if(guide.Shortcut=="F6")
        {
            Landmark("Fo Tan Road",new(2512,0,-10878),new(-133,-25));
            Landmark("Tai Chung Kiu Road",new(2876,0,-10248),new(45,-18));
            Landmark("Sha Tin Centre",new(2004,0,-9792),new(-151,17));
        }
        if(guide.Shortcut=="F7")
        {
            Landmark("Chak Cheung Street",new(4229,0,-13248),new(54,33));
            Landmark("Science Park Road",new(4278,0,-13705),new(-174,-33));
            Landmark("Tolo Harbour",new(4475,0,-14187),new(48,14));
        }
        if(guide.Shortcut=="F8")
        {
            Landmark("Wu Kai Sha",new(7240,0,-14945),new(41,22));
            Landmark("Tai Shui Hang",new(5313,0,-12810),new(56,16));
            Landmark("Ma On Shan Road",new(4653,0,-12160),new(-185,-28));
        }
        if(guide.Shortcut=="F9")
        {
            Landmark("Sha Tin Centre",new(2004,0,-9792),new(-154,-20));
            Landmark("Racecourse",new(3540,0,-11643),new(-120,-29));
            Landmark("University Station",new(3933,0,-13178),new(-154,-26));
            Landmark("Ma On Shan",new(5905,0,-14391),new(-107,-25));
            Landmark("Shek Mun",new(3848,0,-11175),new(44,20));
        }
        // The Alt shortcuts read Option on a Mac, so these eight go by their start.
        if(guide.StartLabel=="Sai Kung Town")
        {
            Landmark("Tai Mong Tsai Road",new(10849,0,-11070),new(-146,5));
            Landmark("Three Fathoms Cove",new(10600,0,-13700),new(10,5));
            Landmark("Sai Sha Road",new(9970,0,-13302),new(-92,23));
        }
        if(guide.StartLabel=="HKUST")
        {
            Landmark("Ngan Ying Road",new(9331,0,-4031),new(-125,11));
            Landmark("Clear Water Bay Road",new(11144,0,-2419),new(-41,-22));
            Landmark("Tai Au Mun Road",new(12086,0,427),new(10,8));
        }
        if(guide.StartLabel=="Pak Tam Chung")
        {
            Landmark("Tai Mong Tsai Road",new(15260,0,-11450),new(-146,2));
            Landmark("Pak Tam Road",new(15995,0,-13023),new(13,5));
            Landmark("Pak Tam Au",new(16470,0,-14050),new(13,5));
        }
        if(guide.StartLabel=="Pak Sha Wan")
        {
            Landmark("Hiram's Highway",new(8356,0,-7294),new(-134,-10));
            Landmark("New Hiram's Highway",new(8336,0,-6253),new(13,-7));
            Landmark("Clear Water Bay Road",new(6496,0,-4263),new(-65,23));
        }
        if(guide.StartLabel=="Tai Po Market")
        {
            Landmark("Kwong Fuk Road",new(-37,0,-16888),new(-150,5));
            Landmark("Tai Po Centre",new(-14,0,-17580),new(-125,5));
            Landmark("Chung Nga Road",new(-9,0,-18000),new(20,5));
        }
        if(guide.StartLabel=="Tai Mei Tuk")
        {
            Landmark("Ting Kok",new(3784,0,-19266),new(-80,-15));
            Landmark("Tai Po Industrial Estate",new(1471,0,-18615),new(-40,-30));
        }
        if(guide.StartLabel=="Tai Wo")
        {
            Landmark("Lam Kam Road Interchange",new(-2668,0,-18392),new(-195,5));
            Landmark("Fanling Highway",new(-1890,0,-20140),new(20,5));
        }
        if(guide.StartLabel=="Pak Shek Kok")
        {
            Landmark("Science Park",new(3093,0,-15077),new(-110,25));
            Landmark("Tolo Highway",new(1689,0,-16026),new(20,-20));
            Landmark("Kwong Fuk Road",new(-272,0,-16958),new(-60,30));
        }
        void Landmark(string name,Vector3 site,Vector2 offset)
        {
            var at=FreeDriveGuidePoint(site);
            var label=at+offset;
            var box=new Rect2(label-new Vector2(5,15),new(TextWidth(name,14)+10,21));
            if(box.Grow(12).HasPoint(vehicle) || at.DistanceTo(vehicle)<14)return;
            DrawLine(at,box.GetCenter(),UiKit.Muted,1.2f,true);
            this.Disc(at,3,UiKit.Ink);
            DrawStyleBox(UiKit.Box(Colors.White,6,UiKit.Hairline,1),box);
            Text(name,label.X,label.Y,14);
        }
        foreach(var (at,label,number) in GuidePins(guide,vehicle))
        {
            if(at!=label)DrawLine(at,label,UiKit.Ink,1.5f,true);
            DrawGuidePin(label,number);
        }
        if(FreeDriveGuideArea.HasPoint(vehicle))DrawMapBus(vehicle);
        else Text($"{Game.Bus.Profile.Name} is outside the route map",1053,421,13);

        Bold("DIRECTIONS",1053,222,13,UiKit.Muted);
        DrawLine(new(1053,251),new(1082,251),UiKit.Blue,4,true);
        Text(guide.IsInfill?"Route":"Outward",1094,256,15);
        if(guide.Return.Length>1)
        {
            DrawDashedLine(new(1053,277),new(1082,277),FreeDriveReturnColor,2.7f,6,true,true);
            Text(guide.SecondaryLegend,1094,282,15,FreeDriveReturnColor);
        }
        if(guide.Branch is {} branch)
        {
            DrawDashedLine(new(1053,303),new(1082,303),FreeDriveBranchColor,2.7f,6,true,true);
            Text(branch.Legend,1094,308,15,FreeDriveBranchColor);
        }
        int labelTop=guide.Branch==null?324:335;
        Text($"1  {guide.StartLabel}",1053,labelTop,15);
        Text($"2  {guide.FinishLabel}",1053,labelTop+24,15);
        if(guide.Return.Length>1)Text($"3  {guide.ReturnLabel}",1053,labelTop+48,15);
        if(guide.Branch!=null)Text($"4  {guide.Branch.ForkLabel}",1053,labelTop+72,15);

        Bold("HONG KONG OVERVIEW",1053,466,13,UiKit.Muted);
        DrawTextureRect(Overview(false).GetTexture(),FreeDriveOverviewArea,false);
        DrawStyleBox(UiKit.Box(Colors.Transparent,4,UiKit.Hairline),FreeDriveOverviewArea);
        var (origin,scale)=MapTransform(false);
        var locator=FreeDriveOverviewArea.Position-MapArea(false).Position+origin+Flat(Game.Bus.GlobalPosition)*scale;
        if(FreeDriveOverviewArea.HasPoint(locator))this.Station(locator,4,UiKit.Ink,2,UiKit.Yellow);
    }

    private void DrawGuideDashes(GuideTrace trace,Color color)
    {
        if(trace.Dashes.Length>0)DrawMultiline(trace.Dashes,color,2.7f,true);
        if(trace.Arrows.Length>0)DrawMultiline(trace.Arrows,color,2.1f,true);
    }

    private List<(Vector2 At,Vector2 Label,string Number)> GuidePins(Main.FreeDriveGuide guide,Vector2 vehicle)
    {
        // A loop is a world-space join. Nearby endpoints still need separate leaders at low zoom.
        bool loop=guide.Outward[0].DistanceTo(guide.Outward[^1])<.12f;
        var pins=new List<(Vector2 At,Vector2 Label,string Number)>(4);
        void Pin(Vector2 at,string number)
        {
            float gap=number.Length==1?22:26;
            bool Free(Vector2 p)=>FreeDriveGuideArea.Grow(-10).HasPoint(p) &&
                (!FreeDriveGuideArea.HasPoint(vehicle) || p.DistanceTo(vehicle)>=gap) &&
                pins.All(pin=>p.DistanceTo(pin.Label)>=gap);
            var label=at;
            if(!Free(at))
                foreach(var direction in new[]{Vector2.Up,Vector2.Down,Vector2.Left,Vector2.Right})
                {
                    var candidate=at+direction*42;
                    if(Free(candidate)){label=candidate;break;}
                }
            pins.Add((at,label,number));
        }
        bool roundTrip=!loop && guide.Return.Length>1 && guide.SecondaryLandmark==null &&
            guide.Outward[0].DistanceTo(guide.Return[^1])<.12f;
        Pin(_freeDriveOutward.Points[0],loop?"1/2":roundTrip?"1/3":"1");
        if(!loop)Pin(_freeDriveOutward.Points[^1],"2");
        if(guide.Return.Length>1 && !roundTrip)
            Pin(guide.SecondaryLandmark is {} landmark?FreeDriveGuidePoint(landmark):_freeDriveReturn.Points[^1],"3");
        if(guide.Branch!=null)Pin(_freeDriveBranch.Points[0],"4");
        return pins;
    }

    private void DrawGuidePin(Vector2 at,string number)
    {
        float radius=number.Length==1?9:13;
        this.Station(at,radius,UiKit.Ink,2);
        BoldCentered(number,at.X,at.Y+4.5f,13);
    }

    private static string FreeDriveCabLabel(Main.FreeDriveGuide guide)
    {
        string separator=guide.Shortcut=="/"?"•":"/";
        return $"{guide.KeyLabel}  {separator}  {guide.CabTitle??guide.Title}";
    }

    internal void CheckFreeDriveGuideMap(Main.FreeDriveGuide guide)
    {
        PrepareFreeDriveGuide(guide);
        if(_freeDriveOutward.Points.Any(at=>!FreeDriveGuideArea.HasPoint(at)) || _freeDriveReturn.Points.Any(at=>!FreeDriveGuideArea.HasPoint(at)) ||
            _freeDriveOutward.Arrows.Length<4 || (guide.Return.Length>1 && (_freeDriveReturn.Arrows.Length<4 || _freeDriveReturn.Dashes.Length<4)))
            throw new InvalidOperationException("The local map must fit the signed route and show its direction");
        if(guide.Branch!=null && (_freeDriveBranch.Points.Any(at=>!FreeDriveGuideArea.HasPoint(at)) ||
            _freeDriveBranch.Arrows.Length<4 || _freeDriveBranch.Dashes.Length<4))
            throw new InvalidOperationException("The shipyard approach must fit the map with a visible trace and direction arrows");
        foreach(var vehicle in new[]{_freeDriveOutward.Points[0],_freeDriveOutward.Points[^1],Vector2.Zero})
        {
            var pins=GuidePins(guide,vehicle);
            if(guide.Shortcut=="I" && pins.Count!=2 || guide.Shortcut=="J" && pins.Single().Number!="1/2")
                throw new InvalidOperationException("Only coincident itinerary endpoints may share a pin");
            for(int i=0;i<pins.Count;i++)
                if(pins[i].Label.DistanceTo(vehicle)<20 || pins.Take(i).Any(p=>p.Label.DistanceTo(pins[i].Label)<21))
                    throw new InvalidOperationException("Overlapping map labels on "+guide.Shortcut);
        }
        void CheckFont(Font font)
        {
            float Width(string label,int size)=>font.GetStringSize(label,HorizontalAlignment.Left,-1,size).X;
            var bold=font==_font?Kit.Bold:font; // the map's title is bold
            // 414 is the label's room on the widest corner card.
            if(Width(FreeDriveCabLabel(guide),15)>414 || bold.Width($"{guide.KeyLabel}   {guide.Title}",24)>867 ||
                Width($"1  {guide.StartLabel}",15)>295 || Width($"2  {guide.FinishLabel}",15)>295 ||
                Width($"3  {guide.ReturnLabel}",15)>295 || Width(guide.SecondaryLegend,15)>250 ||
                guide.Branch is {} branch && (Width(branch.Legend,15)>250 || Width($"4  {branch.ForkLabel}",15)>295))
                throw new InvalidOperationException($"The {guide.Shortcut} itinerary labels must fit in {font.GetFontName()}");
        }
        CheckFont(_font);
        using var fallback=new SystemFont {FontNames=new[]{"DejaVu Sans","sans-serif"}};
        if(fallback.GetFontName()!=_font.GetFontName())CheckFont(fallback);
        if(guide.IsInfill)GD.Print($"ANTILA_KOWLOON_INFILL_GUIDE_OK: {guide.KeyLabel}, signed route arrows, endpoint labels and normal/fallback fonts");
        else GD.Print($"ANTILA_KWUN_TONG_ROUTE_GUIDE_OK: {guide.KeyLabel}, selected map with outward arrows, dashed return and distinct map landmarks");
    }
}
