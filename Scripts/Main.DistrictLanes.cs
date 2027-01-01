using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

// The lanes of a district road, and how its edges run on into those of the next one.
public partial class Main
{
    private const float LaneWidth=4.2f;
    private const float TaperLength=10; // metres along the road for each metre that an edge moves
    private const float PlainStep=.35f; // edges this close to each other stay as they are
    private const float LaneCore=3.4f; // the tables give this much on both sides of a road's line its surface (LANES)
    private const float Lip=.15f; // the most that overlapping surfaces may differ in height
    private const float ClearDeck=5.2f; // from this height a vehicle passes under a deck (SetDeckDepth)
    private const float PointStep=4; // the most between two points of a road

    private const float LaneDash=6; // one dash of a lane line and the gap to the next, as in the road shader
    private const int LeastDashes=3; // a lane that ends sooner than this on both sides is not marked

    // One lane for each 4.2 m of width, four at most, and as many each way on a two-way road. Many roads are 10.5 m wide,
    // just enough for a third lane, so the last .001 absorbs rounding.
    private static int DistrictLanes(float width,bool twoWay)
    {
        int sides=twoWay?2:1;
        return sides*Math.Clamp((int)(width/(LaneWidth*sides)+.501f),1,4/sides);
    }

    // The middle of the lanes beside a road's line, and half their width. They follow an edge that comes closer. A road
    // that turns off a wider one keeps its lanes along the edge that they share.
    private static (float Middle,float Half) LaneBand(float half,Vector2 edges)
    {
        float left=-edges.X+Mathf.Max(0,edges.Y-half),right=edges.Y-Mathf.Max(0,edges.X-half);
        return ((left+right)/2,(right-left)/2);
    }

    private (float Middle,float Half) LaneBandAt(int road,DistrictEdges edges,float along)
    {
        var station=edges.Station;int i=1;
        while(i<station.Length-1 && station[i]<along)i++;
        return LaneBand(HarbourRoads[road].Width/2,edges.At[i-1].Lerp(edges.At[i],(along-station[i-1])/(station[i]-station[i-1])));
    }

    // The middle of each lane of a district road at a distance along it, to the right of its line above zero.
    private float[] LanesAt(int road,float along)
    {
        var edges=DistrictTapers()[road];
        return LaneMiddles(LaneBandAt(road,edges,along),edges.Lanes[(int)(along/LaneDash)]);
    }
    private static float[] LaneMiddles((float Middle,float Half) band,int lanes)
        =>Enumerable.Range(0,lanes).Select(lane=>band.Middle+((2*lane+1f)/lanes-1)*band.Half).ToArray();

    // How many lanes a road has at each dash of its lane lines, so that a line begins and ends between two dashes.
    private int[] LaneCounts(int road,DistrictEdges edges)
    {
        float length=edges.Station[^1];
        // The Wong Nai Chung Road slip road shares its left edge with the through lanes
        // of TD_4982. A second lane here would put two limit postings on the same asphalt.
        if(_harbourRoadIndex.TryGetValue("TD_5250",out int slip) && road==slip)
            return Enumerable.Repeat(1,(int)(length/LaneDash)+1).ToArray();
        var lanes=Enumerable.Range(0,(int)(length/LaneDash)+1)
            .Select(dash=>DistrictLanes(2*LaneBandAt(road,edges,Mathf.Min((dash+.5f)*LaneDash,length)).Half,RoadWays[road]==0)).ToArray();
        for(int from=0,to;from<lanes.Length;from=to)
        {
            for(to=from+1;to<lanes.Length && lanes[to]==lanes[from];)to++;
            int before=from==0?0:lanes[from-1],after=to==lanes.Length?0:lanes[to],beside=Math.Max(before,after);
            if(to-from>=LeastDashes || beside==0 || beside>lanes[from])continue;
            Array.Fill(lanes,beside,from,to-from);
            from=to=0;
        }
        return lanes;
    }

