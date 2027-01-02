using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

public partial class Main
{
    public Rect2 HarbourBounds,IslandBounds,KowloonNorthBounds;
    public Vector2[] KowloonEastLand = Array.Empty<Vector2>();
    public Vector2[] KowloonWestLand = Array.Empty<Vector2>();
    public Vector2[] IslandLand = Array.Empty<Vector2>();
    private Vector2[] _kwunTongTownLand=Array.Empty<Vector2>();
    private MeshInstance3D? _harbourWater;
    public readonly List<Vector2[]> KowloonCoastline = new();
    public readonly List<Vector2[]> IslandCoastline = new();
    private readonly List<Vector2[]> _kowloonBoundary = new();
    private readonly List<(Vector3 Position,float Radius)> _islandDetails = new();
    private readonly int[] _harbourDistrictTrees=new int[11],_harbourDistrictLamps=new int[11],_harbourDistrictPeople=new int[11];
    private (int Trees,int Lamps,int People,int Kiosks) _harbourSceneryCounts;
    private (int Trees,int Lamps,int People,int Kiosks)? _harbourSceneryBeforeLocal;
    private const string ShamShuiPoWaterfrontAreaName="Sham Shui Po waterfront";
    private const string ShamShuiPoLocalAreaName="Sham Shui Po local connections";
    private (string Name,string[] SourceIds,string[][] Connections) ShamShuiPoWaterfrontArea=>
        _kowloonAreas.FirstOrDefault(area=>area.Name==ShamShuiPoWaterfrontAreaName);
    private string[] BeaconHillRoadIds=>_kowloonAreas.FirstOrDefault(area=>area.Name==BeaconHillAreaName).SourceIds??Array.Empty<string>();
    private string[] ShamShuiPoLocalRoadIds=>_kowloonAreas.FirstOrDefault(area=>area.Name==ShamShuiPoLocalAreaName).SourceIds??Array.Empty<string>();
    private IEnumerable<string> ChingCheungSceneryRoadIds=>
        (_kowloonAreas.FirstOrDefault(area=>area.Name==ChingCheungAreaName).SourceIds??Array.Empty<string>()).Union(_chingCheungModelDeckIds);
    public bool HarbourDrive;
    public readonly List<(string Name,bool Tunnel,bool Elevated,float Width,List<Vector3> Points)> HarbourRoads = new();
    private readonly List<(string Name,List<Vector3> Points)> _harbourRoutes = new();
    private Node3D _harbour = null!;
    private MeshInstance3D[] _vehicleMeshes = Array.Empty<MeshInstance3D>();
    private ShaderMaterial _harbourPaint = null!;
    private readonly List<Vector2[]> _harbourPaving = new();
    private Vector3 _streetLookupPosition;
    private Vector2 _streetLookupHeading;
    private string? _streetName;
    private const float StreetSearchMargin=32;
    private readonly Dictionary<long,List<int>> _streetRoadsByCell=new();
    private Aabb[] _streetRoadBounds=Array.Empty<Aabb>();

    private const float HarbourSceneryCellSize=128f;
    private static long HarbourSceneryCellKey(int x,int z)=>((long)x<<32)|(uint)z;
    private static long HarbourSceneryCellKey(Vector2 p)=>HarbourSceneryCellKey(Mathf.FloorToInt(p.X/HarbourSceneryCellSize),Mathf.FloorToInt(p.Y/HarbourSceneryCellSize));
    private static void AddHarbourSceneryBounds(Dictionary<long,List<int>> index,Rect2 bounds,int id)
    {
        int x0=Mathf.FloorToInt(bounds.Position.X/HarbourSceneryCellSize),z0=Mathf.FloorToInt(bounds.Position.Y/HarbourSceneryCellSize);
        int x1=Mathf.FloorToInt(bounds.End.X/HarbourSceneryCellSize),z1=Mathf.FloorToInt(bounds.End.Y/HarbourSceneryCellSize);
        for(int z=z0;z<=z1;z++)for(int x=x0;x<=x1;x++)
        {
            long key=HarbourSceneryCellKey(x,z);
            if(!index.TryGetValue(key,out var ids))index[key]=ids=new List<int>();
            ids.Add(id);
        }
    }

    private const float BusEnvelopeWidth=2.48f,BusEnvelopeLength=10.55f,BusLaneEdgeMargin=.25f;
    private const float GuidedDriveEndTolerance=8;
    private static float MaxBusLaneOffset(float width)
        =>Mathf.Max(0,width/2-BusEnvelopeWidth/2-BusLaneEdgeMargin);
    private static float ClampBusLaneOffset(float offset,float width)
        =>Mathf.Sign(offset)*Mathf.Min(Mathf.Abs(offset),MaxBusLaneOffset(width));
    private static float BusLaneCenterOffset(float width,bool elevated)
        =>ClampBusLaneOffset(elevated?1.4f:1.8f,width);
    private static float[] BusEnvelopeOffsets(float width,bool elevated)
    {var lane=BusLaneCenterOffset(width,elevated);return new[]{-lane,0,lane};}

    private Dictionary<Vector3,(float Width,bool Elevated)> RouteLaneData(int routeIndex)
        =>SourceLaneData(_harbourRouteSources[routeIndex]);

    private Dictionary<Vector3,(float Width,bool Elevated)> SourceLaneData(string[] ids)
    {
        var result=new Dictionary<Vector3,(float,bool)>();
        foreach(var signedId in ids)
        {
            var road=HarbourRoads[_harbourRoadIndex[signedId.TrimStart('-')]];
            var points=signedId.StartsWith('-')?road.Points.AsEnumerable().Reverse():road.Points;
            foreach(var point in points)result[point]=(road.Width,road.Elevated);
        }
        return result;
    }

    private const string RuntimeHarbourPath="res://Data/cross-harbour-runtime.json";

    private static bool IsFullWongTaiSinDistrict(JsonElement harbour)
        =>harbour.GetProperty("metadata").TryGetProperty("wong_tai_sin_network_sections",out _);

    private void CheckHarbourRuntimeData()
    {
        if(!FileAccess.FileExists(RuntimeHarbourPath))throw new Exception("Missing harbour runtime export; run Tools/export_runtime_harbour.py");
        using var source=JsonDocument.Parse(FileAccess.GetFileAsString("res://Data/cross-harbour.json"));
        using var runtime=JsonDocument.Parse(FileAccess.GetFileAsString(RuntimeHarbourPath));
        var names=new HashSet<string>(StringComparer.Ordinal);
        int fields=0;
        foreach(var property in source.RootElement.EnumerateObject())
        {
            if(!names.Add(property.Name))
                throw new Exception("Canonical harbour data repeats field: "+property.Name);
            if(property.Name is "surface_triangles" or "ground_triangles" or "water_triangles")continue;
            if(!runtime.RootElement.TryGetProperty(property.Name,out var actual) ||
                (actual.GetRawText()!=property.Value.GetRawText() &&
                 JsonSerializer.Serialize(actual)!=JsonSerializer.Serialize(property.Value)))
                throw new Exception("Harbour runtime export differs from canonical field: "+property.Name);
            fields++;
        }
        if(runtime.RootElement.EnumerateObject().Count()!=fields)throw new Exception("Harbour runtime export contains extra fields or authoring triangles");
        if(IsFullWongTaiSinDistrict(runtime.RootElement))RequireWongTaiSinRelief();
        GD.Print($"ANTILA_HARBOUR_RUNTIME_DATA_OK: {fields} fields match canonical data; authoring triangles omitted");
    }

    private string[] _tubeIds=Array.Empty<string>();

    private void LoadHarbourMap()
    {
        if(!FileAccess.FileExists(RuntimeHarbourPath))throw new Exception("Missing harbour runtime export: "+RuntimeHarbourPath+"; run Tools/export_runtime_harbour.py");
        var baseRuntime=FileAccess.GetFileAsBytes(RuntimeHarbourPath);
        using var doc=JsonDocument.Parse(baseRuntime);
        var root=doc.RootElement;var b=root.GetProperty("bounds");
        var island=root.GetProperty("island_bounds");IslandBounds=new(island[0].GetSingle(),island[1].GetSingle(),island[2].GetSingle()-island[0].GetSingle(),island[3].GetSingle()-island[1].GetSingle());
        var north=root.GetProperty("kowloon_north_bounds");KowloonNorthBounds=new(north[0].GetSingle(),north[1].GetSingle(),north[2].GetSingle()-north[0].GetSingle(),north[3].GetSingle()-north[1].GetSingle());
        Vector2[] FlatPoints(JsonElement row)=>row.EnumerateArray().Select(p=>new Vector2(p[0].GetSingle(),p[1].GetSingle())).ToArray();
        KowloonEastLand=FlatPoints(root.GetProperty("kowloon_east_land").GetProperty("coordinates")[0]);
        KowloonWestLand=FlatPoints(root.GetProperty("kowloon_west_land").GetProperty("coordinates")[0]);
        IslandLand=FlatPoints(root.GetProperty("island_land").GetProperty("coordinates")[0]);
        foreach(var line in root.GetProperty("kowloon_coastline").EnumerateArray())KowloonCoastline.Add(FlatPoints(line));
        foreach(var line in root.GetProperty("kowloon_boundary").EnumerateArray())_kowloonBoundary.Add(FlatPoints(line));
        foreach(var line in root.GetProperty("island_coastline").EnumerateArray())IslandCoastline.Add(FlatPoints(line));
        var sourcedPaving=root.GetProperty("harbour_paving_triangles");
        if(sourcedPaving.GetArrayLength()==0)throw new Exception("Surveyed harbour deck paving is missing from runtime data");
        foreach(var triangle in sourcedPaving.EnumerateArray())
        {
            var points=FlatPoints(triangle);
            if(points.Length!=3)throw new Exception("Surveyed harbour paving entries must be triangles");
            _harbourPaving.Add(points);
        }
        HarbourBounds=new(b[0].GetSingle(),b[1].GetSingle(),b[2].GetSingle()-b[0].GetSingle(),b[3].GetSingle()-b[1].GetSingle());
        List<Vector3> Points(JsonElement row)=>row.GetProperty("points").EnumerateArray().Select(p=>new Vector3(p[0].GetSingle(),p[1].GetSingle(),p[2].GetSingle())).ToList();
        foreach(var road in root.GetProperty("roads").EnumerateArray())
        {
            _harbourRoadIndex[road.GetProperty("id").GetString()!]=HarbourRoads.Count;
            HarbourRoads.Add((road.GetProperty("name").GetString()!,road.GetProperty("tunnel").GetBoolean(),road.GetProperty("elevated").GetBoolean(),road.GetProperty("width").GetSingle(),Points(road)));
        }
        foreach(var route in root.GetProperty("routes").EnumerateArray())
        {
            _harbourRoutes.Add((route.GetProperty("name").GetString()!,Points(route)));
            _harbourRouteSources.Add(route.GetProperty("source_ids").EnumerateArray().Select(id=>id.GetString()!).ToArray());
        }
        HasShamShuiPoWaterfront=root.GetProperty("metadata").TryGetProperty("sham_shui_po_waterfront",out _);
        HasWongTaiSinConnections=root.GetProperty("metadata").TryGetProperty("wong_tai_sin_connections",out _);
        HasKwunTongStarter=root.GetProperty("metadata").TryGetProperty("kwun_tong_corridor",out var kwunTong);
        if(HasKwunTongStarter && kwunTong.ValueKind==JsonValueKind.Object &&
            kwunTong.TryGetProperty("return_source_ids",out var returnIds) && returnIds.ValueKind==JsonValueKind.Array)
            _kwunTongReturnSourceIds=returnIds.EnumerateArray().Select(id=>id.GetString()!).ToArray();
        HasKwunTongTownCentre=root.GetProperty("metadata").TryGetProperty("kwun_tong_town_centre",out _);
        if(HasKwunTongTownCentre)
            _kwunTongTownLand=FlatPoints(root.GetProperty("kwun_tong_town_land").GetProperty("coordinates")[0]);
        LoadKowloonInfill(root.GetProperty("metadata"));
        LoadKowloonArea(baseRuntime);
        LoadNorthwestDriveRoutes(baseRuntime);
        LoadWestDrive(baseRuntime);
        LoadDriveDirections();
        BindAreaDrives();
        _fullWongTaiSinDistrict=IsFullWongTaiSinDistrict(root) || HasChoiHungDrive;
        if(SelfTest && _fullWongTaiSinDistrict)RequireWongTaiSinRelief();
        _tubeIds=root.GetProperty("tubes").EnumerateArray().Select(t=>t.GetProperty("model_source_ids")[0].GetString()!).ToArray();
        FitHarbourAlignments();
    }

    private MeshInstance3D BuildHarbour()
    {
        // This scene is instantiated once. Caching it would retain the original paint meshes after batching.
        using var harbourScene=GD.Load<PackedScene>("res://Assets/Models/cross-harbour.glb");
        _harbour=harbourScene.Instantiate<Node3D>();_harbour.Name="CrossHarbour";AddChild(_harbour);
        FitHarbourJunctions();
        if(_chingCheungModelDeckIds.Count>0)AttachChingCheungDecks();
        _harbourPaint=new ShaderMaterial {Shader=GD.Load<Shader>("res://Assets/Materials/harbour-paint.gdshader")};
        _harbourPaint.SetShaderParameter("map_origin",Map.Bounds.Position);_harbourPaint.SetShaderParameter("map_size",Map.Bounds.Size);
        var exterior=Formwork();
        var ceiling=Formwork();
        ceiling.AlbedoColor=new("969e9b");
        var deckRailMaterial=(StandardMaterial3D)exterior.Duplicate();
        deckRailMaterial.CullMode=BaseMaterial3D.CullModeEnum.Disabled;
        MeshInstance3D ground=null!;
        var requiredStructures=KowloonAreaStructureMeshes().ToHashSet(StringComparer.Ordinal);
        TrimKowloonBoundary();
        foreach(var mesh in _harbour.FindChildren("*","MeshInstance3D",true,false).Cast<MeshInstance3D>())
        {
            string name=mesh.Name;
            // The former map edge ran across the streets at Sheung Wan, Tin Hau and Happy Valley.
            if(HasHongKongIsland && name=="IslandBoundary"){mesh.Visible=false;continue;}
            bool deckRail=name.StartsWith("DeckRail",StringComparison.Ordinal);
            // Render layer 2 receives tunnel lamps/ambient, never direct sunlight past the shadow range.
            if((!name.StartsWith("Exterior") && _tubeIds.Any(id=>name.EndsWith("_"+id))) || IsKowloonAreaInteriorMesh(name))mesh.Layers=2;
            // A shared underpass floor runs from the daylight approach into the covered span.
            if(IsKowloonAreaUnderpassFloor(name))mesh.Layers=3;
            if(name.StartsWith("Ceiling"))
            {
                mesh.CastShadow=GeometryInstance3D.ShadowCastingSetting.DoubleSided;
                mesh.MaterialOverride=ceiling;
            }
            if(name=="HarbourGround")ground=mesh;
            if(name=="KowloonBoundary")mesh.Mesh=BuildKowloonBoundaryMesh();
            if(name is "HarbourGround" or "KowloonAreaGround")OpenGround(mesh);
            // The district draws its own land and water. The old sea at -2 m would
            // run across the open approaches to the two new harbour tunnels.
            if(name is "KwunTongTownBackdrop" or "HarbourWater")CutBackdrop(mesh);
            if(name=="KowloonAreaGround")
            {
                if(!_hasKowloonAreaTerrain || _kowloonAreaGround!=null || mesh.Mesh==null)
                    throw new Exception("Kowloon area ground mesh does not match the active terrain companion");
                _kowloonAreaGround=mesh;
            }
            if(requiredStructures.Remove(name) && mesh.Mesh==null)
                throw new Exception("Kowloon area structure mesh has no geometry: "+name);
            RegisterKowloonAreaCoveredApron(name,mesh);
            if(name=="RoadSurface")mesh.Visible=false;
            if(name=="HarbourWater")
            {
                _harbourWater=mesh;
                mesh.MaterialOverride=new ShaderMaterial {Shader=GD.Load<Shader>("res://Assets/Materials/harbour-water.gdshader")};
            }
            if(name.StartsWith("Paint") && mesh.Layers==1)mesh.MaterialOverride=_harbourPaint;
            if(deckRail)mesh.MaterialOverride=deckRailMaterial;
            else if(name.StartsWith("Exterior") || name.StartsWith("Portal") || name.StartsWith("Deck") || name.EndsWith("Seawall") || name.EndsWith("Boundary"))mesh.MaterialOverride=exterior;
            if(name is "RoadSurface" or "HarbourWater" or "WongTaiSinNorthBackdrop" or "KwunTongTownBackdrop" || name.StartsWith("Paint") || name.StartsWith("Lamps") || name.StartsWith("Reflectors"))continue;
            if(name.StartsWith("Road_") || name.StartsWith("CoveredRoad_") || name.StartsWith("Deck"))
            {
                RegisterRoadCollision(mesh,deckRail,!name.StartsWith("Deck"));
                continue;
            }
            // Underpasses of the new districts run out below this shore and through these trench and tunnel walls.
            if(name=="KowloonSeawall" || name.StartsWith("TrenchWall") || name.StartsWith("TrenchCoping") || name.StartsWith("CoveredWall"))
                CutBuildingPassages(mesh,-.5f);
            var body=new StaticBody3D {Name="Solid"};mesh.AddChild(body);
            if(name is "HarbourGround" or "KowloonAreaGround")body.CollisionLayer|=BusController.GroundSurface;
            body.AddChild(new CollisionShape3D {Shape=mesh.Mesh.CreateTrimeshShape()});
        }
        if(_hasKowloonAreaTerrain && _kowloonAreaGround==null)
            throw new Exception("Kowloon area model is missing the reviewed ground mesh");
        if(requiredStructures.Count>0)
            throw new Exception("Kowloon area model is missing reviewed road structures: "+string.Join(", ",requiredStructures.Order()));
        foreach(var road in HarbourRoads.Take(RetainedHarbourRoadCount))
            if(road.Elevated && !road.Tunnel && road.Width>=5)FitDeck(road.Points,road.Width);
        foreach(var road in CanonicalHarbourTunnels())
        {
            FitTunnel(road.Points,road.Width);
            for(int i=6;i<road.Points.Count-6;i+=8)
                AddHarbourTunnelLight(road.Points[i]+Vector3.Up*4.7f);
        }
        BuildKowloonAreaTunnelLights();
        foreach(var (route,station,text) in new[]{
            (0,-1,"香港島  HONG KONG ISLAND\nCROSS-HARBOUR TUNNEL"),
            (2,-1,"九龍  KOWLOON\nCROSS-HARBOUR TUNNEL"),
            (0,14,"香港島  HONG KONG ISLAND\n↓  海底隧道  ↓")})
        {
            var line=_harbourRoutes[route].Points;
            int i=station<0?Math.Max(0,line.FindIndex(p=>p.Y<-.05f)-6):station;
            var at=line[i];var forward=line[i+1]-at;
            var sign=new Node3D {Position=at,Rotation=new(0,Mathf.Atan2(-forward.X,-forward.Z),0)};AddChild(sign);
            Box(sign,new(0,7.3f,0),new(13,2,.25f),"195b48");
            foreach(float x in new[]{-7f,7f})Box(sign,new(x,3.8f,0),new(.2f,7.6f,.2f),"a3aaa5");
            Label(sign,text,new(0,7.3f,.15f),.023f,40);
        }
        // iB1000 marks drainage works here within Urban Council Centenary Garden (DSD 4175CD).
        var worksSign=new Node3D {Name="CentenaryGardenWorks",Position=new(417.09f,0,-518.95f),Rotation=new(0,-1.86f,0)};
        AddChild(worksSign);
        Box(worksSign,new(0,2.25f,0),new(8.2f,2.35f,.18f),"4d4835");
        foreach(float x in new[]{-3.7f,3.7f})Box(worksSign,new(x,1.3f,0),new(.2f,2.6f,.2f),"a3aaa5");
        Label(worksSign,"市政局百週年紀念花園\nCENTENARY GARDEN\nDRAINAGE WORKS IN PROGRESS",new(0,2.25f,.11f),.012f,40);
        return ground;
    }

