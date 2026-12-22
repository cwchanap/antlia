using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

public partial class Main
{
    private const string ShaTinLandscapePath="res://Data/sha-tin-landscape.json";
    private const float ShaTinTrailHalfWidth=.65f;
    private const float ShaTinRiverSurfaceHeight=.025f,ShaTinRiverBedHeight=-.9f;
    private const float ShaTinBankTolerance=.004f;
    private sealed class ShaTinPolygon
    {
        public readonly Rect2 Bounds;
        public readonly Vector2[] Shell;
        public readonly Vector2[][] Holes;
        // Bucket edges by northing. Ground and tree placement query the
        // several-kilometre coast and country parks at every survey sample.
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

    private sealed record ShaTinWaterBody(string NodeName,bool IsReservoir,ShaTinPolygon Polygon,
        Vector2[] Outline,float SurfaceHeight,float BedHeight,
        Dictionary<Vector2I,List<(Vector2 From,Vector2 To)>> BoundaryCells);

    private Rect2 _shaTinLandscapeBounds;
    private ShaTinPolygon[] _shaTinCountryParks=Array.Empty<ShaTinPolygon>();
    private ShaTinWaterBody[] _shaTinWater=Array.Empty<ShaTinWaterBody>();
    private ShaTinWaterBody _shaTinRiver=null!;
    private Vector2[][] _shaTinTrails=Array.Empty<Vector2[]>();

    // Read each survey once. The selector needs the shorelines before the
    // first drive builds the water, parks and terrain.
    private void LoadDistrictLandscape()
    {
        using var north=JsonDocument.Parse(FileAccess.GetFileAsBytes("res://Data/sha-tin-district-landscape.json"));
        using var east=JsonDocument.Parse(FileAccess.GetFileAsBytes("res://Data/tseung-kwan-o-landscape.json"));
        static Vector2 Point(JsonElement p)=>new(p[0].GetSingle(),p[1].GetSingle());
        static Rect2 Bounds(JsonElement data)
        {
            var box=data.GetProperty("metadata").GetProperty("bounds_m");
            var start=Point(box);var end=new Vector2(box[2].GetSingle(),box[3].GetSingle());
            if(!start.IsFinite() || !end.IsFinite() || start.X>=end.X || start.Y>=end.Y)
                throw new InvalidOperationException("Invalid district landscape bounds");
            return new(start,end-start);
        }
        static Vector2[] Ring(JsonElement ring)=>ring.EnumerateArray().Append(ring[0]).Select(Point).ToArray();
        static IEnumerable<ShaTinPolygon> Parks(JsonElement data,Rect2 bounds)
        {
            foreach(var part in data.GetProperty("parks").EnumerateArray())
            {
                var rings=part[1].EnumerateArray().Select(Ring).ToArray();
                var park=new ShaTinPolygon(rings[0],rings[1..]);
                if(!bounds.Encloses(park.Bounds))throw new InvalidOperationException("Park outside its survey");
                yield return park;
            }
        }
        _shaTinLandscapeBounds=Bounds(north.RootElement);
        _tseungKwanOBounds=Bounds(east.RootElement);
        _districtShore=Ring(north.RootElement.GetProperty("river"));
        _easternShore=east.RootElement.GetProperty("water").EnumerateArray().Select(Ring).ToArray();
        _shaTinCountryParks=Parks(north.RootElement,_shaTinLandscapeBounds)
            .Concat(Parks(east.RootElement,_tseungKwanOBounds)).ToArray();
        _footbridges=east.RootElement.GetProperty("footbridges").EnumerateArray().Select(row=>
            new Footbridge(row.GetProperty("id").GetInt32(),Point(row.GetProperty("start")),
                Point(row.GetProperty("end")),row.GetProperty("width").GetSingle())).ToArray();
    }

