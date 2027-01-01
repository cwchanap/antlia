using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

// The district's tunnels and the cuts in front of them: the ground around each lining, the concrete box
// where it sticks out, the slab and retaining walls of a sunk road, and the deck of a road that crosses one.
public partial class Main
{
    // Above the road: the ground is trimmed out of a bore up to the first, under the roof of the concrete box.
    private const float ShaTinTrimHeight=ShaTinTunnelHeight+.3f,ShaTinShellHeight=ShaTinTunnelHeight+.6f;
    private const float ShaTinWallTop=.84f;

    // The ground that a stretch of lining passes through, and the line of its floor.
    private readonly record struct BoreCut(Vector2[] Outline,Rect2 Bounds,Vector3[] Line)
    {
        public float Floor(Vector2 at)
        {
            float best=float.PositiveInfinity,height=0;
            for(int i=1;i<Line.Length;i++)
            {
                var (level,distance)=OnSpan(Line[i-1],Line[i],at);
                if(distance<best){best=distance;height=level;}
            }
            return height;
        }
    }

    // Spans of each tunnel road where the outside of the concrete box shows.
    private readonly Dictionary<int,bool[]> _districtShells=new();

    // The district ground, or the flat city that it leaves out.
    private float DistrictSurfaceHeight(Vector3 at)
        =>DistrictGroundAt(new(at.X,at.Z))?ShaTinGroundHeight(new(at.X,at.Z)):0;

    // The hills stay whole over a lining. Where the slope passes through it, trim the ground there to its
    // outline. Where the ground beside it is lower than its roof, the box shows.
    private void SurveyDistrictBore(int index,DistrictBore lining,List<BoreCut> cuts)
    {
        var road=HarbourRoads[index];
        var points=road.Points;
        float half=road.Width/2+.12f;
        var shell=_districtShells[index]=new bool[points.Count-1];
        var run=new List<Vector3>();
        void Close()
        {
            if(run.Count>1)
                foreach(var outline in Geometry2D.OffsetPolyline(run.Select(p=>new Vector2(p.X,p.Z)).ToArray(),half,
                    Geometry2D.PolyJoinType.Miter,Geometry2D.PolyEndType.Butt))
                {
                    var bounds=new Rect2(outline[0],Vector2.Zero);
                    foreach(var corner in outline)bounds=bounds.Expand(corner);
                    cuts.Add(new(outline,bounds,run.ToArray()));
                }
            run.Clear();
        }
        for(int i=lining.First;i<lining.Last;i++)
        {
            var a=points[i];var b=points[i+1];
            var side=(b-a).Cross(Vector3.Up).Normalized();
            float low=float.PositiveInfinity,high=float.NegativeInfinity,beside=float.PositiveInfinity;
            for(int step=0;step<=4;step++)
            {
                var floor=a.Lerp(b,step/4f);
                foreach(float across in new[]{-1f,-.5f,0,.5f,1})
                {
                    var at=floor+side*(across*half);
                    if(!DistrictGroundAt(new(at.X,at.Z)))continue;
                    float rise=ShaTinGroundHeight(new(at.X,at.Z))-floor.Y;
                    low=Mathf.Min(low,rise);high=Mathf.Max(high,rise);
                }
                foreach(float across in new[]{-1f,1})
                    beside=Mathf.Min(beside,DistrictSurfaceHeight(floor+side*(across*(half+.5f)))-floor.Y);
            }
            bool through=low<=ShaTinTrimHeight && high>=-.1f;
            shell[i]=through || beside<ShaTinTunnelHeight+1;
            if(!through){Close();continue;}
            if(run.Count==0)run.Add(a);
            run.Add(b);
        }
        Close();
    }

    // A building seated on the lowest ground under it can reach down through a tunnel. Splits one of its
    // walls, and gives each part its foot: the building's own, or the roof of the lining underneath.
    private IEnumerable<(float Start,float End,float Foot)> OverBores(Vector2 a,Vector2 b,float bottom,float top)
    {
        float Roof(Vector2 at)
        {
            float roof=bottom;
            if(!ShaTinTunnelCells.TryGetValue(ShaTinTerrainBin(at),out var near))return roof;
            foreach(int index in near)
            {
                var (from,to,width)=_shaTinTunnelSpans[index];
                var (floor,distance)=OnSpan(from,to,at);
                if(floor<top && distance<width/2+.35f)roof=Mathf.Max(roof,floor+ShaTinShellHeight);
            }
            return roof;
        }
        int parts=Math.Max(1,Mathf.CeilToInt(a.DistanceTo(b)/2));
        var roofs=new float[parts*2+1];
        for(int k=0;k<roofs.Length;k++)roofs[k]=Roof(a.Lerp(b,k/(parts*2f)));
        if(roofs.All(roof=>roof==bottom)){yield return (0,1,bottom);yield break;}
        for(int k=0;k<parts;k++)
            yield return ((float)k/parts,(float)(k+1)/parts,Mathf.Max(roofs[2*k],Mathf.Max(roofs[2*k+1],roofs[2*k+2])));
    }

