using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

public partial class Main
{
    private const string ShaTinLandscapePath="res://Data/sha-tin-landscape.json";
    private const string DistrictLandscapePath="res://Data/district-landscape.json";
    private const float ShaTinTrailHalfWidth=.65f;
    private const float ShaTinWaterDepth=.925f,ShaTinRiverBedHeight=.025f-ShaTinWaterDepth;
    private const float ShaTinBankTolerance=.004f;
    private sealed class ShaTinPolygon
    {
        public readonly Rect2 Bounds;
        public readonly Vector2[] Shell;
        public readonly Vector2[][] Holes;
        // Bucket edges by northing. Ground and tree placement query the
        // several-kilometre country parks at every survey sample.
        private readonly Dictionary<int,List<(Vector2 A,Vector2 B)>> _edges=new();
        private static int Row(float z)=>Mathf.FloorToInt(z/64);

        public ShaTinPolygon(Vector2[] shell,Vector2[][] holes)
        {
            Shell=shell;Holes=holes;
            var bounds=new Rect2(shell[0],Vector2.Zero);
            foreach(var at in shell)bounds=bounds.Expand(at);
            Bounds=bounds;
            foreach(var ring in holes.Prepend(shell))
            for(int i=1;i<ring.Length;i++)
            {
                var a=ring[i-1];var b=ring[i];
                for(int row=Row(Mathf.Min(a.Y,b.Y));row<=Row(Mathf.Max(a.Y,b.Y));row++)
                {
                    if(!_edges.TryGetValue(row,out var edges))_edges[row]=edges=new();
                    edges.Add((a,b));
                }
            }
        }

        public bool Contains(Vector2 at)
        {
            if(!Bounds.HasPoint(at) || !_edges.TryGetValue(Row(at.Y),out var edges))return false;
            bool inside=false;
            foreach(var (a,b) in edges)
                if((a.Y>at.Y)!=(b.Y>at.Y) && at.X<a.X+(at.Y-a.Y)*(b.X-a.X)/(b.Y-a.Y))inside=!inside;
            return inside;
        }
    }

    // Simple polygons without holes, cut on the terrain lattice. All sea and channel water is one body.
    private sealed record ShaTinWaterBody(string Name,bool IsReservoir,float Surface,Vector2[][] Pieces)
    {
        public float Bed=>Surface-ShaTinWaterDepth;
    }

    // The water in one lattice cell. Parts is null where water fills the cell.
    private sealed record ShaTinWaterCell(ShaTinWaterBody Body,List<Vector2[]>? Parts)
    {
        // Edges of the parts other than the cell's own border, which only cuts the water.
        public readonly List<(Vector2 From,Vector2 To)> Shores=new();

        public bool Contains(Vector2 at)=>Parts==null || Parts.Any(part=>Geometry2D.IsPointInPolygon(at,part));

        public bool IsBank(Vector2 a,Vector2 b)
        {
            const float tolerance=ShaTinBankTolerance*ShaTinBankTolerance;
            foreach(var (from,to) in Shores)
                if(a.DistanceSquaredTo(Geometry2D.GetClosestPointToSegment(a,from,to))<=tolerance &&
                   b.DistanceSquaredTo(Geometry2D.GetClosestPointToSegment(b,from,to))<=tolerance)return true;
            return false;
        }
    }

    private ShaTinPolygon[] _shaTinCountryParks=Array.Empty<ShaTinPolygon>();
    private ShaTinWaterBody[] _shaTinWater=Array.Empty<ShaTinWaterBody>();
    private readonly Dictionary<Vector2I,ShaTinWaterCell> _shaTinWaterCells=new();
    private Vector2[][] _districtCoast=Array.Empty<Vector2[]>();
    private Vector2[][] _shaTinTrails=Array.Empty<Vector2[]>();