    private void LoadShaTinLandscape()
    {
        using var document=JsonDocument.Parse(FileAccess.GetFileAsBytes(ShaTinLandscapePath));
        var root=document.RootElement;
        var metadata=root.GetProperty("metadata");
        if(metadata.GetProperty("version").GetInt32()!=1)
            throw new InvalidOperationException("Invalid Sha Tin countryside landscape version");
        var start=_shaTinLandscapeBounds.Position;var end=_shaTinLandscapeBounds.End;

        Vector2[] Points(JsonElement line,int minimum)
        {
            var points=line.EnumerateArray().Select(p=>new Vector2(p[0].GetSingle(),p[1].GetSingle())).ToArray();
            if(points.Length<minimum || points.Any(p=>!p.IsFinite() || p.X<start.X || p.X>end.X || p.Y<start.Y || p.Y>end.Y))
                throw new InvalidOperationException("Invalid Sha Tin countryside landscape geometry");
            return points;
        }
        IEnumerable<ShaTinPolygon> Polygons(JsonElement feature)
        {
            foreach(var part in feature.GetProperty("rings").EnumerateArray())
            {
                var rings=part.EnumerateArray().Select(ring=>Points(ring,4)).ToArray();
                if(rings.Length==0 || rings.Any(ring=>ring[0]!=ring[^1]))
                    throw new InvalidOperationException("An official Sha Tin polygon has an open ring");
                yield return new ShaTinPolygon(rings[0],rings[1..]);
            }
        }

        var hiking=root.GetProperty("trails");
        var hydrography=root.GetProperty("hydrography").EnumerateArray()
            .ToDictionary(row=>row.GetProperty("id").GetString()!,StringComparer.Ordinal);
        _shaTinRiver=LoadWater("1103515596","CHA","ShingMunRiver");
        _shaTinWater=new[]{_shaTinRiver,LoadWater("1103515611","RES","ShaTinReservoir1103515611"),
            LoadWater("1103515610","RES","ShaTinReservoir1103515610")}
            .Concat(_easternShore.Select((ring,i)=>WaterBody(i==1?"JunkBay":$"EasternWater{i}",
                new ShaTinPolygon(ring,Array.Empty<Vector2[]>()),false))).ToArray();
        _shaTinTrails=hiking.EnumerateArray().SelectMany(row=>row.GetProperty("paths").EnumerateArray())
            .Select(line=>Points(line,2)).ToArray();
        if(_shaTinCountryParks.Length==0 || _shaTinTrails.Length==0)
            throw new InvalidOperationException("Incomplete Sha Tin countryside landscape");
        GD.Print($"ANTILA_SHA_TIN_LANDSCAPE: {_shaTinCountryParks.Length} country park polygons and {hiking.GetArrayLength()} AFCD hiking trails");

        ShaTinWaterBody LoadWater(string id,string kind,string name)
        {
            if(!hydrography.TryGetValue(id,out var row) || row.GetProperty("kind").GetString()!=kind)
                throw new InvalidOperationException($"Missing Sha Tin water survey {id}");
            var polygon=kind=="CHA"?new ShaTinPolygon(_districtShore,Array.Empty<Vector2[]>()):
                Polygons(row).Single();
            if(polygon.Holes.Length!=0)throw new InvalidOperationException($"Unexpected island in Sha Tin water survey {id}");
            return WaterBody(name,polygon,kind=="RES");
        }

        ShaTinWaterBody WaterBody(string name,ShaTinPolygon polygon,bool reservoir)
        {
            var outline=polygon.Shell[..^1];
            var boundary=new Dictionary<Vector2I,List<(Vector2 From,Vector2 To)>>();
            for(int i=0;i<outline.Length;i++)
            {
                var from=outline[i];var to=outline[(i+1)%outline.Length];
                var padding=Vector2.One*ShaTinBankTolerance;
                var first=ShaTinWaterCell(from.Min(to)-padding);var last=ShaTinWaterCell(from.Max(to)+padding);
                for(int z=first.Y;z<=last.Y;z++)for(int x=first.X;x<=last.X;x++)
                {
                    var key=new Vector2I(x,z);
                    if(!boundary.TryGetValue(key,out var edges))boundary[key]=edges=new();
                    edges.Add((from,to));
                }
            }
            float surface=reservoir?ShaTinReservoirLevel(polygon):ShaTinRiverSurfaceHeight;
            float bed=reservoir?surface-(ShaTinRiverSurfaceHeight-ShaTinRiverBedHeight):ShaTinRiverBedHeight;
            return new(name,reservoir,polygon,outline,surface,bed,boundary);
        }
    }

    private float ShaTinReservoirLevel(ShaTinPolygon polygon)
    {
        // The median of the LandsD grid samples inside the surveyed shoreline gives the reservoir's plateau.
        var first=ShaTinWaterCell(polygon.Bounds.Position);
        var last=ShaTinWaterCell(polygon.Bounds.End);
        var samples=new List<float>();
        for(int z=Math.Max(0,first.Y);z<=Math.Min(_shaTinTerrainRows-1,last.Y);z++)
        for(int x=Math.Max(0,first.X);x<=Math.Min(_shaTinTerrainColumns-1,last.X);x++)
        {
            var at=_shaTinTerrainOrigin+new Vector2(x,z)*_shaTinTerrainStep;
            if(polygon.Contains(at))samples.Add(_shaTinSurvey[z*_shaTinTerrainColumns+x]);
        }
        if(samples.Count==0)throw new InvalidOperationException("The Sha Tin reservoir has no interior survey samples");
        samples.Sort();
        return ShaTinModelHeight(samples[samples.Count/2]);
    }