    // The parts of a ground triangle outside the linings. The slope above their ceilings stays.
    private static List<Vector2[]> TrimToBores(List<BoreCut> cuts,Vector3 a,Vector3 b,Vector3 c)
    {
        // Clip in the triangle's local coordinates. Even a 4 m triangle can touch both bores.
        var origin=new Vector2(a.X,a.Z);
        var ab=new Vector2(b.X,b.Z)-origin;var ac=new Vector2(c.X,c.Z)-origin;
        var bounds=new Rect2(origin,Vector2.Zero).Expand(origin+ab).Expand(origin+ac);
        float twice=ab.Cross(ac),reach=bounds.Size.Length()+1;
        var dry=new List<Vector2[]> {new[]{Vector2.Zero,ab,ac}};
        foreach(var cut in cuts)
        {
            if(!cut.Bounds.Intersects(bounds))continue;
            // How high the face stands over the floor, linear across it.
            float first=a.Y-cut.Floor(origin);
            float second=b.Y-cut.Floor(origin+ab)-first,third=c.Y-cut.Floor(origin+ac)-first;
            var slope=new Vector2(second*ac.Y-third*ab.Y,ab.X*third-ac.X*second)/twice;
            float level=ShaTinTrimHeight-first,steep=slope.Length();
            // The side of the trim line where the face is below the ceiling. A ring can be concave after the first cut.
            var up=steep>1e-4f?slope/steep:Vector2.Right;
            var on=up*(steep>1e-4f?Mathf.Clamp(level/steep,-reach,reach):level<0?-reach:reach);
            var back=up*(2*reach);var side=back.Orthogonal();
            var low=new[]{on-side,on+side,on+side-back,on-side-back};
            var outline=cut.Outline.Select(p=>p-origin).ToArray();
            var next=new List<Vector2[]>();
            foreach(var ring in dry)
            {
                foreach(var below in Geometry2D.IntersectPolygons(ring,low))next.AddRange(Geometry2D.ClipPolygons(below,outline));
                next.AddRange(Geometry2D.ClipPolygons(ring,low));
            }
            dry=next;
        }
        return dry;
    }

    // The outside of the concrete box: both walls down into the ground, the flat roof, and below each
    // portal the face that closes the space under the road.
    private bool AddDistrictShell(SurfaceTool surface,DistrictPiece piece)
    {
        var strip=piece.Strip;
        var road=HarbourRoads[strip.Index];
        var points=road.Points;var right=strip.Right;
        var shell=_districtShells[strip.Index];
        var bore=_districtBores[strip.Index];
        float half=road.Width/2;
        var wall=new Color("918f85");var roof=new Color("a3a9a2");
        float outer=road.Width/2+.35f;
        var lid=Vector3.Up*ShaTinShellHeight;
        Vector3 Foot(Vector3 p,float floor)=>new(p.X,Mathf.Min(DistrictSurfaceHeight(p),floor)-.5f,p.Z);
        bool any=false;
        for(int i=piece.From+1;i<=piece.To;i++)
        {
            if(!shell[i-1])continue;
            any=true;
            foreach(int side in new[]{-1,1})
            {
                var a=points[i-1]+right[i-1]*(side*outer);var b=points[i]+right[i]*(side*outer);
                Vector3 inner=points[i-1]+right[i-1]*(side*half),far=points[i]+right[i]*(side*half);
                var low=Foot(a,points[i-1].Y);var next=Foot(b,points[i].Y);
                // Where the other road passes, only the edge of the roof box above the ceiling is left.
                bool Passed(float t)=>Paved(a.Lerp(b,t),strip.Index) || Paved(inner.Lerp(far,t),strip.Index);
                var head=Vector3.Up*ShaTinTunnelHeight;
                float kept=0;
                foreach(var (start,stop) in Stretches(a,b,Passed).Append((1,1)))
                {
                    if(start>kept)StreetQuad(surface,a.Lerp(b,kept)+head,a.Lerp(b,start)+head,a.Lerp(b,kept)+lid,a.Lerp(b,start)+lid,wall);
                    if(stop>start)StreetQuad(surface,low.Lerp(next,start),low.Lerp(next,stop),a.Lerp(b,start)+lid,a.Lerp(b,stop)+lid,wall);
                    kept=stop;
                }
            }
            if(!Overhangs(points[i-1],points[i],ShaTinShellHeight,ShaTinShellHeight,strip.Index))
                StreetQuad(surface,points[i-1]-right[i-1]*outer+lid,points[i]-right[i]*outer+lid,
                    points[i-1]+right[i-1]*outer+lid,points[i]+right[i]*outer+lid,roof);
            foreach(int end in new[]{i-1,i})
            {
                if(end!=bore.First && end!=bore.Last)continue;
                var a=points[end]-right[end]*outer;var b=points[end]+right[end]*outer;
                var sill=Vector3.Down*.02f;
                StreetQuad(surface,Foot(a,points[end].Y),Foot(b,points[end].Y),a+sill,b+sill,wall);
            }
        }
        return any;
    }

