using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

public partial class Main
{
    private string? _kowloonAreaLayoutSha256;

    // Index the bundled UTF-8 source without creating a document tree for every coordinate.
    // Slices share the input bytes and die with the loading pass.
    private static Dictionary<string,ReadOnlyMemory<byte>> MapFields(ReadOnlyMemory<byte> bytes)
    {
        var fields=new Dictionary<string,ReadOnlyMemory<byte>>(StringComparer.Ordinal);
        var reader=new Utf8JsonReader(bytes.Span);
        if(!reader.Read() || reader.TokenType!=JsonTokenType.StartObject)throw new JsonException("Expected a map object");
        while(reader.Read() && reader.TokenType==JsonTokenType.PropertyName)
        {
            string key=reader.GetString()!;
            reader.Read();
            int start=(int)reader.TokenStartIndex;
            reader.Skip();
            fields.Add(key,bytes[start..(int)reader.BytesConsumed]);
        }
        if(reader.TokenType!=JsonTokenType.EndObject || reader.Read())throw new JsonException("Invalid map object");
        return fields;
    }

    private static void ReadMapRows(ReadOnlyMemory<byte> rows,Action<JsonElement> visit)
    {
        var reader=new Utf8JsonReader(rows.Span);
        if(!reader.Read() || reader.TokenType!=JsonTokenType.StartArray)throw new JsonException("Expected map rows");
        while(reader.Read() && reader.TokenType!=JsonTokenType.EndArray)
        {
            int start=(int)reader.TokenStartIndex;
            reader.Skip();
            using var row=JsonDocument.Parse(rows[start..(int)reader.BytesConsumed]);
            visit(row.RootElement);
        }
    }

    private void BuildGovernmentBuildings()
    {
        _city=new Node3D {Name="GovernmentBuildings"};AddChild(_city);
        IEnumerable<string> layouts=new[]{"building-layout","island-building-layout","kowloon-north-layout","west-kowloon-layout","lai-chi-kok-layout","kwai-chung-layout","tsuen-wan-layout","west-coast-layout","east-kowloon-layout"};
        if(HasKwunTongStarter)layouts=layouts.Append("kwun-tong-layout");
        if(HasKwunTongTownCentre)layouts=layouts.Append("kwun-tong-town-layout");
        if(HasKowloonInfill)layouts=layouts.Append("kowloon-infill-layout");
        if(HasKowloonAreaBuildings)layouts=layouts.Append(AreaBuildingLayout);
        var infillCells=new HashSet<string>(StringComparer.Ordinal);
        var areaCells=new HashSet<string>(StringComparer.Ordinal);
        foreach(var layout in layouts)
        {
            var bytes=FileAccess.GetFileAsBytes($"res://Data/{layout}.json");
            if(layout==AreaBuildingLayout)_kowloonAreaLayoutSha256=Convert.ToHexString(SHA256.HashData(bytes));
            var fields=MapFields(bytes);
            var cells=layout switch{"kowloon-infill-layout"=>infillCells,AreaBuildingLayout=>areaCells,_=>null};
            ReadMapRows(fields["pavement_patches"],patch=>
            {
                var center=patch.GetProperty("center");
                _pavementPatches.Add((new(center[0].GetSingle(),center[1].GetSingle()),patch.GetProperty("polygon").EnumerateArray()
                    .Select(p=>new Vector2(p[0].GetSingle(),p[1].GetSingle())).ToArray()));
            });
            ReadMapRows(fields["buildings"],b=>
            {
                var center=b.GetProperty("center");
                cells?.Add(FormattableString.Invariant($"{Math.Floor(center[0].GetDouble()/128)}_{Math.Floor(center[1].GetDouble()/128)}"));
                if(b.TryGetProperty("open_top_support",out var openTopSupport)&&openTopSupport.GetBoolean())return;
                var rings=b.GetProperty("rings").EnumerateArray().Select(ring=>ring.EnumerateArray()
                    .Select(p=>new Vector2(p[0].GetSingle(),p[1].GetSingle())).ToArray()).ToArray();
                var polygon=rings[0];
                var bounds=new Rect2(polygon[0],Vector2.Zero);
                foreach(var point in polygon)bounds=bounds.Expand(point);
                // Courtyards remain paved; street furniture conservatively avoids the outer ring.
                var at=new Vector2(center[0].GetSingle(),center[1].GetSingle());
                float height=b.GetProperty("height").GetSingle();
                _lots.Add((new(at.X,0,at.Y),height,polygon,bounds));
                float lift=RegisterShaTinBuildingSeat(b,at,height,rings,bounds);
                if(height>8)FitShops(b,polygon,lift);
            });
        }
        BuildShaTinBuildingFoundations();
        BuildBuildingStreaming(infillCells,areaCells);
        GD.Print($"ANTILA_SCENERY: {_lots.Count} CSDI building parts; surveyed footprints and roof heights; generated facade atlas");
    }

