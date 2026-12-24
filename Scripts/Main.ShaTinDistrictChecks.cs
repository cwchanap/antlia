using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

public partial class Main
{
    private void CheckDistrictNetwork()
    {
        if(!HasShaTinDistrict || _shaTinSectionCount!=2191 || _shaTinCrossingCount!=161)
            throw new Exception("Incomplete Sha Tin District road network");
        if(!_estateRoofs.TryGetValue(305948,out float roof) || roof!=42)
            throw new Exception("The Wai must retain its upper podium roof at 42 m");
        // The water polygon has 1,539 sides, five along the survey boundary.
        if(_districtShore[0]!=_districtShore[^1] || ShaTinCoast().Sum(line=>line.Length-1)!=1534)
            throw new Exception("The GPS shoreline must follow every surveyed bank and omit the clipping edges");
        var retained=_shaTinRoads.SelectMany(r=>new[]{r.Points[0],r.Points[^1]}).Distinct().ToArray();
        CheckDistrictRoads(_districtSpeeds.Keys.Take(_shaTinSectionCount),_districtCrossings.Take(_shaTinCrossingCount),
            retained,28,215173);
        CheckSignedCabPostings(new (string,float,int)[]{
            ("TD_57218",42,30),("TD_61929",72,50),("TD_61558",67,50),("TD_62486",47,50),("TD_61640",120,50),
            ("TD_112207",155,70),("TD_62502",220,80),("TD_61108",290,100)},true);
        GD.Print("ANTILA_DISTRICT_NETWORK_OK: retained joins, support, grade, street names and 30/50/70/80/100 km/h postings");
    }