    // A slip road can run close under the edge of the next deck. The deck is thinner there, to keep 4.6 m of headroom.
    private void SetDeckDepth(DistrictStrip strip,(Vector3 From,Vector3 To,float Width)[] spans,Dictionary<Vector2I,List<int>> cells)
    {
        const float full=.48f;
        Array.Fill(strip.Depth,full);
        if(!strip.Spans.Contains(DistrictSpan.Deck))return;
        var points=HarbourRoads[strip.Index].Points;
        var depth=new float[points.Count];
        for(int i=0;i<points.Count;i++)
        {
            depth[i]=full;
            // A verge that starts at the next point already widens the deck towards it.
            int before=Math.Max(0,i-1),after=Math.Min(points.Count-1,i+1);
            float left=Mathf.Min(DistrictEdge(strip,i,-1),Mathf.Min(DistrictEdge(strip,before,-1),DistrictEdge(strip,after,-1)));
            float right=Mathf.Max(DistrictEdge(strip,i,1),Mathf.Max(DistrictEdge(strip,before,1),DistrictEdge(strip,after,1)));
            for(int k=0;k<=4;k++)
            {
                var at=points[i]+strip.Right[i]*Mathf.Lerp(left,right,k/4f);
                var plan=new Vector2(at.X,at.Z);
                if(!cells.TryGetValue(ShaTinTerrainBin(plan,RoadBinSize),out var near))continue;
                foreach(int index in near)
                {
                    var (from,to,width)=spans[index];
                    var (below,distance)=OnSpan(from,to,plan);
                    float gap=at.Y-below;
                    if(gap>3 && gap<5.2f && distance<width/2)
                        depth[i]=Mathf.Min(depth[i],Mathf.Max(.05f,gap-4.65f));
                }
            }
        }
        // On the tight Kennedy Road ramp the outside edge dips between the
        // cross-sections above the lower access lane. Keep the soffit clear there.
        if(strip.Id=="TD_2316")
            for(int i=8;i<=10;i++)depth[i]=.025f;
        // Thin the neighbouring points too, so that whole spans stay clear.
        for(int i=0;i<points.Count;i++)
            strip.Depth[i]=Mathf.Min(depth[i],Mathf.Min(depth[Math.Max(0,i-1)],depth[Math.Min(points.Count-1,i+1)]));
    }

    // Every span of every road and the road that it belongs to, built on first use. Each deck, wall and flare asks
    // which spans lie at a point, so their cells are far smaller than the terrain's.
    private const float RoadBinSize=16;
    private ((Vector3 From,Vector3 To,float Width)[] Spans,(int Index,int Span)[] Road,Dictionary<Vector2I,List<int>> Cells)? _everyRoadSpan;
    private ((Vector3 From,Vector3 To,float Width)[] Spans,(int Index,int Span)[] Road,Dictionary<Vector2I,List<int>> Cells) EveryRoadSpan()
    {
        if(_everyRoadSpan is { } built)return built;
        var spans=HarbourRoads.SelectMany(road=>road.Points.Zip(road.Points.Skip(1),(from,to)=>(From:from,To:to,road.Width))).ToArray();
        var road=HarbourRoads.SelectMany((row,index)=>Enumerable.Range(0,row.Points.Count-1).Select(span=>(index,span))).ToArray();
        // A district road can be wider than its table says where it turns off from a wider one.
        var tapers=DistrictTapers();
        var reach=spans.Select((row,k)=>tapers.TryGetValue(road[k].index,out var edges)?row with {Width=Mathf.Max(row.Width,
            2*new[]{road[k].span,road[k].span+1}.Max(point=>Mathf.Max(edges.At[point].X,edges.At[point].Y)))}:row).ToArray();
        return (_everyRoadSpan=(spans,road,ShaTinTerrainIndex(reach,DeckShoulder+.2f,RoadBinSize))).Value;
    }

