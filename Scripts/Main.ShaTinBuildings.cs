using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

public partial class Main
{
    private sealed record ShaTinBuildingSeat(int Id,Vector2 Center,float Height,Vector2[] Ring,Rect2 Bounds,float Bottom)
    {
        public float Base;

        public bool Contains(Vector2 point)
        {
            const float tolerance=.025f;
            if(!Bounds.Grow(tolerance).HasPoint(point))return false;
            if(Geometry2D.IsPointInPolygon(point,Ring))return true;
            for(int i=0;i<Ring.Length;i++)
                if(Geometry2D.GetClosestPointToSegment(point,Ring[i],Ring[(i+1)%Ring.Length]).DistanceSquaredTo(point)
                    <tolerance*tolerance)return true;
            return false;
        }
    }

    private readonly Dictionary<string,List<ShaTinBuildingSeat>> _shaTinBuildingSeatsByChunk=new(StringComparer.Ordinal);
    private readonly Dictionary<Vector2,ShaTinBuildingSeat> _shaTinBuildingSeatsByCenter=new();

    private void FitTatesCairnBuildingPads(Vector3[] vertices)
    {
        // Ease the coarse ridge-to-city blend beneath the steepest surveyed footprints.
        // Pad levels come from the unmodified game terrain at the building clusters.
        var centers=new[]{new Vector2(4392.50f,-6887.59f),new Vector2(4513.53f,-6887.64f),new Vector2(4873.95f,-6905.23f)};
        var levels=centers.Select(ShaTinGroundHeight).ToArray();
        const float core=28,radius=58;
        for(int i=0;i<centers.Length;i++)
        {
            var center=centers[i];
            var first=(center-Vector2.One*radius-_shaTinTerrainOrigin)/_shaTinTerrainStep;
            var last=(center+Vector2.One*radius-_shaTinTerrainOrigin)/_shaTinTerrainStep;
            for(int z=Mathf.Max(0,Mathf.FloorToInt(first.Y));z<=Mathf.Min(_shaTinTerrainRows-1,Mathf.CeilToInt(last.Y));z++)
            for(int x=Mathf.Max(0,Mathf.FloorToInt(first.X));x<=Mathf.Min(_shaTinTerrainColumns-1,Mathf.CeilToInt(last.X));x++)
            {
                int index=z*_shaTinTerrainColumns+x;
                var point=vertices[index];
                float distance=new Vector2(point.X,point.Z).DistanceTo(center);
                if(distance>=radius)continue;
                float weight=1-ShaTinFeather((distance-core)/(radius-core));
                _shaTinGround[index]=vertices[index].Y=Mathf.Lerp(point.Y,levels[i],weight);
            }
        }
    }

    private float ShaTinBuildingBase(Vector2 center)=>_shaTinBuildingSeatsByCenter.TryGetValue(center,out var seat)?seat.Base:0;

    private void RegisterShaTinBuildingSeat(int id,Vector2 center,float height,Vector2[] ring,Rect2 bounds)
    {
        // Outside the road cuts, each terrain face is planar. A clipped footprint's vertices locate its extrema.
        var first=(bounds.Position-_shaTinTerrainOrigin)/_shaTinTerrainStep;
        var last=(bounds.End-_shaTinTerrainOrigin)/_shaTinTerrainStep;
        float low=float.PositiveInfinity,high=float.NegativeInfinity;
        for(int z=Mathf.FloorToInt(first.Y);z<Mathf.CeilToInt(last.Y);z++)
        for(int x=Mathf.FloorToInt(first.X);x<Mathf.CeilToInt(last.X);x++)
        {
            var a=_shaTinTerrainOrigin+new Vector2(x,z)*_shaTinTerrainStep;
            var b=a+new Vector2(_shaTinTerrainStep,0);
            var c=a+new Vector2(0,_shaTinTerrainStep);
            var d=c+b-a;
            foreach(var triangle in new[]{new[]{a,b,c},new[]{b,d,c}})
                foreach(var intersection in Geometry2D.IntersectPolygons(ring,triangle))
                    foreach(var at in intersection)
                    {
                        float y=ShaTinGroundHeight(at);
                        low=Mathf.Min(low,y);high=Mathf.Max(high,y);
                    }
        }
        if(!float.IsFinite(low) || !float.IsFinite(high))
            throw new InvalidOperationException($"Tate's Cairn building {id} has no surveyed ground below its footprint");
        if(high<=.25f)return;
        var seat=new ShaTinBuildingSeat(id,center,height,ring,bounds,low-.15f){Base=high+.035f};
        var key=FormattableString.Invariant($"diamond-hill-buildings-District_{Mathf.FloorToInt(center.X/128)}_{Mathf.FloorToInt(center.Y/128)}");
        if(!_shaTinBuildingSeatsByChunk.TryGetValue(key,out var seats))_shaTinBuildingSeatsByChunk[key]=seats=new();
        seats.Add(seat);
        _shaTinBuildingSeatsByCenter.Add(center,seat);
    }

