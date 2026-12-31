using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

public partial class Main
{
    // At the 50 m streaming cadence this leaves four steps between loading and eviction.
    private const float BuildingLoadRadius=700, BuildingKeepRadius=900;
    // Soft cap for speculative detail and the trailing cache. A dense district
    // can exceed it for required visual and collision geometry.
    private const int BuildingVertexBudget=1_800_000;
    private int _buildingVertices;
    private bool _buildingWork;
    private Vector3 _buildingAhead;
    private const string InfillBuildingSource="kowloon-infill-buildings";
    private const string InfillBuildingPath="res://Assets/Models/"+InfillBuildingSource+".glb";
    private const string AreaBuildingLayout="kowloon-area-layout";
    private const string AreaBuildingSource="kowloon-area-buildings";
    private const string AreaBuildingPath="res://Assets/Models/"+AreaBuildingSource+".glb";
    private const string BuildingChunkPath="res://Assets/Models/BuildingChunks/";
    private sealed class BuildingChunk
    {
        public string Id="",Path="",Source="";
        public Rect2 Bounds;
        public MeshInstance3D Proxy=null!;
        public Node3D? Instance;
        public Task<PackedScene>? Pending;
        public int Vertices;
        public readonly List<Resource> Resources=new();
    }
    private readonly List<BuildingChunk> _buildingChunks=new();
    private readonly Dictionary<string,Texture2D> _buildingTextures=new();
    private Vector3 _buildingFocus=new(float.PositiveInfinity,0,0);
    private bool _buildingStreamingCheck;

    private static float BuildingDistanceSquared(Rect2 bounds,Vector3 position)
    {
        float x=Mathf.Max(bounds.Position.X-position.X,Mathf.Max(0,position.X-bounds.End.X));
        float z=Mathf.Max(bounds.Position.Y-position.Z,Mathf.Max(0,position.Z-bounds.End.Y));
        return x*x+z*z;
    }

    private static void CheckBuildingPack(JsonElement[] sources,JsonElement[] rows,HashSet<string> cells,
        string sourceName,string sourcePath,string title)
    {
        string proxyPath=BuildingChunkPath+sourceName+"-proxy.glb";
        var cohorts=sources.Where(source=>source.GetProperty("path").GetString()==sourcePath).ToArray();
        var chunks=rows.Where(row=>row.GetProperty("source").GetString()==sourceName).ToArray();
        void Fail()=>throw new Exception(title+" building pack does not match the active map; regenerate and import the building chunks");
        if(cells.Count==0 || cohorts.Length!=1 || cohorts[0].GetProperty("proxy").GetString()!=proxyPath ||
            chunks.Length!=cells.Count || !ResourceLoader.Exists(proxyPath,"PackedScene"))Fail();
        string prefix=sourceName+"-District_";
        foreach(var chunk in chunks)
        {
            string id=chunk.GetProperty("id").GetString()!;
            if(!id.StartsWith(prefix,StringComparison.Ordinal) || !cells.Remove(id[prefix.Length..]) ||
                chunk.GetProperty("proxy_name").GetString()!="Proxy_"+id[prefix.Length..] ||
                chunk.GetProperty("path").GetString()!=BuildingChunkPath+id+".glb" ||
                !ResourceLoader.Exists(BuildingChunkPath+id+".glb","PackedScene"))Fail();
        }
    }