    // A side wall runs on its own carriageway's edge. It is left out where it stands further than this inside
    // another. Larger values leave the two walls of a fork open at the nose, where they begin again.
    private const float WallInset=.02f;

    // True where the asphalt of a road at about this height covers a point. A wall passes its own road:
    // then only other carriageways count, further than WallInset inside their edges.
    private bool Paved(Vector3 at,int own=-1)
    {
        var (spans,road,cells)=EveryRoadSpan();
        var plan=new Vector2(at.X,at.Z);
        if(!cells.TryGetValue(ShaTinTerrainBin(plan,RoadBinSize),out var near))return false;
        foreach(int index in near)
        {
            var (from,to,width)=spans[index];
            var (height,distance)=OnSpan(from,to,plan);
            if(Mathf.Abs(at.Y-height)<1 && distance<width/2 &&
                (own<0 || distance<width/2-WallInset && road[index].Index!=own && !CarriesOn(own,road[index].Index)))return true;
        }
        return false;
    }

    // True when the other road goes on from an end of this one within 30 degrees: one carriageway, however wide
    // it becomes. A road that turns off there is not.
    private bool CarriesOn(int own,int other)
    {
        var a=HarbourRoads[own].Points;var b=HarbourRoads[other].Points;
        bool Meets(Vector3 end,Vector3 inward)
        {
            bool Onward(Vector3 from,Vector3 to)=>end.DistanceSquaredTo(from)<.02f && inward.Normalized().Dot((to-from).Normalized())<-.87f;
            return Onward(b[0],b[1]) || Onward(b[^1],b[^2]);
        }
        return Meets(a[0],a[1]-a[0]) || Meets(a[^1],a[^2]-a[^1]);
    }

    // The parts of the line from a to b that are not left out, as fractions of it.
    private static IEnumerable<(float From,float To)> Stretches(Vector3 a,Vector3 b,Func<float,bool> leftOut)
    {
        int steps=Math.Max(1,Mathf.CeilToInt(a.DistanceTo(b)));
        float start=0;
        bool gone=leftOut(0);
        for(int k=1;k<=steps;k++)
        {
            float low=(k-1f)/steps,high=(float)k/steps;
            if(leftOut(high)==gone)continue;
            // Cut where the other carriageway begins, so two walls that cross at a fork meet without a slit.
            for(int n=0;n<8;n++)
            {
                float middle=(low+high)/2;
                if(leftOut(middle)==gone)low=middle;else high=middle;
            }
            if(!gone)yield return (start,low);
            start=high;gone=!gone;
        }
        if(!gone)yield return (start,1);
    }

    private const float OverhangClearance=4.6f; // the room another road keeps below a structure

    // True where structure from bottom to top above the line a to b would stand in the headroom of another road.
    // Only pairs with a street of the new districts ask: those are fitted into a flat city, where some roads
    // cross too low over one another.
    private bool Overhangs(Vector3 a,Vector3 b,float bottom,float top,int own)
    {
        if(_kowloonDistrictRoadStart<0)return false;
        var (spans,road,cells)=EveryRoadSpan();
        for(int k=0;k<=4;k++)
        {
            var at=a.Lerp(b,k/4f);
            var plan=new Vector2(at.X,at.Z);
            if(!cells.TryGetValue(ShaTinTerrainBin(plan,RoadBinSize),out var near))continue;
            foreach(int index in near)
            {
                int other=road[index].Index;
                if(other==own || Math.Max(own,other)<_kowloonDistrictRoadStart)continue;
                var (from,to,width)=spans[index];
                var (height,distance)=OnSpan(from,to,plan);
                // CarriesOn costs the most, so it is asked only of a span that would be in the way.
                if(distance<width/2-.1f && height<at.Y+top-.35f && height>at.Y+bottom-OverhangClearance && !CarriesOn(own,other))return true;
            }
        }
        return false;
    }