    // Run after ramp fitting and grade markings have finished editing individual dividers.
    private void BatchHarbourPaint()
    {
        var cells=new Dictionary<(int X,int Z),List<MeshInstance3D>>();
        int strips=0,batches=0,triangles=0;
        foreach(var strip in _harbour.GetChildren().OfType<MeshInstance3D>())
        {
            if(!strip.Name.ToString().StartsWith("Paint_",StringComparison.Ordinal) ||
                !strip.Visible || strip.MaterialOverride!=_harbourPaint || strip.GetChildCount()!=0 ||
                strip.Mesh is not ArrayMesh source || source.GetSurfaceCount()!=1 ||
                source.SurfaceGetPrimitiveType(0)!=Mesh.PrimitiveType.Triangles)continue;
            var center=strip.Transform*strip.GetAabb().GetCenter();
            var key=(Mathf.FloorToInt(center.X/384),Mathf.FloorToInt(center.Z/384));
            if(!cells.TryGetValue(key,out var group))cells[key]=group=new();
            group.Add(strip);
        }
        foreach(var group in cells.Values)
        {
            if(group.Count<2)continue;
            using var surface=new SurfaceTool();
            foreach(var strip in group)
                surface.AppendFrom(strip.Mesh,0,strip.Transform);
            using var mesh=surface.Commit();
            if(SelfTest)
            {
                var faces=mesh.GetFaces();
                int index=0;
                foreach(var strip in group)
                {
                    var transform=strip.Transform;
                    foreach(var vertex in strip.Mesh.GetFaces())
                        if(index>=faces.Length || !faces[index++].IsEqualApprox(transform*vertex))
                            throw new Exception("Harbour marking geometry changed during batching: "+strip.Name);
                }
                if(index!=faces.Length)throw new Exception("Harbour marking batch contains additional faces");
                triangles+=index/3;
            }
            RegisterPaint(mesh);
            foreach(var strip in group)strip.Free();
            strips+=group.Count;batches++;
        }
        if(SelfTest)
        {
            if(batches==0 || triangles==0)throw new Exception("Missing harbour road marking batches");
            GD.Print($"ANTILA_PAINT_BATCHES_OK: {strips} strips, {batches} batches, {triangles} matching triangles");
        }
    }

    private void AttachChingCheungDecks()
    {
        var prefixes=new[]{"Road_","DeckSoffit_","DeckLeft_","DeckRight_","DeckRailLeft_","DeckRailRight_","Paint_"};
        var junctionPrefixes=new[]{"Road_","DeckSoffit_","DeckFascia_","DeckRail_"};
        var expected=_chingCheungModelDeckIds.SelectMany(id=>prefixes.Select(prefix=>prefix+id))
            .Concat(_chingCheungModelJunctions.SelectMany(id=>junctionPrefixes.Select(prefix=>prefix+id))).ToHashSet(StringComparer.Ordinal);
        foreach(var mesh in _harbour.FindChildren("*","MeshInstance3D",true,false).Cast<MeshInstance3D>())
        {
            string name=mesh.Name;
            if(!expected.Contains(name))continue;
            if(!name.StartsWith("Paint_",StringComparison.Ordinal))
                throw new Exception("Harbour model duplicates the separate Ching Cheung deck: "+name);
            // The original flat approach was painted into the retained harbour model.
            mesh.Visible=false;
        }
        var model=InstantiateAsset("ching-cheung-road");
        var receipts=model.FindChildren("ChingCheungProfile_*","Node3D",true,false);
        if(receipts.Count!=1 || receipts[0].Name.ToString()!=_chingCheungProfileName)
        {
            model.Free();
            throw new Exception("Ching Cheung model does not match the compiled road profiles. Re-export ching-cheung-road.glb.");
        }
        var meshes=model.FindChildren("*","MeshInstance3D",true,false).Cast<MeshInstance3D>().ToArray();
        if(meshes.Length!=expected.Count || meshes.Any(mesh=>mesh.Mesh==null || mesh.Mesh.GetSurfaceCount()==0) ||
            !expected.SetEquals(meshes.Select(mesh=>mesh.Name.ToString())))
        {
            model.Free();
            throw new Exception("Ching Cheung model is missing a roadway, deck, rail or marking mesh. Re-export ching-cheung-road.glb.");
        }
        _harbour.AddChild(model);
        try{CheckChingCheungDeckGeometry(meshes,prefixes);}
        catch{model.Free();throw;}
    }

    private void CheckChingCheungDeckGeometry(MeshInstance3D[] meshes,string[] prefixes)
    {
        var byName=meshes.ToDictionary(mesh=>mesh.Name.ToString(),StringComparer.Ordinal);
        foreach(var mesh in meshes)
            if(!mesh.GlobalTransform.IsEqualApprox(Transform3D.Identity) || !mesh.IsVisibleInTree())
                throw new Exception("Ching Cheung model mesh is out of position: "+mesh.Name+". Re-export ching-cheung-road.glb.");
        var junctionFloors=_chingCheungModelJunctions.ToDictionary(name=>name,
            name=>new GradeMarkingFloor(byName["Road_"+name]),StringComparer.Ordinal);
        foreach(string id in _chingCheungModelDeckIds)
        {
            var road=HarbourRoads[_harbourRoadIndex[id]];
            var outline=new Aabb(road.Points[0],Vector3.Zero);
            foreach(var point in road.Points)outline=outline.Expand(point);
            // The exporter writes world coordinates into the vertices. Allow the road width,
            // ramp shoulders, and short miters in plan, and the slab and rail height vertically.
            float lateral=road.Width/2+1f;
            var margin=new Vector3(lateral,1f,lateral);
            var envelope=new Aabb(outline.Position-margin,outline.Size+margin*2);
            foreach(string prefix in prefixes)
            {
                var mesh=byName[prefix+id];
                if(!envelope.Encloses(mesh.GetAabb()))
                    throw new Exception("Ching Cheung model mesh is out of position: "+mesh.Name+". Re-export ching-cheung-road.glb.");
            }
            var floor=new GradeMarkingFloor(byName["Road_"+id]);
            for(int i=1;i<road.Points.Count;i++)
            {
                var midpoint=(road.Points[i-1]+road.Points[i])/2;
                if(!floor.TryPlace(midpoint,out _) &&
                    (!_kowloonAreaTrimmedSegments.TryGetValue((id,i-1),out var junction) ||
                     !junctionFloors[junction.Name].TryPlace(midpoint,out _)))
                    throw new Exception("Ching Cheung deck does not support its compiled roadway: "+id+". Re-export ching-cheung-road.glb.");
            }
        }
    }

    private readonly record struct LampPart(Vector3 Offset,BoxMesh Mesh,Material Material);
    private readonly List<(Vector3 At,BoxMesh Box)> _lampChecks=new();

    // Keep individual placements through the clearance pass. Only signs need a scene node afterwards.
    private void BatchStreetLamps(Dictionary<Node3D,List<LampPart>> lamps)
    {

        bool headless=DisplayServer.GetName()=="headless";
        var batches=new Dictionary<(int X,int Z,BoxMesh Mesh,Material Material),List<Transform3D>>();
        foreach(var (lamp,parts) in lamps)
        {
            if(!GodotObject.IsInstanceValid(lamp))continue;
            int x=Mathf.FloorToInt(lamp.Position.X/256),z=Mathf.FloorToInt(lamp.Position.Z/256);
            foreach(var part in parts)
            {
                var key=(x,z,part.Mesh,part.Material);
                if(!batches.TryGetValue(key,out var transforms))batches[key]=transforms=new();
                transforms.Add(lamp.Transform.TranslatedLocal(part.Offset));
            }
            if(lamp.GetChildCount()==0)lamp.Free();
        }
        foreach(var ((_,_,mesh,material),transforms) in batches)
        {
            var recipe=new SceneryBatch(mesh,transforms.ToArray(),1500,0,Material:material,Shadows:true);
            RegisterBatch(recipe);
            if(!SelfTest)continue;
            var group=recipe.Create();
            AddChild(group);
            using var batch=group.Multimesh;
            if(!group.IsVisibleInTree() || group.MaterialOverride!=material || batch.Mesh!=mesh || batch.InstanceCount!=transforms.Count)
                throw new Exception("Street lamp batch lost its geometry, material or visibility");
            // The dummy renderer discards transforms. Native checks also read back every rendered part.
            for(int i=0;i<transforms.Count;i++)
            {
                var pose=headless?transforms[i]:batch.GetInstanceTransform(i);
                if(!pose.IsEqualApprox(transforms[i]))throw new Exception("Street lamp transform changed during batching");
                _lampChecks.Add((group.ToGlobal(pose.Origin),mesh));
            }
            group.Free();
        }
        GD.Print($"ANTILA_STREET_LAMPS: {batches.Values.Sum(b=>b.Count)} parts in {batches.Count} batches");
    }

    // Lowest roads that pass clear over the older city's lamps and trees, and over its kiosks, with the depth of a deck.
    private const float DistrictLampTop=9.5f,DistrictKioskTop=3.5f;