    // The selector needs the shorelines before the first drive builds the water, parks and terrain.
    private void LoadDistrictLandscape()
    {
        using var document=JsonDocument.Parse(FileAccess.GetFileAsBytes(DistrictLandscapePath));
        var data=document.RootElement;
        if(data.GetProperty("metadata").GetProperty("version").GetInt32()!=1)
            throw new InvalidOperationException("Unsupported district landscape version");
        static Vector2 Point(JsonElement p)=>new(p[0].GetSingle(),p[1].GetSingle());
        static Vector2[] Points(JsonElement line)=>line.EnumerateArray().Select(Point).ToArray();
        _shaTinWater=data.GetProperty("water").EnumerateArray().Select(body=>new ShaTinWaterBody(
            body.GetProperty("name").GetString()!,body.GetProperty("reservoir").GetBoolean(),body.GetProperty("surface").GetSingle(),
            body.GetProperty("pieces").EnumerateArray().Select(Points).ToArray())).ToArray();
        _districtCoast=data.GetProperty("coast").EnumerateArray().Select(Points).ToArray();
        _shaTinCountryParks=data.GetProperty("parks").EnumerateArray().Select(part=>
        {
            var rings=part.EnumerateArray().Select(ring=>ring.EnumerateArray().Append(ring[0]).Select(Point).ToArray()).ToArray();
            return new ShaTinPolygon(rings[0],rings[1..]);
        }).ToArray();
        _footbridges=data.GetProperty("footbridges").EnumerateArray().Select(row=>
            new Footbridge(row.GetProperty("id").GetInt32(),Point(row.GetProperty("start")),
                Point(row.GetProperty("end")),row.GetProperty("width").GetSingle())).ToArray();
        if(_shaTinWater.Length==0 || _districtCoast.Length==0 || _shaTinCountryParks.Length==0)
            throw new InvalidOperationException("Incomplete district landscape");
    }

    private void LoadShaTinLandscape()
    {
        using var document=JsonDocument.Parse(FileAccess.GetFileAsBytes(ShaTinLandscapePath));
        var root=document.RootElement;
        if(root.GetProperty("metadata").GetProperty("version").GetInt32()!=1)
            throw new InvalidOperationException("Invalid Sha Tin countryside landscape version");
        var bounds=_builtGround!.Bounds;
        Vector2[] Points(JsonElement line)
        {
            var points=line.EnumerateArray().Select(p=>new Vector2(p[0].GetSingle(),p[1].GetSingle())).ToArray();
            if(points.Length<2 || points.Any(p=>!p.IsFinite() || !bounds.HasPoint(p)))
                throw new InvalidOperationException("Invalid Sha Tin countryside landscape geometry");
            return points;
        }
        var hiking=root.GetProperty("trails");
        _shaTinTrails=hiking.EnumerateArray().SelectMany(row=>row.GetProperty("paths").EnumerateArray()).Select(Points).ToArray();
        if(_shaTinTrails.Length==0)throw new InvalidOperationException("Incomplete Sha Tin countryside landscape");
        GD.Print($"ANTILA_SHA_TIN_LANDSCAPE: {_shaTinCountryParks.Length} country park polygons and {hiking.GetArrayLength()} AFCD hiking trails");
    }

    // Positive for a ring that runs from +X towards +Z.
    private static float PlanArea(IReadOnlyList<Vector2> ring)
    {
        float twice=0;
        for(int i=1;i<ring.Count-1;i++)twice+=(ring[i]-ring[0]).Cross(ring[i+1]-ring[0]);
        return twice/2;
    }

    // One lattice cell touches at most one piece of one body, so the lattice indexes the water.
    private void IndexShaTinWater()
    {
        _shaTinWaterCells.Clear();
        var grid=_districtGround!;
        foreach(var body in _shaTinWater)
        {
            var full=new ShaTinWaterCell(body,null);
            foreach(var piece in body.Pieces)
            {
                var low=piece[0];var high=piece[0];
                foreach(var p in piece){low=low.Min(p);high=high.Max(p);}
                // The margin keeps a piece that ends on a lattice line out of the next cell.
                var first=grid.Cell(low+Vector2.One*.02f);var last=grid.Cell(high-Vector2.One*.02f);
                IndexShaTinWaterPart(full,piece,new(first,last-first+Vector2I.One));
            }
        }
    }

