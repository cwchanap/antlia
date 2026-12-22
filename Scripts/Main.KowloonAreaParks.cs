using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

public partial class Main
{
    private readonly List<(string Id,string Name,Vector3 Position)> _kowloonAreaParkSamples=new();
    private readonly List<(Rect2 Bounds,Vector2[] Polygon)> _kowloonAreaParkReservations=new();
    private readonly HashSet<Vector3> _kowloonAreaParkFixtures=new();
    private readonly HashSet<string> _kowloonAreaSports=new(StringComparer.Ordinal);
    private Vector3? _lookoutApronSample;
    private bool _hasCompleteLookoutApron;

    private void ReserveAreaParkRing(JsonElement row)
    {
        var ring=row.EnumerateArray().Select(p=>new Vector2(p[0].GetSingle(),p[1].GetSingle())).ToArray();
        var bounds=new Rect2(ring[0],Vector2.Zero);
        foreach(var point in ring)bounds=bounds.Expand(point);
        _kowloonAreaParkReservations.Add((bounds,ring));
    }

    private void BuildKowloonAreaParks()
    {
        if(!HasKowloonArea)return;
        using var data=JsonDocument.Parse(FileAccess.GetFileAsBytes("res://Data/kowloon-area-public-spaces.json"));
        var parks=data.RootElement.GetProperty("parks");
        var metadata=data.RootElement.GetProperty("metadata");
        if(metadata.GetProperty("version").GetInt32()!=1 || parks.GetArrayLength()==0 ||
            !string.Equals(metadata.GetProperty("roads_sha256").GetString(),_kowloonAreaRoadSha256,StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(metadata.GetProperty("layout_sha256").GetString(),_kowloonAreaLayoutSha256,StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Kowloon area public spaces require their reviewed road and building layouts");
        var grass=new StandardMaterial3D {
            AlbedoTexture=GD.Load<Texture2D>("res://Assets/Textures/park-ground.png"),
            TextureFilter=BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,Roughness=1,
        };
        var path=new StandardMaterial3D {
            AlbedoTexture=GD.Load<Texture2D>("res://Assets/Textures/paving.png"),
            TextureFilter=BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,Roughness=1,
        };
        foreach(var park in parks.EnumerateArray())
        {
            var id=park.GetProperty("id").GetString()!;
            var rings=park.GetProperty("rings");
            var green=park.GetProperty("green");
            var walks=park.GetProperty("walks");
            if(rings.GetArrayLength()==0 || green.GetArrayLength()==0 || walks.GetArrayLength()==0)
                throw new InvalidOperationException("Kowloon area public space is missing its fitted surfaces: "+id);
            var parent=new Node3D {Name="KowloonPark_"+id};
            AddChild(parent);
            foreach(var row in rings.EnumerateArray())ReserveAreaParkRing(row);
            if(park.TryGetProperty("apron",out var apron))
            {
                int version=apron.TryGetProperty("version",out var edition)?edition.GetInt32():1;
                if(version is not (1 or 2))throw new InvalidOperationException("Unknown Kowloon area turning apron version");
                _hasCompleteLookoutApron=version==2;
                ReserveAreaParkRing(apron.GetProperty("ring"));
                var asphalt=new StandardMaterial3D {
                    AlbedoTexture=GD.Load<Texture2D>("res://Assets/Textures/asphalt.png"),
                    TextureFilter=BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,Roughness=.96f,MetallicSpecular=.15f,
                };
                AddAreaParkSurface(parent,apron.GetProperty("surface"),asphalt,.012f,"TurningApron");
                _lookoutApronSample=AreaParkPoint(apron.GetProperty("sample"),.012f);
            }
            AddAreaParkSurface(parent,green,grass,.018f);
            AddAreaParkSurface(parent,walks,path,.028f);
            foreach(var sport in park.GetProperty("sports").EnumerateArray())
            {
                var faces=sport.GetProperty("triangles");
                var markings=sport.GetProperty("markings");
                if(faces.GetArrayLength()==0 || markings.GetArrayLength()==0 || !_kowloonAreaSports.Add(sport.GetProperty("source_id").GetString()!))
                    throw new InvalidOperationException("Invalid surveyed sport outline at "+id);
                var color=sport.GetProperty("usage").GetString() switch {
                    "FOF"=>"988b72", "BAC"=>"8c6250", "TEC"=>"4d7268",
                    _=>throw new InvalidOperationException("Unknown surveyed sport outline"),
                };
                AddAreaParkSurface(parent,faces,Material(color),.034f);
                AddAreaParkSurface(parent,markings,Material("e8e3ce"),.042f);
            }
            foreach(var row in park.GetProperty("benches").EnumerateArray())AddAreaParkFixture(row,"bench",1.6f,1);
            foreach(var row in park.GetProperty("trees").EnumerateArray())AddAreaParkFixture(row,"banyan",1.7f,.55f);
            _kowloonAreaParkSamples.Add((id,park.GetProperty("name").GetString()!,AreaParkPoint(park.GetProperty("sample"),0)));
        }
        GD.Print($"ANTILA_KOWLOON_AREA_PARKS: {parks.GetArrayLength()} surveyed public spaces and {_kowloonAreaSports.Count} sports outlines");
    }

    private static Vector3 AreaParkPoint(JsonElement point,float y)=>new(point[0].GetSingle(),y,point[1].GetSingle());

    private void AddAreaParkFixture(JsonElement row,string name,float radius,float scale)
    {
        var at=AreaParkPoint(row,0);
        if(!ClearOfSceneryReservations(at,radius))return;
        PlaceScenery(name,at,0,Vector3.One*scale,900);
        _islandDetails.Add((at,radius));
        _kowloonAreaParkFixtures.Add(at);
    }

    private static void AddAreaParkSurface(Node3D parent,JsonElement faces,Material material,float y,string? name=null)
    {
        if(faces.GetArrayLength()==0)return;
        using var surface=new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        foreach(var face in faces.EnumerateArray())
        {
            var a=AreaParkPoint(face[0],y);
            var b=AreaParkPoint(face[1],y);
            var c=AreaParkPoint(face[2],y);
            if((b-a).Cross(c-a).Y>0)(b,c)=(c,b);
            Triangle(surface,a,b,c);
        }
        var mesh=new MeshInstance3D {Mesh=surface.Commit(),MaterialOverride=material,
            CastShadow=GeometryInstance3D.ShadowCastingSetting.Off};
        if(name!=null)mesh.Name=name;
        parent.AddChild(mesh);
    }

    private void CheckKowloonAreaParks()
    {
        string[] sites={"1502005541","1502005542","1503005068","1503005339","1503005357","1503005747","1503005931","1503005962",
            "1503005984","1503005986","1503005996","1503006000","1503006001","1503006029","1503006030",
            "1503006034","1503006035","1503006049","1503006063","1503006078","1503006103","1503006169","1810000895","1810023735"};
        string[] sports={"1500001631","1500001633","1500001634","1500001684","1500001685","1500001686","1500001688",
            "1500001723","1500001724","1500001771","1500001772","1500001773","1500004961","1500004962","1500004981","1500004982"};
        if(_harbourRoadIndex.ContainsKey("TD_163988"))
        {
            sites=sites.Append("1503005454").Order().ToArray();
            var apron=GetNodeOrNull<MeshInstance3D>("KowloonPark_1503005454/TurningApron");
            if(_lookoutApronSample is not {} at || apron==null || !apron.IsVisibleInTree())
                throw new Exception("Lung Cheung Road Lookout needs a visible turning apron");
            var faces=WorldSurfaceFaces(apron);
            if(!CoversHorizontalSurface(faces,at))throw new Exception("The lookout requires visible asphalt at its apron sample");
            if(_hasCompleteLookoutApron)
            {
                float area=0;
                for(int i=0;i<faces.Length;i+=3)
                    area-=.5f*(faces[i+1]-faces[i]).Cross(faces[i+2]-faces[i]).Y;
                // The terrain shader feathers the loop edge at this interior point of the surveyed apron.
                var loopEdge=new Vector3(-120.75f,.012f,-5342.75f);
                if(Mathf.Abs(area-866.03f)>.1f || !CoversHorizontalSurface(faces,loopEdge))
                    throw new Exception("Lookout asphalt must cover the full surveyed apron and its turning loop");
            }
        }
        if(!_kowloonAreaParkSamples.Select(park=>park.Id).Order().SequenceEqual(sites) ||
            !_kowloonAreaSports.SetEquals(sports) || _kowloonAreaParkFixtures.Count==0)
            throw new Exception("Expected the reviewed Kowloon park parcels, fixtures and sports outlines");
        if(_islandDetails.Where(detail=>!_kowloonAreaParkFixtures.Contains(detail.Position)).Any(detail=>
            !ClearOfParkReservations(new(detail.Position.X,detail.Position.Z),detail.Radius,_kowloonAreaParkReservations)))
            throw new Exception("Roadside decoration must leave the added Kowloon public spaces clear");
        foreach(var (_,name,point) in _kowloonAreaParkSamples)
        {
            using var ground=PhysicsRayQueryParameters3D.Create(point+Vector3.Up*.35f,point+Vector3.Down*.35f,1);
            if(GetWorld3D().DirectSpaceState.IntersectRay(ground).Count==0)
                throw new Exception($"{name} lacks ground collision at {point}");
        }
        GD.Print($"ANTILA_KOWLOON_AREA_PARKS_OK: all {sites.Length} public spaces have ground support");
    }
}
