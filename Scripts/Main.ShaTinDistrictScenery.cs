using Godot;
using System;
using System.Linq;
using System.Text.Json;

public partial class Main
{
    private void BuildDistrictScenery(JsonElement data,string district,bool flatCity=false)
    {
        BuildDistrictParks(data);
        BuildDistrictPiers(data.GetProperty("piers"));
        var material=ShaTinFacade();
        int count=0;
        foreach(var cell in data.GetProperty("cells").EnumerateArray())
        {
            var b=cell.GetProperty("bounds");
            var low=new Vector2(b[0].GetSingle(),b[1].GetSingle());
            var high=new Vector2(b[2].GetSingle(),b[3].GetSingle());
            var buildings=cell.GetProperty("buildings").Clone();
            // The authored trees of Kowloon Park keep off the buildings that stand in it.
            foreach(var building in buildings.EnumerateArray())
            {
                var ring=building.GetProperty("rings")[0].EnumerateArray().Select(p=>new Vector2(p[0].GetSingle(),p[1].GetSingle())).ToArray();
                if(ring.Any(p=>Geometry2D.IsPointInPolygon(p,_park)))_parkBuildings.Add(ring);
            }
            count+=buildings.GetArrayLength();
            RegisterScenery(new Rect2(low,high-low),2150,()=>BuildShaTinBlock(buildings,material,extension:true));
        }
        var foliage=new StandardMaterial3D {VertexColorUseAsAlbedo=true,Roughness=.97f};
        var tree=ShaTinTreeMesh(false,foliage);
        var rng=new Random(61929);
        // Crowns beside a lining that shows would reach into the tunnel. Those in front of a road sign would hide it.
        var trees=data.GetProperty("trees").EnumerateArray().Select(p=>new Vector2(p[0].GetSingle(),p[1].GetSingle()))
            .Where(ClearOfSpans(DistrictShellSpans().ToArray(),3)).Where(ClearOfSpans(_signSights.ToArray(),4.5f))
            .GroupBy(p=>HarbourSceneryCellKey(p));
        foreach(var group in trees)
        {
            var poses=group.Select(p=>{
                var pose=new Basis(Vector3.Up,rng.NextSingle()*Mathf.Tau).Scaled(Vector3.One*(.75f+rng.NextSingle()*.63f));
                // Under the flat city the district ground lies below the city's own.
                float height=flatCity?Mathf.Max(0,ShaTinGroundHeight(p)):ShaTinGroundHeight(p);
                return new Transform3D(pose,new(p.X,height-.12f,p.Y));
            }).ToArray();
            RegisterBatch(new SceneryBatch(tree,poses,1550,80,Colors:poses.Select(_=>
                new Color("a2b88e").Lerp(new Color("ecf2ce"),rng.NextSingle())).ToArray()));
        }
        GD.Print($"ANTILA_DISTRICT_SCENERY: {district}, {count} fitted parts in {data.GetProperty("cells").GetArrayLength()} blocks, {data.GetProperty("trees").GetArrayLength()} planted trees");
    }

    private void BuildDistrictParks(JsonElement data)
    {
        // Each patch was cut on the terrain diagonals, so the same height
        // interpolation seats the walks on banks and the courts on hills.
        using var lawn=new SurfaceTool();
        using var paving=new SurfaceTool();
        foreach(var part in new[]{lawn,paving})
        {
            part.Begin(Mesh.PrimitiveType.Triangles);
            part.SetNormal(Vector3.Up);
        }
        int faces=0;
        foreach(var surface in data.GetProperty("surfaces").EnumerateArray())
        {
            string kind=surface.GetProperty("kind").GetString()!;
            var mesh=kind is "infield" or "grass" or "turf" or "chute" or "FOF"?lawn:paving;
            var (paint,lift)=kind switch
            {
                "infield"=>("a5ad7d",.04f), "grass"=>("91a487",.055f),
                "walk"=>("cfb891",.08f), "bank"=>("c8b39b",.10f),
                "turf"=>("779563",.12f), "training"=>("aa8c65",.12f),
                "chute"=>("98a870",.135f), "sand"=>("ceb281",.12f),
                "BAC"=>("ad6147",.12f), "FOF"=>("699175",.12f), "RAT"=>("b46348",.12f),
                "SWP"=>("49a8b5",.12f), "TEC"=>("508c85",.12f), "SKR"=>("acaaa2",.12f),
                "line"=>("e9e5cf",.17f),
                _=>throw new InvalidOperationException("Unknown Sha Tin sports surface")
            };
            var vertices=surface.GetProperty("vertices").EnumerateArray().Select(p=>{
                var at=new Vector2(p[0].GetSingle(),p[1].GetSingle());
                // Under the flat city the district ground lies below the city's own.
                return new Vector3(at.X,Mathf.Max(0,ShaTinGroundHeight(at))+lift,at.Y);
            }).ToArray();
            mesh.SetColor(new Color(paint));
            var triangles=surface.GetProperty("triangles");
            foreach(var index in triangles.EnumerateArray())
            {
                var p=vertices[index.GetInt32()];
                mesh.SetUV(new Vector2(p.X,p.Z)*.17f);
                mesh.AddVertex(p);
            }
            faces+=triangles.GetArrayLength()/3;
        }
        foreach(var (mesh,texture) in new[]{(lawn,"park-ground"),(paving,"pavement-stone")})
        {
            mesh.Index();
            var ground=new StandardMaterial3D {VertexColorUseAsAlbedo=true,Roughness=.96f,
                AlbedoTexture=GD.Load<Texture2D>($"res://Assets/Textures/{texture}.png")};
            AddChild(new MeshInstance3D {Name="ShaTin_"+texture,Mesh=mesh.Commit(),MaterialOverride=ground,
                CastShadow=GeometryInstance3D.ShadowCastingSetting.Off});
        }
        GD.Print($"ANTILA_DISTRICT_PARKS: {data.GetProperty("parks").GetInt32()} site parts, {faces} terrain-fitted triangles");
    }

    private void BuildDistrictPiers(JsonElement piers)
    {
        var columns=new System.Collections.Generic.List<Transform3D>();
        foreach(var p in piers.EnumerateArray())
        {
            var at=new Vector2(p[0].GetSingle(),p[2].GetSingle());
            float bottom=ShaTinRiverAt(at)?ShaTinRiverBedHeight:ShaTinGroundHeight(at)-.3f;
            float top=p[1].GetSingle()-.42f;
            if(top-bottom<.7f)continue;
            columns.Add(new(Basis.FromScale(new(1.65f,top-bottom,1.65f)),new(at.X,(top+bottom)/2,at.Y)));
        }
        foreach(var tile in columns.GroupBy(c=>HarbourSceneryCellKey(new(c.Origin.X,c.Origin.Z))))
            RegisterBatch(new SceneryBatch(SharedBox(Vector3.One),tile.ToArray(),1600,60,Material:Material("9b9c95")));
        GD.Print($"ANTILA_DISTRICT_PIERS: {columns.Count} columns clear of lower roads");
    }
}