    // Halve the cells until water fills them or one cell is left, so that no cell clips a long outline.
    private void IndexShaTinWaterPart(ShaTinWaterCell full,Vector2[] part,Rect2I cells)
    {
        var grid=_districtGround!;
        float area=Mathf.Abs(PlanArea(part));
        if(area<.05f)return;
        bool filled=area>cells.Area*grid.Step*grid.Step-.5f;
        if(filled || cells.Size==Vector2I.One)
        {
            for(int z=cells.Position.Y;z<cells.End.Y;z++)for(int x=cells.Position.X;x<cells.End.X;x++)
                AddShaTinWaterCell(full,new(x,z),filled?null:part);
            return;
        }
        var half=cells.Size.X>=cells.Size.Y?new Vector2I(cells.Size.X/2,0):new Vector2I(0,cells.Size.Y/2);
        var size=cells.Size.X>=cells.Size.Y?new Vector2I(half.X,cells.Size.Y):new Vector2I(cells.Size.X,half.Y);
        foreach(var side in new[]{new Rect2I(cells.Position,size),new Rect2I(cells.Position+half,cells.Size-half)})
        {
            var low=grid.Origin+(Vector2)side.Position*grid.Step;var high=grid.Origin+(Vector2)side.End*grid.Step;
            foreach(var piece in Geometry2D.IntersectPolygons(part,new[]{low,new(high.X,low.Y),high,new(low.X,high.Y)}))
                IndexShaTinWaterPart(full,piece,side);
        }
    }

    private void AddShaTinWaterCell(ShaTinWaterCell full,Vector2I key,Vector2[]? part)
    {
        var body=full.Body;
        bool known=_shaTinWaterCells.TryGetValue(key,out var cell);
        if(known && cell!.Body!=body)throw new InvalidOperationException($"{cell.Body.Name} and {body.Name} share the lattice cell {key}");
        if(part==null){_shaTinWaterCells[key]=full;return;}
        if(!known)_shaTinWaterCells[key]=cell=new(body,new());
        if(cell!.Parts==null)return;
        cell.Parts.Add(part);
        var grid=_districtGround!;
        bool OnCellBorder(float a,float b,float origin)
        {
            float line=(a-origin)/grid.Step;
            return Mathf.Abs(a-b)<.005f && Mathf.Abs(line-Mathf.Round(line))*grid.Step<.005f;
        }
        for(int i=0;i<part.Length;i++)
        {
            var from=part[i];var to=part[(i+1)%part.Length];
            if(!OnCellBorder(from.X,to.X,grid.Origin.X) && !OnCellBorder(from.Y,to.Y,grid.Origin.Y))cell.Shores.Add((from,to));
        }
    }

    private bool ShaTinCountryParkAt(Vector2 at)=>_shaTinCountryParks.Any(park=>park.Contains(at));
    private bool ShaTinWaterAt(Vector2 at)=>
        _builtGround!=null && _shaTinWaterCells.TryGetValue(_builtGround.Cell(at),out var cell) && cell.Contains(at);
    private bool ShaTinRiverAt(Vector2 at)=>
        _builtGround!=null && _shaTinWaterCells.TryGetValue(_builtGround.Cell(at),out var cell) && !cell.Body.IsReservoir && cell.Contains(at);

    // The sea off Tsuen Wan, which lies at the height of the old harbour instead of the districts' own.
    private bool WesternWaterAt(Vector2 at)=>
        _builtGround!=null && _shaTinWaterCells.TryGetValue(_builtGround.Cell(at),out var cell) && cell.Body.Name=="WesternWater" && cell.Contains(at);

    private bool NearShaTinReservoir(Vector2 at,float distance)
    {
        var grid=_builtGround!;
        var pad=Vector2.One*distance;
        var first=grid.Cell(at-pad);var last=grid.Cell(at+pad);
        for(int z=first.Y;z<=last.Y;z++)for(int x=first.X;x<=last.X;x++)
        {
            if(!_shaTinWaterCells.TryGetValue(new(x,z),out var cell) || !cell.Body.IsReservoir)continue;
            if(cell.Parts==null)
            {
                var low=grid.Origin+new Vector2(x,z)*grid.Step;
                if(at.DistanceSquaredTo(at.Clamp(low,low+Vector2.One*grid.Step))<distance*distance)return true;
            }
            else if(cell.Contains(at) || cell.Shores.Any(e=>
                at.DistanceSquaredTo(Geometry2D.GetClosestPointToSegment(at,e.From,e.To))<distance*distance))return true;
        }
        return false;
    }

