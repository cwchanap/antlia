using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

// The small arrows along one-way streets on the corner map and the local map.
public partial class Hud
{
    // The streets in the open, each line in the direction of travel.
    private readonly List<(Vector2[] Points,Rect2 Bounds)> _oneWayLines=new();
    // The arrows around the view. They keep their place on the street while the map moves.
    private readonly List<(Vector2 At,Vector2 Heading)> _oneWayMarks=new();
    private (Rect2 Around,float Scale,object? Drive) _oneWayMarksFor;

    private void IndexOneWayLine(Vector2[] line,int way)
    {
        if(way==0)return;
        if(way<0)line=line.Reverse().ToArray();
        _oneWayLines.Add((line,GpsBounds(line)));
    }

    private static (Vector2 At,Vector2 Heading) Along(Vector2[] line,float distance)
    {
        int i=1;
        for(float step;i<line.Length-1 && (step=line[i-1].DistanceTo(line[i]))<distance;i++)distance-=step;
        return (line[i-1].MoveToward(line[i],distance),(line[i]-line[i-1]).Normalized());
    }

    private (Vector2 From,Vector2 To)[] NearbySpans(IEnumerable<IEnumerable<Vector2>> lines)=>lines.SelectMany(line=>line.Zip(line.Skip(1),(a,b)=>(From:a,To:b)))
        .Where(span=>SegmentBoundsIntersect(span.From,span.To,_nearbyBounds)).ToArray();
    private (Vector2 From,Vector2 To)[] NearbyTraces()=>NearbySpans(GpsTraces().Select(trace=>trace.Line.Select(Flat)));
    private (Vector2 From,Vector2 To)[] NearbyBridges()=>NearbySpans(_gpsDecks.Where(deck=>deck.Bounds.Intersects(_nearbyBounds)).Select(deck=>deck.Points));
    // Half of a drive's line or a bridge with its white edge, and half an arrow.
    private static float ArrowClearance(GpsView view)=>(view.Mini?13:9)/view.Scale;

    // An arrow in the middle of each line and one more for every further 95 pixels, moved along the line to keep off
    // the others, the bridges and the line of the active drive.
    private void PlaceOneWayArrows(GpsView view,object? drive)
    {
        if(_oneWayMarksFor==(_nearbyBounds,view.Scale,drive))return;
        _oneWayMarksFor=(_nearbyBounds,view.Scale,drive);
        _oneWayMarks.Clear();
        if(view.Scale<.4f)return;
        float scale=view.Scale,clear=ArrowClearance(view);
        var taken=drive==null?NearbyBridges():NearbyBridges().Concat(NearbyTraces()).ToArray();
        foreach(var (line,bounds) in _oneWayLines)
        {
            if(!bounds.Intersects(_nearbyBounds))continue;
            float length=0;
            for(int i=1;i<line.Length;i++)length+=line[i-1].DistanceTo(line[i]);
            if(length*scale<24)continue;
            int count=Math.Max(1,Mathf.RoundToInt(length*scale/95));float share=length/count;
            for(int k=0;k<count;k++)
                foreach(float distance in Main.FromMiddle((k+.5f)*share,share/2-9/scale,6/scale))
                {
                    var mark=Along(line,distance);
                    if(_oneWayMarks.Any(other=>other.At.DistanceTo(mark.At)*scale<13) ||
                        taken.Any(span=>PointSegmentDistanceSquared(mark.At,span.From,span.To)<clear*clear))continue;
                    _oneWayMarks.Add(mark);break;
                }
        }
    }

    // The arrows on screen. The names are laid out after the route, so an arrow keeps off those of the last frame.
    private IEnumerable<(Vector2 Point,Vector2 Ahead)> VisibleArrows(GpsView view)=>
        _oneWayMarks.Select(mark=>(Point:view.Project(mark.At),Ahead:mark.Heading.Rotated(view.Turn)))
            .Where(arrow=>Inside(view,arrow.Point,8) && (view.Mini || !_streetLabels.Any(box=>box.Grow(8).HasPoint(arrow.Point))));

    private void DrawOneWayArrows(GpsView view)
    {
        PlaceOneWayArrows(view,Game.ActiveFreeDriveGuide??(MapShowsService?Game.Route:(object?)null));
        float size=view.Mini?1.15f:Mathf.Clamp(view.Scale,.95f,1.25f);
        var edges=new List<Vector2>();var faces=new List<Vector2>();
        foreach(var (point,heading) in VisibleArrows(view))
        {
            var ahead=heading*size;var side=ahead.Orthogonal();
            Vector2 tip=point+ahead*5.5f,notch=point-ahead*2.2f,left=point-ahead*4+side*4.1f,right=point-ahead*4-side*4.1f;
            edges.AddRange(new[]{tip,left,left,notch,notch,right,right,tip});
            faces.AddRange(new[]{tip,left,notch,tip,notch,right});
        }
        if(edges.Count==0)return;
        DrawMultiline(edges.ToArray(),Colors.White,2.4f*size,true);
        RenderingServer.CanvasItemAddTriangleArray(GetCanvasItem(),Enumerable.Range(0,faces.Count).ToArray(),faces.ToArray(),new[]{UiKit.Muted});
        DrawMultiline(edges.ToArray(),UiKit.Muted,1,true);
    }

