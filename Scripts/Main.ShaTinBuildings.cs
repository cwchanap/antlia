using Godot;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

public partial class Main
{
    // A surveyed lot in plan. Base is its lift; zero leaves it on the flat city.
    private sealed record ShaTinBuildingSeat(int Id,Vector2 Center,float Height,Vector2[][] Rings,Rect2 Bounds)
    {
        public float Base,Bottom;
        // Roof triangles of a lifted lot, three corners each.
        public Vector2[] Roof=Array.Empty<Vector2>();

        public bool Contains(Vector2 point)
        {
            if(!Bounds.HasPoint(point))return false;
            bool inside=false;
            foreach(var ring in Rings)inside^=InsideRing(ring,point);
            return inside;
        }

        public float EdgeDistance(Vector2 point)
        {
            float nearest=float.PositiveInfinity;
            foreach(var ring in Rings)
                for(int i=0;i<ring.Length;i++)
                {
                    var a=ring[i];var along=ring[(i+1)%ring.Length]-a;
                    float t=Mathf.Clamp((point-a).Dot(along)/Mathf.Max(along.LengthSquared(),1e-6f),0,1);
                    nearest=Mathf.Min(nearest,point.DistanceSquaredTo(a+along*t));
                }
            return Mathf.Sqrt(nearest);
        }
    }

    // Every lot of the 128 m building cells that hold a lifted one.
    private readonly Dictionary<Vector2I,List<ShaTinBuildingSeat>> _shaTinBuildingCells=new();
    private readonly Dictionary<Vector2,ShaTinBuildingSeat> _shaTinBuildingSeatsByCenter=new();
    private readonly Dictionary<Vector2,(float Ceiling,Vector2[][][] Walls)> _buildingArcades=new();

    private static Vector2I ShaTinBuildingCell(Vector2 center)=>new(Mathf.FloorToInt(center.X/128),Mathf.FloorToInt(center.Y/128));

