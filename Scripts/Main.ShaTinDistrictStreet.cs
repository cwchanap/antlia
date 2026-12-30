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
    private sealed record DistrictStrip(string Id,int Index,Vector3[] Right,float[] Station,DistrictSpan[] Spans,float[] Depth,Vector2[] Edges,Vector2[] Flare,Vector3?[] Wedge,Vector3?[] Cap);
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

    private Vector3 DistrictFoot(Vector3 p)=>new(p.X,Mathf.Min(ShaTinGroundHeight(new(p.X,p.Z))-.2f,p.Y-.35f),p.Z);

    // At shared junctions the new branches overlap the existing through
    // road. Follow its transverse section, including on the 8.5% climb at
    // Hung Mui Kuk. A small inset keeps the two asphalt faces distinct.
    private Dictionary<Vector2I,List<int>> _shaTinSurfaceCells=null!;
    private Vector3 SeatOnStreet(DistrictStrip strip,float along,Vector3 p)
    {
        var at=new Vector2(p.X,p.Z);
        if(!_shaTinSurfaceCells.TryGetValue(ShaTinTerrainBin(at),out var spans))return p;
        bool first=along<strip.Station[^1]/2;
        bool nearEnd=(first?along:strip.Station[^1]-along)<9;
        var end=HarbourRoads[strip.Index].Points[first?0:^1];
        float best=float.PositiveInfinity,height=p.Y,half=0;
        foreach(int index in spans)
        {
            var (a,b,width)=_shaTinSurfaceSpans[index];
            var (level,gap)=OnSpan(a,b,at);
            if(gap>=best || gap>width/2+1)continue;
            // Distinct adjacent carriageways already have separate profiles. The street
            // under the branch's end may slope well away across the branch's width.
            var start=new Vector2(a.X,a.Z);var axis=new Vector2(b.X,b.Z)-start;
            bool under=nearEnd && Mathf.Abs((new Vector2(end.X,end.Z)-start).Cross(axis))<axis.Length();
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

    // Where the kerb radius at a corner is not enough: the outer side of five turns, which the bus swings out
    // over. Widened by 1.75 m, tapering back to the normal kerb line.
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
            _=>float.PositiveInfinity
        };
        return 1.75f*Mathf.Clamp((24-distance)/7,0,1);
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
            widths.Add((i,radius-Mathf.Sqrt(Mathf.Max(0,radius*radius-back*back))));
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
        foreach(string id in _districtSpeeds.Keys)
        {
            int index=_harbourRoadIndex[id];
            var road=HarbourRoads[index];
            var points=road.Points;
            var (right,station)=RoadSides(points);
            var strip=new DistrictStrip(id,index,right,station,DistrictSpans(index),new float[points.Count],tapers[index].At,new Vector2[points.Count],new Vector3?[2],new Vector3?[2]);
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
        bool Junction(Vector3 point)=>joints[point].Count!=2 || elbows.Contains(point);
        foreach(var strip in strips)
        foreach(int way in new[]{1,-1})
        {
            // Through joins already share an edge. A single arm lands on an existing street. Extending a flat cap
            // behind it would put a step across a sloping through lane.
            var road=HarbourRoads[strip.Index];int i=way>0?0:road.Points.Count-1;
            if(joints[road.Points[i]].Count>1 && Junction(road.Points[i]))
                strip.Cap[way>0?0:1]=road.Points[i]+strip.Right[i].Cross(Vector3.Up)*(way*Mathf.Min(3.5f,road.Width/2));
        }
        var pieces=strips.SelectMany(DistrictPieces).ToArray();
        Vector2I Tile(DistrictPiece piece)
        {
            var at=HarbourRoads[piece.Strip.Index].Points[(piece.From+piece.To+1)/2];
            return new(Mathf.FloorToInt(at.X/320),Mathf.FloorToInt(at.Z/320));
        }

        _shaTinSurfaceCells=ShaTinTerrainIndex(_shaTinSurfaceSpans,1);
        void Pave(SurfaceTool floor,DistrictPiece piece,Vector3 origin)
        {
            var strip=piece.Strip;
            var road=HarbourRoads[strip.Index];var points=road.Points;
            var right=strip.Right;var station=strip.Station;
            // The paint ends at a junction, clear of the widest road that crosses there.
            float Bare(int end)=>!Junction(points[end])?-100:Mathf.Max(0,joints[points[end]].Max(arm=>HarbourRoads[arm.Strip.Index].Width/2*
                Mathf.Abs(ArmWay(points,end).Cross(ArmWay(HarbourRoads[arm.Strip.Index].Points,arm.End))))-3.7f);
            float first=Bare(0),last=station[^1]-Bare(points.Count-1);
            var counts=tapers[strip.Index].Lanes;var lanes=new Color();
            void Vertex(Vector3 p,Vector3 normal,float x,int i,bool cap=false)
            {
                float along=station[i];
                p=SeatOnStreet(strip,along,p);
                // Level with the flat city's ground, the asphalt would flicker through it, and just
                // below, it would disappear. Seat it just above. The ground opens where a road is 3.5 cm down.
                if(p.Y>=-.035f && p.Y<.012f && !DistrictGroundAt(new(p.X,p.Z)))p.Y=.012f;
                var (middle,half)=LaneBand(road.Width/2,strip.Edges[i]);
                floor.SetUV(new(x-middle,along));floor.SetUV2(new(half,cap?0:Mathf.Min(along-first,last-along)));floor.SetColor(lanes);floor.SetNormal(normal);
                floor.AddVertex(p-origin+Vector3.Up*(cap?.03f:.035f));
            }
            for(int i=piece.From+1;i<=piece.To;i++)
            {
                // A span is shorter than a dash and its gap, so it lies in two of them at most.
                int dash=(int)(station[i-1]/LaneDash),next=Math.Min((int)(station[i]/LaneDash),counts.Length-1);
                lanes=dash%2==0?new(counts[dash]/8f,counts[next]/8f,0):new(counts[next]/8f,counts[dash]/8f,0);
                if(dash==next)lanes=new(counts[dash]/8f,counts[dash]/8f,0);
                void Band(float left,float nextLeft,float outer,float nextOuter,bool cap)
                {
                    var a=points[i-1]+right[i-1]*left;var b=points[i]+right[i]*nextLeft;
                    var c=points[i-1]+right[i-1]*outer;var d=points[i]+right[i]*nextOuter;
                    var normal=((c-a)+(d-b)).Cross(points[i]-points[i-1]).Normalized();
                    if((c-a).Cross(b-a).Y>0)
                    {
                        Vertex(a,normal,left,i-1,cap);Vertex(b,normal,nextLeft,i,cap);Vertex(c,normal,outer,i-1,cap);
                    }
                    if((d-c).Cross(b-c).Y>0)
                    {
                        Vertex(c,normal,outer,i-1,cap);Vertex(b,normal,nextLeft,i,cap);Vertex(d,normal,nextOuter,i,cap);
                    }
                }
                float E(int point,int side,bool flare=false)=>DistrictEdge(strip,point,side,flare);
                Band(E(i-1,-1),E(i,-1),E(i-1,1),E(i,1),false);
                // Corner flares lie unpainted and a little lower, like the caps, so they cannot fight another road's markings.
                if(strip.Flare[i-1]==Vector2.Zero && strip.Flare[i]==Vector2.Zero)continue;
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
            BuildShaTinCover(district,strip.Id,road.Width,road.Points,strip.Right,strip.Station,bore.Chinese,Hud.TitleCase(road.Name),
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

    private Node3D BuildDistrictVerges(DistrictPiece[] pieces,Material concrete,Material paving)
    {
        var root=new Node3D {Name="ShaTinStreetEdges"};
        using var faces=new SurfaceTool();
        using var paths=new SurfaceTool();
        faces.Begin(Mesh.PrimitiveType.Triangles);
        paths.Begin(Mesh.PrimitiveType.Triangles);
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
            // The kerbs on Tong Yin Street sit on the tunnel roof. Their
            // retaining walls must never descend into either traffic bore.
            Vector3 Foot(Vector3 p)=>strip.Id=="TD_165464" && p.Z is >-820 and <-780?p-Vector3.Up*.35f:DistrictFoot(p);
            var points=road.Points;var right=strip.Right;
            var verges=_districtVerges[strip.Index];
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
                        StreetQuad(faces,a+Vector3.Down*strip.Depth[i-1],b+Vector3.Down*strip.Depth[i],a,b,wall);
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
                if(!clear)
                {
                    a=SeatOnStreet(strip,strip.Station[i-1],a);b=SeatOnStreet(strip,strip.Station[i],b);
                    // Below a flare's surface, or the wall's top shows as a line where the flare runs onto another road.
                    var rim=Vector3.Up*(strip.Flare[i-1]==Vector2.Zero && strip.Flare[i]==Vector2.Zero?.035f:.028f);
                    StreetQuad(faces,a+rim,b+rim,Foot(a),Foot(b),wall);
                    continue;
                }
                walks=true;
                var step=Vector3.Up*.18f;
                var c=a+right[i-1]*sign*1.85f;var d=b+right[i]*sign*1.85f;
                StreetQuad(faces,Foot(a),Foot(b),a+step,b+step,curb);
                if(!Walk(i-1,flag))StreetQuad(faces,a+step,c+step,Foot(a),Foot(c),wall);
                if(!Walk(i+1,flag))StreetQuad(faces,b+step,d+step,Foot(b),Foot(d),wall);
                StreetQuad(paths,a+step,b+step,c+step,d+step,Colors.White);
                StreetQuad(faces,c+step,d+step,Foot(c),Foot(d),wall);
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
