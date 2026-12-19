using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

public partial class Main
{
    private void CheckDistrictNetwork()
    {
        if(!HasShaTinDistrict || _districtSpeeds.Count!=2191 || _districtCrossings.Count!=161)
            throw new Exception("Incomplete Sha Tin District road network");
        if(!_estateRoofs.TryGetValue(305948,out float roof) || roof!=42)
            throw new Exception("The Wai must retain its upper podium roof at 42 m");
        // The water polygon has 1,539 sides, five along the survey boundary.
        if(_districtShore[0]!=_districtShore[^1] || DistrictMapCoast().Sum(line=>line.Length-1)!=1534)
            throw new Exception("The GPS shoreline must follow every surveyed bank and omit the clipping edges");
        using var survey=new RoadSurvey(this);
        var space=GetWorld3D().DirectSpaceState;
        var retained=_shaTinRoads.SelectMany(r=>new[]{r.Points[0],r.Points[^1]}).Distinct().ToArray();
        var joins=new HashSet<Vector3>();
        int floors=0,bad=0,obstacles=0;
        float length=0;
        using var ray=new PhysicsRayQueryParameters3D {CollisionMask=1};
        foreach(string id in _districtSpeeds.Keys)
        {
            var road=HarbourRoads[_harbourRoadIndex[id]];
            var p=road.Points;
            foreach(var end in new[]{p[0],p[^1]})
            foreach(var old in retained)
            {
                if(new Vector2(end.X-old.X,end.Z-old.Z).Length()>.02f)continue;
                if(Mathf.Abs(end.Y-old.Y)>.002f)throw new Exception($"Open Sha Tin connection {id} at {end}, expected {old}");
                joins.Add(end);
            }
            // Probe the centreline, both lanes and both sides of each bus.
            // A lane centre alone misses narrowing on tight corners.
            float lane=BusLaneCenterOffset(road.Width,road.Elevated),half=BusEnvelopeWidth/2;
            var offsets=new[]{-lane-half,-lane,-lane+half,0,lane-half,lane,lane+half};
            for(int i=1;i<p.Count;i++)
            {
                var delta=p[i]-p[i-1];float run=new Vector2(delta.X,delta.Z).Length();
                if(run<.01f || Mathf.Abs(delta.Y)>run*ShaTinMaximumGrade+.001f)
                    throw new Exception($"Invalid profile {id}, span {i} {delta}");
                length+=run;
                var side=delta.Cross(Vector3.Up).Normalized();
                foreach(float offset in offsets)
                {
                    var at=(p[i-1]+p[i])/2+side*offset;
                    ray.From=at+Vector3.Up*.35f;ray.To=at-Vector3.Up*.25f;
                    using var hit=space.IntersectRay(ray);
                    var body=hit.Count==0?null:hit["collider"].AsGodotObject() as Node;
                    if(body==null || Mathf.Abs(hit["position"].AsVector3().Y-at.Y)>.16f ||
                        (body is not StaticBody3D solid || (solid.CollisionLayer&BusController.GradeSurface)==0) &&
                        !IsShaTinRoadFloor(body.GetParent()?.Name.ToString()))
                    {
                        if(bad++<120)GD.Print($"ANTILA_DISTRICT_MISSING_FLOOR: {id} {i} offset {offset} {at} {body?.GetPath()} y={(hit.Count==0?-999:hit["position"].AsVector3().Y)}");
                    }
                    ray.From=at+Vector3.Up*.35f;ray.To=at+Vector3.Up*4.6f;
                    using var overhead=space.IntersectRay(ray);
                    if(overhead.Count>0 && obstacles++<80)
                        GD.Print($"ANTILA_DISTRICT_OBSTRUCTION: {id} {i} offset {offset} {at} {(overhead["collider"].AsGodotObject() as Node)?.GetPath()} y={overhead["position"].AsVector3().Y}");
                    floors++;
                }
            }
        }
        if(joins.Count!=28 || Mathf.Abs(length-215173)>150)
            throw new Exception($"Unexpected district coverage {joins.Count} joins, {length} m");
        GD.Print($"ANTILA_DISTRICT_PAVEMENT: {floors} lane and body samples, {bad} failures, {obstacles} obstructions, {length:0} modelled metres, {joins.Count} retained joins");
        Vector3 At(int index,Vector2 at)
        {
            var p=HarbourRoads[index].Points;
            float best=float.PositiveInfinity;Vector3 point=default;
            for(int i=1;i<p.Count;i++)
            {
                var a=new Vector2(p[i-1].X,p[i-1].Z);var axis=new Vector2(p[i].X,p[i].Z)-a;
                float t=Mathf.Clamp((at-a).Dot(axis)/axis.LengthSquared(),0,1);
                float d=at.DistanceSquaredTo(a+axis*t);
                if(d<best){best=d;point=p[i-1].Lerp(p[i],t);}
            }
            return point;
        }
        float minimum=float.PositiveInfinity;
        foreach(var (upper,lower,crossing) in _districtCrossings)
        {
            var top=At(upper,crossing);var bottom=At(lower,crossing);
            ray.From=bottom+Vector3.Up*.5f;ray.To=top+Vector3.Up*.1f;
            using var hit=space.IntersectRay(ray);
            float clearance=hit.Count==0?0:hit["position"].AsVector3().Y-bottom.Y;
            if(clearance<4.6f)
                throw new Exception($"Insufficient clearance at {crossing} on {HarbourRoads[lower].Name}, got {clearance:0.00} m");
            minimum=Mathf.Min(minimum,clearance);
        }
        GD.Print($"ANTILA_DISTRICT_DECKS_OK: {_districtCrossings.Count} crossings, minimum {minimum:0.00} m measured headroom");
        CheckSignedCabPostings(new (string,float,int)[]{
            ("TD_57218",42,30),("TD_61929",72,50),("TD_61558",67,50),("TD_62486",47,50),("TD_61640",120,50),
            ("TD_112207",155,70),("TD_62502",220,80),("TD_61108",290,100)},true);
        if(bad+obstacles>0)throw new Exception($"Found {bad} unsupported district lanes and {obstacles} obstacles");
        GD.Print("ANTILA_DISTRICT_NETWORK_OK: retained joins, support, grade, street names and 30/50/70/80/100 km/h postings");
    }

