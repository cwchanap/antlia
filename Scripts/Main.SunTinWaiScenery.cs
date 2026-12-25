using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

public partial class Main
{
    private static ShaderMaterial ShaTinFacade()
    {
        var material=new ShaderMaterial {Shader=GD.Load<Shader>("res://Assets/Materials/sha_tin_facade.gdshader")};
        material.SetShaderParameter("facade",GD.Load<Texture2D>("res://Assets/Textures/building-facades.png"));
        return material;
    }

    // The Tai Wai depot and Riverpark podiums support towers from the wider
    // district survey. Use the actual roof levels after fitting to the terrain.
    private readonly Dictionary<int,float> _estateRoofs=new();

    private MeshInstance3D BuildShaTinBlock(JsonElement buildings,ShaderMaterial material,bool extension=false)
    {
        using var surface=new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        // The shader reads the heights above and below the plinth from CUSTOM0.
        // Zero heights keep the individually modelled Tai Wai and temple details.
        surface.SetCustomFormat(0,SurfaceTool.CustomFormat.RgFloat);
        surface.SetCustom(0,new Color(0,0,0));
        var palette=new Color[]{new("fff4e2"),new("e8f2ef"),new("ffe6da"),new("d9ebf2")};
        int count=0;
        var roofLevels=new float[buildings.GetArrayLength()];
        foreach(var item in buildings.EnumerateArray())
        {
            int id=item.GetProperty("id").GetInt32();
            var rings=item.GetProperty("rings").EnumerateArray().Select(ring=>ring.EnumerateArray()
                .Select(p=>new Vector2(p[0].GetSingle(),p[1].GetSingle())).ToArray()).ToArray();
            var points=rings.SelectMany(r=>r).ToArray();
            float low=points.Min(ShaTinGroundHeight),high=points.Max(ShaTinGroundHeight);
            float baseLevel=item.GetProperty("base").GetSingle();
            float height=item.GetProperty("top").GetSingle()-baseLevel;
            bool overhead=item.GetProperty("overhead").GetBoolean();
            float bottom=low-1.5f,top=high+height;
            // The interchange lies below The Wai. Its trimmed ground floor supports
            // the uncut upper podium, with the residential towers seated on top.
            if(id==305948){bottom=overhead?7:bottom;top=overhead?42:7;}
            if(item.TryGetProperty("support",out var support))
            {
                int parent=support.GetInt32();
                if(parent<0 || parent>=count)throw new InvalidOperationException("Missing podium under "+id);
                bottom=roofLevels[parent];
                top=bottom+height;
            }
            else if(item.TryGetProperty("estate_support",out var podium))
            {
                bottom=_estateRoofs[podium.GetInt32()];
                top=bottom+height;
            }
            // Split podiums can emit the lower floor after the roof.
            if(!extension && (!_estateRoofs.TryGetValue(id,out float previous) || top>previous))_estateRoofs[id]=top;
            roofLevels[count++]=top;
            if(!float.IsFinite(bottom) || !float.IsFinite(top) || top<=bottom || rings.Length==0)
                throw new InvalidOperationException("Invalid fitted Sha Tin building "+id);

            var tile=new Vector2(id%2*.5f,id/2%2*.5f);
            Vector3 At(Vector2 point,float y)=>new(point.X,y,point.Y);
            void Vertex(Vector3 p,Vector3 normal,Color color,float u=0,float v=0)
            {
                surface.SetNormal(normal);surface.SetColor(color);surface.SetUV(new(u,v));surface.SetUV2(tile);
                surface.AddVertex(p);
            }
            bool temple=id is 253142 or 253141 or 236197 or 236977 or 19634 or 20148;
            if(id is 253142 or 253141 or 19634 or 20148)
            {
                // Keep the ridge at the surveyed top height. The four rectangular
                // halls have two perpendicular orientations within the compound.
                var along=id is 19634 or 20148?new Vector2(-.797f,.604f):new Vector2(.604f,.797f);
                var across=new Vector2(-along.Y,along.X);
                float lowX=points.Min(along.Dot),highX=points.Max(along.Dot);
                float lowZ=points.Min(across.Dot),highZ=points.Max(across.Dot);
                float halfX=(highX-lowX)/2,halfZ=(highZ-lowZ)/2;
                float rise=Mathf.Min(height*.38f,halfZ*.68f);
                var center=along*((highX+lowX)/2)+across*((highZ+lowZ)/2);
                float ridge=top;
                top-=rise;
                Vector3 RoofPoint(float x,float y,float z)=>At(center+along*x+across*z,y);
                void Face(Vector3 a,Vector3 b,Vector3 c,Color color)
                {
                    var normal=(c-a).Cross(b-a).Normalized();
                    if(normal.Y<0){normal=-normal;(b,c)=(c,b);}
                    Vertex(a,normal,color);Vertex(b,normal,color);Vertex(c,normal,color);
                }
                void Hip(float y,float eave,float extension)
                {
                    float x=halfX+extension,z=halfZ+extension;
                    float end=Mathf.Max(x-z*.73f,1);
                    var a=RoofPoint(-end,y,0);var b=RoofPoint(end,y,0);
                    var tileColor=new Color("c87326",0);
                    foreach(int side in new[]{-1,1})
                    {
                        var l=RoofPoint(-x,eave,z*side);var r=RoofPoint(x,eave,z*side);
                        Face(a,b,r,tileColor);Face(a,r,l,tileColor);
                        Face(side<0?a:b,RoofPoint(x*side,eave,-z),RoofPoint(x*side,eave,z),tileColor);
                        var lip=RoofPoint(0,eave+.18f,z*side);
                        Face(l,r,lip,new Color("f1af46",0));
                    }
                }
                Hip(ridge,top-.4f,1.2f);
                if(id==253142)Hip(top-2,top-5.2f,2.2f);
            }
            var facade=temple?new Color("9c4034",0):palette[id%palette.Length];
            var cap=new Color(temple?"b95629":"888b85",0);
            float plinth=Mathf.Clamp(high+2.6f,bottom,top-.5f);
            if(extension)surface.SetCustom(0,new Color(top-plinth,plinth-bottom,0));
            foreach(var ring in rings)
            for(int i=0;i<ring.Length;i++)
            {
                var a=ring[i];var b=ring[(i+1)%ring.Length];
                var normal=(At(b,0)-At(a,0)).Cross(Vector3.Up).Normalized();
                float across=Mathf.Max(.2f,Mathf.Round(a.DistanceTo(b)/6));
                void Wall(float from,float to,Color color,float start=0,float end=1)
                {
                    float vSpan=extension?to-from:Mathf.Max(1,Mathf.Round((to-from)/6.4f));
                    Vector2 p=a.Lerp(b,start),q=a.Lerp(b,end);float u=across*start,w=across*end;
                    Vertex(At(p,from),normal,color,u,vSpan);Vertex(At(p,to),normal,color,u);
                    Vertex(At(q,from),normal,color,w,vSpan);Vertex(At(q,from),normal,color,w,vSpan);
                    Vertex(At(p,to),normal,color,u);Vertex(At(q,to),normal,color,w);
                }
                if(extension)
                {
                    // One continuous plane, including the shopfront and parapet. It stops on any tunnel below.
                    foreach(var (start,end,foot) in OverBores(a,b,bottom,top))
                        if(foot<top)Wall(foot,top,facade,start,end);
                    continue;
                }
                if(id==305948 && !overhead)
                {
                    Wall(bottom,1,new Color("457370",0));
                    Wall(1,1.32f,new Color("cfaa68",0));
                    Wall(1.32f,3.7f,new Color("c5c9c2",0));
                    Wall(3.7f,4.5f,new Color("387168",0));
                    Wall(4.5f,top,new Color("929e9e",0));
                    continue;
                }
                if(plinth>bottom)Wall(bottom,plinth,new Color("878580",0));
                Wall(plinth,top-.36f,facade);
                Wall(top-.36f,top,cap);
            }
            if(id==305948 && !overhead)continue; // The upper podium already closes this level.
            if(extension)surface.SetCustom(0,new Color(0,0,0));
            var roof=item.GetProperty("roof");
            for(int i=0;i<roof.GetArrayLength();i+=3)
            {
                var a=points[roof[i].GetInt32()];var b=points[roof[i+1].GetInt32()];var c=points[roof[i+2].GetInt32()];
                if((b-a).Cross(c-a)<0)(b,c)=(c,b);
                Vertex(At(a,top),Vector3.Up,cap);Vertex(At(b,top),Vector3.Up,cap);Vertex(At(c,top),Vector3.Up,cap);
                if(!overhead)continue;
                var slab=new Color("aaa99f",0);
                Vertex(At(a,-.055f),Vector3.Up,slab);Vertex(At(b,-.055f),Vector3.Up,slab);Vertex(At(c,-.055f),Vector3.Up,slab);
                Vertex(At(a,bottom),Vector3.Down,cap);Vertex(At(c,bottom),Vector3.Down,cap);Vertex(At(b,bottom),Vector3.Down,cap);
            }
        }
        surface.Index();
        using var mesh=surface.Commit();
        var city=new MeshInstance3D {Name="EstateBuildings",Mesh=mesh,MaterialOverride=material};
        var solid=new StaticBody3D {Name="Solid"};
        city.AddChild(solid);
        using var shape=mesh.CreateTrimeshShape();
        shape.BackfaceCollision=true;
        solid.AddChild(new CollisionShape3D {Shape=shape});
        return city;
    }