    private IEnumerable<int> BuildHarbourScenery()
    {
        // shortcut: scenery margins stay at or below 3 m; widen these broad-phase pads if a larger clearance is added.
        var lotsByCell=new Dictionary<long,List<int>>();
        for(int i=0;i<_lots.Count;i++)AddHarbourSceneryBounds(lotsByCell,_lots[i].Bounds.Grow(3),i);
        var detailsByCell=new Dictionary<long,List<int>>();
        var roadSegments=new List<(Vector2 A,Vector2 B,float HalfWidth)>();var roadsByCell=new Dictionary<long,List<int>>();
        var beaconIndexes=BeaconHillRoadIds.Select(id=>_harbourRoadIndex[id]).ToHashSet();
        var beaconByCell=new Dictionary<long,List<int>>();
        var localIndexes=ShamShuiPoLocalRoadIds.Select(id=>_harbourRoadIndex[id]).ToHashSet();
        var localRoadsByCell=new Dictionary<long,List<int>>();
        var chingCheungIndexes=ChingCheungSceneryRoadIds.Select(id=>_harbourRoadIndex[id]).ToHashSet();
        var chingDeckIndexes=_chingCheungModelDeckIds.Select(id=>_harbourRoadIndex[id]).ToHashSet();
        var districtByCell=new Dictionary<long,List<int>>();var districtDecksByCell=new Dictionary<long,List<int>>();var chingCheungByCell=new Dictionary<long,List<int>>();
        var chingDecksByCell=new Dictionary<long,List<int>>();
        var chingDecks=new List<ChingDeckScenerySpan>();
        var displacedBeacon=new List<(int Index,Node3D Node,string Kind,int District)>();
        var displacedLocal=new List<(Vector3 Position,float Radius,Node3D Node,string Kind,int District)>();
        var chingCandidates=new List<(Vector3 Position,float Radius,Node3D Node,string Kind,int District,bool OnGrade)>();
        bool placingBeacon=false,placingLocal=false;
        void RegisterDetail(Vector3 p,float radius,Node3D? node,string kind,int district=-1,float yaw=0,float scale=1)
        {
            int id=_islandDetails.Count;_islandDetails.Add((p,radius));
            var at=new Vector2(p.X,p.Z);
            AddHarbourSceneryBounds(detailsByCell,new Rect2(at,Vector2.Zero).Grow(radius+4),id);
            bool beacon=!placingBeacon && beaconIndexes.Count>0 && !ClearRoads(at,radius,beaconByCell);
            bool local=!placingLocal && localIndexes.Count>0 && !ClearRoads(at,radius,localRoadsByCell);
            // District roads arrive after the retained layout: what stands on one, over its cut or up through its deck, goes.
            // The arm of a lamp reaches 2.1 m from its post.
            bool onGrade=!ClearRoads(at,Mathf.Min(radius,1.5f),districtByCell) ||
                kind is "lamp" or "street-tree" or "banyan" && !ClearRoads(at,kind=="lamp"?2.1f:1.5f,districtDecksByCell) ||
                chingCheungIndexes.Count>0 && !ClearRoads(at,radius,chingCheungByCell);
            bool ching=onGrade || chingDecksByCell.ContainsKey(HarbourSceneryCellKey(at));
            // Only the candidates for removal or exact flyover intersection need a live model here.
            if(node==null)
            {
                if(!beacon && !local && !ching){PlaceScenery(kind,p,yaw,Vector3.One*scale);return;}
                node=Asset(kind,p,yaw,Vector3.One*scale);
                foreach(var mesh in node.FindChildren("*","MeshInstance3D",true,false).Cast<MeshInstance3D>())
                    mesh.VisibilityRangeEnd=350;
            }
            if(beacon)displacedBeacon.Add((id,node,kind,district));
            if(local)displacedLocal.Add((p,radius,node,kind,district));
            if(ching)chingCandidates.Add((p,radius,node,kind,district,onGrade));
        }
        void IndexPlacedDetails()
        {
            detailsByCell.Clear();
            for(int i=0;i<_islandDetails.Count;i++)
            {
                var detail=_islandDetails[i];
                AddHarbourSceneryBounds(detailsByCell,new Rect2(new Vector2(detail.Position.X,detail.Position.Z),Vector2.Zero).Grow(detail.Radius+4),i);
            }
        }
        IndexPlacedDetails();
        var waterfrontByCell=new Dictionary<long,List<int>>();
        var waterfrontIds=ShamShuiPoWaterfrontArea.SourceIds??Array.Empty<string>();
        var waterfrontIndexes=waterfrontIds.Select(id=>_harbourRoadIndex[id]).ToHashSet();
        var signedStreets=_kowloonAreas.Where(area=>area.Name is BeaconHillAreaName or ShamShuiPoWaterfrontAreaName)
            .SelectMany(area=>area.Connections).SelectMany(path=>path);
        if(HasShamShuiPoWaterfrontStreets && HasStonecuttersDrive)
            signedStreets=signedStreets.Concat(_harbourRouteSources[StonecuttersDriveIndex]);
        if(_hasNativeWaterfrontDirections)
            signedStreets=signedStreets.Concat(StonecuttersLaiPoRoute()).Append("-TD_9002");
        var twoSidedSigns=signedStreets.Select(id=>_harbourRoadIndex[id.TrimStart('-')]).Concat(localIndexes).ToHashSet();
        void IndexRoad(List<Vector3> points,float halfWidth,Dictionary<long,List<int>> index)
        {
            for(int i=1;i<points.Count;i++)
            {
                var a=new Vector2(points[i-1].X,points[i-1].Z);var b=new Vector2(points[i].X,points[i].Z);
                int id=roadSegments.Count;roadSegments.Add((a,b,halfWidth));
                AddHarbourSceneryBounds(index,new Rect2(a,Vector2.Zero).Expand(b).Grow(halfWidth+3),id);
            }
        }
        for(int roadIndex=0;roadIndex<RetainedHarbourRoadCount;roadIndex++)
        {
            var road=HarbourRoads[roadIndex];
            if(chingCheungIndexes.Contains(roadIndex))
            {
                if(chingDeckIndexes.Contains(roadIndex))
                {
                    for(int i=1;i<road.Points.Count;i++)
                    {
                        var span=new ChingDeckScenerySpan(road.Points[i-1],road.Points[i],road.Width/2);
                        AddHarbourSceneryBounds(chingDecksByCell,span.Bounds.Grow(5),chingDecks.Count);
                        chingDecks.Add(span);
                    }
                }
                else IndexRoad(road.Points,road.Width/2,chingCheungByCell);
                // Keep the original approach's roadside placement sequence before removing the deck conflicts.
                if(_chingCheungPriorRoads.TryGetValue(roadIndex,out var previous))IndexRoad(previous.Points,6,roadsByCell);
                continue;
            }
            // Preserve legacy placement while reserving the full width of local additions.
            bool local=localIndexes.Contains(roadIndex);
            float halfWidth=local?road.Width/2:roadIndex>=_kowloonAreaRoadStart || _kowloonAreaReprofiledIndexes.Contains(roadIndex)?
                Mathf.Max(6,road.Width/2):6;
            var index=local?localRoadsByCell:beaconIndexes.Contains(roadIndex)?beaconByCell:
                waterfrontIndexes.Contains(roadIndex)?waterfrontByCell:roadsByCell;
            IndexRoad(road.Points,halfWidth,index);
        }
        foreach(int roadIndex in _districtVerges.Keys)
        {
            var road=HarbourRoads[roadIndex];
            bool bore=_districtBores.TryGetValue(roadIndex,out var lining);
            for(int i=1;i<road.Points.Count;i++)
                if(Mathf.Min(road.Points[i-1].Y,road.Points[i].Y) is var low && low<DistrictLampTop && !(bore && lining.Lines(i-1)))
                    IndexRoad(road.Points.GetRange(i-1,2),road.Width/2,low<DistrictKioskTop?districtByCell:districtDecksByCell);
        }
        var kowloonCoastSegments=new List<(Vector2 A,Vector2 B)>();var kowloonCoastByCell=new Dictionary<long,List<int>>();
        var islandCoastSegments=new List<(Vector2 A,Vector2 B)>();var islandCoastByCell=new Dictionary<long,List<int>>();
        void IndexCoastline(IEnumerable<Vector2[]> lines,List<(Vector2 A,Vector2 B)> segments,Dictionary<long,List<int>> index)
        {
            foreach(var line in lines)for(int i=1;i<line.Length;i++)
            {
                var a=line[i-1];var b=line[i];int id=segments.Count;segments.Add((a,b));
                AddHarbourSceneryBounds(index,new Rect2(a,Vector2.Zero).Expand(b).Grow(5),id);
            }
        }
        IndexCoastline(KowloonCoastline,kowloonCoastSegments,kowloonCoastByCell);
        IndexCoastline(IslandCoastline,islandCoastSegments,islandCoastByCell);
        bool CoastClear(Vector2 p,float clearance,List<(Vector2 A,Vector2 B)> segments,Dictionary<long,List<int>> index)
        {
            if(!index.TryGetValue(HarbourSceneryCellKey(p),out var candidates))return true;
            foreach(int id in candidates)
            {var segment=segments[id];if(p.DistanceTo(Geometry2D.GetClosestPointToSegment(p,segment.A,segment.B))<clearance)return false;}
            return true;
        }
        bool ClearLots(Vector2 p,float margin,bool precise=false)
        {
            if(!lotsByCell.TryGetValue(HarbourSceneryCellKey(p),out var candidates))return true;
            foreach(int id in candidates)
                if(_lots[id].Bounds.Grow(margin).HasPoint(p) && (!precise || InsideLot(p,_lots[id].Polygon,margin)))return false;
            return true;
        }
        bool ClearDetails(Vector3 p,float margin)
        {
            if(!detailsByCell.TryGetValue(HarbourSceneryCellKey(new(p.X,p.Z)),out var candidates))return true;
            foreach(int id in candidates)
            {var detail=_islandDetails[id];if(p.DistanceTo(detail.Position)<detail.Radius+margin+1)return false;}
            return true;
        }
        bool ClearRoads(Vector2 p,float margin,Dictionary<long,List<int>> index)
        {
            if(!index.TryGetValue(HarbourSceneryCellKey(p),out var candidates))return true;
            foreach(int id in candidates)
            {var segment=roadSegments[id];if(p.DistanceTo(Geometry2D.GetClosestPointToSegment(p,segment.A,segment.B))<segment.HalfWidth+margin)return false;}
            return true;
        }
        var parkReservations=_eastParkReservations.Concat(_kowloonAreaParkReservations).ToArray();
        bool ClearEasternReservations(Vector2 p,float margin)=>ClearOfParkReservations(p,margin,parkReservations);
        bool West(Vector3 p,float margin)=>!Map.Bounds.Grow(margin+2).HasPoint(new(p.X,p.Z)) && Geometry2D.IsPointInPolygon(new(p.X,p.Z),KowloonWestLand) &&
            CoastClear(new(p.X,p.Z),margin+2,kowloonCoastSegments,kowloonCoastByCell);
        bool ClearOfLandEdge(Vector2 p,Vector2[] land,float clearance)
        {
            for(int i=1;i<land.Length;i++)
                if(p.DistanceTo(Geometry2D.GetClosestPointToSegment(p,land[i-1],land[i]))<clearance)return false;
            return true;
        }
        bool TownCentre(Vector2 p,float clearance)=>_kwunTongTownLand.Length>0 &&
            Geometry2D.IsPointInPolygon(p,_kwunTongTownLand) && ClearOfLandEdge(p,_kwunTongTownLand,clearance);
        bool AreaLand(Vector2 p,float clearance)=>_kowloonAreaLand.Length>0 &&
            Geometry2D.IsPointInPolygon(p,_kowloonAreaLand[0]) && ClearOfLandEdge(p,_kowloonAreaLand[0],clearance) &&
            _kowloonAreaLand.Skip(1).All(hole=>!Geometry2D.IsPointInPolygon(p,hole) && ClearOfLandEdge(p,hole,clearance));
        bool East(Vector3 p,float margin)
        {
            var at=new Vector2(p.X,p.Z);
            return (Geometry2D.IsPointInPolygon(at,KowloonEastLand) || TownCentre(at,margin+1) || AreaLand(at,margin+1)) &&
                CoastClear(at,margin+2,kowloonCoastSegments,kowloonCoastByCell);
        }
        bool Island(Vector3 p,float margin)=>Geometry2D.IsPointInPolygon(new(p.X,p.Z),IslandLand) &&
            CoastClear(new(p.X,p.Z),margin+2,islandCoastSegments,islandCoastByCell);
        bool Clear(Vector3 p,float margin,bool includeWaterfront=true,bool precise=false,bool walker=false)=>((p.Z<0?KowloonNorthBounds.Grow(-margin-1).HasPoint(new(p.X,p.Z)):Island(p,margin)) || West(p,margin) || East(p,margin)) &&
            (walker?ClearOfServiceStops(p,margin):ClearOfSceneryReservations(p,margin)) &&
            ClearEasternReservations(new(p.X,p.Z),margin) &&
            ClearLots(new(p.X,p.Z),margin,precise) &&
            ClearDetails(p,margin) &&
            ClearRoads(new(p.X,p.Z),margin,roadsByCell) && (!includeWaterfront || ClearRoads(new(p.X,p.Z),margin,waterfrontByCell)) &&
            (!placingBeacon || ClearRoads(new(p.X,p.Z),margin,beaconByCell)) &&
            (!placingLocal || ClearRoads(new(p.X,p.Z),margin,localRoadsByCell));
        void Detail(string name,Vector3 p,float yaw,float radius,float scale=1,int district=-1)
        {
            if(name is "banyan" or "street-tree" or "planter" or "bench")
            {
                RegisterDetail(p,radius,null,name,district,yaw,scale);
                return;
            }
            var asset=Asset(name,p,yaw,new(scale,scale,scale));RegisterDetail(p,radius,asset,name,district);
            foreach(var mesh in asset.FindChildren("*","MeshInstance3D",true,false).Cast<MeshInstance3D>())
                mesh.VisibilityRangeEnd=name.StartsWith("passenger")?100:350;
            if(name=="news-kiosk")
            {
                var body=new StaticBody3D();asset.AddChild(body);
                body.AddChild(new CollisionShape3D {Position=new(0,1.2f,0),Shape=new BoxShape3D {Size=new(3,2.4f,2.1f)}});
            }
        }
        var rng=new Random(1972);var townRng=new Random(1972);
        int trees=0,lamps=0,people=0,kiosks=0,townTrees=0,townLamps=0;
        var kioskSites=new List<Vector3>();var districtKiosks=new int[11];
        bool KioskSpacingClear(Vector3 p)
        {foreach(var site in kioskSites)if(site.DistanceTo(p)<160)return false;return true;}
        var streetLamps=new Dictionary<Node3D,List<LampPart>>();
        int lampSequence=0;
        void PlaceRoadside(int index,Random streetRng)
        {
            var road=_chingCheungPriorRoads.GetValueOrDefault(index,HarbourRoads[index]);
            if(road.Tunnel || road.Elevated || !(road.Points[0].Z>0 || road.Points[0].Z<KowloonNorthBounds.End.Y || West(road.Points[0],0) || East(road.Points[0],0)) || road.Name=="-99")return;
            for(int i=8;i<road.Points.Count-8;i+=22)
            {
                var p=road.Points[i];var f=(road.Points[i+1]-p).Normalized();var right=f.Cross(Vector3.Up);
                float yaw=Mathf.Atan2(-f.X,-f.Z);
                for(int sideIndex=0;sideIndex<2;sideIndex++)
                {
                    int side=sideIndex==0?-1:1;
                    var at=p+right*side*8;
                    if(!Clear(at,.6f,includeWaterfront:false))continue;
                    var lampGround=new Vector2(at.X,at.Z);
                    bool town=TownCentre(lampGround,0);
                    // The lamp arm extends past the pole, so keep it clear of the full station footprint.
                    if(town && !ClearLots(lampGround,2.1f))continue;
                    // A cleared historic lamp site keeps its sequence slot for signs and pedestrians on later streets.
                    int lampNumber=town?townLamps+1:++lampSequence;
                    if(!ClearRoads(lampGround,.6f,waterfrontByCell))continue;
                    int district=at.X>=550 && at.X<3150 && at.Z<=-4864?10:at.X>650 && at.Z<0?9:at.X < -8500 || at.Z < -11000?8:at.X < -6500 || at.Z < -8500?7:at.X < -4600 || at.Z < -6000?6:at.X < -2700 || at.Z < -4800?5:at.Z<0?(KowloonNorthBounds.HasPoint(new(at.X,at.Z))?2:at.Z < -3350?4:3):at.X < -300?1:0;
                    var lamp=new Node3D {Name="IslandStreetLamp",Position=at,Rotation=new(0,yaw,0)};AddChild(lamp);
                    var parts=new List<LampPart>(4)
                    {
                        new(new(0,4.2f,0),SharedBox(new(.12f,8.4f,.12f)),Material("89918a")),
                        new(new(-.9f*side,8.3f,0),SharedBox(new(1.9f,.10f,.10f)),Material("89918a")),
                        new(new(-1.75f*side,8.25f,0),SharedBox(new(.55f,.12f,.35f)),Material("e7d6ad"))
                    };
                    streetLamps.Add(lamp,parts);
                    RegisterDetail(at,.3f,lamp,"lamp",district);_harbourDistrictLamps[district]++;
                    if(town)townLamps++;else lamps++;
                    if(lampNumber%3==(town?1:0) && !road.Name.StartsWith("&"))
                    {
                        bool twoSided=twoSidedSigns.Contains(index);
                        // Enclose the 12 cm post so it cannot obscure the center letters on either face.
                        float boardDepth=twoSided?.16f:.06f;
                        float textOffset=boardDepth/2+.01f;
                        parts.Add(new(new(0,5.4f,0),SharedBox(new(3.4f,.5f,boardDepth)),Material("e2e3d1")));
                        var label=Label(lamp,road.Name,new(0,5.4f,textOffset),.006f,30);label.Modulate=new("203631");
                        if(twoSided)
                        {
                            var back=Label(lamp,road.Name,new(0,5.4f,-textOffset),.006f,30);
                            back.RotateY(Mathf.Pi);back.Modulate=label.Modulate;
                            label.DoubleSided=false;back.DoubleSided=false;
                        }
                    }
                    var tree=p+right*side*12;
                    if(Clear(tree,2.7f))
                    {
                        bool townTree=TownCentre(new(tree.X,tree.Z),0);
                        bool streetTree=(townTree?townTrees++:trees++)%2==0;
                        float angle=(townTree?townRng:streetRng).NextSingle()*Mathf.Tau;
                        Detail(streetTree?"street-tree":"banyan",tree,angle,2.7f,streetTree?1:.7f,district);
                        _harbourDistrictTrees[district]++;
                    }
                    else if(Clear(at+f*4,1))Detail("planter",at+f*4,yaw,1);
                    var pedestrian=at-f*5;
                    if(_harbourDistrictPeople[district]<(district==0?64:48) && lampNumber%2==0 && Clear(pedestrian,.45f))
                    {Detail(people%3==0?"passenger_mei":people%3==1?"passenger_dennis":"passenger_headphones",pedestrian,yaw+.4f,.45f,district:district);people++;_harbourDistrictPeople[district]++;}
                    var kiosk=at+right*side*3+f*12;
                    if(districtKiosks[district]<(district==0?18:12) && Clear(kiosk,2.2f) && KioskSpacingClear(kiosk))
                    {
                        Detail("news-kiosk",kiosk,yaw-side*Mathf.Pi/2,2.2f,district:district);kiosks++;districtKiosks[district]++;kioskSites.Add(kiosk);
                        var c=new Vector2(kiosk.X,kiosk.Z);_harbourPaving.Add(new[]{c+new Vector2(-3,-3),c+new Vector2(3,-3),c+new Vector2(3,3),c+new Vector2(-3,3)});
                    }
                }
            }
        }
        // Frame breaks must preserve survey order and the seeded placement sequence.
        int roadCount=RetainedHarbourRoadCount;
        for(int index=0;index<roadCount;index++)
        {
            if(index>0 && index*10/roadCount!=(index-1)*10/roadCount)yield return index*10/roadCount;
            if(!waterfrontIndexes.Contains(index) && !beaconIndexes.Contains(index) && !localIndexes.Contains(index) &&
                (index<_kowloonAreaRoadStart || !chingCheungIndexes.Contains(index)))PlaceRoadside(index,rng);
        }
        yield return 10;
        // Authored waterside groves occupy clear spaces between the promenade and street network.
        for(float x=IslandBounds.Position.X+24;x<IslandBounds.End.X-24;x+=48)
            foreach(float z in new[]{1148f,1200f})
            {
                var p=new Vector3(x+rng.NextSingle()*16-8,0,z+rng.NextSingle()*12-6);
                if(!Clear(p,3))continue;
                Detail(trees%2==0?"street-tree":"banyan",p,rng.NextSingle()*Mathf.Tau,3,trees%2==0?1.1f:.8f);trees++;
            }
        // Promenade follows the sourced shore; the land mesh clips paving at tight pier corners.
        float nextBench=0;
        foreach(var line in IslandCoastline)
            for(int i=1;i<line.Length;i++)
            {
                var a=line[i-1];var b=line[i];var delta=b-a;float length=delta.Length();
                if(length<.1f)continue;
                var normal=delta.Orthogonal().Normalized();var midpoint=(a+b)/2;
                if(!Geometry2D.IsPointInPolygon(midpoint+normal*4,IslandLand))normal=-normal;
                if(!Geometry2D.IsPointInPolygon(midpoint+normal*4,IslandLand))continue;
                _harbourPaving.Add(new[]{a+normal,b+normal,b+normal*8,a+normal*8});
                for(float along=nextBench;along<length;along+=48)
                {
                    var q=a+delta*(along/length)+normal*5;var p=new Vector3(q.X,0,q.Y);
                    if(Clear(p,2))Detail("bench",p,Mathf.Atan2(-normal.X,-normal.Y),1.6f);
                }
                nextBench=(nextBench-length)%48;if(nextBench<0)nextBench+=48;
            }
        // Place the infill after the retained streets and groves so it cannot reassign their signs, trees or benches.
        if(waterfrontIndexes.Count>0)
        {
            var waterfrontRng=new Random(1972);
            foreach(int index in waterfrontIndexes.Order())PlaceRoadside(index,waterfrontRng);
        }
        void RetireDetail(int id,Node3D node,string kind,int district)
        {
            var p=_islandDetails[id].Position;
            _islandDetails.RemoveAt(id);
            _footpathObstacles.RemoveAll(obstacle=>obstacle.Center==p);
            node.Free();
            switch(kind)
            {
                case "lamp":
                    lamps--;_harbourDistrictLamps[district]--;
                    break;
                case "street-tree":case "banyan":
                    trees--;
                    if(district>=0)_harbourDistrictTrees[district]--;
                    break;
                case "news-kiosk":
                    kiosks--;districtKiosks[district]--;kioskSites.Remove(p);
                    // The baked street mask keeps the pad of a kiosk that made way for a district road.
                    if(!ClearRoads(new(p.X,p.Z),1.5f,districtByCell))break;
                    var corner=new Vector2(p.X-3,p.Z-3);
                    _harbourPaving.RemoveAll(pad=>pad.Length==4 && pad[0]==corner);
                    break;
                case "passenger_mei":case "passenger_dennis":case "passenger_headphones":
                    people--;_harbourDistrictPeople[district]--;
                    break;
            }
        }
        // Preserve the established placement and random sequences before retiring local conflicts.
        if(beaconIndexes.Count>0)
        {
            foreach(var (id,node,kind,district) in displacedBeacon.AsEnumerable().Reverse())
                RetireDetail(id,node,kind,district);
            IndexPlacedDetails();
            placingBeacon=true;
            var beaconRng=new Random(1972);
            foreach(int index in beaconIndexes.Order())PlaceRoadside(index,beaconRng);
        }
        if(localIndexes.Count>0)
        {
            _harbourSceneryBeforeLocal=(trees+townTrees,lamps+townLamps,people,kiosks);
            foreach(var (position,radius,node,kind,district) in displacedLocal)
                if(GodotObject.IsInstanceValid(node))RetireDetail(_islandDetails.IndexOf((position,radius)),node,kind,district);
            IndexPlacedDetails();
            placingLocal=true;
            var localRng=new Random(1972);
            foreach(int index in localIndexes.Order())PlaceRoadside(index,localRng);
        }
        foreach(var (position,radius,node,kind,district,onGrade) in chingCandidates)
        {
            if(!GodotObject.IsInstanceValid(node))continue;
            if(onGrade)
            {
                RetireDetail(_islandDetails.IndexOf((position,radius)),node,kind,district);
                continue;
            }
            var spans=chingDecksByCell[HarbourSceneryCellKey(new(position.X,position.Z))];
            if(kind=="lamp")
            {
                var parts=streetLamps[node];
                bool HitsDeck(LampPart part)=>spans.Any(id=>chingDecks[id].Intersects(part.Mesh,node.GlobalTransform.TranslatedLocal(part.Offset)));
                if(parts.Any(part=>!ChingLampNameBoard(part) && HitsDeck(part)))RetireDetail(_islandDetails.IndexOf((position,radius)),node,kind,district);
                else if(parts.RemoveAll(part=>ChingLampNameBoard(part) && HitsDeck(part))>0)
                    foreach(var label in node.GetChildren().OfType<Label3D>())label.Free();
            }
            else if(node.FindChildren("*","MeshInstance3D",true,false).Cast<MeshInstance3D>()
                .Any(mesh=>mesh.Mesh!=null && spans.Any(id=>chingDecks[id].Intersects(mesh.Mesh,mesh.GlobalTransform))))
                RetireDetail(_islandDetails.IndexOf((position,radius)),node,kind,district);
        }
        IndexPlacedDetails();
        yield return 11;
        // Walkers feed no scenery or mask pins, so they keep out of the live bays instead of the scenery reservations.
        BuildRouteWalks(p=>Clear(p,.82f,precise:true,walker:true) && ClearRoads(new(p.X,p.Z),.82f,chingCheungByCell));
        _kerbGrid=null; // Release the shared lane and pavement lookup after the last placement pass.
        BuildOuterWalks(p=>Clear(p,.82f,walker:true) && ClearRoads(new(p.X,p.Z),.82f,chingCheungByCell));
        BatchStreetLamps(streetLamps);
        trees+=townTrees;lamps+=townLamps;
        _harbourSceneryCounts=(trees,lamps,people,kiosks);
        // Outer north/east barriers and the sourced coastline are batched in the harbour GLB.
        GD.Print($"ANTILA_WEST_KOWLOON_SCENERY: {_harbourDistrictPeople[3]+_harbourDistrictPeople[4]} pedestrians; {districtKiosks[3]+districtKiosks[4]} kiosks; government western shore");
        GD.Print($"ANTILA_EAST_KOWLOON_SCENERY: {_harbourDistrictPeople[9]} pedestrians; {districtKiosks[9]} kiosks; Hung Hom / Whampoa / To Kwa Wan / Kowloon City");
        GD.Print($"ANTILA_WONG_TAI_SIN_SCENERY: {_harbourDistrictTrees[10]} trees; {_harbourDistrictLamps[10]} lamps; {_harbourDistrictPeople[10]} pedestrians; {districtKiosks[10]} kiosks; clearance-tested street detail");
        GD.Print($"ANTILA_WEST_COAST_SCENERY: {_harbourDistrictPeople[8]} pedestrians; {districtKiosks[8]} kiosks; Ting Kau / Sham Tseng");
        GD.Print($"ANTILA_TSUEN_WAN_SCENERY: {_harbourDistrictPeople[7]} pedestrians; {districtKiosks[7]} kiosks; Tsuen Wan / northern Kwai Chung");
        GD.Print($"ANTILA_KWAI_CHUNG_SCENERY: {_harbourDistrictPeople[6]} pedestrians; {districtKiosks[6]} kiosks; Mei Foo / Lai King / Kwai Chung");
        GD.Print($"ANTILA_NORTHWEST_SCENERY: {_harbourDistrictPeople[5]} pedestrians; {districtKiosks[5]} kiosks; Cheung Sha Wan / Lai Chi Kok");
        GD.Print($"ANTILA_KOWLOON_SCENERY: {_islandDetails.Count(d=>d.Position.Z<KowloonNorthBounds.End.Y)} details; {_harbourDistrictPeople[2]} pedestrians; {districtKiosks[2]} kiosks");
        GD.Print($"ANTILA_HARBOUR_SCENERY: {trees} trees, {lamps} lamps, {people} pedestrians, {kiosks} kiosks; government expansion blocks and island promenade");
    }