    private async Task CheckDistrictDrives()
    {
        var paths=new Dictionary<string,(string[] SourceIds,float LaneSide,List<Vector3>? Guide)>();
        var filter=OS.GetCmdlineUserArgs().FirstOrDefault(arg=>arg.StartsWith("--circuit="));
        var wheels=Bus.Model.FindChildren("Wheel_*","Node3D",true,false).Cast<Node3D>().ToArray();
        if(wheels.Length!=6)throw new Exception("District launches need all six wheels");
        using var ray=new PhysicsRayQueryParameters3D {CollisionMask=1};
        for(int i=0;i<DistrictTours.Length;i++)
        {
            if(filter!=null && filter!=$"--circuit=F{i+5}")continue;
            int route=ShaTinCentreIndex+i;
            var shortcut=FreeDriveShortcuts.Single(s=>s.Drive==route);
            ShowRouteSelect();
            using var key=new InputEventKey {Keycode=shortcut.Key,PhysicalKeycode=shortcut.Key,Pressed=true};
            _UnhandledInput(key);
            if(Menu || !HarbourDrive || ActiveFreeDriveGuide is not {Return.Length:>1} guide || guide.Shortcut!=$"F{5+i}")
                throw new Exception($"District shortcut {shortcut.Key} lost its circuit");
            if(guide.Outward[0].DistanceTo(guide.Return[^1])>.02f || guide.Outward[^1].DistanceTo(guide.Return[0])>.12f ||
                Bus.Position.DistanceTo(guide.Outward[0])>4)
                throw new Exception($"District guide {shortcut.Key} does not close at its starting lane");
            // The front wheels can be on the right road while the rear hangs
            // over a junction. Probe the launch before the first physics tick.
            foreach(var wheel in wheels)
            {
                var at=wheel.GlobalPosition;
                ray.From=new(at.X,Bus.Position.Y+.5f,at.Z);
                ray.To=new(at.X,Bus.Position.Y-.6f,at.Z);
                using var hit=GetWorld3D().DirectSpaceState.IntersectRay(ray);
                if(hit.Count==0 || !IsShaTinRoadFloor((hit["collider"].AsGodotObject() as Node)?.GetParent()?.Name.ToString()))
                    throw new Exception($"No road at {shortcut.Key} launch under {wheel.Name} at {at}");
            }
            Hud.CheckFreeDriveGuideMap(guide);
            var ids=_harbourRouteSources[route].Concat(_districtReturns[i]).ToArray();
            paths.Add(guide.Title,(ids,-1,null));
        }
        int circuits=paths.Count;
        if(circuits>0)GD.Print($"ANTILA_DISTRICT_LAUNCHES_OK: {circuits} closed guides, {circuits*wheels.Length} wheel positions");
        // Free driving reaches this underpass beyond the Wu Kai Sha turnaround.
        if(filter==null || filter=="--circuit=bypass")
            paths.Add("Ma On Shan Bypass",(new[]{"TD_60599","TD_62662","TD_62328"},-1,null));
        if(paths.Count==0)throw new Exception("Unknown district circuit "+filter);
        await CheckHarbourDrives(signedDrives:paths);
        GD.Print($"ANTILA_DISTRICT_DRIVES_OK: complete circuits={circuits}, bypass runs={paths.Count-circuits}");
    }
}