    // True where a tunnel roof from a to b would hang into another road. Right are the unit sides at both ends.
    private bool RoofCrosses(Vector3 a,Vector3 b,Vector3 rightA,Vector3 rightB,int own)
    {
        float edge=HarbourRoads[own].Width/2;
        return new[]{-edge,0,edge}.Any(offset=>Overhangs(a+rightA*offset,b+rightB*offset,ShaTinTunnelHeight,ShaTinTunnelHeight,own));
    }

    // The parts of a side wall from a to b that stand in no other road's carriageway.
    private IEnumerable<(float From,float To)> ClearWall(Vector3 a,Vector3 b,int own)
        =>Stretches(a,b,t=>Paved(a.Lerp(b,t),own));

    // True where a point beside span i of a road lies on the paving of another one at about its height. A road can
    // also come back to its own start.
    private bool OnOtherPaving(DistrictStrip strip,int i,Vector3 at)
    {
        var (spans,road,cells)=EveryRoadSpan();
        var plan=new Vector2(at.X,at.Z);
        if(!cells.TryGetValue(ShaTinTerrainBin(plan,RoadBinSize),out var near))return false;
        foreach(int index in near)
        {
            var (other,span)=road[index];
            if(other==strip.Index && Mathf.Abs(strip.Station[span]-strip.Station[i-1])<LoopLength)continue;
            var (from,to,width)=spans[index];
            var start=new Vector2(from.X,from.Z);var axis=new Vector2(to.X,to.Z)-start;
            float t=(plan-start).Dot(axis)/axis.LengthSquared();
            // A road ends square: beyond its last point there is no paving.
            if(t<0 && span==0 || t>1 && span==HarbourRoads[other].Points.Count-2)continue;
            t=Mathf.Clamp(t,0,1);
            // At a rising merge (Hoi Po Road), a lower ramp's wall can protrude
            // through the higher deck. Keep the guard on the high side of a drop.
            float rise=Mathf.Lerp(from.Y,to.Y,t)-at.Y;
            float reach=HarbourRoads[strip.Index].Elevated && HarbourRoads[other].Elevated?DeckLevel:LaidDeck;
            if(rise < -LaidDeck || rise>reach)continue;
            int side=axis.Cross(plan-start)<0?-1:1;
            float edge=_districtStripOf.TryGetValue(other,out var paved)
                ?Mathf.Lerp(DistrictEdge(paved,span,side,false),DistrictEdge(paved,span+1,side,false),t)*side:width/2;
            if(plan.DistanceTo(start+axis*t)<edge-WallInset)return true;
        }
        return false;
    }

    // The parts of a parapet from a to b, beside span i, that stand on no other road: the walls of a fork begin
    // where they meet.
    private (float From,float To)[] ClearParapet(DistrictStrip strip,int i,Vector3 a,Vector3 b)
        =>Stretches(a,b,t=>OnOtherPaving(strip,i,a.Lerp(b,t))).ToArray();