    private async System.Threading.Tasks.Task CheckBuildings()
    {
        var original=Bus.Position;PrepareWorldAt(original);
        var meshes=_city.FindChildren("*","MeshInstance3D",true,false).Cast<MeshInstance3D>().ToArray();
        var visual=meshes.Where(m=>m.Name.ToString().StartsWith("District")).ToArray();
        var collision=meshes.Where(m=>m.Name.ToString().StartsWith("Collision")).ToArray();
        var textureInstances=new Dictionary<string,HashSet<ulong>>();
        foreach(var material in visual.SelectMany(m=>Enumerable.Range(0,m.Mesh.GetSurfaceCount()).Select(m.Mesh.SurfaceGetMaterial)).OfType<StandardMaterial3D>())
        {
            string family=material.ResourceName.StartsWith("CSDI_facade_")?"facade":material.ResourceName.StartsWith("CSDI_shopfront_variety")?"variety":material.ResourceName.StartsWith("CSDI_shopfront")?"shopfront":"";
            if(family=="" || material.AlbedoTexture==null)continue;
            if(!textureInstances.TryGetValue(family,out var ids))textureInstances[family]=ids=new HashSet<ulong>();
            ids.Add(material.AlbedoTexture.GetInstanceId());
        }
        var duplicateTextures=textureInstances.Where(pair=>pair.Value.Count>1).Select(pair=>$"{pair.Key}={pair.Value.Count}").ToArray();
        var invalidCollisionShapes=collision.Count(m=>m.FindChildren("*","CollisionShape3D",true,false).Cast<CollisionShape3D>().SingleOrDefault()?.Shape is not ConcavePolygonShape3D);
        int retainedCollisionMeshes=collision.Count(m=>m.Mesh!=null);
        var materials=visual.SelectMany(m=>Enumerable.Range(0,m.Mesh.GetSurfaceCount()).Select(m.Mesh.SurfaceGetMaterial))
            .OfType<StandardMaterial3D>().Where(m=>m.ResourceName.StartsWith("CSDI_facade")).DistinctBy(m=>m.ResourceName).ToArray();
        if(visual.Length<50 || visual.Length!=collision.Length || materials.Length!=4 || materials.Any(m=>m.AlbedoTexture==null)
            || collision.Any(m=>m.Visible || m.FindChildren("*","CollisionShape3D",true,false).Count!=1)
            || retainedCollisionMeshes!=0 || invalidCollisionShapes!=0 || textureInstances.Count!=3 || duplicateTextures.Length>0)
            throw new Exception($"Government building resource ownership invalid: {retainedCollisionMeshes} hidden meshes retained, {invalidCollisionShapes} invalid trimesh shapes, textures [{string.Join(", ",duplicateTextures)}]");
        if(_lots.Count<1500 || _lots.Count(l=>l.Height>75)<70 || _lots.Max(l=>l.Height)<240)
            throw new Exception("Government building density or height variation lost");
        foreach(var texture in _buildingTextures.Values)
        {
            using var image=texture.GetImage();
            if(!image.HasMipmaps())throw new Exception("Shared building atlas lost mipmaps: "+texture.ResourcePath);
        }
        int facadeEdges=0;
        foreach(var mesh in visual)
            for(int surface=0;surface<mesh.Mesh.GetSurfaceCount();surface++)
            {
                if(!mesh.Mesh.SurfaceGetMaterial(surface).ResourceName.StartsWith("CSDI_facade"))continue;
                using var arrays=mesh.Mesh.SurfaceGetArrays(surface);
                var points=arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                var uv=arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
                var indices=arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
                // Sample triangles across every chunk, including partial tiles at narrow corners.
                int step=Math.Max(3,indices.Length/600*3);
                for(int i=0;i+2<indices.Length;i+=step)
                    for(int edge=0;edge<3;edge++)
                    {
                        int a=indices[i+edge],b=indices[i+(edge+1)%3];
                        var textureMetres=(uv[b]-uv[a])*new Vector2(6/.496f,6.4f/.496f);
                        if(Mathf.Abs(points[a].DistanceTo(points[b])-textureMetres.Length())>.04f)
                            throw new Exception($"Facade windows stretch at {mesh.Name}, surface {surface}");
                        facadeEdges++;
                    }
            }
        if(facadeEdges<5000)throw new Exception("Too few facade edges checked");
        using(var mask=DistrictSurveyImage())
        using(var harbourMask=HarbourSurveyImage())
            foreach(var patch in _pavementPatches)
            {
                bool district=Map.Bounds.HasPoint(patch.Center);var bounds=district?Map.Bounds:HarbourBounds;
                var image=district?mask:harbourMask;var uv=(patch.Center-bounds.Position)/bounds.Size;
                if(image.GetPixel((int)(uv.X*image.GetWidth()),(int)(uv.Y*image.GetHeight())).G<.99f)
                    throw new Exception("Unpaved gap between building pads at " + patch.Center);
            }
        GD.Print($"ANTILA_PAVING_OK: {_pavementPatches.Count} small enclosed pavement gaps filled");
        using var kowloonLayout = JsonDocument.Parse(FileAccess.GetFileAsString("res://Data/building-layout.json"));
        var landmarkIds = new HashSet<int> {336429, 336430, 1108244369, 1810141373, 1108244351, 1108244354, 1108244403};
        var landmarks = kowloonLayout.RootElement.GetProperty("buildings").EnumerateArray()
            .Where(b => landmarkIds.Contains(b.GetProperty("id").GetInt32())).ToArray();
        if (!landmarkIds.SetEquals(landmarks.Select(b => b.GetProperty("id").GetInt32())))
            throw new Exception("Kowloon Park and the Tsim Sha Tsui waterfront need all restored landmark roofs");
        var landmarkRoofs = landmarks
            .Select(b => { var p = b.GetProperty("center"); return new Vector3(p[0].GetSingle(), 0, p[1].GetSingle()); })
            .ToHashSet();
        var roofs=_lots.Where((lot,i)=>i%41==0 || landmarkRoofs.Contains(lot.Center))
            .Concat(_lots.OrderByDescending(lot=>lot.Height).Take(10)).Select(lot=>(lot.Center,lot.Height));
        int checkedRoofs=await CheckBuildingRoofs(roofs);
        GD.Print($"ANTILA_BUILDINGS_OK: {_lots.Count} derived CSDI parts, {visual.Length} spatial chunks, 4 textured materials, heights {_lots.Min(l=>l.Height):0.0}–{_lots.Max(l=>l.Height):0.0} m, {checkedRoofs} roof collision probes, {facadeEdges} facade edges at consistent window scale");
    }

