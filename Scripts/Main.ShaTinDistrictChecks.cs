using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

public partial class Main
{
    private void CheckDistrictNetwork()
    {
        if(!HasShaTinDistrict || _shaTinSectionCount!=2994 || _shaTinCrossingCount!=296)
            throw new Exception("Incomplete Sha Tin District road network");
        if(!_estateRoofs.TryGetValue(305948,out float roof) || roof!=42)
            throw new Exception("The Wai must retain its upper podium roof at 42 m");
        if(DistrictMapCoast().Sum(line=>line.Length-1)!=18550)
            throw new Exception("The GPS shoreline must follow every surveyed bank and omit the clipping edges");
        // The district meets the Lion Rock and Sun Tin Wai roads, and the Kowloon roads kept from before.
        static Vector3[] Ends(IEnumerable<List<Vector3>> roads)=>roads.SelectMany(p=>new[]{p[0],p[^1]}).Distinct().ToArray();
        CheckDistrictBores();
        CheckDistrictRoads(_districtSpeeds.Keys.Take(_shaTinSectionCount),_districtCrossings.Take(_shaTinCrossingCount),
            new[]{(Ends(_shaTinRoads.Select(road=>road.Points)),41),
                (Ends(HarbourRoads.Take(RetainedHarbourRoadCount).Select(road=>road.Points)),8)},320286);
        CheckSignedCabPostings(new (string,float,int)[]{
            ("TD_57218",42,30),("TD_61929",72,50),("TD_61558",67,50),("TD_62486",47,50),("TD_61640",120,50),
            ("TD_112207",155,70),("TD_62502",220,80),("TD_61108",290,100),
            ("TD_103280",2000,70),("TD_56782",1300,70),("TD_112021",1000,80),("TD_125034",500,70)},true);
        GD.Print("ANTILA_DISTRICT_NETWORK_OK: retained joins, support, grade, street names and 30/50/70/80/100 km/h postings");
    }