    // One surface mesh and one bed collider for each body.
    private void BuildShaTinWater(ShaTinWaterBody body,ShaderMaterial material)
    {
        var vertices=new List<Vector3>();var indices=new List<int>();
        foreach(var piece in body.Pieces)
        {
            var triangles=Geometry2D.TriangulatePolygon(piece.Select(at=>at-piece[0]).ToArray());
            if(triangles.Length==0)throw new InvalidOperationException($"Cannot triangulate {body.Name} at {piece[0]}");
            int first=vertices.Count;
            vertices.AddRange(piece.Select(at=>new Vector3(at.X,body.Surface,at.Y)));
            for(int i=0;i<triangles.Length;i+=3)
            {
                int a=first+triangles[i],b=first+triangles[i+1],c=first+triangles[i+2];
                if((vertices[b]-vertices[a]).Cross(vertices[c]-vertices[a]).Y>0)(b,c)=(c,b);
                indices.Add(a);indices.Add(b);indices.Add(c);
            }
        }
        var arrays=new Godot.Collections.Array();arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex]=vertices.ToArray();
        arrays[(int)Mesh.ArrayType.Normal]=Enumerable.Repeat(Vector3.Up,vertices.Count).ToArray();
        arrays[(int)Mesh.ArrayType.TexUV]=vertices.Select(p=>new Vector2(p.X,p.Z)/2).ToArray();
        arrays[(int)Mesh.ArrayType.Index]=indices.ToArray();
        var surface=new ArrayMesh();surface.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles,arrays);
        AddChild(new MeshInstance3D {Name=body.Name,Mesh=surface,MaterialOverride=material,
            CastShadow=GeometryInstance3D.ShadowCastingSetting.Off});
        var drop=Vector3.Down*ShaTinWaterDepth;
        var support=new StaticBody3D {Name=body.Name+"Bed"};
        support.AddChild(new CollisionShape3D {Shape=new ConcavePolygonShape3D {Data=indices.Select(i=>vertices[i]+drop).ToArray()}});
        AddChild(support);
        GD.Print($"ANTILA_DISTRICT_WATER: {body.Name}, {indices.Count/3} faces at game height {body.Surface:0.00} m");
    }

    private void CheckShaTinRiver(PhysicsDirectSpaceState3D space)
    {
        var water=GetNodeOrNull<MeshInstance3D>("TidalWater")?.Mesh;
        if(water==null)throw new InvalidOperationException("Missing the surveyed Shing Mun River surface");
        var faces=water.GetFaces();

        // The former coarse terrain stopped all 27.36 m of water at this transect.
        const float x=513,first=-9374.246f,last=-9346.884f;
        for(int i=-1;i<=11;i++)
        {
            bool wet=i is >=0 and <=10;
            float z=i<0?first-.5f:i>10?last+.5f:Mathf.Lerp(first+.25f,last-.25f,i/10f);
            var point=new Vector2(x,z);
            using var ray=PhysicsRayQueryParameters3D.Create(new(x,8,z),new(x,-2,z),1);
            using var hit=space.IntersectRay(ray);
            var support=hit.Count>0?hit["collider"].AsGodotObject() as Node:null;
            if(ShaTinRiverAt(point)!=wet || ShaTinWaterCovers(faces,point)!=wet ||
                (wet?(support?.Name!="TidalWaterBed" || MathF.Abs(hit["position"].AsVector3().Y-ShaTinRiverBedHeight)>.01f):
                    support?.GetParent()?.Name!="ShaTinCountrysideGround"))
                throw new InvalidOperationException($"Shing Mun River surface or support fails at {point}");
        }
        GD.Print("ANTILA_SHA_TIN_RIVER_CROSS_SECTION_OK: 11 water and bed probes and two dry banks");
    }

    private static bool ShaTinWaterCovers(Vector3[] faces,Vector2 at)
    {
        static Vector2 Plan(Vector3 point)=>new(point.X,point.Z);
        for(int i=0;i<faces.Length;i+=3)
        {
            var a=Plan(faces[i]);var b=Plan(faces[i+1]);var c=Plan(faces[i+2]);
            float ab=(b-a).Cross(at-a),bc=(c-b).Cross(at-b),ca=(a-c).Cross(at-c);
            if((ab>=0 && bc>=0 && ca>=0) || (ab<=0 && bc<=0 && ca<=0))return true;
        }
        return false;
    }

    // Every surveyed bank of the districts, without the edges where the survey stops.
    private const int DistrictShoreEdges=38675;

    private async Task CheckDistrictWater(PhysicsDirectSpaceState3D space)
    {
        if(DistrictMapCoast().Sum(line=>line.Length-1)!=DistrictShoreEdges)
            throw new InvalidOperationException($"The map coast needs all {DistrictShoreEdges} shoreline edges");
        var levels=new Dictionary<string,float> {["TidalWater"]=.025f,["Reservoir1100143493"]=147.32f,["Reservoir1101480801"]=43.2f,
            ["Reservoir1103515611"]=67.2f,["Reservoir1103515610"]=45.34f,["Reservoir1103515607"]=153.19f,
            ["Reservoir1106587836"]=73.78f,["Reservoir1106587835"]=6.4f,["Reservoir1105977639"]=1.17f,["Reservoir1108150963"]=75.42f,
            ["Reservoir1104519715"]=131.03f,["Reservoir1104519716"]=83.2f,["Reservoir1104519720"]=59.2f,
            ["Reservoir1104519707"]=116.8f,["Reservoir1104519712"]=24.11f,["Reservoir1104519709"]=117.06f,
            ["Reservoir1104519711"]=43.45f,
            ["WesternWater"]=-2,["Reservoir1104454153"]=43.2f,["Reservoir1104401630"]=26.58f,["Reservoir1105977642"]=124.89f};
        if(_shaTinWater.Length!=levels.Count || _shaTinWater.Any(body=>!levels.TryGetValue(body.Name,out float level) ||
            Mathf.Abs(body.Surface-level)>.001f || body.IsReservoir!=body.Name.StartsWith("Reservoir",StringComparison.Ordinal)))
            throw new InvalidOperationException("Unexpected water bodies or levels");
        var roads=DistrictRoadClearance();
        // A road lowers whole cells of the ground beside it, which can end at a shore some way off.
        var natural=DistrictRoadClearance(72);
        using var ray=new PhysicsRayQueryParameters3D {CollisionMask=1};
        (Vector3 At,string Name) Cast(Vector3 from,Vector3 to)
        {
            ray.From=from;ray.To=to;
            using var hit=space.IntersectRay(ray);
            if(hit.Count==0)return (Vector3.Inf,"");
            var body=(Node)hit["collider"].AsGodotObject();
            return (hit["position"].AsVector3(),body.Name=="TerrainSupport"?body.GetParent().Name:body.Name);
        }
        static Vector3 At(Vector2 p,float y)=>new(p.X,y,p.Y);
        int banks=0,cuts=0;
        float lattice=_builtGround!.Step;
        foreach(var body in _shaTinWater)
        {
            var faces=GetNode<MeshInstance3D>(body.Name).Mesh.GetFaces();
            if(faces.Length==0 || faces.Any(p=>Mathf.Abs(p.Y-body.Surface)>.001f))
                throw new InvalidOperationException($"{body.Name} misses its level");
            // Folded or dropped triangles would change the area.
            double drawn=0,baked=body.Pieces.Sum(piece=>(double)Mathf.Abs(PlanArea(piece)));
            for(int i=0;i<faces.Length;i+=3)drawn+=(faces[i+1]-faces[i]).Cross(faces[i+2]-faces[i]).Length()/2;
            if(Math.Abs(drawn-baked)>baked*.001)
                throw new InvalidOperationException($"{body.Name} covers {drawn:0} m² of its {baked:0} m²");
            var cells=_shaTinWaterCells.Where(cell=>cell.Value.Body==body).OrderBy(cell=>cell.Key.Y).ThenBy(cell=>cell.Key.X).ToArray();
            // Along a sample of the banks: water above its bed on one side, dry ground on the other, a wall between.
            var shores=cells.SelectMany(cell=>cell.Value.Shores).Where(edge=>edge.From.DistanceSquaredTo(edge.To)>36).ToArray();
            int tested=0;
            for(int i=0;i<shores.Length;i+=Math.Max(1,shores.Length/150))
            {
                var (from,to)=shores[i];
                var middle=(from+to)/2;var out_=(to-from).Orthogonal().Normalized()*.6f;
                var wet=middle+out_;var dry=middle-out_;
                if(ShaTinWaterAt(dry))(wet,dry)=(dry,wet);
                // Slivers, necks, and the ground that roads cut and fill, have no bank of their own to probe.
                bool OnShore(Vector2 at)=>_shaTinWaterCells.TryGetValue(_builtGround.Cell(at),out var near) && near.Shores.Any(e=>
                    at.DistanceTo(Geometry2D.GetClosestPointToSegment(at,e.From,e.To))<.2f);
                // The quays of the older flat ground are its own.
                if(!ShaTinWaterAt(wet) || ShaTinWaterAt(dry) || OnShore(wet) || OnShore(dry) || !roads(middle) ||
                    !DistrictGroundAt(dry))continue;
                float ground=ShaTinGroundHeight(dry);
                if(ground<body.Surface && !natural(middle))continue;
                // At the rim of the map and below the flat city's own ground it lies a little lower.
                if(ground<body.Surface+DistrictUnderCity-.05f)throw new InvalidOperationException($"{body.Name} stands above the ground beside it at {At(dry,ground)}");
                var bed=Cast(At(wet,body.Surface+.3f),At(wet,body.Bed-1));
                var shore=Cast(At(dry,ground+.1f),At(dry,ground-.1f));
                var wall=Cast(At(wet,body.Surface-.3f),At(dry,body.Surface-.3f));
                if(bed.Name!=body.Name+"Bed" || Mathf.Abs(bed.At.Y-body.Bed)>.01f || !ShaTinWaterCovers(faces,wet) ||
                    shore.Name!="ShaTinCountrysideGround" || Mathf.Abs(shore.At.Y-ground)>.02f || ShaTinWaterCovers(faces,dry) ||
                    wall.Name!="ShaTinCountrysideGround")
                    throw new InvalidOperationException($"{body.Name} bank at {middle}: water {bed.Name} {bed.At.Y}, ground {shore.Name} {shore.At.Y}, wall {wall.Name}");
                tested++;
            }
            if(tested<20)throw new InvalidOperationException($"Too few banks of {body.Name} to test, {tested}");
            banks+=tested;
            // Lattice cuts through open water carry no bank faces.
            var full=cells.Where(cell=>cell.Value.Parts==null).Select(cell=>cell.Key).ToHashSet();
            var pairs=full.SelectMany(cell=>new[]{(cell,cell+Vector2I.Right),(cell,cell+Vector2I.Down)}).Where(pair=>full.Contains(pair.Item2)).ToArray();
            for(int i=0;i<pairs.Length;i+=Math.Max(1,pairs.Length/150))
            {
                var (a,b)=pairs[i];
                var from=_builtGround.Origin+((Vector2)a+Vector2.One*.5f)*lattice;
                var to=_builtGround.Origin+((Vector2)b+Vector2.One*.5f)*lattice;
                if(!roads(from) || !roads(to))continue;
                var hit=Cast(At(from,body.Surface-.3f),At(to,body.Surface-.3f));
                if(hit.Name!="")throw new InvalidOperationException($"{hit.Name} stands in {body.Name} between {from} and {to}");
                cuts++;
            }
        }
        // The bed holds a vehicle, in the river channel, in a reservoir and off Ma Wan.
        foreach(var (at,name) in new[]{(new Vector2(513,-9360),"TidalWater"),(new Vector2(-2691,-9918),"Reservoir1100143493"),
            (new Vector2(-11300,-7000),"WesternWater")})
        {
            float bed=_shaTinWater.Single(body=>body.Name==name).Bed;
            Bus.ResetAt(At(at,bed+.2f),Mathf.Pi/2);
            Bus.SetPaused(false);Bus.AutomaticTest=true;Bus.TestThrottle=0;Bus.TestBrake=1;
            for(int tick=0;tick<90;tick++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
            if(!Bus.IsOnFloor() || Mathf.Abs(Bus.Position.Y-bed)>.2f)
                throw new InvalidOperationException($"The bed of {name} does not hold the bus at {Bus.Position}");
        }
        Bus.AutomaticTest=false;Bus.TestBrake=0;Bus.SetPaused(true);
        GD.Print($"ANTILA_DISTRICT_WATER_OK: {DistrictShoreEdges} shoreline edges, {levels.Count} levels, {banks} banks, {cuts} open-water cuts, three beds hold the bus");
    }

    private void BuildShaTinLandscape()
    {
        var waterMaterial=new ShaderMaterial {Shader=GD.Load<Shader>("res://Assets/Materials/harbour-water.gdshader")};
        foreach(var water in _shaTinWater)BuildShaTinWater(water,waterMaterial);
        using var surface=new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        var streets=new List<(Vector2 A,Vector2 B,float Width)>();
        var streetIndex=new Dictionary<long,List<int>>();
        const float trailStep=6;
        const float clearance=ShaTinTrailHalfWidth+trailStep/2;

        void RecordStreet(Vector3 from,Vector3 to,float width)
        {
            var a=new Vector2(from.X,from.Z);var b=new Vector2(to.X,to.Z);
            var low=a.Min(b);var bounds=new Rect2(low,a.Max(b)-low).Grow(width/2+clearance);
            if(!bounds.Intersects(_builtGround!.Bounds))return;
            AddHarbourSceneryBounds(streetIndex,bounds,streets.Count);
            streets.Add((a,b,width));
        }
        foreach(var (from,to,width) in OpenRoadSpans())RecordStreet(from,to,width);
        foreach(var (from,to,width) in DistrictShellSpans())RecordStreet(from,to,width);
        foreach(var (a,b,width) in _shaTinPortalSpans)RecordStreet(a,b,width);

        bool ClearOfStreets(Vector2 at)
        {
            if(!streetIndex.TryGetValue(HarbourSceneryCellKey(at),out var rows))return true;
            foreach(int row in rows)
            {
                var (a,b,width)=streets[row];
                if(at.DistanceTo(Geometry2D.GetClosestPointToSegment(at,a,b))<width/2+clearance)return false;
            }
            return true;
        }

        int triangles=0;
        void Drape(Vector2[] strip,Vector2[] groundFace)
        {
            foreach(var part in Geometry2D.IntersectPolygons(strip,groundFace))
            {
                var vertices=part.Select(at=>new Vector3(at.X,ShaTinGroundHeight(at)+.028f,at.Y)).ToArray();
                if(vertices.Any(at=>!at.IsFinite() || at.Y<.08f))continue;
                for(int i=2;i<vertices.Length;i++)
                {
                    var a=vertices[0];var b=vertices[i-1];var c=vertices[i];
                    float normal=(b-a).Cross(c-a).Y;
                    if(Mathf.Abs(normal)<.00001f)continue;
                    if(normal>0)(b,c)=(c,b);
                    Triangle(surface,a,b,c);
                    triangles++;
                }
            }
        }

        foreach(var path in _shaTinTrails)
        for(int i=1;i<path.Length;i++)
        {
            var from=path[i-1];var to=path[i];
            var direction=to-from;
            float length=direction.Length();
            if(length<.02f)continue;
            var offset=new Vector2(direction.Y,-direction.X)*(ShaTinTrailHalfWidth/length);
            int count=Mathf.CeilToInt(length/trailStep);
            for(int j=0;j<count;j++)
            {
                var a=from.Lerp(to,(float)j/count);var b=from.Lerp(to,(float)(j+1)/count);
                var middle=(a+b)*.5f;
                if(!ShaTinCountryParkAt(middle) || ShaTinWaterAt(middle) || !ClearOfStreets(middle))continue;

                var strip=new[]{a-offset,a+offset,b+offset,b-offset};
                var low=(a.Min(b)-offset.Abs()-_shaTinTerrainOrigin)/_shaTinTerrainStep;
                var high=(a.Max(b)+offset.Abs()-_shaTinTerrainOrigin)/_shaTinTerrainStep;
                int firstX=Math.Max(0,Mathf.FloorToInt(low.X)),lastX=Math.Min(_shaTinTerrainColumns-2,Mathf.FloorToInt(high.X));
                int firstZ=Math.Max(0,Mathf.FloorToInt(low.Y)),lastZ=Math.Min(_shaTinTerrainRows-2,Mathf.FloorToInt(high.Y));
                for(int z=firstZ;z<=lastZ;z++)for(int x=firstX;x<=lastX;x++)
                {
                    var p=_shaTinTerrainOrigin+new Vector2(x,z)*_shaTinTerrainStep;
                    var q=p+new Vector2(_shaTinTerrainStep,0);var r=p+new Vector2(0,_shaTinTerrainStep);
                    Drape(strip,new[]{p,q,r});
                    Drape(strip,new[]{q,r+new Vector2(_shaTinTerrainStep,0),r});
                }
            }
        }
        if(triangles==0)return;
        AddChild(new MeshInstance3D {Name="ShaTinHikingTrails",Mesh=surface.Commit(),
            MaterialOverride=new StandardMaterial3D {AlbedoColor=new Color("aa936d"),Roughness=1},
            CastShadow=GeometryInstance3D.ShadowCastingSetting.Off});
        GD.Print($"ANTILA_SHA_TIN_TRAILS: {triangles} terrain-fitted hiking trail faces");
    }
}