    private void BuildBuildingStreaming(HashSet<string> infillCells,HashSet<string> areaCells)
    {
        using var manifest=JsonDocument.Parse(FileAccess.GetFileAsString("res://Data/building-chunks.json"));
        if(manifest.RootElement.GetProperty("version").GetInt32()!=1)throw new Exception("Unsupported building chunk manifest");
        var manifestSources=manifest.RootElement.GetProperty("sources");
        var manifestRows=manifest.RootElement.GetProperty("chunks");
        if(HasKowloonArea && !HasKowloonAreaBuildings &&
            (FileAccess.FileExists($"res://Data/{AreaBuildingLayout}.json") ||
             FileAccess.FileExists(AreaBuildingPath) ||
             manifestSources.EnumerateArray().Any(source=>source.GetProperty("path").GetString()==AreaBuildingPath) ||
             manifestRows.EnumerateArray().Any(row=>row.GetProperty("source").GetString()==AreaBuildingSource)))
            throw new Exception("Kowloon area building assets do not match the active road-only edition");
        var sources=manifestSources.EnumerateArray().Where(source=>
            (HasKowloonInfill || source.GetProperty("path").GetString()!=InfillBuildingPath) &&
            (HasKowloonAreaBuildings || source.GetProperty("path").GetString()!=AreaBuildingPath)).ToArray();
        var rows=manifestRows.EnumerateArray().Where(row=>
            (HasKowloonInfill || row.GetProperty("source").GetString()!=InfillBuildingSource) &&
            (HasKowloonAreaBuildings || row.GetProperty("source").GetString()!=AreaBuildingSource)).ToArray();
        if(HasKowloonInfill)CheckBuildingPack(sources,rows,infillCells,InfillBuildingSource,InfillBuildingPath,"Kowloon infill");
        if(HasKowloonAreaBuildings)CheckBuildingPack(sources,rows,areaCells,AreaBuildingSource,AreaBuildingPath,"Kowloon area");
        var packs=sources.ToDictionary(s=>System.IO.Path.GetFileNameWithoutExtension(s.GetProperty("path").GetString()!),
            s=>s.GetProperty("proxy").GetString()!);
        var proxies=new Dictionary<string,Dictionary<string,MeshInstance3D>>();
        var skylineShader=GD.Load<Shader>("res://Assets/Materials/skyline.gdshader");
        var skylineMaterials=new Dictionary<(Color,float),ShaderMaterial>();
        int compacted=0,verticesSaved=0;
        foreach(var row in rows)
        {
            var min=row.GetProperty("min");var max=row.GetProperty("max");
            var chunk=new BuildingChunk {Id=row.GetProperty("id").GetString()!,Path=row.GetProperty("path").GetString()!,Source=row.GetProperty("source").GetString()!,
                Vertices=row.GetProperty("visual_vertices").GetInt32()+row.GetProperty("collision_vertices").GetInt32(),
                Bounds=new Rect2(new Vector2(min[0].GetSingle(),min[2].GetSingle()),new Vector2(max[0].GetSingle()-min[0].GetSingle(),max[2].GetSingle()-min[2].GetSingle()))};
            // Open each skyline the first time we need it. Compact its meshes
            // before opening the next pack so the full originals never pile up.
            if(!proxies.TryGetValue(chunk.Source,out var cells))
            {
                using var scene=GD.Load<PackedScene>(packs[chunk.Source]);
                var model=scene.Instantiate<Node3D>();_city.AddChild(model);
                cells=model.FindChildren("*","MeshInstance3D",true,false).Cast<MeshInstance3D>().ToDictionary(m=>m.Name.ToString());
                proxies.Add(chunk.Source,cells);
            }
            // Godot's glTF importer replaces Blender's .001 suffix separator with an underscore.
            chunk.Proxy=cells[row.GetProperty("proxy_name").GetString()!.Replace('.','_')];
            SeatShaTinBuildingMesh(chunk.Id,chunk.Proxy);
            CutBuildingPassages(chunk.Proxy);
            // Raised hillside lots keep their own geometry but share the same skyline shading as the flat city.
            if(chunk.Proxy.Mesh is ArrayMesh original && original.GetSurfaceCount()==1 &&
                original.SurfaceGetMaterial(0) is StandardMaterial3D {ResourceName:"Proxy neutral concrete",AlbedoTexture:null} material)
            {
                var key=(material.AlbedoColor,material.Roughness);
                if(!skylineMaterials.TryGetValue(key,out var skyline))
                {
                    skylineMaterials[key]=skyline=new ShaderMaterial {Shader=skylineShader};
                    skyline.SetShaderParameter("concrete",material.AlbedoColor);
                    skyline.SetShaderParameter("roughness",material.Roughness);
                }
                chunk.Proxy.MaterialOverride=skyline;
                // Where Godot already welded a matching shadow mesh, use its shared corners for drawing too.
                if(original.ShadowMesh is ArrayMesh compact && compact.GetSurfaceCount()==1 &&
                    original.SurfaceGetArrayIndexLen(0)>0 && original.SurfaceGetArrayIndexLen(0)==compact.SurfaceGetArrayIndexLen(0))
                {
                    verticesSaved+=original.SurfaceGetArrayLen(0)-compact.SurfaceGetArrayLen(0);
                    chunk.Proxy.Mesh=compact;
                    original.Dispose();
                    compacted++;
                }
            }
            _buildingChunks.Add(chunk);
        }
        if(SelfTest && (compacted==0 || verticesSaved<=0))throw new Exception("Skyline import lost its shared-corner meshes");
        GD.Print($"ANTILA_SKYLINE: {compacted}/{rows.Length} compact meshes, {verticesSaved} fewer render vertices");
        int expected=rows.Length;
        if(expected==0 || proxies.Count!=sources.Length || _buildingChunks.Count!=expected ||
            _buildingChunks.Select(c=>c.Id).Distinct().Count()!=expected || proxies.Sum(p=>p.Value.Count)!=expected ||
            _buildingChunks.Select(c=>c.Proxy.GetInstanceId()).Distinct().Count()!=expected)
            throw new Exception("Building chunk/proxy inventory changed; regenerate and validate the manifest");
    }