    // Where a drive keeps on the district roads among these, to the right of its way above zero: in the middle of the left
    // lane, or of the right one with a side above zero. A drive can come back along a road the other way, so each point goes
    // with the next one.
    private Dictionary<(Vector3 At,Vector3 Next),float> DriveLanes(string[] ids,float side=-1)
    {
        var result=new Dictionary<(Vector3 At,Vector3 Next),float>();
        Vector3? last=null;
        foreach(string signed in ids)
        {
            int road=_harbourRoadIndex[signed.TrimStart('-')],way=signed.StartsWith('-')?-1:1;
            var points=HarbourRoads[road].Points;
            int first=way>0?0:points.Count-1,end=points.Count-1-first;
            if(DistrictTapers().TryGetValue(road,out var edges))
            {
                for(int i=first;i!=end;i+=way)
                {
                    var lanes=LanesAt(road,edges.Station[i]).Select(lane=>way*lane).ToArray();
                    // The path of a drive keeps the point of the road before at a joint, as in SourcePath.
                    var at=i==first && last is { } joint && joint.DistanceTo(points[i])<.12f?joint:points[i];
                    result[(at,points[i+way])]=side<0?lanes.Min():side>0?lanes.Max():Mathf.Clamp(0,lanes.Min(),lanes.Max());
                }
            }
            last=points[end];
        }
        return result;
    }

    // How far the edges of a road lie from its line at each point, on the -1 side in X and on the +1 side in Y, and the
    // distance of each point along it. Across is the cross-section that it shares with a wider road at its start and end.
    private sealed record DistrictEdges(Vector2[] At,float[] Station,Vector3?[] Across)
    {
        public int[] Lanes=null!; // see LaneCounts
    }
    // One side of a road at one of its ends.
    private readonly record struct ArmEdge(int Road,int End,int Side);
    private Dictionary<int,DistrictEdges>? _districtTapers;

    // The side of a road at each of its points, where a corner keeps the width of both spans, and the distance along it.
    private static (Vector3[] Right,float[] Station) RoadSides(IReadOnlyList<Vector3> points)
    {
        var right=new Vector3[points.Count];var station=new float[points.Count];
        for(int i=1;i<points.Count;i++)
        {
            var side=(points[i]-points[i-1]).Cross(Vector3.Up).Normalized();
            right[i-1]=i==1?side:DistrictCorner(right[i-1],side);
            right[i]=side;
            station[i]=station[i-1]+points[i].DistanceTo(points[i-1]);
        }
        return (right,station);
    }

    // The plan direction in which a road leaves the joint at one of its ends.
    private static Vector2 ArmWay(IReadOnlyList<Vector3> points,int end)
    {
        int step=end==0?1:-1,i=end;
        while(i+step>=0 && i+step<points.Count && points[i].DistanceTo(points[end])<6)i+=step;
        var way=points[i]-points[end];
        return new Vector2(way.X,way.Z).Normalized();
    }