    private void CheckTseungKwanO()
    {
        if(!HasTseungKwanO || _districtSpeeds.Count-_shaTinSectionCount!=845 || _districtCrossings.Count-_shaTinCrossingCount!=8)
            throw new Exception("Incomplete Tseung Kwan O network");
        if(_easternShore.Length!=4 || TseungKwanOCoast().Sum(line=>line.Length-1)!=3692)
            throw new Exception("The eastern GPS shoreline must omit the survey clipping edges");
        var junction=HarbourRoads[_harbourRoadIndex["TD_100166"]].Points[0];
        // The eastern tile must join Tate's Cairn without cutting it or walling off its own north edge.
        if(ShaTinGroundHeight(new(5792,-6976))<250 ||
            new[]{6048f,6400,7168}.Any(x=>Mathf.Abs(ShaTinGroundHeight(new(x,-7200))-ShaTinGroundHeight(new(x,-7168)))>30))
            throw new Exception("Cliff where the Tseung Kwan O terrain tile joins Tate's Cairn");
        var space=GetWorld3D().DirectSpaceState;
        using(var survey=new RoadSurvey(this))
        {
            CheckDistrictRoads(_districtSpeeds.Keys.Skip(_shaTinSectionCount),_districtCrossings.Skip(_shaTinCrossingCount),
                new[]{junction},1,86905);
            // On the way back to Kowloon, check each ramp near the transition
            // where the front and rear axles first see different slopes.
            foreach(string id in new[]{"TD_101955","TD_101953","TD_101951","TD_101949"})
            {
                var at=HarbourRoads[_harbourRoadIndex[id]].Points.MinBy(p=>Mathf.Abs(p.Y-1));
                using var ray=PhysicsRayQueryParameters3D.Create(at+Vector3.Up*.2f,at-Vector3.Up*.2f,BusController.GradeSurface);
                using var hit=space.IntersectRay(ray);
                if(hit.Count==0 || (hit["collider"].AsGodotObject() as Node)?.GetParent()?.Name!="Road_"+id)
                    throw new Exception($"Missing axle pitch on Shun Lee ramp {id}");
            }
        }
        // Both BusController grade rays must stay on the flat transition.
        foreach(float z in new[]{-3232,-3236,-3241,-3246})
        {
            using var ray=PhysicsRayQueryParameters3D.Create(new(5829,1,z),new(5829,-1,z),BusController.GradeSurface);
            using var hit=space.IntersectRay(ray);
            if(hit.Count==0 || Mathf.Abs(hit["position"].AsVector3().Y)>.06f)
                throw new Exception($"Missing axle support at the Shun On Road turn, z={z}");
        }
        // The flat ground under the retained Shun Lee ramp must not override its slope.
        using(var ray=PhysicsRayQueryParameters3D.Create(new(5324,.3f,-3568),new(5324,-.3f,-3568),BusController.GradeSurface))
        using(var hit=space.IntersectRay(ray))
            if(hit.Count>0)throw new Exception("Unexpected flat pitch surface beneath the Shun Lee crossing");
        foreach(float z in new[]{-3247,-3227.43f,-3219.64f,-3200})
        {
            using var ray=PhysicsRayQueryParameters3D.Create(new(5907,.7f,z),new(5913,.7f,z),1);
            using var hit=space.IntersectRay(ray);
            bool wall=hit.Count>0 && (hit["collider"].AsGodotObject() as Node)?.GetParent()?.Name=="KowloonBoundary";
            if(z is -3247 or -3200 ? !wall : hit.Count!=0)
                throw new Exception($"Incorrect Sau Mau Ping boundary at {z}");
        }
        // A clear bore can still leave a trench above it. Probe the park over
        // both carriageways and the dry ground alongside Tong Yin Street.
        void CheckPark(float x,float z,bool slope=false)
        {
            float ground=slope?ShaTinGroundHeight(new(x,z)):0;
            using var ray=PhysicsRayQueryParameters3D.Create(new(x,ground+.25f,z),new(x,ground-.25f,z),1);
            using var hit=space.IntersectRay(ray);
            if(hit.Count==0 || (hit["collider"].AsGodotObject() as Node)?.Name!="TerrainSupport")
                throw new Exception($"Missing ground at ({x}, {ground}, {z}) by Tseung Lam Highway");
        }
        foreach(float x in new[]{8572,8582,8596,8606})
        foreach(float z in new[]{-784,-720,-672})CheckPark(x,z);
        // Terrain should meet the portal walls on both sides of each bore.
        foreach(string id in new[]{"TD_278084","TD_278107","TD_278109"})
        {
            var road=HarbourRoads[_harbourRoadIndex[id]];
            foreach(var p in road.Points.Where(p=>p.Z is >-845 and <-835 or >-526 and <-515))
            {
                CheckPark(p.X-road.Width/2-.5f,p.Z,slope:true);
                CheckPark(p.X+road.Width/2+.5f,p.Z,slope:true);
            }
        }
        var water=GetNode<MeshInstance3D>("JunkBay").Mesh.GetFaces();
        foreach(var at in new[]{new Vector2(9300,195),new Vector2(9080,455),new Vector2(9420,35)})
        {
            using var ray=PhysicsRayQueryParameters3D.Create(new(at.X,2,at.Y),new(at.X,-2,at.Y),1);
            using var hit=space.IntersectRay(ray);
            if(!ShaTinWaterCovers(water,at) || hit.Count==0 || (hit["collider"].AsGodotObject() as Node)?.Name!="JunkBayBed")
                throw new Exception($"Missing Junk Bay water or bed at {at}");
        }
        CheckSignedCabPostings(new (string,float,int)[]{
            ("TD_100649",64,50),("TD_100300",45,50),("TD_101759",40,70),
            ("TD_278115",320,80),("TD_278115",1030,50),("TD_278128",475,80)},true);
        Hud.CheckExpandedMapFooter();
        GD.Print("ANTILA_TSEUNG_KWAN_O_NETWORK_OK: Sau Mau Ping junction, Shun Lee ramp pitch, Junk Bay, road support, street names and 50/70/80 km/h postings");
    }

