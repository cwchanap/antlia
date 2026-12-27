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
        // Both masks contribute asphalt inside the city. Include the half-diagonal of a
        // harbour texel so even a low-resolution edge cannot move under a walker's feet.
        var size=_harbourTail==null?_terrain.GetShaderParameter("harbour_mask").As<Texture2D>().GetSize():(Vector2)_harbourPixels;
        float harbourMargin=Math.Max(.73f,(HarbourBounds.Size/size).Length()*.5f);
        var roadsByCell=new Dictionary<long,List<int>>();
        var roads=new List<(Vector2 A,Vector2 B,float Radius,float Paving,Rect2 Bounds)>();
        void Index(IEnumerable<(Vector2 A,Vector2 B,float HalfWidth)> segments,float margin)
        {
            foreach(var (a,b,width) in segments)
            {
                if(a==b)continue;
                var box=new Rect2(a,Vector2.Zero).Expand(b).Grow(width+margin+FootpathReach);
                AddHarbourSceneryBounds(roadsByCell,box,roads.Count);
                roads.Add((a,b,width+margin,width+2.75f,box));
            }
        }
        Index(Map.SurfaceRoads(),.73f);
        Index(HarbourSurfaceRoads(),harbourMargin);
        Index(_kowloonAreaAsphaltBoundaries.Keys.SelectMany(SurfaceSegments),harbourMargin);
        // A new district's street takes its lanes from the walks and paves nothing for them.
        foreach(var (from,to,width) in KowloonGroundSpans())
        {
            Vector2 a=new(from.X,from.Z),b=new(to.X,to.Z);
            if(a==b)continue;
            var box=new Rect2(a,Vector2.Zero).Expand(b).Grow(width/2+harbourMargin+FootpathReach);
            AddHarbourSceneryBounds(roadsByCell,box,roads.Count);
            roads.Add((a,b,width/2+harbourMargin,0,box));
        }
        bool OverlapsRoad(Vector3 center,Vector3 direction,float half)
        {
            var p=new Vector2(center.X,center.Z);
            if(!roadsByCell.TryGetValue(HarbourSceneryCellKey(p),out var nearby))return false;
            var span=new Vector2(direction.X,direction.Z)*(half+.5f);
            foreach(int id in nearby)
            {
                var road=roads[id];
                if(!road.Bounds.HasPoint(p))continue;
                var pair=Geometry2D.GetClosestPointsBetweenSegments(p-span,p+span,road.A,road.B);
                if(pair[0].DistanceSquaredTo(pair[1])<=road.Radius*road.Radius)return true;
            }
            return false;
        }
        // A straight track at a bend can also leave the outside of the 3 m paved strip.
        bool Paved(Walker walker)
        {
            if(!roadsByCell.TryGetValue(HarbourSceneryCellKey(new(walker.Center.X,walker.Center.Z)),out var nearby))return false;
            for(float t=-walker.HalfLength;t<=walker.HalfLength;t+=.5f)
            {
                var at=walker.Center+walker.Direction*t;
                var p=new Vector2(at.X,at.Z);
                bool paved=false;
                foreach(int id in nearby)
                {
                    var r=roads[id];
                    if(p.DistanceSquaredTo(Geometry2D.GetClosestPointToSegment(p,r.A,r.B))>r.Paving*r.Paving)continue;
                    paved=true;break;
                }
                if(!paved)return false;
            }
            return true;
        }
        _walkers.RemoveAll(w=>OverlapsRoad(w.Center,w.Direction,w.HalfLength) || !Paved(w));
        int prior=_walkers.Count;
        void TryPlace(Vector3 at,Vector3 forward,float half)
        {
            if(OverlapsRoad(at,forward,half))return;
            var pose=new Transform3D(Basis.LookingAt(forward,Vector3.Up),at);
            var footprint=new Vector2(.49f,half+.58f);
            var path=FootpathPolygon(pose,footprint);
            if(path.Any(p=>!Map.Bounds.HasPoint(p)))return;
            if(!FootpathObjectsClear(pose,footprint,path))return;
            if(_footpathDetails.Any(d=>d.Pose.Origin.DistanceSquaredTo(at)<100 &&
                Geometry2D.IntersectPolygons(path,FootpathPolygon(d.Pose,d.Half)).Count>0))return;
            for(int j=-1;j<=1;j++)
                if(!ClearOfServiceStops(at+forward*j*half,.64f))return;
            var a=at-forward*half;var b=at+forward*half;
            if(_pavementPoles.Any(p=>p.DistanceTo(Geometry3D.GetClosestPointToSegment(p,a,b))<.71f))return;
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

    // Sample in metres before the outer scenery pass thins out the northern streets.
    // Look for a continuous strip beyond the outside lane, skipping narrow medians.
    private void BuildRouteWalks(Func<Vector3,bool> clear)
    {
        var route=Route; // the service the world is built for; others share the city and outer walks
        foreach(int side in new[]{-1,1})
        for(float d=route.Start+8;d<route.Stops[^1].Distance;d+=10)
        {
            var path=route.Path;
            var p=path.At(d);
            if(Mathf.Abs(p.Y)>.01f || Map.Bounds.Grow(10).HasPoint(new(p.X,p.Z)) ||
               Carriageway(p) is not {Tube:false,Raised:false})continue;
            var f=path.Forward(d);
            if(Mathf.Abs(f.Y)>.001f || f.LengthSquared()<.99f)continue;
            var outward=f.Cross(Vector3.Up)*side;
            int gap=0;
            for(float offset=.5f;offset<=32;offset+=.5f)
            {
                if(Carriageway(p+outward*offset)!=null){gap=0;continue;}
                if(++gap<6)continue;
                var at=p+outward*(offset-1.1f);
                if(!clear(at))break;
                int length=0;
                while(length<8 && clear(at+f*(length+1)) && clear(at-f*(length+1)))length++;
                if(length>=4)AddWalker(at,f,length-1);
                break;
            }
        }
    }

    private void BuildOuterWalks(Func<Vector3,bool> clear)
    {
        // Use the same land, stop, park, building, road and scenery indexes as the harbour props.
        // Skip hillside, covered and raised sections where a flat walking surface is unsafe.
        var sites=new Random(1024);
        foreach(var road in HarbourRoads.Take(RetainedHarbourRoadCount))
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
        float glance=w.Dwell>2.2f && t>moving ? .38f*Mathf.Sin(Mathf.Pi*Mathf.Clamp((t-moving)/(w.Dwell-.91f),0,1)) : 0;
        mesh.Rotation=new(0,Mathf.Atan2(direction.X,direction.Z)+Mathf.Pi*turn+glance*(w.Model%2==0?1:-1),0);
        // Blend to rest at each turn.
        Stride(mesh,ref w.Step,travel,w.Height,Mathf.Clamp(Math.Min(t,moving-t)*4,0,1));
    }

    // Poses a walker after it has covered a distance. The authored loop advances 1.24 m per cycle at unit
    // scale; step is the frame it showed last and weight fades the walk into standing.
    private static void Stride(MeshInstance3D mesh,ref int step,float travel,float scale,float weight)
    {
        float frame=travel*8/(1.24f*scale);
        int first=Mathf.FloorToInt(frame);
        mesh.SetBlendShapeValue(step,0);
        mesh.SetBlendShapeValue((step+1)%8,0);
        step=first%8;
        mesh.SetBlendShapeValue(step,(1-(frame-first))*weight);
        mesh.SetBlendShapeValue((step+1)%8,(frame-first)*weight);
    }

    private void CheckPedestrians()
    {
        if(!_walkers.Any(w=>Map.Bounds.HasPoint(new(w.Center.X,w.Center.Z))) ||
           !_walkers.Any(w=>!Map.Bounds.HasPoint(new(w.Center.X,w.Center.Z))))
            throw new Exception("Missing city or outer pavement walks");
        CheckWalkingSurfaces();
        foreach(var route in Routes.Where(r=>r.Stops.Count>0))
        {
            int samples=0,covered=0,gap=0,longest=0;
            for(float d=route.Start;d<=route.Stops[^1].Distance;d+=5)
            {
                var p=route.Path.At(d,route.LaneAt(d));
                if(Mathf.Abs(p.Y)>1){gap=0;continue;}
                samples++;
                if(_walkers.Any(w=>w.Center.DistanceSquaredTo(p)<40*40)){covered++;gap=0;}
                else {gap+=5;longest=Math.Max(gap,longest);}
            }
            GD.Print($"ANTILA_WALK_COVERAGE: {route.Number} {covered}/{samples} near walkers, longest gap {longest} m");
        }
        for(int i=0;i<8;i++)
        {
            if(_fittings["Resident"+i].GetAabb().Size.Y is <1.5f or >2 ||
                _fittings["Walker"+i] is not ArrayMesh mesh || mesh.GetBlendShapeCount()!=8+StepHeights.Length*2 ||
                mesh.GetBlendShapeName(8)!="Enter0" || mesh.GetBlendShapeName(8+StepHeights.Length)!="Exit0" ||
                Mathf.Abs(_fittings["Rider"+i].GetAabb().Position.Y+.433f)>.002f)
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

    private void CheckWalkingSurfaces()
    {
        // Independently check the baked data used by terrain.gdshader. Red is asphalt,
        // green is paving. Both textures contribute even inside the Nathan Road district.
        using var city=DistrictSurveyImage();
        using var harbour=HarbourSurveyImage();
        static Color Sample(Image image,Rect2 bounds,Vector2 point)
        {
            if(!bounds.HasPoint(point))return default;
            var uv=(point-bounds.Position)/bounds.Size;
            return image.GetPixel((int)(uv.X*image.GetWidth()),(int)(uv.Y*image.GetHeight()));
        }
        foreach(var w in _walkers)
            for(float t=-w.HalfLength;t<=w.HalfLength;t+=.25f)
            {
                var p=w.Center+w.Direction*t;
                var a=Sample(city,Map.Bounds,new(p.X,p.Z));
                var b=Sample(harbour,HarbourBounds,new(p.X,p.Z));
                if(Math.Max(a.R,b.R)>.5f || Math.Max(a.G,b.G)<.5f)
                    throw new Exception($"Walking path leaves the pavement at {p}");
            }
    }
}
