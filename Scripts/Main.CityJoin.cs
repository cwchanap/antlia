using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

// Where the retained flat city meets the district ground: the boundary wall and the openings.
public partial class Main
{
    // Stretches of the old boundary with district ground beyond them.
    private readonly List<Vector2[]> _openedBoundary=new();

    private bool RetainedLandAt(Vector2 at)=>
        Geometry2D.IsPointInPolygon(at,KowloonEastLand) || Geometry2D.IsPointInPolygon(at,KowloonWestLand) ||
        _kwunTongTownLand.Length>0 && Geometry2D.IsPointInPolygon(at,_kwunTongTownLand) ||
        _kowloonAreaLand.Length>0 && Geometry2D.IsPointInPolygon(at,_kowloonAreaLand[0]) &&
            !_kowloonAreaLand.Skip(1).Any(hole=>Geometry2D.IsPointInPolygon(at,hole));

    // The district ground is the top surface here, also where it buried the old flat city.
    private void CheckDistrictGroundContinues(Vector2 at)
    {
        float height=ShaTinGroundHeight(at);
        using var ray=PhysicsRayQueryParameters3D.Create(new(at.X,900,at.Y),new(at.X,height-.5f,at.Y),1);
        using var hit=GetWorld3D().DirectSpaceState.IntersectRay(ray);
        if(hit.Count==0 || (hit["collider"].AsGodotObject() as Node)?.GetParent()?.Name!="ShaTinCountrysideGround" ||
            Mathf.Abs(hit["position"].AsVector3().Y-height)>.06f)
            throw new InvalidOperationException($"District ground must continue at {at}, {height:0.00} m");
    }

    // The ground goes on across an edge where the drawn terrain once stopped.
    private void CheckFormerEdge(Vector2 across,params Vector2[] spots)
    {
        foreach(var at in spots)
        {
            if(Mathf.Abs(ShaTinGroundHeight(at-across)-ShaTinGroundHeight(at))>30)
                throw new InvalidOperationException($"Cliff in the ground at the former terrain edge {at}");
            CheckDistrictGroundContinues(at);
        }
    }

    // Looks down from just above the wall top, so that ground over it does not hide a wall.
    private bool BoundaryWallAt(Vector2 at)
    {
        using var ray=PhysicsRayQueryParameters3D.Create(new(at.X,1.01f,at.Y),new(at.X,-.5f,at.Y),1);
        using var hit=GetWorld3D().DirectSpaceState.IntersectRay(ray);
        return hit.Count>0 && (hit["collider"].AsGodotObject() as Node)?.GetParent()?.Name=="KowloonBoundary";
    }

    // Geometry2D.IsPointInPolygon takes points some centimetres off an edge as inside at these coordinates.
    private static bool InsideRing(Vector2[] ring,Vector2 point)
    {
        bool inside=false;
        for(int i=0,j=ring.Length-1;i<ring.Length;j=i++)
            if(ring[i].Y>point.Y!=ring[j].Y>point.Y &&
                point.X<(ring[j].X-ring[i].X)*(point.Y-ring[i].Y)/(ring[j].Y-ring[i].Y)+ring[i].X)inside=!inside;
        return inside;
    }

    private bool DryDistrictGroundAt(Vector2 at)=>DistrictGroundAt(at) && !ShaTinWaterAt(at);

    // The wall stays where the far side of the retained city is water or void. It goes where the western sea or an
    // opening has taken the ground beside it.
    private void TrimKowloonBoundary()
    {
        var kept=new List<Vector2[]>();
        var run=new List<Vector2>();
        bool opened=false;
        void End()
        {
            if(run.Count>1)(opened?_openedBoundary:kept).Add(run.ToArray());
            run.Clear();
        }
        foreach(var line in _kowloonBoundary)
        {
            for(int i=1;i<line.Length;i++)
            {
                var a=line[i-1];var b=line[i];
                float length=a.DistanceTo(b);
                if(length<.001f)continue;
                var outward=(b-a).Orthogonal()/length*1.5f;
                var middle=(a+b)/2;
                bool left=RetainedLandAt(middle+outward),right=RetainedLandAt(middle-outward);
                var far=left==right?new[]{outward,-outward}:new[]{left?-outward:outward};
                var near=left==right?far:new[]{-far[0]};
                int pieces=Mathf.CeilToInt(length/4);
                for(int piece=0;piece<pieces;piece++)
                {
                    var from=a.Lerp(b,piece/(float)pieces);
                    var at=a.Lerp(b,(piece+.5f)/pieces);
                    bool open=near.All(side=>OpenCutAt(at+side) || WesternWaterAt(at+side)) || far.All(side=>DryDistrictGroundAt(at+side));
                    if(run.Count>0 && open!=opened)
                    {
                        if(piece>0)run.Add(from);
                        End();
                    }
                    if(run.Count==0){run.Add(from);opened=open;}
                }
                run.Add(b);
            }
            End();
        }
        _kowloonBoundary.Clear();
        _kowloonBoundary.AddRange(kept);
    }

