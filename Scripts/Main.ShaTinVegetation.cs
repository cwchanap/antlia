using Godot;
using System;
using System.Collections.Generic;

public partial class Main
{
    private void BuildShaTinVegetation()
    {
        const float spacing=22, tileSize=384, crownClearance=5.8f;
        var origin=_shaTinTerrainOrigin;
        var size=new Vector2(_shaTinTerrainColumns-1,_shaTinTerrainRows-1)*_shaTinTerrainStep;
        var bounds=new Rect2(origin,size);
        var exclusions=new List<(Vector2 From,Vector2 To,float Clearance)>();
        var exclusionIndex=new Dictionary<long,List<int>>();

        void Exclude(Vector2 from,Vector2 to,float halfWidth)
        {
            float clearance=halfWidth+crownClearance;
            var low=from.Min(to);
            var extent=new Rect2(low,from.Max(to)-low).Grow(clearance);
            if(!extent.Intersects(bounds))return;
            AddHarbourSceneryBounds(exclusionIndex,extent,exclusions.Count);
            exclusions.Add((from,to,clearance*clearance));
        }
        void ExcludeRoad(Vector3 from,Vector3 to,float width)=>Exclude(new(from.X,from.Z),new(to.X,to.Z),width/2);

        foreach(var road in HarbourRoads)
        {
            if(road.Tunnel)continue;
            for(int i=1;i<road.Points.Count;i++)ExcludeRoad(road.Points[i-1],road.Points[i],road.Width);
        }
        foreach(var (from,to,width) in _shaTinSurfaceSpans)ExcludeRoad(from,to,width);
        foreach(var (from,to,width) in _shaTinPortalSpans)ExcludeRoad(from,to,width);
        foreach(var path in _shaTinTrails)
            for(int i=1;i<path.Length;i++)Exclude(path[i-1],path[i],ShaTinTrailHalfWidth);

        bool Clear(Vector2 at)
        {
            if(!exclusionIndex.TryGetValue(HarbourSceneryCellKey(at),out var nearby))return true;
            foreach(int row in nearby)
            {
                var (from,to,clearance)=exclusions[row];
                if(at.DistanceSquaredTo(Geometry2D.GetClosestPointToSegment(at,from,to))<clearance)return false;
            }
            return true;
        }

        var patches=new FastNoiseLite {Seed=84219,Frequency=.009f,FractalOctaves=2};
        var rng=new Random(85721);
        var batches=new Dictionary<(Vector2I Tile,int Form),List<(Transform3D Pose,Color Tint)>>();
        var foliageLight=new Color("e5ebce");
        var foliageDark=new Color("9cae88");
        int trees=0,reservoirCuts=0;
        for(float z=spacing/2;z<size.Y-spacing/2;z+=spacing)
        for(float x=spacing/2;x<size.X-spacing/2;x+=spacing)
        {
            var at=origin+new Vector2(x+(rng.NextSingle()-.5f)*spacing*.9f,z+(rng.NextSingle()-.5f)*spacing*.9f);
            if(at.Y>ShaTinSeamZ(at.X)-35 || !ShaTinCountryParkAt(at) || ShaTinRiverAt(at))continue;
            float height=ShaTinGroundHeight(at);
            if(!float.IsFinite(height) || height<8 || height>425)continue;
            const float sample=3;
            float east=(ShaTinGroundHeight(at+new Vector2(sample,0))-ShaTinGroundHeight(at-new Vector2(sample,0)))/(2*sample);
            float south=(ShaTinGroundHeight(at+new Vector2(0,sample))-ShaTinGroundHeight(at-new Vector2(0,sample)))/(2*sample);
            var normal=new Vector3(-east,1,-south).Normalized();
            if(!normal.IsFinite() || normal.Y<.68f)continue;
            float patch=ShaTinFeather((patches.GetNoise2D(at.X,at.Y)+.52f)/1.04f);
            float hillside=ShaTinFeather((height-255)/160);
            if(rng.NextSingle()>Mathf.Lerp(.27f,.94f,patch)*Mathf.Lerp(1,.56f,hillside) || !Clear(at))continue;

            var up=Vector3.Up.Lerp(normal,.14f).Normalized();
            var right=up.Cross(Vector3.Back).Normalized();
            var tilt=new Basis(right,up,right.Cross(up));
            float canopy=Mathf.Lerp(.65f,1.24f,rng.NextSingle())*Mathf.Lerp(1,.79f,hillside);
            var scale=new Vector3(canopy,canopy*Mathf.Lerp(.81f,1.28f,rng.NextSingle()),canopy);
            var rotation=tilt*new Basis(Vector3.Up,rng.NextSingle()*Mathf.Tau);
            var pose=new Transform3D(rotation*Basis.FromScale(scale),new(at.X,height-.15f,at.Y));
            var tile=new Vector2I(Mathf.FloorToInt(x/tileSize),Mathf.FloorToInt(z/tileSize));
            int form=rng.NextSingle()<.62f?0:1;
            var tint=foliageDark.Lerp(foliageLight,rng.NextSingle());
            // Consume the established placement draws so dry woodland keeps the same transforms.
            if(NearShaTinReservoir(at,crownClearance)){reservoirCuts++;continue;}
            if(!batches.TryGetValue((tile,form),out var entries))batches[(tile,form)]=entries=new();
            entries.Add((pose,tint));
            trees++;
        }

        var material=new StandardMaterial3D {VertexColorUseAsAlbedo=true,Roughness=.97f};
        var forms=new[]{ShaTinTreeMesh(false,material),ShaTinTreeMesh(true,material)};
        var woodland=new Node3D {Name="ShaTinCountrysideWoodland"};
        foreach(var ((tile,form),entries) in batches)
        {
            var mesh=new MultiMesh {TransformFormat=MultiMesh.TransformFormatEnum.Transform3D,
                UseColors=true,Mesh=forms[form],InstanceCount=entries.Count};
            for(int i=0;i<entries.Count;i++)
            {
                mesh.SetInstanceTransform(i,entries[i].Pose);
                mesh.SetInstanceColor(i,entries[i].Tint);
            }
            woodland.AddChild(new MultiMeshInstance3D {Name=$"Canopy_{tile.X}_{tile.Y}_{form}",Multimesh=mesh,
                CastShadow=GeometryInstance3D.ShadowCastingSetting.Off,
                VisibilityRangeEnd=2800,VisibilityRangeEndMargin=160});
        }
        AddChild(woodland);
        GD.Print($"ANTILA_SHA_TIN_WOODLAND: {trees} authored trees in {batches.Count} batches");
        GD.Print($"ANTILA_SHA_TIN_RESERVOIR_TREE_CLEARANCE: {reservoirCuts} tree sites withheld from the reservoir shores");
    }