    private void BuildSunTinWai(JsonElement buildings,JsonElement trees)
    {
        var district=new Node3D {Name="SunTinWai"};
        AddChild(district);
        int count=buildings.GetArrayLength();
        district.AddChild(BuildShaTinBlock(buildings,ShaTinFacade()));
        BuildSunTinWaiPlatforms(district);
        BuildSunTinWaiStreets(district);
        var foliage=new StandardMaterial3D {VertexColorUseAsAlbedo=true,Roughness=.97f};
        var planting=new MultiMesh {TransformFormat=MultiMesh.TransformFormatEnum.Transform3D,
            Mesh=ShaTinTreeMesh(false,foliage),UseColors=true,InstanceCount=trees.GetArrayLength()};
        var rng=new Random(58101);
        int index=0;
        foreach(var coordinate in trees.EnumerateArray())
        {
            Vector2 at=new(coordinate[0].GetSingle(),coordinate[1].GetSingle());
            var pose=new Basis(Vector3.Up,rng.NextSingle()*Mathf.Tau).Scaled(Vector3.One*(.8f+rng.NextSingle()*.52f));
            planting.SetInstanceTransform(index,new(pose,new(at.X,ShaTinGroundHeight(at)-.15f,at.Y)));
            planting.SetInstanceColor(index++,new Color("b1c191").Lerp(new Color("efefda"),rng.NextSingle()));
        }
        district.AddChild(new MultiMeshInstance3D {Name="StreetTrees",Multimesh=planting,VisibilityRangeEnd=1600});
        GD.Print($"ANTILA_SUN_TIN_WAI_BUILDINGS: {count} fitted parts from Lands Department footprints, {index} street trees");
    }