    // The boxes of Tools/model_tunnel.py: .6 m thick, from 2.2 m below the city to 1 m above it.
    private ArrayMesh BuildKowloonBoundaryMesh()
    {
        using var box=new BoxMesh();
        using var unit=box.GetMeshArrays();
        var corners=unit[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var normals=unit[(int)Mesh.ArrayType.Normal].AsVector3Array();
        var order=unit[(int)Mesh.ArrayType.Index].AsInt32Array();
        var points=new List<Vector3>();var facing=new List<Vector3>();var indices=new List<int>();
        foreach(var line in _kowloonBoundary)
        for(int i=1;i<line.Length;i++)
        {
            var from=line[i-1];var to=line[i];
            float length=from.DistanceTo(to);
            if(length<.001f)continue;
            var along=new Vector3(to.X-from.X,0,to.Y-from.Y)/length;
            var turn=new Basis(Vector3.Up.Cross(along),Vector3.Up,along);
            var centre=new Vector3((from.X+to.X)/2,-.6f,(from.Y+to.Y)/2);
            int first=points.Count;
            points.AddRange(corners.Select(corner=>centre+turn*(corner*new Vector3(.6f,3.2f,length))));
            facing.AddRange(normals.Select(normal=>turn*normal));
            indices.AddRange(order.Select(index=>first+index));
        }
        using var arrays=new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex]=points.ToArray();
        arrays[(int)Mesh.ArrayType.Normal]=facing.ToArray();
        arrays[(int)Mesh.ArrayType.Index]=indices.ToArray();
        var wall=new ArrayMesh();
        wall.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles,arrays);
        return wall;
    }

    // The vertex streams of one triangle surface, open for added vertices.
    private sealed class SurfaceStreams
    {
        public readonly List<Vector3> Vertices;
        public readonly int[] Indices;
        private readonly List<Vector3>? _normals;
        private readonly List<float>? _tangents;
        private readonly List<Color>? _colors;
        private readonly List<Vector2>? _uv,_uv2;

        public SurfaceStreams(Godot.Collections.Array arrays)
        {
            bool Has(Mesh.ArrayType type)=>arrays[(int)type].VariantType!=Variant.Type.Nil;
            foreach(var type in new[]{Mesh.ArrayType.Custom0,Mesh.ArrayType.Custom1,Mesh.ArrayType.Custom2,
                Mesh.ArrayType.Custom3,Mesh.ArrayType.Bones,Mesh.ArrayType.Weights})
                if(Has(type))throw new InvalidOperationException("Cannot add vertices to a surface with "+type);
            Vertices=arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array().ToList();
            Indices=Has(Mesh.ArrayType.Index)?arrays[(int)Mesh.ArrayType.Index].AsInt32Array():Enumerable.Range(0,Vertices.Count).ToArray();
            if(Has(Mesh.ArrayType.Normal))_normals=arrays[(int)Mesh.ArrayType.Normal].AsVector3Array().ToList();
            if(Has(Mesh.ArrayType.Tangent))_tangents=arrays[(int)Mesh.ArrayType.Tangent].AsFloat32Array().ToList();
            if(Has(Mesh.ArrayType.Color))_colors=arrays[(int)Mesh.ArrayType.Color].AsColorArray().ToList();
            if(Has(Mesh.ArrayType.TexUV))_uv=arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array().ToList();
            if(Has(Mesh.ArrayType.TexUV2))_uv2=arrays[(int)Mesh.ArrayType.TexUV2].AsVector2Array().ToList();
        }

        // Adds a vertex that blends three others by their weights, facing its own way if a normal is given.
        public int Add(int a,int b,int c,Vector3 weight,Vector3 position,Vector3? normal=null)
        {
            Vertices.Add(position);
            _normals?.Add(normal??(_normals[a]*weight.X+_normals[b]*weight.Y+_normals[c]*weight.Z).Normalized());
            if(_tangents!=null)
            {
                Vector3 Tangent(int i)=>new(_tangents[i*4],_tangents[i*4+1],_tangents[i*4+2]);
                var tangent=(Tangent(a)*weight.X+Tangent(b)*weight.Y+Tangent(c)*weight.Z).Normalized();
                _tangents.AddRange(new[]{tangent.X,tangent.Y,tangent.Z,_tangents[a*4+3]});
            }
            _colors?.Add(_colors[a]*weight.X+_colors[b]*weight.Y+_colors[c]*weight.Z);
            _uv?.Add(_uv[a]*weight.X+_uv[b]*weight.Y+_uv[c]*weight.Z);
            _uv2?.Add(_uv2[a]*weight.X+_uv2[b]*weight.Y+_uv2[c]*weight.Z);
            return Vertices.Count-1;
        }

        public void Store(Godot.Collections.Array arrays,int[] indices)
        {
            arrays[(int)Mesh.ArrayType.Vertex]=Vertices.ToArray();
            arrays[(int)Mesh.ArrayType.Index]=indices;
            if(_normals!=null)arrays[(int)Mesh.ArrayType.Normal]=_normals.ToArray();
            if(_tangents!=null)arrays[(int)Mesh.ArrayType.Tangent]=_tangents.ToArray();
            if(_colors!=null)arrays[(int)Mesh.ArrayType.Color]=_colors.ToArray();
            if(_uv!=null)arrays[(int)Mesh.ArrayType.TexUV]=_uv.ToArray();
            if(_uv2!=null)arrays[(int)Mesh.ArrayType.TexUV2]=_uv2.ToArray();
        }
    }

    // Rebuilds a triangle mesh with the indices an edit returns. Null when the edit keeps every surface.
    private static ArrayMesh? EditSurfaces(Mesh mesh,Func<SurfaceStreams,int[]?> edit,bool copyMaterials=true)
    {
        var surfaces=Enumerable.Range(0,mesh.GetSurfaceCount()).Select(i=>mesh.SurfaceGetArrays(i)).ToArray();
        try
        {
            bool changed=false;
            foreach(var arrays in surfaces)
            {
                var streams=new SurfaceStreams(arrays);
                var indices=edit(streams);
                if(indices==null)continue;
                streams.Store(arrays,indices);
                changed=true;
            }
            if(!changed)return null;
            var result=new ArrayMesh();
            for(int i=0;i<surfaces.Length;i++)
            {
                // A cut can take every face of a surface, which cannot be added empty.
                var faces=surfaces[i][(int)Mesh.ArrayType.Index];
                if(faces.VariantType!=Variant.Type.Nil && faces.AsInt32Array().Length==0)continue;
                result.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles,surfaces[i]);
                if(!copyMaterials)continue;
                // Passed on without a C# wrapper: a released building chunk disposes the wrapper of a material that
                // its cached scene still holds, and asking Godot for that wrapper again logs an error.
                using var material=mesh.Call(Mesh.MethodName.SurfaceGetMaterial,i);
                result.Call(ArrayMesh.MethodName.SurfaceSetMaterial,result.GetSurfaceCount()-1,material);
            }
            return result;
        }
        finally {foreach(var arrays in surfaces)arrays.Dispose();}
    }

    // The parts of a convex polygon left and right of the line from p to q.
    private static (List<Vector2> Left,List<Vector2> Right) SplitConvex(List<Vector2> polygon,Vector2 p,Vector2 q)
    {
        var left=new List<Vector2>();var right=new List<Vector2>();
        var along=(q-p).Normalized();
        for(int i=0;i<polygon.Count;i++)
        {
            var a=polygon[i];var b=polygon[(i+1)%polygon.Count];
            float da=along.Cross(a-p),db=along.Cross(b-p);
            if(da>=0)left.Add(a);
            if(da<=0)right.Add(a);
            if(da>0 && db<0 || da<0 && db>0)
            {
                var cut=a.Lerp(b,da/(da-db));
                left.Add(cut);right.Add(cut);
            }
        }
        return (left,right);
    }

    // The drawn district cells under a mesh, as few rectangles: equal runs of neighbouring rows are one.
    private IEnumerable<Vector2[]> DistrictGroundOutlines(Aabb area)
    {
        var grid=_districtGround!;
        var first=grid.Cell(new(area.Position.X,area.Position.Z));var last=grid.Cell(new(area.End.X,area.End.Z));
        var rows=new Dictionary<(int From,int To),List<(int Top,int End)>>();
        for(int z=Math.Max(0,first.Y);z<=last.Y;z++)
        for(int x=Math.Max(0,first.X);x<=last.X;x++)
        {
            if(!grid.Covers(x,z))continue;
            int from=x;
            while(x<last.X && grid.Covers(x+1,z))x++;
            if(!rows.TryGetValue((from,x+1),out var spans))rows[(from,x+1)]=spans=new();
            if(spans.Count>0 && spans[^1].End==z)spans[^1]=(spans[^1].Top,z+1);
            else spans.Add((z,z+1));
        }
        return rows.SelectMany(row=>row.Value.Select(span=>
        {
            var low=grid.Origin+new Vector2(row.Key.From,span.Top)*grid.Step;
            var high=grid.Origin+new Vector2(row.Key.To,span.End)*grid.Step;
            return new[]{low,new Vector2(high.X,low.Y),high,new Vector2(low.X,high.Y)};
        }));
    }

    // The harbour mesh includes narrow slivers between almost coincident corners. When a ramp
    // cuts through one of them the two long faces must start at exactly the same vertex.
    private static void WeldHarbourGround(List<Vector3> vertices)
    {
        const float weld=.006f;
        var flat=Enumerable.Range(0,vertices.Count).Where(i=>vertices[i].Y==0).OrderBy(i=>vertices[i].X).ToArray();
        for(int i=0;i<flat.Length;i++)
        {
            var p=vertices[flat[i]];
            for(int j=i-1;j>=0;j--)
            {
                var q=vertices[flat[j]];
                if(p.X-q.X>weld)break;
                if(p.DistanceSquaredTo(q)>weld*weld)continue;
                vertices[flat[i]]=q;
                break;
            }
        }
    }

    // Replaces the faces of a ground mesh for which a function returns other triangles, in plan from the first corner of the face.
    private static void ReplaceFaces(MeshInstance3D node,Func<Vector3[],IEnumerable<Vector2[]>?> replace)
    {
        var added=new List<Vector3>();
        var mesh=EditSurfaces(node.Mesh,surface=>
        {
            if(node.Name=="HarbourGround")WeldHarbourGround(surface.Vertices);
            var indices=new List<int>(surface.Indices.Length);
            bool changed=false;
            for(int i=0;i<surface.Indices.Length;i+=3)
            {
                int ia=surface.Indices[i],ib=surface.Indices[i+1],ic=surface.Indices[i+2];
                Vector3 a=surface.Vertices[ia],b=surface.Vertices[ib],c=surface.Vertices[ic];
                if(a==b || b==c || c==a){changed=true;continue;}
                var triangles=replace(new[]{a,b,c});
                if(triangles==null)
                {
                    indices.Add(ia);indices.Add(ib);indices.Add(ic);
                    continue;
                }
                changed=true;
                Vector2 ab=new(b.X-a.X,b.Z-a.Z),ac=new(c.X-a.X,c.Z-a.Z);
                float twice=ab.Cross(ac);
                int Corner(Vector2 p)
                {
                    if(p.Length()<.001f)return ia;
                    if(p.DistanceTo(ab)<.001f)return ib;
                    if(p.DistanceTo(ac)<.001f)return ic;
                    float u=p.Cross(ac)/twice,v=ab.Cross(p)/twice;
                    var weight=new Vector3(1-u-v,u,v);
                    var at=new Vector3(a.X+p.X,a.Y*weight.X+b.Y*u+c.Y*v,a.Z+p.Y);
                    // Two faces round their common corners differently.
                    int known=added.FindIndex(other=>other.DistanceTo(at)<.005f);
                    if(known>=0)at=added[known];else added.Add(at);
                    return surface.Add(ia,ib,ic,weight,at);
                }
                foreach(var triangle in triangles)
                {
                    bool turned=(triangle[1]-triangle[0]).Cross(triangle[2]-triangle[0])>0!=twice>0;
                    // Jolt measures a ray from the last corner. On faces up to 3 km long that is only exact near this corner,
                    // so it is the one opposite the longest edge. From the far end a ray meets ground beyond the short edge.
                    int last=Enumerable.Range(0,3).MaxBy(k=>triangle[(k+1)%3].DistanceSquaredTo(triangle[(k+2)%3]));
                    foreach(int k in turned?new[]{2,1,0}:new[]{1,2,0})indices.Add(Corner(triangle[(last+k)%3]));
                }
            }
            return changed?indices.ToArray():null;
        });
        if(mesh!=null)node.Mesh=mesh;
    }

    // Triangles that fill the area between rings and have no corners besides theirs.
    private static IEnumerable<Vector2[]> FillRings(Vector2[][] rings)
    {
        // Rings that touch share the corner there.
        var at=new List<Vector2>();
        int Corner(Vector2 p)
        {
            int known=at.FindIndex(other=>other.DistanceTo(p)<.001f);
            if(known<0){known=at.Count;at.Add(p);}
            return known;
        }
        var lines=new List<(int A,int B)>();
        foreach(var ring in rings)
        for(int i=0;i<ring.Length;i++)
        {
            int a=Corner(ring[i]),b=Corner(ring[(i+1)%ring.Length]);
            if(a!=b && !lines.Contains((a,b)) && !lines.Contains((b,a)))lines.Add((a,b));
        }
        bool Inside(Vector2 p)=>rings.Count(ring=>InsideRing(ring,p))%2==1;
        double Side(int a,int b,int p)=>((double)at[b].X-at[a].X)*((double)at[p].Y-at[a].Y)-((double)at[b].Y-at[a].Y)*((double)at[p].X-at[a].X);
        bool Cross(int a,int b,int c,int d)=>a!=c && a!=d && b!=c && b!=d && Side(a,b,c)>0!=Side(a,b,d)>0 && Side(c,d,a)>0!=Side(c,d,b)>0;
        bool Touches(int a,int b,int p)=>p!=a && p!=b && Geometry2D.GetClosestPointToSegment(at[p],at[a],at[b]).DistanceTo(at[p])<.001f;
        bool Within(int a,int b,int c,int p)
        {
            double ab=Side(a,b,p),bc=Side(b,c,p),ca=Side(c,a,p);
            return ab>=0 && bc>=0 && ca>=0 || ab<=0 && bc<=0 && ca<=0;
        }
        var corners=Enumerable.Range(0,at.Count).ToArray();
        // The shortest lines that cross no other one leave only triangles.
        foreach(var (a,b) in corners.SelectMany(a=>corners.Skip(a+1).Select(b=>(a,b))).OrderBy(line=>at[line.a].DistanceSquaredTo(at[line.b])).ToArray())
            if(Inside((at[a]+at[b])/2) && !lines.Contains((a,b)) && !lines.Contains((b,a)) &&
                !corners.Any(p=>Touches(a,b,p)) && !lines.Any(line=>Cross(a,b,line.A,line.B)))lines.Add((a,b));
        var next=lines.Select(line=>(Low:Math.Min(line.A,line.B),High:Math.Max(line.A,line.B))).ToLookup(line=>line.Low,line=>line.High);
        foreach(int a in corners)foreach(int b in next[a])foreach(int c in next[b].Intersect(next[a]))
            if(Inside((at[a]+at[b]+at[c])/3) && !corners.Any(p=>p!=a && p!=b && p!=c && Within(a,b,c,p)))yield return new[]{at[a],at[b],at[c]};
    }

    // Opens the flat ground where a district road runs below it. The faces there are up to 3 km long, and an edge that
    // the next face does not share can throw a bus, so new corners lie only on the outlines.
    private void OpenGround(MeshInstance3D ground)
    {
        static Rect2 Bounds(Vector2[] ring)=>ring.Aggregate(new Rect2(ring[0],Vector2.Zero),(box,p)=>box.Expand(p));
        var linings=new List<(Vector2[] Outline,Rect2 Bounds,float Low,float High)>();
        foreach(var (index,lining) in _districtBores)
        for(int i=lining.First;i<lining.Last;i++)
        {
            var from=HarbourRoads[index].Points[i];var to=HarbourRoads[index].Points[i+1];
            Vector2 a=new(from.X,from.Z),b=new(to.X,to.Z);
            var side=(b-a).Normalized().Orthogonal()*(HarbourRoads[index].Width/2+.12f);
            var outline=new[]{a-side,b-side,b+side,a+side};
            linings.Add((outline,Bounds(outline),Mathf.Min(from.Y,to.Y)-.1f,Mathf.Max(from.Y,to.Y)+ShaTinTrimHeight));
        }
        ReplaceFaces(ground,face=>
        {
            var plan=face.Select(p=>new Vector2(p.X,p.Z)).ToArray();
            var bounds=Bounds(plan);
            float bottom=face.Min(p=>p.Y),top=face.Max(p=>p.Y);
            // The old ground has foothills far below the district's. A bore passes through some, which nobody sees.
            if(top>.05f)
                return linings.Any(l=>l.Bounds.Intersects(bounds) && top>l.Low && bottom<l.High && Geometry2D.IntersectPolygons(plan,l.Outline).Count>0)
                    ?Array.Empty<Vector2[]>():null;
            var openings=_districtOpenings.Where(rings=>Bounds(rings[0]).Intersects(bounds) && Geometry2D.IntersectPolygons(plan,rings[0]).Count>0).ToArray();
            if(openings.Length==0)return null;
            // Clip from the first corner of the face to keep float precision.
            Vector2[] Near(Vector2[] ring)=>ring.Select(p=>p-plan[0]).ToArray();
            var kept=new[]{Near(plan)};
            foreach(var opening in openings)kept=kept.SelectMany(ring=>Geometry2D.ClipPolygons(ring,Near(opening[0]))).ToArray();
            var islands=openings.SelectMany(opening=>opening.Skip(1)).SelectMany(island=>Geometry2D.IntersectPolygons(Near(plan),Near(island)));
            return FillRings(kept.Concat(islands).ToArray());
        });
    }

    // Removes the backdrop under the drawn district cells. It is only scenery, so its edges need not match.
    private void CutBackdrop(MeshInstance3D backdrop)
    {
        var cells=DistrictGroundOutlines(backdrop.GetAabb()).ToArray();
        ReplaceFaces(backdrop,face=>
        {
            var origin=new Vector2(face[0].X,face[0].Z);
            var plan=face.Select(p=>new Vector2(p.X,p.Z)-origin).ToList();
            var bounds=new Rect2(origin,Vector2.Zero).Expand(origin+plan[1]).Expand(origin+plan[2]);
            if(PlanArea(plan)<0)plan.Reverse();
            var pieces=new List<List<Vector2>> {plan};
            foreach(var cell in cells)
            {
                if(cell[2].X<=bounds.Position.X || cell[0].X>=bounds.End.X ||
                   cell[2].Y<=bounds.Position.Y || cell[0].Y>=bounds.End.Y)continue;
                var next=new List<List<Vector2>>();
                foreach(var piece in pieces)
                {
                    var inside=piece;
                    var outside=new List<List<Vector2>>();
                    for(int edge=0;edge<4 && inside.Count>=3;edge++)
                    {
                        var (left,right)=SplitConvex(inside,cell[edge]-origin,cell[(edge+1)%4]-origin);
                        if(PlanArea(right)>1e-4f)outside.Add(right);
                        inside=left;
                    }
                    if(PlanArea(inside)<1e-4f)next.Add(piece);else next.AddRange(outside);
                }
                pieces=next;
            }
            return pieces.Count==1 && pieces[0]==plan?null:
                pieces.SelectMany(piece=>Enumerable.Range(1,piece.Count-2).Select(k=>new[]{piece[0],piece[k],piece[k+1]}));
        });
    }

    private async System.Threading.Tasks.Task CheckCityJoin()
    {
        static void Check(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
        await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
        var space=GetWorld3D().DirectSpaceState;
        string? Support(Vector3 from,Vector3 to)
        {
            using var ray=PhysicsRayQueryParameters3D.Create(from,to,1);
            using var hit=space.IntersectRay(ray);
            return hit.Count==0?null:(hit["collider"].AsGodotObject() as Node)!.GetParent().Name.ToString();
        }

        // Two holes that meet at a corner, in both directions.
        foreach(int turn in new[]{1,-1})
        {
            Vector2[] Box(float x,float y,float size)
            {
                var box=new Vector2[]{new(x,y),new(x+size,y),new(x+size,y+size),new(x,y+size)};
                return turn>0?box:box.Reverse().ToArray();
            }
            float filled=FillRings(new[]{Box(0,0,10),Box(2,2,3),Box(5,5,3)}).Sum(t=>Mathf.Abs((t[1]-t[0]).Cross(t[2]-t[0]))/2);
            Check(Mathf.Abs(filled-82)<.01f,$"Ground around two touching holes covers {filled:0.00} m2, not 82");
        }

        // The openings, against the uncut ground of the shipped model.
        Check(_districtOpenings.Count>0,"District ground openings are missing");
        var rings=_districtOpenings.SelectMany(opening=>opening).ToArray();
        float Rim(Vector2 p)=>rings.Min(o=>Enumerable.Range(0,o.Length)
            .Min(i=>Geometry2D.GetClosestPointToSegment(p,o[i],o[(i+1)%o.Length]).DistanceTo(p)));
        // Openings of two packages overlap where a sunk road runs from one into the other.
        bool Open(Vector2 p)=>_districtOpenings.Any(opening=>opening.Count(ring=>InsideRing(ring,p))%2==1);
        var samples=new List<Vector2>();
        var zones=new List<Rect2>();
        foreach(var opening in _districtOpenings)
        {
            var bounds=opening[0].Aggregate(new Rect2(opening[0][0],Vector2.Zero),(box,p)=>box.Expand(p));
            zones.Add(bounds.Grow(4));
            // Rambler Channel opens 2 by 4 km at once.
            float step=Mathf.Max(3.1f,bounds.Size.Length()/300);
            for(float x=bounds.Position.X-3;x<bounds.End.X+3;x+=step)
                for(float z=bounds.Position.Y-3;z<bounds.End.Y+3;z+=step)samples.Add(new(x,z));
            foreach(var ring in opening)
                for(int i=0;i<ring.Length;i++)
                {
                    var a=ring[i];var b=ring[(i+1)%ring.Length];
                    var side=(b-a).Orthogonal().Normalized()*.05f;
                    int steps=Math.Max(1,Mathf.CeilToInt(a.DistanceTo(b)));
                    for(int k=0;k<steps;k++)
                    {
                        var at=a.Lerp(b,(k+.5f)/steps);
                        samples.Add(at+side);samples.Add(at-side);
                    }
                }
        }
        samples.RemoveAll(p=>Rim(p)<.04f);
        // The edges of the flat ground that no other face shares.
        static HashSet<(Vector3 From,Vector3 To)> LooseEdges(Vector3[] faces)
        {
            var loose=new HashSet<(Vector3 From,Vector3 To)>();
            for(int i=0;i<faces.Length;i++)
            {
                var from=faces[i];var to=faces[i/3*3+(i+1)%3];
                if(from.Y<=.05f && to.Y<=.05f && !loose.Remove((to,from)))loose.Add((from,to));
            }
            return loose;
        }
        static Vector2 Plan(Vector3 p)=>new(p.X,p.Z);
        using var scene=GD.Load<PackedScene>("res://Assets/Models/cross-harbour.glb");
        var uncut=scene.Instantiate<Node3D>();
        int cutSamples=0,openSamples=0,rimEdges=0;
        try
        {
            var before=new List<Vector2[]>();var after=new List<Vector2[]>();
            foreach(string name in new[]{"HarbourGround","KowloonAreaGround"})
            {
                Vector3[] Faces(Node root)=>((MeshInstance3D)root.FindChild(name,true,false)).Mesh.GetFaces();
                var original=Faces(uncut);var current=Faces(_harbour);
                foreach(var (faces,into) in new[]{(original,before),(current,after)})
                    for(int i=0;i<faces.Length;i+=3)
                    {
                        var triangle=new[]{Plan(faces[i]),Plan(faces[i+1]),Plan(faces[i+2])};
                        var bounds=new Rect2(triangle[0],Vector2.Zero).Expand(triangle[1]).Expand(triangle[2]);
                        if(zones.Any(zone=>zone.Intersects(bounds)))into.Add(triangle);
                    }
                // An edge that its neighbour does not share can show as a crack, so a cut leaves such edges only along the openings.
                var old=LooseEdges(original);
                foreach(var edge in LooseEdges(current).Where(edge=>!old.Contains(edge)))
                {
                    Vector2 from=Plan(edge.From),to=Plan(edge.To);
                    bool On((Vector3 From,Vector3 To) line,Vector2 p)=>Geometry2D.GetClosestPointToSegment(p,Plan(line.From),Plan(line.To)).DistanceTo(p)<.01f;
                    Check(Rim(from)<.01f && Rim(to)<.01f && Rim((from+to)/2)<.01f || old.Any(line=>On(line,from) && On(line,to)),
                        $"{name} has an edge without a neighbour from {from} to {to}");
                    rimEdges++;
                }
            }
            foreach(var p in samples)
            {
                // A sample on a shared edge belongs to both faces or neither.
                bool OnEdge(Vector2[] t)=>Enumerable.Range(0,3).Any(i=>Geometry2D.GetClosestPointToSegment(p,t[i],t[(i+1)%3]).DistanceSquaredTo(p)<4e-6f);
                if(before.Concat(after).Any(OnEdge))continue;
                // Millimetre-wide triangles in the original harbour mesh lose precision when
                // Godot takes cross products against points several kilometres away.
                int Count(List<Vector2[]> faces)=>faces.Count(t=>
                    new Rect2(t[0],Vector2.Zero).Expand(t[1]).Expand(t[2]).HasPoint(p) &&
                    Geometry2D.PointIsInsideTriangle(p,t[0],t[1],t[2]));
                int expected=Open(p)?0:Count(before),found=Count(after);
                Check(found==expected,$"Ground opening leaves {found} faces instead of {expected} at {p}");
                if(!Open(p)){openSamples++;continue;}
                cutSamples++;
                var below=Support(new(p.X,.3f,p.Y),new(p.X,-.12f,p.Y));
                Check(below is not ("HarbourGround" or "KowloonAreaGround"),$"Ground collision remains over the opening at {p}");
            }
        }
        finally {uncut.Free();}

        // The wall: none with district ground beyond, one along every other stretch.
        var wall=((MeshInstance3D)_harbour.FindChild("KowloonBoundary",true,false)).Mesh.GetFaces();
        var cells=new Dictionary<Vector2I,List<int>>();
        static Vector2I Cell(Vector2 p)=>new(Mathf.FloorToInt(p.X/16),Mathf.FloorToInt(p.Y/16));
        for(int i=0;i<wall.Length;i+=3)
        {
            Vector2 a=new(wall[i].X,wall[i].Z),b=new(wall[i+1].X,wall[i+1].Z),c=new(wall[i+2].X,wall[i+2].Z);
            Vector2I first=Cell(a.Min(b).Min(c)-Vector2.One),last=Cell(a.Max(b).Max(c)+Vector2.One);
            for(int z=first.Y;z<=last.Y;z++)for(int x=first.X;x<=last.X;x++)
            {
                if(!cells.TryGetValue(new(x,z),out var faces))cells[new(x,z)]=faces=new();
                faces.Add(i);
            }
        }
        bool WallAt(Vector2 p,float reach)=>cells.TryGetValue(Cell(p),out var faces) && faces.Any(i=>
            Enumerable.Range(0,3).Any(k=>Geometry2D.GetClosestPointToSegment(p,new(wall[i+k].X,wall[i+k].Z),
                new(wall[i+(k+1)%3].X,wall[i+(k+1)%3].Z)).DistanceTo(p)<reach));
        IEnumerable<(Vector2 At,Vector2 Side)> Along(List<Vector2[]> lines)=>lines.SelectMany(line=>line.Zip(line.Skip(1)))
            .SelectMany(s=>Enumerable.Range(0,Math.Max(1,Mathf.CeilToInt(s.First.DistanceTo(s.Second)/8))).Select(k=>
                (s.First.Lerp(s.Second,(k+.5f)/Math.Max(1,Mathf.CeilToInt(s.First.DistanceTo(s.Second)/8))),(s.Second-s.First).Orthogonal().Normalized()*1.5f)));
        float Length(List<Vector2[]> lines)=>lines.Sum(line=>line.Zip(line.Skip(1)).Sum(s=>s.First.DistanceTo(s.Second)));
        bool NearKept(Vector2 p)=>_kowloonBoundary.Any(line=>Enumerable.Range(1,line.Length-1)
            .Any(i=>Geometry2D.GetClosestPointToSegment(p,line[i-1],line[i]).DistanceSquaredTo(p)<9));
        int openedProbes=0,keptProbes=0;
        foreach(var (at,side) in Along(_openedBoundary))
        {
            if(NearKept(at))continue;
            Check(!WallAt(at,.6f),$"Boundary wall still stands across district ground at {at}");
            foreach(var p in new[]{at+side,at-side})
                Check(Support(new(p.X,800,p.Y),new(p.X,-3,p.Y))!=null,$"Ground stops beside the former boundary at {p}");
            openedProbes++;
        }
        foreach(var (at,side) in Along(_kowloonBoundary))
        {
            Check(WallAt(at,.35f),$"Boundary wall is missing at {at}");
            keptProbes++;
        }
        Check(openedProbes>0 && keptProbes>0 && wall.Length==36*_kowloonBoundary.Sum(line=>line.Zip(line.Skip(1)).Count(s=>s.First.DistanceTo(s.Second)>=.001f)),
            "Boundary wall does not follow the retained lines");
        GD.Print($"ANTILA_CITY_JOIN_OK: {_districtOpenings.Count} ground openings ({rimEdges} edges, {cutSamples} open and {openSamples} solid probes); " +
            $"boundary wall {Length(_kowloonBoundary):0} m kept and {Length(_openedBoundary):0} m opened ({keptProbes}/{openedProbes} probes)");
    }
}