    private void CheckTseungKwanO()
    {
        if(!HasTseungKwanO || _districtSpeeds.Count-_shaTinSectionCount!=845 || _districtCrossings.Count-_shaTinCrossingCount!=8)
            throw new Exception("Incomplete Tseung Kwan O network");
        var junction=HarbourRoads[_harbourRoadIndex["TD_100166"]].Points[0];
        // The shared lattice must carry Tate's Cairn east without a cut or a wall.
        if(ShaTinGroundHeight(new(5792,-6976))<250 ||
            new[]{6048f,6400,7168}.Any(x=>Mathf.Abs(ShaTinGroundHeight(new(x,-7200))-ShaTinGroundHeight(new(x,-7168)))>30))
            throw new Exception("Cliff in the ground east of Tate's Cairn");
        var space=GetWorld3D().DirectSpaceState;
        using(var survey=new RoadSurvey(this))
        {
            CheckDistrictRoads(_districtSpeeds.Keys.Skip(_shaTinSectionCount),_districtCrossings.Skip(_shaTinCrossingCount),
                new[]{(new[]{junction},1)},86905);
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
        // Both ends of a bus must meet a floor on the flat transition.
        foreach(float z in new[]{-3232,-3236,-3241,-3246})
        {
            using var ray=PhysicsRayQueryParameters3D.Create(new(5829,1,z),new(5829,-1,z),BusController.GradeSurface|BusController.GroundSurface);
            using var hit=space.IntersectRay(ray);
            if(hit.Count==0 || Mathf.Abs(hit["position"].AsVector3().Y)>.06f)
                throw new Exception($"Missing axle support at the Shun On Road turn, z={z}");
        }
        // The district ground carries on east of the retained streets, so no wall stands at X=5910.
        foreach(float z in new[]{-2760,-3000,-3200,-3219.64f,-3227.43f,-3247,-3500})
        {
            using var ray=PhysicsRayQueryParameters3D.Create(new(5907,.7f,z),new(5913,.7f,z),1);
            using var hit=space.IntersectRay(ray);
            if(hit.Count!=0 || BoundaryWallAt(new(5910,z)))throw new Exception($"Obsolete Sau Mau Ping boundary at {z}");
            using var city=PhysicsRayQueryParameters3D.Create(new(5907,.1f,z),new(5907,-.1f,z),1);
            using var floor=space.IntersectRay(city);
            if(floor.Count==0 || Mathf.Abs(floor["position"].AsVector3().Y)>.05f)throw new Exception($"Missing street ground at {z}");
            CheckDistrictGroundContinues(new(5913,z));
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
        var water=GetNode<MeshInstance3D>("TidalWater").Mesh.GetFaces();
        foreach(var at in new[]{new Vector2(9300,195),new Vector2(9080,455),new Vector2(9420,35)})
        {
            using var ray=PhysicsRayQueryParameters3D.Create(new(at.X,2,at.Y),new(at.X,-2,at.Y),1);
            using var hit=space.IntersectRay(ray);
            if(!ShaTinWaterCovers(water,at) || hit.Count==0 || (hit["collider"].AsGodotObject() as Node)?.Name!="TidalWaterBed")
                throw new Exception($"Missing Junk Bay water or bed at {at}");
        }
        CheckSignedCabPostings(new (string,float,int)[]{
            ("TD_100649",64,50),("TD_100300",45,50),("TD_101759",40,70),
            ("TD_278115",320,80),("TD_278115",1030,50),("TD_278128",475,80)},true);
        Hud.CheckExpandedMapFooter();
        GD.Print("ANTILA_TSEUNG_KWAN_O_NETWORK_OK: Sau Mau Ping junction, Shun Lee ramp pitch, Junk Bay, road support, street names and 50/70/80 km/h postings");
    }

    // The first bore ends inside the triangle and leaves a notch in it. The trim line of the second crosses the notch.
    private static void CheckBoreTrim()
    {
        static BoreCut Bore(Rect2 plan,Vector3 from,Vector3 to)
            =>new(new[]{plan.Position,new(plan.End.X,plan.Position.Y),plan.End,new(plan.Position.X,plan.End.Y)},plan,new[]{from,to});
        var cuts=new List<BoreCut>
        {
            Bore(new(2.5f,-2,3,8),new(4,-1,-2),new(4,-1,6)),
            Bore(new(-1,3.5f,3,3),new(-1,-6,5),new(2,-6,5))
        };
        float left=0;
        foreach(var ring in TrimToBores(cuts,new(0,2,0),new(16,-2,0),new(0,-1,16)))
        {
            var corners=Geometry2D.TriangulatePolygon(ring);
            if(corners.Length==0)throw new InvalidOperationException("The ground beside two bores cannot be triangulated");
            for(int i=0;i<corners.Length;i+=3)
                left+=Mathf.Abs((ring[corners[i+1]]-ring[corners[i]]).Cross(ring[corners[i+2]]-ring[corners[i]]))/2;
        }
        // The first takes 3 x 6 m of the 128 m2. The second lies too deep to take any.
        if(Mathf.Abs(left-110)>.01f)throw new InvalidOperationException($"The ground beside two bores covers {left:0.00} m2, not 110");
    }

    // Every lining has its ceiling, nothing stands inside it, inside a cut or in an open road alongside it,
    // and the retaining walls are solid.
    private void CheckDistrictBores()
    {
        CheckBoreTrim();
        using var survey=new RoadSurvey(this);
        var space=GetWorld3D().DirectSpaceState;
        using var ray=new PhysicsRayQueryParameters3D {CollisionMask=1};
        var buildings=new Vector3(float.PositiveInfinity,0,0);
        int lined=0,beside=0,clear=0,walls=0,lanes=0,bad=0;
        // True where the span runs into or along a lining at about its height, so a wall could stand across it.
        bool Beside(Vector3 a,Vector3 b,float reach)
        {
            var side=(b-a).Cross(Vector3.Up).Normalized();
            foreach(float t in new[]{0f,.5f,1})
            foreach(float across in new[]{-reach,0,reach})
            {
                var at=a.Lerp(b,t)+side*across;
                var plan=new Vector2(at.X,at.Z);
                if(ShaTinTunnelCells.TryGetValue(ShaTinTerrainBin(plan),out var near) && near.Any(k=>
                {
                    var (from,to,width)=_shaTinTunnelSpans[k];
                    var (floor,distance)=OnSpan(from,to,plan);
                    return Mathf.Abs(floor-at.Y)<2 && distance<width/2+.5f;
                }))return true;
            }
            return false;
        }
        // True where another road's lining carries on from this end.
        bool OtherLining(Vector3 end)=>_shaTinTunnelSpans.Count(s=>s.From.DistanceTo(end)<.01f || s.To.DistanceTo(end)<.01f)>1;
        void Fail(string message){if(bad++<60)GD.Print("ANTILA_DISTRICT_BORE_FAULT: "+message);}
        (string Name,Vector3 At) Hit(Vector3 from,Vector3 to)
        {
            ray.From=from;ray.To=to;
            using var hit=space.IntersectRay(ray);
            if(hit.Count==0)return ("",default);
            var body=(Node)hit["collider"].AsGodotObject();
            return (body.GetParent().Name+"/"+body.Name,hit["position"].AsVector3());
        }
        for(int index=0;index<HarbourRoads.Count;index++)
        {
            var road=HarbourRoads[index];
            bool bore=_districtBores.TryGetValue(index,out var lining);
            var p=road.Points;
            string id=_harbourRoadIndex.First(row=>row.Value==index).Key;
            for(int i=0;i+1<p.Count;i++)
            {
                var a=p[i];var b=p[i+1];var middle=(a+b)/2;
                bool covered=bore && lining.Lines(i);
                bool sunk=_districtSpeeds.ContainsKey(id) && Mathf.Min(a.Y,b.Y)<-.035f && !DistrictGroundAt(new(middle.X,middle.Z));
                if(bore)
                {
                    var (name,at)=Hit(middle+Vector3.Up*.35f,middle+Vector3.Up*8);
                    bool own=name=="ShaTinCeiling_"+id+"/Solid" || name.StartsWith("ShaTinCeiling_"+id+"_",StringComparison.Ordinal);
                    // Where linings fork, the ceiling of the other one at the same height roofs this road too.
                    bool roofed=name.StartsWith("ShaTinCeiling_",StringComparison.Ordinal) && Mathf.Abs(at.Y-middle.Y-ShaTinTunnelHeight)<=.05f;
                    if(InsideShaTinTunnel(middle+Vector3.Up*2)!=covered || (covered?!roofed:own))
                        Fail($"{id} span {i} at {middle}, lined={covered}, overhead {name} at y={at.Y:0.00}");
                }
                // The outer lanes of a bend lie past the ends of both spans. A portal has only one.
                if(covered)foreach(int end in new[]{i,i+1})
                {
                    if(end==i && i>lining.First)continue; // the same joint as the end of the last span
                    bool joint=end>lining.First && end<lining.Last;
                    var on=(b-a).Slide(Vector3.Up).Normalized();
                    if(joint)on=(on+(p[end+1]-p[end]).Slide(Vector3.Up).Normalized()).Normalized();
                    foreach(int sign in new[]{-1,1})
                    {
                        var lane=p[end]+on.Cross(Vector3.Up)*(sign*(road.Width/2-.3f))+Vector3.Up*2;
                        if(!joint)lane+=on*(end==i?-.05f:.05f);
                        if(InsideShaTinTunnel(lane)!=(joint || OtherLining(p[end])))
                            Fail($"{id} {(joint?"bend":"portal")} {end}: the outer lane at {lane} is {(joint?"not ":"")}taken as covered");
                        lanes++;
                    }
                }
                bool alongside=!covered && (bore || !road.Tunnel) && Beside(a,b,road.Width/2-.3f);
                if(!covered && !sunk && !alongside)continue;
                if(covered)lined++;
                if(alongside)beside++;
                // District blocks stream in near the camera. Bring in every cell that reaches a bore or a cut.
                var plan=new Rect2(new(a.X,a.Z),Vector2.Zero).Expand(new(b.X,b.Z)).Grow(road.Width);
                foreach(var cell in _visuals.Cells)
                    if(cell.Live==null && cell.Bounds.Grow(.1f).Intersects(plan))cell.Load();
                // Retained buildings only collide near where they are wanted.
                if(!DistrictGroundAt(new(middle.X,middle.Z)) && buildings.DistanceTo(middle)>200)EnsureBuildingsAt(buildings=middle);
                var side=(b-a).Cross(Vector3.Up).Normalized();
                float reach=road.Width/2-.3f;
                foreach(float height in new[]{.5f,1.5f,3,4.4f})
                foreach(float across in new[]{-reach,-reach/2,0,reach/2,reach})
                {
                    var offset=side*across+Vector3.Up*height;
                    var (name,at)=Hit(a+offset,b+offset);
                    if(name.Length>0)Fail($"{id} span {i}: {name} stands inside at {at}, {across:0.0} m across and {height} m up");
                    clear++;
                }
            }
        }
        foreach(var line in _districtWalls)
            for(int i=1;i<line.Length;i++)
            {
                var a=line[i-1];var b=line[i];var middle=(a+b)/2;
                var side=new Vector3(b.X-a.X,0,b.Z-a.Z).Cross(Vector3.Up).Normalized()*.6f;
                foreach(float y in new[]{middle.Y+.15f,ShaTinWallTop-.15f})
                {
                    var from=new Vector3(middle.X,y,middle.Z);
                    var (name,at)=Hit(from+side,from-side);
                    if(!name.StartsWith("DistrictWall_",StringComparison.Ordinal))
                        Fail($"retaining wall missing at {from}, found {name} at {at}");
                    walls++;
                }
            }
        PrepareWorldAt(Bus.Position);
        if(bad>0)throw new Exception($"Found {bad} faults in the district tunnels and cuts");
        GD.Print($"ANTILA_DISTRICT_BORES_OK: {_districtBores.Count} tunnel roads, {lined} lined spans, {beside} open spans beside a lining, {lanes} outer lanes at bends and portals, {clear} rays through bores and cuts, {walls} along retaining walls");
    }

    private void CheckDistrictRoads(IEnumerable<string> ids,IEnumerable<(int Upper,int Lower,Vector2 Point)> crossings,
        (Vector3[] Ends,int Joins)[] retained,float expectedLength)
    {
        using var survey=new RoadSurvey(this);
        var space=GetWorld3D().DirectSpaceState;
        var sections=ids.ToArray();
        var joins=new List<Vector3>();
        foreach(var (ends,expected) in retained)
        {
            var met=new HashSet<Vector3>();
            foreach(string id in sections)
            {
                var p=HarbourRoads[_harbourRoadIndex[id]].Points;
                foreach(var end in new[]{p[0],p[^1]})
                foreach(var old in ends)
                {
                    if(new Vector2(end.X-old.X,end.Z-old.Z).Length()>.02f)continue;
                    if(Mathf.Abs(end.Y-old.Y)>.002f)throw new Exception($"Open district connection {id} at {end}, expected {old}");
                    met.Add(end);
                }
            }
            if(met.Count!=expected)throw new Exception($"Unexpected district joins {met.Count}, expected {expected}");
            joins.AddRange(met);
        }
        // Where a branch ends on a retained road, it takes that road's slope across its own width.
        bool OnRetained(Vector2 at,float y)=>joins.Any(join=>at.DistanceTo(new(join.X,join.Z))<6.6f) &&
            _shaTinSurfaceCells.TryGetValue(ShaTinTerrainBin(at),out var near) && near.Any(k=>
            {
                var (from,to,width)=_shaTinSurfaceSpans[k];
                var (height,distance)=OnSpan(from,to,at);
                return distance<width/2+1 && Mathf.Abs(y-height)<=.16f;
            });
        var bounds=NavigationBounds;
        int floors=0,bad=0,obstacles=0;
        double length=0;
        using var ray=new PhysicsRayQueryParameters3D {CollisionMask=1};
        bool Paves(Vector3 at,out Node? body,out float y)
        {
            ray.From=at+Vector3.Up*.35f;ray.To=at-Vector3.Up*.35f;
            using var hit=space.IntersectRay(ray);
            body=hit.Count==0?null:hit["collider"].AsGodotObject() as Node;
            y=hit.Count==0?-999:hit["position"].AsVector3().Y;
            return body!=null && body.GetParent()!=_kowloonAreaGround && (Mathf.Abs(y-at.Y)<=.16f || OnRetained(new(at.X,at.Z),y)) &&
                (body is StaticBody3D solid && (solid.CollisionLayer&BusController.GradeSurface)!=0 || IsShaTinRoadFloor(body.GetParent()?.Name.ToString()));
        }
        foreach(string id in sections)
        {
            var road=HarbourRoads[_harbourRoadIndex[id]];
            var p=road.Points;
            if(p.Any(at=>!bounds.HasPoint(new(at.X,at.Z))))throw new Exception($"Road {id} falls outside the map");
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
                    // A ray can slip through the hairline between two triangles. Probe 1 cm further on.
                    if(!Paves(at,out var body,out float y) && !Paves(at+delta.Normalized()*.01f,out body,out y) && bad++<120)
                        GD.Print($"ANTILA_DISTRICT_MISSING_FLOOR: {id} {i} offset {offset} {at} {body?.GetPath()} y={y}");
                    ray.From=at+Vector3.Up*.35f;ray.To=at+Vector3.Up*4.6f;
                    using var overhead=space.IntersectRay(ray);
                    if(overhead.Count>0 && obstacles++<80)
                        GD.Print($"ANTILA_DISTRICT_OBSTRUCTION: {id} {i} offset {offset} {at} {(overhead["collider"].AsGodotObject() as Node)?.GetPath()} y={overhead["position"].AsVector3().Y}");
                    floors++;
                }
            }
        }
        if(Math.Abs(length-expectedLength)>1)throw new Exception($"Unexpected district coverage, {length} m");
        GD.Print($"ANTILA_DISTRICT_PAVEMENT: {floors} lane and body samples, {bad} failures, {obstacles} obstructions, {length:0} modelled metres, {joins.Count} retained joins");
        Vector3 At(int index,Vector2 at)
        {
            var p=HarbourRoads[index].Points;
            float height=Enumerable.Range(1,p.Count-1).Select(i=>OnSpan(p[i-1],p[i],at)).MinBy(near=>near.Distance).Height;
            return new(at.X,height,at.Y);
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
        void Run(string circuit,string name,params string[] sources)
        {
            if(!east && (filter==null || filter=="--circuit="+circuit))paths.Add(name,(sources,-1,null));
        }
        Run("bypass","Ma On Shan Bypass","TD_60599","TD_62662","TD_62328");
        // Both bores of the long tunnels, with the open roads at each end.
        Run("tates-cairn","Tate's Cairn Tunnel northbound","TD_102960","TD_103709","TD_103496","TD_103280","TD_61823","TD_285290",
            "TD_261309","TD_62146","TD_63048","TD_63051","TD_61297");
        Run("tates-cairn","Tate's Cairn Tunnel southbound","TD_261311","TD_103326","TD_103498","TD_103711");
        Run("tsing-sha","Tsing Sha Highway southbound","TD_112018","TD_164279","TD_125038","TD_164140","TD_261295","TD_112022",
            "TD_164202","TD_164204","TD_112024");
        Run("tsing-sha","Tsing Sha Highway northbound","TD_164203","TD_164205","TD_112021","TD_164139","TD_261292","TD_261293",
            "TD_125034","TD_112019");
        Run("shing-mun","Shing Mun Tunnels westbound","TD_56780","TD_59194","TD_56782","TD_59659","TD_56944","TD_261307",
            "TD_57636","TD_58271","TD_58648","TD_58152");
        Run("shing-mun","Shing Mun Tunnels eastbound","TD_58741","TD_59916","TD_59654");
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
                bool Support(Vector3 probe,out string? name,out float height)
                {
                    ray.From=probe+Vector3.Up*.5f;ray.To=probe-Vector3.Up;
                    using var hit=space.IntersectRay(ray);
                    var surface=hit.Count>0?(hit["collider"].AsGodotObject() as Node)?.GetParent():null;
                    name=surface?.Name.ToString();
                    height=surface==null?0:hit["position"].AsVector3().Y;
                    // The Shun Lee part of F4 uses the existing Kowloon ground and ramps.
                    bool retained=probe.X<5910 && (surface==_kowloonAreaGround || name?.StartsWith("Road_",StringComparison.Ordinal)==true);
                    return surface!=null && (retained || IsShaTinRoadFloor(name));
                }
                // A ray can slip through the hairline between two road batches. Probe 1 cm further on.
                if(!Support(at,out var name,out float height) && !Support(at-pose.Basis.Z*.01f,out name,out height))
                {
                    if(misses++<10)GD.Print($"ANTILA_WHEEL_OFF_ROAD: {at}, point {index}, tick {ticks}, found {name}");
                    continue;
                }
                float gap=Mathf.Abs(at.Y-height);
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
