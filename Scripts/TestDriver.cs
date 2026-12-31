using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

// Steers a test drive along a road path the way a careful bus driver would. On open road it keeps to the left lane.
// A bend can take most of the carriageway, so before each one it slows down and searches for a line that keeps every
// wheel on the paving and the body off the walls. The search runs on System.Numerics, because Godot's own vectors are
// not optimized in the build that checks use.
public sealed class TestDriver
{
    // Metres and metres per second.
    private const float Crawl=3,Cruise=14,Sight=20;
    private readonly float _lane;
    private static readonly float[] Turns={-1,-.66f,-.33f,0,.33f,.66f,1};
    private sealed record Pose(Vector2 At,float Heading,float Steering,float Along,int Span,float Cost,Pose? From);

    private readonly Vector2[] _path,_probes,_corners;
    private readonly float[] _level,_station,_curve;
    private readonly float _wheelbase,_lock,_nose;
    private readonly Func<Vector2,float,(float Outside,bool Wall)> _paving;
    private Pose[] _line=Array.Empty<Pose>();
    private int _reached;

    // The wheels lie at X to the right and Z to the rear. The last function tells how far a point at a level lies
    // outside the paving, negative inside it, and whether a wall stands at that edge.
    public TestDriver(IReadOnlyList<Godot.Vector3> path,IReadOnlyList<Godot.Vector3> wheels,VehicleProfile vehicle,
        Func<Vector2,float,(float Outside,bool Wall)> paving,float lane)
    {
        _lane=lane;
        (_wheelbase,_lock,_paving)=(vehicle.Wheelbase,BusController.SteeringLock(vehicle,0),paving);
        float half=vehicle.Body.X/2;
        _nose=vehicle.Nose;
        _corners=new Vector2[]{new(-half,-_nose),new(half,-_nose),new(-half,_nose),new(half,_nose)};
        // Two more probes under the middle keep the bus from straddling a median.
        _probes=wheels.Select(w=>new Vector2(w.X,w.Z)).Append(new(0,wheels.Min(w=>w.Z))).Append(new(0,wheels.Max(w=>w.Z))).ToArray();
        _path=path.Select(p=>new Vector2(p.X,p.Z)).ToArray();
        _level=path.Select(p=>p.Y).ToArray();
        (_station,_curve)=(new float[_path.Length],new float[_path.Length]);
        var turn=new float[_path.Length];
        for(int i=1;i<_path.Length;i++)
        {
            var span=_path[i]-_path[i-1];
            _station[i]=_station[i-1]+span.Length();
            if(i==_path.Length-1)break;
            var next=_path[i+1]-_path[i];
            turn[i]=MathF.Abs(MathF.Atan2(Cross(span,next),Vector2.Dot(span,next)));
        }
        // The turn per metre, over 5 m each way.
        for(int i=0;i<_path.Length;i++)
        {
            for(int k=i;k>=0 && _station[i]-_station[k]<5;k--)_curve[i]+=turn[k]/10;
            for(int k=i+1;k<_path.Length && _station[k]-_station[i]<5;k++)_curve[i]+=turn[k]/10;
        }
    }

    private bool Bend(int i)=>_curve[i]>.0314f; // 18 degrees in 10 m
    private static Vector2 Forward(float heading)=>new(-MathF.Sin(heading),-MathF.Cos(heading));
    private static float Cross(Vector2 a,Vector2 b)=>a.X*b.Y-a.Y*b.X;
    private static float Turned(float from,float to)=>MathF.IEEERemainder(to-from,MathF.Tau);