    private bool InsideTunnel(Vector3 position)
    {
        if(InsideKowloonAreaCover(position) || InsideShaTinTunnel(position))return true;
        if(position.Y>5.6f)return false;
        foreach(var road in CanonicalHarbourTunnels())
            for(int i=1;i<road.Points.Count;i++)
            {
                var a=road.Points[i-1];var b=road.Points[i];
                var p=Geometry3D.GetClosestPointToSegment(position,a,b);var delta=position-p;
                if(new Vector2(delta.X,delta.Z).Length()<4.2f && delta.Y>=0 && delta.Y<5.6f)return true;
            }
        return false;
    }

    private void UpdateVehicleLighting()
    {
        UpdateBusLamps();
        uint layer=InsideTunnel(Bus.Position+Vector3.Up*2)?2u:1u;
        foreach(var mesh in _vehicleMeshes)if(mesh.Layers!=layer)mesh.Layers=layer;
        // The flat sea crosses the upper part of the old Cross-Harbour Tunnel
        // near its island portal. It can appear between the chase camera and bus.
        if(_harbourWater!=null)_harbourWater.Visible=layer==1 || Camera.GlobalPosition.Y>=0;
        UpdateKowloonAreaCameraFog();
    }

    private void IndexStreetNames()
    {
        _streetRoadBounds=new Aabb[HarbourRoads.Count];
        for(int i=0;i<HarbourRoads.Count;i++)
        {
            var points=HarbourRoads[i].Points;
            var bounds=new Aabb(points[0],Vector3.Zero);
            foreach(var point in points)bounds=bounds.Expand(point);
            _streetRoadBounds[i]=bounds;
            var footprint=new Rect2(bounds.Position.X,bounds.Position.Z,bounds.Size.X,bounds.Size.Z);
            AddHarbourSceneryBounds(_streetRoadsByCell,footprint.Grow(StreetSearchMargin),i);
        }
    }

    public string CurrentStreet()
    {
        var position=Bus.Position;
        var forward=-Bus.GlobalBasis.Z;
        var heading=new Vector2(forward.X,forward.Z).Normalized();
        if(_streetName!=null && position.DistanceSquaredTo(_streetLookupPosition)<9 &&
            Mathf.Abs(position.Y-_streetLookupPosition.Y)<.5f && heading.Dot(_streetLookupHeading)>.98f &&
            (position.Y<-1)==(_streetLookupPosition.Y<-1))return _streetName;
        string name=NearestStreetName(position);
        // Keep an unnamed connector identifiable even when a nearby named road better matches the heading.
        if(!IsUnnamedStreetName(name))name=MatchedStreetName(position,heading,_limitRoad)??name;
        _streetLookupPosition=position;
        _streetLookupHeading=heading;
        _streetName=IsUnnamedStreetName(name)?"UNNAMED CONNECTION":name;
        return _streetName;
    }

    private static bool IsUnnamedStreetName(string name)
        =>string.IsNullOrWhiteSpace(name) || name is "-99" or "<Null>" or "&lt;Null&gt;";

    private string NearestStreetName(Vector3 position)
    {
        var nearest=Map.NearestStreet(position);
        float best=position.Y<-1?float.MaxValue:nearest.Distance;
        int bestRoad=-1;
        void Consider(int index)
        {
            var bounds=_streetRoadBounds[index];
            if(position.DistanceTo(position.Clamp(bounds.Position,bounds.End))>best)return;
            var road=HarbourRoads[index];
            for(int i=1;i<road.Points.Count;i++)
            {
                float d=position.DistanceTo(Geometry3D.GetClosestPointToSegment(position,road.Points[i-1],road.Points[i]));
                if(d<best || (d==best && index<bestRoad)){best=d;bestRoad=index;}
            }
        }
        if(_streetRoadsByCell.TryGetValue(HarbourSceneryCellKey(new Vector2(position.X,position.Z)),out var roads))
            foreach(int index in roads)Consider(index);
        // Every road within the margin is indexed in this cell. Farther off-road, use the
        // 3D bounds of all roads so teleports and vertically separated roads remain exact.
        if(best>StreetSearchMargin)
            for(int i=0;i<_streetRoadBounds.Length;i++)Consider(i);
        return bestRoad>=0?HarbourRoads[bestRoad].Name:nearest.Name;
    }

    private bool HasHarbourDrive(int route)
    {
        if(route<0 || route>=_harbourRoutes.Count || route>=_harbourRouteSources.Count)return false;
        return route switch
        {
            KaiTakDriveIndex=>_harbourRoutes[route].Name==KaiTakDriveName,
            DiamondHillDriveIndex=>_harbourRoutes[route].Name==DiamondHillDriveName,
            ChoiHungDriveIndex=>_harbourRoutes[route].Name==ChoiHungDriveName,
            StonecuttersDriveIndex=>HasShamShuiPoWaterfront && _harbourRoutes[route].Name==StonecuttersDriveName &&
                _harbourRoutes[route].Points.Count>StonecuttersStartSample+1,
            DiamondHillInterchangeDriveIndex=>HasWongTaiSinConnections && _harbourRoutes[route].Name==DiamondHillInterchangeDriveName &&
                _harbourRoutes[route].Points.Count>1 && _harbourRouteSources[route].Length>0,
            PrinceEdwardRoadEastDriveIndex=>HasWongTaiSinConnections && _harbourRoutes[route].Name==PrinceEdwardRoadEastDriveName &&
                _harbourRoutes[route].Points.Count>1 && _harbourRouteSources[route].Length>0,
            KwunTongDriveIndex=>HasKwunTongStarter && _harbourRoutes[route].Name==KwunTongDriveName &&
                _harbourRoutes[route].Points.Count>1 && _harbourRouteSources[route].Length>0,
            KwunTongTownCentreDriveIndex=>HasKwunTongTownCentre && _harbourRoutes[route].Name==KwunTongTownCentreDriveName &&
                _harbourRoutes[route].Points.Count>1 && _harbourRouteSources[route].Length>0,
            >=ShaTinCentreIndex and <=DistrictLoopIndex=>HasShaTinDistrict,
            >=TseungKwanOIndex and <=PakShaWanIndex=>HasSaiKung,
            >=TuenMunIndex and <=LastDistrictIndex=>HasTuenMun,
            >=RouteTwiskIndex and <=SunnyBayIndex=>HasTsuenWanDistrict,
            >=KennedyTownIndex and <=ShekOIndex=>HasHongKongIsland,
            >=TaiPoMarketIndex and <=PakShekKokIndex=>HasTaiPo,
            SunTinWaiIndex=>_harbourRoutes[route].Name==SunTinWaiName,
            ShaTinDriveIndex=>HasShaTinRoads && _harbourRoutes[route].Name==ShaTinDriveName,
            >=WestKowloonInfillIndex=>HasKowloonInfillDrive(route),
            _=>true
        };
    }

    private bool CanStartHarbourDrive=>!Paused && !Complete && !MapOpen && Bus.Kmh<=.5f;

    private (Vector3 Position,float Heading) HarbourStart(IReadOnlyList<Vector3> points,int start,string[] ids,float laneSide)
    {
        var forward=(points[start+1]-points[start]).Normalized();
        var first=HarbourRoads[_harbourRoadIndex[ids[0].TrimStart('-')]];
        var here=ids.Where(id=>HarbourRoads[_harbourRoadIndex[id.TrimStart('-')]].Points.Contains(points[start])).ToArray();
        float offset=DriveLanes(here).TryGetValue((points[start],points[start+1]),out float lane)?lane:laneSide*BusLaneCenterOffset(first.Width,first.Elevated);
        return (points[start]+forward.Cross(Vector3.Up)*offset,Mathf.Atan2(-forward.X,-forward.Z));
    }

    private void StartOffDuty(Vector3 position,float heading,bool cab,VehicleProfile? vehicle=null)
    {
        ClearShift();
        Screen=AppScreen.Driving;
        ResetPassengers();
        ShowStops(queues:false);
        Passengers=0;Boarding=0;_arrivedAt=null;
        HarbourDrive=true;SetBlinds();
        Bus.Apply(vehicle??Vehicle);
        Bus.ResetAt(position,heading);
        ResetTrip();
        Bus.SetPaused(false);Bus.RestartAudio();SetCab(cab);
    }

    private void EnterHarbourCab(IReadOnlyList<Vector3> points,int start,string[] ids,float laneSide)
    {
        var pose=HarbourStart(points,start,ids,laneSide);
        StartOffDuty(pose.Position,pose.Heading,Vehicle.Cockpit); // start inside only where there is a cockpit
    }

    private void StartHarbourDrive(int route=0,bool linCheung=false)
    {
        if(!HasHarbourDrive(route) || !CanStartHarbourDrive)return;
        if(route==StonecuttersDriveIndex && _hasNativeWaterfrontDirections)
        {
            StartNativeWaterfrontDrive(linCheung);
            return;
        }
        var (name,points)=_harbourRoutes[route];
        var ids=_harbourRouteSources[route];
        // Both waterfront starts clear the overlapping roads at their survey nodes.
        int start=route==StonecuttersDriveIndex?StonecuttersStartSample:0;
        if(linCheung)
        {
            if(LinCheungWaterfrontPath is not {} path)return;
            name="Lin Cheung Road waterfront";
            points=SourcePath(path).Skip(LinCheungStartSample).ToList();
            ids=path;start=0;
            _freeDriveGuide=new("Shift+Z",name,points.ToArray(),Array.Empty<Vector3>(),
                "Lin Cheung Road approach","Lin Cheung Road east",IsInfill:true);
        }
        else _freeDriveGuide=BuildFreeDriveGuide(route);
        EnterHarbourCab(points,start,ids,-1);
        ShowNotice(name,"route");
    }