    private void BuildSunTinWaiStreets(Node3D district)
    {
        var clearOfSigns=ClearOfSpans(_signSights.ToArray(),.3f);
        var paving=new StandardMaterial3D {AlbedoTexture=GD.Load<Texture2D>("res://Assets/Textures/paving.png"),Roughness=.95f};
        var curb=Material("b8b5ac");
        var stripe=Material("e5ddbf");
        foreach(var road in _shaTinRoads.Where(r=>_sunTinWaiRoads.Contains(r.Id)))
        {
            if(road.Points.Count<24 || road.Name.Contains("TERMINUS"))continue;
            var path=new RoutePath();
            foreach(var point in road.Points)path.Add(point,0,road.Name);
            float half=road.Width/2;
            var right=ShaTinRoadSides(road.Points);
            var stations=path.Along.ToArray();
            // Put the footway on the outside of each carriageway. The shared two-way
            // climb needs a footway on each side and a visible centre divider.
            bool twoWay=_travelDirections[road.Id]==0;
            BuildShaTinStrip(district,"Paving",road.Points,right,stations,-half-2.4f,.16f,-half,.16f,paving,1,false,10);
            BuildShaTinStrip(district,"Kerb",road.Points,right,stations,-half,.16f,-half,-1,curb,1,false,10);
            if(twoWay)
            {
                BuildShaTinStrip(district,"Paving",road.Points,right,stations,half,.16f,half+2.4f,.16f,paving,1,false,10);
                BuildShaTinStrip(district,"Kerb",road.Points,right,stations,half,-1,half,.16f,curb,1,false,10);
                BuildShaTinStrip(district,"Centre",road.Points,right,stations,-.08f,.07f,.08f,.07f,stripe,1,false,8);
            }
            // Close the outer edge of raised pavements against the lower hillside.
            BuildShaTinStrip(district,"Retaining",road.Points,right,stations,-half-2.4f,-3,-half-2.4f,.16f,curb,1,false,10);
            float outer=twoWay?half+2.4f:half;
            if(!road.ChunShekDivider)
                BuildShaTinStrip(district,"Retaining",road.Points,right,stations,outer,twoWay?.16f:.035f,outer,-3,curb,1,false,10);
            for(float d=25;d<path.Length-16;d+=37)
            {
                var at=path.At(d,-half-1.2f);
                if(!clearOfSigns(new(at.X,at.Z)))continue;
                var lamp=new Node3D {Position=at,Rotation=new(0,path.Heading(d),0)};
                district.AddChild(lamp);
                Box(lamp,new(0,3.85f,0),new(.14f,8.1f,.14f),"707c7c");
                Box(lamp,new(.91f,7.85f,0),new(1.94f,.12f,.13f),"7c8785");
                Box(lamp,new(1.88f,7.78f,0),new(.76f,.16f,.42f),"efdbac");
            }
        }
    }

