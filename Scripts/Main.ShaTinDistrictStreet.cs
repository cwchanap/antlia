using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class Main
{
    private enum DistrictSpan:byte {Street,Deck,Sunk,Lined}
    // Spans[i] is the kind of the road between points i and i+1.
    // Depth is the thickness of a deck at each point.
    private sealed record DistrictStrip(string Id,int Index,Vector3[] Right,float[] Station,DistrictSpan[] Spans,float[] Depth);
    // The points From..To of a strip that share their meshes: a whole road, or a part of a tunnel road.
    private readonly record struct DistrictPiece(DistrictStrip Strip,int From,int To,bool Lined);
    private const float DistrictPieceLength=64;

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

    private float DistrictEdge(DistrictStrip strip,int point,int side)
    {
        var road=HarbourRoads[strip.Index];
        float half=road.Width/2;
        if(!road.Elevated)
        {
            // A cut is only as wide as its road, so a sunk road keeps a plain edge.
            var spans=strip.Spans;
            bool sunk=point>0 && spans[point-1]==DistrictSpan.Sunk || point<spans.Length && spans[point]==DistrictSpan.Sunk;
            return (half+(sunk?0:TurningApron(strip,point,side)))*side;
        }
        // A turning double-decker sweeps beyond its wheels. Leave a paved
        // shoulder between the painted running lane and the solid parapet.
        var flags=_districtVerges[strip.Index];
        int adjacent=(point>0?flags[point-1]:0) | (point<flags.Length?flags[point]:0);
        return side*(half+((adjacent&(side<0?1:2))==0?0:1.15f));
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
        var strips=new List<DistrictStrip>();
        var roadSpans=HarbourRoads.SelectMany(road=>road.Points.Zip(road.Points.Skip(1),(from,to)=>(From:from,To:to,road.Width))).ToArray();
        var roadCells=ShaTinTerrainIndex(roadSpans,0);
        foreach(string id in _districtSpeeds.Keys)
        {
            int index=_harbourRoadIndex[id];
            var road=HarbourRoads[index];
            var points=road.Points;
            var right=new Vector3[points.Count];
            var station=new float[points.Count];
            for(int i=1;i<points.Count;i++)
            {
                var side=(points[i]-points[i-1]).Cross(Vector3.Up).Normalized();
                right[i-1]=i==1?side:DistrictCorner(right[i-1],side);
                right[i]=side;
                station[i]=station[i-1]+points[i].DistanceTo(points[i-1]);
            }
            var strip=new DistrictStrip(id,index,right,station,DistrictSpans(index),new float[points.Count]);
            SetDeckDepth(strip,roadSpans,roadCells);
            for(int i=0;i<strip.Spans.Length;i++)
                if(strip.Spans[i]==DistrictSpan.Lined)_shaTinTunnelSpans.Add((points[i],points[i+1],road.Width));
            strips.Add(strip);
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
        bool Junction(Vector3 point)=>joints[point].Count!=2 || elbows.Contains(point);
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
            float half=road.Width/2;
            var right=strip.Right;var station=strip.Station;
            bool start=Junction(points[0]),end=Junction(points[^1]);
            void Vertex(Vector3 p,Vector3 normal,float x,float along,bool cap=false)
            {
                p=SeatOnStreet(strip,along,p);
                // Level with the flat city's ground, the asphalt would fight it, and a few centimetres
                // below, a bus catches on the ground's edge. Seat it just above.
                if(p.Y>-.06f && p.Y<.012f && !DistrictGroundAt(new(p.X,p.Z)))p.Y=.012f;
                float paint=Mathf.Min(start?along:100,end?station[^1]-along:100);
                floor.SetUV(new(x,along));floor.SetUV2(new(half,cap?0:paint));floor.SetNormal(normal);
                floor.AddVertex(p-origin+Vector3.Up*(cap?.03f:.035f));
            }
            for(int i=piece.From+1;i<=piece.To;i++)
            {
                float left=DistrictEdge(strip,i-1,-1),nextLeft=DistrictEdge(strip,i,-1);
                float outer=DistrictEdge(strip,i-1,1),nextOuter=DistrictEdge(strip,i,1);
                var a=points[i-1]+right[i-1]*left;var b=points[i]+right[i]*nextLeft;
                var c=points[i-1]+right[i-1]*outer;var d=points[i]+right[i]*nextOuter;
                float s=station[i-1],t=station[i];
                var normal=((c-a)+(d-b)).Cross(points[i]-points[i-1]).Normalized();
                if((c-a).Cross(b-a).Y>0)
                {
                    Vertex(a,normal,left,s);Vertex(b,normal,nextLeft,t);Vertex(c,normal,outer,s);
                }
                if((d-c).Cross(b-c).Y>0)
                {
                    Vertex(c,normal,outer,s);Vertex(b,normal,nextLeft,t);Vertex(d,normal,nextOuter,t);
                }
            }
            // Fill the outside of a fork. Through joins already share an edge.
            foreach(int i in new[]{piece.From,piece.To})
            {
                if(i>0 && i<points.Count-1)continue;
                // A single arm lands on an existing street. Extending a flat cap
                // behind it would put a step across a sloping through lane.
                if(joints[points[i]].Count<2 || !Junction(points[i]))continue;
                var across=right[i]*(i==0?1:-1);
                var middle=points[i];
                var behind=middle+across.Cross(Vector3.Up)*Mathf.Min(3.5f,half);
                Vertex(middle-across*half,Vector3.Up,0,station[i],true);
                Vertex(middle+across*half,Vector3.Up,0,station[i],true);
                Vertex(behind,Vector3.Up,0,station[i],true);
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
                    structure|=AddDistrictStructure(decks,piece.Strip,i,roadSpans,roadCells);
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
        GD.Print($"ANTILA_DISTRICT_STREETS: {strips.Count} streets in {pieces.Length} pieces, {_districtBores.Count} tunnel roads and {_districtWalls.Count} retaining walls");
    }

    private void RegisterDistrictLamps(DistrictPiece[] tile)
    {
        var lamps=new List<Transform3D>();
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
                if(_footbridges.Any(b=>baseAt.DistanceTo(Geometry2D.GetClosestPointToSegment(baseAt,b.Start,b.End))<b.Width/2+2))continue;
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
                bool clear=(verges[i-1]&flag)!=0;
                sides=true;
                if(kind==DistrictSpan.Deck)
                {
                    var top=Vector3.Up*ShaTinWallTop;
                    // A road that crosses a cut keeps both parapets.
                    if(!clear && road.Elevated)
                    {
                        StreetQuad(faces,a+Vector3.Down*strip.Depth[i-1],b+Vector3.Down*strip.Depth[i],a,b,wall);
                        continue;
                    }
                    var lip=top+Vector3.Up*.1f;
                    StreetQuad(faces,a+top,b+top,a+lip,b+lip,curb);
                    StreetQuad(faces,a+lip,b+lip,a+lip+right[i-1]*sign*.25f,b+lip+right[i]*sign*.25f,curb);
                    continue;
                }
                if(!clear)
                {
                    a=SeatOnStreet(strip,strip.Station[i-1],a);b=SeatOnStreet(strip,strip.Station[i],b);
                    StreetQuad(faces,a+Vector3.Up*.035f,b+Vector3.Up*.035f,Foot(a),Foot(b),wall);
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
