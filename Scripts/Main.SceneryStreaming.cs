using Godot;
using System.Collections.Generic;
using System.Linq;

public partial class Main
{
    // Placement and clearance remain global. Only the render nodes follow the camera.
    private sealed class SceneryCell
    {
        public Rect2 Bounds;
        public int Range;
        public readonly List<(string Asset,Vector3 Position,float Yaw,Vector3 Scale)> Props=new();
        public Node3D? Live;
    }

    private readonly Dictionary<(long Cell,int Range),SceneryCell> _sceneryCells=new();
    private Vector3 _sceneryFocus=new(float.PositiveInfinity,0,0);

    private void PlaceScenery(string name,Vector3 at,float heading,Vector3 scale,int range=350)
    {
        RegisterFootpathObstacle(name,at,scale.X);
        var point=new Vector2(at.X,at.Z);
        var key=(HarbourSceneryCellKey(point),range);
        if(!_sceneryCells.TryGetValue(key,out var cell))
            _sceneryCells[key]=cell=new SceneryCell {Bounds=new(point,Vector2.Zero),Range=range};
        cell.Bounds=cell.Bounds.Expand(point);
        cell.Props.Add((name,at,heading,scale));
    }

    private void UpdateSceneryStreaming(Vector3 position)
    {
        // Prefetch beyond the visibility cutoff, including the offset to each mesh's AABB center.
        if(_sceneryFocus.DistanceSquaredTo(position)<32*32)return;
        _sceneryFocus=position;
        foreach(var cell in _sceneryCells.Values)
        {
            float distance=BuildingDistanceSquared(cell.Bounds,position);
            if(cell.Live!=null)
            {
                int keep=cell.Range+128;
                if(distance>keep*keep){cell.Live.Free();cell.Live=null;}
                continue;
            }
            int load=cell.Range+64;
            if(distance>load*load)continue;
            var root=new Node3D();
            foreach(var (name,at,yaw,scale) in cell.Props)
            {
                var model=InstantiateAsset(name);
                model.Position=at;model.Rotation=new(0,yaw,0);model.Scale=scale;
                foreach(var mesh in model.FindChildren("*","MeshInstance3D",true,false).Cast<MeshInstance3D>())
                    mesh.VisibilityRangeEnd=cell.Range;
                root.AddChild(model);
            }
            AddChild(root);
            cell.Live=root;
        }
    }
}