    private void BuildShaTinBuildingFoundations()
    {
        if(_shaTinBuildingSeatsByCenter.Count==0)return;
        var seats=_shaTinBuildingSeatsByCenter.Values;
        // These two surveyed parts share a wall and need the same base on both sides of the joint.
        var joined=seats.Where(seat=>seat.Id is 78764 or 82218).ToArray();
        if(joined.Length==2)joined[0].Base=joined[1].Base=Mathf.Max(joined[0].Base,joined[1].Base);

        using var surface=new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        foreach(var seat in seats)
        {
            var ring=seat.Ring;
            var cap=Geometry2D.TriangulatePolygon(ring);
            if(cap.Length==0)throw new InvalidOperationException($"Cannot build the surveyed foundation of building {seat.Id}");
            Vector3 Top(Vector2 p)=>new(p.X,seat.Base,p.Y);
            Vector3 Bottom(Vector2 p)=>new(p.X,seat.Bottom,p.Y);
            void Face(Vector3 a,Vector3 b,Vector3 c)
            {
                surface.AddVertex(a);surface.AddVertex(b);surface.AddVertex(c);
            }
            for(int i=0;i<cap.Length;i+=3)
            {
                var a=Top(ring[cap[i]]);var b=Top(ring[cap[i+1]]);var c=Top(ring[cap[i+2]]);
                if((b-a).Cross(c-a).Y>0)(b,c)=(c,b);
                Face(a,b,c);
            }
            bool clockwise=Geometry2D.IsPolygonClockwise(ring);
            for(int i=0;i<ring.Length;i++)
            {
                var a=ring[i];var b=ring[(i+1)%ring.Length];
                if(clockwise)(a,b)=(b,a);
                Face(Top(a),Bottom(a),Top(b));
                Face(Top(b),Bottom(a),Bottom(b));
            }
        }
        surface.GenerateNormals();
        var mesh=surface.Commit();
        var foundations=new MeshInstance3D {Name="TatesCairnFoundations",Mesh=mesh,
            MaterialOverride=new StandardMaterial3D {AlbedoColor=new("807c67"),Roughness=.97f,
                AlbedoTexture=GD.Load<Texture2D>("res://Assets/Textures/pavement-stone.png"),
                Uv1Triplanar=true,Uv1Scale=new(.15f,.15f,.15f)}};
        _city.AddChild(foundations);
        var body=new StaticBody3D {Name="FoundationSupport"};foundations.AddChild(body);
        body.AddChild(new CollisionShape3D {Shape=mesh.CreateTrimeshShape()});
        GD.Print($"ANTILA_SHA_TIN_BUILDINGS: {seats.Count} retained LandsD parts seated on surveyed ridge terrain");
    }