    // Two neighbouring arms of a joint that go straight on into each other share one edge: the wider one narrows towards
    // the joint. But where the narrower one turns off to that side, as a slip road does, its edge starts at the end of
    // the wider one's and runs straight on until it reaches its own lanes.
    private Dictionary<int,DistrictEdges> DistrictTapers()
    {
        if(_districtTapers!=null)return _districtTapers;
        var sides=new Dictionary<int,(Vector3[] Right,float[] Station)>();
        (Vector3[] Right,float[] Station) Sides(int road)=>sides.TryGetValue(road,out var known)?known:sides[road]=RoadSides(HarbourRoads[road].Points);
        var roads=_districtSpeeds.Keys.Concat(_districtApproaches).Select(id=>_harbourRoadIndex[id]).ToDictionary(road=>road,road=>
            new DistrictEdges(Enumerable.Repeat(Vector2.One*(HarbourRoads[road].Width/2),HarbourRoads[road].Points.Count).ToArray(),Sides(road).Station,new Vector3?[2]));
        float Edge(ArmEdge arm,int point)=>!roads.TryGetValue(arm.Road,out var road)?HarbourRoads[arm.Road].Width/2:arm.Side<0?road.At[point].X:road.At[point].Y;
        void Move(ArmEdge arm,int point,float edge)
        {
            ref var at=ref roads[arm.Road].At[point];
            at=arm.Side<0?new(edge,at.Y):new(at.X,edge);
        }
        // The older roads keep their edges, and so does a tunnel, whose walls stand on them.
        bool Fixed(ArmEdge arm,int point)=>!roads.ContainsKey(arm.Road) || _districtBores.TryGetValue(arm.Road,out var bore) && (bore.Lines(point-1) || bore.Lines(point));
        // The points of an arm outward from the joint, with their distance from it.
        IEnumerable<(int Point,float Along)> Outward(ArmEdge arm)
        {
            var station=Sides(arm.Road).Station;
            for(int i=arm.End,step=arm.End==0?1:-1;i>=0 && i<station.Length;i+=step)yield return (i,Mathf.Abs(station[i]-station[arm.End]));
        }
        bool Narrow(ArmEdge arm,float edge)
        {
            if(Edge(arm,arm.End)<=edge+PlainStep || Fixed(arm,arm.End))return false;
            foreach(var (point,along) in Outward(arm))
            {
                if(Edge(arm,point)<=edge+along/TaperLength || Fixed(arm,point))break;
                Move(arm,point,edge+along/TaperLength);
            }
            return true;
        }
        // The foundations on the access road and Hornsey Road project into the
        // surveyed verge. Bring just that edge in, tapering back on either side.
        void Inset(string id,int first,int last,int side,float depth)
        {
            if(!_harbourRoadIndex.TryGetValue(id,out int road) || !roads.TryGetValue(road,out var edges))return;
            var arm=new ArmEdge(road,0,side);
            for(int i=0;i<edges.At.Length;i++)
            {
                float beyond=Mathf.Max(0,Mathf.Max(edges.Station[first]-edges.Station[i],edges.Station[i]-edges.Station[last]));
                float inset=depth-beyond/TaperLength;
                if(inset>0)Move(arm,i,Edge(arm,i)-inset);
            }
        }
        Inset("TD_1525",4,5,1,.45f);
        Inset("TD_2899",16,31,-1,.95f); // foundation 213972 reaches 1.65 m from the line
        var spans=HarbourRoads.SelectMany((road,index)=>road.Points.Skip(1).Select((to,i)=>(Index:index,Start:i,Span:(From:road.Points[i],To:to,road.Width)))).ToArray();
        var cells=ShaTinTerrainIndex(spans.Select(row=>row.Span).ToArray(),0,RoadBinSize);
        // How far another carriageway at a point lies above or below it, where a deck and a vehicle have no room between them.
        float? Taken(Vector3 at,int[] except)
        {
            var plan=new Vector2(at.X,at.Z);
            return !cells.TryGetValue(ShaTinTerrainBin(plan,RoadBinSize),out var near)?null:near.Where(k=>!except.Contains(spans[k].Index)).Select(k=>
            {
                var (from,to,width)=spans[k].Span;
                var (height,distance)=OnSpan(from,to,plan);
                float apart=Mathf.Abs(height-at.Y);
                return distance<width/2 && apart<ClearDeck?apart:(float?)null;
            }).Max();
        }
        bool Ends(int span,int next)=>next<0 || next==spans.Length || spans[next].Index!=spans[span].Index;
        // The outer lanes of a wide road are missing where another carriageway beside it climbs or drops away, two wide ones
        // sharing the room, and inside a bend that is too tight for them. The tables keep the rest clear. The far limb of a
        // loop counts as another carriageway.
        foreach(int road in roads.Keys.Where(road=>HarbourRoads[road].Width>2*LaneCore+.01f).ToArray())
        {
            var points=HarbourRoads[road].Points;var (right,station)=Sides(road);
            float half=HarbourRoads[road].Width/2;
            void Limit(int side,int point,float edge)
            {
                var arm=new ArmEdge(road,0,side);
                if(edge>=Edge(arm,point))return;
                for(int n=0;n<points.Count;n++)
                    if(!Fixed(arm,n))Move(arm,n,Mathf.Min(Edge(arm,n),Mathf.Max(edge,LaneCore)+Mathf.Max(0,Mathf.Abs(station[n]-station[point])-PointStep)/TaperLength));
            }
            // The tangent of half the turn at a point, to the right above zero.
            float Turn(int i)
            {
                if(i==0 || i==points.Count-1)return 0;
                Vector2 into=new(points[i].X-points[i-1].X,points[i].Z-points[i-1].Z),away=new(points[i+1].X-points[i].X,points[i+1].Z-points[i].Z);
                return Mathf.Tan(into.AngleTo(away)/2);
            }
            for(int i=0;i<points.Count;i++)
            {
                // An edge keeps at least half the length of its road.
                float bend=i==0?0:Turn(i-1)+Turn(i);
                if(bend!=0)Limit(Math.Sign(bend),i,(station[i]-station[i-1])/(2*Mathf.Abs(bend)));
                var plan=new Vector2(points[i].X,points[i].Z);
                var first=ShaTinTerrainBin(plan-Vector2.One*half,RoadBinSize);var last=ShaTinTerrainBin(plan+Vector2.One*half,RoadBinSize);
                for(int z=first.Y;z<=last.Y;z++)
                for(int x=first.X;x<=last.X;x++)
                foreach(int k in cells.GetValueOrDefault(new(x,z))??new())
                {
                    var (from,to,width)=spans[k].Span;
                    var start=new Vector2(from.X,from.Z);var axis=new Vector2(to.X,to.Z)-start;
                    float t=(plan-start).Dot(axis)/axis.LengthSquared();
                    // Outside a bend, the nearest place of a road is the corner itself.
                    if(t<0 && Ends(k,k-1) || t>1 && Ends(k,k+1) || spans[k].Index==road && Mathf.Abs(station[spans[k].Start]-station[i])<LoopLength)continue;
                    t=Mathf.Clamp(t,0,1);
                    if(Mathf.Abs(Mathf.Lerp(from.Y,to.Y,t)-points[i].Y) is <Lip or >ClearDeck)continue;
                    var gap=start+axis*t-plan;
                    float room=gap.Length()-Lip,theirs=width/2;
                    if(roads.ContainsKey(spans[k].Index))theirs=Mathf.Min(theirs,Mathf.Max(room/2,room-half));
                    Limit(gap.X*right[i].X+gap.Y*right[i].Z<0?-1:1,i,room-theirs);
                }
            }
        }
        // The edge of a narrower arm that turns off a wider one, up to where it reaches its own lanes.
        (List<(int Point,float Edge)> Rows,Vector3 Across)? Splay(ArmEdge wide,ArmEdge arm,int[] others)
        {
            // Drake Street's full width would carry the access lane through the arcade wall.
            if(arm.End==0 && _harbourRoadIndex.TryGetValue("TD_260017",out int access) && arm.Road==access)return null;
            var points=HarbourRoads[arm.Road].Points;var right=Sides(arm.Road).Right;
            var across=Sides(wide.Road).Right[wide.End].Normalized();
            if(across.Dot(right[arm.End])*arm.Side<0)across=-across;
            float start=Edge(wide,wide.End),length=Sides(arm.Road).Station[^1];
            float close=Mathf.Max(1/TaperLength,(start-Edge(arm,arm.End==0?points.Count-1:0))/length);
            var rows=new List<(int,float)>();
            foreach(var (point,along) in Outward(arm))
            {
                // The walls of an open cut stand on the edges of its road.
                if(Fixed(arm,point) || OpenCutAt(new(points[point].X,points[point].Z)))return null;
                var side=right[point]*arm.Side;
                float facing=side.Dot(across);
                float edge=point==arm.End?start*facing:facing<.6f?0:Mathf.Min((start-(points[point]-points[arm.End]).Dot(across))/facing,start-along*close);
                // It is also done where it reaches the paving of another road, but it may not come to lie over or under one.
                if(Taken(points[point]+side*(edge+ShoulderAt(arm.Road,point,arm.Side)),others)>LaidDeck)return null;
                if(edge<=Edge(arm,point) || Taken(points[point]+side*(edge-.9f),others)!=null)
                    return (rows,across*arm.Side/right[arm.End].Dot(across*arm.Side));
                rows.Add((point,edge));
            }
            return null;
        }
        // Neighbouring arms whose edges run on. Turning is the narrower arm where it turns off from the other.
        var pairs=new List<(ArmEdge A,ArmEdge B,ArmEdge? Turning,int[] Arms)>();
        int refused=0;
        foreach(var joint in Enumerable.Range(0,HarbourRoads.Count).SelectMany(road=>new[]{(Road:road,End:0),(Road:road,End:HarbourRoads[road].Points.Count-1)})
            .GroupBy(arm=>{var at=HarbourRoads[arm.Road].Points[arm.End];return new Vector2I(Mathf.RoundToInt(at.X*20),Mathf.RoundToInt(at.Z*20));})
            .Where(joint=>joint.Count()>1 && joint.Any(arm=>roads.ContainsKey(arm.Road))))
        {
            var arms=joint.Select(arm=>(arm.Road,arm.End,Way:ArmWay(HarbourRoads[arm.Road].Points,arm.End))).OrderBy(arm=>arm.Way.Angle()).ToArray();
            var others=arms.Select(arm=>arm.Road).ToArray();
            for(int k=0;k<arms.Length;k++)
            {
                var (road,end,way)=arms[k];var (next,nextEnd,onward)=arms[(k+1)%arms.Length];
                float turn=180-Mathf.RadToDeg(Mathf.PosMod(onward.Angle()-way.Angle(),Mathf.Tau));
                if(Mathf.Abs(turn)>40)continue;
                var a=new ArmEdge(road,end,end==0?1:-1);var b=new ArmEdge(next,nextEnd,nextEnd==0?-1:1);
                float lead=Edge(a,end)-Edge(b,nextEnd);
                ArmEdge? turning=arms.Length==2 || turn<4 || Mathf.Abs(lead)<=PlainStep?null:lead>0?b:a;
                if(turning is { } arm && Splay(lead>0?a:b,arm,others)==null){turning=null;refused++;}
                pairs.Add((a,b,turning,others));
            }
        }
        bool moved;
        do
        {
            moved=false;
            foreach(var (a,b,turning,_) in pairs)
            {
                if(turning!=b)moved|=Narrow(a,Edge(b,b.End));
                if(turning!=a)moved|=Narrow(b,Edge(a,a.End));
            }
        }while(moved);
        int splayed=0;
        foreach(var (a,b,turning,arms) in pairs)
        {
            if(turning is not { } arm || Splay(arm==a?b:a,arm,arms) is not var (rows,across))continue;
            foreach(var (point,edge) in rows)Move(arm,point,edge);
            roads[arm.Road].Across[arm.End==0?0:1]=across;
            splayed++;
        }
        GD.Print($"ANTILA_DISTRICT_TAPERS: {pairs.Count} road edges run on across a joint, {splayed} of them along a road that turns off, {refused} refused");
        foreach(var (road,edges) in roads)edges.Lanes=LaneCounts(road,edges);
        return _districtTapers=roads;
    }