    private bool ShaTinCountryParkAt(Vector2 at)=>_shaTinCountryParks.Any(park=>park.Contains(at));
    private bool ShaTinRiverAt(Vector2 at)
    {
        foreach(var water in _shaTinWater)
            if(!water.IsReservoir && water.Polygon.Contains(at))return true;
        return false;
    }
    private bool ShaTinWaterAt(Vector2 at)=>_shaTinWater.Any(water=>water.Polygon.Contains(at));

    private Vector2I ShaTinWaterCell(Vector2 at)
    {
        var cell=(at-_shaTinTerrainOrigin)/_shaTinTerrainStep;
        return new(Mathf.FloorToInt(cell.X),Mathf.FloorToInt(cell.Y));
    }

    // Output rings use a as their origin to keep triangulation stable on the narrow bank fragments.
    private bool TryClipShaTinWaterTriangle(Vector2 a,Vector2 b,Vector2 c,out ShaTinWaterBody water,
        out Godot.Collections.Array<Vector2[]> dry)
    {
        water=null!;
        dry=null!;
        var low=a.Min(b).Min(c);var high=a.Max(b).Max(c);
        var bounds=new Rect2(low,high-low);
        foreach(var body in _shaTinWater)
        {
            if(!body.Polygon.Bounds.Intersects(bounds,true))continue;
            var first=ShaTinWaterCell(low);var last=ShaTinWaterCell(high);
            for(int z=first.Y;z<=last.Y;z++)for(int x=first.X;x<=last.X;x++)
                if(body.BoundaryCells.ContainsKey(new(x,z)))
                {
                    water=body;
                    dry=Geometry2D.ClipPolygons(new[]{Vector2.Zero,b-a,c-a},body.Outline.Select(at=>at-a).ToArray());
                    return true;
                }
            if(!body.Polygon.Contains((a+b+c)/3))continue;
            water=body;
            dry=new();
            return true;
        }
        return false;
    }

    private bool IsShaTinWaterBank(ShaTinWaterBody water,Vector2 a,Vector2 b)
    {
        if(!water.BoundaryCells.TryGetValue(ShaTinWaterCell((a+b)*.5f),out var edges))return false;
        const float toleranceSquared=ShaTinBankTolerance*ShaTinBankTolerance;
        foreach(var (from,to) in edges)
            if(a.DistanceSquaredTo(Geometry2D.GetClosestPointToSegment(a,from,to))<=toleranceSquared &&
               b.DistanceSquaredTo(Geometry2D.GetClosestPointToSegment(b,from,to))<=toleranceSquared)return true;
        return false;
    }

    private bool NearShaTinReservoir(Vector2 at,float distance)
    {
        var pad=Vector2.One*distance;
        var first=ShaTinWaterCell(at-pad);var last=ShaTinWaterCell(at+pad);
        foreach(var water in _shaTinWater)
        {
            if(!water.IsReservoir || !water.Polygon.Bounds.Grow(distance).HasPoint(at))continue;
            if(water.Polygon.Contains(at))return true;
            for(int z=first.Y;z<=last.Y;z++)for(int x=first.X;x<=last.X;x++)
                if(water.BoundaryCells.TryGetValue(new(x,z),out var edges))
                    foreach(var (a,b) in edges)
                        if(at.DistanceSquaredTo(Geometry2D.GetClosestPointToSegment(at,a,b))<distance*distance)return true;
        }
        return false;
    }