    private void InstantiateBuilding(BuildingChunk chunk,PackedScene scene)
    {
        var model=scene.Instantiate<Node3D>();
        chunk.Instance=model;_city.AddChild(model);
        _buildingVertices+=chunk.Vertices;
        foreach(var mesh in model.FindChildren("*","MeshInstance3D",true,false).Cast<MeshInstance3D>())
        {
            bool collision=mesh.Name.ToString().StartsWith("Collision");
            SeatShaTinBuildingMesh(chunk.Id,mesh,collision);
            CutBuildingPassages(mesh);
            var geometry=mesh.Mesh;
            if(collision)
            {
                mesh.Visible=false;
                if(geometry.GetSurfaceCount()>0)
                {
                    var shape=geometry.CreateTrimeshShape();chunk.Resources.Add(shape);
                    var body=new StaticBody3D();mesh.AddChild(body);body.AddChild(new CollisionShape3D {Shape=shape});
                }
                mesh.Mesh=null!;geometry.Dispose();
            }
            else
            {
                chunk.Resources.Add(geometry);
                for(int i=0;i<geometry.GetSurfaceCount();i++)
                    if(geometry.SurfaceGetMaterial(i) is StandardMaterial3D material)
                    {
                        chunk.Resources.Add(material);
                        material.AlbedoColor=material.ResourceName switch {
                            "CSDI_facade_1"=>new(.82f,.88f,.88f),"CSDI_facade_2"=>new(1,.91f,.79f),
                            "CSDI_facade_3"=>new(.86f,.91f,.86f),_=>material.AlbedoColor};
                        string family=material.ResourceName.StartsWith("CSDI_facade_")?"facade":material.ResourceName.StartsWith("CSDI_shopfront_variety")?"variety":material.ResourceName.StartsWith("CSDI_shopfront")?"shopfront":"";
                        if(family!="" && material.AlbedoTexture is Texture2D texture)
                        {
                            if(_buildingTextures.TryGetValue(family,out var shared))
                            {
                                material.AlbedoTexture=shared;
                                if(texture.GetInstanceId()!=shared.GetInstanceId())texture.Dispose();
                            }
                            else _buildingTextures[family]=texture;
                        }
                    }
            }
        }
        chunk.Proxy.Visible=false;
    }

    private void ReleaseBuilding(BuildingChunk chunk)
    {
        if(chunk.Instance==null)return;
        chunk.Instance.Free();chunk.Instance=null;
        _buildingVertices-=chunk.Vertices;
        foreach(var resource in chunk.Resources.DistinctBy(r=>r.GetInstanceId()).ToArray())resource.Dispose();
        chunk.Resources.Clear();chunk.Proxy.Visible=true;
    }

    // In Godot 4.6.2 the threaded status can become "loaded" before the
    // worker drops its final token. Collecting it then can pin the resource.
    // A synchronous load on a .NET worker completes before we take ownership.
    // Only the main thread instantiates scenes or changes the live world.
    private static Task<T> LoadInBackground<T>(string path) where T:Resource=>
        Task.Run(()=>ResourceLoader.Load<T>(path));

    private static T? TakeLoad<T>(ref Task<T>? pending) where T:Resource
    {
        var request=pending;
        pending=null;
        if(request==null)return null;
        // Ordinary prefetch takes only finished tasks. On a jump or shutdown,
        // service pending render commands while waiting, as Godot does in
        // ResourceLoader::_ensure_load_progress for single-threaded rendering.
        while(!request.IsCompleted && !request.Wait(1))RenderingServer.ForceSync();
        return request.GetAwaiter().GetResult();
    }

    private void FinishBuildingRequest(BuildingChunk chunk,Vector3 position)
    {
        using var scene=TakeLoad(ref chunk.Pending)??throw new Exception("Could not load building chunk "+chunk.Id);
        if(chunk.Instance==null && BuildingDistanceSquared(chunk.Bounds,position)<=BuildingKeepRadius*BuildingKeepRadius)
            InstantiateBuilding(chunk,scene);
    }