    internal void CheckOneWayArrowPixels(Image image)
    {
        int shown=VisibleArrows(NavigationView(Game.MapOpen)).Count(arrow=>InkArea(image,new Rect2(arrow.Point,Vector2.Zero).Grow(4),UiKit.Muted)>=8);
        if(shown<(Game.MapOpen?25:6))throw new Exception($"Only {shown} one-way arrows show on the GPS");
    }

    // Every arrow lies on a government line and points with its traffic, and none lies on a bridge. Every one-way
    // street of some length has one, unless it is a bridge itself.
    private void CheckOneWayMapArrows()
    {
        void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        var streets=Game.OneWaySections().Select(street=>(street.Line,street.Open,Bounds:GpsBounds(street.Line),
            Length:street.Line.Zip(street.Line.Skip(1),(a,b)=>a.DistanceTo(b)).Sum())).ToArray();
        var corner=NavigationView(false);var local=NavigationView(true) with {Scale=LocalScale};
        var most=new Dictionary<float,int>();
        foreach(var start in Enumerable.Range(0,Game.FreeDrivePlaces.Count).Select(place=>Flat(Game.PlacePosition(place))))
        foreach(var view in new[]{corner,local,local with {Scale=.4f},local with {Scale=2.8f}}.Select(view=>view with {Centre=start}))
        {
            SelectGpsRoads(view);PlaceOneWayArrows(view,null);
            var bridges=NearbyBridges();
            bool OnBridge(Vector2 at,float pixels)=>bridges.Any(span=>PointSegmentDistanceSquared(at,span.From,span.To)*view.Scale*view.Scale<pixels*pixels);
            var near=streets.Where(street=>street.Bounds.Intersects(_nearbyBounds)).ToArray();
            foreach(var (at,heading) in _oneWayMarks.Where(mark=>_nearbyBounds.HasPoint(mark.At)))
            {
                Check(!OnBridge(at,6),$"Map arrow on a bridge at {at}, scale {view.Scale}");
                Check(near.Any(street=>street.Line.Zip(street.Line.Skip(1)).Any(span=>(span.Second-span.First).Normalized().Dot(heading)>.99f &&
                    PointSegmentDistanceSquared(at,span.First,span.Second)<.01f)),$"Map arrow against the traffic or off the road at {at}");
            }
            foreach(var (line,open,_,length) in near)
                Check(!open || length*view.Scale<80 || OnBridge(line[line.Length/2],20) ||
                    line.Zip(line.Skip(1)).Any(span=>_oneWayMarks.Any(mark=>(span.Second-span.First).Normalized().Dot(mark.Heading)>.9f &&
                    PointSegmentDistanceSquared(mark.At,span.First,span.Second)*view.Scale*view.Scale<20*20)),$"One-way street without an arrow on the map at {line[line.Length/2]}, scale {view.Scale}");
            most[view.Scale]=Math.Max(most.GetValueOrDefault(view.Scale),_oneWayMarks.Count(mark=>Inside(view,view.Project(mark.At),8)));
        }
        PlaceOneWayArrows(local with {Scale=.39f},null);
        Check(_oneWayMarks.Count==0,"The local map keeps its arrows when it is zoomed far out");
        Check(most[corner.Scale]<=40 && most.Values.Max()<=600,"Too many arrows on a map: "+string.Join(", ",most));
        int touching=0;
        foreach(var stop in Game.Route.Stops)
        foreach(var view in new[]{corner,local}.Select(view=>view with {Centre=Flat(Game.Route.Path.At(stop.Distance,stop.Lane))}))
        {
            SelectGpsRoads(view);
            var traces=NearbyTraces();float clear=ArrowClearance(view);
            int Touching()=>_oneWayMarks.Count(mark=>traces.Any(span=>PointSegmentDistanceSquared(mark.At,span.From,span.To)<clear*clear));
            PlaceOneWayArrows(view,null);touching+=Touching();
            PlaceOneWayArrows(view,Game.Route);
            Check(Touching()==0,$"A map arrow touches the line of the route at {stop.Name}, scale {view.Scale}");
        }
        Check(touching>0,"the route line check needs a one-way street on the route");
        GD.Print("ANTILA_ONE_WAY_MAP_ARROWS_OK: with the traffic on every street; at most "+string.Join(", ",most.Select(row=>$"{row.Value} at scale {row.Key}")));
    }
}