    private void CheckDistrictRoads(IEnumerable<string> ids,IEnumerable<(int Upper,int Lower,Vector2 Point)> crossings,
        Vector3[] retained,int expectedJoins,float expectedLength)
    {
        using var survey=new RoadSurvey(this);
        var space=GetWorld3D().DirectSpaceState;
        var joins=new HashSet<Vector3>();
        var bounds=NavigationBounds;
        int floors=0,bad=0,obstacles=0;
        double length=0;
        using var ray=new PhysicsRayQueryParameters3D {CollisionMask=1};
        foreach(string id in ids)
        {
            var road=HarbourRoads[_harbourRoadIndex[id]];
            var p=road.Points;
            if(p.Any(at=>!bounds.HasPoint(new(at.X,at.Z))))throw new Exception($"Road {id} falls outside the map");
            foreach(var end in new[]{p[0],p[^1]})
            foreach(var old in retained)
            {
                if(new Vector2(end.X-old.X,end.Z-old.Z).Length()>.02f)continue;
                if(Mathf.Abs(end.Y-old.Y)>.002f)throw new Exception($"Open district connection {id} at {end}, expected {old}");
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
                    if(body==null || body.GetParent()==_kowloonAreaGround || Mathf.Abs(hit["position"].AsVector3().Y-at.Y)>.16f ||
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
        if(joins.Count!=expectedJoins || Math.Abs(length-expectedLength)>1)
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
        foreach(var (upper,lower,crossing) in crossings)
        {
            var top=At(upper,crossing);var bottom=At(lower,crossing);
            ray.From=bottom+Vector3.Up*.5f;ray.To=top+Vector3.Up*.1f;
            using var hit=space.IntersectRay(ray);
            float clearance=hit.Count==0?0:hit["position"].AsVector3().Y-bottom.Y;
            if(clearance<4.6f)
                throw new Exception($"Insufficient clearance at {crossing} on {HarbourRoads[lower].Name}, got {clearance:0.00} m");
            minimum=Mathf.Min(minimum,clearance);
        }
        GD.Print($"ANTILA_DISTRICT_DECKS_OK: {crossings.Count()} crossings, minimum {minimum:0.00} m measured headroom");
        if(bad+obstacles>0)throw new Exception($"Found {bad} unsupported district lanes and {obstacles} obstacles");
    }

    private static Vector3 EasternDriveTarget(List<Vector3> path,int closest,bool tight)
    {
        // Set up wide for a square left before winding on the steering.
        int bend=-1;
        float look=tight?9:7,offset=tight?.5f:1.4f;
        for(int i=Math.Max(1,closest);i<Math.Min(path.Count-1,closest+9);i++)
        {
            var incoming=(path[i]-path[i-1]).Normalized();
            var outgoing=(path[i+1]-path[i]).Normalized();
            float turn=incoming.Dot(outgoing);
            if(turn>.2f || incoming.Cross(outgoing).Y<=0)continue;
            bend=i;look=turn<-.28f?17:13;break;
        }
        int target=closest;
        for(float d=0;target<path.Count-2 && d<look;target++)d+=path[target].DistanceTo(path[target+1]);
        if(bend>=0)offset=target<bend?-1.4f:.6f;
        var heading=path[target+1]-path[target-1];
        return path[target]-heading.Cross(Vector3.Up).Normalized()*offset;
    }

    private async Task CheckDistrictDrives(bool east=false)
    {
        var paths=new Dictionary<string,(string[] SourceIds,float LaneSide,List<Vector3>? Guide)>();
        var filter=OS.GetCmdlineUserArgs().FirstOrDefault(arg=>arg.StartsWith("--circuit="));
        var wheels=Bus.Model.FindChildren("Wheel_*","Node3D",true,false).Cast<Node3D>().ToArray();
        if(wheels.Length!=6)throw new Exception("District launches need all six wheels");
        using var ray=new PhysicsRayQueryParameters3D {CollisionMask=1};
        for(int i=0;i<DistrictTours.Length;i++)
        {
            int route=ShaTinCentreIndex+i;
            if(east!=(route>=TseungKwanOIndex))continue;
            var shortcut=FreeDriveShortcuts.Single(s=>s.Drive==route);
            if(filter!=null && filter!=$"--circuit={shortcut.Key}")continue;
            ShowScreen(AppScreen.FreeDrive);
            using var key=new InputEventKey {Keycode=shortcut.Key,PhysicalKeycode=shortcut.Key,Pressed=true};
            _UnhandledInput(key);
            if(Menu || !HarbourDrive || ActiveFreeDriveGuide is not {Return.Length:>1} guide || guide.Shortcut!=shortcut.Key.ToString())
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
        // Exercise each covered direction that the circuits miss.
        if(east && (filter==null || filter=="--circuit=westbound"))
            paths.Add("Cross Bay Link westbound",(new[]{"TD_278128","TD_278103","TD_278088","TD_278083",
                "TD_278084","TD_278107","TD_278087","TD_278225"},-1,null));
        // Drivers arriving from Kowloon take these turns between the guided loops.
        if(east && (filter==null || filter=="--circuit=links"))
        {
            paths.Add("Haven of Hope Road → Ling Hong Road",(new[]{"-TD_271085","TD_102044","-TD_102043","TD_100716"},-1,null));
            paths.Add("Po Fung Road → Po Hong Road",(new[]{"-TD_100919","TD_100892","-TD_100917","-TD_100916",
                "TD_101868","TD_100734","TD_100735","TD_100914"},-1,null));
        }
        if(!east && (filter==null || filter=="--circuit=bypass"))
            paths.Add("Ma On Shan Bypass",(new[]{"TD_60599","TD_62662","TD_62328"},-1,null));
        if(paths.Count==0)throw new Exception("Unknown district circuit "+filter);
        // A long wheelbase can cut across the inside kerb between surveyed
        // samples even when the bus body is clear. Check all axles in motion.
        var contacts=wheels.Select(w=>Bus.ToLocal(w.GlobalPosition)).Select(p=>new Vector3(p.X,0,p.Z)).ToArray();
        int ticks=0,misses=0;
        bool previousFloor=true;
        float maxGap=0;
        Vector3 worst=default;
        void CheckWheels(int index)
        {
            var pose=Bus.GlobalTransform;
            // On Wan Po Road the body can clear its contact margin for a
            // single tick. Require all six tyres within 3 cm in that case.
            bool floor=Bus.IsOnFloor();
            if(!floor && !previousFloor)throw new Exception($"Lost floor contact at {pose.Origin}, point {index}");
            previousFloor=floor;
            ticks++;
            var space=GetWorld3D().DirectSpaceState;
            foreach(var contact in contacts)
            {
                var at=pose*contact;
                ray.From=at+Vector3.Up*.5f;ray.To=at-Vector3.Up;
                using var hit=space.IntersectRay(ray);
                var surface=hit.Count>0?(hit["collider"].AsGodotObject() as Node)?.GetParent():null;
                // The Shun Lee part of F4 uses the existing Kowloon ground and ramps.
                string? name=surface?.Name.ToString();
                bool retained=at.X<5910 && (surface==_kowloonAreaGround || name?.StartsWith("Road_",StringComparison.Ordinal)==true);
                if(surface==null || !retained && !IsShaTinRoadFloor(name))
                {
                    if(misses++<10)GD.Print($"ANTILA_WHEEL_OFF_ROAD: {at}, point {index}, tick {ticks}, found {name}");
                    continue;
                }
                float gap=Mathf.Abs(at.Y-hit["position"].AsVector3().Y);
                if(!floor && gap>.03f)throw new Exception($"Airborne at {at}, point {index}, tyre gap {gap:F3} m");
                if(gap>maxGap){maxGap=gap;worst=at;}
            }
        }
        // Start far along the odometer so the return check still catches a float accumulator, whatever ran before.
        if(east)Bus.DistanceDriven+=1_000_000;
        await CheckHarbourDrives(signedDrives:paths,checkRide:east?CheckWheels:null,eastern:east);
        if(misses>0 || maxGap>.16f)throw new Exception($"Found {misses} unsupported wheels, maximum gap {maxGap:F3} m at {worst}");
        if(east)GD.Print($"ANTILA_TSEUNG_KWAN_O_RIDE_OK: {ticks} physics ticks, {ticks*contacts.Length} wheel probes, maximum gap {maxGap:F3} m at {worst}");
        GD.Print($"ANTILA_DISTRICT_DRIVES_OK: complete circuits={circuits}, one-way runs={paths.Count-circuits}");
    }
}