    private void BuildShaTinWater(ShaTinWaterBody body,ShaderMaterial material)
    {
        using var surface=new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        void AddPolygon(SurfaceTool tool,Vector2[] world,float height)
        {
            var origin=world[0];
            var indices=Geometry2D.TriangulatePolygon(world.Select(at=>at-origin).ToArray());
            if(indices.Length==0)throw new InvalidOperationException($"Cannot triangulate the surveyed {body.NodeName} outline");
            Vector3 Point(int index)=>new(world[index].X,height,world[index].Y);
            for(int i=0;i<indices.Length;i+=3)
            {
                var a=Point(indices[i]);var b=Point(indices[i+1]);var c=Point(indices[i+2]);
                if((b-a).Cross(c-a).Y>0)(b,c)=(c,b);
                Triangle(tool,a,b,c);
            }
        }
        AddPolygon(surface,body.Outline,body.SurfaceHeight);
        var water=surface.Commit();
        AddChild(new MeshInstance3D {Name=body.NodeName,Mesh=water,MaterialOverride=material,
            CastShadow=GeometryInstance3D.ShadowCastingSetting.Off});
        var start=_shaTinTerrainOrigin;
        var horizontal=new Vector2(_shaTinTerrainColumns-1,0)*_shaTinTerrainStep;
        var vertical=new Vector2(0,_shaTinTerrainRows-1)*_shaTinTerrainStep;
        using var bed=new SurfaceTool();
        bed.Begin(Mesh.PrimitiveType.Triangles);
        foreach(var part in Geometry2D.IntersectPolygons(body.Outline,new[]{start,start+horizontal,start+horizontal+vertical,start+vertical}))
            AddPolygon(bed,part,body.BedHeight);
        var support=new StaticBody3D {Name=body.NodeName+"Bed"};
        support.AddChild(new CollisionShape3D {Shape=bed.Commit().CreateTrimeshShape()});
        AddChild(support);
        if(body.IsReservoir)
            GD.Print($"ANTILA_SHA_TIN_RESERVOIR: {body.NodeName}; {water.SurfaceGetArrayLen(0)/3} faces at game height {body.SurfaceHeight:0.00} m");
        else GD.Print($"ANTILA_DISTRICT_WATER: {body.NodeName}, {water.SurfaceGetArrayLen(0)/3} visual faces");
    }

    private void CheckShaTinRiver(PhysicsDirectSpaceState3D space)
    {
        var water=GetNodeOrNull<MeshInstance3D>("ShingMunRiver")?.Mesh;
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
                (wet?(support?.Name!="ShingMunRiverBed" || MathF.Abs(hit["position"].AsVector3().Y-ShaTinRiverBedHeight)>.01f):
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

    private void CheckShaTinReservoirs(PhysicsDirectSpaceState3D space)
    {
        var probes=new[]{
            (Name:"ShaTinReservoir1103515611",Level:67.2f,Wet:new Vector2[]{new(-1073,-8596),new(-1200,-8640),new(-806,-8533)},Dry:new Vector2(-1090,-8535)),
            (Name:"ShaTinReservoir1103515610",Level:105.6f,Wet:new Vector2[]{new(-1520,-6741),new(-1428,-6900),new(-1391,-6946)},Dry:new Vector2(-1380,-6910)),
        };
        foreach(var (name,level,wet,dry) in probes)
        {
            var mesh=GetNodeOrNull<MeshInstance3D>(name)?.Mesh;
            if(mesh==null)throw new InvalidOperationException($"Missing surveyed reservoir {name}");
            var water=_shaTinWater.Single(body=>body.NodeName==name);
            var faces=mesh.GetFaces();
            if(faces.Length==0 || faces.Any(p=>Mathf.Abs(p.Y-level)>.01f))
                throw new InvalidOperationException($"Reservoir {name} misses its surveyed elevation");
            foreach(var at in wet.Append(dry))
            {
                bool submerged=at!=dry;
                using var ray=PhysicsRayQueryParameters3D.Create(new(at.X,level+40,at.Y),new(at.X,level-30,at.Y),1);
                using var hit=space.IntersectRay(ray);
                var support=hit.Count>0?hit["collider"].AsGodotObject() as Node:null;
                if(water.Polygon.Contains(at)!=submerged || ShaTinWaterCovers(faces,at)!=submerged ||
                    (submerged?(support?.Name!=name+"Bed" || Mathf.Abs(hit["position"].AsVector3().Y-water.BedHeight)>.01f):
                        support?.GetParent()?.Name!="ShaTinCountrysideGround"))
                    throw new InvalidOperationException($"Reservoir water or terrain support fails at {at}");
            }
        }
        GD.Print("ANTILA_SHA_TIN_RESERVOIRS_OK: two surveyed levels, six water and bed probes, and two dry banks");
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
            if(!bounds.Intersects(_shaTinLandscapeBounds))return;
            AddHarbourSceneryBounds(streetIndex,bounds,streets.Count);
            streets.Add((a,b,width));
        }
        foreach(var road in HarbourRoads.Where(road=>!road.Tunnel))
            for(int i=1;i<road.Points.Count;i++)RecordStreet(road.Points[i-1],road.Points[i],road.Width);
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