    // The steering from -1 to 1, positive to the left, and the speed to aim for.
    public (float Steer,float Speed) Drive(Godot.Vector3 position,float heading,float steering,float speed,int closest)
    {
        var at=new Vector2(position.X,position.Z);
        while(_reached<_line.Length-1 && Vector2.Dot(at-_line[_reached+1].At,Forward(_line[_reached+1].Heading))>=0)_reached++;
        bool slow=false;
        if(_reached>=_line.Length-1)
        {
            // Brake in time to plan the whole way into the bend.
            int i=closest;
            while(i<_path.Length-1 && !Bend(i) && _station[i]<_station[closest]+Sight+speed*speed/9)i++;
            slow=Bend(i);
            if(slow && speed<Crawl*1.1f)Plan(at,heading,steering,closest);
        }
        if(_reached<_line.Length-1)
        {
            // Hold the planned steering and correct what the bus is off the line, sideways and in direction.
            var near=_line[_reached];var next=_line[_reached+1];var ahead=Forward((near.Heading+next.Heading)/2);
            float part=Math.Clamp(Vector2.Dot(at-near.At,ahead),0,1);
            float aside=Cross(at-near.At,ahead),turned=Turned(near.Heading+(next.Heading-near.Heading)*part,heading);
            // The steering wheel lags behind a little.
            float planned=near.Steering+(next.Steering-near.Steering)*MathF.Min(1,part+.2f);
            return (Math.Clamp(MathF.Atan(MathF.Tan(planned)-_wheelbase*(aside*.25f+turned))/_lock,-1,1),Crawl);
        }
        // On open road, steer for a point in the left lane some way ahead.
        int target=Math.Max(1,closest);
        while(target<_path.Length-2 && _station[target]<_station[closest]+MathF.Max(7,speed*1.2f))target++;
        var along=_path[target+1]-_path[target-1];
        // Where the path folds back on itself both neighbours can be the same point.
        if(along.Length()<.001f)along=_path[target+1]-_path[target];
        along=Vector2.Normalize(along);
        var aim=_path[target]+new Vector2(along.Y,-along.X)*_lane-at;
        float error=Turned(heading,MathF.Atan2(-aim.X,-aim.Y));
        // The next curves limit the speed to a gentle sideways push.
        float sharpest=.0001f;
        for(int i=closest;i<_path.Length && _station[i]<_station[closest]+Sight;i++)sharpest=MathF.Max(sharpest,_curve[i]);
        return (Math.Clamp(MathF.Atan(2*_wheelbase*MathF.Sin(error)/MathF.Max(6,aim.Length()))/_lock,-1,1),
            slow?Crawl:MathF.Min(Cruise,MathF.Sqrt(2/sharpest)));
    }

    private void Plan(Vector2 start,float heading,float steering,int closest)
    {
        var (line,cost)=Search(start,heading,steering,closest,12,3);
        // Look closer where the line comes near an edge or finds no way through.
        if(cost>6)
        {
            var finer=Search(start,heading,steering,closest,36,8);
            if(finer.Cost<cost)line=finer.Line;
        }
        (_line,_reached)=(line,0);
    }

