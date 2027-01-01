using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class Main
{
    // The rest of Yau Tsim Mong, Kowloon City and Sham Shui Po Districts: streets in the flat city with the buildings
    // and parks that the older layouts left out. See docs/KOWLOON_DISTRICTS.md.
    private const string KowloonDistricts="kowloon-districts";
    // Those layouts were fitted before these streets existed. Where a street runs through a baked building, a passage
    // is cut for it, this far beyond its edge and high enough for the bus's chase camera: under anything lower the
    // camera rides over the ceiling, which then hides the bus. Retaining walls and underpasses, where the camera
    // already rides low, give up only the road's own headroom.
    private const float RoadHeadroom=5.2f,PassageMargin=1;
    private static readonly float PassageHeight=VehicleProfile.Bus.Chase.Y+1.4f;
    // Where the Kowloon package's roads start among the harbour roads, after those of the other districts.
    private int _kowloonDistrictRoadStart=-1;

    // A span of road as the room over it: inside where a point is behind all six planes.
    private readonly record struct Passage(Plane[] Planes,Rect2 Bounds,float Low,float Height)
    {
        public Plane Right=>Planes[0];
        public Plane Left=>Planes[1];
        // Height above the road's own slope, less the clearance.
        public Plane Top=>Planes[4];

        // Shrunk by the inset, so that faces built on its sides and ceiling are not cut away again.
        public static Passage Over(Vector3 from,Vector3 to,float height,float half,float back,float front,float inset=0)
        {
            var run=new Vector3(to.X-from.X,0,to.Z-from.Z);
            var along=run.Normalized();
            var side=along.Cross(Vector3.Up);
            var slope=new Vector3(0,1,0)-along*((to.Y-from.Y)/run.Length());
            float foot=slope.Dot(from);
            var planes=new[]
            {
                new Plane(side,side.Dot(from)+half-inset),new Plane(-side,-side.Dot(from)+half-inset),
                new Plane(-along,-along.Dot(from)+back-inset),new Plane(along,along.Dot(to)+front-inset),
                new Plane(slope,foot+height-inset),new Plane(-slope,-foot+1)
            };
            var low=new Vector2(Mathf.Min(from.X,to.X),Mathf.Min(from.Z,to.Z));
            var high=new Vector2(Mathf.Max(from.X,to.X),Mathf.Max(from.Z,to.Z));
            return new(planes,new Rect2(low,high-low).Grow(half+Mathf.Max(back,front)),Mathf.Min(from.Y,to.Y),height);
        }
    }

    private Passage[]? _passages,_passageFaces,_snugPassages;
    private Dictionary<Vector2I,List<int>> _passageCells=null!;

    // The older parks were furnished before these streets existed. Like their checks, this takes a street as 12 m wide at least.
    // A road overhead leaves the ground below it free.
    private Func<Vector2,bool> ClearOfKowloonStreets(float reach)=>_kowloonDistrictRoadStart<0?_=>true:ClearOfSpans(
        HarbourRoads.Skip(_kowloonDistrictRoadStart).SelectMany(road=>road.Points.Zip(road.Points.Skip(1),
            (from,to)=>(From:from,To:to,Width:Mathf.Max(12,road.Width))))
            .Where(span=>Mathf.Min(span.From.Y,span.To.Y)<4.4f && Mathf.Max(span.From.Y,span.To.Y)>-ShaTinTunnelHeight).ToArray(),reach);

    private (Vector3 From,Vector3 To,float Width)[]? _kowloonGroundSpans;
    private Func<Vector2,bool>? _clearOfKowloonCarriageways;

    // The new districts' carriageways that take up the ground: at street level, on a ramp or in an open cut.
    private (Vector3 From,Vector3 To,float Width)[] KowloonGroundSpans()=>_kowloonDistrictRoadStart<0?Array.Empty<(Vector3,Vector3,float)>():
        _kowloonGroundSpans??=HarbourRoads.Skip(_kowloonDistrictRoadStart).SelectMany(road=>road.Points.Zip(road.Points.Skip(1),
            (from,to)=>(From:from,To:to,road.Width))).Where(span=>Mathf.Min(span.From.Y,span.To.Y)<4.4f && (Mathf.Max(span.From.Y,span.To.Y)>-.25f ||
            OpenCutAt(new((span.From.X+span.To.X)/2,(span.From.Z+span.To.Z)/2)))).ToArray();

    private (Rect2 Bounds,Vector2[][] Rings)[]? _openCuts;

    // True where the flat city's ground is cut open for a sunk road.
    private bool OpenCutAt(Vector2 at)=>(_openCuts??=_districtOpenings.Select(rings=>
            (rings[0].Aggregate(new Rect2(rings[0][0],Vector2.Zero),(box,p)=>box.Expand(p)),rings)).ToArray())
        .Any(cut=>cut.Bounds.HasPoint(at) && Geometry2D.IsPointInPolygon(at,cut.Rings[0]) &&
            !cut.Rings.Skip(1).Any(island=>Geometry2D.IsPointInPolygon(at,island)));

    // The older scenery was laid out before these streets existed.
    private bool ClearOfKowloonCarriageways(Vector3 at)
        =>(_clearOfKowloonCarriageways??=ClearOfSpans(KowloonGroundSpans(),.8f))(new(at.X,at.Z));

    // A pedestrian fits below a low flyover where a tree crown would reach the road.
    private bool TreeReachesKowloonDeck(Vector3 at,float height)
    {
        if(_kowloonDistrictRoadStart<0)return false;
        var (spans,roads,cells)=EveryRoadSpan();
        var plan=new Vector2(at.X,at.Z);
        if(!cells.TryGetValue(ShaTinTerrainBin(plan,RoadBinSize),out var nearby))return false;
        foreach(int i in nearby)
        {
            if(roads[i].Index<_kowloonDistrictRoadStart)continue;
            var (from,to,width)=spans[i];
            var (level,distance)=OnSpan(from,to,plan);
            if(level>=at.Y && level<=at.Y+height && distance<=width/2+DeckShoulder)return true;
        }
        return false;
    }

    private Passage[] Passages()
    {
        if(_passages!=null)return _passages;
        var cut=new List<Passage>();var faces=new List<Passage>();var snug=new List<Passage>();
        var spans=new List<(Vector3 From,Vector3 To,float Width)>();
        if(_kowloonDistrictRoadStart>=0)
            for(int index=_kowloonDistrictRoadStart;index<HarbourRoads.Count;index++)
            {
                var road=HarbourRoads[index];var p=road.Points;
                float half=road.Width/2+PassageMargin;
                // What the road from point i to i+1 takes: the headroom of the road itself, and of the passage over it.
                (float Own,float Height) Room(int i)
                {
                    // A lined tunnel keeps its own roof, so the passage over it clears the whole concrete box.
                    bool lined=_districtBores.TryGetValue(index,out var bore) && bore.Lines(i);
                    float own=lined?ShaTinShellHeight+.1f:RoadHeadroom;
                    return (own,lined || Mathf.Min(p[i].Y,p[i+1].Y)<-1?own:PassageHeight);
                }
                // One passage for each straight run of points: one for every step would cut each wall many times over.
                for(int from=0,to;from<p.Count-1;from=to)
                {
                    var room=Room(from);
                    for(to=from+1;to<p.Count-1 && Room(to)==room && Straight(p,from,to+1);to++){}
                    Vector3 a=p[from],b=p[to];
                    if(new Vector2(b.X-a.X,b.Z-a.Z).Length()<.01f)continue;
                    // Run on past a bend, which would otherwise keep a wedge of wall on its outside.
                    float back=from>0?half/2:0,front=to<p.Count-1?half/2:0;
                    cut.Add(Passage.Over(a,b,room.Height,half,back,front));
                    faces.Add(Passage.Over(a,b,room.Height,half,back,front,.05f));
                    // An older retaining wall gives up only what the road itself needs.
                    float edge=road.Width/2;
                    snug.Add(Passage.Over(a,b,room.Own,edge,from>0?edge/2:0,to<p.Count-1?edge/2:0));
                    spans.Add((a,b,half*2+half));
                }
            }
        _passageCells=ShaTinTerrainIndex(spans,0);
        _passageFaces=faces.ToArray();
        _snugPassages=snug.ToArray();
        return _passages=cut.ToArray();
    }

    // A new street's passage through a low building opens its roof.
    private bool PassageOpens(Vector3 at)=>Passages().Any(passage=>passage.Planes.All(plane=>plane.DistanceTo(at)<=0));

    // Whether every point between two of a line lies within 15 cm of the straight run from one to the other.
    private static bool Straight(List<Vector3> points,int from,int to)
    {
        for(int i=from+1;i<to;i++)
            if(points[i].DistanceSquaredTo(Geometry3D.GetClosestPointToSegment(points[i],points[from],points[to]))>.15f*.15f)return false;
        return true;
    }

    // A corner of a piece of one mesh triangle, with its weights on that triangle's corners.
    private readonly record struct Corner(Vector3 At,Vector3 Weight)
    {
        public Corner Toward(Corner to,float t)=>new(At.Lerp(to.At,t),Weight.Lerp(to.Weight,t));
    }

    // The parts of a convex polygon in front of a plane and behind it.
    private static (List<Corner> Front,List<Corner> Behind) SplitByPlane(List<Corner> polygon,Plane plane)
    {
        var front=new List<Corner>();var behind=new List<Corner>();
        for(int i=0;i<polygon.Count;i++)
        {
            var a=polygon[i];var b=polygon[(i+1)%polygon.Count];
            float da=plane.DistanceTo(a.At),db=plane.DistanceTo(b.At);
            if(da>=0)front.Add(a);
            if(da<=0)behind.Add(a);
            if(da>0 && db<0 || da<0 && db>0)
            {
                var cut=a.Toward(b,da/(da-db));
                front.Add(cut);behind.Add(cut);
            }
        }
        return (front,behind);
    }

    private static float PolygonArea(List<Corner> polygon)
    {
        var sum=Vector3.Zero;
        for(int i=2;i<polygon.Count;i++)sum+=(polygon[i-1].At-polygon[0].At).Cross(polygon[i].At-polygon[0].At);
        return sum.Length()/2;
    }

    // Cuts the passage out of every piece. False where none of them reaches into it.
    private static bool CutPassage(ref List<List<Corner>> pieces,Passage passage)
    {
        bool cut=false;
        var kept=new List<List<Corner>>(pieces.Count);
        foreach(var piece in pieces)
        {
            if(passage.Planes.Any(plane=>piece.All(c=>plane.DistanceTo(c.At)>=-.001f))){kept.Add(piece);continue;}
            var outside=new List<List<Corner>>();
            var inside=piece;
            foreach(var plane in passage.Planes)
            {
                var (front,behind)=SplitByPlane(inside,plane);
                if(front.Count>2 && PolygonArea(front)>1e-4f)outside.Add(front);
                inside=behind;
                if(inside.Count<3)break;
            }
            if(inside.Count<3 || PolygonArea(inside)<1e-4f){kept.Add(piece);continue;}
            kept.AddRange(outside);cut=true;
        }
        pieces=kept;
        return cut;
    }

    private void CheckKowloonDistricts()
    {
        CheckDistrictSize(KowloonDistricts,1437,718);
        CheckDistrictRoads(KowloonDistricts,
            new[]{(Ends(HarbourRoads.Take(RetainedHarbourRoadCount).Select(road=>road.Points)),594),
                (DistrictEnds("hong-kong-island"),17)},171694,flatCity:true);
        GD.Print("ANTILA_KOWLOON_DISTRICTS_STREETS_OK: joins, support, grade, headroom at crossings and passages through buildings");
        CheckBareDeckEdges();
        CheckStreetsOverOpenings();
    }

    // A deck edge without a parapet gets no cap: Jordan Road's flyover is laid down on the city here, and a road
    // merges across the edge of Tsing Sha Highway and another at Hoi Po Road.
    private void CheckBareDeckEdges()
    {
        using var material=new StandardMaterial3D();
        foreach(var (id,span,side) in new[]{("TD_106811",8,-1),("TD_106811",8,1),("TD_260699",5,1),("TD_106820",21,1)})
        {
            var strip=_districtStrips.Single(s=>s.Id==id);
            var points=HarbourRoads[strip.Index].Points;
            var edge=(points[span-1]+strip.Right[span-1]*DistrictEdge(strip,span-1,side)+
                points[span]+strip.Right[span]*DistrictEdge(strip,span,side))/2;
            var verges=BuildDistrictVerges(new[]{new DistrictPiece(strip,span-1,span,false)},material,material);
            bool capped=verges.GetNodeOrNull<MeshInstance3D>("Parapets")?.Mesh.GetFaces()
                .Any(v=>v.Y>edge.Y+.5f && new Vector2(v.X-edge.X,v.Z-edge.Z).Length()<3)==true;
            verges.Free();
            if(capped)throw new Exception($"A parapet cap floats over the bare edge of {id} at {edge}");
        }
    }

    // Over an underpass, each lane of an older street must keep a floor: the ground, a lid or a road just below.
    private void CheckStreetsOverOpenings()
    {
        using var survey=new RoadSurvey(this);
        var space=GetWorld3D().DirectSpaceState;
        bool Open(Vector2 at)=>OpenCutAt(at) || _districtLids.Any(lid=>Geometry2D.IsPointInPolygon(at,lid));
        var streets=HarbourRoads.Take(RetainedHarbourRoadCount).Where(road=>!road.Tunnel && !road.Elevated).Select(road=>(road.Name,road.Points,road.Width))
            .Concat(Map.SideRoads.Select(road=>(road.Name,road.Points,Width:12f)));
        var holes=new List<string>();int probes=0;
        foreach(var (name,points,width) in streets)
            for(int i=1;i<points.Count;i++)
            {
                Vector3 a=points[i-1],b=points[i];
                if(Mathf.Abs(a.Y)>.05f || Mathf.Abs(b.Y)>.05f)continue;
                var side=(b-a).Cross(Vector3.Up).Normalized();
                int steps=Mathf.Max(1,Mathf.CeilToInt(a.DistanceTo(b)/2));
                for(int step=0;step<steps;step++)
                foreach(float lane in new[]{-1f,0,1})
                {
                    var at=a.Lerp(b,(step+.5f)/steps)+side*lane*width/4;
                    if(!Open(new(at.X,at.Z)))continue;
                    probes++;
                    using var ray=PhysicsRayQueryParameters3D.Create(at+Vector3.Up*.5f,at+Vector3.Down*.35f,1);
                    using var hit=space.IntersectRay(ray);
                    if(hit.Count==0)holes.Add($"{name} at {at}");
                }
            }
        if(holes.Count>0)
            throw new Exception($"Older streets over district openings: {holes.Count} of {probes} probes without a floor, {string.Join("; ",holes.Take(8))}");
        GD.Print($"ANTILA_KOWLOON_DISTRICTS_OPENINGS_OK: {probes} probes of older streets over underpasses have a floor");
    }

    // The soffit of a passage under a roof, and its two side walls, from the part of that roof over it.
    private static IEnumerable<(List<Corner> Polygon,Vector3 Normal)> PassageFaces(Corner[] roof,Passage passage)
    {
        var over=roof.ToList();
        foreach(var plane in passage.Planes.Take(4))
        {
            over=SplitByPlane(over,plane).Behind;
            if(over.Count<3)yield break;
        }
        if(PolygonArea(over)<.01f)yield break;
        float Ceiling(Vector3 at)=>at.Y-passage.Top.DistanceTo(at)/passage.Top.Normal.Y;
        Corner Level(Corner c,float y)=>new(new(c.At.X,y,c.At.Z),c.Weight);
        if(over.All(c=>c.At.Y>Ceiling(c.At)+.05f))
        {
            var soffit=over.Select(c=>Level(c,Ceiling(c.At))).Reverse().ToList();
            yield return (soffit,Vector3.Down);
        }
        foreach(var side in new[]{passage.Right,passage.Left})
        for(int i=0;i<over.Count;i++)
        {
            var a=over[i];var b=over[(i+1)%over.Count];
            if(Mathf.Abs(side.DistanceTo(a.At))>.01f || Mathf.Abs(side.DistanceTo(b.At))>.01f)continue;
            float floorA=Ceiling(a.At)-passage.Height,floorB=Ceiling(b.At)-passage.Height;
            float topA=Mathf.Min(a.At.Y,Ceiling(a.At)),topB=Mathf.Min(b.At.Y,Ceiling(b.At));
            if(topA<floorA+.5f && topB<floorB+.5f)continue;
            var wall=new List<Corner>{Level(a,topA),Level(b,topB),Level(b,floorB-.2f),Level(a,floorA-.2f)};
            // Front faces run clockwise, and these look into the passage.
            if((wall[2].At-wall[0].At).Cross(wall[1].At-wall[0].At).Dot(-side.Normal)<0)wall.Reverse();
            yield return (wall,-side.Normal);
        }
    }

    // Applies the passages to one building or wall mesh: visible, proxy or collision.
    // Only the roads that reach lower than below cut it. Those cuts are into older retaining walls, which give up only
    // what the road itself needs, so that no gap opens beside a wall that the road merely passes, and get no new faces.
    private void CutBuildingPassages(MeshInstance3D node,float below=float.MaxValue)
    {
        bool wall=below<float.MaxValue;
        var passages=Passages();
        if(wall)passages=_snugPassages!;
        if(passages.Length==0 || node.Mesh==null)return;
        var placement=node.GlobalTransform;var local=placement.AffineInverse();
        var box=placement*node.Mesh.GetAabb();
        var near=new HashSet<int>();
        var first=ShaTinTerrainBin(new(box.Position.X,box.Position.Z));var last=ShaTinTerrainBin(new(box.End.X,box.End.Z));
        for(int z=first.Y;z<=last.Y;z++)for(int x=first.X;x<=last.X;x++)
            if(_passageCells.TryGetValue(new(x,z),out var cell))near.UnionWith(cell);
        var plan=new Rect2(box.Position.X,box.Position.Z,box.Size.X,box.Size.Z);
        // A tunnel under a retaining wall meets only its foot, with the concrete above its lining, and leaves it whole.
        near.RemoveWhere(k=>passages[k].Low>=below || wall && passages[k].Low+passages[k].Height<box.Position.Y+.5f || !passages[k].Bounds.Intersects(plan,true));
        if(near.Count==0)return;
        var original=node.Mesh;
        var reached=new List<int>(); // the passages in reach of one triangle, reused from each to the next
        var cutMesh=EditSurfaces(original,surface=>
        {
            var indices=new List<int>(surface.Indices.Length);
            bool changed=false;
            for(int i=0;i<surface.Indices.Length;i+=3)
            {
                int s0=surface.Indices[i],s1=surface.Indices[i+1],s2=surface.Indices[i+2];
                Vector3 v0=placement*surface.Vertices[s0],v1=placement*surface.Vertices[s1],v2=placement*surface.Vertices[s2];
                var bounds=new Rect2(new(v0.X,v0.Z),Vector2.Zero).Expand(new(v1.X,v1.Z)).Expand(new(v2.X,v2.Z));
                reached.Clear();
                var from=ShaTinTerrainBin(bounds.Position);var to=ShaTinTerrainBin(bounds.End);
                for(int z=from.Y;z<=to.Y;z++)for(int x=from.X;x<=to.X;x++)
                    if(_passageCells.TryGetValue(new(x,z),out var cell))
                        foreach(int k in cell)
                            if(passages[k].Bounds.Intersects(bounds,true) && near.Contains(k) && !reached.Contains(k))reached.Add(k);
                // Most triangles stand clear of every new road, so they cost no more than this.
                if(reached.Count==0){indices.Add(s0);indices.Add(s1);indices.Add(s2);continue;}
                reached.Sort();
                var source=new[]{s0,s1,s2};
                Corner[] triangle={new(v0,Vector3.Right),new(v1,Vector3.Up),new(v2,Vector3.Back)};
                var pieces=new List<List<Corner>>{triangle.ToList()};
                bool cut=false;
                foreach(int k in reached)cut|=CutPassage(ref pieces,passages[k]);
                if(!cut){indices.AddRange(source);}
                void Emit(List<Corner> polygon,Vector3? normal)
                {
                    var corners=polygon.Select(c=>
                    {
                        if(normal==null)
                            for(int k=0;k<3;k++)
                                if(c.At.DistanceSquaredTo(triangle[k].At)<1e-6f)return source[k];
                        return surface.Add(source[0],source[1],source[2],c.Weight,local*c.At,
                            normal is { } n?(local.Basis*n).Normalized():null);
                    }).ToArray();
                    for(int k=2;k<corners.Length;k++)
                    {
                        indices.Add(corners[0]);indices.Add(corners[k-1]);indices.Add(corners[k]);
                    }
                    changed=true;
                }
                if(cut){changed=true;foreach(var piece in pieces)Emit(piece,null);}
                // A flat roof over the road closes the passage below it.
                var up=(triangle[2].At-triangle[0].At).Cross(triangle[1].At-triangle[0].At).Normalized();
                if(wall || up.Y<.9f)continue;
                foreach(int k in reached)
                    foreach(var (face,normal) in PassageFaces(triangle,passages[k]))
                    {
                        var parts=new List<List<Corner>>{face};
                        foreach(int other in reached)CutPassage(ref parts,_passageFaces![other]);
                        foreach(var part in parts)Emit(part,normal);
                    }
            }
            return changed?indices.ToArray():null;
        });
        if(cutMesh==null)return;
        node.Mesh=cutMesh;
        original.Dispose();
    }
}