    private const float LoopLength=30; // a road's own paving this far along it is another carriageway
    private const float LaidDeck=.35f; // no higher than a vehicle rides over
    private const float ClosedRamp=4.4f; // below this height the side of a flyover reaches down to the street
    private const float DeckLevel=1; // another road this far below a deck is still joining it
    // The parts of a deck span's edge that carry its parapet, where that is not all of it. The verges cap only these.
    private readonly Dictionary<(int Road,int Span,int Side),(float From,float To)[]> _parapetParts=new();
    // The solid parts under and beside span i: a deck with its parapets, or the slab beside a sunk road.
    private bool AddDistrictStructure(SurfaceTool surface,DistrictStrip strip,int i)
    {
        var kind=strip.Spans[i-1];
        byte mask=_districtVerges[strip.Index][i-1];
        if(kind is not (DistrictSpan.Deck or DistrictSpan.Sunk) && mask<4)return false;
        var road=HarbourRoads[strip.Index];
        var points=road.Points;var right=strip.Right;
        var grey=new Color("919390");
        // A flyover laid down on the flat city is a street there: it has no underside to close and no drop to guard.
        bool OnGround(int side)
        {
            var at=(points[i-1]+right[i-1]*DistrictEdge(strip,i-1,side)+points[i]+right[i]*DistrictEdge(strip,i,side))/2;
            var plan=new Vector2(at.X,at.Z);
            return !DistrictGroundAt(plan) && !OpenCutAt(plan); // the flat city's own ground, whole
        }
        bool kowloon=_kowloonDistrictRoadStart>=0 && strip.Index>=_kowloonDistrictRoadStart;
        if(kind==DistrictSpan.Deck && kowloon && Mathf.Max(points[i-1].Y,points[i].Y)<LaidDeck && OnGround(-1) && OnGround(1))
        {
            foreach(int side in new[]{-1,1})_parapetParts[(strip.Index,i,side)]=Array.Empty<(float,float)>();
            return false;
        }
        if(kind==DistrictSpan.Sunk)
        {
            // Close the gap between the asphalt, which can be narrower towards a joint, and the retaining wall at the
            // edge of the opening.
            var drop=Vector3.Down*.1f;var skirt=Vector3.Down*.6f;
            foreach(int side in new[]{-1,1})
            {
                Vector3 Paving(int point)=>points[point]+right[point]*side*(Mathf.Min(DistrictEdge(strip,point,side)*side,road.Width/2)-.05f);
                var paved=Paving(i-1);var pavedFar=Paving(i);
                float edge=side*(road.Width/2+.3f);
                var near=points[i-1]+right[i-1]*edge;var far=points[i]+right[i]*edge;
                // Where a neighbouring ramp is paved, the slab and its skirt would stand in its lane.
                for(int k=0;k<4;k++)
                {
                    Vector3 c=near.Lerp(far,k/4f),d=near.Lerp(far,(k+1)/4f);
                    if(Paved(c) || Paved(d) || Overhangs(c,d,-.7f,0,strip.Index))continue;
                    var inside=paved.Lerp(pavedFar,k/4f);var beyond=paved.Lerp(pavedFar,(k+1)/4f);
                    StreetQuad(surface,inside+drop,beyond+drop,c+drop,d+drop,grey);
                    StreetQuad(surface,c+drop,d+drop,c+drop+skirt,d+drop+skirt,grey);
                }
            }
            return true;
        }
        var from=points[i-1]+right[i-1]*DistrictEdge(strip,i-1,-1);var to=points[i]+right[i]*DistrictEdge(strip,i,-1);
        var fromFar=points[i-1]+right[i-1]*DistrictEdge(strip,i-1,1);var toFar=points[i]+right[i]*DistrictEdge(strip,i,1);
        var soffit=Vector3.Down*strip.Depth[i-1];var next=Vector3.Down*strip.Depth[i];var top=Vector3.Up*ShaTinWallTop;
        bool deck=kind==DistrictSpan.Deck;
        if(!deck)soffit=next=Vector3.Down*.5f; // the rail of a street stands on its edge
        float foot=Mathf.Min(soffit.Y,next.Y);
        // The underside in four lengths across, so that a road beside this one takes away only its own side.
        for(int k=0;deck && k<4;k++)
        {
            Vector3 near=from.Lerp(fromFar,k/4f),far=from.Lerp(fromFar,(k+1)/4f);
            Vector3 nearTo=to.Lerp(toFar,k/4f),farTo=to.Lerp(toFar,(k+1)/4f);
            if(Overhangs(near,nearTo,foot,0,strip.Index) || Overhangs(far,farTo,foot,0,strip.Index))continue;
            StreetQuad(surface,far+soffit,farTo+next,near+soffit,nearTo+next,grey);
        }
        // Include the actual edge barriers in the streamed collision body. A deck leaves every merging
        // arm open. A road that crosses a cut has no arm there, so it keeps both parapets.
        bool bridge=deck && !road.Elevated;
        // Neither a parapet nor the face under a bridge may hang into a bore below or beside it.
        void Upright(Vector3 a,Vector3 b,Vector3 footA,Vector3 footB)
        {
            foreach(var (start,stop,roof) in OverBores(new(a.X,a.Z),new(b.X,b.Z),Mathf.Min(footA.Y,footB.Y),Mathf.Max(a.Y,b.Y)))
            {
                Vector3 p=a.Lerp(b,start),q=a.Lerp(b,stop),low=footA.Lerp(footB,start),far=footA.Lerp(footB,stop);
                low.Y=Mathf.Min(p.Y,Mathf.Max(low.Y,roof));far.Y=Mathf.Min(q.Y,Mathf.Max(far.Y,roof));
                StreetQuad(surface,p,q,low,far,grey);
            }
        }
        // In the flat city a ramp can stand in a street's lane, where the verges leave its edge open. Above the
        // height of a lip it is guarded wherever no road joins it, and closed down to the ground until a bus fits under.
        bool raised=kowloon && deck && !bridge && Mathf.Min(points[i-1].Y,points[i].Y)>LaidDeck;
        void Parapet(Vector3 a,Vector3 b,int side)
        {
            // Another road at the deck's own level merges there. One passing below takes only the face under the deck.
            var parts=Overhangs(a,b,OverhangClearance-DeckLevel,ShaTinWallTop,strip.Index)?Array.Empty<(float,float)>():ClearParapet(strip,i,a,b);
            if(parts is not [(0,1)])_parapetParts[(strip.Index,i,side)]=parts;
            bool below=Overhangs(a,b,foot,0,strip.Index);
            // The headroom of a road sunk into the ground can reach up beside the ramp.
            float height=Mathf.Max(a.Y,b.Y);
            bool ramp=raised && height<ClosedRamp && OnGround(side) && !Overhangs(a,b,-height,.1f-height,strip.Index);
            Vector3 footA=ramp?new(a.X,0,a.Z):below?a:a+soffit,footB=ramp?new(b.X,0,b.Z):below?b:b+next;
            foreach(var (start,stop) in parts)Upright(a.Lerp(b,start)+top,a.Lerp(b,stop)+top,footA.Lerp(footB,start),footA.Lerp(footB,stop));
        }
        if(bridge || raised || (mask&(deck?5:4))!=0)Parapet(from,to,-1);
        if(bridge || raised || (mask&(deck?10:8))!=0)Parapet(fromFar,toFar,1);
        if(!bridge)return true;
        // Where the embankment stops short of the cut, face its end.
        foreach(var (end,beyond) in new[]{(i-1,i-2),(i,i)})
        {
            if(beyond<0 || beyond>=strip.Spans.Length || strip.Spans[beyond]!=DistrictSpan.Street)continue;
            var across=right[end]*(road.Width/2);
            var a=points[end]-across;var b=points[end]+across;
            Upright(a,b,DistrictFoot(a),DistrictFoot(b));
        }
        return true;
    }

