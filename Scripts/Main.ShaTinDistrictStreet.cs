using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class Main
{
    private enum DistrictSpan:byte {Street,Deck,Sunk,Lined}
    // Spans[i] is the kind of the road between points i and i+1.
    // Depth is the thickness of a deck at each point. Edges lie this far from the line, and Flare widens an inner corner,
    // on the -1 side in X and the +1 side in Y.
    // Wedge is the corner of the next arm that the outside of a bend is paved to, at the start and at the end.
    // Cap is the tip of the triangle that fills the outside of a fork, beyond the start and the end.
    private sealed record DistrictStrip(string Id,int Index,Vector3[] Right,float[] Station,DistrictSpan[] Spans,float[] Depth,Vector2[] Edges,Vector2[] Flare,Vector3?[] Wedge,Vector3?[] Cap)
    {
        // A facing below a sloping junction must stop at the fitted asphalt.
        public Dictionary<Vector2,float>? FittedEdges;
        public Vector3 WallTop(Vector3 edge)
        {
            if(FittedEdges!=null && FittedEdges.TryGetValue(new(edge.X,edge.Z),out float level))
                edge.Y=level;
            return edge;
        }
    }
    // The points From..To of a strip that share their meshes: a whole road, or a part of a tunnel road.
    private readonly record struct DistrictPiece(DistrictStrip Strip,int From,int To,bool Lined);
    private const float DistrictPieceLength=64;
    private const float DeckShoulder=1.15f; // the paving between the edge of a deck's lane and its parapet
    private readonly List<DistrictStrip> _districtStrips=new();
    private readonly Dictionary<int,DistrictStrip> _districtStripOf=new(); // by road, while the roads are built

    private DistrictSpan[] DistrictSpans(int index)
    {
        var road=HarbourRoads[index];
        var points=road.Points;
        bool bore=_districtBores.TryGetValue(index,out var lining);
        _districtBridges.TryGetValue(index,out var bridges);
        var spans=new DistrictSpan[points.Count-1];
        for(int i=0;i<spans.Length;i++)
        {
            var a=points[i];var b=points[i+1];
            spans[i]=bore && lining.Lines(i)?DistrictSpan.Lined
                :road.Elevated || bridges!=null && bridges.Any(range=>i>=range.First && i<range.Last)?DistrictSpan.Deck
                // No district ground is drawn over a cut in the flat city.
                :Mathf.Min(a.Y,b.Y)<-.035f && !DistrictGroundAt(new((a.X+b.X)/2,(a.Z+b.Z)/2))?DistrictSpan.Sunk
                :DistrictSpan.Street;
        }
        return spans;
    }

    private static IEnumerable<DistrictPiece> DistrictPieces(DistrictStrip strip)
    {
        int count=strip.Spans.Length;
        int first=Array.IndexOf(strip.Spans,DistrictSpan.Lined),last=Array.LastIndexOf(strip.Spans,DistrictSpan.Lined)+1;
        if(first<0){yield return new(strip,0,count,false);yield break;}
        if(first>0)yield return new(strip,0,first,false);
        // The Compatibility renderer lights a mesh with at most eight lamps, so a bore is cut into short meshes.
        var station=strip.Station;
        int pieces=Mathf.CeilToInt((station[last]-station[first])/DistrictPieceLength);
        for(int k=1,from=first;from<last;k++)
        {
            float at=Mathf.Lerp(station[first],station[last],(float)k/pieces);
            int to=from+1;
            while(to<last && Mathf.Abs(station[to+1]-at)<=Mathf.Abs(station[to]-at))to++;
            if(k>=pieces)to=last;
            yield return new(strip,from,to,true);
            from=to;
        }
        if(last<count)yield return new(strip,last,count,false);
    }

    // The closest point of a road span in plan: its height, and how far away it is.
    private static (float Height,float Distance) OnSpan(Vector3 from,Vector3 to,Vector2 at)
    {
        var start=new Vector2(from.X,from.Z);var axis=new Vector2(to.X,to.Z)-start;
        float t=Mathf.Clamp((at-start).Dot(axis)/Mathf.Max(.001f,axis.LengthSquared()),0,1);
        return (Mathf.Lerp(from.Y,to.Y,t),at.DistanceTo(start+axis*t));
    }

    // Terrain is lowered to seat the road beneath a bridge or tunnel mouth.
    // Stop the kerb's retaining wall above that road, even on an unmarked overpass.
    private Vector3 DistrictFoot(Vector3 p)
    {
        var plan=new Vector2(p.X,p.Z);
        float foot=ShaTinGroundHeight(plan)-.2f,lip=p.Y-.35f;
        if(foot<lip)
        {
            var (spans,_,cells)=EveryRoadSpan();
            if(cells.TryGetValue(ShaTinTerrainBin(plan,RoadBinSize),out var near))
                foreach(int index in near)
                {
                    var (from,to,width)=spans[index];
                    if(Mathf.Min(from.Y,to.Y)>p.Y-3 || Mathf.Max(from.Y,to.Y)+ShaTinShellHeight<=foot)continue;
                    var (floor,distance)=OnSpan(from,to,plan);
                    // Include half a sample on either side so the sloping edge clears the opening.
                    if(p.Y-floor>3 && distance<width/2+2)foot=Mathf.Max(foot,floor+ShaTinShellHeight);
                }
        }
        return new(p.X,Mathf.Min(foot,lip),p.Z);
    }

    // At shared junctions the new branches overlap the existing through
    // road. Follow its transverse section, including on the 8.5% climb at
    // Hung Mui Kuk. A small inset keeps the two asphalt faces distinct.
    // The through roads are the streets of older Sha Tin, then the sloping ones of the older city.
    private (Vector3 From,Vector3 To,float Width)[] _throughSpans=null!;
    private Dictionary<Vector2I,List<int>> _throughCells=null!;
    private Vector3 SeatOnStreet(DistrictStrip strip,float along,Vector3 p)
    {
        // Carry the 8.5% crossfall to the shoulder of Hung Mui Kuk Road, then
        // unwind it before the bend. The first sample off the main road sits
        // 1.3 m beyond the shoulder. Bring the change in slope back to the join.
        if(strip.Id=="TD_59540" && along is >3 and <12)
        {
            var side=strip.Right[0];
            float x=side.Dot(p-HarbourRoads[strip.Index].Points[0]);
            if(along<5)p.Y+=.06f-.09f*x;
            else if(along<9)
            {
                p+=side.Cross(Vector3.Up)*1.3f;
                p.Y+=.11f-.085f*x;
            }
            else p.Y+=.02f-.015f*x;
            return p;
        }
        var at=new Vector2(p.X,p.Z);
        if(!_throughCells.TryGetValue(ShaTinTerrainBin(at),out var spans))return p;
        bool first=along<strip.Station[^1]/2;
        bool nearEnd=(first?along:strip.Station[^1]-along)<9;
        var points=HarbourRoads[strip.Index].Points;
        var end=points[first?0:^1];
        var ahead=(points[first?1:^2]-end).Normalized();
        float best=float.PositiveInfinity,height=p.Y,half=0;
        foreach(int index in spans)
        {
            var (a,b,width)=_throughSpans[index];
            var (level,gap)=OnSpan(a,b,at);
            if(gap>=best || gap>width/2+1)continue;
            // Distinct adjacent carriageways already have separate profiles. The street
            // under the branch's end may slope well away across the branch's width.
            // In the older city, only the end of a new side street of Tsuen Wan follows the street. The districts finished
            // before it keep their surfaces: where a ramp bends and drops, a twist at its foot can lift a tyre of the bus.
            var start=new Vector2(a.X,a.Z);var axis=new Vector2(b.X,b.Z)-start;
            bool under=nearEnd && Mathf.Abs((new Vector2(end.X,end.Z)-start).Cross(axis))<axis.Length();
            bool city=index>=_shaTinSurfaceSpans.Count;
            if(city && (!under || strip.Index<_tsuenWanRoadStart || Mathf.Abs(ahead.Dot((b-a).Normalized()))>.5f))continue;
            if(Mathf.Abs(level-p.Y)>(under?.45f:.135f))continue;
            best=gap;half=width/2;height=level;
        }
        if(float.IsFinite(best))
            p.Y=Mathf.Lerp(height-.018f,p.Y,Mathf.Clamp(best-half,0,1));
        return p;
    }

    // Extend each corner along the bisector so both spans keep their width.
    // Limit the miter on hairpins to keep it inside the adjacent plots.
    private static Vector3 DistrictCorner(Vector3 incoming,Vector3 outgoing)
    {
        var side=(incoming+outgoing).Normalized();
        return side/Mathf.Max(.74f,side.Dot(incoming));
    }

    private float DistrictEdge(DistrictStrip strip,int point,int side,bool flare=true)
    {
        float half=side<0?strip.Edges[point].X:strip.Edges[point].Y;
        var spans=strip.Spans;
        bool Beside(DistrictSpan kind)=>point>0 && spans[point-1]==kind || point<spans.Length && spans[point]==kind;
        if(!HarbourRoads[strip.Index].Elevated)
        {
            // A cut is only as wide as its road, so a sunk road keeps a plain edge.
            float corner=flare?side<0?strip.Flare[point].X:strip.Flare[point].Y:0;
            return (half+(Beside(DistrictSpan.Sunk)?0:Mathf.Max(SwingRoom(strip,point,side),corner)))*side;
        }
        // A turning double-decker sweeps beyond its wheels. Leave a paved
        // shoulder between the painted running lane and the solid parapet,
        // but not in a tunnel, whose walls stand on the edge of the lane.
        return side*(half+(Beside(DistrictSpan.Lined)?0:ShoulderAt(strip.Index,point,side)));
    }

    // The width of a deck's shoulder at one of its points.
    private float ShoulderAt(int road,int point,int side)
    {
        if(!HarbourRoads[road].Elevated)return 0;
        var flags=_districtVerges[road];
        int adjacent=(point>0?flags[point-1]:0) | (point<flags.Length?flags[point]:0);
        return (adjacent&(side<0?1:2))==0?0:DeckShoulder;
    }

    // Widen the shoulder on tight turns and taper back to the normal kerb line.
    private static float SwingRoom(DistrictStrip strip,int point,int side)
    {
        float start=strip.Station[point];
        float distance=(strip.Id,side) switch
        {
            // From Chiu Shun Road around the median into Ngan O Road.
            ("TD_101880",1)=>start,
            // The acute exit from Cross Bay Link needs both shoulders.
            ("TD_278124",_)=>start,
            // From Tai Mong Tsai Road back through the lay-by.
            ("TD_62195",1)=>strip.Station[^1]-start,
            // The turning loop at Wong Shek Pier.
            ("TD_61572",-1)=>start,
            // Clear Water Bay Road at Choi Hung, where the bus swings right before the sharp left turn uphill.
            ("TD_103253",-1)=>strip.Station[^1]-start,
            ("TD_102166",-1)=>start,
            // A double-decker returning from Gough Hill swings over the outer edge of uphill Peak Road.
            ("TD_841",-1)=>strip.Station[^1]-start,
            // Both arms of the hairpin under the Island Eastern Corridor on Watson Road.
            ("TD_4275",-1)=>strip.Station[^1]-start,
            ("TD_275063",-1)=>start,
            // The returning North Point bus crosses the inner kerb of the loop beside Kam Hong Street.
            ("TD_358",1)=>strip.Station[^1]-start,
            // Entrance to the roundabout on Shek O Road near Big Wave Bay.
            ("TD_3438",-1)=>start,
            // The right-hand bend at the bottom of Chai Wan Road.
            ("TD_2201",1)=>strip.Station[^1]-start,
            _=>float.PositiveInfinity
        };
        float width=strip.Id is "TD_4275" or "TD_275063"?2.25f:1.75f;
        return width*Mathf.Clamp((24-distance)/7,0,1);
    }

    // A kerb turns a corner on a radius, which gives the inner rear wheels of a long vehicle paving to run over.
    private const float DistrictKerbRadius=6;

    // Where two neighbouring arms of a junction turn into each other, both are widened from the corner of
    // their edges out to that arc. Sharper and straighter meetings keep their plain edges.
    private void FlareCorners(List<(DistrictStrip Strip,int End,int Sign)> arms)
    {
        if(arms.Count<2)return;
        var ways=arms.Select(arm=>(arm.Strip,arm.End,Way:ArmWay(HarbourRoads[arm.Strip.Index].Points,arm.End))).OrderBy(arm=>arm.Way.Angle()).ToArray();
        for(int k=0;k<ways.Length;k++)
        {
            var a=ways[k];var b=ways[(k+1)%ways.Length];
            float angle=Mathf.PosMod(b.Way.Angle()-a.Way.Angle(),Mathf.Tau);
            if(angle>Mathf.Pi)
                a.Strip.Wedge[a.End==0?0:1]=HarbourRoads[b.Strip.Index].Points[b.End]+b.Strip.Right[b.End]*DistrictEdge(b.Strip,b.End,b.End==0?-1:1);
            if(angle<Mathf.DegToRad(40) || angle>Mathf.DegToRad(140))continue;
            FlareArm(a.Strip,a.End,b.Strip,b.End,b.Way,angle);
            FlareArm(b.Strip,b.End,a.Strip,a.End,a.Way,angle);
        }
    }

    private void FlareArm(DistrictStrip strip,int end,DistrictStrip other,int otherEnd,Vector2 toOther,float angle)
    {
        // On Wong Chuk Hang Road the two arms run side by side as the ramp starts climbing.
        // Close the narrow gap at the split without paving over the lower lane.
        if(strip.Id=="TD_3575" && other.Id=="TD_3002")
        {
            strip.Flare[3].Y=strip.Flare[4].Y=.35f;
            return;
        }
        var road=HarbourRoads[strip.Index];var points=road.Points;
        float half=road.Width/2,across=HarbourRoads[other.Index].Width/2;
        // Along this arm: from the node to where the two edges cross, then on to where the arc meets this edge.
        float corner=(across+half*Mathf.Cos(angle))/Mathf.Sin(angle),slope=Mathf.Tan(angle/2);
        float length=strip.Station[^1];
        float tangent=Mathf.Min(DistrictKerbRadius/slope,length-corner);
        // Only level arms share paving: a cut, a tunnel, a deck or a branch on another grade keeps its own edge.
        (float Height,bool Street) Arm(DistrictStrip arm,int from,float reach)
        {
            var line=HarbourRoads[arm.Index].Points;
            int step=from==0?1:-1,i=from;
            bool street=true;
            float Far(int k)=>Mathf.Abs(arm.Station[k]-arm.Station[from]);
            while(i+step>=0 && i+step<line.Count && Far(i)<reach)
            {
                street&=arm.Spans[Math.Min(i,i+step)]==DistrictSpan.Street;
                i+=step;
            }
            // The reach mostly ends between two points.
            float past=i==from?0:Mathf.Max(0,Far(i)-reach);
            return (past>0?Mathf.Lerp(line[i].Y,line[i-step].Y,past/(Far(i)-Far(i-step))):line[i].Y,street);
        }
        bool Level(float reach)
        {
            var mine=Arm(strip,end,reach);var theirs=Arm(other,otherEnd,reach);
            return mine.Street && theirs.Street && Mathf.Abs(mine.Height-theirs.Height)<=.15f;
        }
        // An arm that soon starts to climb away or dips into a cut gets a shorter flare, as a short arm does.
        while(tangent>0 && !Level(corner+tangent))tangent-=1;
        if(tangent<=0)return;
        float radius=tangent*slope;
        var right=strip.Right[end];
        int side=right.X*toOther.X+right.Z*toOther.Y>0?1:-1;
        var (spans,_,cells)=EveryRoadSpan();
        var widths=new List<(int Point,float Extra)>();
        // Outward from the node. The flare closes at the first point past it.
        for(int i=end,step=end==0?1:-1;i>=0 && i<points.Count;i+=step)
        {
            float u=(end==0?strip.Station[i]:length-strip.Station[i])-corner;
            if(u>=tangent){widths.Add((i,0));break;}
            // From where the arc leaves the other road's edge the width is held: the rest lies on that road. At corners
            // sharper than 60 degrees a notch stays open between the two arms, clear of the buildings there.
            float back=Mathf.Max(u,tangent*Mathf.Cos(angle))-tangent;
            float extra=radius-Mathf.Sqrt(Mathf.Max(0,radius*radius-back*back));
            // At a mitred bend a wide corner can run beyond the next cross-section,
            // folding the asphalt back on itself and leaving a spur over the grass.
            void StopAt(int j)
            {
                var axis=strip.Right[j].Cross(Vector3.Up);
                float advance=strip.Right[i].Dot(axis)*side;
                float run=(points[j]-points[i]).Dot(axis);
                if(advance*run>0)extra=Mathf.Min(extra,Mathf.Max(0,run/advance-half));
            }
            if(i>0)StopAt(i-1);
            if(i+1<points.Count)StopAt(i+1);
            widths.Add((i,extra));
        }
        // A flare must not lie over or under another carriageway.
        bool Crosses(Vector3 at)
        {
            var plan=new Vector2(at.X,at.Z);
            return cells.TryGetValue(ShaTinTerrainBin(plan,RoadBinSize),out var near) && near.Any(span=>
            {
                var (height,distance)=OnSpan(spans[span].From,spans[span].To,plan);
                return distance<spans[span].Width/2+.2f && Mathf.Abs(height-at.Y) is >.2f and <3;
            });
        }
        Vector3 Kerb((int Point,float Extra) row,float part)=>points[row.Point]+strip.Right[row.Point]*side*(half+row.Extra*part);
        for(int k=0;k<widths.Count;k++)
            foreach(float part in new[]{.5f,1})
                if(widths[k].Extra>0 && Crosses(Kerb(widths[k],part)) || k>0 && Crosses((Kerb(widths[k-1],part)+Kerb(widths[k],part))/2))return;
        foreach(var (i,extra) in widths)
            strip.Flare[i]=side<0?new(Mathf.Max(extra,strip.Flare[i].X),strip.Flare[i].Y):new(strip.Flare[i].X,Mathf.Max(extra,strip.Flare[i].Y));
    }

    // The tables offer a rail wherever another road is too close for a shoulder. Only a drop of over a metre needs one.
    private void KeepRailsOverDrops(DistrictStrip strip)
    {
        var verges=_districtVerges[strip.Index];var points=HarbourRoads[strip.Index].Points;
        for(int i=1;i<points.Count;i++)
        foreach(int side in new[]{-1,1})
        {
            int rail=side<0?4:8;
            if((verges[i-1]&rail)==0)continue;
            Vector3 Beside(int k)=>points[k]+strip.Right[k]*(DistrictEdge(strip,k,side)+side);
            var from=Beside(i-1);var to=Beside(i);
            if(!new[]{0,.5f,1}.Select(t=>from.Lerp(to,t)).Any(at=>at.Y-ShaTinGroundHeight(new(at.X,at.Z))>1))verges[i-1]&=(byte)~rail;
        }
    }

    // The lane on a long bus can be clear while its rear wheels cross the kerb.
    // Extend the paved edge only over the affected spans, leaving the lane paint in place.
    private void FitServiceCorners(DistrictStrip strip)
    {
        var flare=strip.Flare;
        // A turn across two short links needs the inside edges to meet.
        // Start the footway beyond the joined spans so it stays off the asphalt.
        void JoinLeft(bool start,int spans,params float[] widths)
        {
            for(int i=0;i<widths.Length;i++)
                flare[start?i:flare.Length-1-i].X=widths[i];
            var verge=_districtVerges[strip.Index];
            for(int i=1;i<=spans;i++)verge[start?i:verge.Length-1-i]&=2;
        }

        switch(strip.Id)
        {
            // Keep the rails on the lane edge where a full shoulder projects into
            // the headroom of Lai Cheung Road and the West Kowloon Highway.
            case "TD_106817":
                for(int i=18;i<=21;i++)_districtVerges[strip.Index][i]=6;
                break;
            case "TD_106822":_districtVerges[strip.Index][18]=4;break;
            // The inside of the sharp bend on the Connaught Road approach.
            case "TD_261761":
                flare[^6].X=.6f;flare[^5].X=1.4f;flare[^4].X=1;
                break;
            // Keep the rear wheels on the outside of the Stubbs Road return bend
            // as the running lanes narrow towards Peak Road.
            case "TD_283571":
                flare[2].X=flare[5].X=.55f;
                flare[3].X=flare[4].X=1.15f;
                break;
            // Carry the Garden Road access turn through to the first straight.
            case "TD_998":
                flare[0].Y=flare[1].Y=.55f;flare[2].Y=.25f;
                _districtVerges[strip.Index][1]&=1;
                break;
            // 296M from Hong Sing Garden via Lam Shing Road to Po Lam Road North.
            case "TD_100704":for(int i=5;i<=15;i++)flare[i].X=.5f;break;
            case "TD_100718":flare[8].X=.5f;flare[9].X=2.5f;break;
            case "TD_101456":flare[0].Y=flare[1].Y=1;break;
            // Both ends of Po Hong Road, from Po Fung Road onto Wan Hang Road.
            case "TD_101868":JoinLeft(false,1,6,6,4);break;
            case "TD_100734":flare[1].X=2;break;
            case "TD_100736":
                JoinLeft(true,1,6,6,4);
                JoinLeft(false,1,3,5,6.58f,3,1);
                break;
            case "TD_101854":
                JoinLeft(true,1,5,5,3.64f,1);
                flare[3].Y=flare[4].Y=1.25f;flare[5].Y=.5f;
                break;
            case "TD_100703":for(int i=49;i<=52;i++)flare[i].Y=.75f;break;
            case "TD_271089":for(int i=4;i<=8;i++)flare[i].X=.6f;break;
            // 296M from Yan King Road onto Po Fung Road.
            case "TD_163782":JoinLeft(false,2,3.6f,3.6f,3.6f,1);break;
            case "TD_100892":
                JoinLeft(true,2,4.25f,4.25f,3.6f,1);
                flare[4].Y=.75f;flare[5].Y=.25f;
                break;
            // Both passes through Tong Ming Street at Po Hong Road.
            case "TD_100692":JoinLeft(true,3,6,6,5,2);break;
            case "TD_100693":flare[2].Y=4.25f;break;
            case "TD_100694":JoinLeft(false,3,6,6,5,2);break;
            case "TD_100695":flare[0].X=flare[1].X=flare[2].X=.75f;break;
            case "TD_100696":_districtVerges[strip.Index][1]&=2;break;
            // The access road meets Po Ning Road on the inside of a bend.
            case "TD_101871":flare[0].X=.5f;break;
            // Keep the rear tyres on the raised access road.
            case "TD_100311":flare[2].X=flare[3].X=.5f;break;
            case "TD_273448":flare[0].X=flare[1].X=.5f;break;
            // 81K through Che Kung Miu Road, Sha Kok Street and Sha Tin town centre.
            case "TD_59534":JoinLeft(false,0,1.25f,.6f,1.15f);break;
            case "TD_62561":JoinLeft(false,0,1.25f,.6f,.4f);break;
            case "TD_56830":case "TD_61186":flare[0].X=1.15f;flare[1].X=.6f;break;
            case "TD_61929":flare[2].Y=flare[3].Y=.8f;break;
            case "TD_116782":flare[4].X=flare[5].X=flare[6].X=.5f;break;
            case "TD_164228":
                flare[87].X=flare[91].X=.85f;
                for(int i=88;i<=90;i++)flare[i].X=1.65f;
                break;
            // The left turn from Yuen Wo Road onto Fo Tan Road crosses a short connector.
            case "TD_61179":JoinLeft(false,2,6,6,3.5f);break;
            case "TD_61182":JoinLeft(true,3,6,6,6,2.5f);break;
            case "TD_62260":flare[1].X=1;_districtVerges[strip.Index][1]&=2;break;
            // 81K approaching the Fo Tan turn into Sui Wo Road.
            case "TD_61902":flare[2].X=1.5f;flare[3].X=.5f;break;
            case "TD_61199":for(int i=1;i<=4;i++)flare[i].Y=.7f;break;
            // Keep the inside edge continuous between the two Fo Tan Road tapers at Tsung Tau Ha Road.
            case "TD_61557":flare[^1].X=2.25f;break;
            case "TD_61912":flare[0].X=2.25f;break;
            case "TD_62267":JoinLeft(false,2,5,5,4);break;
            case "TD_63855":
                JoinLeft(true,2,5,5,3);
                flare[2].Y=1.5f;flare[3].Y=3.5f;flare[4].Y=2;flare[5].Y=1;
                break;
        }
    }

    // Small height changes in metres where sloping carriageways overlap beyond the junction.
    // Along follows the road survey. x is the signed distance across the road.
    private static float JunctionHeightOffset(string id,float along,float x,float half,bool cap) => id switch
    {
        // Match the overlapping access-road flares to Conduit Road and Cotton Tree Drive.
        "TD_1924" when cap && along>124 && x>half+3 => -.16f,
        "TD_5233" when cap && along>10 && x>half+3 => -.12f,
        // Share the change of level. Lowering the whole join leaves the uphill
        // bus straddling a hollow on the through road.
        "TD_4726" when along is >113 and <115 && x<0 => -.05f,
        "TD_577" when along is >43 and <52 && x>0 => along<46?.06f:along<50?.15f:.025f,
        // Match the rising Kennedy Road ramp, then ease its dip over the lower turn.
        "TD_1180" when along<5 && x>=half => .03f+(x-half)*.025f,
        "TD_1180" when along is >19 and <21 => x>=half?-.09f:.035f,
        // Slope the Pok Fu Lam Road shoulder down to the Sassoon Road deck.
        "TD_4846" when cap && along<12 && x>half => -(x-half)*Mathf.Min(.04f,.01f+along*.004f),
        // Match the two shoulders across the turn from Chi Fu Road onto the lower access.
        "TD_5725" when cap && along>27 && x>half => -.055f,
        "TD_3750" when along is >3 and <8 => x>half && along<4?-.035f:.04f,
        // Where Garden Road separates, ease the edge over the steeper left fork.
        "TD_2054" when along is >3 and <4 && x>0 => -.035f,
        // Robinson Road bends, the merge with Castle Road and the wide infill at the fork.
        "TD_2258" when cap && along>13 && x>half+1 => -.16f,
        "TD_2551" when along is >3 and <4 && x>0 => -.145f,
        "TD_2551" when along is >18 and <19 && x>0 => .08f,
        "TD_5232" when along is >124 and <129 && x<0 => along<126?-.10f:-.04f,
        "TD_1752" when cap && x>half+2 => (x-half)*.05f,
        // Ease the last downhill span on Robinson Road into both arms of the fork.
        "TD_1372" when along>33 => x>0?.02f:.08f,
        "TD_1372" when along>25 => along>29?-.10f:-.05f,
        "TD_2576" when along<4 => along==0?.08f:.04f,
        "TD_261" when along<4 => along==0 || x>0?.08f:.04f,
        // Cotton Tree Drive at the access road and where the shoulder drops to Queensway.
        "TD_364" when along is >3 and <8 => x<0?.085f:.015f,
        "TD_5781" when cap && x< -half => (x+half)*.023f,
        _ => 0
    };

    private void BuildDistrictRoads()
    {
        var district=new Node3D {Name="ShaTinDistrict"};
        AddChild(district);
        var asphalt=new ShaderMaterial {Shader=GD.Load<Shader>("res://Assets/Materials/sha_tin_road.gdshader")};
        asphalt.SetShaderParameter("asphalt",GD.Load<Texture2D>("res://Assets/Textures/asphalt.png"));
        var concrete=new StandardMaterial3D {VertexColorUseAsAlbedo=true,Roughness=.9f,
            CullMode=BaseMaterial3D.CullModeEnum.Disabled};
        var paving=new StandardMaterial3D {AlbedoTexture=GD.Load<Texture2D>("res://Assets/Textures/paving.png"),
            Roughness=.96f,VertexColorUseAsAlbedo=true,CullMode=BaseMaterial3D.CullModeEnum.Disabled};
        var joints=new Dictionary<Vector3,List<(DistrictStrip Strip,int End,int Sign)>>();
        var strips=_districtStrips;
        var (roadSpans,_,roadCells)=EveryRoadSpan();
        var tapers=DistrictTapers();
        foreach(string id in _districtSpeeds.Keys.Concat(_districtApproaches))
        {
            int index=_harbourRoadIndex[id];
            var road=HarbourRoads[index];
            var points=road.Points;
            var (right,station)=RoadSides(points);
            var strip=new DistrictStrip(id,index,right,station,DistrictSpans(index),new float[points.Count],tapers[index].At,new Vector2[points.Count],new Vector3?[2],new Vector3?[2]);
            // Give the rear wheels room on the inside of the bend from Glenealy to Upper Albert Road.
            if(id=="TD_520")strip.Flare[3].Y=1;
            // Extend the lowest arm to close the 3 m² opening in the Robinson Road fork.
            if(id=="TD_1752")
                strip.Flare[2].Y=strip.Flare[3].Y=4.6f;
            // The outer tyre crosses the short access road join at the start of the Watson Road loop.
            if(id=="TD_4275")strip.Flare[0].X=.55f;
            // The left rear wheel cuts across the inside of the turn from Kennedy Road onto the ramp.
            if(id=="TD_1180")strip.Flare[0].Y=1.6f;
            FitServiceCorners(strip);
            SetDeckDepth(strip,roadSpans,roadCells);
            for(int i=0;i<strip.Spans.Length;i++)
                if(strip.Spans[i]==DistrictSpan.Lined)_shaTinTunnelSpans.Add((points[i],points[i+1],road.Width));
            strips.Add(strip);
            _districtStripOf[index]=strip;
            foreach(var (end,sign) in new[]{(0,1),(points.Count-1,-1)})
            {
                if(!joints.TryGetValue(points[end],out var arms))joints[points[end]]=arms=new();
                arms.Add((strip,end,sign));
            }
        }
        // Use one cross-section on both sides of a through join.
        var elbows=new HashSet<Vector3>();
        foreach(var (at,arms) in joints)
        {
            if(arms.Count!=2)continue;
            var (a,i,forward)=arms[0];var (b,j,backward)=arms[1];
            var first=a.Right[i]*forward;var second=-b.Right[j]*backward;
            // At an acute fork leave the two spans square and pave the corner.
            if(first.Dot(second)<-.28f){elbows.Add(at);continue;}
            var side=DistrictCorner(first,second);
            a.Right[i]=side*forward;b.Right[j]=-side*backward;
        }
        // An arm that turns off a wider road starts on that road's cross-section.
        foreach(var strip in strips)
        foreach(int end in new[]{0,1})
            if(tapers[strip.Index].Across[end] is { } across)strip.Right[end==0?0:^1]=across;
        foreach(var arms in joints.Values)FlareCorners(arms);
        foreach(var strip in strips)KeepRailsOverDrops(strip);
        // An ordinary street may bridge a cut right at a junction. Keep the
        // parapet over the cut, but leave the intersecting carriageways open.
        foreach(var strip in strips.Where(s=>_districtBridges.ContainsKey(s.Index)))
        {
            var road=HarbourRoads[strip.Index];
            if(road.Elevated)continue;
            var flags=_districtVerges[strip.Index];
            for(int i=0;i<strip.Spans.Length;i++)
            {
                if(strip.Spans[i]!=DistrictSpan.Deck)continue;
                bool Rail(int side)
                {
                    Vector3 Edge(int j)=>road.Points[j]+strip.Right[j]*DistrictEdge(strip,j,side);
                    var a=Edge(i);var b=Edge(i+1);
                    return !Paved(a,strip.Index) && !Paved(b,strip.Index) && !Paved((a+b)/2,strip.Index);
                }
                flags[i]=(byte)((Rail(-1)?1:0)|(Rail(1)?2:0));
            }
        }
        bool Junction(Vector3 point)=>joints[point].Count!=2 || elbows.Contains(point);
        foreach(var strip in strips)
        foreach(int way in new[]{1,-1})
        {
            // Through joins already share an edge. A single arm lands on an existing street. Extending a flat cap
            // behind it would put a step across a sloping through lane.
            var road=HarbourRoads[strip.Index];int i=way>0?0:road.Points.Count-1;
            // Both descending lanes already cover the end of the Admiralty ramp.
            // A flat cap here would leave a 5 cm step across the fork.
            if(strip.Id=="TD_4673" && i>0)continue;
            if(joints[road.Points[i]].Count>1 && Junction(road.Points[i]))
                strip.Cap[way>0?0:1]=road.Points[i]+strip.Right[i].Cross(Vector3.Up)*(way*Mathf.Min(3.5f,road.Width/2));
        }
        var pieces=strips.SelectMany(DistrictPieces).ToArray();
        Vector2I Tile(DistrictPiece piece)
        {
            var at=HarbourRoads[piece.Strip.Index].Points[(piece.From+piece.To+1)/2];
            return new(Mathf.FloorToInt(at.X/320),Mathf.FloorToInt(at.Z/320));
        }

        _throughSpans=_shaTinSurfaceSpans.Concat(HarbourRoads.Take(RetainedHarbourRoadCount).Where(road=>!road.Tunnel)
            .SelectMany(road=>road.Points.Zip(road.Points.Skip(1),(from,to)=>(From:from,To:to,road.Width)))
            .Where(span=>Mathf.Abs(span.From.Y-span.To.Y)>.01f*span.From.DistanceTo(span.To))).ToArray();
        _throughCells=ShaTinTerrainIndex(_throughSpans,1);
        void Pave(SurfaceTool floor,DistrictPiece piece,Vector3 origin)
        {
            var strip=piece.Strip;
            var road=HarbourRoads[strip.Index];var points=road.Points;
            var right=strip.Right;var station=strip.Station;
            var limits=_districtSpeeds.GetValueOrDefault(strip.Id);
            var speedStations=limits is {Length:>1}?SpeedStations(points):station;
            bool start=Junction(points[0]),end=Junction(points[^1]);
            // Stop the lane lines before the overlapping branches at Kam Hong Street and Robinson Road.
            float inset=strip.Id is "TD_358" or "TD_3696" or "TD_1752" or "TD_2526" or "TD_3992"?9:0;
            // The paint ends at a junction, clear of the widest road that crosses there.
            float Bare(int end)=>!Junction(points[end])?-100:Mathf.Max(0,joints[points[end]].Max(arm=>HarbourRoads[arm.Strip.Index].Width/2*
                Mathf.Abs(ArmWay(points,end).Cross(ArmWay(HarbourRoads[arm.Strip.Index].Points,arm.End))))-3.7f);
            float first=Bare(0),last=station[^1]-Bare(points.Count-1);
            var counts=tapers[strip.Index].Lanes;var lanes=new Color();
            void Vertex(Vector3 p,Vector3 normal,float x,int i,bool cap=false)
            {
                float along=station[i];
                float original=p.Y;
                // A square end or a flat cap can make a step across a sloping branch.
                // Lower the overlapping corners to the surface of the adjoining lane.
                if((start && along==0) || (end && along==station[^1]))
                {
                    var middle=points[along==0?0:^1];
                    foreach(var (arm,j,sign) in joints[middle])
                    {
                        var branch=HarbourRoads[arm.Index];
                        var next=branch.Points[j+sign];
                        if(next.Y>=middle.Y)continue;
                        var (level,gap)=OnSpan(middle,next,new(p.X,p.Z));
                        // Ease the crossfall over the last metre so the kerb cannot pull down the whole fork.
                        float overlap=Mathf.Clamp(branch.Width/2-gap,0,1);
                        if(level<middle.Y-.005f)p.Y=Mathf.Min(p.Y,Mathf.Lerp(middle.Y,level,overlap));
                    }
                    // Carry the uphill grade through all three arms of the West Kowloon
                    // Highway merge. A flat cap puts a step across the climbing lane.
                    if(strip.Id=="TD_106921" && along==0 || strip.Id is "TD_106933" or "TD_285419" && along>0)
                    {
                        var through=HarbourRoads[_harbourRoadIndex["TD_106921"]].Points;
                        var rise=through[1]-through[0];
                        var run=rise.Slide(Vector3.Up);
                        p.Y=middle.Y+(p-middle).Dot(run)*rise.Y/run.LengthSquared();
                    }
                }
                p=SeatOnStreet(strip,along,p);
                p.Y+=JunctionHeightOffset(strip.Id,along,x,road.Width/2,cap);
                // Level with the flat city's ground, the asphalt would flicker through it, and just
                // below, it would disappear. Seat it just above. The ground opens where a road is 3.5 cm down.
                if(p.Y>=-.035f && p.Y<.012f && !DistrictGroundAt(new(p.X,p.Z)))p.Y=.012f;
                var (midpoint,half)=LaneBand(road.Width/2,strip.Edges[i]);
                floor.SetUV(new(x-midpoint,along));floor.SetUV2(new(half,cap?0:Mathf.Min(along-first,last-along)-inset));floor.SetColor(lanes);floor.SetNormal(normal);
                float lift=cap?.03f:.035f;
                if(p.Y!=original)(strip.FittedEdges??=new())[new(p.X,p.Z)]=p.Y+lift;
                floor.AddVertex(p-origin+Vector3.Up*lift);
            }
            for(int i=piece.From+1;i<=piece.To;i++)
            {
                // A span is shorter than a dash and its gap, so it lies in two of them at most.
                int dash=(int)(station[i-1]/LaneDash),next=Math.Min((int)(station[i]/LaneDash),counts.Length-1);
                lanes=dash%2==0?new(counts[dash]/8f,counts[next]/8f,0):new(counts[next]/8f,counts[dash]/8f,0);
                if(dash==next)lanes=new(counts[dash]/8f,counts[dash]/8f,0);
                int? limit=null;
                void Band(float left,float nextLeft,float outer,float nextOuter,bool cap)
                {
                    var a=points[i-1]+right[i-1]*left;var b=points[i]+right[i]*nextLeft;
                    var c=points[i-1]+right[i-1]*outer;var d=points[i]+right[i]*nextOuter;
                    var normal=((c-a)+(d-b)).Cross(points[i]-points[i-1]).Normalized();
                    if((c-a).Cross(b-a).Y>0)
                    {
                        if(cap)AddCornerPosting(limit,a,b,c);
                        Vertex(a,normal,left,i-1,cap);Vertex(b,normal,nextLeft,i,cap);Vertex(c,normal,outer,i-1,cap);
                    }
                    if((d-c).Cross(b-c).Y>0)
                    {
                        if(cap)AddCornerPosting(limit,c,b,d);
                        Vertex(c,normal,outer,i-1,cap);Vertex(b,normal,nextLeft,i,cap);Vertex(d,normal,nextOuter,i,cap);
                    }
                }
                float E(int point,int side,bool flare=false)=>DistrictEdge(strip,point,side,flare);
                // Keep the through lane level. Only the edge meets the lower turn.
                if(strip.Id=="TD_1180" && station[i-1]>15)
                {
                    float inner=road.Width/2-1.5f;
                    Band(E(i-1,-1),E(i,-1),inner,inner,false);
                    Band(inner,inner,E(i-1,1),E(i,1),false);
                }
                // Subdivide between the tapered edges to avoid a hollow where the crossfall unwinds.
                else if(strip.Id=="TD_59540" && i<=4)
                {
                    float Quarter(int point,int j)=>Mathf.Lerp(E(point,-1),E(point,1),j/4f);
                    for(int j=0;j<4;j++)
                        Band(Quarter(i-1,j),Quarter(i,j),Quarter(i-1,j+1),Quarter(i,j+1),false);
                }
                else Band(E(i-1,-1),E(i,-1),E(i-1,1),E(i,1),false);
                // Corner flares lie unpainted and a little lower, like the caps, so they cannot fight another road's markings.
                if(strip.Flare[i-1]==Vector2.Zero && strip.Flare[i]==Vector2.Zero)continue;
                limit=CornerLimit(limits,speedStations,i);
                Band(E(i-1,-1,true),E(i,-1,true),E(i-1,-1),E(i,-1),true);
                Band(E(i-1,1),E(i,1),E(i-1,1,true),E(i,1,true),true);
            }
            // Fill the outside of a fork.
            foreach(int i in new[]{piece.From,piece.To})
            {
                if(i>0 && i<points.Count-1 || strip.Cap[i==0?0:1] is not Vector3 tip)continue;
                int way=i==0?1:-1;
                var middle=points[i];
                Vector3 Corner(int side)=>middle+right[i]*(side<0?-strip.Edges[i].X:strip.Edges[i].Y);
                Vertex(Corner(-way),Vector3.Up,0,i,true);
                Vertex(Corner(way),Vector3.Up,0,i,true);
                Vertex(tip,Vector3.Up,0,i,true);
                // Where the road bends at a fork, a wedge stays open between the outer edges of the two arms.
                if(strip.Wedge[i==0?0:1] is not Vector3 far)continue;
                Vertex(middle,Vector3.Up,0,i,true);
                Vertex(middle+right[i]*DistrictEdge(strip,i,way),Vector3.Up,0,i,true);
                Vertex(far,Vector3.Up,0,i,true);
            }
        }

        foreach(var group in pieces.GroupBy(Tile))
        {
            var cell=group.Key;
            var tile=group.ToArray();
            // Keep triangle vertices local to each tile. At the eastern edge
            // world-space single precision can lose a ray on a shared diagonal.
            var origin=new Vector3(cell.X*320,0,cell.Y*320);
            var box=new Aabb();
            void Floor(string name,IEnumerable<DistrictPiece> parts,uint layer)
            {
                using var floor=new SurfaceTool();
                floor.Begin(Mesh.PrimitiveType.Triangles);
                foreach(var piece in parts)Pave(floor,piece,origin);
                floor.Index();
                var mesh=new MeshInstance3D {Name="DistrictRoad_"+name,Mesh=floor.Commit(),Position=origin,
                    MaterialOverride=asphalt,Layers=layer};
                district.AddChild(mesh);
                RegisterRoadCollision(mesh,false,true);
                var bounds=mesh.Transform*mesh.GetAabb();
                box=box.Size==Vector3.Zero?bounds:box.Merge(bounds);
            }
            var open=tile.Where(p=>!p.Lined).ToArray();
            if(open.Length>0)Floor($"{cell.X}_{cell.Y}",open,1);
            // The covered road uses the interior light layer, as in Lion Rock.
            foreach(var piece in tile.Where(p=>p.Lined))
                Floor($"{piece.Strip.Id}_{piece.From}",new[]{piece},2);
            using var decks=new SurfaceTool();
            decks.Begin(Mesh.PrimitiveType.Triangles);
            bool structure=false;
            foreach(var piece in open)
                for(int i=piece.From+1;i<=piece.To;i++)
                    structure|=AddDistrictStructure(decks,piece.Strip,i);
            if(structure)
            {
                decks.Index();
                var deck=new MeshInstance3D {Name=$"DistrictStructure_{cell.X}_{cell.Y}",Mesh=decks.Commit(),MaterialOverride=concrete};
                district.AddChild(deck);
                RegisterRoadCollision(deck,true);
            }
            RegisterDistrictLamps(open);
            RegisterScenery(new Rect2(box.Position.X,box.Position.Z,box.Size.X,box.Size.Z).Grow(3),1250,
                ()=>BuildDistrictVerges(tile,concrete,paving));
        }

        // A portal closes each end of a lining, unless the lining of another road carries on from there.
        var linedEnds=_districtBores.SelectMany(row=>new[]{HarbourRoads[row.Key].Points[row.Value.First],HarbourRoads[row.Key].Points[row.Value.Last]})
            .GroupBy(at=>at).ToDictionary(at=>at.Key,at=>at.Count());
        foreach(var strip in strips)
        {
            if(!_districtBores.TryGetValue(strip.Index,out var bore))continue;
            var road=HarbourRoads[strip.Index];
            var (chinese,english)=TunnelNames.GetValueOrDefault(strip.Id,(bore.Chinese,Hud.TitleCase(road.Name)));
            BuildShaTinCover(district,strip.Id,road.Width,road.Points,strip.Right,strip.Station,chinese,english,
                pieces.Where(p=>p.Strip==strip && p.Lined).Select(p=>(p.From,p.To)).ToArray(),
                linedEnds[road.Points[bore.First]]==1,linedEnds[road.Points[bore.Last]]==1);
        }
        BuildDistrictWalls(district,concrete);
        BuildDistrictLids(district,concrete);
        GD.Print($"ANTILA_DISTRICT_STREETS: {strips.Count} streets in {pieces.Length} pieces, {_districtBores.Count} tunnel roads and {_districtWalls.Count} retaining walls");
        // Only the test drives read them later.
        if(!SelfTest)strips.Clear();
        _districtStripOf.Clear();
    }

    private void RegisterDistrictLamps(DistrictPiece[] tile)
    {
        var lamps=new List<Transform3D>();
        var clearOfSigns=ClearOfSpans(_signSights.ToArray(),.3f);
        foreach(var (strip,from,to,_) in tile)
        {
            var road=HarbourRoads[strip.Index];
            if(road.Name=="ACCESS ROAD")continue;
            var verges=_districtVerges[strip.Index];
            var station=strip.Station;
            float next=station[from]+15;
            for(int i=from+2;i<to;i++)
            {
                float along=station[i];
                if(along<next || along>station[to]-12 || (verges[i-1]&verges[i]&1)==0 || strip.Spans[i]==DistrictSpan.Sunk)continue;
                var right=strip.Right[i].Normalized();
                var pose=new Basis(right,Vector3.Up,right.Cross(Vector3.Up));
                var at=road.Points[i]+strip.Right[i]*DistrictEdge(strip,i,-1)-right*(strip.Spans[i]==DistrictSpan.Deck?.13f:1.1f);
                var baseAt=new Vector2(at.X,at.Z);
                if(!clearOfSigns(baseAt) || _footbridges.Any(b=>baseAt.DistanceTo(Geometry2D.GetClosestPointToSegment(baseAt,b.Start,b.End))<b.Width/2+2))continue;
                lamps.Add(new(pose,at));
                next=along+36;
            }
        }
        if(lamps.Count==0)return;
        void Part(Vector3 size,Vector3 offset,string color)
        {
            var poses=lamps.Select(p=>new Transform3D(p.Basis,p*offset)).ToArray();
            RegisterBatch(new SceneryBatch(SharedBox(size),poses,625,25,Material:Material(color)));
        }
        Part(new(.12f,8.4f,.12f),new(0,4.2f,0),"89918a");
        Part(new(1.9f,.10f,.10f),new(.9f,8.3f,0),"89918a");
        Part(new(.55f,.12f,.35f),new(1.75f,8.25f,0),"e7d6ad");
    }

    private static void StreetQuad(SurfaceTool surface,Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color color)
    {
        var normal=(c-a).Cross(b-a).Normalized();
        if(normal.LengthSquared()<.1f)return;
        if(normal.Y<-.6f)
        {
            (a,c)=(c,a);(b,d)=(d,b);
            normal=-normal;
        }
        surface.SetNormal(normal);surface.SetColor(color);
        float length=a.DistanceTo(b)/2,width=c.DistanceTo(a)/2;
        void Vertex(Vector3 point,float u,float v){surface.SetUV(new(u,v));surface.AddVertex(point);}
        Vertex(a,0,0);Vertex(b,length,0);Vertex(c,0,width);
        Vertex(c,0,width);Vertex(b,length,0);Vertex(d,length,width);
    }

    private static void StreetBollard(SurfaceTool faces,Vector3 post,Vector3 side)
    {
        var x=side*.09f;var z=Vector3.Up.Cross(x);
        var stripe=Vector3.Up*.63f;var top=Vector3.Up*.88f;
        var baseColour=new Color("394751");var red=new Color("df543e");
        for(int k=0;k<4;k++)
        {
            var p=post+x+z;var q=post+x-z;
            StreetQuad(faces,p,q,p+stripe,q+stripe,baseColour);
            StreetQuad(faces,p+stripe,q+stripe,p+top,q+top,red);
            StreetQuad(faces,p+top,q+top,p+Vector3.Up,q+Vector3.Up,Colors.White);
            (x,z)=(z,-x);
        }
        var cap=post+Vector3.Up;
        StreetQuad(faces,cap-x-z,cap-x+z,cap+x-z,cap+x+z,Colors.White);
    }

    private Node3D BuildDistrictVerges(DistrictPiece[] pieces,Material concrete,Material paving)
    {
        var root=new Node3D {Name="ShaTinStreetEdges"};
        using var faces=new SurfaceTool();
        using var paths=new SurfaceTool();
        faces.Begin(Mesh.PrimitiveType.Triangles);
        paths.Begin(Mesh.PrimitiveType.Triangles);
        const float walkWidth=1.85f;
        bool sides=false,walks=false;
        var curb=new Color("b8b5ac");var wall=new Color("918f85");
        foreach(var piece in pieces)
        {
            if(piece.Lined)
            {
                sides|=AddDistrictShell(faces,piece);
                continue;
            }
            var (strip,from,to,_)=piece;
            var road=HarbourRoads[strip.Index];
            var points=road.Points;var right=strip.Right;
            var verges=_districtVerges[strip.Index];
            // Continue the footway behind the end of the asphalt. The markers are scenery
            // on the footway, outside the running surface.
            void FinishFootway(int i)
            {
                var end=points[i];var side=right[i];
                var beyond=side.Cross(Vector3.Up)*(i==0?walkWidth:-walkWidth);
                int flags=i==0?verges[0]:verges[^1];
                var half=side*(road.Width/2);
                var a=end-half-side*((flags&1)!=0?walkWidth:0);
                var b=end+half+side*((flags&2)!=0?walkWidth:0);
                var c=a+beyond;var d=b+beyond;
                // A 1.6% fall towards the road keeps the front kerb below the clearance envelope.
                var lip=Vector3.Up*.15f;var back=Vector3.Up*.18f;
                StreetQuad(paths,a+lip,b+lip,c+back,d+back,Colors.White);
                StreetQuad(faces,end-half+lip,end+half+lip,DistrictFoot(end-half),DistrictFoot(end+half),curb);
                StreetQuad(faces,c+back,d+back,DistrictFoot(c),DistrictFoot(d),wall);
                StreetQuad(faces,a+lip,c+back,DistrictFoot(a),DistrictFoot(c),wall);
                StreetQuad(faces,b+lip,d+back,DistrictFoot(b),DistrictFoot(d),wall);
                var centre=end+lip.Lerp(beyond+back,.45f);
                var offset=half-side*.25f;
                StreetBollard(faces,centre-offset,side);
                StreetBollard(faces,centre+offset,side);
            }
            if(from==0 && _footwayEnds.Contains((strip.Index,true)))FinishFootway(0);
            if(to==points.Count-1 && _footwayEnds.Contains((strip.Index,false)))FinishFootway(to);

            bool Walk(int i,int flag)=>i>from && i<=to && strip.Spans[i-1]==DistrictSpan.Street && (verges[i-1]&flag)!=0;
            for(int i=from+1;i<=to;i++)
            for(int sign=-1;sign<=1;sign+=2)
            {
                var kind=strip.Spans[i-1];
                // A retaining wall stands beside a sunk road.
                if(kind==DistrictSpan.Sunk)continue;
                var a=points[i-1]+right[i-1]*DistrictEdge(strip,i-1,sign);
                var b=points[i]+right[i]*DistrictEdge(strip,i,sign);
                int flag=sign<0?1:2;
                bool clear=(verges[i-1]&flag)!=0,rail=(verges[i-1]&flag*4)!=0;
                // A cap lies on its parapet, so an edge that got none has no cap either.
                if(!_parapetParts.TryGetValue((strip.Index,i,sign),out var capped))capped=new[]{(0f,1f)};
                else if(capped.Length==0)
                {
                    if(kind==DistrictSpan.Deck && (clear || rail || !road.Elevated))continue;
                    rail=false;
                }
                sides=true;
                if(kind==DistrictSpan.Deck || rail)
                {
                    var top=Vector3.Up*ShaTinWallTop;
                    // A road that crosses a cut keeps both parapets.
                    if(!clear && !rail && road.Elevated)
                    {
                        StreetQuad(faces,a+Vector3.Down*strip.Depth[i-1],b+Vector3.Down*strip.Depth[i],strip.WallTop(a),strip.WallTop(b),wall);
                        continue;
                    }
                    var lip=top+Vector3.Up*.1f;
                    foreach(var (start,stop) in capped)
                    {
                        Vector3 p=a.Lerp(b,start),q=a.Lerp(b,stop),outward=right[i-1].Lerp(right[i],start)*(sign*.25f),beyond=right[i-1].Lerp(right[i],stop)*(sign*.25f);
                        StreetQuad(faces,p+top,q+top,p+lip,q+lip,curb);
                        StreetQuad(faces,p+lip,q+lip,p+lip+outward,q+lip+beyond,curb);
                    }
                    if(kind==DistrictSpan.Deck)continue;
                }
                if(!clear || strip.Id=="TD_59540")
                {
                    a=SeatOnStreet(strip,strip.Station[i-1],a);b=SeatOnStreet(strip,strip.Station[i],b);
                }
                if(!clear)
                {
                    // Below a flare's surface, or the wall's top shows as a line where the flare runs onto another road.
                    var rim=Vector3.Up*(strip.Flare[i-1]==Vector2.Zero && strip.Flare[i]==Vector2.Zero?.035f:.028f);
                    StreetQuad(faces,strip.WallTop(a+rim),strip.WallTop(b+rim),DistrictFoot(a),DistrictFoot(b),wall);
                    continue;
                }
                walks=true;
                var step=Vector3.Up*.18f;
                var c=a+right[i-1]*sign*walkWidth;var d=b+right[i]*sign*walkWidth;
                var lowA=DistrictFoot(a);var lowB=DistrictFoot(b);
                var lowC=DistrictFoot(c);var lowD=DistrictFoot(d);
                StreetQuad(faces,lowA,lowB,a+step,b+step,curb);
                if(!Walk(i-1,flag))StreetQuad(faces,a+step,c+step,lowA,lowC,wall);
                if(!Walk(i+1,flag))StreetQuad(faces,b+step,d+step,lowB,lowD,wall);
                StreetQuad(paths,a+step,b+step,c+step,d+step,Colors.White);
                StreetQuad(faces,c+step,d+step,lowC,lowD,wall);
            }
        }
        void AddStrip(SurfaceTool surface,string name,Material material)
        {
            surface.Index();
            using var mesh=surface.Commit();
            root.AddChild(new MeshInstance3D {Name=name,Mesh=mesh,MaterialOverride=material});
        }
        if(sides)AddStrip(faces,"Parapets",concrete);
        if(walks)AddStrip(paths,"Footways",paving);
        return root;
    }
}