    private void FitTatesCairnBuildingPads()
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
                float distance=(_shaTinTerrainOrigin+new Vector2(x,z)*_shaTinTerrainStep).DistanceTo(center);
                if(distance>=radius)continue;
                float weight=1-ShaTinFeather((distance-core)/(radius-core));
                _shaTinGround[index]=Mathf.Lerp(_shaTinGround[index],levels[i],weight);
            }
        }
    }

    private float ShaTinBuildingBase(Vector2 center)=>_shaTinBuildingSeatsByCenter.TryGetValue(center,out var seat)?seat.Base:0;

    // Keep the original footprint for the streamed meshes, even where a street passes under the first floor.
    private float RegisterShaTinBuildingSeat(JsonElement building,Vector2 center,float height,Vector2[][] rings,Rect2 bounds)
    {
        var seat=new ShaTinBuildingSeat(building.GetProperty("id").GetInt32(),center,height,rings,bounds);
        var cell=ShaTinBuildingCell(center);
        if(!_shaTinBuildingCells.TryGetValue(cell,out var parts))_shaTinBuildingCells[cell]=parts=new();
        parts.Add(seat);
        // Outside the road cuts, each terrain face is planar. A clipped footprint's vertices locate its extrema.
        var first=(bounds.Position-_shaTinTerrainOrigin)/_shaTinTerrainStep;
        var last=(bounds.End-_shaTinTerrainOrigin)/_shaTinTerrainStep;
        int left=Math.Max(0,Mathf.FloorToInt(first.X)),right=Math.Min(_shaTinTerrainColumns-1,Mathf.CeilToInt(last.X));
        int top=Math.Max(0,Mathf.FloorToInt(first.Y)),bottom=Math.Min(_shaTinTerrainRows-1,Mathf.CeilToInt(last.Y));
        bool raised=false;
        for(int z=top;z<=bottom;z++)for(int x=left;x<=right;x++)raised|=_shaTinGround[z*_shaTinTerrainColumns+x]>.25f;
        bool arcade=_buildingArcades.TryGetValue(center,out var passage);
        if(!raised && !arcade)return 0;
        float low=float.PositiveInfinity,high=float.NegativeInfinity;
        for(int z=top;z<bottom;z++)
        for(int x=left;x<right;x++)
        {
            var a=_shaTinTerrainOrigin+new Vector2(x,z)*_shaTinTerrainStep;
            var b=a+new Vector2(_shaTinTerrainStep,0);
            var c=a+new Vector2(0,_shaTinTerrainStep);
            var d=c+b-a;
            foreach(var triangle in new[]{new[]{a,b,c},new[]{b,d,c}})
                foreach(var intersection in Geometry2D.IntersectPolygons(rings[0],triangle))
                    foreach(var at in intersection)
                    {
                        float y=ShaTinGroundHeight(at);
                        if(!float.IsFinite(y))continue;
                        low=Mathf.Min(low,y);high=Mathf.Max(high,y);
                    }
        }
        if(high<=.25f && !arcade)return 0;
        seat.Base=Mathf.Max(high+.035f,passage.Ceiling);
        seat.Bottom=(float.IsFinite(low)?low:0)-.15f;
        seat.Roof=building.GetProperty("roof").EnumerateArray().SelectMany(triangle=>triangle.EnumerateArray())
            .Select(p=>new Vector2(p[0].GetSingle(),p[1].GetSingle())).ToArray();
        _shaTinBuildingSeatsByCenter.Add(center,seat);
        return seat.Base;
    }

    private void BuildShaTinBuildingFoundations()
    {
        foreach(var cell in _shaTinBuildingCells.Where(c=>c.Value.All(part=>part.Base==0)).Select(c=>c.Key).ToArray())
            _shaTinBuildingCells.Remove(cell);
        if(_shaTinBuildingSeatsByCenter.Count==0)return;
        var seats=_shaTinBuildingSeatsByCenter.Values;
        // These two surveyed parts share a wall and need the same base on both sides of the joint.
        var joined=seats.Where(seat=>seat.Id is 78764 or 82218).ToArray();
        if(joined.Length==2)joined[0].Base=joined[1].Base=Mathf.Max(joined[0].Base,joined[1].Base);

        using var surface=new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        foreach(var seat in seats)
        {
            bool arcade=_buildingArcades.TryGetValue(seat.Center,out var passage);
            Vector3 Top(Vector2 p)=>new(p.X,seat.Base,p.Y);
            Vector3 Bottom(Vector2 p)=>new(p.X,seat.Bottom,p.Y);
            void Face(Vector3 a,Vector3 b,Vector3 c)
            {
                // A two-sided slab needs opposing face normals for the triplanar texture.
                surface.SetNormal((c-a).Cross(b-a).Normalized());
                surface.AddVertex(a);surface.AddVertex(b);surface.AddVertex(c);
            }
            surface.SetColor(arcade?new Color("b6b5a9"):new Color("807c67"));
            for(int i=0;i<seat.Roof.Length;i+=3)
            {
                var a=Top(seat.Roof[i]);var b=Top(seat.Roof[i+1]);var c=Top(seat.Roof[i+2]);
                if((b-a).Cross(c-a).Y>0)(b,c)=(c,b);
                Face(a,b,c);
                if(arcade)Face(a,c,b);
            }
            foreach(var rings in passage.Walls??new[]{seat.Rings})
            for(int r=0;r<rings.Length;r++)
            {
                var ring=rings[r];
                // Walls face out of the lot, so into its courtyards.
                bool reverse=Geometry2D.IsPolygonClockwise(ring)!=r>0;
                for(int i=0;i<ring.Length;i++)
                {
                    var a=ring[i];var b=ring[(i+1)%ring.Length];
                    if(reverse)(a,b)=(b,a);
                    Face(Top(a),Bottom(a),Top(b));
                    Face(Top(b),Bottom(a),Bottom(b));
                }
            }
        }
        var mesh=surface.Commit();
        var foundations=new MeshInstance3D {Name="BuildingFoundations",Mesh=mesh,
            MaterialOverride=new StandardMaterial3D {VertexColorUseAsAlbedo=true,Roughness=.97f,
                AlbedoTexture=GD.Load<Texture2D>("res://Assets/Textures/pavement-stone.png"),
                Uv1Triplanar=true,Uv1Scale=new(.15f,.15f,.15f)}};
        _city.AddChild(foundations);
        CutBuildingPassages(foundations); // like the buildings on them
        var body=new StaticBody3D {Name="FoundationSupport"};foundations.AddChild(body);
        body.AddChild(new CollisionShape3D {Shape=foundations.Mesh.CreateTrimeshShape()});
        LightBuildingArcades();
        GD.Print($"ANTILA_SHA_TIN_BUILDINGS: {seats.Count} retained LandsD parts including {_buildingArcades.Count} arcades, in {_shaTinBuildingCells.Count} building cells");
    }

    private void LightBuildingArcades()
    {
        var roofs=_buildingArcades.Keys.Select(center=>_shaTinBuildingSeatsByCenter[center]).ToArray();
        var fittings=new List<Transform3D>();
        // Road strips have already been released on a normal launch.
        foreach(int index in _districtVerges.Keys)
        {
            var road=HarbourRoads[index];
            if(road.Width>=HillLaneWidth)continue;
            var line=road.Points;
            // Sample every third vertex (about 12 m). Keep the entire fixture under the slab.
            for(int i=1;i<line.Count-1;i+=3)
            {
                var at=new Vector2(line[i].X,line[i].Z);
                var roof=Array.Find(roofs,s=>s.Contains(at) && s.EdgeDistance(at)>1.2f);
                if(roof==null)continue;
                var point=new Vector3(at.X,roof.Base-.08f,at.Y);
                var direction=line[i+1]-line[i-1];
                fittings.Add(new(Basis.LookingAt(new(direction.X,0,direction.Z)),point));
                var light=AddHarbourTunnelLight(point-Vector3.Up*.6f);
                light.LightCullMask=1;
                light.OmniRange=9;
            }
        }
        GD.Print($"ANTILA_ARCADE_LIGHTS: {fittings.Count} fixtures under {roofs.Length} arcades");
        if(fittings.Count==0)return;
        var lamp=new StandardMaterial3D {EmissionEnabled=true,Emission=new("fff3d4")};
        RegisterBatch(new SceneryBatch(SharedBox(new(1.9f,.12f,.34f)),fittings.ToArray(),200,20,Material:lamp));
    }

    // Building chunks merge a whole cell, so each triangle moves with the lot that owns it.
    private void SeatShaTinBuildingMesh(string chunkId,MeshInstance3D node,bool collision=false)
    {
        var key=chunkId[(chunkId.LastIndexOf("District_",StringComparison.Ordinal)+9)..].Split('_','.');
        if(!_shaTinBuildingCells.TryGetValue(new(int.Parse(key[0],CultureInfo.InvariantCulture),
            int.Parse(key[1],CultureInfo.InvariantCulture)),out var parts))return;
        var original=node.Mesh;
        var placement=node.GlobalTransform;
        int[]? Lift(SurfaceStreams surface)
        {
            var indices=(int[])surface.Indices.Clone();
            var lifts=new float[indices.Length/3];
            bool lifted=false;
            for(int i=0;i<lifts.Length;i++)
            {
                var a=placement*surface.Vertices[indices[i*3]];
                var b=placement*surface.Vertices[indices[i*3+1]];
                var c=placement*surface.Vertices[indices[i*3+2]];
                lifts[i]=ShaTinBuildingOwner(parts,a,b,c)?.Base??
                    throw new InvalidOperationException($"Unmatched building triangle at {(a+b+c)/3} in {chunkId}");
                lifted|=lifts[i]>0;
            }
            if(!lifted)return null;
            // Lots with different lifts must not share a vertex.
            var moved=new Dictionary<(int Vertex,float Lift),int>();
            var taken=new HashSet<int>();
            var source=surface.Vertices.ToArray();
            for(int j=0;j<indices.Length;j++)
            {
                int vertex=indices[j];float lift=lifts[j/3];
                if(!moved.TryGetValue((vertex,lift),out int index))
                {
                    var position=source[vertex]+Vector3.Up*lift;
                    if(taken.Add(vertex)){surface.Vertices[vertex]=position;index=vertex;}
                    else index=surface.Add(vertex,vertex,vertex,Vector3.Right,position);
                    moved[(vertex,lift)]=index;
                }
                indices[j]=index;
            }
            return indices;
        }
        // Only the shape survives on a collision node. Reading its default material
        // leaves a managed reference in Godot's cache until the next collection.
        var seated=EditSurfaces(original,Lift,copyMaterials:!collision);
        if(seated==null)return;
        node.Mesh=seated;
        original.Dispose();
    }

    private static ShaTinBuildingSeat? ShaTinBuildingOwner(List<ShaTinBuildingSeat> parts,Vector3 a,Vector3 b,Vector3 c)
    {
        var middle=(a+b+c)/3;var at=new Vector2(middle.X,middle.Z);
        ShaTinBuildingSeat? first=null;
        List<(ShaTinBuildingSeat Part,float Distance)>? near=null;
        foreach(var part in parts)
        {
            if(!part.Bounds.Grow(.25f).HasPoint(at))continue;
            float distance=part.Contains(at)?0:part.EdgeDistance(at);
            if(distance>=.25f)continue;
            if(first==null)first=part;
            else (near??=new(){(first,first.Contains(at)?0:first.EdgeDistance(at))}).Add((part,distance));
        }
        if(near==null)return first;
        // Neighbouring parts share walls. The roof height, the parapet band and the face direction tell them apart.
        float low=Mathf.Min(a.Y,Mathf.Min(b.Y,c.Y)),high=Mathf.Max(a.Y,Mathf.Max(b.Y,c.Y));
        var normal=(c-a).Cross(b-a);
        var within=at-new Vector2(normal.X,normal.Z).Normalized()*.08f;
        return near.OrderBy(n=>high>n.Part.Height+1.75f)
            .ThenByDescending(n=>low>=n.Part.Height-.01f && high<=n.Part.Height+.56f)
            .ThenByDescending(n=>n.Part.Contains(within))
            .ThenBy(n=>n.Distance).First().Part;
    }

    // The lots west of this border between building cells go with the checks of Tsuen Wan District.
    private static bool WestOfCity(Vector2 at)=>at.X< -23*128;

    private async Task CheckShaTinBuildingSeats(bool west=false)
    {
        var seats=_shaTinBuildingSeatsByCenter.Values.Where(s=>WestOfCity(s.Center)==west).ToArray();
        var cells=_shaTinBuildingCells.Where(c=>WestOfCity((Vector2)c.Key*128)==west).OrderBy(c=>c.Key.X).ThenBy(c=>c.Key.Y).ToArray();
        // One lot or more from each layer that reaches the district ground, with the Observatory and police post.
        int onIsland=seats.Count(s=>s.Center.Y>350 && s.Center.X is >=-2400 and <=2050);
        if(west?seats.Length!=3967:seats.Length-onIsland!=271 || onIsland!=688 || new[]{193976,82329,245944,44768,92563}.Any(id=>!seats.Any(s=>s.Id==id)))
            throw new Exception($"Expected 3967 lots on foundations west of the city, or 271 mainland and 688 island lots, found {seats.Length-onIsland} and {onIsland}");
        if(_buildingArcades.Count!=133 || _buildingArcades.Any(a=>ShaTinBuildingBase(a.Key)<a.Value.Ceiling))
            throw new Exception("A retained building blocks a local street");
        var original=Bus.Position;
        bool priorStreamingCheck=_buildingStreamingCheck;_buildingStreamingCheck=true;
        int unmoved=0,opened=0;
        try
        {
            var space=GetWorld3D().DirectSpaceState;
            var open=DistrictRoadClearance();
            var foundation=_city.GetNode<StaticBody3D>("BuildingFoundations/FoundationSupport");
            var excludeFoundation=new Godot.Collections.Array<Rid>{foundation.GetRid()};
            foreach(var (cell,parts) in cells)
            {
                var middle=(new Vector2(cell.X,cell.Y)+Vector2.One/2)*128;
                PrepareWorldAt(new(middle.X,0,middle.Y));
                await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
                VerifyRoofs(cell,parts);
                foreach(var seat in parts.Where(part=>part.Base>0))
                {
                    var centres=Enumerable.Range(0,seat.Roof.Length/3).Select(i=>(A:seat.Roof[i*3],B:seat.Roof[i*3+1],C:seat.Roof[i*3+2]))
                        .OrderByDescending(t=>MathF.Abs((t.B-t.A).Cross(t.C-t.A))).Select(t=>(t.A+t.B+t.C)/3);
                    foreach(var at in seat.Id is 193976 or 82329?centres:centres.Take(1))
                    {
                        float ground=ShaTinGroundHeight(at);
                        if(ground<seat.Bottom || ground>seat.Base)
                            throw new Exception($"Foundation misses terrain under building {seat.Id}");
                        var floor=new Vector3(at.X,seat.Base,at.Y);
                        VerifyHeight(seat,floor+Vector3.Up*seat.Height,"Collision_");
                        VerifyHeight(seat,floor,"BuildingFoundations");
                        if(ground>.25f && open(at))VerifyHeight(seat,new(at.X,ground,at.Y),"ShaTinCountrysideGround",true);
                    }
                }
            }

            // A seat applies again when its chunk streams back.
            var observatory=west?seats.MaxBy(s=>s.Base)!:seats.First(s=>s.Id==193976);
            var home=ShaTinBuildingCell(observatory.Center);
            var chunks=ChunksIn(home);
            PrepareWorldAt(Vector3.Zero);
            if(chunks.Any(c=>c.Instance!=null))throw new Exception($"The cell of building {observatory.Id} was not released");
            PrepareWorldAt(new(observatory.Center.X,0,observatory.Center.Y));
            await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
            VerifyRoofs(home,_shaTinBuildingCells[home]);
            var point=SolidPoint(observatory);
            VerifyHeight(observatory,new(point.X,observatory.Base+observatory.Height,point.Y),"Collision_");

            void VerifyHeight(ShaTinBuildingSeat seat,Vector3 point,string owner,bool underFoundation=false)
            {
                if(PassageOpens(point))return;
                using var ray=PhysicsRayQueryParameters3D.Create(point+Vector3.Up*.4f,point-Vector3.Up*.1f,1);
                if(underFoundation)ray.Exclude=excludeFoundation;
                using var hit=space.IntersectRay(ray);
                string found=hit.Count==0?"nothing":((Node)hit["collider"].AsGodotObject()).GetParent().Name;
                if(!found.StartsWith(owner,StringComparison.Ordinal) || MathF.Abs(hit["position"].AsVector3().Y-point.Y)>.05f)
                    throw new Exception($"Building {seat.Id} lacks {owner} collision at {point}, found {found}");
            }
        }
        finally
        {
            try {PrepareWorldAt(original);await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);}
            finally {_buildingStreamingCheck=priorStreamingCheck;}
        }
        GD.Print($"ANTILA_SHA_TIN_BUILDING_SEATS_OK: {seats.Length} surveyed roofs on terrain-connected foundations and {unmoved} unmoved neighbours in {cells.Length} building cells, {opened} with a street through the probed roof");

        BuildingChunk[] ChunksIn(Vector2I cell)
        {
            var key=FormattableString.Invariant($"District_{cell.X}_{cell.Y}");
            return _buildingChunks.Where(c=>c.Id.EndsWith(key,StringComparison.Ordinal) || c.Id.Contains(key+".") || c.Id.Contains(key+"_")).ToArray();
        }

        // Every lot of a cell, lifted or not, keeps its roof at its own height in the detail and skyline meshes.
        void VerifyRoofs(Vector2I cell,List<ShaTinBuildingSeat> parts)
        {
            var chunks=ChunksIn(cell);
            static Vector3[] Faces(MeshInstance3D mesh)
            {
                var placement=mesh.GlobalTransform;
                return mesh.Mesh.GetFaces().Select(p=>placement*p).ToArray();
            }
            var detail=chunks.Where(c=>c.Instance!=null).SelectMany(c=>c.Instance!.FindChildren("District*","MeshInstance3D",true,false)
                .Cast<MeshInstance3D>().SelectMany(Faces)).ToArray();
            var skyline=chunks.SelectMany(c=>Faces(c.Proxy)).ToArray();
            foreach(var part in parts)
            {
                var at=SolidPoint(part);
                float roof=part.Base+part.Height;
                if(PassageOpens(new(at.X,roof,at.Y))){opened++;continue;}
                foreach(var faces in new[]{detail,skyline})
                    if(!Enumerable.Range(0,faces.Length/3).Any(i=>
                    {
                        Vector3 a=faces[i*3],b=faces[i*3+1],c=faces[i*3+2];
                        return MathF.Abs(a.Y-roof)<.02f && MathF.Abs(b.Y-roof)<.02f && MathF.Abs(c.Y-roof)<.02f &&
                            Geometry2D.PointIsInsideTriangle(at,new(a.X,a.Z),new(b.X,b.Z),new(c.X,c.Z));
                    }))throw new Exception($"Building {part.Id} has no roof at {roof:0.00} m over {at}");
                if(part.Base==0)unmoved++;
            }
        }

        // Inside the solid footprint, just off its longest usable wall.
        static Vector2 SolidPoint(ShaTinBuildingSeat seat)=>seat.Rings
            .SelectMany(ring=>ring.Select((a,i)=>(A:a,B:ring[(i+1)%ring.Length])))
            .OrderByDescending(edge=>edge.A.DistanceSquaredTo(edge.B))
            .SelectMany(edge=>
            {
                var side=(edge.B-edge.A).Orthogonal().Normalized()*.3f;
                return new[]{edge.A.Lerp(edge.B,.4f)+side,edge.A.Lerp(edge.B,.4f)-side};
            })
            .First(p=>seat.Contains(p) && seat.EdgeDistance(p)>.05f);
    }
}
