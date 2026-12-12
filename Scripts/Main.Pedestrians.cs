using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class Main
{
    // Ground tracks have fixed clearance. Clothes, stride, initial direction and stops vary each visit.
    private Random _peopleRandom=new();
    private readonly List<Walker> _walkers=new();
    private readonly List<Vector3> _pavementPoles=new();
    private double _walkingTime;
    private int _nextResident;

    private sealed record Walker(Vector3 Center,Vector3 Direction,float HalfLength,int Model,float Height,
        float Speed,float Dwell,float Offset)
    {
        public MeshInstance3D? Figure;
        public int Step;
    }

    private Node3D Resident()
    {
        var person=new Node3D();
        Fit(person,"Resident"+(_nextResident++%8)).Scale=Vector3.One*(.9f+.155f*_peopleRandom.NextSingle());
        return person;
    }

    private void AddWalker(Vector3 center,Vector3 forward,float half)
    {
        if(_walkers.Any(w=>w.Center.DistanceSquaredTo(center)<Mathf.Pow(half+w.HalfLength+1.15f,2)))return;
        _walkers.Add(new(center,forward,half,_peopleRandom.Next(8),
            .9f+.155f*_peopleRandom.NextSingle(),.97f+.54f*_peopleRandom.NextSingle(),
            1.4f+3.1f*_peopleRandom.NextSingle(),60*_peopleRandom.NextSingle()));
    }

    private void BuildCityWalks()
    {
        int prior=_walkers.Count;
        void TryPlace(Vector3 at,Vector3 forward,float half)
        {
            var pose=new Transform3D(Basis.LookingAt(forward,Vector3.Up),at);
            var footprint=new Vector2(.49f,half+.58f);
            if(!FootpathClear(pose,footprint))return;
            var path=FootpathPolygon(pose,footprint);
            if(_footpathDetails.Any(d=>d.Pose.Origin.DistanceSquaredTo(at)<100 &&
                Geometry2D.IntersectPolygons(path,FootpathPolygon(d.Pose,d.Half)).Count>0))return;
            for(int j=-1;j<=1;j++)
                if(!ClearOfServiceStops(at+forward*j*half,.64f))return;
            var a=at-forward*half;var b=at+forward*half;
            if(_pavementPoles.Any(p=>p.DistanceTo(Geometry3D.GetClosestPointToSegment(p,a,b))<.71f))return;
            for(float t=-half;t<=half;t+=1)
                if(!Map.ClearOfRoads(at+forward*t,.73f))return;
            AddWalker(at,forward,half);
        }
        foreach(int side in new[]{-1,1})
        {
            for(float s=14;s<Map.Length-8;s+=13)
                TryPlace(Map.At(s,side*12.46f),Map.Forward(s),5);
            foreach(var (name,p,f,_) in Map.StreetSamples(31))
                TryPlace(p+f.Cross(Vector3.Up)*side*(RoadMap.Width(name)*.5f+1.51f),f,4);
        }
        GD.Print($"ANTILA_WALKS: {_walkers.Count-prior} city and {prior} outer pavement paths");
    }

    private void BuildOuterWalks(Func<Vector3,bool> clear)
    {
        // Use the same land, stop, park, building, road and scenery indexes as the harbour props.
        // Skip hillside, covered and raised sections where a flat walking surface is unsafe.
        var sites=new Random(1024);
        foreach(var road in HarbourRoads)
        {
            if(road.Tunnel || road.Elevated || road.Name=="-99" || road.Width<6)continue;
            for(int i=3;i<road.Points.Count-3;i+=11)
            {
                var p=road.Points[i];
                if(Mathf.Abs(p.Y)>.01f || Map.Bounds.Grow(10).HasPoint(new(p.X,p.Z)))continue;
                if((p.X< -1000 || p.X>1850 || p.Z< -3600) && sites.Next(6)!=0)continue;
                var f=(road.Points[i+1]-road.Points[i-1]).Normalized();
                if(Mathf.Abs(f.Y)>.001f || f.LengthSquared()<.99f)continue;
                var at=p+f.Cross(Vector3.Up)*(sites.Next(2)==0?-1:1)*(road.Width*.5f+1.58f);
                bool valid=true;
                for(int k=-4;k<=4;k++)
                    if(!clear(at+f*k)){valid=false;break;}
                if(valid)AddWalker(at,f,4);
            }
        }
    }

    private void UpdateWalkers(float dt)
    {
        _walkingTime+=dt;
        var eye=Camera.GlobalPosition;
        foreach(var w in _walkers)
        {
            float distance=w.Center.DistanceSquaredTo(eye);
            if(distance>105*105)
            {
                if(w.Figure!=null){w.Figure.QueueFree();w.Figure=null;}
                continue;
            }
            if(w.Figure==null)
            {
                if(distance>95*95)continue;
                w.Figure=Fit(this,"Walker"+w.Model);
                w.Figure.Scale=Vector3.One*w.Height;
            }
            PoseWalker(w,_walkingTime);
        }
    }

    private static void PoseWalker(Walker w,double time)
    {
        var mesh=w.Figure!;
        float moving=2*w.HalfLength/w.Speed,leg=moving+w.Dwell;
        float clock=(float)((time+w.Offset)%(2*leg));
        float t=clock%leg;
        var direction=clock<leg?w.Direction:-w.Direction;
        float travel=Math.Min(2*w.HalfLength,t*w.Speed);
        mesh.Position=w.Center+direction*(travel-w.HalfLength);
        float turn=Mathf.SmoothStep(0,1,(t-moving-w.Dwell+.91f)/.85f);
        mesh.Rotation=new(0,Mathf.Atan2(direction.X,direction.Z)+Mathf.Pi*turn,0);
        // The authored loop advances 1.24 m per cycle at unit scale. Blend to rest at each turn.
        float weight=Mathf.Clamp(Math.Min(t,moving-t)*4,0,1);
        float frame=travel*8/(1.24f*w.Height);
        int first=Mathf.FloorToInt(frame);
        mesh.SetBlendShapeValue(w.Step,0);
        mesh.SetBlendShapeValue((w.Step+1)%8,0);
        w.Step=first%8;
        mesh.SetBlendShapeValue(w.Step,(1-(frame-first))*weight);
        mesh.SetBlendShapeValue((w.Step+1)%8,(frame-first)*weight);
    }

    private void CheckPedestrians()
    {
        if(!_walkers.Any(w=>Map.Bounds.HasPoint(new(w.Center.X,w.Center.Z))) ||
           !_walkers.Any(w=>!Map.Bounds.HasPoint(new(w.Center.X,w.Center.Z))))
            throw new Exception("Missing city or outer pavement walks");
        for(int i=0;i<8;i++)
        {
            if(_fittings["Resident"+i].GetAabb().Size.Y is <1.5f or >2 ||
                _fittings["Walker"+i] is not ArrayMesh mesh || mesh.GetBlendShapeCount()!=8)
                throw new Exception($"Missing commuter or gait poses for variant {i}");
        }
        var figure=new MeshInstance3D { Mesh=_fittings["Walker0"] };
        try
        {
            var sample=new Walker(Vector3.Zero,Vector3.Right,4,0,1,1.24f,2,0){Figure=figure};
            PoseWalker(sample,.5);
            float x=figure.Position.X;
            PoseWalker(sample,.75);
            if(!Mathf.IsEqualApprox(figure.Position.X-x,.31f) || figure.GetBlendShapeValue(6)<.99f ||
                figure.GetBlendShapeValue(4)>.001f)throw new Exception("Stride is out of phase with foot travel");
            float arrival=8/sample.Speed;
            PoseWalker(sample,arrival+1);
            if(!Mathf.IsEqualApprox(figure.Position.X,4) || Enumerable.Range(0,8).Any(i=>figure.GetBlendShapeValue(i)!=0))
                throw new Exception("Walker does not rest at the end of the pavement");
            PoseWalker(sample,arrival+sample.Dwell+.5f);
            if(!Mathf.IsEqualApprox(figure.Position.X,3.38f) || figure.Basis.Z.X>-.99f)
                throw new Exception("Walker did not turn and walk back");
        }
        finally { figure.Free(); }
        GD.Print($"ANTILA_PEDESTRIANS_OK: 8 commuters, eight-pose strides, rest and turn, {_walkers.Count} paths");
    }
}