    // Teleports prepare real collision before ResetAt moves the bus; obsolete requests never instantiate at the old destination.
    private void EnsureBuildingsAt(Vector3 position)
    {
        foreach(var chunk in _buildingChunks)
            if(BuildingDistanceSquared(chunk.Bounds,position)>BuildingKeepRadius*BuildingKeepRadius)ReleaseBuilding(chunk);
        foreach(var chunk in _buildingChunks.Where(c=>c.Pending!=null))FinishBuildingRequest(chunk,position);
        foreach(var chunk in _buildingChunks)
            if(chunk.Instance==null && BuildingDistanceSquared(chunk.Bounds,position)<=BuildingLoadRadius*BuildingLoadRadius)
            {
                using var scene=GD.Load<PackedScene>(chunk.Path);
                InstantiateBuilding(chunk,scene);
            }
        _buildingFocus=_buildingAhead=position;
        TrimBuildingCache(position,int.MaxValue);
    }

    private void TrimBuildingCache(Vector3 position,int budget)
    {
        _buildingWork=false;
        foreach(var chunk in _buildingChunks.Where(c=>c.Instance!=null)
            .OrderByDescending(c=>BuildingDistanceSquared(c.Bounds,position)))
        {
            float distance=BuildingDistanceSquared(chunk.Bounds,position);
            if(distance<=BuildingLoadRadius*BuildingLoadRadius ||
                distance<=BuildingKeepRadius*BuildingKeepRadius && _buildingVertices<=BuildingVertexBudget)break;
            if(budget--==0){_buildingWork=true;break;}
            ReleaseBuilding(chunk);
        }
    }

    private bool PrepareBuildingProbe(Vector3 position)
    {
        if(!_buildingChunks.Any(c=>c.Instance==null && BuildingDistanceSquared(c.Bounds,position)<=32*32) &&
            !_roads.Cells.Any(c=>c.Live==null && BuildingDistanceSquared(c.Bounds,position)<=32*32))return false;
        PrepareWorldAt(position);return true;
    }

    private void UpdateBuildingStreaming(Vector3 position,Vector3 ahead)
    {
        bool headless=DisplayServer.GetName()=="headless";
        int completed=0;
        foreach(var chunk in _buildingChunks.Where(c=>c.Pending?.IsCompleted==true))
        {
            FinishBuildingRequest(chunk,position);
            if(++completed==2)break;
        }
        // A failed/slow background load must never let physics outrun the collision window.
        if(_buildingChunks.Any(c=>c.Instance==null && BuildingDistanceSquared(c.Bounds,position)<250*250))EnsureBuildingsAt(position);
        if(_buildingFocus.DistanceSquaredTo(position)<50*50 && _buildingAhead.DistanceSquaredTo(ahead)<50*50 &&
            completed==0 && !_buildingWork)return;
        _buildingFocus=position;_buildingAhead=ahead;
        TrimBuildingCache(position,4);
        int pending=0,planned=_buildingVertices;
        foreach(var chunk in _buildingChunks)
            if(chunk.Pending!=null){pending++;planned+=chunk.Vertices;}
        const float radius2=BuildingLoadRadius*BuildingLoadRadius;
        // Fill the real window first. Only spend spare capacity on the road ahead.
        var nearby=_buildingChunks.Where(c=>c.Instance==null && c.Pending==null)
            .Select(c=>(Chunk:c,Here:BuildingDistanceSquared(c.Bounds,position),Ahead:BuildingDistanceSquared(c.Bounds,ahead)))
            .Where(c=>c.Here<=radius2 || c.Ahead<=radius2)
            .OrderBy(c=>c.Here<=radius2?c.Here:radius2+c.Ahead);
        foreach(var (chunk,here,_) in nearby)
        {
            if(here>radius2 && planned+chunk.Vertices>BuildingVertexBudget)continue;
            if(headless)
            {
                // shortcut: Godot 4.6.2 dummy mesh RIDs race threaded loads; recheck after an engine upgrade.
                if(completed==2){_buildingWork=true;break;}
                using var scene=GD.Load<PackedScene>(chunk.Path);
                InstantiateBuilding(chunk,scene);
                completed++;
                if(_buildingVertices>BuildingVertexBudget)_buildingWork=true;
            }
            else
            {
                if(pending>=8)break;
                chunk.Pending=LoadInBackground<PackedScene>(chunk.Path);
                pending++;
            }
            planned+=chunk.Vertices;
        }
    }

    public override void _ExitTree()
    {
        // Join outstanding work before Godot frees this scene.
        TakeLoad(ref _districtRequest)?.Dispose();
        foreach(var chunk in _buildingChunks)
        {
            if(chunk.Pending!=null)TakeLoad(ref chunk.Pending)?.Dispose();
            ReleaseBuilding(chunk);
        }
        _buildingChunks.Clear();
        foreach(var texture in _buildingTextures.Values)texture.Dispose();
        _buildingTextures.Clear();
    }
}
