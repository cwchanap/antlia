using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class Main
{
    private sealed record DistrictStrip(string Id,int Index,Vector3[] Right,float[] Station);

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
        if(!road.Elevated)return (half+TurningApron(strip,point,side))*side;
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
                if(road.Tunnel)_shaTinTunnelSpans.Add((points[i-1],points[i],road.Width));
            }
            var strip=new DistrictStrip(id,index,right,station);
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
        Vector2I Tile(DistrictStrip strip)
        {
            var path=HarbourRoads[strip.Index].Points;
            var at=path[path.Count/2];
            return new(Mathf.FloorToInt(at.X/320),Mathf.FloorToInt(at.Z/320));
        }

        // At shared junctions the new branches overlap the existing through
        // road. Follow its transverse section, including on the 8.5% climb at
        // Hung Mui Kuk. A small inset keeps the two asphalt faces distinct.
        var retained=ShaTinTerrainIndex(_shaTinSurfaceSpans,1);
        Vector3 SeatJunction(Vector3 p)
        {
            var at=new Vector2(p.X,p.Z);
            if(!retained.TryGetValue(ShaTinTerrainBin(at),out var spans))return p;
            float best=float.PositiveInfinity,height=p.Y,half=0;
            foreach(int index in spans)
            {
                var (a,b,width)=_shaTinSurfaceSpans[index];
                var start=new Vector2(a.X,a.Z);var axis=new Vector2(b.X-a.X,b.Z-a.Z);
                float t=Mathf.Clamp((at-start).Dot(axis)/axis.LengthSquared(),0,1);
                float gap=at.DistanceSquaredTo(start+axis*t);
                float reach=width/2+1;
                if(gap>=best || gap>reach*reach)continue;
                var level=Mathf.Lerp(a.Y,b.Y,t);
                // Distinct adjacent carriageways already have separate profiles.
                if(Mathf.Abs(level-p.Y)>.135f)continue;
                best=gap;half=width/2;height=level;
            }
            if(float.IsFinite(best))
                p.Y=Mathf.Lerp(height-.018f,p.Y,Mathf.Clamp(Mathf.Sqrt(best)-half,0,1));
            return p;
        }

        // The covered road uses the interior light layer, as in Lion Rock.
        foreach(var group in strips.GroupBy(s=>(Cell:Tile(s),Covered:HarbourRoads[s.Index].Tunnel)))
        {
            using var floor=new SurfaceTool();
            floor.Begin(Mesh.PrimitiveType.Triangles);
            using var decks=new SurfaceTool();
            decks.Begin(Mesh.PrimitiveType.Triangles);
            bool structure=false;
            // Keep triangle vertices local to each tile. At the eastern edge
            // world-space single precision can lose a ray on a shared diagonal.
            var origin=new Vector3(group.Key.Cell.X*320,0,group.Key.Cell.Y*320);
            var tile=group.ToArray();
            foreach(var strip in tile)
            {
                var road=HarbourRoads[strip.Index];var points=road.Points;
                float half=road.Width/2;
                var right=strip.Right;var station=strip.Station;
                if(road.Tunnel)
                {
                    bool east=road.Name=="TSEUNG LAM HIGHWAY";
                    BuildShaTinCover(district,strip.Id,road.Width,points,right,station,
                        east?"將藍公路":"馬鞍山繞道",east?"Tseung Lam Highway":"Ma On Shan Bypass",
                        start:strip.Id!="TD_278107",end:strip.Id!="TD_278084");
                }
                bool start=Junction(points[0]),end=Junction(points[^1]);
                void Pave(Vector3 p,Vector3 normal,float x,float along,bool cap=false)
                {
                    p=SeatJunction(p);
                    float paint=Mathf.Min(start?along:100,end?station[^1]-along:100);
                    floor.SetUV(new(x,along));floor.SetUV2(new(half,cap?0:paint));floor.SetNormal(normal);
                    // The first metres of Sau Mau Ping Road share Y=0 with
                    // the old Kowloon ground. Seat the asphalt just above it.
                    if(p.X<5910 && strip.Id is "TD_100165" or "TD_100358" or "TD_100359")p.Y+=.012f;
                    floor.AddVertex(p-origin+Vector3.Up*(cap?.03f:.035f));
                }
                for(int i=1;i<points.Count;i++)
                {
                    float left=DistrictEdge(strip,i-1,-1),nextLeft=DistrictEdge(strip,i,-1);
                    float outer=DistrictEdge(strip,i-1,1),nextOuter=DistrictEdge(strip,i,1);
                    var a=points[i-1]+right[i-1]*left;var b=points[i]+right[i]*nextLeft;
                    var c=points[i-1]+right[i-1]*outer;var d=points[i]+right[i]*nextOuter;
                    float s=station[i-1],t=station[i];
                    var normal=((c-a)+(d-b)).Cross(points[i]-points[i-1]).Normalized();
                    if((c-a).Cross(b-a).Y>0)
                    {
                        Pave(a,normal,left,s);Pave(b,normal,nextLeft,t);Pave(c,normal,outer,s);
                    }
                    if((d-c).Cross(b-c).Y>0)
                    {
                        Pave(c,normal,outer,s);Pave(b,normal,nextLeft,t);Pave(d,normal,nextOuter,t);
                    }
                    if(road.Elevated)
                    {
                        structure=true;
                        var offset=Vector3.Down*.48f;
                        var grey=new Color("919390");
                        StreetQuad(decks,c+offset,d+offset,a+offset,b+offset,grey);
                        // Include the actual edge barriers in the streamed
                        // collision body. Leave every merging arm open.
                        byte mask=_districtVerges[strip.Index][i-1];
                        var top=Vector3.Up*.84f;
                        if((mask&1)!=0)StreetQuad(decks,a+offset,b+offset,a+top,b+top,grey);
                        if((mask&2)!=0)StreetQuad(decks,c+top,d+top,c+offset,d+offset,grey);
                    }
                }
                // Fill the outside of a fork. Through joins already share an edge.
                foreach(int i in new[]{0,points.Count-1})
                {
                    // A single arm lands on an existing street. Extending a flat cap
                    // behind it would put a step across a sloping through lane.
                    if(joints[points[i]].Count<2 || !Junction(points[i]))continue;
                    var across=right[i]*(i==0?1:-1);
                    var middle=points[i];
                    var behind=middle+across.Cross(Vector3.Up)*Mathf.Min(3.5f,half);
                    Pave(middle-across*half,Vector3.Up,0,0,true);
                    Pave(middle+across*half,Vector3.Up,0,0,true);
                    Pave(behind,Vector3.Up,0,0,true);
                }
            }
            var (cell,covered)=group.Key;
            string tileName=$"{cell.X}_{cell.Y}"+(covered?"_Covered":"");
            floor.Index();
            var mesh=new MeshInstance3D {Name="DistrictRoad_"+tileName,Mesh=floor.Commit(),Position=origin,
                MaterialOverride=asphalt,Layers=covered?2u:1u};
            district.AddChild(mesh);
            RegisterRoadCollision(mesh,false,true);
            if(structure)
            {
                decks.Index();
                var deck=new MeshInstance3D {Name="DistrictStructure_"+tileName,Mesh=decks.Commit(),MaterialOverride=concrete};
                district.AddChild(deck);
                RegisterRoadCollision(deck,true);
            }
            RegisterDistrictLamps(tile);
            var box=mesh.Transform*mesh.GetAabb();
            RegisterScenery(new Rect2(box.Position.X,box.Position.Z,box.Size.X,box.Size.Z).Grow(3),1250,
                ()=>BuildDistrictVerges(tile,concrete,paving));
        }
        GD.Print($"ANTILA_DISTRICT_STREETS: {strips.Count} streets in {district.GetChildCount()} surface and structure batches");
    }

    private void RegisterDistrictLamps(DistrictStrip[] tile)
    {
        var lamps=new List<Transform3D>();
        foreach(var strip in tile)
        {
            var road=HarbourRoads[strip.Index];
            if(road.Tunnel || road.Name=="ACCESS ROAD")continue;
            var verges=_districtVerges[strip.Index];
            float next=15;
            for(int i=2;i<verges.Length-1;i++)
            {
                float along=strip.Station[i];
                if(along<next || along>strip.Station[^1]-12 || (verges[i-1]&verges[i]&1)==0)continue;
                var right=strip.Right[i].Normalized();
                var pose=new Basis(right,Vector3.Up,right.Cross(Vector3.Up));
                var at=road.Points[i]+strip.Right[i]*DistrictEdge(strip,i,-1)-right*(road.Elevated?.13f:1.1f);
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

    private Node3D BuildDistrictVerges(DistrictStrip[] strips,Material concrete,Material paving)
    {
        var root=new Node3D {Name="ShaTinStreetEdges"};
        using var faces=new SurfaceTool();
        using var paths=new SurfaceTool();
        faces.Begin(Mesh.PrimitiveType.Triangles);
        paths.Begin(Mesh.PrimitiveType.Triangles);
        bool sides=false,walks=false;
        var curb=new Color("b8b5ac");var wall=new Color("918f85");
        foreach(var strip in strips)
        {
            var road=HarbourRoads[strip.Index];
            // The kerbs on Tong Yin Street sit on the tunnel roof. Their
            // retaining walls must never descend into either traffic bore.
            Vector3 Foot(Vector3 p)=>strip.Id=="TD_165464" && p.Z is >-820 and <-780
                ?p-Vector3.Up*.35f:new(p.X,Mathf.Min(ShaTinGroundHeight(new(p.X,p.Z))-.2f,p.Y-.35f),p.Z);
            var points=road.Points;var right=strip.Right;
            var verges=_districtVerges[strip.Index];
            for(int i=1;i<points.Count;i++)
            for(int sign=-1;sign<=1;sign+=2)
            {
                var a=points[i-1]+right[i-1]*DistrictEdge(strip,i-1,sign);
                var b=points[i]+right[i]*DistrictEdge(strip,i,sign);
                bool clear=(verges[i-1]&(sign<0?1:2))!=0;
                if(road.Tunnel)
                {
                    // The outside of the covered bypass is visible on the bend.
                    // Seat its concrete wall on the slope below the tile lining.
                    sides=true;
                    var outerA=a+right[i-1]*sign*.25f;var outerB=b+right[i]*sign*.25f;
                    var roof=Vector3.Up*ShaTinTunnelHeight;
                    StreetQuad(faces,Foot(outerA),Foot(outerB),outerA+roof,outerB+roof,wall);
                    StreetQuad(faces,outerA+roof,outerB+roof,a+roof,b+roof,curb);
                    continue;
                }
                if(road.Elevated)
                {
                    sides=true;
                    var top=Vector3.Up*.84f;
                    if(!clear)
                    {
                        StreetQuad(faces,a+Vector3.Down*.48f,b+Vector3.Down*.48f,a,b,wall);
                        continue;
                    }
                    var lip=top+Vector3.Up*.1f;
                    StreetQuad(faces,a+top,b+top,a+lip,b+lip,curb);
                    StreetQuad(faces,a+lip,b+lip,a+lip+right[i-1]*sign*.25f,b+lip+right[i]*sign*.25f,curb);
                    continue;
                }
                sides=true;
                if(!clear)
                {
                    StreetQuad(faces,a+Vector3.Up*.035f,b+Vector3.Up*.035f,Foot(a),Foot(b),wall);
                    continue;
                }
                walks=true;
                var step=Vector3.Up*.18f;
                var c=a+right[i-1]*sign*1.85f;var d=b+right[i]*sign*1.85f;
                StreetQuad(faces,Foot(a),Foot(b),a+step,b+step,curb);
                int flag=sign<0?1:2;
                if(i==1 || (verges[i-2]&flag)==0)StreetQuad(faces,a+step,c+step,Foot(a),Foot(c),wall);
                if(i==verges.Length || (verges[i]&flag)==0)StreetQuad(faces,b+step,d+step,Foot(b),Foot(d),wall);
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