    private List<(Vector3 From,Vector3 To,float Width)> SunkSpansNear(Vector2[] ring)
    {
        var bounds=new Rect2(ring[0],Vector2.Zero);
        foreach(var corner in ring)bounds=bounds.Expand(corner);
        bounds=bounds.Grow(20);
        return Enumerable.Range(RetainedHarbourRoadCount,HarbourRoads.Count-RetainedHarbourRoadCount).Select(i=>HarbourRoads[i])
            .SelectMany(road=>road.Points.Zip(road.Points.Skip(1),(a,b)=>(a,b,road.Width)))
            .Where(span=>Mathf.Min(span.a.Y,span.b.Y)<-4 && bounds.HasPoint(new(span.a.X,span.a.Z))).ToList();
    }

    // The flat city's ground is a one-sided sheet. Where it stays whole over a road, this is its underside.
    private void BuildDistrictLids(Node3D parent,Material concrete)
    {
        var color=new Color("8a8b85");
        const float Soffit=-.06f;
        for(int k=0;k<_districtLids.Count;k++)
        {
            var ring=_districtLids[k];
            var triangles=Geometry2D.TriangulatePolygon(ring);
            if(triangles.Length==0)throw new InvalidOperationException("District lid does not triangulate at "+ring[0]);
            using var surface=new SurfaceTool();
            surface.Begin(Mesh.PrimitiveType.Triangles);
            Vector3 At(Vector2 p,float y)=>new(p.X,y,p.Y);
            for(int i=0;i<triangles.Length;i+=3)
            {
                Vector3 a=At(ring[triangles[i]],Soffit),b=At(ring[triangles[i+1]],Soffit),c=At(ring[triangles[i+2]],Soffit);
                if((c-a).Cross(b-a).Y>0)(b,c)=(c,b);
                surface.SetNormal(Vector3.Down);surface.SetColor(color);
                // The edges below carry texture positions, so these must too.
                foreach(var corner in new[]{a,b,c}){surface.SetUV(Vector2.Zero);surface.AddVertex(corner);}
            }
            // Its edges, seen from the open cuts beside it. Along the road below, the retaining wall goes on under the street.
            var sunk=SunkSpansNear(ring);
            for(int i=0;i<ring.Length;i++)
            {
                Vector2 from=ring[i],to=ring[(i+1)%ring.Length];
                float foot=Beside(from) is float a && Beside(to) is float b && Beside((from+to)/2)!=null?Mathf.Min(a,b)-.5f:Soffit;
                StreetQuad(surface,At(from,foot),At(to,foot),At(from,0),At(to,0),color);
                StreetQuad(surface,At(to,foot),At(from,foot),At(to,0),At(from,0),color);
            }
            // The level of the sunk road whose edge this point lies at, unless it lies over a carriageway.
            float? Beside(Vector2 at)
            {
                float? level=null;
                foreach(var (start,end,width) in sunk)
                {
                    var (height,distance)=OnSpan(start,end,at);
                    if(distance<width/2)return null;
                    if(distance<width/2+1)level=Mathf.Min(height,level??height);
                }
                return level;
            }
            surface.Index();
            var lid=new MeshInstance3D {Name="DistrictLid_"+k,Mesh=surface.Commit(),MaterialOverride=concrete};
            parent.AddChild(lid);
            RegisterRoadCollision(lid,true);
        }
    }