    private async System.Threading.Tasks.Task<int> CheckBuildingRoofs(IEnumerable<(Vector3 Center,float Height)> roofs)
    {
        var original=Bus.Position;
        int checkedRoofs=0;
        bool priorStreamingCheck=_buildingStreamingCheck;_buildingStreamingCheck=true;
        try
        {
            await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
            foreach(var lot in roofs
                .OrderBy(l=>Mathf.FloorToInt(l.Center.X/1000f)).ThenBy(l=>Mathf.FloorToInt(l.Center.Z/1000f))
                .ThenBy(l=>l.Center.X).ThenBy(l=>l.Center.Z))
            {
                if(PrepareBuildingProbe(lot.Center))await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
                float roof=lot.Height+ShaTinBuildingBase(new(lot.Center.X,lot.Center.Z));
                using var ray=PhysicsRayQueryParameters3D.Create(lot.Center+Vector3.Up*(roof+.4f),lot.Center+Vector3.Up*(roof-.1f),1);
                var hit=GetWorld3D().DirectSpaceState.IntersectRay(ray);
                if(hit.Count==0 || Mathf.Abs(hit["position"].AsVector3().Y-roof)>.05f)
                {
                    // A new street's passage through a low building opens its roof.
                    var top=new Vector3(lot.Center.X,roof,lot.Center.Z);
                    if(Passages().Any(passage=>passage.Planes.All(plane=>plane.DistanceTo(top)<=0)))continue;
                    throw new Exception($"Surveyed roof collision mismatch at {lot.Center}, roof={roof}");
                }
                checkedRoofs++;
            }
        }
        finally
        {
            try { PrepareWorldAt(original);await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame); }
            finally { _buildingStreamingCheck=priorStreamingCheck; }
        }
        return checkedRoofs;
    }

    private void CheckAssetDetails()
    {
        void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        Check(!_harbour.FindChildren("RoadSurface","MeshInstance3D",true,false).Cast<MeshInstance3D>().Any(),
            "Hidden harbour RoadSurface must be skipped at import instead of retaining its render and shadow buffers");
        var importedMaterials=FindChildren("*","MeshInstance3D",true,false).Cast<MeshInstance3D>().Where(m=>m.Mesh!=null)
            .SelectMany(m=>Enumerable.Range(0,m.Mesh.GetSurfaceCount()).Select(m.Mesh.SurfaceGetMaterial)).OfType<StandardMaterial3D>()
            .Concat(FindChildren("*","MultiMeshInstance3D",true,false).Cast<MultiMeshInstance3D>().Where(m=>m.Multimesh?.Mesh!=null)
                .SelectMany(m=>Enumerable.Range(0,m.Multimesh!.Mesh.GetSurfaceCount()).Select(m.Multimesh.Mesh.SurfaceGetMaterial)).OfType<StandardMaterial3D>()).ToArray();
        foreach(var (materialPrefix,textureName) in new[]{("Antila_banyan bark","banyan-bark"),("Antila_banyan leaf cutout","banyan-leaves"),
            ("Antila_tactile_ochre","pavement-stone"),("CHT_exterior_stone","pavement-stone"),("CHT_asphalt","asphalt")})
        {
            string path=$"res://Assets/Textures/{textureName}.png";var texture=GD.Load<Texture2D>(path);
            var matches=importedMaterials.Where(m=>m.ResourceName.StartsWith(materialPrefix,StringComparison.Ordinal)).ToArray();
            Check(matches.Length>0,$"Expected imported {materialPrefix} material");
            Check(texture!=null && matches.All(m=>m.AlbedoTexture is { } albedo && albedo.ResourcePath==path && albedo.GetInstanceId()==texture.GetInstanceId()),
                $"Imported {materialPrefix} materials must share canonical texture {path}");
        }
        var sun=FindChildren("*","DirectionalLight3D",true,false).Cast<DirectionalLight3D>().Single();
        Check(sun.LightCullMask==1,"Sun must exclude the tunnel render layer");
        var ceilings=_harbour.FindChildren("Ceiling*","MeshInstance3D",true,false).Cast<MeshInstance3D>()
            .Where(mesh=>!IsKowloonAreaInteriorMesh(mesh.Name)).ToArray();
        Check(ceilings.Length==2 && ceilings.All(m=>m.Layers==2 && m.CastShadow==GeometryInstance3D.ShadowCastingSetting.DoubleSided),"Both tunnel roofs need double-sided shadows and indoor lighting");
        var original=Bus.Position;
        foreach(var road in CanonicalHarbourTunnels().Where(r=>r.Points.Count>100))
        {
            var p=road.Points[road.Points.Count/2];
            Bus.Position=p;UpdateVehicleLighting();
            Check(_vehicleMeshes.All(m=>m.Layers==2),"Bus and cab must leave sunlight inside either tube");
            Check(!InsideTunnel(new(p.X,2,p.Z)),"Surface above tunnel must remain in daylight");
        }
        Bus.Position=original;UpdateVehicleLighting();
        Check(_vehicleMeshes.All(m=>m.Layers==1),"Vehicle daylight must restore on return to the service");
        CheckFittings();
        var body=Bus.Model.FindChildren("bus_Body*","MeshInstance3D",true,false).Cast<MeshInstance3D>().Single();
        var triangles=body.Mesh.GetFaces().Concat(_fittings["Coachwork"].GetFaces())
            .Concat(_fittings["Saloon"].GetFaces()).Concat(_fittings["BoardingLamps"].GetFaces())
            .Concat(Bus.Model.FindChildren("Wheel_*","MeshInstance3D",true,false)
            .Cast<MeshInstance3D>().SelectMany(m=>m.Mesh.GetFaces().Select(p=>m.Transform*p))).ToArray();
        bool Intersects(Vector3 from,Vector3 to)
        {
            var lo=from.Min(to);var hi=from.Max(to);
            for(int i=0;i<triangles.Length;i+=3)
            {
                var a=triangles[i];var b=triangles[i+1];var c=triangles[i+2];
                var min=a.Min(b).Min(c);var max=a.Max(b).Max(c);
                if(min.X>hi.X || min.Y>hi.Y || min.Z>hi.Z || max.X<lo.X || max.Y<lo.Y || max.Z<lo.Z)continue;
                if(Geometry3D.SegmentIntersectsTriangle(from,to,a,b,c).VariantType!=Variant.Type.Nil)return true;
            }
            return false;
        }
        foreach(float z in new[]{-4.2f,-.45f})
        {
            // Follow both shoulders through the inner trim and all the way to the aisle.
            foreach(float side in new[]{-.24f,0,.24f})
            foreach(float height in new[]{.73f,1.35f,2.24f})
                Check(!Intersects(new(-1.6f,height,z+side),new(.17f,height,z+side)),$"Blocked path to aisle at {z}, {height}");
            foreach(float edge in new[]{-.5f,.5f})Check(!Intersects(new(-1.6f,.9f,z+edge),new(-.6f,.9f,z+edge)),"Wheel/body intrudes into the boarding opening");
            Check(Intersects(new(-1.12f,.8f,z),new(-1.12f,.3f,z)),"Door opening needs a modeled boarding step");
        }
        for(int step=0;step<10;step++)
        {
            float z=-1.08f-step*.26f,h=.66f+(step+1)*.188f;
            Check(Intersects(new(.75f,h+.02f,z),new(.75f,h-.02f,z)) &&
                !Intersects(new(.75f,h+.02f,z),new(.75f,h+1.4f,z)),$"Missing tread or blocked stair {step}");
        }
        foreach(var seat in _seats)
        {
            var sole=seat.Position+new Vector3(0,-.433f,-.5f);
            Check(Intersects(sole+Vector3.Up*.01f,sole-Vector3.Up*.01f) &&
                  !Intersects(sole+Vector3.Up*.01f,sole+Vector3.Up*.4f),$"Missing floor or blocked legroom at {sole}");
        }
        var glass=FindChildren("*","MeshInstance3D",true,false).Cast<MeshInstance3D>().Where(m=>m.Mesh!=null)
            .SelectMany(m=>Enumerable.Range(0,m.Mesh.GetSurfaceCount()).Select(m.Mesh.SurfaceGetMaterial))
            .OfType<StandardMaterial3D>().Where(m=>m.ResourceName.Contains("shelter tinted glass")).ToArray();
        Check(glass.Length>=3 && glass.All(m=>m.Transparency==BaseMaterial3D.TransparencyEnum.Alpha && m.AlbedoColor.A<.3f),"Shelter panes must import with blended transparency");
        GD.Print("ANTILA_ASSET_DETAILS_OK: both tunnel lighting layers, daylight restore, two open vestibules and steps, transparent shelter glazing");
    }

    private async void ReviewScenery()
    {
        SelfTest=true;SetProcess(false);SetPhysicsProcess(false);Bus.SetPaused(true);
        SetCab(false);Bus.Model.Visible=false;Hud.Visible=false;
        bool footpaths=OS.GetCmdlineUserArgs().Contains("--footpath-review");
        bool roads=OS.GetCmdlineUserArgs().Contains("--road-review");
        string folder=(OS.GetCmdlineUserArgs().Contains("--before")?"before-":"")+(roads?"road-review":footpaths?"footpath-review":"building-review");
        System.IO.Directory.CreateDirectory(ProjectSettings.GlobalizePath("res://evidence/"+folder));
        await ToSignal(GetTree().CreateTimer(1),SceneTreeTimer.SignalName.Timeout);
        float parkStop=ParkBay;
        var landing=_crossingLandings.MinBy(l=>l.Origin.DistanceSquaredTo(Map.At(parkStop)));
        var chatham=Map.NearestStreet(new(390,0,-545),"CHATHAM ROAD SOUTH");
        var axis=chatham.Forward.Z<0?chatham.Forward:-chatham.Forward;
        var carriageway=Map.Carriageway(chatham.Point,axis,chatham.Name);
        var driver=carriageway.Center-axis.Cross(Vector3.Up)*carriageway.Width*3/8;
        var views=roads?new[] {
            ("nathan-approach",Map.At(305,-7.3f)+Vector3.Up*3,Map.At(350,-5)),
            ("haiphong-junction",Map.At(325,-8)+Vector3.Up*30,Map.At(350)),
            ("park-bus-bay",Map.At(parkStop-30,-3)+Vector3.Up*32,Map.At(parkStop-6,-5)),
            ("canton-lanes",new Vector3(-414,25,-651),new Vector3(-406,0,-706)),
            ("chatham-junction",new Vector3(420,60,-565),new Vector3(397,0,-611)),
            ("chatham-driver",driver-axis*12+Vector3.Up*3,driver+axis*55+Vector3.Up),
            ("chatham-crossing",new Vector3(397,75,-601),new Vector3(397,0,-611)),
            ("side-street",new Vector3(-218,2,-344),new Vector3(-245,.5f,-345))
        }:footpaths?new[] {
            ("haiphong-crossing",Map.At(327,-11.8f)+Vector3.Up*2,Map.At(340,-8)+Vector3.Up*.6f),
            ("side-street",new Vector3(-218,2,-344),new Vector3(-245,.5f,-345)),
            ("bus-stop",Map.At(parkStop+7,-10.9f)+Vector3.Up*1.8f,Map.At(parkStop-2,-11.5f)+Vector3.Up*.3f),
            ("park-entrance",Map.At(555,-10.8f)+Vector3.Up*2.5f,Map.At(560,-25)+Vector3.Up*.3f),
            ("crossing-overview",Map.At(330,-6.5f)+Vector3.Up*2.5f,Map.At(338,-11)+Vector3.Up*.3f),
            ("park-connections",Map.At(560,-30)+Vector3.Up*45,Map.At(560,-40)),
            ("tactile-detail",landing*new Vector3(0,.9f,3),landing.Origin)
        }:new[] {
            ("nathan-front",Map.At(135,-5)+Vector3.Up*3,Map.At(162,20)+Vector3.Up*12),
            ("haiphong-street",new Vector3(-220,3,-337),new Vector3(-270,12,-345)),
            ("chatham-rear",driver-axis*30+Vector3.Up*3.2f,driver+axis*70+Vector3.Up*18),
            ("granville-corner",new Vector3(397,25,-601),new Vector3(365,15,-643)),
            ("jordan-block",new Vector3(15,230,-850),new Vector3(-140,0,-1030)),
            ("west-block",new Vector3(-250,280,-680),new Vector3(-510,0,-930)),
            ("district-skyline",new Vector3(600,330,110),new Vector3(0,0,-600)) };
        foreach(var (name,position,target) in views)
        {
            PrepareWorldAt(position.Y<20?position:target);
            await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
            Camera.Near=.7f;Camera.Position=position;Camera.LookAt(target);
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            RenderingServer.ForceDraw(false); // Review captures must also render when the desktop window is occluded.
            using var picture=GetViewport().GetTexture().GetImage();
            picture.SavePng(ProjectSettings.GlobalizePath($"res://evidence/{folder}/{name}.png"));
        }
        GD.Print($"ANTILA_SCENERY_CAPTURE_OK: {views.Length} views in evidence/{folder}");
        QuitGame();
    }
}