    private int CheckGovernmentRoads(List<string> failures)
    {
        using var survey=new RoadSurvey(this);
        foreach(var p in new[]{new Vector3(549.97f,0,1662.43f),new Vector3(555.78f,0,1663.72f),
            new Vector3(-1483.04f,0,-2909.95f),new Vector3(-1436.30f,0,-2939.52f),
            new Vector3(-1523.75f,0,-2972.54f),new Vector3(-1478.03f,0,-3002.60f)})
        {
            using var upperRay=PhysicsRayQueryParameters3D.Create(p+Vector3.Up*14,p+Vector3.Up*5.5f,1);
            using var lowerRay=PhysicsRayQueryParameters3D.Create(p+Vector3.Up*4.8f,p+Vector3.Down,1);
            var upper=GetWorld3D().DirectSpaceState.IntersectRay(upperRay);
            var lower=GetWorld3D().DirectSpaceState.IntersectRay(lowerRay);
            if(upper.Count==0 || Mathf.Abs(upper["position"].AsVector3().Y-7)>.1f || lower.Count==0 || Mathf.Abs(lower["position"].AsVector3().Y)>.1f)
                failures.Add($"Missing separate elevated deck and ground road at {p}");
        }
        foreach(var z in new[]{-1310.2907f,-1313.7907f,-1316.2907f})
        {
            var p=new Vector3(887.6666f,0,z);
            using var ray=PhysicsRayQueryParameters3D.Create(p+Vector3.Up*2,p+Vector3.Down*3,1);
            var hit=GetWorld3D().DirectSpaceState.IntersectRay(ray);
            if(hit.Count==0 || Mathf.Abs(hit["position"].AsVector3().Y)>.1f)
                failures.Add($"Hong Chong Road carriageway lacks ground at {p}");
        }
        foreach(var p in new[]{new Vector3(1082.488f,0,1260.517f),new Vector3(1096.1724f,0,1260.3794f),
            new Vector3(840.4762f,0,-778.3663f),new Vector3(816.3204f,0,-699.4204f)})
        {
            using var ray=PhysicsRayQueryParameters3D.Create(p+Vector3.Up*1.5f,p+Vector3.Down*2,1);
            var hit=GetWorld3D().DirectSpaceState.IntersectRay(ray);
            if(hit.Count==0 || Mathf.Abs(hit["position"].AsVector3().Y)>.05f)
                failures.Add($"Tunnel entrance has a ground / floor gap at {p}");
        }
        // The Tonnochy Road deck meets the slip road to Harbour Road at 4.98 m.
        foreach(var p in new[]{new Vector3(508.0855f,4.98f,1592.6369f),new Vector3(-1335.3376f,2.6915f,-3122.6752f),
            new Vector3(-1531.085f,7,-2965.6006f),new Vector3(-1493.0382f,7,-2905.7468f),
            new Vector3(-1472.9465f,7,-3006.0779f),new Vector3(-1540.3047f,6.8878f,-2951.683f),
            // A bus on route 1 at the Fung Mo Street fork, then both legs of 211 at Ma Chai Hang.
            new Vector3(1751.284f,7,-5066.916f),new Vector3(1736.158f,3.313f,-5388.129f),
            new Vector3(1742.792f,3.313f,-5361.101f),new Vector3(1759.046f,3.313f,-5372.692f),
            new Vector3(1747.825f,3.313f,-5368.541f),new Vector3(1725.701f,3.312f,-5373.04f)})
        {
            using var ray=PhysicsRayQueryParameters3D.Create(p+Vector3.Up*.2f,p+Vector3.Down*.2f,1);
            var hit=GetWorld3D().DirectSpaceState.IntersectRay(ray);
            if(hit.Count==0 || Mathf.Abs(hit["position"].AsVector3().Y-p.Y)>.1f)
                failures.Add($"Raised road join lacks deck support at {p}");
        }
        foreach(var (p,land) in new[]{(new Vector3(-1600,0,850),true),(new Vector3(-1600,0,1000),true),
            (new Vector3(0,0,600),false),(new Vector3(1000,0,900),false)})
        {
            using var ray=PhysicsRayQueryParameters3D.Create(p+Vector3.Up,p+Vector3.Down*2,1);
            if((GetWorld3D().DirectSpaceState.IntersectRay(ray).Count>0)!=land)failures.Add($"Island land / sea collision mismatch at {p}");
        }
        int walls=0;
        foreach(var line in IslandCoastline)
            for(int i=1;i<line.Length;i+=50)
            {
                var a=line[i-1];var b=line[i];if(a.DistanceTo(b)<1)continue;
                var middle=(a+b)/2;var normal=(b-a).Orthogonal().Normalized();
                var p=new Vector3(middle.X,.6f,middle.Y);var side=new Vector3(normal.X,0,normal.Y);
                using var ray=PhysicsRayQueryParameters3D.Create(p+side*1.5f,p-side*1.5f,1);
                var hit=GetWorld3D().DirectSpaceState.IntersectRay(ray);
                if(hit.Count==0 || (hit["collider"].AsGodotObject() as Node)!.GetParent().Name!="IslandSeawall")failures.Add($"Island seawall collision missing at {p}");
                walls++;
            }
        if(walls==0)failures.Add("No island seawall probes ran");
        return walls;
    }