    private void SeatShaTinBuildingMesh(string chunkId,MeshInstance3D node)
    {
        if(!_shaTinBuildingSeatsByChunk.TryGetValue(chunkId,out var seats))return;
        var original=node.Mesh;
        var seated=new ArrayMesh();
        var placement=node.GlobalTransform;
        for(int i=0;i<original.GetSurfaceCount();i++)
        {
            using var arrays=original.SurfaceGetArrays(i);
            var vertices=arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            for(int j=0;j<vertices.Length;j++)
            {
                var world=placement*vertices[j];
                var seat=seats.FirstOrDefault(s=>s.Contains(new(world.X,world.Z)));
                if(seat==null)throw new InvalidOperationException($"Unmatched Tate's Cairn building vertex at {world} in {chunkId}");
                vertices[j].Y+=seat.Base;
            }
            arrays[(int)Mesh.ArrayType.Vertex]=vertices;
            seated.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles,arrays);
            seated.SurfaceSetMaterial(i,original.SurfaceGetMaterial(i));
        }
        node.Mesh=seated;
    }

    private async Task CheckShaTinBuildingSeats()
    {
        var seats=_shaTinBuildingSeatsByCenter.Values;
        if(seats.Count!=22 || !seats.Any(s=>s.Id==193976) || !seats.Any(s=>s.Id==82329))
            throw new Exception("Tate's Cairn needs all 22 surveyed ridge buildings, including the Observatory and police post");
        var original=Bus.Position;
        bool priorStreamingCheck=_buildingStreamingCheck;_buildingStreamingCheck=true;
        try
        {
            var center=seats.First(s=>s.Id==193976).Center;
            EnsureBuildingsAt(new(center.X,0,center.Y));
            await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
            var space=GetWorld3D().DirectSpaceState;
            var foundation=_city.GetNode<StaticBody3D>("TatesCairnFoundations/FoundationSupport");
            var excludeFoundation=new Godot.Collections.Array<Rid>{foundation.GetRid()};
            foreach(var seat in seats)
            {
                VerifyFootprintAt(seat.Center);
                if(seat.Id is 193976 or 82329)
                {
                    var triangles=Geometry2D.TriangulatePolygon(seat.Ring);
                    for(int i=0;i<triangles.Length;i+=3)
                        VerifyFootprintAt((seat.Ring[triangles[i]]+seat.Ring[triangles[i+1]]+seat.Ring[triangles[i+2]])/3);
                }

                void VerifyFootprintAt(Vector2 at)
                {
                    float ground=ShaTinGroundHeight(at);
                    if(ground<seat.Bottom || ground>seat.Base)
                        throw new Exception($"Tate's Cairn foundation misses terrain under building {seat.Id}");
                    var floor=new Vector3(at.X,seat.Base,at.Y);
                    VerifyHeight(floor+Vector3.Up*seat.Height,"Collision_");
                    VerifyHeight(floor,"TatesCairnFoundations");
                    VerifyHeight(new(at.X,ground,at.Y),"ShaTinCountrysideGround",true);
                }

                void VerifyHeight(Vector3 point,string owner,bool underFoundation=false)
                {
                    using var ray=PhysicsRayQueryParameters3D.Create(point+Vector3.Up*.4f,point-Vector3.Up*.1f,1);
                    if(underFoundation)ray.Exclude=excludeFoundation;
                    using var hit=space.IntersectRay(ray);
                    if(hit.Count==0 || (hit["collider"].AsGodotObject() as Node)?.GetParent().Name.ToString().StartsWith(owner,StringComparison.Ordinal)!=true ||
                        MathF.Abs(hit["position"].AsVector3().Y-point.Y)>.05f)
                        throw new Exception($"Tate's Cairn building {seat.Id} lacks {owner} collision at {point}");
                }
            }
        }
        finally
        {
            try {EnsureBuildingsAt(original);await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);}
            finally {_buildingStreamingCheck=priorStreamingCheck;}
        }
        GD.Print($"ANTILA_SHA_TIN_BUILDING_SEATS_OK: {seats.Count} surveyed roofs and terrain-connected foundations");
    }
}
