using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class Hud
{
    private const float MapSimplificationTolerance=.35f;
    private const float CoveredRoadDashMinPixels=2f,CoveredRoadDashGapPixels=2.25f;
    private Vector2[][][] _rawMapLines=Array.Empty<Vector2[][]>();
    private (Vector2[] Crossings,Vector2[] Deck)[] _mapBridgeSpans=Array.Empty<(Vector2[],Vector2[])>();
    private (Vector2[] Points,Rect2 Bounds)[] _gpsDecks=Array.Empty<(Vector2[],Rect2)>();
    private readonly HashSet<Vector2[]> _areaCoveredMapLines=new();

    private sealed class MapGeometryBatch
    {
        public Vector2[] Points {get;}
        public int SourceSegments {get;}
        public int VisibleSegments {get;}
        public int RenderedSegments {get;}
        public float MaxErrorPixels {get;}
        public MapGeometryBatch(Vector2[] points,int sourceSegments,int visibleSegments,int renderedSegments,float maxErrorPixels)
            =>(Points,SourceSegments,VisibleSegments,RenderedSegments,MaxErrorPixels)=(points,sourceSegments,visibleSegments,renderedSegments,maxErrorPixels);
    }

    private static Vector2 Flat(Vector3 p)=>new(p.X,p.Z);
    private Vector2 MapPresentationScale=>GetViewport().GetStretchTransform().Scale.Abs();

    private void EnsureRawMapLines()
    {
        if(_rawMapLines.Length>0)return;
        _mapBridgeSpans=Game.HarbourMapBridgeSpans().ToArray();
        _gpsDecks=_mapBridgeSpans.Select(mark=>mark.Deck).Concat(Game.DistrictMapBridges())
            .Select(deck=>(deck,GpsBounds(deck))).ToArray();
        var coverage=Game.HarbourMapCoverage().ToDictionary(row=>row.RoadIndex,row=>row.Covered);
        var streets=new List<Vector2[]>();var tunnels=new List<Vector2[]>();
        for(int index=0;index<Game.HarbourRoads.Count;index++)
        {
            if(Game.ClosedToDrivers(index))continue;
            var road=Game.HarbourRoads[index];
            var points=road.Points.Select(Flat).ToArray();
            int layer=road.Width>=14?4:2;
            int way=road.Elevated?0:Game.RoadWays[index]; // flyovers have no arrows
            if(!coverage.TryGetValue(index,out var covered))
            {
                IndexGpsLine(points,road.Name,road.Tunnel?3:layer);
                if(!road.Tunnel)IndexOneWayLine(points,way);
                (road.Tunnel?tunnels:streets).Add(points);
                continue;
            }

            // Keep the shared endpoint when the stroke changes at a portal.
            int start=0;
            for(int end=1;end<=covered.Length;end++)
            {
                if(end<covered.Length && covered[end]==covered[start])continue;
                var run=points[start..(end+1)];
                if(covered[start])_areaCoveredMapLines.Add(run);
                IndexGpsLine(run,road.Name,covered[start]?3:layer);
                if(!covered[start])IndexOneWayLine(run,way);
                (covered[start]?tunnels:streets).Add(run);
                start=end;
            }
        }
        _rawMapLines=new[]{
            Game.KowloonCoastline.Concat(Game.IslandCoastline).Concat(Game.DistrictMapCoast()).Where(line=>line.Length>1).ToArray(),
            Game.Map.SideRoads.Select(road=>road.Points.Select(Flat).ToArray()).ToArray(),
            streets.ToArray(),tunnels.ToArray()
        };
        // Share the last vertex between sections so a local GPS view can
        // skip the rest of Tolo Harbour without breaking the shoreline.
        const int coastSegments=64;
        foreach(var coast in _rawMapLines[0])
        for(int i=0;i<coast.Length-1;i+=coastSegments)
            IndexGpsLine(coast[i..Math.Min(i+coastSegments+1,coast.Length)],"",0);
        for(int i=0;i<Game.Map.SideRoads.Count;i++)
        {
            IndexGpsLine(_rawMapLines[1][i],Game.Map.SideRoads[i].Name,1);
            // The traffic of a joined street can change its direction along the way.
            var ways=Game.Map.SideRoads[i].Ways;
            for(int start=0,end=1;end<=ways.Count;end++)
            {
                if(end<ways.Count && ways[end]==ways[start])continue;
                IndexOneWayLine(_rawMapLines[1][i][start..(end+1)],ways[start]);
                start=end;
            }
        }
        IndexGpsLine(Game.Map.RoadPoints.Select(Flat).ToArray(),"NATHAN ROAD",4);
    }

    private void DrawMapBridgeMarks(Control canvas,Vector2 pixelOffset,Vector2 pixelScale,Vector2I size,float inkScale,Color roadColor)
    {
        var marks=BuildMapBridgeMarks(pixelOffset,pixelScale,size,inkScale);
        if(marks.Length==0)return;
        canvas.DrawSetTransform(Vector2.Zero,0,Vector2.One);
        canvas.DrawMultiline(marks,Colors.White,3.8f*inkScale,true);
        canvas.DrawMultiline(marks,roadColor.Darkened(.45f),1.35f*inkScale,true);
    }

    private Vector2[] BuildMapBridgeMarks(Vector2 pixelOffset,Vector2 pixelScale,Vector2I size,float inkScale)
    {
        var points=new List<Vector2>();
        foreach(var (crossings,deck) in _mapBridgeSpans)
        {
            var first=pixelOffset+crossings[0]*pixelScale;
            var last=pixelOffset+crossings[^1]*pixelScale;
            var center=(first+last)/2;
            var axis=first==last?((deck[^1]-deck[0])*pixelScale).Normalized():(last-first).Normalized();
            // At overview scale the surveyed span can be less than a pixel. Keep the bridge symbol readable.
            float half=Mathf.Max(3.4f*inkScale,first.DistanceTo(last)/2+2f*inkScale);
            var viewport=new Rect2(Vector2.Zero,(Vector2)size);
            if(!viewport.Grow(half+4f*inkScale).HasPoint(center))continue;

            var from=center-axis*half;
            var to=center+axis*half;
            var wing=axis.Orthogonal()*1.65f*inkScale;
            points.AddRange(new[]{from,to,from-wing,from+wing,to-wing,to+wing});
        }
        return points.ToArray();
    }

    private Vector2[][] ProjectMapLines(int group,Vector2 origin,float scale,Vector2 dashPixels)
    {
        if(group==3)return _rawMapLines[group].SelectMany(line=>ProjectTunnelMapLine(line,origin,scale,dashPixels)).ToArray();
        return _rawMapLines[group].Select(line=>line.Select(p=>origin+p*scale).ToArray()).ToArray();
    }

    private IEnumerable<Vector2[]> ProjectTunnelMapLine(Vector2[] line,Vector2 origin,float scale,Vector2 dashPixels)
    {
        var projected=line.Select(p=>origin+p*scale).ToArray();
        return _areaCoveredMapLines.Contains(line)?DashCoveredMapLine(projected,dashPixels):DashLegacyMapLine(projected);
    }

    private static IEnumerable<Vector2[]> DashLegacyMapLine(Vector2[] line)
    {
        List<Vector2>? run=null;
        for(int i=0;i<line.Length-1;i++)
        {
            if((i+1)%5>2)
            {
                if(run!=null){yield return run.ToArray();run=null;}
                continue;
            }
            run??=new(){line[i]};run.Add(line[i+1]);
        }
        if(run!=null)yield return run.ToArray();
    }

    private static IEnumerable<Vector2[]> DashCoveredMapLine(Vector2[] line,Vector2 pixels)
    {
        var along=new float[line.Length];
        for(int i=1;i<line.Length;i++)along[i]=along[i-1]+((line[i]-line[i-1])*pixels).Length();
        float total=along[^1];
        int count=Mathf.FloorToInt((total+CoveredRoadDashGapPixels)/(CoveredRoadDashMinPixels+CoveredRoadDashGapPixels));
        // Small overview strokes keep their full extent and tunnel color.
        if(count<2){yield return line;yield break;}

        Vector2 Sample(float distance)
        {
            int i=Array.BinarySearch(along,distance);
            if(i>=0)return line[i];
            i=~i;
            return line[i-1].Lerp(line[i],(distance-along[i-1])/(along[i]-along[i-1]));
        }

        float dash=(total-(count-1)*CoveredRoadDashGapPixels)/count;
        for(int i=0;i<count;i++)
        {
            float start=i*(dash+CoveredRoadDashGapPixels),end=i==count-1?total:start+dash;
            var run=new List<Vector2>{i==0?line[0]:Sample(start)};
            for(int j=1;j<along.Length-1;j++)if(along[j]>start && along[j]<end)run.Add(line[j]);
            run.Add(i==count-1?line[^1]:Sample(end));
            yield return run.ToArray();
        }
    }

    private MapGeometryBatch[] BuildMapViewGeometry(bool expanded,Vector2I size)
    {
        EnsureRawMapLines();
        var area=MapArea(expanded);var (origin,scale)=MapTransform(expanded);
        var pixels=(Vector2)size/area.Size;var offset=area.Position*pixels;var presentation=MapPresentationScale;
        var dashPixels=new Vector2(Mathf.Min(pixels.X,presentation.X),Mathf.Min(pixels.Y,presentation.Y));
        var lines=Enumerable.Range(0,4).Select(i=>ProjectMapLines(i,origin,scale,dashPixels)).ToArray();
        var widths=OverviewWidths(expanded);
        return lines.Select((line,i)=>BuildMapGeometry(line,pixels,offset,(Vector2)size,widths[i]*Mathf.Max(pixels.X,pixels.Y),presentation)).ToArray();
    }

    private static MapGeometryBatch BuildMapGeometry(Vector2[][] source,Vector2 pixelScale,Vector2 pixelOffset,Vector2 viewportPixels,float strokeWidthPixels,Vector2 presentationScale)
    {
        float presentationMax=Mathf.Max(presentationScale.X,presentationScale.Y);
        float tolerance=MapSimplificationTolerance/Mathf.Max(.0001f,presentationMax);
        float margin=strokeWidthPixels/2+1+tolerance;
        var clip=new Rect2(-margin,-margin,viewportPixels.X+margin*2,viewportPixels.Y+margin*2);
        var rendered=new List<Vector2>();int sourceSegments=0,visibleSegments=0,renderedSegments=0;float maxErrorPixels=0;
        foreach(var line in source)
        {
            sourceSegments+=Math.Max(0,line.Length-1);
            if(line.Length<2)continue;
            // Simplification only joins existing points. No resulting segment
            // can reach the padded viewport if the line's bounds miss it.
            var first=line[0]*pixelScale-pixelOffset;
            if(!clip.HasPoint(first))
            {
                var low=line[0];var high=low;
                for(int i=1;i<line.Length;i++)
                {
                    low=low.Min(line[i]);high=high.Max(line[i]);
                }
                if(!SegmentBoundsIntersect(low*pixelScale-pixelOffset,high*pixelScale-pixelOffset,clip))continue;
            }
            var pixels=new Vector2[line.Length];pixels[0]=first;
            for(int i=1;i<line.Length;i++)pixels[i]=line[i]*pixelScale-pixelOffset;
            var kept=SimplifyMapLine(pixels,tolerance);
            maxErrorPixels=Mathf.Max(maxErrorPixels,MapLineError(pixels,kept)*presentationMax);
            for(int i=0;i<pixels.Length-1;i++)if(SegmentBoundsIntersect(pixels[i],pixels[i+1],clip))visibleSegments++;
            for(int i=0;i<kept.Length-1;i++)
            {
                int a=kept[i],b=kept[i+1];
                if(!SegmentBoundsIntersect(pixels[a],pixels[b],clip))continue;
                rendered.Add(line[a]);rendered.Add(line[b]);
                renderedSegments++;
            }
        }
        return new(rendered.ToArray(),sourceSegments,visibleSegments,renderedSegments,maxErrorPixels);
    }

    // The nine cells of a stroke as triangles: its ink and a soft edge on every side. The corners fade from the ink outwards.
    private static readonly int[] StrokeTriangles=Enumerable.Range(0,9).SelectMany(cell=>
    {
        int row=cell/3,side=cell%3,at=row*4+side;
        return row+side==2?new[]{at,at+1,at+4,at+1,at+5,at+4}:new[]{at,at+1,at+5,at,at+5,at+4};
    }).ToArray();

    // All strokes of one color as one polygon, which goes with the canvas. DrawMultiline looks the same, but takes
    // 18 canvas instances for each stroke, and the renderer keeps room for them in its three buffers for good.
    private static void DrawMapStrokes(CanvasItem canvas,Vector2[] ends,Color ink,float width)
    {
        if(ends.Length<2)return;
        float soft=1.25f*Mathf.Min(1,width); // the edge of Godot's own soft lines
        var clear=new Color(ink,0);
        var points=new Vector2[ends.Length*8];var colors=new Color[points.Length];var triangles=new int[ends.Length/2*StrokeTriangles.Length];
        Span<Vector2> rows=stackalloc Vector2[4],sides=stackalloc Vector2[4];
        int point=0,corner=0;
        for(int i=0;i<ends.Length;i+=2)
        {
            var along=(ends[i+1]-ends[i]).Normalized();var across=along.Orthogonal();
            (rows[0],rows[1],rows[2],rows[3])=(ends[i]-along*soft,ends[i],ends[i+1],ends[i+1]+along*soft);
            (sides[2],sides[3])=(across*(width/2),across*(width/2+soft));
            (sides[0],sides[1])=(-sides[3],-sides[2]);
            foreach(int index in StrokeTriangles)triangles[corner++]=point+index;
            for(int k=0;k<16;k++,point++)
            {
                int row=k/4,side=k%4;
                points[point]=rows[row]+sides[side];
                colors[point]=row is 1 or 2 && side is 1 or 2?ink:clear;
            }
        }
        RenderingServer.CanvasItemAddTriangleArray(canvas.GetCanvasItem(),triangles,points,colors);
    }

    private static int[] SimplifyMapLine(Vector2[] points,float tolerance)
    {
        if(points.Length<=2)return Enumerable.Range(0,points.Length).ToArray();
        bool closed=points[0].DistanceSquaredTo(points[^1])<.000001f;
        if(!closed)return SimplifyMapLineRange(points,0,points.Length-1,tolerance);
        if(points.Take(points.Length-1).Distinct().Count()<3)return Enumerable.Range(0,points.Length).ToArray();
        int second=1;
        for(int i=2;i<points.Length-1;i++)if(points[i].DistanceSquaredTo(points[0])>points[second].DistanceSquaredTo(points[0]))second=i;
        int third=-1;float farthest=-1;
        for(int i=1;i<points.Length-1;i++)
        {
            if(i==second)continue;
            float distance=PointSegmentDistanceSquared(points[i],points[0],points[second]);
            if(distance>farthest){farthest=distance;third=i;}
        }
        if(third<0 || farthest<.000001f)return Enumerable.Range(0,points.Length).ToArray();
        var anchors=new[]{0,second,third,points.Length-1}.Distinct().Order().ToArray();
        var keep=new bool[points.Length];
        foreach(int anchor in anchors)keep[anchor]=true;
        for(int i=1;i<anchors.Length;i++)SimplifyMapLineRange(points,anchors[i-1],anchors[i],tolerance,keep);
        return Enumerable.Range(0,keep.Length).Where(i=>keep[i]).ToArray();
    }

    private static int[] SimplifyMapLineRange(Vector2[] points,int start,int end,float tolerance)
    {
        var keep=new bool[points.Length];keep[start]=keep[end]=true;
        SimplifyMapLineRange(points,start,end,tolerance,keep);
        return Enumerable.Range(0,keep.Length).Where(i=>keep[i]).ToArray();
    }

    private static void SimplifyMapLineRange(Vector2[] points,int start,int end,float tolerance,bool[] keep)
    {
        float toleranceSquared=tolerance*tolerance;var pending=new Stack<(int Start,int End)>();pending.Push((start,end));
        while(pending.Count>0)
        {
            var (a,b)=pending.Pop();float max=toleranceSquared;int farthest=-1;
            for(int i=a+1;i<b;i++)
            {
                float distance=PointSegmentDistanceSquared(points[i],points[a],points[b]);
                if(distance>max){max=distance;farthest=i;}
            }
            if(farthest<0)continue;
            keep[farthest]=true;pending.Push((a,farthest));pending.Push((farthest,b));
        }
    }

    private static float PointSegmentDistanceSquared(Vector2 point,Vector2 a,Vector2 b)
    {
        var delta=b-a;float length=delta.LengthSquared();
        if(length<.000001f)return point.DistanceSquaredTo(a);
        float t=Mathf.Clamp((point-a).Dot(delta)/length,0,1);
        return point.DistanceSquaredTo(a+delta*t);
    }

    private static float MapLineError(Vector2[] points,int[] kept)
    {
        if(kept.Length<2)return 0;
        int segment=0;float errorSquared=0;
        for(int i=0;i<points.Length;i++)
        {
            while(segment<kept.Length-2 && i>kept[segment+1])segment++;
            errorSquared=Mathf.Max(errorSquared,PointSegmentDistanceSquared(points[i],points[kept[segment]],points[kept[segment+1]]));
        }
        return Mathf.Sqrt(errorSquared);
    }

    private static bool SegmentBoundsIntersect(Vector2 a,Vector2 b,Rect2 bounds)
        =>Mathf.Max(a.X,b.X)>=bounds.Position.X && Mathf.Min(a.X,b.X)<=bounds.End.X &&
            Mathf.Max(a.Y,b.Y)>=bounds.Position.Y && Mathf.Min(a.Y,b.Y)<=bounds.End.Y;

    public void CheckMapGeometry()
    {
        void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        // More land changes the map scale, even for existing districts.
        // Disjoint text boxes can still point across each other.
        var captions=OverviewCaptions();
        for(int i=0;i<captions.Length;i++)
        for(int j=0;j<i;j++)
        {
            var a=captions[i];var b=captions[j];
            if(Geometry2D.SegmentIntersectsSegment(a.From,a.To,b.From,b.To).VariantType!=Variant.Type.Nil)
                throw new Exception($"Crossed map labels for {a.Label} and {b.Label}");
        }
        if(Game.HasKaiTakDrive || Game.HasDiamondHillDrive)
            foreach(var route in Game.Routes)
            {
                Game.LoadLine(route);
                CheckServiceMarkerSpacing(route);
                var (districts,stops)=ExpandedMapLabels(route);
                for(int i=0;i<districts.Length;i++)
                {
                    var label=districts[i];
                    Check(ExpandedMapArea.Encloses(label) && !districts.Where((_,index)=>index!=i).Any(d=>d.Grow(3).Intersects(label)) &&
                        !stops.Any(s=>s.Grow(3).Intersects(label)),"District label must stay inside the map and clear of other labels: "+DistrictLabels().ElementAt(i).Label+" "+label);
                }
            }
        var straight=Enumerable.Range(0,1001).Select(i=>new Vector2(i,0)).ToArray();
        var straightKept=SimplifyMapLine(straight,MapSimplificationTolerance);
        Check(straightKept.Length==2 && straightKept[0]==0 && straightKept[^1]==straight.Length-1,"Dense straight map line must keep only its endpoints");
        var turn=new[]{Vector2.Zero,new Vector2(10,0),new Vector2(10,10)};var turnKept=SimplifyMapLine(turn,MapSimplificationTolerance);
        Check(turnKept.SequenceEqual(new[]{0,1,2}),"Map simplification must retain a visible turn corner");
        var loop=new List<Vector2>();
        for(int x=0;x<=10;x++)loop.Add(new(x,0));for(int y=1;y<=10;y++)loop.Add(new(10,y));
        for(int x=9;x>=0;x--)loop.Add(new(x,10));for(int y=9;y>0;y--)loop.Add(new(0,y));loop.Add(Vector2.Zero);
        var loopPoints=loop.ToArray();var loopKept=SimplifyMapLine(loopPoints,MapSimplificationTolerance);
        Check(loopKept[0]==0 && loopKept[^1]==loopPoints.Length-1 && loopKept.Select(i=>loopPoints[i]).Distinct().Count()>=3,
            "Closed map loops must retain their closure and at least three vertices");
        var degenerate=new[]{new Vector2(4,7),new Vector2(4,7),new Vector2(9,7)};var degenerateKept=SimplifyMapLine(degenerate,MapSimplificationTolerance);
        Check(degenerateKept[0]==0 && degenerateKept[^1]==degenerate.Length-1 && MapLineError(degenerate,degenerateKept)<=MapSimplificationTolerance,
            "Short and duplicate map points must simplify without losing endpoints");
        Check(MapLineError(turn,turnKept)<=MapSimplificationTolerance,"Synthetic turn exceeds the map error budget");
        var junction=BuildMapGeometry(new[]{new[]{Vector2.Zero,new Vector2(10,0)},new[]{new Vector2(10,0),new Vector2(10,10)}},
            Vector2.One,Vector2.Zero,new Vector2(20,20),1,Vector2.One);
        var visibleTurn=BuildMapGeometry(new[]{turn},Vector2.One,Vector2.Zero,new Vector2(20,20),1,Vector2.One);
        Check(junction.Points.Length==4 && junction.Points.Length==junction.RenderedSegments*2 &&
            junction.Points.Count(p=>p==new Vector2(10,0))==2 &&
            visibleTurn.Points.Length==4 && visibleTurn.RenderedSegments==2 &&
            visibleTurn.Points.Contains(Vector2.Zero) && visibleTurn.Points.Contains(new Vector2(10,0)) && visibleTurn.Points.Contains(new Vector2(10,10)),
            "Map batches must keep separate junction segments as even endpoint pairs and retain a visible 3-point turn");

        var crossing=new[]{new Vector2(-110,-5),new Vector2(20,-5)};
        var clipped=BuildMapGeometry(new[]{crossing},Vector2.One,new Vector2(-100,-100),new Vector2(100,100),2,Vector2.One);
        var outside=BuildMapGeometry(new[]{new[]{new Vector2(-500,-500),new Vector2(-400,-400)}},Vector2.One,new Vector2(-100,-100),new Vector2(100,100),2,Vector2.One);
        Check(clipped.RenderedSegments==1 && clipped.VisibleSegments==1 && outside.RenderedSegments==0,
            "Viewport clipping must retain crossing segments under negative route bounds and reject distant segments");
        var bend=new[]{new Vector2(-60,4),new Vector2(8,4),new Vector2(-50,12)};
        var returning=BuildMapGeometry(new[]{bend},Vector2.One,Vector2.Zero,new Vector2(20,20),1,Vector2.One);
        Check(returning.VisibleSegments==2 && returning.Points.SequenceEqual(new[]{bend[0],bend[1],bend[1],bend[2]}),
            "Keep a road that enters the map and doubles back through the same edge");
        var scaledCurve=BuildMapGeometry(new[]{new[]{new Vector2(0,10),new Vector2(1,10.2f),new Vector2(2,10)}},
            Vector2.One,Vector2.Zero,new Vector2(100,100),2,new Vector2(2,2));
        var paddedEdge=BuildMapGeometry(new[]{new[]{new Vector2(-2.1f,50),new Vector2(-1.9f,50)}},
            Vector2.One,Vector2.Zero,new Vector2(100,100),2,new Vector2(2,2));
        Check(scaledCurve.Points.Length==4 && scaledCurve.Points.Contains(new Vector2(1,10.2f)) && scaledCurve.MaxErrorPixels<=.35f &&
            paddedEdge.RenderedSegments==1,"Physical-pixel scaling must tighten RDP and retain strokes at the padded viewport edge");

        EnsureRawMapLines();
        CheckKowloonAreaMapCoverage();
        CheckMapBridgeMarks();
        CheckOneWayMapArrows();
        var mini=BuildMapViewGeometry(false,OverviewSize(false));var full=BuildMapViewGeometry(true,OverviewSize(true));
        Report("mini",mini);Report("full",full);
        foreach(var route in Game.Routes)
        {
            Game.LoadLine(route);
            var bounds=RouteMapBounds(route);var geometry=BuildRouteMapGeometry(bounds,_routeMap.Size);
            int before=geometry.Sum(batch=>batch.SourceSegments),visible=geometry.Sum(batch=>batch.VisibleSegments),after=geometry.Sum(batch=>batch.RenderedSegments);
            float error=geometry.Max(batch=>batch.MaxErrorPixels);
            Check(before>0 && visible>0 && after>0 && after<before && geometry.All(batch=>batch.Points.Length==batch.RenderedSegments*2) &&
                error<=MapSimplificationTolerance+.0001f,
                $"{route.Number} visible road geometry failed its {MapSimplificationTolerance:0.00} px map error budget: {before}/{visible}/{after}, max {error:0.000}");
            var scale=RouteMapArea.Size.X/bounds.Size.X;var pixel=(Vector2)_routeMap.Size/RouteMapArea.Size;
            var viewport=(Vector2)_routeMap.Size;
            Check(route.Path.Points.All(p=>{
                var at=(Flat(p)-bounds.Position)*scale*pixel.X;
                return at.X>=0 && at.Y>=0 && at.X<=viewport.X && at.Y<=viewport.Y;
            }),$"{route.Number} preview route fell outside its dynamic map bounds");
            GD.Print($"ANTILA_MAP_GEOMETRY_ROUTE: {route.Number} {visible}/{before} visible source segments; {after} drawn; max {error:0.000} px");
        }
        GD.Print("ANTILA_MAP_GEOMETRY_OK: endpoint, turn, loop, degenerate, negative-bounds clipping and every route's coverage");

        void Report(string name,MapGeometryBatch[] batches)
        {
            int before=batches.Sum(batch=>batch.SourceSegments),visible=batches.Sum(batch=>batch.VisibleSegments),after=batches.Sum(batch=>batch.RenderedSegments);
            float error=batches.Max(batch=>batch.MaxErrorPixels);
            Check(before>0 && visible>0 && after>0 && after<before && batches.All(batch=>batch.Points.Length==batch.RenderedSegments*2) &&
                error<=MapSimplificationTolerance+.0001f,
                $"{name} map geometry failed its {MapSimplificationTolerance:0.00} px error budget: {before}/{visible}/{after}, max {error:0.000}");
            GD.Print($"ANTILA_MAP_GEOMETRY_{name.ToUpperInvariant()}: {visible}/{before} visible source segments; {after} drawn; max {error:0.000} px");
        }
    }

    private Vector2I OverviewSize(bool expanded)=>(expanded?_regionalMap:_guideInset)?.Size??(Vector2I)MapArea(expanded).Size;

    private void CheckMapBridgeMarks()
    {
        if(!Game.HasSoUkTaiPoMapBridges)return;
        int crossings=_mapBridgeSpans.Sum(span=>span.Crossings.Length);
        if(_mapBridgeSpans.Length!=2 || crossings!=5)
            throw new Exception("So Uk and Tai Po map needs two bridge marks across the five declared road crossings");

        foreach(bool expanded in new[]{false,true})
        {
            var area=MapArea(expanded);
            var (origin,scale)=MapTransform(expanded);
            var size=OverviewSize(expanded);
            var pixels=(Vector2)size/area.Size;
            CheckMarks((origin-area.Position)*pixels,pixels*scale,size,Mathf.Min(pixels.X,pixels.Y));
        }
        // A local guide uses the same marks in its own pixel coordinates and clips distant crossings.
        var localCenter=_mapBridgeSpans[0].Crossings[0];
        var localSize=new Vector2I(200,160);
        var localScale=new Vector2(.32f,.32f);
        var localOffset=(Vector2)localSize/2-localCenter*localScale;
        if(BuildMapBridgeMarks(localOffset,localScale,localSize,1).Length!=6)
            throw new Exception("Local route guide must keep its nearby bridge and omit the one outside the survey view");

        GD.Print($"ANTILA_SO_UK_TAI_PO_MAP_BRIDGES_OK: {_mapBridgeSpans.Length} map marks cover {crossings} crossings in the overview, inset and route guide");

        void CheckMarks(Vector2 offset,Vector2 scale,Vector2I size,float inkScale)
        {
            var marks=BuildMapBridgeMarks(offset,scale,size,inkScale);
            if(marks.Length!=6*_mapBridgeSpans.Length)
                throw new Exception("Overview must show both reviewed bridge marks");
            for(int i=0;i<_mapBridgeSpans.Length;i++)
            {
                var from=marks[6*i];var to=marks[6*i+1];
                if(from.DistanceTo(to)<6.7f*inkScale ||
                    _mapBridgeSpans[i].Crossings.Any(at=>PointSegmentDistanceSquared(offset+at*scale,from,to)>inkScale*inkScale))
                    throw new Exception("Bridge map mark must be readable and cover its declared intersections");
            }
        }
    }

    private void CheckKowloonAreaMapCoverage()
    {
        var coverage=Game.HarbourMapCoverage().ToDictionary(row=>row.RoadIndex,row=>row.Covered);

        var closed=Game.HarbourRoads[Enumerable.Range(0,Game.HarbourRoads.Count).Single(Game.ClosedToDrivers)].Points.Select(Flat).ToArray();
        if(_gpsRoads.Any(road=>road.Points.SequenceEqual(closed)) || _rawMapLines[2].Any(line=>line.SequenceEqual(closed)))
            throw new Exception("The GPS and overview maps must leave out the turn that is closed on Argyle Street");

        IEnumerable<(Vector2,Vector2)> ExpectedSegments(bool covered,bool legacyDashes=false)
        {
            for(int index=0;index<Game.HarbourRoads.Count;index++)
            {
                if(Game.ClosedToDrivers(index))continue;
                var road=Game.HarbourRoads[index];
                coverage.TryGetValue(index,out var segments);
                if(legacyDashes && segments!=null)continue;
                for(int i=0;i<road.Points.Count-1;i++)
                    if((segments?[i]??road.Tunnel)==covered && (!legacyDashes || (i+1)%5<=2))
                        yield return (Flat(road.Points[i]),Flat(road.Points[i+1]));
            }
        }

        var legacyDashes=_rawMapLines[3].Where(line=>!_areaCoveredMapLines.Contains(line))
            .SelectMany(line=>ProjectTunnelMapLine(line,Vector2.Zero,1,Vector2.One)).SelectMany(line=>line.Zip(line.Skip(1)));
        if(!ExpectedSegments(true,true).SequenceEqual(legacyDashes))
            throw new Exception("Harbour map must preserve the original tunnel dash endpoints");
        if(coverage.Count==0)return;

        for(int group=2;group<=3;group++)
            if(!ExpectedSegments(group==3).SequenceEqual(_rawMapLines[group].SelectMany(line=>line.Zip(line.Skip(1)))))
                throw new Exception("Harbour map must draw each road segment with its reviewed cover status");

        CheckCoveredMapDashes(false);CheckCoveredMapDashes(true);
        GD.Print($"ANTILA_KOWLOON_AREA_MAP_COVERAGE_OK: {coverage.Values.Sum(line=>line.Count(covered=>!covered))} exposed and "+
            $"{coverage.Values.Sum(line=>line.Count(covered=>covered))} covered underpass segments");
    }

    private void CheckCoveredMapDashes(bool expanded)
    {
        var (origin,scale)=MapTransform(expanded);
        int solid=0,dashed=0;
        static float Length(Vector2[] run)=>run.Zip(run.Skip(1),(a,b)=>a.DistanceTo(b)).Sum();
        foreach(var line in _areaCoveredMapLines)
        {
            var projected=line.Select(point=>origin+point*scale).ToArray();
            var runs=ProjectTunnelMapLine(line,origin,scale,Vector2.One).ToArray();
            if(Length(projected)<2*CoveredRoadDashMinPixels+CoveredRoadDashGapPixels)
            {
                if(runs.Length!=1 || !runs[0].SequenceEqual(projected))
                    throw new Exception("Short covered roads must keep a full map stroke");
                solid++;
                continue;
            }
            if(runs.Length<2 || runs[0][0]!=projected[0] || runs[^1][^1]!=projected[^1] ||
                runs.Any(run=>Length(run)<CoveredRoadDashMinPixels-.001f) ||
                runs.Zip(runs.Skip(1),(a,b)=>a[^1].DistanceTo(b[0])).Any(gap=>gap<2))
                throw new Exception("Covered roads must preserve the portals and show readable map dash gaps");
            dashed++;
        }
        GD.Print($"ANTILA_KOWLOON_AREA_MAP_DASHES_OK: {(expanded?"expanded":"mini")}, {dashed} dashed and {solid} short solid tunnel strokes at 1×");
    }
}