    // The cheapest line in steps of one metre. Poses that agree in station, direction, side and steering, at so many
    // steps per radian and per metre, count as one.
    private (Pose[] Line,float Cost) Search(Vector2 start,float heading,float steering,int closest,float turns,float sides)
    {
        // The nearest point of the path to a pose, not far from where the pose before it was.
        (float Distance,float Along,int Span,float Left) Nearest(Vector2 at,Pose from)
        {
            var best=(Distance:float.PositiveInfinity,from.Along,from.Span,Left:0f);
            for(int i=Math.Max(0,from.Span-1);i<_path.Length-1 && _station[i]<from.Along+4;i++)
            {
                float length=_station[i+1]-_station[i];
                if(length<.001f || _station[i+1]<from.Along-.5f)continue;
                var axis=(_path[i+1]-_path[i])/length;
                float t=Math.Clamp(Vector2.Dot(at-_path[i],axis),MathF.Max(0,from.Along-.5f-_station[i]),MathF.Min(length,from.Along+4-_station[i]));
                var gap=at-_path[i]-axis*t;
                float distance=gap.Length();
                if(distance<best.Distance)best=(distance,_station[i]+t,i,Cross(gap,axis));
            }
            return best;
        }
        (int,int,int,int) Key(Pose p)
        {
            var axis=(_path[p.Span+1]-_path[p.Span])/(_station[p.Span+1]-_station[p.Span]);
            return ((int)p.Along,(int)MathF.Round(p.Heading*turns),(int)MathF.Round(Cross(p.At-_path[p.Span],axis)*sides),(int)MathF.Round(p.Steering*3));
        }
        int first=Math.Max(0,closest-1);
        var origin=new Pose(start,heading,steering,_station[first],first,0,null);
        for(int i=0;i<4;i++){var near=Nearest(start,origin);origin=origin with {Along=near.Along,Span=near.Span};}
        // Plan past every bend that follows closely, to where the bus is back in its lane.
        int last=first;
        for(int i=first;i<_path.Length && _station[i]<_station[first]+200 && (last==first || _station[i]<_station[last]+35);i++)
            if(Bend(i))last=i;
        // The path may end at a wall. Plan up to the point where the nose reaches the end of the paving.
        float end=MathF.Min(_station[^1]-_nose,_station[last]+20);
        var cheapest=new Dictionary<(int,int,int,int),Pose>();
        var open=new PriorityQueue<Pose,float>();
        open.Enqueue(origin,origin.Along);
        Pose? finished=null;var farthest=origin;
        while(open.TryDequeue(out var pose,out _))
        {
            if(pose.Along>=end)
            {
                // Leave the bend straight along the road.
                var axis=_path[pose.Span+1]-_path[pose.Span];
                float skew=Turned(MathF.Atan2(-axis.X,-axis.Y),pose.Heading),total=pose.Cost+skew*skew*30;
                if(finished==null || total<finished.Cost)finished=pose with {Cost=total};
                continue;
            }
            if(pose!=origin && cheapest[Key(pose)]!=pose)continue;
            if(pose.Along>farthest.Along)farthest=pose;
            foreach(float turn in Turns)
            {
                // The steering turns about a radian a second, so a third of one in a metre at this speed.
                float steer=pose.Steering+Math.Clamp(turn*_lock-pose.Steering,-1/Crawl,1/Crawl);
                float yaw=pose.Heading+MathF.Tan((pose.Steering+steer)/2)/_wheelbase;
                var at=pose.At+Forward((pose.Heading+yaw)/2);
                var (distance,along,span,left)=Nearest(at,pose);
                if(distance>7)continue;
                // Prefer the lane, stay near the path, turn the wheel little and make headway.
                float stray=MathF.Max(0,distance-4);
                float cost=pose.Cost+(left-_lane)*(left-_lane)*.02f+stray*stray*20+MathF.Abs(steer-pose.Steering)*.05f+MathF.Max(0,pose.Along+1-along)*.3f;
                var ahead=Forward(yaw);
                float level=(_level[span]+_level[span+1])/2;
                void Keep(Vector2 probe,bool wheel)
                {
                    var (outside,wall)=_paving(at+new Vector2(-ahead.Y,ahead.X)*probe.X-ahead*probe.Y,level);
                    float over=MathF.Max(0,outside+.2f);
                    // The body may hang over a kerb, but must stay clear of a wall.
                    if(wheel || wall)cost+=over<1.5f?over*over*160:float.PositiveInfinity;
                }
                foreach(var probe in _probes)Keep(probe,true);
                foreach(var corner in _corners)Keep(corner,false);
                var next=new Pose(at,yaw,steer,along,span,cost,pose);
                var key=Key(next);
                if(float.IsInfinity(cost) || cheapest.TryGetValue(key,out var prior) && prior.Cost<=cost)continue;
                cheapest[key]=next;open.Enqueue(next,along);
            }
        }
        var line=new List<Pose>();
        for(var pose=finished??farthest;pose!=null;pose=pose.From)line.Add(pose);
        line.Reverse();
        return (line.ToArray(),finished?.Cost??1e6f-farthest.Along);
    }
}
