using Godot;
using System;
using System.Collections.Generic;

public partial class Main
{
    // Physics follows the bus even with a stationary camera. Render cells follow
    // the camera, including the selector and the overhead inspection views.
    private abstract class StreamCell
    {
        public Rect2 Bounds;
        public int Range;
        public required Node3D Parent;
        public Node3D? Live;
        protected abstract Node3D Create();

        public void Load()
        {
            Live=Create();
            Parent.AddChild(Live);
        }

        public void Drop()
        {
            Live!.Free();
            Live=null;
        }
    }

    private sealed class WorldLayer
    {
        public readonly List<StreamCell> Cells=new();
        private readonly PriorityQueue<StreamCell,float> _loads=new(),_drops=new();
        private Vector3 _focus=new(float.PositiveInfinity,0,0),_ahead;
        public bool Surveying;
        public bool Busy=>_loads.Count+_drops.Count!=0;

        public void Update(Vector3 position,Vector3 ahead,bool immediate)
        {
            if(Surveying)return;
            // Rebuild the queues on movement or a turn. Work left in a queue
            // continues on stationary frames, including after braking.
            if(immediate || position.DistanceSquaredTo(_focus)>=32*32 || ahead.DistanceSquaredTo(_ahead)>=32*32)
            {
                _focus=position;_ahead=ahead;
                _loads.Clear();_drops.Clear();
                foreach(var cell in Cells)
                {
                    float distance=Mathf.Sqrt(BuildingDistanceSquared(cell.Bounds,position))-cell.Range;
                    float gap=Mathf.Min(distance,Mathf.Sqrt(BuildingDistanceSquared(cell.Bounds,ahead))-cell.Range);
                    if(cell.Live!=null)
                    {
                        if(gap>128)_drops.Enqueue(cell,-gap);
                    }
                    else if(distance<=32 || (immediate && distance<=64))cell.Load();
                    else if(gap<=64)_loads.Enqueue(cell,gap);
                }
            }
            int budget=immediate?int.MaxValue:4;
            while(budget-->0 && _drops.TryDequeue(out var cell,out _))cell.Drop();
            budget=immediate?int.MaxValue:4;
            while(budget-->0 && _loads.TryDequeue(out var cell,out _))cell.Load();
        }
    }

    private readonly WorldLayer _visuals=new(),_roads=new();

    private static Vector3 StreamLead(Basis basis,float speed)=>-basis.Z*Mathf.Clamp(speed*6,-96,96);

    private void PrepareWorldAt(Vector3 position)
    {
        // Before ResetAt moves the vehicle, finish collision, terrain and detail
        // at the destination and discard any work for the previous location.
        _roads.Update(position,position,true);
        EnsureBuildingsAt(position);
        UpdateWorldView(position,Vector3.Zero,true);
    }

    private void UpdateWorldPhysics()
    {
        if(_buildingStreamingCheck)return;
        var position=Bus.GlobalPosition;
        var ahead=position+StreamLead(Bus.GlobalBasis,Bus.Speed);
        _roads.Update(position,ahead,false);
        UpdateBuildingStreaming(position,ahead);
    }

    private void UpdateWorldView(Vector3 position,Vector3 lead,bool immediate)
    {
        UpdateDistrictMask(position);
        UpdateHarbourPages(position+lead,immediate);
        _visuals.Update(position,position+lead,immediate);
    }

    // Whole-map ray queries need every shape in one frame. A ref struct
    // prevents test code from keeping the survey alive across an awaited drive.
    private readonly ref struct RoadSurvey
    {
        private readonly Main _game;
        private readonly bool _nested;
        public RoadSurvey(Main game)
        {
            _game=game;
            _nested=game._roads.Surveying;
            if(_nested)return;
            game._roads.Surveying=true;
            foreach(var cell in game._roads.Cells)
                if(cell.Live==null)cell.Load();
        }
        public void Dispose()
        {
            if(_nested)return;
            _game._roads.Surveying=false;
            _game._roads.Update(_game.Bus.Position,_game.Bus.Position,true);
        }
    }

    private sealed class RoadCollisionCell:StreamCell
    {
        public bool Rail,FollowGrade;
        protected override Node3D Create()
        {
            var body=new StaticBody3D {Name="Solid",Position=Vector3.Down*.035f};
            if(FollowGrade)body.CollisionLayer|=BusController.GradeSurface;
            using var shape=((MeshInstance3D)Parent).Mesh.CreateTrimeshShape();
            shape.BackfaceCollision=Rail;
            body.AddChild(new CollisionShape3D {Shape=shape});
            return body;
        }
    }

    private void RegisterRoadCollision(MeshInstance3D mesh,bool rail,bool followGrade=false)
    {
        // Long bridges and their guardrails span several cells. Use the complete
        // transformed footprint, keeping the original mesh as the physics parent.
        var box=mesh.GlobalTransform*mesh.GetAabb();
        _roads.Cells.Add(new RoadCollisionCell {Parent=mesh,Rail=rail,FollowGrade=followGrade,Range=(int)BuildingLoadRadius,
            Bounds=new Rect2(box.Position.X,box.Position.Z,box.Size.X,box.Size.Z)});
    }
}