    private async Task CheckGovernmentMap()
    {
        var failures=new List<string>();
        int walls=CheckGovernmentRoads(failures);
        var original=Bus.Position;bool priorStreamingCheck=_buildingStreamingCheck;_buildingStreamingCheck=true;
        try
        {
            if(PrepareBuildingProbe(new(-1343.35f,390,1079.88f)))await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
            using(var ray=PhysicsRayQueryParameters3D.Create(new(-1343.35f,410,1079.88f),new(-1343.35f,390,1079.88f),1))
            {
                var hit=GetWorld3D().DirectSpaceState.IntersectRay(ray);
                if(hit.Count==0 || Mathf.Abs(hit["position"].AsVector3().Y-402.5f)>.1f)
                    failures.Add("Two IFC tower roof is clipped by the island land boundary");
            }
            foreach(var (name,a,b) in new[]{("Ping An Tower",new Vector3(-761.5552f,160,-1164.2289f),new Vector3(-756.2598f,160,-1201.3289f)),
                ("One IGC",new Vector3(-811.1124f,130,-1181.1583f),new Vector3(-805.3707f,130,-1217.0359f))})
            {
                if(PrepareBuildingProbe(a))await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
                if(PrepareBuildingProbe(b))await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
                using var rayA=PhysicsRayQueryParameters3D.Create(a,a-Vector3.Up*30,1);
                using var rayB=PhysicsRayQueryParameters3D.Create(b,b-Vector3.Up*30,1);
                var roofA=GetWorld3D().DirectSpaceState.IntersectRay(rayA);
                var roofB=GetWorld3D().DirectSpaceState.IntersectRay(rayB);
                if(roofA.Count==0 || roofB.Count==0 || Mathf.Abs(roofA["position"].AsVector3().Y-roofB["position"].AsVector3().Y)>.05f)
                    failures.Add($"{name} roof height differs across the regional boundary");
            }
        }
        finally
        {
            try { PrepareWorldAt(original);await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame); }
            finally { _buildingStreamingCheck=priorStreamingCheck; }
        }
        if(failures.Count>0)throw new Exception(string.Join("; ",failures));
        GD.Print($"ANTILA_GOVERNMENT_MAP_OK: six grade-separated crossings retain lower roads; Two IFC roof restored; Hong Chong carriageway supported; 2 regional roof seams level; 4 tunnel entrances supported; 12 raised joins supported; 4 island land / sea and {walls} seawall probes");
    }

    private int CheckRouteSupport(List<Vector3> route,string name)
    {
        using var survey=new RoadSurvey(this);
        int support=0;
        for(int i=0;i<route.Count-1;i+=7)
            foreach(float lane in new[]{-1.8f,0,1.8f})
            {
                var at=route[i]+(route[i+1]-route[i]).Normalized().Cross(Vector3.Up)*lane;
                using var ray=PhysicsRayQueryParameters3D.Create(at+Vector3.Up*.2f,at+Vector3.Down*.2f,1);
                using var hit=GetWorld3D().DirectSpaceState.IntersectRay(ray);
                if(hit.Count==0)throw new Exception($"{name} route lacks ground support at {at}");
                support++;
            }
        return support;
    }

    private async Task CheckNorthwest()
    {
        void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        var initial=Bus.Position;
        foreach(int state in new[]{0,1,2})
        {
            MapOpen=state==0;Paused=state==1;Complete=state==2;
            _UnhandledInput(new InputEventKey {PhysicalKeycode=Key.N,Pressed=true});
            Check(!HarbourDrive && Bus.Position==initial,"Northwest shortcut must respect map, pause and completed service");
        }
        MapOpen=Paused=Complete=false;
        Bus.AutomaticTest=true;Bus.TestThrottle=1;
        for(int i=0;i<45;i++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
        Check(Bus.Kmh>.5f,"Northwest moving-shortcut check must move the bus");
        var moving=Bus.Position;_UnhandledInput(new InputEventKey {PhysicalKeycode=Key.N,Pressed=true});
        Check(!HarbourDrive && Bus.Position==moving,"Northwest shortcut must not teleport a moving bus");
        Bus.TestThrottle=0;Bus.AutomaticTest=false;Bus.ResetAt(Map.At(22,-7.3f),Map.Heading(22));
        _UnhandledInput(new InputEventKey {PhysicalKeycode=Key.N,Pressed=true});
        Check(HarbourDrive && CabView && Bus.Position.DistanceTo(_harbourRoutes[8].Points[0])<3,"N shortcut must start the Lai Chi Kok drive");
        HarbourDrive=false;SetCab(false);Bus.ResetAt(Map.At(22,-7.3f),Map.Heading(22));
        Check(HarbourBounds.Position.X<=-4680 && HarbourBounds.Position.Y<=-6080,"Northwestern map extent missing");
        Check(_lots.Count(l=>l.Center.X < -2700 || l.Center.Z < -4800)>300,"Lai Chi Kok building coverage missing");
        Check(_islandDetails.Count(d=>d.Position.X < -2700 || d.Position.Z < -4800)>80,"Lai Chi Kok street detail missing");
        var route=_harbourRoutes[8].Points;
        Check(route[0].DistanceTo(_harbourRoutes[7].Points[0])<.12f && route.Min(p=>p.X)<-3300 && route.Min(p=>p.Z)<-4800,"Northwest drive must connect Sham Shui Po to Lai Chi Kok");
        int support=CheckRouteSupport(route,"Northwest");
        GD.Print($"ANTILA_NORTHWEST_READY_OK: N shortcut and four guards; regional massing/detail; {support} lane-support probes");
    }

    private async Task CheckKwaiChung()
    {
        void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        var initial=Bus.Position;
        foreach(int state in new[]{0,1,2})
        {
            MapOpen=state==0;Paused=state==1;Complete=state==2;
            _UnhandledInput(new InputEventKey {PhysicalKeycode=Key.B,Pressed=true});
            Check(!HarbourDrive && Bus.Position==initial,"Kwai Chung shortcut must respect map, pause and completed service");
        }
        MapOpen=Paused=Complete=false;
        Bus.AutomaticTest=true;Bus.TestThrottle=1;
        for(int i=0;i<45;i++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
        Check(Bus.Kmh>.5f,"Kwai Chung moving-shortcut check must move the bus");
        var moving=Bus.Position;_UnhandledInput(new InputEventKey {PhysicalKeycode=Key.B,Pressed=true});
        Check(!HarbourDrive && Bus.Position==moving,"Kwai Chung shortcut must not teleport a moving bus");
        Bus.TestThrottle=0;Bus.AutomaticTest=false;Bus.ResetAt(Map.At(22,-7.3f),Map.Heading(22));
        _UnhandledInput(new InputEventKey {PhysicalKeycode=Key.B,Pressed=true});
        Check(HarbourDrive && CabView && Bus.Position.DistanceTo(_harbourRoutes[9].Points[0])<3,"B shortcut must start the Kwai Chung drive");
        HarbourDrive=false;SetCab(false);Bus.ResetAt(Map.At(22,-7.3f),Map.Heading(22));
        var roundabout=new[]{"TD_8457","TD_9137","TD_9138"}.Select(id=>HarbourRoads[_harbourRoadIndex[id]]).ToArray();
        Check(roundabout[0].Points[^1].DistanceTo(roundabout[1].Points[0])<.12f && roundabout[1].Points[^1].DistanceTo(roundabout[2].Points[0])<.12f && roundabout[2].Points[^1].DistanceTo(roundabout[0].Points[0])<.12f,"Kwai Chung roundabout must close in source direction");
        Check(HarbourRoads[_harbourRoadIndex["TD_9097"]].Points[^1].DistanceTo(roundabout[0].Points[0])<.12f && roundabout[0].Points[^1].DistanceTo(HarbourRoads[_harbourRoadIndex["TD_57784"]].Points[0])<.12f,"Kwai Yue and Kwai Hei must connect to the roundabout");
        Check(roundabout[1].Points[^1].DistanceTo(HarbourRoads[_harbourRoadIndex["TD_57333"]].Points[0])<.12f,"Kwai Chung roundabout must connect to the source-directed Wing Shun approach");
        GD.Print("ANTILA_KWAI_CHUNG_JUNCTION_GEOMETRY_OK: three-section one-way ring, Kwai Yue / Kwai Hei links and TD_57333 Wing Shun approach");
        Check(HarbourBounds.Position.X<=-6580 && HarbourBounds.Position.Y<=-8580,"Kwai Chung map extent missing");
        Check(_lots.Count(l=>l.Center.X < -4600 || l.Center.Z < -6000)>300,"Kwai Chung building coverage missing");
        Check(_islandDetails.Count(d=>d.Position.X < -4600 || d.Position.Z < -6000)>80,"Kwai Chung street detail missing");
        var route=_harbourRoutes[9].Points;
        Check(route[^1].DistanceTo(_harbourRoutes[8].Points[^1])<.12f && route.Min(p=>p.X)<-4500 && route.Min(p=>p.Z)<-6800,"Kwai Chung drive must connect Mei Foo to Kwai Chung");
        int support=CheckRouteSupport(route,"Kwai Chung");
        GD.Print($"ANTILA_KWAI_CHUNG_READY_OK: B shortcut and four guards; regional massing/detail; {support} lane-support probes");
    }

    private async Task CheckTsuenWan()
    {
        void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        Check(InputMap.HasAction("tsuen_wan"),"Tsuen Wan shortcut action missing");
        var initial=Bus.Position;
        foreach(int state in new[]{0,1,2})
        {
            MapOpen=state==0;Paused=state==1;Complete=state==2;
            _UnhandledInput(new InputEventKey {PhysicalKeycode=Key.U,Pressed=true});
            Check(!HarbourDrive && Bus.Position==initial,"Tsuen Wan shortcut must respect map, pause and completed service");
        }
        MapOpen=Paused=Complete=false;
        Bus.AutomaticTest=true;Bus.TestThrottle=1;
        for(int i=0;i<45;i++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
        Check(Bus.Kmh>.5f,"Tsuen Wan moving-shortcut check must move the bus");
        var moving=Bus.Position;_UnhandledInput(new InputEventKey {PhysicalKeycode=Key.U,Pressed=true});
        Check(!HarbourDrive && Bus.Position==moving,"Tsuen Wan shortcut must not teleport a moving bus");
        Bus.TestThrottle=0;Bus.AutomaticTest=false;Bus.ResetAt(Map.At(22,-7.3f),Map.Heading(22));
        _UnhandledInput(new InputEventKey {PhysicalKeycode=Key.U,Pressed=true});
        Check(HarbourDrive && CabView && Bus.Position.DistanceTo(_harbourRoutes[10].Points[0])<3,"U shortcut must start the Tsuen Wan drive");
        HarbourDrive=false;SetCab(false);Bus.ResetAt(Map.At(22,-7.3f),Map.Heading(22));
        Check(HarbourBounds.Position.X<=-8580 && HarbourBounds.Position.Y<=-11080,"Tsuen Wan map extent missing");
        Check(_lots.Count(l=>l.Center.X < -6500 || l.Center.Z < -8500)>300,"Tsuen Wan building coverage missing");
        Check(_islandDetails.Count(d=>d.Position.X < -6500 || d.Position.Z < -8500)>80,"Tsuen Wan street detail missing");
        var route=_harbourRoutes[10].Points;
        Check(route[^1].DistanceTo(_harbourRoutes[9].Points[0])<.12f && route.Min(p=>p.X)<-6600 && route.Min(p=>p.Z)<-9000,"Tsuen Wan drive must connect Kwai Chung to Tsuen Wan");
        int support=CheckRouteSupport(route,"Tsuen Wan");
        GD.Print($"ANTILA_TSUEN_WAN_READY_OK: U shortcut and four guards; regional massing/detail; {support} lane-support probes");
    }

    private async Task CheckWestCoast()
    {
        void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        Check(InputMap.HasAction("west_coast"),"West coast shortcut action missing");
        var initial=Bus.Position;
        foreach(int state in new[]{0,1,2})
        {
            MapOpen=state==0;Paused=state==1;Complete=state==2;
            _UnhandledInput(new InputEventKey {PhysicalKeycode=Key.O,Pressed=true});
            Check(!HarbourDrive && Bus.Position==initial,"West coast shortcut must respect map, pause and completed service");
        }
        MapOpen=Paused=Complete=false;
        Bus.AutomaticTest=true;Bus.TestThrottle=1;
        for(int i=0;i<45;i++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
        Check(Bus.Kmh>.5f,"West coast moving-shortcut check must move the bus");
        var moving=Bus.Position;_UnhandledInput(new InputEventKey {PhysicalKeycode=Key.O,Pressed=true});
        Check(!HarbourDrive && Bus.Position==moving,"West coast shortcut must not teleport a moving bus");
        Bus.TestThrottle=0;Bus.AutomaticTest=false;Bus.ResetAt(Map.At(22,-7.3f),Map.Heading(22));
        _UnhandledInput(new InputEventKey {PhysicalKeycode=Key.O,Pressed=true});
        Check(HarbourDrive && CabView && Bus.Position.DistanceTo(_harbourRoutes[11].Points[0])<3,"O shortcut must start the West coast drive");
        HarbourDrive=false;SetCab(false);Bus.ResetAt(Map.At(22,-7.3f),Map.Heading(22));
        Check(HarbourBounds.Position.X<=-13880 && HarbourBounds.Position.Y<=-11280,"West coast map extent missing");
        Check(_lots.Count(l=>l.Center.X < -8500 || l.Center.Z < -11000)>100,"West coast building coverage missing");
        Check(_islandDetails.Count(d=>d.Position.X < -8500 || d.Position.Z < -11000)>80,"West coast street detail missing");
        var route=_harbourRoutes[11].Points;
        Check(route[^1].DistanceTo(_harbourRoutes[10].Points[0])<.12f && route.Min(p=>p.X)<-11700,"West coast drive must connect Tsuen Wan to Sham Tseng");
        int support=CheckRouteSupport(route,"West coast");
        GD.Print($"ANTILA_WEST_COAST_READY_OK: O shortcut and four guards; regional massing/detail; {support} lane-support probes");
    }

    private int CheckSourceDriveLanes(int routeIndex)
        =>CheckSourceDriveLanes(_harbourRoutes[routeIndex],_harbourRouteSources[routeIndex]);

    private int CheckSourceDriveLanes((string Name,List<Vector3> Points) itinerary,string[] ids)
    {
        using var mask=HarbourSurveyImage();
        return CheckSourceDriveLanes(itinerary,ids,mask);
    }

    private int CheckSourceDriveLanes((string Name,List<Vector3> Points) itinerary,string[] ids,Image mask,float laneSide=-1)
    {
        using var survey=new RoadSurvey(this);
        var (name,points)=itinerary;
        void Check(bool valid,string message){if(!valid)throw new Exception($"{name}: {message}");}
        int position=0;
        Vector3? previousEnd=null;
        var surveyedSegments=new Dictionary<int,Vector2[][]>();
        foreach(string id in ids)
        {
            Check(_harbourRoadIndex.TryGetValue(id.TrimStart('-'),out int roadIndex),"missing source section "+id);
            var road=HarbourRoads[roadIndex].Points;
            var directed=id.StartsWith('-')?road.AsEnumerable().Reverse().ToArray():road.ToArray();
            Check(previousEnd==null || previousEnd.Value.DistanceTo(directed[0])<.12f,"open source junction at "+id);
            int firstSegment=Math.Max(0,position-1);
            foreach(var point in directed.Skip(previousEnd==null?0:1))
            {
                Check(position<points.Count && point.DistanceTo(points[position])<.02f,"itinerary differs from source section "+id);
                position++;
            }
            if(_kowloonAreaAsphaltBoundaries.TryGetValue(roadIndex,out var boundary))
                for(int i=firstSegment;i<position-1;i++)surveyedSegments.Add(i,boundary);
            previousEnd=directed[^1];
        }
        Check(position==points.Count,"drive contains points outside the directed itinerary");

        var laneData=SourceLaneData(ids);
        var loweredPoints=ids.Select(id=>id.TrimStart('-')).Where(id=>HarbourRoads[_harbourRoadIndex[id]].Tunnel ||
            _harbourRoadIndex[id]>=RetainedHarbourRoadCount)
            .SelectMany(id=>HarbourRoads[_harbourRoadIndex[id]].Points).ToHashSet();
        int support=0;
        for(int i=0;i<points.Count-1;i+=10)
        {
            var start=points[i];var end=points[i+1];
            var (width,elevated)=laneData[start];
            var side=(end-start).Cross(Vector3.Up).Normalized();
            surveyedSegments.TryGetValue(i,out var boundary);
            // A surveyed curb can narrow the carriageway. The guided drive checks steering through it separately.
            float offset=boundary==null?laneSide*BusLaneCenterOffset(width,elevated):0;
            var lane=(start+end)/2+side*offset;
            var uv=(new Vector2(lane.X,lane.Z)-HarbourBounds.Position)/HarbourBounds.Size;
            Check(uv.X>=0 && uv.X<1 && uv.Y>=0 && uv.Y<1,"lane is outside the terrain mask at "+lane);
            if(!elevated && !loweredPoints.Contains(start))
            {
                // Narrow carriageways can span fewer than two mask texels. Match the shader's filtered coverage.
                float minimumAsphalt=width<=6?.8f:.95f;
                if(boundary!=null)
                    Check(RoadMap.InsideAsphaltBoundary(new(lane.X,lane.Z),boundary),"lane leaves the surveyed roadway at "+lane);
                else if(width>6 && width<=7)
                    minimumAsphalt=Mathf.Clamp(ExpectedHarbourLaneCoverage(mask,HarbourBounds,start,end,lane,width)-.01f,.8f,minimumAsphalt);
                Check(SampleHarbourSurface(mask,HarbourBounds,lane).R>minimumAsphalt,"lane lacks asphalt at "+lane);
            }
            using var ground=PhysicsRayQueryParameters3D.Create(lane+Vector3.Up*.5f,lane+Vector3.Down*.5f,1);
            Check(GetWorld3D().DirectSpaceState.IntersectRay(ground).Count>0,"lane lacks collision support at "+lane);
            support++;
        }
        return support;
    }

    private static Color SampleHarbourSurface(Image mask,Rect2 bounds,Vector3 p)
    {
        var uv=(new Vector2(p.X,p.Z)-bounds.Position)/bounds.Size;
        // Match the terrain shader's linear sampling at texel centres.
        var pixel=uv*new Vector2(mask.GetWidth(),mask.GetHeight())-Vector2.One*.5f;
        int x=Mathf.FloorToInt(pixel.X),y=Mathf.FloorToInt(pixel.Y);
        Color At(int a,int b)=>mask.GetPixel(Math.Clamp(a,0,mask.GetWidth()-1),Math.Clamp(b,0,mask.GetHeight()-1));
        return At(x,y).Lerp(At(x+1,y),pixel.X-x).Lerp(At(x,y+1).Lerp(At(x+1,y+1),pixel.X-x),pixel.Y-y);
    }

    private static float ExpectedHarbourLaneCoverage(Image mask,Rect2 bounds,Vector3 start,Vector3 end,Vector3 lane,float width)
    {
        var size=new Vector2(mask.GetWidth(),mask.GetHeight());var scale=size/bounds.Size;
        var pixel=(new Vector2(lane.X,lane.Z)-bounds.Position)/bounds.Size*size-Vector2.One*.5f;
        int x=Mathf.FloorToInt(pixel.X),z=Mathf.FloorToInt(pixel.Y);
        var a=new Vector2(start.X,start.Z);var b=new Vector2(end.X,end.Z);
        // The baked mask takes the maximum over all road strokes. This stroke alone must support the lane.
        float At(int px,int pz)
        {
            var sample=bounds.Position+new Vector2(Math.Clamp(px,0,mask.GetWidth()-1)+.5f,
                Math.Clamp(pz,0,mask.GetHeight()-1)+.5f)/scale;
            float distance=sample.DistanceTo(Geometry2D.GetClosestPointToSegment(sample,a,b));
            return RoadMap.StrokeCoverage(distance,width/2,Mathf.Min(scale.X,scale.Y))/255f;
        }
        return Mathf.Lerp(Mathf.Lerp(At(x,z),At(x+1,z),pixel.X-x),
            Mathf.Lerp(At(x,z+1),At(x+1,z+1),pixel.X-x),pixel.Y-z);
    }

    private void CheckChiManStreetSurface(Image mask)
    {
        if(!HasKaiTakDrive)return;
        var road=HarbourRoads[_harbourRoadIndex["TD_105191"]];
        // Surveyed SPCA frontage: the offset towards the building enters its footprint.
        var center=new Vector3(557.6121f,0,-1814.7086f);
        var offset=new Vector3(-3.3202f,0,3.0375f);
        Color At(Vector3 p)
        {
            if(_harbourTail==null)return SampleHarbourSurface(mask,HarbourBounds,p);
            var step=HarbourBounds.Size/(Vector2)_harbourPixels;
            var key=(Vector2I)((new Vector2(p.X,p.Z)-HarbourBounds.Position)/step/PageSize).Floor();
            using var tile=DecodeHarbourTile(key);
            var origin=HarbourBounds.Position+step*(Vector2)(key*PageSize-Vector2I.One);
            return SampleHarbourSurface(tile,new Rect2(origin,step*PageEdge),p);
        }
        if(At(center).R<=.95f || At(center-offset).G<=.9f || At(center+offset).R>.05f || road.Width!=5f)
            throw new Exception("Chi Man Street must retain asphalt and pavement without painting asphalt through the surveyed SPCA frontage");
        GD.Print("ANTILA_CHI_MAN_SURFACE_OK: 5 m carriageway, roadside paving and an asphalt-free SPCA frontage");
    }

    private async Task CheckHarbour()
    {
        await CheckEastKowloon();
        await CheckWestCoast();
        await CheckTsuenWan();
        await CheckKwaiChung();
        CheckNorthwestDriveLengths();
        await CheckGovernmentMap();
        void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        int expectedRoutes=HasKwunTongTownCentre?22+_kowloonInfillRouteCount:HasKwunTongStarter?21:HasWongTaiSinConnections?20:HasShamShuiPoWaterfront?18:HasChoiHungDrive?17:HasDiamondHillDrive?16:HasKaiTakDrive?15:14;
        Check(_harbourRoutes.Count==expectedRoutes+(HasShaTinDrive?2:0)+_districtReturns.Count && HasSunTinWaiDrive==HasShaTinDrive &&
            (!HasKwunTongTownCentre || (HasKwunTongTownCentreDrive && HasKwunTongStarter)) &&
            (!HasKwunTongStarter || (HasKwunTongDrive && HasWongTaiSinConnections)) &&
            (!HasWongTaiSinConnections || (HasStonecuttersDrive && HasDiamondHillInterchangeDrive && HasPrinceEdwardRoadEastDrive)) &&
            (!HasShamShuiPoWaterfront || (HasStonecuttersDrive && HasChoiHungDrive)) &&
            (!HasChoiHungDrive || HasDiamondHillDrive) && (!HasDiamondHillDrive || HasKaiTakDrive),
            "Harbour route count or optional route identity changed");
        await CheckWongTaiSin();
        if(HasKaiTakDrive)await CheckKaiTak();
        if(HasDiamondHillDrive)await CheckDiamondHill();
        if(_fullWongTaiSinDistrict){await CheckWongTaiSinDistrictScenery();CheckChoiHungDistrictDrive();}
        if(HasShamShuiPoWaterfront){CheckShamShuiPoWaterfront();await CheckStonecuttersDrive();}
        if(HasKwunTongStarter)await CheckKwunTong();
        if(HasKwunTongTownCentre)await CheckKwunTongTownCentre();
        if(HasKowloonInfill)await CheckKowloonInfill();
        await CheckNorthwest();
        Check(HarbourBounds.Size.Y>3500 && IslandBounds.Size.X==4450 && HarbourBounds.Position.X<=IslandBounds.Position.X-80,"expanded harbour world extent");
        Check(_harbourRoutes[3].Points.Min(p=>p.X)<-190 && _harbourRoutes[3].Points.Max(p=>p.X)>1750,"Scenic drive must reach both expanded districts");
        Check(_islandDetails.Count(d=>d.Position.X < -300 && d.Position.Z>1100)>200,"Western street details missing");
        Check(_lots.Count(l=>l.Center.X < -300 && l.Center.Z>1100)>2000,"Central / Admiralty building massing missing");
        Check(_harbourRoutes[4].Points.Min(p=>p.X)<-1550 && _harbourRoutes[4].Points[0].DistanceTo(_harbourRoutes[4].Points[^1])<.12f,"Central route must reach the west and close");
        Check(KowloonNorthBounds.Size.Y>2100 && HarbourBounds.Position.Y<=KowloonNorthBounds.Position.Y-80,"North Kowloon extent missing");
        Check(_lots.Count(l=>l.Center.Z < -1200)>1500 && _islandDetails.Count(d=>d.Position.Z < -1200)>80,"North Kowloon buildings or street details missing");
        Check(_harbourRoutes[5].Points[^1].Z > -1200 && _harbourRoutes[5].Points[0].Z < -3200,"Kowloon drive must connect Jordan to Mong Kok");
        Check(HarbourBounds.Position.X<=-2780 && HarbourBounds.Position.Y<=-4880,"Western coastline / Sham Shui Po extent missing");
        Check(_lots.Count(l=>l.Center.Z < -3350)>3000 && _lots.Count(l=>l.Center.X < -1100 && l.Center.Z < 0)>500,"Western / northern building coverage missing");
        Check(KowloonCoastline.Count>0 && KowloonCoastline.SelectMany(p=>p).Min(p=>p.X)<-2500,"Sourced western coast missing");
        Check(_harbourRoutes[6].Points.Min(p=>p.X)<-1800 && _harbourRoutes[6].Points.Min(p=>p.Z)<-3900,"West drive must reach the coast and Sham Shui Po");
        Check(_harbourRoutes[7].Points[^1].DistanceTo(_harbourRoutes[5].Points[0])<.12f && _harbourRoutes[7].Points.Min(p=>p.Z)<-4000,"Mong Kok continuation must join Sham Shui Po");
        using(var mask=HarbourSurveyImage())
        {
            Color Surface(Vector3 p)=>SampleHarbourSurface(mask,HarbourBounds,p);
            int paved=0;
            foreach(var road in HarbourRoads.Take(RetainedHarbourRoadCount).Where(r=>!r.Tunnel && !r.Elevated))
                for(int i=1;i<road.Points.Count-1;i+=10)
                {
                    var p=road.Points[i];var side=(road.Points[i+1]-p).Normalized().Cross(Vector3.Up)*(road.Width/2+2);
                    Check(Surface(p).R>.95f,$"Harbour asphalt missing at {p}");
                    Check(Surface(p+side).G>.9f && Surface(p-side).G>.9f,$"Harbour roadside paving missing at {p}");paved++;
                }
            int junctionPaved=0;
            foreach(var id in new[]{"TD_8457","TD_9137","TD_9138","TD_57333"})
            {
                var road=HarbourRoads[_harbourRoadIndex[id]];int i=road.Points.Count/2;var p=road.Points[i];
                var side=(road.Points[i+1]-road.Points[i-1]).Normalized().Cross(Vector3.Up)*8;
                Check(Surface(p).R>.95f,$"Kwai Chung junction asphalt missing on {id} at {p}");
                Check(Surface(p+side).G>.9f && Surface(p-side).G>.9f,$"Kwai Chung junction pavement missing beside {id} at {p}");junctionPaved++;
            }
            Check(_lots.Count(l=>l.Center.Z>1100)>1900,"Island government building layout missing");
            GD.Print($"ANTILA_HARBOUR_SURFACES_OK: {paved} asphalt and paired pavement samples; island government massing");
            GD.Print($"ANTILA_WESTERN_JUNCTION_SURFACES_OK: {junctionPaved} source roads retain asphalt and paired pavement");
        }
        var start=Bus.Position;
        MapOpen=true;_UnhandledInput(new InputEventAction {Action="tunnel",Pressed=true});
        _UnhandledInput(new InputEventAction {Action="island",Pressed=true});
        _UnhandledInput(new InputEventKey {PhysicalKeycode=Key.J,Pressed=true});
        _UnhandledInput(new InputEventKey {PhysicalKeycode=Key.K,Pressed=true});
        _UnhandledInput(new InputEventKey {PhysicalKeycode=Key.L,Pressed=true});
        Check(!HarbourDrive && Bus.Position==start,"map must block the tunnel shortcut");
        MapOpen=false;Paused=true;_UnhandledInput(new InputEventAction {Action="tunnel",Pressed=true});
        _UnhandledInput(new InputEventAction {Action="island",Pressed=true});
        _UnhandledInput(new InputEventKey {PhysicalKeycode=Key.J,Pressed=true});
        _UnhandledInput(new InputEventKey {PhysicalKeycode=Key.K,Pressed=true});
        _UnhandledInput(new InputEventKey {PhysicalKeycode=Key.L,Pressed=true});
        Check(!HarbourDrive && Bus.Position==start,"pause must block the tunnel shortcut");
        Paused=false;_UnhandledInput(new InputEventKey {PhysicalKeycode=Key.L,Pressed=true});
        Check(HarbourDrive && CabView && Bus.Position.DistanceTo(_harbourRoutes[6].Points[0])<3,"West shortcut must start at the signed route origin");
        HarbourDrive=false;_UnhandledInput(new InputEventKey {PhysicalKeycode=Key.K,Pressed=true});
        Check(HarbourDrive && CabView && Bus.Position.DistanceTo(_harbourRoutes[5].Points[0])<3,"Kowloon shortcut must start at Mong Kok");
        HarbourDrive=false;_UnhandledInput(new InputEventKey {PhysicalKeycode=Key.J,Pressed=true});
        Check(HarbourDrive && CabView && Bus.Position.DistanceTo(_harbourRoutes[4].Points[0])<3,"Central shortcut must start the western loop");
        HarbourDrive=false;_UnhandledInput(new InputEventAction {Action="island",Pressed=true});
        Check(HarbourDrive && CabView && Bus.Position.DistanceTo(_harbourRoutes[3].Points[0])<3,"island shortcut must start at the scenic route");
        HarbourDrive=false;_UnhandledInput(new InputEventAction {Action="tunnel",Pressed=true});
        Check(HarbourDrive && CabView && Bus.Position.DistanceTo(_harbourRoutes[0].Points[0])<3,"tunnel shortcut must start at the approach in cab view");
        HarbourDrive=false;SetCab(false);Bus.ResetAt(Map.At(22,-7.3f),Map.Heading(22));
        await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
        CheckHarbourWalls();
        await CheckApproachLanes();
        await CheckHarbourClearance();
        var cameraProbe=new PhysicsShapeQueryParameters3D {Shape=new SphereShape3D {Radius=.4f},CollisionMask=1};
        foreach(var tube in CanonicalHarbourTunnels().Where(r=>r.Points.Count>100))
        {
            var p=tube.Points[tube.Points.Count/2];var f=(tube.Points[tube.Points.Count/2+1]-p).Normalized();
            Bus.ResetAt(p+f.Cross(Vector3.Up)*1.8f,Mathf.Atan2(-f.X,-f.Z));
            SetCab(false);UpdateCamera(1,true);
            cameraProbe.Transform=new(Basis.Identity,Camera.Position);
            Check(GetWorld3D().DirectSpaceState.IntersectShape(cameraProbe,1).Count==0,"Chase camera intersects tunnel shell");
            Check(Camera.Position.Y<p.Y+5,"Chase camera must stay below the tunnel roof");
        }
        await CheckHarbourDrives();
    }

    private void CheckHarbourWalls()
    {
        using var survey=new RoadSurvey(this);
        void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        foreach(var (p,land) in new[]{(new Vector3(-1600,0,-700),true),(new Vector3(-700,0,-4000),true),
            (new Vector3(-2000,0,-800),false),(new Vector3(-2600,0,-1000),false)})
        {
            using var ray=PhysicsRayQueryParameters3D.Create(p+Vector3.Up*1,p+Vector3.Down*2,1);
            Check((GetWorld3D().DirectSpaceState.IntersectRay(ray).Count>0)==land,$"Western land / sea collision mismatch at {p}");
        }
        int shoreWalls=0;
        foreach(var line in KowloonCoastline.Where((_,i)=>i%25==0))
        {
            var a=line[0];var b=line[1];var middle=(a+b)/2;var normal=(b-a).Orthogonal().Normalized();
            var p=new Vector3(middle.X,.6f,middle.Y);var side=new Vector3(normal.X,0,normal.Y);
            using var ray=PhysicsRayQueryParameters3D.Create(p+side*1.5f,p-side*1.5f,1);
            var hit=GetWorld3D().DirectSpaceState.IntersectRay(ray);
            Check(hit.Count>0 && (hit["collider"].AsGodotObject() as Node)!.GetParent().Name=="KowloonSeawall",$"Western seawall collision missing at {p}");shoreWalls++;
        }
        GD.Print($"ANTILA_COAST_COLLISION_OK: 4 land / sea probes; {shoreWalls} seawall probes");
        int walls=0;
        foreach(var road in CanonicalHarbourTunnels())
            for(int i=3;i<road.Points.Count-3;i++)
            {
                var p=road.Points[i];if(p.Y<-6.5f)continue;
                var side=(road.Points[i+1]-road.Points[i-1]).Cross(Vector3.Up).Normalized();
                foreach(int sign in new[]{-1,1})
                {
                    var origin=p+Vector3.Up*2.5f;
                    var hit=GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(origin,origin+side*sign*5.5f,1));
                    Check(hit.Count>0 && !(hit["collider"].AsGodotObject() as Node)!.GetParent().Name.ToString().StartsWith("Exterior"),$"Exterior cladding obscures tunnel wall at {p}");walls++;
                }
            }
        GD.Print($"ANTILA_HARBOUR_WALLS_OK: {walls} interior wall rays clear of exterior cladding");
    }

    private List<Vector3> SourcePath(params string[] ids)
    {
        var path=new List<Vector3>();
        foreach(var id in ids)
        {
            if(!_harbourRoadIndex.TryGetValue(id.TrimStart('-'),out int road))
                throw new Exception($"Physical test path requires source road {id}");
            var points=HarbourRoads[road].Points;
            var directed=id.StartsWith('-')?points.AsEnumerable().Reverse().ToList():points;
            if(path.Count>0 && path[^1].DistanceTo(directed[0])>=.12f)
                throw new Exception($"Physical test path is open at {id}");
            path.AddRange(directed.Skip(path.Count==0?0:1));
        }
        return path;
    }

    private async Task CheckHarbourDrives(int? driveIndex=null,
        IReadOnlyDictionary<string,(string[] SourceIds,float LaneSide,List<Vector3>? Guide)>? signedDrives=null,
        bool checkShaTinChassis=false,Action<int>? checkRide=null,Func<List<Vector3>,float,TestDriver>? driverFor=null)
    {
        void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        SetPhysicsProcess(false);HarbourDrive=true;Bus.AutomaticTest=true;Engine.TimeScale=4;
        var pointLaneData=new Dictionary<Vector3,(float Width,bool Elevated)>();
        foreach(var road in HarbourRoads)
            foreach(var point in road.Points)
                if(!pointLaneData.TryGetValue(point,out var prior) || road.Width<prior.Width)
                    pointLaneData[point]=(road.Width,road.Elevated);
        var ramp=_harbourRoutes[0].Points.Where(p=>p.Z>1080 && p.Z<1300).ToList();
        var flyovers=HarbourRoads.Where(r=>r.Name=="HOI FAI ROAD" && r.Points.Count>=18 && r.Points.All(p=>p.Y>6.9f))
            .Select((r,i)=>(Name:$"Hoi Fai flyover {i+1}",Points:r.Points));
        // Native one-way travel runs opposite the KMZ geometry on both Fung Mo approaches.
        var singleLaneApproaches=new[]{
            (Name:"Fung Mo single-lane approach TD_103438",Points:SourcePath("-TD_103438")),
            (Name:"Fung Mo single-lane approach TD_103954",Points:SourcePath("-TD_103954"))
        };
        var kwaiJunctionDrives=new[]{
            (Name:"Kwai Chung roundabout and Wing Shun approach",Points:SourcePath("-TD_57333","-TD_9137","-TD_8457","-TD_9138")),
            (Name:"Kwai Yue approach from Kwai Hei roundabout",Points:SourcePath("-TD_57784","-TD_8457","-TD_9097"))
        };
        var kingsParkDrive=(Name:"Wylie Road to King's Park Rise",
            Points:SourcePath("-TD_104667","-TD_104662","TD_104568","TD_104553","TD_104659"));
        const string hammerHillDetour="Po Kong Village → Hammer Hill → Fung Tak";
        const string hammerHillWestbound="Hammer Hill westbound flyover";
        const string hammerHillEastbound="Hammer Hill eastbound flyover";
        const string choiHungSideLoop="Choi Hung eastern return";
        const string lungCheungUnderpass="Lung Cheung Road underpass";
        bool DistrictApproach(string name)=>name is hammerHillWestbound or hammerHillEastbound or choiHungSideLoop or lungCheungUnderpass
            or DiamondHillInterchangeDriveName or PrinceEdwardRoadEastDriveName;
        var retainedDrives=_harbourRoutes.Take(ShaTinDriveIndex).Reverse();
        var drives=flyovers.Concat(new[]{(Name:"Hung Hing ramp bend",Points:_harbourRoutes[3].Points.Skip(130).Take(90).ToList()),(Name:"Wan Chai ramp bend",Points:_harbourRoutes[1].Points.Skip(130).Take(90).ToList()),(Name:"Lin Cheung ramp entry",Points:SourcePath("-TD_107047","-TD_105692","-TD_105753","-TD_107181","-TD_106798")),(Name:"South portal ramp",Points:ramp),(Name:"Hung Hom exit bend",Points:_harbourRoutes[2].Points.TakeLast(163).ToList())}).Concat(singleLaneApproaches).Concat(kwaiJunctionDrives).Append(kingsParkDrive).Concat(retainedDrives);
        if(HasDiamondHillDrive && driveIndex is null or DiamondHillDriveIndex)
            drives=drives.Append((hammerHillDetour,SourcePath("TD_103336","TD_103335","-TD_103343","-TD_103344","-TD_103311","-TD_103322",
                "-TD_103306","-TD_272463","-TD_103308","-TD_103305","-TD_109837","TD_103333","TD_103332","-TD_103325","-TD_103027",
                "-TD_103020","-TD_103024","-TD_103953","-TD_272447","TD_103849","TD_103848","-TD_115590","-TD_103942","-TD_115588","-TD_103384","-TD_103385")));
        if(HasChoiHungDrive && driveIndex is null or ChoiHungDriveIndex)
        {
            drives=drives.Append((hammerHillEastbound,SourcePath("-TD_283007","-TD_102871","-TD_102926","-TD_102857","-TD_102858",
                "-TD_104037","-TD_103672","-TD_104039","-TD_103021","-TD_103024")));
            drives=drives.Append((hammerHillWestbound,SourcePath("-TD_103027","-TD_103022","-TD_104038","-TD_103671","-TD_104036",
                "-TD_103844","TD_102858","TD_102857","-TD_102843","-TD_102872")));
            drives=drives.Append((choiHungSideLoop,SourcePath("-TD_273265","-TD_103017","-TD_103009","-TD_103863","-TD_103828","-TD_103827","-TD_103862","-TD_103017")));
            drives=drives.Append((lungCheungUnderpass,SourcePath("-TD_103429","-TD_103871","-TD_102964","-TD_103841","-TD_103832")));
        }
        if(HasKwunTongStarter && driveIndex is null or KwunTongDriveIndex)
            drives=drives.Append((KwunTongReturnName,SourcePath(_kwunTongReturnSourceIds)));
        int driveCount=0;
        var selectedDrives=signedDrives?.Select(drive=>(Name:drive.Key,Points:SourcePath(drive.Value.SourceIds))) ?? drives
            .Where(r=>(driveIndex==null || r.Name==_harbourRoutes[driveIndex.Value].Name ||
                (driveIndex==DiamondHillDriveIndex && r.Name==hammerHillDetour) || (driveIndex==ChoiHungDriveIndex && DistrictApproach(r.Name)) ||
                (driveIndex==KwunTongDriveIndex && r.Name==KwunTongReturnName)) &&
                (!OS.GetCmdlineUserArgs().Contains("--island-check") || r.Name==_harbourRoutes[3].Name) &&
                (!OS.GetCmdlineUserArgs().Contains("--central-check") || r.Name==_harbourRoutes[4].Name) &&
                (!OS.GetCmdlineUserArgs().Contains("--kowloon-check") || r.Name==_harbourRoutes[5].Name || r.Name==kingsParkDrive.Name) &&
                (!OS.GetCmdlineUserArgs().Contains("--west-check") || r.Name==_harbourRoutes[6].Name || r.Name==_harbourRoutes[7].Name) &&
                (!OS.GetCmdlineUserArgs().Contains("--northwest-check") || r.Name==_harbourRoutes[8].Name) &&
                (!OS.GetCmdlineUserArgs().Contains("--kwai-chung-check") || r.Name==_harbourRoutes[9].Name || r.Name.StartsWith("Kwai Chung ",StringComparison.Ordinal) || r.Name.StartsWith("Kwai Yue ",StringComparison.Ordinal)) &&
                (!OS.GetCmdlineUserArgs().Contains("--tsuen-wan-check") || r.Name==_harbourRoutes[10].Name) &&
                (!OS.GetCmdlineUserArgs().Contains("--west-coast-check") || r.Name==_harbourRoutes[11].Name) &&
                (!OS.GetCmdlineUserArgs().Contains("--east-kowloon-check") || r.Name==_harbourRoutes[12].Name) &&
                (!OS.GetCmdlineUserArgs().Contains("--wong-tai-sin-check") || r.Name==_harbourRoutes[13].Name));
        foreach(var route in selectedDrives)
        {
            bool interchange=route.Name==DiamondHillInterchangeDriveName;
            bool townCentre=route.Name==KwunTongTownCentreDriveName;
            var guide=signedDrives?[route.Name].Guide;
            var leftLaneExit=signedDrives!=null &&
                _kowloonAreaLeftLaneExits.TryGetValue(string.Join(' ',signedDrives[route.Name].SourceIds),out var exit)?exit:null;
            bool guided=guide!=null;
            var path=guide??(interchange?DiamondHillInterchangeTestPath(route.Points):route.Points);
            if(townCentre)
                path=SourcePath(KwunTongTownCentreRejoin).Concat(path.Skip(1)).ToList();
            var f=(path[1]-path[0]).Normalized();
            bool scenic=signedDrives!=null || _harbourRoutes.Skip(3).Any(r=>r.Name==route.Name) || route.Name is "Lin Cheung ramp entry" or "Hung Hing ramp bend" or hammerHillDetour or KwunTongReturnName || DistrictApproach(route.Name) || route.Name==kingsParkDrive.Name || route.Name.StartsWith("Fung Mo single-lane approach",StringComparison.Ordinal) || route.Name.StartsWith("Kwai Chung ",StringComparison.Ordinal) || route.Name.StartsWith("Kwai Yue ",StringComparison.Ordinal);
            float side=guided?0:signedDrives!=null?signedDrives[route.Name].LaneSide:interchange?0:scenic || _harbourRoutes.Take(3).Any(r=>r.Name==route.Name)?-1:1;
            float pursuitStrength=interchange?15f:12f,minimumTargetDistance=guided?1.25f:interchange?4f:6f;
            float heightTolerance=signedDrives!=null?.45f:1.5f;
            driveCount++;
            int routeIndex=_harbourRoutes.FindIndex(r=>r.Name==route.Name);
            bool district=routeIndex is >=ShaTinCentreIndex and <=LastDistrictIndex;
            if(district)
            {
                // Follow the whole circuit from the same straight launch as the player.
                int launch=DistrictTours[routeIndex-ShaTinCentreIndex].Launch;
                // The controller stops two samples before the end of a test
                // path. Keep driving through the join back to the launch.
                path=path.Skip(launch).Concat(path.Skip(1).Take(launch+(driverFor!=null?2:0))).ToList();
                f=(path[1]-path[0]).Normalized();
            }
            // The two consecutive bends at Chi Kiang Street need the full
            // turning radius. Set up in the outer lane of the one-way approach.
            int chiKiang=routeIndex==12?path.IndexOf(HarbourRoads[_harbourRoadIndex["TD_102550"]].Points[0]):-1;
            var routeLaneData=signedDrives!=null?SourceLaneData(signedDrives[route.Name].SourceIds):
                routeIndex>=0?RouteLaneData(routeIndex):route.Name==KwunTongReturnName?SourceLaneData(_kwunTongReturnSourceIds):null;
            var signedIds=signedDrives?[route.Name].SourceIds.Select(id=>id.TrimStart('-')).ToHashSet(StringComparer.Ordinal);
            bool checkCrossingChassis=signedIds!=null && signedIds.Overlaps(_soUkTaiPoDeckIds);
            // The short crest transitions need the same physics step used during play. A drive that checks its wheels in
            // every step takes steps of twice that length.
            Engine.TimeScale=checkCrossingChassis?1:checkRide!=null?2:4;
            var crossingAprons=checkCrossingChassis?_kowloonAreaTrimmedSegments
                .Where(entry=>signedIds!.Contains(entry.Key.Id) && _chingCheungModelJunctions.Contains(entry.Value.Name))
                .Select(entry=>entry.Value.Name).ToHashSet(StringComparer.Ordinal):null;
            bool SignedFloor(string? name)=>checkShaTinChassis
                ?IsShaTinRoadFloor(name) && signedIds!.Contains(name![5..])
                :name!=null && name.StartsWith("Road_",StringComparison.Ordinal) &&
                    (signedIds!.Contains(name[5..]) && _soUkTaiPoDeckIds.Contains(name[5..]) || crossingAprons!.Contains(name[5..]));
            (float Width,bool Elevated) LaneInfo(Vector3 p)
                =>routeLaneData!=null && routeLaneData.TryGetValue(p,out var routeInfo)?routeInfo:
                    pointLaneData.TryGetValue(p,out var pointInfo)?pointInfo:(12,false);
            float LaneWidth(Vector3 p){var lane=LaneInfo(p);return BusLaneCenterOffset(lane.Width,lane.Elevated);}
            // Start centred on a narrow local street, with enough road behind the rear axle at a dead end.
            bool narrowStart=driverFor!=null && !district && LaneInfo(path[0]).Width<HillLaneWidth;
            if(narrowStart)
            {
                path=path.Skip(2).ToList();
                f=(path[1]-path[0]).Normalized();
            }
            // Centre the bus on single-lane streets where the usual 1 m left offset won't fit.
            var driver=driverFor?.Invoke(path,path.Any(p=>LaneWidth(p)<1)?0:1);
            var lanes=signedDrives!=null?DriveLanes(signedDrives[route.Name].SourceIds,side):new();
            var eased=Array.Empty<float>();
            float Aside(int point,float side)
            {
                if(eased.Length>0)return eased[point];
                if(lanes.TryGetValue((path[point],path[point+1]),out float at))return at;
                var lane=LaneInfo(path[point]);
                return side*BusLaneCenterOffset(lane.Width,lane.Elevated);
            }
            if(lanes.Count>0 && side!=0)
            {
                // Where the lane moves over, the bus follows by 1 m in every 10 m, before a road narrows and after it widens.
                float way=Mathf.Sign(side);
                var ease=Enumerable.Range(0,path.Count-1).Select(point=>way*Aside(point,side)).ToArray();
                void Follow(int point,int other)=>ease[point]=Mathf.Min(ease[point],ease[other]+.1f*path[point].DistanceTo(path[other]));
                for(int point=1;point<ease.Length;point++)Follow(point,point-1);
                for(int point=ease.Length-2;point>=0;point--)Follow(point,point+1);
                eased=ease.Select(offset=>way*offset).ToArray();
            }
            var launchPosition=narrowStart?path[0]:path[0]+f.Cross(Vector3.Up)*Aside(0,side);
            Bus.ResetAt(launchPosition,Mathf.Atan2(-f.X,-f.Z));
            int peakRoadBodies=CheckDriveRoadWindow();
            Bus.TestThrottle=Bus.TestBrake=Bus.TestSteer=0;
            for(int frame=0;frame<10;frame++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
            int contacts=Bus.Collisions,closest=0,supportedChassis=0;
            double driven=Bus.DistanceDriven;float minY=0;
            float exitStation=0,exitClearance=float.PositiveInfinity;
            // From the left lane the bus swings about 8.6 m wide of the road's line where it turns back into Mei Tin Road.
            float farthest=lanes.Count>0?9:8;
            int tickLimit=Mathf.Max(22000,path.Count*20)*(checkRide!=null?4:1);
            for(int tick=0;tick<tickLimit && closest<path.Count-(guided?2:3);tick++)
            {
                float best=float.MaxValue;
                for(int i=Mathf.Max(0,closest-4),end=Mathf.Min(path.Count,closest+20);i<end;i++)
                {
                    float d=Bus.Position.DistanceTo(path[i]);
                    if(d<best){best=d;closest=i;}
                }
                bool underground=path[closest].Y<-1;
                bool tightTurn=false;
                if(scenic)
                    for(int i=Math.Max(1,closest-3);i<Math.Min(path.Count-1,closest+9);i++)
                        if((path[i]-path[i-1]).Normalized().Dot((path[i+1]-path[i]).Normalized())<.7f){tightTurn=true;break;}
                // Anticipate sharp source junctions before the steering-error threshold
                // reacts. The long bus needs time to unwind between staggered turns.
                int index=Mathf.Min(path.Count-2,closest+(interchange?9:tightTurn?5:underground?4:scenic?3:2));
                // The Yen Chow turn has consecutive 10 cm and 45 cm segments. Looking a
                // fixed number of vertices ahead there can leave the target behind the cab.
                // Several district roundabouts have very short surveyed arms.
                // Looking through a full five vertices can skip a complete exit.
                if((routeIndex is 6 or 12 || district) && tightTurn)
                {
                    float ahead=0;
                    index=closest;
                    while(index<path.Count-2 && ahead<(district?9:14))
                    {
                        ahead+=path[index].DistanceTo(path[index+1]);
                        index++;
                    }
                    index=Math.Min(index,path.Count-2);
                }
                var direction=(path[index+1]-path[index]).Normalized();
                bool outside=index<=chiKiang && path[index].DistanceTo(path[chiKiang])<50;
                var target=path[index]+direction.Cross(Vector3.Up)*Aside(index,outside?1:side);
                if(guided)
                {
                    var projection=path[closest];
                    float guideGap=float.MaxValue;
                    for(int segment=Math.Max(0,closest-1);segment<=Math.Min(path.Count-2,closest);segment++)
                    {
                        var candidate=Geometry3D.GetClosestPointToSegment(Bus.Position,path[segment],path[segment+1]);
                        float gap=Bus.Position.DistanceTo(candidate);
                        if(gap>=guideGap)continue;
                        guideGap=gap;projection=candidate;index=segment;
                    }
                    Check(guideGap<1.25f,$"Harbour drive left its reviewed steering line on {route.Name}: {Bus.Position}, {guideGap:0.00} m");
                    // Project onto the short, reviewed curve before aiming ahead through the tight junction.
                    float preview=1.4f;
                    while(index<path.Count-2 && projection.DistanceTo(path[index+1])<preview)
                    {
                        preview-=projection.DistanceTo(path[index+1]);
                        projection=path[++index];
                    }
                    target=projection.MoveToward(path[index+1],preview);
                }
                var delta=target-Bus.Position;float error=Mathf.AngleDifference(Bus.Rotation.Y,Mathf.Atan2(-delta.X,-delta.Z));
                Bus.TestSteer=Mathf.Clamp(Mathf.Atan(pursuitStrength*Mathf.Sin(error)/Mathf.Max(minimumTargetDistance,delta.Length()))/Mathf.DegToRad(32),-1,1);
                float speed=interchange?2.5f:tightTurn?3:Mathf.Abs(error)>.22f?4.5f:underground?11:6;
                if(guided)speed=Mathf.Min(speed,3);
                if(driver!=null)(Bus.TestSteer,speed)=driver.Drive(Bus.Position,Bus.Rotation.Y,Bus.Steering,Bus.Speed,closest);
                Bus.TestBrake=Bus.Speed>speed?1:0;Bus.TestThrottle=Bus.TestBrake==0?1:0;
                minY=Mathf.Min(minY,Bus.Position.Y);
                if(tick%120==0)peakRoadBodies=Math.Max(peakRoadBodies,CheckDriveRoadWindow());
                if(tick%1500==0)GD.Print($"ANTILA_HARBOUR_PROGRESS: {route.Name} {closest}/{path.Count}, speed {Bus.Kmh:0} km/h");
                Check(Bus.Collisions==contacts,$"Harbour contact on {route.Name}: {Bus.Position}, node {closest}, road {path[closest]}, off-centre {best}, pitch {Bus.Rotation.X}");
                checkRide?.Invoke(closest);
                if(leftLaneExit!=null)
                {
                    var (station,clearance)=KowloonAreaExitLanePose(leftLaneExit);
                    if(station>=leftLaneExit.CheckAfter)
                    {
                        Check(clearance>=0,$"Harbour drive entered the oncoming lane on {route.Name}: {clearance:0.00} m clearance at {station:0.0} m");
                        exitStation=Mathf.Max(exitStation,station);
                        exitClearance=Mathf.Min(exitClearance,clearance);
                    }
                }
                float expectedY=path[closest].Y;
                if(signedDrives!=null)
                {
                    var at=new Vector2(Bus.Position.X,Bus.Position.Z);
                    float horizontalDistance=float.MaxValue;
                    for(int segment=Math.Max(0,closest-1);segment<=Math.Min(path.Count-2,closest);segment++)
                    {
                        var from=path[segment];var to=path[segment+1];
                        var origin=new Vector2(from.X,from.Z);var axis=new Vector2(to.X-from.X,to.Z-from.Z);
                        if(axis.LengthSquared()==0)continue;
                        float along=Mathf.Clamp((at-origin).Dot(axis)/axis.LengthSquared(),0,1);
                        float gap=at.DistanceSquaredTo(origin+axis*along);
                        if(gap>=horizontalDistance)continue;
                        horizontalDistance=gap;expectedY=Mathf.Lerp(from.Y,to.Y,along);
                    }
                }
                if(!(best<farthest && Bus.Position.Y>-40 && Mathf.Abs(Bus.Position.Y-expectedY)<heightTolerance))
                {
                    var position=Bus.Position;
                    using var floorRay=PhysicsRayQueryParameters3D.Create(position+Vector3.Up,position-Vector3.Up*5,1);
                    using var floor=GetWorld3D().DirectSpaceState.IntersectRay(floorRay);
                    float maximumRise=checkShaTinChassis?BusEnvelopeLength*ShaTinMaximumGrade:BusEnvelopeLength/2*.12f;
                    if((checkShaTinChassis || checkCrossingChassis) && best<farthest && position.Y>-40 && position.Y>expectedY &&
                        position.Y-expectedY<maximumRise+.08f && SignedDriveBodySupported(expectedY,floor,SignedFloor))
                        supportedChassis++;
                    else
                    {
                        string support=floor.Count==0?"none":$"{(floor["collider"].AsGodotObject() as Node)?.GetPath()} at {floor["position"].AsVector3()}";
                        string floorContacts=string.Join(", ",Enumerable.Range(0,Bus.GetSlideCollisionCount()).Select(index=>
                        {
                            var hit=Bus.GetSlideCollision(index);
                            return $"{(hit.GetCollider() as Node)?.GetPath()} at {hit.GetPosition()}, normal {hit.GetNormal()}";
                        }));
                        throw new Exception($"Harbour road departure {route.Name}: {position}, node {closest}, road {path[closest]}, expected y={expectedY:0.000}, off-centre {best}, pitch {Bus.Rotation.X}, grounded={Bus.IsOnFloor()}, support={support}, slide contacts={floorContacts}");
                    }
                }
                await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
            }
            if(driver!=null && district)
            {
                float gap=Bus.Position.DistanceTo(launchPosition);
                Check(gap<3,$"Did not return to the starting lane on {route.Name}: {gap:0.00} m");
                // Leave room for lane offset, but detect odometer drift late in a long session.
                double length=0;
                for(int i=1;i<route.Points.Count;i++)
                {
                    var span=route.Points[i]-route.Points[i-1];
                    length+=new Vector2(span.X,span.Z).Length();
                }
                double distance=Bus.DistanceDriven-driven;
                Check(Math.Abs(distance-length)<length*.02,$"Odometer on {route.Name}: {distance:0} m for {length:0} m of road");
                GD.Print($"ANTILA_DISTRICT_RETURN_OK: {route.Name}, {gap:0.00} m from launch");
            }
            Check(Bus.Position.DistanceTo(path[^1])<(guided?GuidedDriveEndTolerance:18) && Bus.Collisions==contacts,$"Harbour drive failed {route.Name}: {Bus.Position}, {closest}/{path.Count}, contacts {Bus.Collisions-contacts}");
            if(leftLaneExit!=null)
            {
                Check(exitStation>=leftLaneExit.Stations[^1]-GuidedDriveEndTolerance,$"Harbour drive did not complete the left-lane exit on {route.Name}");
                GD.Print($"ANTILA_KOWLOON_AREA_LEFT_LANE_EXIT_OK: {route.Name}; {leftLaneExit.CheckAfter:0.0}–{exitStation:0.0} m; minimum centreline clearance {exitClearance:0.00} m");
            }
            if(route.Name==_harbourRoutes[0].Name || route.Name==_harbourRoutes[2].Name)Check(minY<-30,"bus must descend through the harbour tunnel");
            if(townCentre)
            {
                Check(closest>=route.Points.Count,"Kwun Tong Town Centre must physically rejoin the retained Kwun Tong Road carriageway");
                GD.Print($"ANTILA_KWUN_TONG_TOWN_CENTRE_REJOIN_OK: bus reached retained {KwunTongTownCentreRejoin}");
            }
            GD.Print($"ANTILA_DRIVE_STREAMING_OK: {route.Name}, peak {peakRoadBodies}/{_roads.Cells.Count} road bodies sampled");
            GD.Print($"ANTILA_HARBOUR_DRIVE_OK: {route.Name}; {Bus.DistanceDriven-driven:0} m; minimum y={minY:0.0}; no contacts");
            if(checkShaTinChassis)GD.Print($"ANTILA_SHA_TIN_CHASSIS_OK: {supportedChassis} grounded poses confirmed along the pitched bus body");
            if(checkCrossingChassis)GD.Print($"ANTILA_SO_UK_TAI_PO_CHASSIS_OK: {supportedChassis} grounded poses confirmed along the pitched bus body");
        }
        if(driveIndex==ChoiHungDriveIndex)
            Check(driveCount==(HasWongTaiSinConnections?7:5),$"Wong Tai Sin district physical test ran an incomplete suite: {driveCount} paths");
        if(driveIndex==KwunTongDriveIndex)
            Check(driveCount==2,$"Kwun Tong physical test requires both the outward route and Hoi Yuen return: {driveCount} paths");
        if(driveIndex==KwunTongTownCentreDriveIndex)
            Check(driveCount==1,$"Kwun Tong Town Centre physical test must drive the reviewed loop once: {driveCount} paths");
        if(driveIndex.HasValue && HasKowloonInfillDrive(driveIndex.Value))
            Check(driveCount==1,$"Kowloon infill physical test must drive the selected itinerary once: {driveCount} paths");
        GD.Print($"ANTILA_HARBOUR_DRIVE_SUITE_OK: {driveCount} physical drive paths");
        Bus.TestThrottle=Bus.TestBrake=Bus.TestSteer=0;Bus.AutomaticTest=false;HarbourDrive=false;Engine.TimeScale=1;
        Bus.ResetAt(Map.At(22,-7.3f),Map.Heading(22));SetPhysicsProcess(true);
    }

    private async void CaptureHarbour()
    {
        SelfTest=true;SetProcess(false);SetPhysicsProcess(false);Bus.SetPaused(true);Hud.Visible=false;Bus.Model.Visible=false;
        Camera.Far=5000;
        var mid=_harbourRoutes[0].Points.MinBy(p=>Mathf.Abs(p.Z-200));
        foreach(var (name,p,target) in new[]{
            ("hung-hom-portal",new Vector3(850,12,-785),new Vector3(823,1,-685)),
            ("tunnel-interior",mid+new Vector3(-1.8f,2.6f,0),mid+new Vector3(11,2.6f,80)),
            ("island-exit",new Vector3(1150,22,1320),new Vector3(1070,0,1220)),
            ("harbour-overview",new Vector3(1800,1350,1100),new Vector3(500,0,260))})
        {
            PrepareWorldAt(p.Y<20?p:target);
            await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
            Camera.Position=p;Camera.LookAt(target);
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);RenderingServer.ForceDraw(false);
            GetViewport().GetTexture().GetImage().SavePng(ProjectSettings.GlobalizePath($"res://evidence/harbour/{name}.png"));
        }
        var entry=_harbourRoutes[0].Points;int at=entry.FindIndex(p=>p.Z>-620);
        var direction=(entry[at+1]-entry[at]).Normalized();
        Bus.ResetAt(entry[at]+direction.Cross(Vector3.Up)*1.8f,Mathf.Atan2(-direction.X,-direction.Z));
        SetCab(true);Hud.Visible=true;HarbourDrive=true;NoticeTime=0;Hud.QueueRedraw();
        await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);RenderingServer.ForceDraw(false);
        GetViewport().GetTexture().GetImage().SavePng(ProjectSettings.GlobalizePath("res://evidence/harbour/driving-cab.png"));
        MapOpen=true;Hud.QueueRedraw();
        await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);RenderingServer.ForceDraw(false);
        GetViewport().GetTexture().GetImage().SavePng(ProjectSettings.GlobalizePath("res://evidence/harbour/map.png"));
        GD.Print("ANTILA_HARBOUR_CAPTURE_OK");QuitGame();
    }
}
