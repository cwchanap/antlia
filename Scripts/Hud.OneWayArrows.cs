using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

// The small arrows along one-way streets on the corner map and the local map.
public partial class Hud
{
    // The streets in the open, each line in the direction of travel.
    private readonly List<(Vector2[] Points,Rect2 Bounds)> _oneWayLines=new();
    // The arrows around the view, each on its stretch of a street. They keep their place while the map moves.
    private readonly List<(Vector2 At,Vector2 Heading,Vector2[] Line,float Middle,float Reach)> _oneWayMarks=new();
    private (Rect2 Around,float Scale,object? Drive) _oneWayMarksFor;
    private (Vector2 From,Vector2 To)[] _arrowBarriers=Array.Empty<(Vector2,Vector2)>(); // the bridges and the line of the active drive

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
        _arrowBarriers=drive==null?NearbyBridges():NearbyBridges().Concat(NearbyTraces()).ToArray();
        foreach(var (line,bounds) in _oneWayLines)
        {
            if(!bounds.Intersects(_nearbyBounds))continue;
            float length=0;
            for(int i=1;i<line.Length;i++)length+=line[i-1].DistanceTo(line[i]);
            if(length*scale<24)continue;
            int count=Math.Max(1,Mathf.RoundToInt(length*scale/95));float share=length/count;
            for(int k=0;k<count;k++)
            {
                float middle=(k+.5f)*share,reach=share/2-9/scale;
                foreach(var (at,heading) in ArrowSpots(scale,line,middle,reach))
                {
                    if(_oneWayMarks.Any(other=>other.At.DistanceTo(at)*scale<13) || OnBarrier(at,clear))continue;
                    _oneWayMarks.Add((at,heading,line,middle,reach));break;
                }
            }
        }
    }

    // The places for an arrow on a stretch of a street, from its middle outwards.
    private static IEnumerable<(Vector2 At,Vector2 Heading)> ArrowSpots(float scale,Vector2[] line,float middle,float reach)=>
        Main.FromMiddle(middle,reach,6/scale).Select(distance=>Along(line,distance));
    private bool OnBarrier(Vector2 at,float clear)=>_arrowBarriers.Any(span=>PointSegmentDistanceSquared(at,span.From,span.To)<clear*clear);

    // The arrows on screen, on the corner map no more than the 40 nearest to the vehicle. One behind a street name moves
    // along its street to where it shows. The names are laid out after the route, so these are the ones of the last frame.
    private List<(Vector2 Point,Vector2 Ahead)> VisibleArrows(GpsView view)
    {
        bool Shows(Vector2 point)=>Inside(view,point,8) && (view.Mini || !_streetLabels.Any(box=>box.Grow(8).HasPoint(point)));
        var marks=_oneWayMarks.Where(mark=>Inside(view,view.Project(mark.At),8)).ToLookup(mark=>Shows(view.Project(mark.At)));
        var arrows=marks[true].Select(mark=>(Point:view.Project(mark.At),Ahead:mark.Heading.Rotated(view.Turn))).ToList();
        foreach(var (_,_,line,middle,reach) in marks[false])
        foreach(var (at,heading) in ArrowSpots(view.Scale,line,middle,reach))
        {
            var point=view.Project(at);
            if(!Shows(point) || arrows.Any(other=>other.Point.DistanceTo(point)<13) || OnBarrier(at,ArrowClearance(view)))continue;
            arrows.Add((point,heading.Rotated(view.Turn)));break;
        }
        return view.Mini?arrows.OrderBy(arrow=>arrow.Point.DistanceSquaredTo(view.Anchor)).Take(40).ToList():arrows;
    }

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
        if(Game.MapOpen)CheckArrowsBesideNames(NavigationView(true));
    }

    // Every one-way street on the map shows an arrow when the street names leave 30 pixels of it free.
    private void CheckArrowsBesideNames(GpsView view)
    {
        var arrows=VisibleArrows(view).ToArray();var bridges=NearbyBridges();
        foreach(var (line,open) in Game.OneWaySections())
        {
            var street=line.Select(view.Project).ToArray();
            float length=street.Zip(street.Skip(1),(a,b)=>a.DistanceTo(b)).Sum();
            if(!open || length<80 || street.Any(point=>!Inside(view,point,12)) ||
                arrows.Any(arrow=>street.Zip(street.Skip(1)).Any(span=>PointSegmentDistanceSquared(arrow.Point,span.First,span.Second)<4)))continue;
            float free=0;
            for(float distance=12;distance<length-12;distance+=2)
            {
                var point=Along(street,distance).At;var at=view.World(point);
                bool taken=_streetLabels.Any(box=>box.Grow(8).HasPoint(point)) || arrows.Any(arrow=>arrow.Point.DistanceTo(point)<13) ||
                    bridges.Any(span=>PointSegmentDistanceSquared(at,span.From,span.To)*view.Scale*view.Scale<81);
                free=taken?0:free+2;
                if(free>=30)throw new Exception($"A street name hides the arrow of a one-way street at {at}");
            }
        }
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
        _streetLabels.Clear();
        foreach(var start in Enumerable.Range(0,Game.FreeDrivePlaces.Count).Select(place=>Flat(Game.PlacePosition(place))))
        foreach(var view in new[]{corner,local,local with {Scale=.4f},local with {Scale=2.8f}}.Select(view=>view with {Centre=start}))
        {
            SelectGpsRoads(view);PlaceOneWayArrows(view,null);
            var bridges=NearbyBridges();
            bool OnBridge(Vector2 at,float pixels)=>bridges.Any(span=>PointSegmentDistanceSquared(at,span.From,span.To)*view.Scale*view.Scale<pixels*pixels);
            var near=streets.Where(street=>street.Bounds.Intersects(_nearbyBounds)).ToArray();
            foreach(var (at,heading,_,_,_) in _oneWayMarks.Where(mark=>_nearbyBounds.HasPoint(mark.At)))
            {
                Check(!OnBridge(at,6),$"Map arrow on a bridge at {at}, scale {view.Scale}");
                Check(near.Any(street=>street.Line.Zip(street.Line.Skip(1)).Any(span=>(span.Second-span.First).Normalized().Dot(heading)>.99f &&
                    PointSegmentDistanceSquared(at,span.First,span.Second)<.01f)),$"Map arrow against the traffic or off the road at {at}");
            }
            foreach(var (line,open,_,length) in near)
                Check(!open || length*view.Scale<80 || OnBridge(line[line.Length/2],20) ||
                    line.Zip(line.Skip(1)).Any(span=>_oneWayMarks.Any(mark=>(span.Second-span.First).Normalized().Dot(mark.Heading)>.9f &&
                    PointSegmentDistanceSquared(mark.At,span.First,span.Second)*view.Scale*view.Scale<20*20)),$"One-way street without an arrow on the map at {line[line.Length/2]}, scale {view.Scale}");
            most[view.Scale]=Math.Max(most.GetValueOrDefault(view.Scale),VisibleArrows(view).Count);
        }
        foreach(var start in Enumerable.Range(0,Game.FreeDrivePlaces.Count).Select(place=>Flat(Game.PlacePosition(place))))
        {
            // Names over every fourth arrow. The real ones are laid out as the map is drawn.
            var view=local with {Centre=start};
            _streetLabels.Clear();SelectGpsRoads(view);PlaceOneWayArrows(view,null);
            _streetLabels.AddRange(VisibleArrows(view).Where((_,i)=>i%4==0).Select(arrow=>new Rect2(arrow.Point-new Vector2(45,11),new Vector2(90,22))).ToArray());
            CheckArrowsBesideNames(view);
        }
        _streetLabels.Clear();
        // Drake Street in Admiralty, the most crowded place found: the corner map shows the arrows nearest to the vehicle.
        var crowded=corner with {Centre=new(-839.69f,1720.64f),Turn=.7876f};
        SelectGpsRoads(crowded);PlaceOneWayArrows(crowded,null);
        float Away(Vector2 point)=>point.DistanceTo(crowded.Anchor);
        var around=_oneWayMarks.Select(mark=>crowded.Project(mark.At)).Where(point=>Inside(crowded,point,8)).OrderBy(Away).ToArray();
        var shown=VisibleArrows(crowded).Select(arrow=>arrow.Point).ToArray();
        Check(around.Length>40 && shown.Length==40 && shown.Max(Away)<=Away(around[39]),
            $"The corner map shows {shown.Length} of the {around.Length} arrows around Drake Street, not the 40 nearest to the vehicle");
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