    // Retaining walls around the open cuts, .25 m thick, from their foot to a parapet above the city.
    private void BuildDistrictWalls(Node3D parent,Material concrete)
    {
        var color=new Color("9b9c95");
        for(int k=0;k<_districtWalls.Count;k++)
        {
            var (line,top)=_districtWalls[k];
            bool closed=new Vector2(line[0].X-line[^1].X,line[0].Z-line[^1].Z).Length()<.1f;
            // Mitred half thickness at each point.
            var offsets=new Vector3[line.Length];
            for(int i=0;i<line.Length;i++)
            {
                Vector3 Side(Vector3 from,Vector3 to)=>new Vector3(to.X-from.X,0,to.Z-from.Z).Cross(Vector3.Up).Normalized();
                var into=i>0?Side(line[i-1],line[i]):closed?Side(line[^2],line[^1]):Side(line[0],line[1]);
                var away=i<line.Length-1?Side(line[i],line[i+1]):closed?Side(line[0],line[1]):into;
                var mitre=(into+away).Normalized();
                offsets[i]=mitre*(.125f/Mathf.Max(.5f,mitre.Dot(into)));
            }
            using var surface=new SurfaceTool();
            surface.Begin(Mesh.PrimitiveType.Triangles);
            Vector3 Top(Vector3 p)=>new(p.X,top,p.Z);
            void End(int i)=>StreetQuad(surface,line[i]-offsets[i],line[i]+offsets[i],Top(line[i]-offsets[i]),Top(line[i]+offsets[i]),color);
            for(int i=1;i<line.Length;i++)
            {
                Vector3 a=line[i-1]-offsets[i-1],b=line[i]-offsets[i],c=line[i-1]+offsets[i-1],d=line[i]+offsets[i];
                StreetQuad(surface,a,b,Top(a),Top(b),color);
                StreetQuad(surface,Top(c),Top(d),c,d,color);
                StreetQuad(surface,Top(a),Top(b),Top(c),Top(d),color);
            }
            if(!closed){End(0);End(line.Length-1);}
            surface.Index();
            var wall=new MeshInstance3D {Name="DistrictWall_"+k,Mesh=surface.Commit(),MaterialOverride=concrete};
            parent.AddChild(wall);
            RegisterRoadCollision(wall,true);
        }
    }

    // Every road span in the open air: all of an ordinary road, and the open parts of a tunnel road.
    private IEnumerable<(Vector3 From,Vector3 To,float Width)> OpenRoadSpans()
    {
        for(int index=0;index<HarbourRoads.Count;index++)
        {
            var road=HarbourRoads[index];
            bool bore=_districtBores.TryGetValue(index,out var lining);
            if(road.Tunnel && !bore)continue;
            for(int i=1;i<road.Points.Count;i++)
                if(!bore || !lining.Lines(i-1))yield return (road.Points[i-1],road.Points[i],road.Width);
        }
    }

    private IEnumerable<(Vector3 From,Vector3 To,float Width)> DistrictShellSpans()
        =>_districtShells.SelectMany(row=>Enumerable.Range(0,row.Value.Length).Where(i=>row.Value[i])
            .Select(i=>(HarbourRoads[row.Key].Points[i],HarbourRoads[row.Key].Points[i+1],HarbourRoads[row.Key].Width+.7f)));
}