    private static ArrayMesh ShaTinTreeMesh(bool tall,Material material)
    {
        using var mesh=new SurfaceTool();
        mesh.Begin(Mesh.PrimitiveType.Triangles);
        mesh.SetMaterial(material);

        void Face(Vector3 a,Vector3 b,Vector3 c,Vector3 outside,Color color)
        {
            var normal=(b-a).Cross(c-a).Normalized();
            if(normal.Dot(outside)>0)(b,c)=(c,b);
            else normal=-normal;
            mesh.SetNormal(normal);
            mesh.SetColor(color);
            mesh.AddVertex(a);mesh.AddVertex(b);mesh.AddVertex(c);
        }

        var bark=new Color("605142");
        for(int i=0;i<5;i++)
        {
            float angle=i*Mathf.Tau/5,next=(i+1)*Mathf.Tau/5;
            var a=new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
            var b=new Vector3(Mathf.Cos(next),0,Mathf.Sin(next));
            var baseA=.39f*a-Vector3.Up*.35f;
            var baseB=.39f*b-Vector3.Up*.35f;
            var topA=.16f*a+new Vector3(.12f,tall?5.7f:4.2f,.08f);
            var topB=.16f*b+new Vector3(.12f,tall?5.7f:4.2f,.08f);
            Face(baseA,baseB,topA,a+b,bark);
            Face(baseB,topB,topA,a+b,bark);
        }

        void Crown(Vector3 center,Vector3 radii,float angle,Color shade)
        {
            var ring=new Vector3[6];
            for(int i=0;i<ring.Length;i++)
            {
                float turn=angle+i*Mathf.Tau/ring.Length;
                float radius=i%2==0?1:.81f;
                ring[i]=center+new Vector3(radius*radii.X*Mathf.Cos(turn),radii.Y*(i%3-1)*.19f,
                    radius*radii.Z*Mathf.Sin(turn));
            }
            var top=center+new Vector3(.32f,radii.Y,-.19f);
            var bottom=center+new Vector3(-.18f,-radii.Y*.7f,.21f);
            for(int i=0;i<ring.Length;i++)
            {
                var a=ring[i];var b=ring[(i+1)%ring.Length];
                Face(a,b,top,(a+b+top)/3-center,shade.Lightened(i%3*.065f));
                Face(b,a,bottom,(a+b+bottom)/3-center,shade.Darkened(.19f));
            }
        }

        if(tall)
        {
            Crown(new(-.40f,4.5f,.40f),new(2.3f,2.0f,2.3f),.6f,new("3b573c"));
            Crown(new(.85f,5.6f,-.35f),new(2.0f,2.3f,2.0f),.2f,new("496447"));
            Crown(new(-.30f,7.1f,.04f),new(1.6f,2.0f,1.65f),.8f,new("557450"));
        }
        else
        {
            Crown(new(-1.0f,3.7f,.50f),new(2.35f,1.8f,2.15f),.4f,new("405b38"));
            Crown(new(1.10f,4.4f,-.60f),new(2.45f,1.85f,2.30f),.8f,new("527049"));
            Crown(new(.02f,5.6f,.75f),new(2.20f,2.0f,2.25f),.1f,new("60794a"));
        }
        return mesh.Commit();
    }
}