    private void BuildSunTinWaiPlatforms(Node3D district)
    {
        Platform("TaiWaiStation","TD_164494",44,"大圍站","TAI WAI STATION",true);
        Platform("SunTinWaiTerminus","TD_164234",47,"新田圍","SUN TIN WAI",false);

        void Platform(string id,string road,float distance,string zh,string en,bool covered)
        {
            var path=new RoutePath();
            foreach(var point in SourcePath(road))path.Add(point,0,road);
            var platform=new Node3D {Name=id,Position=path.At(distance,-7.95f),Rotation=new(0,path.Heading(distance),0)};
            district.AddChild(platform);
            if(covered)
            {
                // The lower beams and light strips stay above the bus envelope.
                for(int z=-32;z<=32;z+=8)
                {
                    Box(platform,new(7.95f,6.72f,z),new(22,.54f,.6f),"747f7c",true);
                    foreach(float x in new[]{3.1f,12.8f})
                        Box(platform,new(x,6.39f,z),new(3.9f,.11f,.54f),"fff3cd");
                }
            }
            Box(platform,new(0,-.43f,0),new(3.8f,1.1f,18),"aaa69b",true);
            Box(platform,new(1.61f,.135f,0),new(.33f,.025f,17.9f),"e2b43a");
            foreach(int z in new[]{-7,0,7})
            {
                Box(platform,new(-1.35f,1.76f,z),new(.18f,3.35f,.18f),"467164",true);
                Box(platform,new(0,3.09f,z),new(3.55f,.14f,.22f),"467164");
                if(covered)Box(platform,new(-1.36f,3.5f,z),new(.78f,7,.72f),"b0b4b1",true);
            }
            foreach(float z in new[]{-3.5f,3.5f})
            {
                Box(platform,new(-1,.42f,z),new(.62f,.62f,4),"487772");
                Box(platform,new(-1.27f,.93f,z),new(.1f,.64f,4),"72a59e");
                Box(platform,new(.28f,3.12f,z),new(.2f,.08f,5),"fff3bc");
            }
            for(int i=0;i<4;i++)
            {
                var rider=Fit(platform,"Resident"+(i+(covered?4:0)),new(.48f,.12f,5.7f-i*3.75f));
                rider.Rotation=new(0,-1.25f+.3f*(i%3),0);
            }
            Box(platform,new(0,3.35f,0),new(3.9f,.3f,18.1f),"31635d");
            Box(platform,new(.02f,3.75f,9.15f),new(4.4f,1.45f,.2f),"154845");
            Label(platform,zh,new(0,4.05f,9.29f),.012f,46);
            Label(platform,en,new(0,3.46f,9.29f),.0082f,43);
            if(!covered)
            {
                Box(platform,new(.02f,3.75f,-9.15f),new(4.4f,1.45f,.2f),"154845");
                Label(platform,zh,new(0,4.05f,-9.29f),.012f,46).Rotation=new(0,Mathf.Pi,0);
                Label(platform,en,new(0,3.46f,-9.29f),.0082f,43).Rotation=new(0,Mathf.Pi,0);
            }
            var side=Label(platform,zh+"   "+en,new(1.97f,3.35f,0),.006f,42);
            side.Rotation=new(0,Mathf.Pi/2,0);
        }
    }
}
