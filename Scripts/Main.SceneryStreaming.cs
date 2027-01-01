using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class Main
{
    // Placement and clearance remain global. Only the render nodes follow the camera.
    private sealed class SceneryCell:StreamCell
    {
        public readonly List<Func<Node3D>> Props=new();

        protected override Node3D Create()
        {
            var root=new Node3D();
            foreach(var create in Props)root.AddChild(create());
            return root;
        }
    }

    private readonly Dictionary<(long Cell,int Range),SceneryCell> _sceneryCells=new();

    private void RegisterScenery(Rect2 bounds,int range,Func<Node3D> create)
    {
        var key=(HarbourSceneryCellKey(bounds.GetCenter()),range);
        if(!_sceneryCells.TryGetValue(key,out var cell))
        {
            _sceneryCells[key]=cell=new SceneryCell {Bounds=bounds,Range=range,Parent=this};
            _visuals.Cells.Add(cell);
        }
        cell.Bounds=cell.Bounds.Merge(bounds);
        cell.Props.Add(create);
    }

    private bool PlaceScenery(string name,Vector3 at,float heading,Vector3 scale,int range=350)
    {
        if(!ClearOfKowloonCarriageways(at))return false; // the callers have made their random draws by now
        // Upper bounds of the two tree meshes before scaling.
        float crown=name switch {"banyan"=>8.43f,"street-tree"=>5.7f,_=>0};
        if(crown>0 && TreeReachesKowloonDeck(at,crown*scale.Y))return false;
        RegisterFootpathObstacle(name,at,scale.X);
        RegisterScenery(new Rect2(at.X,at.Z,0,0),range,()=>
        {
            var model=InstantiateAsset(name);
            model.Position=at;model.Rotation=new(0,heading,0);model.Scale=scale;
            foreach(var mesh in model.FindChildren("*","MeshInstance3D",true,false).Cast<MeshInstance3D>())
                mesh.VisibilityRangeEnd=range;
            return model;
        });
        return true;
    }

    private sealed record SceneryBatch(Mesh Mesh,Transform3D[] Poses,int Range,int Margin=0,
        uint Layers=1,Material? Material=null,Color[]? Colors=null,bool Shadows=false)
    {
        public MultiMeshInstance3D Create()
        {
            using var batch=new MultiMesh {TransformFormat=MultiMesh.TransformFormatEnum.Transform3D,
                UseColors=Colors!=null,Mesh=Mesh,InstanceCount=Poses.Length};
            for(int i=0;i<Poses.Length;i++)
            {
                batch.SetInstanceTransform(i,Poses[i]);
                if(Colors!=null)batch.SetInstanceColor(i,Colors[i]);
            }
            return new MultiMeshInstance3D {Multimesh=batch,MaterialOverride=Material,Layers=Layers,
                VisibilityRangeEnd=Range,VisibilityRangeEndMargin=Margin,
                CastShadow=Shadows?GeometryInstance3D.ShadowCastingSetting.On:GeometryInstance3D.ShadowCastingSetting.Off};
        }
    }

    // The boxes of one bridge, drawn as one batch.
    private sealed class Steelwork
    {
        private readonly List<Transform3D> _poses=new();
        private readonly List<Color> _colors=new();
        public IReadOnlyList<Transform3D> Poses=>_poses;

        // A box between two points. `up` points along its height; an upright one needs its own.
        public void Beam(Vector3 from,Vector3 to,float width,float height,Color color,Vector3? up=null)
        {
            var axis=to-from;
            up??=Mathf.Abs(axis.Normalized().Y)>.99f?Vector3.Right:Vector3.Up;
            _poses.Add(new(Basis.LookingAt(axis,up)*Basis.FromScale(new(width,height,axis.Length()+.06f)),(from+to)/2));
            _colors.Add(color);
        }

        public SceneryBatch Batch(Mesh box,int range)=>new(box,_poses.ToArray(),range,80,
            Material:new StandardMaterial3D {VertexColorUseAsAlbedo=true,Roughness=.62f,Metallic=.16f},Colors:_colors.ToArray(),Shadows:true);
    }

    private void RegisterBatch(SceneryBatch batch)
    {
        if(!batch.Poses.All(pose=>pose.IsFinite()))throw new Exception("Scenery batch without a finite position");
        var at=batch.Poses[0].Origin;
        var bounds=new Rect2(at.X,at.Z,0,0);
        foreach(var pose in batch.Poses)bounds=bounds.Expand(new(pose.Origin.X,pose.Origin.Z));
        RegisterScenery(bounds,batch.Range+batch.Margin,batch.Create);
    }

    private void RegisterPaint(ArrayMesh mesh)
    {
        var bounds=_harbour.GlobalTransform*mesh.GetAabb();
        var arrays=mesh.SurfaceGetArrays(0);
        RegisterScenery(new Rect2(bounds.Position.X,bounds.Position.Z,bounds.Size.X,bounds.Size.Z),1800,()=>
        {
            using var paint=new ArrayMesh();
            paint.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles,arrays);
            return new MeshInstance3D {Mesh=paint,Transform=_harbour.Transform,MaterialOverride=_harbourPaint};
        });
    }
}
