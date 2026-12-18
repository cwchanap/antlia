using Godot;
using System.Collections.Generic;
using System.Linq;
using static TrafficKind;

internal enum TrafficKind { Taxi, Car, Van, Minibus, DoubleDecker }

public partial class Main
{
    private const float TrafficLoopStart=12,TrafficEndMargin=13;
    private readonly List<TrafficVehicle> _traffic=new();

    private sealed class TrafficVehicle(TrafficKind kind,float lane,float speed,float spawn)
    {
        public readonly StaticBody3D Body=new() {CollisionMask=3};
        public readonly TrafficKind Kind=kind;
        public readonly float Lane=lane,Speed=speed,Spawn=spawn;
        public readonly Vector3 Size=kind switch
        {
            Taxi=>new(1.8f,1.6f,4.5f),
            Car=>new(1.82f,1.48f,4.45f),
            Van=>new(1.98f,2.24f,5.25f),
            Minibus=>new(2.04f,2.64f,6.95f),
            DoubleDecker=>new(2.52f,4.24f,10.85f),
            _=>throw new System.ArgumentOutOfRangeException(nameof(kind))
        };
        public float HalfLength=>Size.Z/2;
        public float QueueSpacing=>HalfLength+Leader.HalfLength+1.5f;
        public int Direction=>Lane<0?1:-1;
        public float Distance=spawn;
        public TrafficVehicle Leader=null!;
    }

    private void BuildTraffic()
    {
        // Stagger the three through lanes. Keep the northbound kerb lane free for H1 stops.
        AddTrafficLane(7.35f,6.5f,(172,Taxi),(270,Van),(395,DoubleDecker),(465,Minibus),(652,Car),
            (742,Taxi),(815,Van),(968,Car),(1065,Taxi),(48,Minibus));
        AddTrafficLane(2.5f,8,(85,DoubleDecker),(196,Minibus),(252,Car),(374,Taxi),(555,Van),
            (688,Car),(780,Car),(895,Taxi),(1005,Car),(1100,Van));
        AddTrafficLane(-2.5f,7.5f,(62,Van),(137,Car),(234,Taxi),(307,DoubleDecker),(445,Car),
            (575,Minibus),(665,Van),(766,Taxi),(837,Car),(1040,Minibus));
    }

    private void AddTrafficLane(float lane,float speed,params (float Distance,TrafficKind Kind)[] starts)
    {
        int first=_traffic.Count;
        foreach(var (start,kind) in starts)
        {
            var vehicle=new TrafficVehicle(kind,lane,speed,start);
            PlaceVehicle(vehicle,start);
            AddChild(vehicle.Body);
            vehicle.Body.AddChild(TrafficModel(vehicle,_traffic.Count(t=>t.Kind==kind)));
            vehicle.Body.AddChild(new CollisionShape3D {Shape=new BoxShape3D {Size=vehicle.Size},
                Position=new(0,vehicle.Size.Y/2+.05f,0)});
            _traffic.Add(vehicle);
        }
        // No overtaking or lane changes, so the vehicle ahead stays the same after a wrap.
        var cars=_traffic.Skip(first).OrderBy(t=>t.Spawn*t.Direction).ToArray();
        for(int i=0;i<cars.Length;i++)cars[i].Leader=cars[(i+1)%cars.Length];
    }

    private void PlaceVehicle(TrafficVehicle vehicle,float distance)
    {
        vehicle.Distance=distance;
        vehicle.Body.Transform=TrafficPose(vehicle,distance);
    }

    private Transform3D TrafficPose(TrafficVehicle vehicle,float distance)
    {
        // Use the same smooth road direction for the lane offset and heading.
        // Offsetting by individual segment normals makes vehicles jump at bends.
        var forward=Map.Forward(distance);
        var right=forward.Cross(Vector3.Up);
        var basis=new Basis(right*vehicle.Direction,Vector3.Up,-forward*vehicle.Direction);
        return new(basis,Map.At(distance)+right*vehicle.Lane);
    }

    private void MoveTraffic(float delta)
    {
        float loop=Map.Length-TrafficLoopStart-TrafficEndMargin;
        foreach(var vehicle in _traffic)
        {
            var body=vehicle.Body;
            // Allow one second of following distance above the standing bumper gap.
            float ahead=(vehicle.Leader.Distance-vehicle.Distance)*vehicle.Direction;
            if(ahead<=0)ahead+=loop;
            float speed=Mathf.Min(vehicle.Speed,ahead-vehicle.QueueSpacing);
            float travel=delta*speed;
            var (signal,metres)=NextSignal(body.Transform,vehicle.HalfLength);
            if(signal!=null && signal.Aspect!=SignalAspect.Green)travel=Mathf.Min(travel,metres-1.2f);
            if(travel<=0)continue;
            float next=vehicle.Distance+travel*vehicle.Direction;
            bool wraps=next<TrafficLoopStart || next>=TrafficLoopStart+loop;
            if(wraps)next+=next<TrafficLoopStart?loop:-loop;
            var destination=TrafficPose(vehicle,next);
            var from=wraps?destination:new Transform3D(destination.Basis,body.Position);
            var motion=wraps?Vector3.Zero:destination.Origin-body.Position;
            if(body.TestMove(from,motion,null,.02f,true))continue;
            body.Transform=destination;
            vehicle.Distance=next;
        }
    }
}