    // A drive round a district starts in the middle of the left lane, close enough to the edge of the road for a taxi's
    // passenger to wait beside it.
    private void CheckDriveStarts()
    {
        for(int drive=ShaTinCentreIndex;drive<=LastDistrictIndex;drive++)
        {
            var (name,points)=_harbourRoutes[drive];var ids=_harbourRouteSources[drive];
            string start=ids.First(id=>HarbourRoads[_harbourRoadIndex[id.TrimStart('-')]].Points.Contains(points[0]));
            int road=_harbourRoadIndex[start.TrimStart('-')],way=start.StartsWith('-')?-1:1;
            if(!DistrictTapers().TryGetValue(road,out var edges))continue;
            var line=HarbourRoads[road].Points;int point=line.IndexOf(points[0]);
            float left=-way*(HarbourStart(points,0,ids,-1).Position-points[0]).Dot(RoadSides(line).Right[point]);
            float lane=LanesAt(road,edges.Station[point]).Max(lane=>-way*lane),edge=way>0?edges.At[point].X:edges.At[point].Y;
            if(Mathf.Abs(left-lane)>.1f || edge-left>TaxiKerbReach[0])
                throw new Exception($"{name} starts {left:0.0} m left of its line, where the left lane is {lane:0.0} m and the edge {edge:0.0} m from it");
        }
    }

    // A lane line may begin or end only between two dashes, and a lane that both begins and ends on a road lasts for some.
    private void CheckLaneCounts()
    {
        int changes=0;
        foreach(var (road,edges) in DistrictTapers())
        {
            float last=0;int before=0,lanes=LanesAt(road,0).Length;
            for(float at=.25f;at<edges.Station[^1];at+=.25f)
            {
                int now=LanesAt(road,at).Length;
                if(now==lanes)continue;
                float gap=Mathf.Abs(at-Mathf.Round(at/LaneDash)*LaneDash);
                if(gap>.5f || before!=0 && before<lanes && now<lanes && at-last<LeastDashes*LaneDash-.5f)
                    throw new Exception($"{HarbourRoads[road].Name} goes from {before} to {lanes} to {now} lanes at {last:0.0} and {at:0.0} m, at {HarbourRoads[road].Points[0]}");
                (last,before,lanes)=(at,lanes,now);changes++;
            }
        }
        GD.Print($"ANTILA_LANE_COUNTS_OK: {changes} changes of the number of lanes along a district road, all between two dashes");
    }

    // Where a road runs on across a joint, the outer lanes on both of its sides must come to more paving there: not to
    // a wall, nor to the open end of a deck.
    private void CheckDistrictEdges(string area,bool flatCity)
    {
        var space=GetWorld3D().DirectSpaceState;
        using var ray=new PhysicsRayQueryParameters3D();
        bool Hits(Vector3 from,Vector3 to,uint mask)
        {
            ray.From=from;ray.To=to;ray.CollisionMask=mask;
            using var hit=space.IntersectRay(ray);
            return hit.Count>0;
        }
        // The walls of a tunnel keep its width.
        bool Lined(DistrictStrip strip,int end)=>strip.Spans[end==0?0:^1]==DistrictSpan.Lined;
        var ids=_districtSpeeds.Keys.Take(_districtParts[area].Roads).Select(id=>_harbourRoadIndex[id]).ToHashSet();
        int edges=0,faults=0;
        foreach(var joint in _districtStrips.SelectMany(strip=>new[]{(Strip:strip,End:0),(Strip:strip,End:strip.Station.Length-1)})
            .GroupBy(arm=>HarbourRoads[arm.Strip.Index].Points[arm.End]).Where(joint=>joint.Count()>1 && joint.Any(arm=>ids.Contains(arm.Strip.Index))))
        {
            var arms=joint.Select(arm=>(arm.Strip,arm.End,Way:ArmWay(HarbourRoads[arm.Strip.Index].Points,arm.End))).OrderBy(arm=>arm.Way.Angle()).ToArray();
            for(int k=0;k<arms.Length;k++)
            {
                var a=arms[k];var b=arms[(k+1)%arms.Length];
                float turn=Mathf.Abs(180-Mathf.RadToDeg(Mathf.PosMod(b.Way.Angle()-a.Way.Angle(),Mathf.Tau)));
                bool deck=HarbourRoads[a.Strip.Index].Elevated || HarbourRoads[b.Strip.Index].Elevated;
                // Streets that meet at a larger angle have a corner there.
                if(turn>(deck?40:20))continue;
                var bend=(b.Way-a.Way).Normalized();
                foreach(var ((strip,end,way),side,along) in new[]{(a,a.End==0?1:-1,bend),(b,b.End==0?-1:1,-bend)})
                {
                    if(Lined(strip,end))continue;
                    // The line along the edge, to a metre beyond the joint: straight on, or round the bend.
                    var from=joint.Key+strip.Right[end]*(side<0?.47f-strip.Edges[end].X:strip.Edges[end].Y-.47f);
                    var up=Vector3.Up*.5f;
                    edges++;
                    // On a tight hillside bend the first span can turn again within the
                    // six metres used for ArmWay. Follow the exit span as well.
                    var other=strip==a.Strip?b:a;
                    var exit=HarbourRoads[other.Strip.Index].Points[other.End==0?1:^2]-joint.Key;
                    var across=new Vector2(exit.X,exit.Z).Normalized();
                    if(!new[]{-way,along,across}.Any(on=>
                    {
                        var to=from+new Vector3(on.X,0,on.Y);
                        // The retained streets, painted on the flat city's ground at zero, count too, as does all of that ground on
                        // the island's waterfront.
                        bool paved=Hits(to+up,to-up,BusController.GradeSurface|(flatCity?BusController.GroundSurface:0));
                        if(!paved && Mathf.Abs(to.Y)<.005f && (area=="hong-kong-island" || Paved(to)))
                            paved=Hits(to+Vector3.Up*.04f,to-Vector3.Up*.04f,BusController.GroundSurface);
                        return paved && !Hits(from+up,to+up,1);
                    }) && faults++<60)GD.Print($"ANTILA_DISTRICT_EDGE: {strip.Id} ends beside {(strip==a.Strip?b.Strip:a.Strip).Id} at {from}");
                }
            }
        }
        GD.Print($"ANTILA_DISTRICT_EDGES: {area}, {edges} outer lanes come to a joint that they run on across, {faults} end there");
        if(faults>0)throw new Exception($"{faults} outer lanes end at a joint of {area}");
    }
}
