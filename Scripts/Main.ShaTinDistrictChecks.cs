using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Plan=System.Numerics.Vector2;
using Sides=System.Numerics.Vector4;

public partial class Main
{
    private static Vector3[] Ends(IEnumerable<List<Vector3>> roads)=>roads.SelectMany(p=>new[]{p[0],p[^1]}).Distinct().ToArray();

    // The ends of one district's roads, where the roads of the next district join.
    private Vector3[] DistrictEnds(string area)=>
        Ends(_districtSpeeds.Keys.Take(_districtParts[area].Roads).Select(id=>HarbourRoads[_harbourRoadIndex[id]].Points));

    private void CheckDistrictSize(string area,int roads,int crossings)
    {
        if(!_districtParts.TryGetValue(area,out var part) || part.Roads.GetOffsetAndLength(_districtSpeeds.Count).Length!=roads ||
            part.Crossings.GetOffsetAndLength(_districtCrossings.Count).Length!=crossings)
            throw new Exception("Incomplete road network of "+area);
    }

    private void CheckDistrictNetwork()
    {
        CheckDistrictSize("sha-tin-district",2999,296);
        if(!_estateRoofs.TryGetValue(305948,out float roof) || roof!=42)
            throw new Exception("The Wai must retain its upper podium roof at 42 m");
        if(DistrictMapCoast().Sum(line=>line.Length-1)!=DistrictShoreEdges)
            throw new Exception("The GPS shoreline must follow every surveyed bank and omit the clipping edges");
        // The district meets the Lion Rock and Sun Tin Wai roads, and the Kowloon roads kept from before.
        CheckDistrictBores();
        CheckDistrictRoads("sha-tin-district",
            new[]{(Ends(_shaTinRoads.Select(road=>road.Points)),41),
                (Ends(HarbourRoads.Take(RetainedHarbourRoadCount).Select(road=>road.Points)),8)},320419);
        CheckDirectionSigns();
        CheckSignedCabPostings(new (string,float,int)[]{
            ("TD_57218",42,30),("TD_61929",72,50),("TD_61558",67,50),("TD_62486",47,50),("TD_61640",120,50),
            ("TD_112207",155,70),("TD_62502",220,80),("TD_61108",290,100),
            ("TD_103280",2000,70),("TD_56782",1300,70),("TD_112021",1000,80),("TD_125034",500,70)},true);
        GD.Print("ANTILA_DISTRICT_NETWORK_OK: retained joins, support, grade, street names and 30/50/70/80/100 km/h postings");
    }

    // Each of these places has this water, with nothing between its surface and its bed.
    private void CheckWaterAt(string name,params Vector2[] spots)
    {
        var water=GetNode<MeshInstance3D>(name).Mesh.GetFaces();
        float level=_shaTinWater.Single(body=>body.Name==name).Surface;
        foreach(var at in spots)
        {
            using var ray=PhysicsRayQueryParameters3D.Create(new(at.X,level+2,at.Y),new(at.X,level-ShaTinWaterDepth-1,at.Y),1);
            using var hit=GetWorld3D().DirectSpaceState.IntersectRay(ray);
            if(!ShaTinWaterCovers(water,at) || hit.Count==0 || (hit["collider"].AsGodotObject() as Node)?.Name!=name+"Bed")
                throw new Exception($"Missing {name} water or bed at {at}");
        }
    }

    private void CheckSaiKung()
    {
        CheckDistrictSize("sai-kung",2130,89);
        // The shared lattice must carry Tate's Cairn east without a cut or a wall.
        if(ShaTinGroundHeight(new(5792,-6976))<250 ||
            new[]{6048f,6400,7168}.Any(x=>Mathf.Abs(ShaTinGroundHeight(new(x,-7200))-ShaTinGroundHeight(new(x,-7168)))>30))
            throw new Exception("Cliff in the ground east of Tate's Cairn");
        // The district's ground runs on over the former northern and eastern edges of the drawn terrain.
        CheckFormerEdge(new(0,32),new(10750,-7168),new(14500,-7168),new(18000,-7168));
        CheckFormerEdge(new(32,0),new(12288,-12500),new(12288,-8500),new(12288,-500));
        var space=GetWorld3D().DirectSpaceState;
        using(var survey=new RoadSurvey(this))
        {
            CheckDistrictRoads("sai-kung",
                new[]{(Ends(HarbourRoads.Take(RetainedHarbourRoadCount).Select(road=>road.Points)),6),
                    (DistrictEnds("sha-tin-district"),4)},257975);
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
            // Both grade rays must find the paving where Sai Sha Road crosses from Sha Tin District.
            foreach(var (id,first) in new[]{("TD_60464",true),("TD_297216",false)})
            {
                var end=HarbourRoads[_harbourRoadIndex[id]].Points;
                var join=first?end[0]:end[^1];
                var arms=_districtSpeeds.Keys.Select(key=>HarbourRoads[_harbourRoadIndex[key]].Points)
                    .Where(p=>p[0].DistanceTo(join)<.02f || p[^1].DistanceTo(join)<.02f).ToArray();
                if(arms.Length<2)throw new Exception($"Sai Sha Road ends at {join}");
                foreach(var p in arms)
                {
                    var at=join.Lerp(p[0].DistanceTo(join)<.02f?p[1]:p[^2],.5f);
                    using var ray=PhysicsRayQueryParameters3D.Create(at+Vector3.Up*.2f,at-Vector3.Up*.2f,BusController.GradeSurface);
                    using var hit=space.IntersectRay(ray);
                    if(hit.Count==0 || Mathf.Abs(hit["position"].AsVector3().Y-at.Y)>.08f)
                        throw new Exception($"Missing axle support on the Sai Sha Road join at {at}");
                }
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
        // North of z=-736 the open slip road 278085 runs beside the bores, 6 m down, and the ground is cut for it.
        foreach(float x in new[]{8572,8582,8596,8606})
        foreach(float z in new[]{-734,-720,-672})CheckPark(x,z);
        // Terrain should meet the portal walls on both sides of each bore.
        foreach(string id in new[]{"TD_278084","TD_278107","TD_278109"})
        {
            var road=HarbourRoads[_harbourRoadIndex[id]];
            foreach(var p in road.Points.Where(p=>p.Z is >-845 and <-835 or >-612 and <-604))
            {
                CheckPark(p.X-road.Width/2-.5f,p.Z,slope:true);
                CheckPark(p.X+road.Width/2+.5f,p.Z,slope:true);
            }
        }
        // Junk Bay, Port Shelter off Sai Kung Town, and High Island Reservoir behind its dams.
        CheckWaterAt("TidalWater",new(9300,195),new(9080,455),new(9420,35),new(11000,-9600),new(11500,-9300));
        CheckWaterAt("Reservoir1101480801",new(17500,-9300),new(18000,-9000),new(19000,-8500));
        // 80 km/h is the highest posting in the district. -TD_ rows read a two-way road against its stored direction.
        CheckSignedCabPostings(new (string,float,int)[]{
            ("TD_100649",64,50),("TD_100300",45,50),("TD_101759",40,70),
            ("TD_278115",320,80),("TD_278115",1030,50),("TD_278128",475,80),
            ("TD_101300",200,70),("TD_101299",200,50),("TD_100836",200,70),("TD_101546",600,50),("-TD_101546",600,50),
            ("TD_61847",900,50),("-TD_61847",900,50),("TD_101776",400,70),("TD_101777",400,70),
            ("TD_277035",1200,80),("TD_276971",700,80),("TD_276982",600,50)},true);
        var turn=new Vector3(8485.45f,1.31f,-3066.59f);
        if(PostedRoadLimit(turn,Vector3.Back)!=50 || PostedRoadLimit(turn+Vector3.Right*8,Vector3.Back)!=null)
            throw new Exception("The Po Fung Road posting must cover the 296M turn and end at the kerb");
        if(PostedRoadLimit(new(8628.44f,.99f,-2812.35f),Vector3.Back)!=50)
            throw new Exception("The Wan Hang Road posting must cover the 296M turn");
        if(PostedRoadLimit(new(9224.073f,.35f,-1861.132f),Vector3.Forward)!=50)
            throw new Exception("The Tong Ming Street turn precedes the change to 70 on Po Hong Road");
        Hud.CheckExpandedMapFooter();
        GD.Print("ANTILA_SAI_KUNG_NETWORK_OK: Kowloon and Sha Tin joins, ramp pitch, former edges, sea and reservoir, road support, street names and 50/70/80 km/h postings");
    }

    private void CheckTaiPo()
    {
        CheckDistrictSize("tai-po",1711,73);
        // The hills run on over the former northern and western edges of the drawn terrain.
        CheckFormerEdge(new(0,32),new(2496,-17664),new(5696,-17664),new(13696,-17664),new(20096,-17664));
        CheckFormerEdge(new(32,0),new(-3904,-17152),new(-3904,-14080));
        // The Lam Tsuen River through the new town, and the Tai Po River that joins it.
        CheckWaterAt("TidalWater",new(-960,-17223),new(-720,-17302),new(-360,-17323),new(120,-17309),new(360,-17210),
            new(12,-17040),new(14,-16860),new(-9,-16620));
        CheckDistrictRoads("tai-po",new[]{(DistrictEnds("sha-tin-district"),14),(DistrictEnds("sai-kung"),26)},186835);
        CheckSignedCabPostings(new (string,float,int)[]{
            ("TD_58490",500,100),("TD_59714",400,100),("TD_58919",300,70),("TD_58780",200,70),
            ("TD_62641",700,50),("-TD_62641",700,50),("TD_62981",1300,50),("TD_62046",1700,50),("TD_58477",600,50),
            ("TD_263012",150,80),("TD_296240",200,80)},true);
        Hud.CheckExpandedMapFooter();
        GD.Print("ANTILA_TAI_PO_NETWORK_OK: Sha Tin and Sai Kung joins, former edges, both rivers, road support, street names and 50/70/80/100 km/h postings");
    }

    private void CheckHongKongIsland()
    {
        CheckDistrictSize("hong-kong-island",6028,734);
        using(var survey=new RoadSurvey(this))
        {
            CheckDistrictRoads("hong-kong-island",
                new[]{(Ends(HarbourRoads.Take(RetainedHarbourRoadCount).Select(road=>road.Points)),312),
                    (DistrictEnds("sai-kung"),2)},576908,false,
                // Inner wheel paths at Kam Hong Street, Robinson Road, the Kennedy Road ramp and Glenealy.
                new Vector3(3037.341f,2.08f,449.733f),new Vector3(-1807.624f,23.14f,2129.184f),
                new Vector3(-1509.6815f,5.36f,2061.5269f),new Vector3(-1509.242f,5.385f,2060.836f),
                new Vector3(-1840.763f,16.04f,1798.1893f),
                // The double-decker can bridge the hollow beside the Upper Albert Road slip road.
                new Vector3(-1534.63f,3.4375f,1924.63f),
                // Outer tyre on the return to Stubbs Road, with room for a small steering correction.
                new Vector3(851.8f,104.3f,3193.4f),new Vector3(851.8f,104.3f,3193.8f),
                // Left tyres at the Watson Road entrance, the loop and its exit under the Eastern Corridor.
                new Vector3(1854.608f,.89f,828.306f),new Vector3(1806.571f,.07f,780.241f),
                new Vector3(1811.369f,.063f,778.763f));
            float Height(string road,Vector3 point)
            {
                using var ray=PhysicsRayQueryParameters3D.Create(point+Vector3.Up*.5f,point-Vector3.Up*.5f,BusController.GradeSurface);
                using var hit=GetWorld3D().DirectSpaceState.IntersectRay(ray);
                if(hit.Count==0)throw new Exception($"Missing paving at {road}");
                return hit["position"].AsVector3().Y;
            }
            // Probe 10 cm across each join. An abrupt step under a corner can lift the bus.
            void CheckJoin(string road,Vector3 at,float tolerance)
            {
                var offset=Vector3.Back*.05f;
                float step=Mathf.Abs(Height(road,at-offset)-Height(road,at+offset));
                if(step>tolerance)throw new Exception($"{road} steps {step:F3} m across the join");
            }
            CheckJoin("Cotton Tree Drive at Queensway",new(-1007.45f,.1f,1713.14f),.01f);
            CheckJoin("Kennedy Road lower turn",new(-1526f,4.15f,2052.72f),.02f);
            CheckJoin("Wong Chuk Hang Road split",new(-52.32f,1.75f,4952.52f),.01f);
            CheckJoin("Cotton Tree Drive access road",new(-1481.04f,3.95f,2029.10f),.01f);
            CheckJoin("Connaught Road Central inner exit",new(-1483.4f,-4.4f,1319.51f),.01f);
            CheckJoin("Connaught Road Central outer exit",new(-1483.2f,-4.4f,1319.31f),.01f);
            CheckJoin("Robinson Road access",new(-2542.35f,31.2f,1462.18f),.025f);
            CheckJoin("Sassoon Road deck",new(-4335.15f,106.25f,2755.45f),.02f);
            CheckJoin("Chi Fu Road access",new(-3660.60f,96.80f,3942.70f),.02f);
            CheckJoin("Garden Road split",new(-1782.52f,22.15f,2149.96f),.025f);
            CheckJoin("Castle Road at Robinson Road",new(-2512.03f,33.21f,1462.74f),.03f);
            CheckJoin("Robinson Road downhill fork",new(-2510.61f,28.36f,1496.95f),.03f);
            CheckJoin("Admiralty fork",new(-535f,5.1f,1868.917f),.01f);
            CheckJoin("Conduit Road driveway",new(-2871.3f,86.12f,1468.4f),.03f);
            CheckJoin("Upper Albert Road slip road",new(-1536.22f,3.18f,1924.35f),.05f);
            CheckJoin("Kennedy Road at Cotton Tree Drive",new(-1494.84f,4.95f,2059.27f),.02f);
            // A gradual dip can also lift a wheel while the bus straddles the slope change.
            var fork=new Vector3(-535.23f,5.1f,1871.46f);
            float Deck(float dz)=>Height("Admiralty fork",fork+Vector3.Back*dz);
            float dip=(Deck(-4)+Deck(4))*.5f-Deck(0);
            if(dip>.10f)throw new Exception($"Admiralty fork dips {dip:F3} m over 8 m");

            // The inside of the turn off Fook Yum Road folded back over its preceding segment.
            var bend=_districtStrips.Single(strip=>strip.Id=="TD_111653");
            var street=HarbourRoads[bend.Index].Points;
            var tip=street[^1]+bend.Right[^1]*DistrictEdge(bend,street.Count-1,-1);
            if((tip-street[^2]).Dot(Vector3.Up.Cross(bend.Right[^2]))<-.01f)
                throw new Exception("Fook Yum Road access folds back over the preceding segment");

            // The side wall has no collision shape. Check the visible edge at a lowered
            // shoulder and a raised one, including the gap under the slip road.
            var sides=_districtStrips.Where(strip=>strip.Id is "TD_4846" or "TD_577");
            using var material=new StandardMaterial3D();
            var edges=BuildDistrictVerges(sides.SelectMany(DistrictPieces).ToArray(),material,material);
            try
            {
                var faces=edges.GetNode<MeshInstance3D>("Parapets").Mesh.GetFaces();
                void CheckWall(string name,float x,float z,Vector3 inside)
                {
                    var top=faces.Where(p=>Mathf.Abs(p.X-x)<.01f && Mathf.Abs(p.Z-z)<.01f).Max(p=>p.Y);
                    // RoadCollisionCell places its collision mesh 35 mm below the visible road.
                    float gap=top-(Height(name,inside)+.035f);
                    if(Mathf.Abs(gap)>.01f)throw new Exception($"{name} wall differs from the paving by {gap:F3} m");
                }
                CheckWall("Sassoon Road",-4335.131f,2755.527f,new(-4335.15f,106.25f,2755.45f));
                CheckWall("Upper Albert Road",-1535.465f,1925.702f,new(-1535.48f,3.25f,1925.706f));
            }
            finally{edges.Free();}
        }
        // Sea has no collider. A drive can pass the wheel checks with the water drawn across the road.
        var approaches=new List<Vector3>();
        foreach(string id in _districtSpeeds.Keys.Take(_districtParts["hong-kong-island"].Roads))
        {
            int index=_harbourRoadIndex[id];
            bool tunnel=_districtBores.TryGetValue(index,out var bore);
            var points=HarbourRoads[index].Points;
            for(int i=0;i<points.Count;i++)
                if(points[i].Y< -1.9f && (!tunnel || i<bore.First || i>bore.Last))
                    approaches.Add(new(points[i].X,0,points[i].Z));
        }
        CheckVisualWaterCoverage(Array.Empty<Vector3>(),approaches.ToArray());
        GD.Print($"ANTILA_ISLAND_CUTS_OK: {approaches.Count} open road samples clear of harbour water");
        // Mount Austin Road rises well above the lower road at the Peak. The ridge must close over both tunnel tubes.
        if(HarbourRoads[_harbourRoadIndex["TD_2904"]].Points.Max(p=>p.Y)<400 || ShaTinGroundHeight(new(808,3650))<145)
            throw new Exception("Missing Peak or gap in the ridge over Aberdeen Tunnel");
        foreach(int number in new[]{1082,5534,101734,101735,106784,106785})
        {
            int index=_harbourRoadIndex[$"TD_{number}"];
            if(!_districtBores.TryGetValue(index,out var bore) || bore.Last-bore.First<(number<100000?465:450))
                throw new Exception($"Incomplete tunnel lining on TD_{number}");
        }
        CheckSignedCabPostings(new (string,float,int)[]{
            ("TD_4317",120,30),("TD_4919",70,50),("TD_5095",350,70),("TD_1082",840,70),("TD_5534",900,70),
            ("TD_4875",85,50),("-TD_4357",950,50),("TD_2206",510,50),
            // Both bores, the Wan Chai exit and the speed change at the Island Eastern Corridor.
            ("TD_261654",700,80),("TD_261722",940,80),("TD_261748",40,80),("TD_261748",270,50),
            // Each 50 km/h ramp approaches the left lane of the 80 km/h bypass at a shallow angle.
            ("TD_261751",415,80),("TD_261718",326,50),("TD_261716",1859,80),("TD_280703",357,50),
            // Either side of the Island Eastern Corridor speed change and three local forks.
            ("TD_2142",84,70),("TD_2142",92,50),("TD_260869",20,50),("TD_285543",12,50),("TD_297282",10,50),
            ("TD_261658",30,80),("TD_261658",150,70),("TD_4930",300,50),("TD_5232",60,50),
            ("TD_101734",900,70),("TD_101735",900,70),("TD_106784",900,80),("TD_106785",900,80),
            ("TD_111649",100,70),("TD_5288",120,50),
            // Check the narrow streets, both directions on Stone Nullah Lane and the deck above the tunnel.
            ("TD_3078",54,50),("TD_448",42,50),("-TD_448",42,50),("TD_5661",33,50),
            ("TD_4240",37,50),("TD_3067",21,50),("TD_278005",22,50),("TD_5012",30,50)},true);
        // In the right lane the neighbouring carriageway can post a different limit.
        CheckSignedCabPostings(new (string,float,int)[]{("TD_4982",30,70),("TD_5047",209,50)},
            checkStreetNames:true,rightLane:true);
        Hud.CheckExpandedMapFooter();
        GD.Print("ANTILA_HONG_KONG_ISLAND_NETWORK_OK: retained joins, road support, Peak, Aberdeen Tunnel, Central-Wan Chai Bypass, side streets and 30/50/70/80 km/h postings");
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
        var strips=_districtStrips.ToDictionary(strip=>strip.Index);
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
            strips.TryGetValue(index,out var strip);
            var p=road.Points;
            string id=_harbourRoadIndex.First(row=>row.Value==index).Key;
            for(int i=0;i+1<p.Count;i++)
            {
                var a=p[i];var b=p[i+1];var middle=(a+b)/2;
                bool covered=bore && lining.Lines(i);
                bool sunk=_districtVerges.ContainsKey(index) && Mathf.Min(a.Y,b.Y)<-.035f && !DistrictGroundAt(new(middle.X,middle.Z));
                if(bore)
                {
                    var (name,at)=Hit(middle+Vector3.Up*.35f,middle+Vector3.Up*8);
                    bool own=name=="ShaTinCeiling_"+id+"/Solid" || name.StartsWith("ShaTinCeiling_"+id+"_",StringComparison.Ordinal);
                    // Where linings fork, the ceiling of the other one at the same height roofs this road too.
                    bool roofed=(name.StartsWith("ShaTinCeiling_",StringComparison.Ordinal) || name.StartsWith("Ceiling_",StringComparison.Ordinal)) &&
                        Mathf.Abs(at.Y-middle.Y-ShaTinTunnelHeight)<=.05f;
                    var sideways=(b-a).Cross(Vector3.Up).Normalized();
                    // Twin tubes of the flat city overlap at their mouths, where one lining starts before the other's.
                    bool twin=index>=_kowloonDistrictRoadStart && !covered && roofed && !own;
                    if(!twin && (InsideShaTinTunnel(middle+Vector3.Up*2)!=covered || (covered?!roofed && !RoofCrosses(a,b,sideways,sideways,index):own)))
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
                        // The shoulders of a viaduct end at the portal, or their paving would stick out of the lining.
                        if(strip!=null && DistrictEdge(strip,end,sign,false)*sign>road.Width/2+.01f)
                            Fail($"{id} {end}: the paving at {lane} is wider than the lining");
                        // Twin tubes of the flat city meet at their mouths, where one lining covers the other's outer lane.
                        if(InsideShaTinTunnel(lane)!=(joint || OtherLining(p[end])) && (joint || index<_kowloonDistrictRoadStart || !InsideShaTinTunnel(lane)))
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
                // Beside a lining, a road can be narrower than its table says.
                float reach=(strip!=null?Enumerable.Range(i,2).Min(point=>Mathf.Min(strip.Edges[point].X,strip.Edges[point].Y)):road.Width/2)-.3f;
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
        foreach(var (line,top) in _districtWalls)
            for(int i=1;i<line.Length;i++)
            {
                var a=line[i-1];var b=line[i];var middle=(a+b)/2;
                var side=new Vector3(b.X-a.X,0,b.Z-a.Z).Cross(Vector3.Up).Normalized()*.6f;
                foreach(float y in new[]{middle.Y+.15f,top-.15f})
                {
                    var from=new Vector3(middle.X,y,middle.Z);
                    var (name,at)=Hit(from+side,from-side);
                    // The edge of a sunk road, the shore wall or the corner of a street over the cut can stand just beside a retaining wall.
                    if(name.StartsWith("DistrictStructure_",StringComparison.Ordinal) || name.StartsWith("KowloonSeawall/",StringComparison.Ordinal) ||
                       name.StartsWith("DistrictLid_",StringComparison.Ordinal))
                        (name,at)=Hit(at-side.Normalized()*.01f,from-side);
                    // An older underpass wall may stand in front of a new one.
                    if(!name.StartsWith("DistrictWall_",StringComparison.Ordinal) && !name.StartsWith("TrenchWall",StringComparison.Ordinal))
                        Fail($"retaining wall missing at {from}, found {name} at {at}");
                    walls++;
                }
            }
        PrepareWorldAt(Bus.Position);
        if(bad>0)throw new Exception($"Found {bad} faults in the district tunnels and cuts");
        GD.Print($"ANTILA_DISTRICT_BORES_OK: {_districtBores.Count} tunnel roads, {lined} lined spans, {beside} open spans beside a lining, {lanes} outer lanes at bends and portals, {clear} rays through bores and cuts, {walls} along retaining walls");
    }

    private void CheckDistrictRoads(string area,(Vector3[] Ends,int Joins)[] retained,float expectedLength,bool flatCity=false,params Vector3[] corners)
    {
        var crossings=_districtCrossings.Take(_districtParts[area].Crossings).ToArray();
        using var survey=new RoadSurvey(this);
        CheckDistrictEdges(area,flatCity);
        var space=GetWorld3D().DirectSpaceState;
        var sections=_districtSpeeds.Keys.Take(_districtParts[area].Roads).ToArray();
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
        // On the older city's streets only those of Tsuen Wan do, as in `SeatOnStreet`.
        int through=_harbourRoadIndex[sections[0]]<_tsuenWanRoadStart?_shaTinSurfaceSpans.Count:_throughSpans.Length;
        bool OnRetained(Vector2 at,float y)=>joins.Any(join=>at.DistanceTo(new(join.X,join.Z))<6.6f) &&
            _throughCells.TryGetValue(ShaTinTerrainBin(at),out var near) && near.Any(k=>
            {
                var (from,to,width)=_throughSpans[k];
                var (height,distance)=OnSpan(from,to,at);
                return k<through && distance<width/2+1 && Mathf.Abs(y-height)<=.16f;
            });
        var bounds=NavigationBounds;
        int floors=0,bad=0,obstacles=0,walls=0,gaps=0;
        double length=0;
        using var ray=new PhysicsRayQueryParameters3D {CollisionMask=1};
        var strips=_districtStrips.ToDictionary(strip=>strip.Id);
        // From Kowloon on, roads cut passages through older buildings. Those only collide near where they are wanted, so
        // bring them in along the way.
        bool passages=_harbourRoadIndex[sections[0]]>=_kowloonDistrictRoadStart;
        var loaded=new Vector3(float.PositiveInfinity,0,0);
        (int,int) Block(string id)
        {
            var start=HarbourRoads[_harbourRoadIndex[id]].Points[0];
            return (Mathf.FloorToInt(start.X/400),Mathf.FloorToInt(start.Z/400));
        }
        if(passages)sections=sections.OrderBy(Block).ToArray();
        // The paving must lie between the height at the probe and `also`, which differ only at sharp corners.
        bool Paves(Vector3 at,float also,out Node? body,out float y)
        {
            float low=Mathf.Min(at.Y,also),high=Mathf.Max(at.Y,also);
            ray.From=new(at.X,high+.35f,at.Z);ray.To=new(at.X,low-.35f,at.Z);
            var hit=space.IntersectRay(ray);
            // A road level with the flat city's ground shares its height, and either can answer first. One that is
            // on its way into a cut lies up to 3.5 cm below the ground there, and the bus rides on the ground.
            if(hit.Count>0 && hit["collider"].AsGodotObject() is CollisionObject3D ground &&
                (ground.CollisionLayer&BusController.GroundSurface)!=0 &&
                hit["position"].AsVector3().Y-at.Y is var lift && lift>-.005f &&
                lift<(flatCity || !DistrictGroundAt(new(at.X,at.Z))?.04f:.005f))
            {
                hit.Dispose();
                ray.Exclude=new Godot.Collections.Array<Rid>{ground.GetRid()};
                hit=space.IntersectRay(ray);
                ray.Exclude=new();
            }
            using var found=hit;
            body=hit.Count==0?null:hit["collider"].AsGodotObject() as Node;
            y=hit.Count==0?-999:hit["position"].AsVector3().Y;
            // Roads that a flat city squeezes together overlap with steps, which the bus rides over.
            return body!=null && body.GetParent()!=_kowloonAreaGround && (y>=low-.16f && y<=high+(flatCity?.36f:.16f) || OnRetained(new(at.X,at.Z),y)) &&
                (body is StaticBody3D solid && (solid.CollisionLayer&BusController.GradeSurface)!=0 || IsShaTinRoadFloor(body.GetParent()?.Name.ToString()));
        }
        foreach(string id in sections)
        {
            var road=HarbourRoads[_harbourRoadIndex[id]];
            var p=road.Points;
            float grade=road.Width<=HillLaneWidth+.01f?HillLaneMaximumGrade:ShaTinMaximumGrade;
            if(p.Any(at=>!bounds.HasPoint(new(at.X,at.Z))))throw new Exception($"Road {id} falls outside the map");
            // Probe every lane at both sides of a bus and in between, from the line along one edge to that along the other.
            // Lane centres alone miss narrowing on tight corners.
            var right=strips[id].Right;var edges=strips[id].Edges;
            int across=Mathf.CeilToInt((road.Width-.7f)/(BusEnvelopeWidth/2));
            Vector3 Lane(int k,int n)=>p[k]+right[k]*Mathf.Lerp(.35f-edges[k].X,edges[k].Y-.35f,(float)n/across);
            for(int i=1;i<p.Count;i++)
            {
                var delta=p[i]-p[i-1];float run=new Vector2(delta.X,delta.Z).Length();
                if(run<.01f || Mathf.Abs(delta.Y)>run*grade+.001f)
                    throw new Exception($"Invalid profile {id}, span {i} {delta}");
                length+=run;
                if(passages && loaded.DistanceTo(p[i])>300)EnsureBuildingsAt(loaded=p[i]);
                Vector3 Middle(int n)=>(Lane(i-1,n)+Lane(i,n))/2;
                for(int n=0;n<=across;n++)
                {
                    var at=Middle(n);
                    // Inside a sharp corner the paving fans out from the corner, between the profile of this span
                    // and that of the neighbouring one that passes nearer the probe.
                    float Nearer()=>Enumerable.Range(Math.Max(1,i-2),Math.Min(p.Count-1,i+2)-Math.Max(1,i-2)+1)
                        .Select(k=>OnSpan(p[k-1],p[k],new(at.X,at.Z))).MinBy(near=>near.Distance).Height;
                    // A ray can slip through the hairline between two triangles. Probe 1 cm further on.
                    if(!Paves(at,at.Y,out var body,out float y) && !Paves(at+delta.Normalized()*.01f,at.Y,out body,out y) &&
                        !Paves(at,Nearer(),out body,out y) && bad++<120)
                        GD.Print($"ANTILA_DISTRICT_MISSING_FLOOR: {id} {i} lane line {n}/{across} {at} {body?.GetPath()} y={y}");
                    ray.From=at+Vector3.Up*.35f;ray.To=at+Vector3.Up*4.6f;
                    using var overhead=space.IntersectRay(ray);
                    // The retained Tai Po Road bridge leaves the street under it 4.53 m, and a street kept whole over a
                    // shallow underpass as little as 4.4 m, both over the 4.2 m bus.
                    bool Passable(Node over,float room)=>over.Name=="DeckSoffit_TD_107198" && room>4.5f ||
                        over.Name.ToString().StartsWith("DistrictLid_",StringComparison.Ordinal) && room>4.4f;
                    if(overhead.Count>0 && !(flatCity && Passable((overhead["collider"].AsGodotObject() as Node)!.GetParent(),
                        overhead["position"].AsVector3().Y-at.Y)) && obstacles++<80)
                        GD.Print($"ANTILA_DISTRICT_OBSTRUCTION: {id} {i} lane line {n}/{across} {at} {(overhead["collider"].AsGodotObject() as Node)?.GetPath()} y={overhead["position"].AsVector3().Y}");
                    floors++;
                }
                // In an open cut the ground is missing up to the retaining wall, so something must close the gap beside the paving.
                if(strips[id].Spans[i-1]==DistrictSpan.Sunk)foreach(int side in new[]{-1,1})
                {
                    float edge=side<0?Mathf.Min(edges[i-1].X,edges[i].X):Mathf.Min(edges[i-1].Y,edges[i].Y);
                    for(float x=edge+.1f;x<road.Width/2;x+=.3f)
                    {
                        var at=(p[i-1]+p[i]+(right[i-1]+right[i])*side*x)/2;
                        ray.From=at+Vector3.Up*.5f;ray.To=at+Vector3.Down*.7f;
                        using var floor=space.IntersectRay(ray);
                        if(floor.Count==0 && gaps++<40)GD.Print($"ANTILA_DISTRICT_GAP: {id} {i} nothing under {at}, {x:0.0} m from the line");
                    }
                }
                // Nothing may stand between the edge lines: look along all of these, and once from one side to the other.
                // In Kowloon the boundary walls and ramps of the older roads still do.
                if(area==KowloonDistricts)continue;
                foreach(var (from,to) in Enumerable.Range(0,across+1).Select(n=>(Lane(i-1,n),Lane(i,n))).Append((Middle(0),Middle(across))))
                {
                    ray.From=from+Vector3.Up*.5f;ray.To=to+Vector3.Up*.5f;
                    using var ahead=space.IntersectRay(ray);
                    if(ahead.Count>0 && walls++<80)
                        GD.Print($"ANTILA_DISTRICT_WALL: {id} {i} {ahead["position"].AsVector3()} {(ahead["collider"].AsGodotObject() as Node)?.GetPath()}");
                }
            }
        }
        // These corners fall between the regular cross-sections, outside both lane centres.
        foreach(var at in corners)
            if(!Paves(at,at.Y,out _,out _))throw new Exception($"Unpaved junction at {at}");
        if(Math.Abs(length-expectedLength)>1)throw new Exception($"Unexpected district coverage, {length} m");
        GD.Print($"ANTILA_DISTRICT_PAVEMENT: {floors} lane and body samples, {bad} failures, {obstacles} obstructions, {walls} walls in a lane, {gaps} gaps beside a cut road, {length:0} modelled metres, {joins.Count} retained joins");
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
            // Kai Cheung Road crosses Kai Fuk Road as a slab with nothing under it, where a third road runs close below.
            bool openSlab=flatCity && crossing.DistanceTo(new(3073.6f,-3199.2f))<1;
            float clearance=hit.Count>0?hit["position"].AsVector3().Y-bottom.Y:openSlab?top.Y-bottom.Y:0;
            if(clearance<4.6f)
                throw new Exception($"Insufficient clearance at {crossing} on {HarbourRoads[lower].Name}, got {clearance:0.00} m");
            minimum=Mathf.Min(minimum,clearance);
        }
        GD.Print($"ANTILA_DISTRICT_DECKS_OK: {crossings.Length} crossings, minimum {minimum:0.00} m measured headroom");
        if(passages)PrepareWorldAt(Bus.Position);
        if(bad+obstacles+walls+gaps>0)throw new Exception($"Found {bad} unsupported district lanes, {obstacles} obstacles, {walls} walls in a lane and {gaps} gaps beside a cut road");
    }

    // A piece of a road with three or four corners, clockwise from the start on the left, and its left, end, right and start side.
    private sealed record PavingPiece(Plan[] Ring,Sides X,Sides Y,Sides Offset,float Level,bool LeftWall,bool RightWall);

    // How far a point lies outside the paving of every road near its level, kerb flares included, and whether a wall or a
    // parapet of a district road stands at that edge. Negative inside, and no more than the reach either way.
    private Func<Plan,float,(float Outside,bool Wall)> PavingDistance()
    {
        // Rounding leaves hairlines between the pieces.
        const float bin=8,reach=1.5f,hairline=.01f;
        static (int,int) Bin(Plan at)=>((int)MathF.Floor(at.X/bin),(int)MathF.Floor(at.Y/bin));
        static IEnumerable<(int,int)> Bins(IEnumerable<Plan> points,float margin)
        {
            var (left,top)=Bin(points.Aggregate(Plan.Min)-new Plan(margin));var (right,bottom)=Bin(points.Aggregate(Plan.Max)+new Plan(margin));
            for(int i=left;i<=right;i++)for(int j=top;j<=bottom;j++)yield return (i,j);
        }
        var pieces=new List<PavingPiece>();
        void Add(float level,bool left,bool right,params Vector3[] corners)
        {
            var ring=corners.Select(corner=>new Plan(corner.X,corner.Z)).ToArray();
            Sides x=default,y=default,offset=default;
            for(int k=0;k<4;k++)
            {
                var side=ring[(k+1)%4]-ring[k];var outward=new Plan(side.Y,-side.X);
                // A piece with three corners has no fourth side.
                if(outward.Length()<.001f){offset[k]=1e6f;continue;}
                outward=Plan.Normalize(outward);
                (x[k],y[k],offset[k])=(outward.X,outward.Y,Plan.Dot(outward,ring[k]));
            }
            pieces.Add(new(ring,x,y,offset,level,left,right));
        }
        var strips=_districtStrips.ToDictionary(strip=>strip.Index);
        for(int index=0;index<HarbourRoads.Count;index++)
        {
            var road=HarbourRoads[index];var points=road.Points;int last=points.Count-1;
            strips.TryGetValue(index,out var strip);
            Vector3 Across(int span)=>(points[span]-points[span-1]).Cross(Vector3.Up).Normalized();
            // The older streets are painted with round corners, the district roads have mitred ones.
            Vector3 Edge(int k,int side,bool flare=true)=>points[k]+(strip!=null?strip.Right[k]*DistrictEdge(strip,k,side,flare):
                (Across(Math.Max(k,1))+Across(Math.Min(k+1,last))).Normalized()*(road.Width/2*side));
            for(int i=1;i<=last;i++)
            {
                var along=points[i]-points[i-1];
                if(along.Length()<.001f)continue;
                bool Wall(int bit)=>strip!=null && ((_districtVerges[index][i-1]&bit*4)!=0 ||
                    (strip.Spans[i-1]!=DistrictSpan.Deck?strip.Spans[i-1]!=DistrictSpan.Street:!road.Elevated || (_districtVerges[index][i-1]&bit)!=0));
                float level=(points[i-1].Y+points[i].Y)/2;
                bool Turns(Vector3 p,Vector3 q,Vector3 r)=>(r-p).Cross(q-p).Y>0;
                // As in the game, a half that the inner edge of a tight bend turns over is left out.
                void Band(Vector3 a,Vector3 b,Vector3 c,Vector3 d,bool left,bool right)
                {
                    bool first=Turns(a,b,d),second=Turns(d,b,c);
                    if(first && second && Turns(a,b,c) && Turns(a,c,d)){Add(level,left,right,a,b,c,d);return;}
                    // A band that starts or ends at a point is one triangle with both of its sides.
                    if(first)Add(level,left,right && b==c,a,b,b==c?c:d,d);
                    if(second)Add(level,left && a==d,right,a==d?a:b,b,c,d);
                }
                // The game lays the road and its corner flares apart, so each of them folds by itself.
                Vector3 a=Edge(i-1,-1),b=Edge(i,-1),c=Edge(i,1),d=Edge(i-1,1);
                Vector3 e=Edge(i-1,-1,false),f=Edge(i,-1,false),g=Edge(i,1,false),h=Edge(i-1,1,false);
                Band(e,f,g,h,Wall(1) && a==e && b==f,Wall(2) && c==g && d==h);
                Band(a,b,f,e,Wall(1),false);
                Band(h,g,c,d,false,Wall(2));
            }
            for(int end=0;end<2;end++)
            {
                if(strip?.Cap[end] is not Vector3 tip)continue;
                var node=points[end*last];int way=end==0?1:-1;
                Vector3 Corner(int side)=>node+strip.Right[end*last]*(side<0?-strip.Edges[end*last].X:strip.Edges[end*last].Y);
                Add(node.Y,false,false,Corner(-way),Corner(way),tip,tip);
                if(strip.Wedge[end] is not Vector3 far)continue;
                var corner=Edge(end*last,way);
                // Where one road simply goes on in another, the three lie in line and nothing is left to pave.
                if(Mathf.Abs((corner-node).Cross(far-node).Y)>.01f)Add(node.Y,false,false,corner,far,node,node);
            }
        }
        var paved=new Dictionary<(int,int),List<PavingPiece>>();
        var edges=new Dictionary<(int,int),List<(Plan From,Plan To,float Level,bool Wall)>>();
        foreach(var piece in pieces)foreach(var cell in Bins(piece.Ring,hairline*2))
        {
            if(!paved.TryGetValue(cell,out var list))paved[cell]=list=new();
            list.Add(piece);
        }
        // A side is an edge of the paving where no other piece goes on beyond it. A wall also stands between two roads that
        // touch, but not where another road runs across it.
        var covered=new List<(float Start,float End)>();
        foreach(var piece in pieces)for(int k=0;k<4;k++)
        {
            var outward=new Plan(piece.X[k],piece.Y[k]);
            if(outward==Plan.Zero)continue;
            bool wall=k==0?piece.LeftWall:k==2 && piece.RightWall;
            Plan from=piece.Ring[k],side=piece.Ring[(k+1)%4]-from,probe=from+outward*(wall?-2:2)*hairline;
            covered.Clear();
            foreach(var cell in Bins(new[]{from,from+side},0))
            {
                if(!paved.TryGetValue(cell,out var near))continue;
                foreach(var other in near)
                {
                    if(other==piece || MathF.Abs(other.Level-piece.Level)>1.5f)continue;
                    var beyond=other.X*probe.X+other.Y*probe.Y-other.Offset;var along=other.X*side.X+other.Y*side.Y;
                    float start=0,end=1;
                    for(int m=0;m<4;m++)
                        if(MathF.Abs(along[m])<1e-6f)end=beyond[m]>0?-1:end;
                        else if(along[m]>0)end=MathF.Min(end,-beyond[m]/along[m]);
                        else start=MathF.Max(start,-beyond[m]/along[m]);
                    if(start<end)covered.Add((start,end));
                }
            }
            covered.Sort();
            covered.Add((1,1));
            float open=0;
            foreach(var (start,end) in covered)
            {
                if((start-open)*side.Length()>hairline*5)
                {
                    var edge=(From:from+side*open,To:from+side*start,piece.Level,wall);
                    foreach(var cell in Bins(new[]{edge.From,edge.To},reach))
                    {
                        if(!edges.TryGetValue(cell,out var list))edges[cell]=list=new();
                        list.Add(edge);
                    }
                }
                open=MathF.Max(open,end);
            }
        }
        return (at,level)=>
        {
            var best=(Distance:reach,Wall:false);
            if(edges.TryGetValue(Bin(at),out var near))foreach(var (from,to,height,wall) in near)
            {
                if(MathF.Abs(height-level)>1.5f)continue;
                var side=to-from;
                float distance=Plan.Distance(at,from+side*Math.Clamp(Plan.Dot(at-from,side)/side.LengthSquared(),0,1));
                if(distance<best.Distance)best=(distance,wall);
            }
            if(paved.TryGetValue(Bin(at),out var under))foreach(var piece in under)
            {
                var beyond=piece.X*at.X+piece.Y*at.Y-piece.Offset;
                if(MathF.Abs(piece.Level-level)<=1.5f && MathF.Max(MathF.Max(beyond.X,beyond.Y),MathF.Max(beyond.Z,beyond.W))<=hairline)
                    return (-best.Distance,best.Wall);
            }
            return best;
        };
    }

    // The test drives keep to the paving that PavingDistance knows. Where it misses a piece of the road, they swerve for nothing.
    private void CheckPavingDistance(Func<Plan,float,(float Outside,bool Wall)> paving)
    {
        int triangles=0,missing=0;var worst=(Outside:0f,At:Vector3.Zero);
        foreach(var road in FindChildren("DistrictRoad_*","MeshInstance3D",true,false).Cast<MeshInstance3D>())
        {
            var faces=road.Mesh.GetFaces();
            for(int i=0;i<faces.Length;i+=3)
            {
                triangles++;
                var middle=(faces[i]+faces[i+1]+faces[i+2])/3;
                float outside=0;Vector3 at=default;
                for(int k=0;k<4;k++)
                {
                    var point=road.Position+(k<3?middle.Lerp(faces[i+k],.8f):middle);
                    float beyond=paving(new(point.X,point.Z),point.Y).Outside;
                    if(beyond>outside)(outside,at)=(beyond,point);
                }
                if(outside<=.05f)continue;
                missing++;
                if(outside>worst.Outside)worst=(outside,at);
            }
        }
        if(triangles==0 || missing>0)throw new Exception($"The test drives' map lacks {missing} of {triangles} triangles of the district roads, by {worst.Outside:0.00} m at {worst.At}");
        // On Sai Sha Road a corner flare starts narrower than the distance that the driver keeps. The clearance there is up to
        // the kerb, so 4 cm closer to it there must be less.
        float clear=-paving(new(9223.502f,-14655.314f),9.51795f).Outside,closer=-paving(new(9223.466f,-14655.296f),9.51795f).Outside;
        if(clear<.22f || clear>.26f || closer>clear-.02f)throw new Exception($"The test drives' map has {clear:0.000} m to the kerb on Sai Sha Road, and {closer:0.000} m when 4 cm closer");
        GD.Print($"ANTILA_DISTRICT_PAVING_MAP_OK: {triangles} triangles");
    }

    [Flags] private enum DistrictDrives {ShaTin=1,TseungKwanO=2,SaiKungCountry=4,TaiPo=8,Island=16,TsuenWan=32,TuenMun=64,SaiKung=TseungKwanO|SaiKungCountry}

    private static DistrictDrives DrivesOf(int route)=>route switch
    {
        <TseungKwanOIndex=>DistrictDrives.ShaTin,
        <SaiKungTownIndex=>DistrictDrives.TseungKwanO,
        <TaiPoMarketIndex=>DistrictDrives.SaiKungCountry,
        <KennedyTownIndex=>DistrictDrives.TaiPo,
        <RouteTwiskIndex=>DistrictDrives.Island,
        <TuenMunIndex=>DistrictDrives.TsuenWan,
        _=>DistrictDrives.TuenMun
    };

    private async Task CheckDistrictDrives(DistrictDrives districts)
    {
        // Sha Tin's circuits keep to the harbour's test driver. The later districts steer with TestDriver and check every wheel.
        bool checkWheels=!districts.HasFlag(DistrictDrives.ShaTin);
        var paths=new Dictionary<string,(string[] SourceIds,float LaneSide,List<Vector3>? Guide)>();
        var filter=OS.GetCmdlineUserArgs().FirstOrDefault(arg=>arg.StartsWith("--circuit="));
        var wheels=Bus.Model.FindChildren("Wheel_*","Node3D",true,false).Cast<Node3D>().ToArray();
        if(wheels.Length!=6)throw new Exception("District launches need all six wheels");
        using var ray=new PhysicsRayQueryParameters3D {CollisionMask=1};
        for(int i=0;i<DistrictTours.Length;i++)
        {
            int route=ShaTinCentreIndex+i;
            if(!districts.HasFlag(DrivesOf(route)))continue;
            var shortcut=FreeDriveShortcuts.Single(s=>s.Drive==route);
            if(filter!=null && filter!=$"--circuit={shortcut.Key}" && filter!=$"--circuit={shortcut.Action}")continue;
            ShowScreen(AppScreen.FreeDrive);
            using var key=Pressing(shortcut.Key);
            _UnhandledInput(key);
            if(Menu || !HarbourDrive || ActiveFreeDriveGuide is not {Return.Length:>1} guide || guide.Shortcut!=KeyName(shortcut.Key))
                throw new Exception($"District shortcut {shortcut.Action} lost its circuit");
            if(guide.Outward[0].DistanceTo(guide.Return[^1])>.02f || guide.Outward[^1].DistanceTo(guide.Return[0])>.12f ||
                Bus.Position.DistanceTo(guide.Outward[0])>5)
                throw new Exception($"District guide {shortcut.Action} does not close at its starting lane");
            // The front wheels can be on the right road while the rear hangs
            // over a junction. Probe the launch before the first physics tick.
            foreach(var wheel in wheels)
            {
                var at=wheel.GlobalPosition;
                ray.From=new(at.X,Bus.Position.Y+.5f,at.Z);
                ray.To=new(at.X,Bus.Position.Y-.6f,at.Z);
                using var hit=GetWorld3D().DirectSpaceState.IntersectRay(ray);
                if(hit.Count==0 || !IsShaTinRoadFloor((hit["collider"].AsGodotObject() as Node)?.GetParent()?.Name.ToString()))
                    throw new Exception($"No road at {shortcut.Action} launch under {wheel.Name} at {at}");
            }
            Hud.CheckFreeDriveGuideMap(guide);
            var ids=_harbourRouteSources[route].Concat(_districtReturns[i]).ToArray();
            paths.Add(guide.Title,(ids,-1,null));
        }
        int circuits=paths.Count;
        if(circuits>0)GD.Print($"ANTILA_DISTRICT_LAUNCHES_OK: {circuits} closed guides, {circuits*wheels.Length} wheel positions");
        void Run(string circuit,string name,params string[] sources)
        {
            if(filter==null || filter=="--circuit="+circuit)paths.Add(name,(sources,-1,null));
        }
        if(districts.HasFlag(DistrictDrives.TsuenWan))
            foreach(var (circuit,name,roads) in TsuenWanDrives)Run(circuit,name,roads.Select(DistrictId).ToArray());
        if(districts.HasFlag(DistrictDrives.TuenMun))
            foreach(var (circuit,name,roads) in TuenMunDrives)Run(circuit,name,roads.Select(DistrictId).ToArray());
        if(districts.HasFlag(DistrictDrives.Island))
        {
            // Cross the former map edge in both directions, on the west and east and up Garden Road.
            Run("links","Connaught Road westbound","-TD_4936","TD_3089");
            Run("links","Connaught Road eastbound","TD_5483","TD_3091","-TD_783");
            Run("links","Magazine Gap to Central","TD_508","TD_2310","TD_4963","TD_5253",
                "TD_1841","TD_2889","-TD_5373");
            Run("links","Causeway Bay to Tin Hau","-ID_026356","TD_4599");
            // Enter from Johnston Road, Lung Wo Road and Tung Lo Wan Road to test the turns into single lanes.
            Run("streets","Stone Nullah Lane","-ID_00383","-ID_03510","-TD_448");
            Run("streets","Lung Tat Path","-TD_115754","TD_278985","TD_279003");
            Run("streets","Moreton Terrace","TD_69","TD_2255","TD_978","TD_3978","TD_131757","TD_4240");
            Run("streets","Lyndhurst Terrace","TD_3078","TD_1446","TD_183");
            Run("streets","Clarence Terrace","TD_5661");
            Run("turn","Hung Hing Road turnaround","-TD_1900","TD_5012","TD_1900");
            // Run through each bore, then test the diverging and merging lanes at the tunnel forks.
            Run("bypass","Central to North Point","TD_261634","TD_261633","TD_261650","TD_261654","TD_261713",
                "TD_261751","TD_261716","TD_261658","TD_261660","TD_262802","TD_5018","TD_5026","TD_4949","TD_279705","TD_4559");
            Run("bypass","North Point to Central","TD_5077","TD_4632","TD_5016","TD_261665","TD_261722",
                "TD_261719","TD_261715","TD_261657","TD_261661","TD_261642");
            Run("ramps","Central to Wan Chai","TD_261622","TD_266464","TD_261635","TD_261652","TD_263306","TD_261748");
            Run("ramps","Wan Chai to North Point","TD_261754","TD_261750","TD_261718","TD_261716","TD_261658");
            Run("ramps","North Point to Wan Chai","TD_261665","TD_261722","TD_261719","TD_261721","TD_275584","TD_279523");
            Run("ramps","Tin Hau to Central","TD_263344","TD_261655","TD_262806","TD_261670","TD_265822","TD_265823","TD_263312",
                "TD_263307","TD_263309","TD_263308","TD_261661","TD_261642");
            Run("corridor","Island Eastern Corridor eastbound","TD_125047","TD_5013","TD_5423","TD_837","TD_262801","TD_261660",
                "TD_262802","TD_5018","TD_5026","TD_4949","TD_279705","TD_4559");
            Run("corridor","Island Eastern Corridor westbound","TD_5077","TD_4632","TD_5016","TD_261663","TD_111656","TD_5420","TD_127917");
            Run("flyovers","Wong Chuk Hang westbound","TD_5348","TD_4930","TD_3712");
            Run("flyovers","Wong Chuk Hang eastbound","TD_4304","TD_163991","TD_3514");
            Run("flyovers","Wong Nai Chung Gap southbound","TD_272546","TD_6194","TD_2392");
            Run("flyovers","Wong Nai Chung Gap northbound","TD_2713","TD_3612","TD_2202");
            Run("canal","Wan Chai to Happy Valley","TD_1056","TD_63722","TD_5381","TD_5129","TD_4973","TD_4781","TD_5122");
            Run("canal","Happy Valley to Wan Chai","TD_5280","TD_5121","TD_4771","TD_1062","TD_111651","TD_111647","TD_4169","TD_4737");
            Run("canal","Canal Road to the waterfront","TD_5120","TD_3097","TD_278563","TD_4295","TD_2672",
                "TD_111652","TD_111650","TD_111646","TD_5379","TD_5131","TD_2876");
            Run("canal","Canal Road south exit","TD_5138","TD_5686","TD_5129","TD_5288","TD_5128");
            Run("canal","Canal Road north entrance","TD_5127","TD_111649","TD_111647","TD_5647","TD_1885","TD_1385","TD_3921");
            Run("interchange","To Tung Lo Wan Drive","TD_2978","TD_1055","TD_427","TD_4557");
            Run("interchange","Moreton Terrace to Tai Hang","TD_2978","TD_1055","TD_427","TD_5038","TD_5636","TD_4190");
            Run("interchange","From Tung Lo Wan Drive","TD_4616","TD_4555","TD_3135","TD_1216","TD_4190");
            Run("interchange","Wan Chai Interchange westbound","TD_2807","TD_5377","TD_5117");
            Run("interchange","Hung Hing Road Flyover","TD_5118","TD_5380","TD_5342");
            Run("interchange","Wan Chai to Hung Hing","TD_1415","TD_3910","TD_1642","TD_63804","TD_681","TD_5342");
            Run("slopes","Old Peak Road to May Road","TD_2840","-TD_75","TD_5372","TD_5157");
            Run("slopes","Chi Fu underpass","-TD_4845","-TD_256","TD_3750","TD_3378");
            Run("slopes","Robinson Road eastbound","TD_3738","TD_1152","TD_4718","TD_4378","TD_2000","TD_1752");
            Run("slopes","Robinson Road westbound","TD_3992","-TD_2000","-TD_4378","-TD_4718","TD_1762","TD_1871");
            Run("slopes","Kennedy Road to Upper Albert","TD_4990","TD_1180","TD_4722","TD_4726","TD_4906","TD_5000","TD_4657");
            Run("slopes","Upper Albert to Kennedy Road","-TD_4657","-TD_5000","-TD_4906","-TD_4726","-TD_4722","-TD_1180","-TD_4990");
            Run("access","Chung Kong Road access","TD_1233","TD_219","TD_122170","TD_1893","TD_255","TD_1258","TD_5431");
            Run("access","From Tai Hong Street","TD_6258","TD_6257");
            Run("access","Gough Hill Path access","TD_4166","TD_4475");
            Run("access","Shek O village entrance","TD_5745","TD_3455","-TD_5628");
            // Southern approaches and the ramps around Victoria Park.
            Run("praya","Aberdeen westbound via the slip roads","TD_2950","TD_6162","TD_827","TD_6164","TD_2900");
            Run("praya","Aberdeen eastbound via the slip roads","TD_1060","TD_6163","TD_64209","TD_2892","TD_6161","TD_3163");
            Run("carmel","Carmel Road exit","TD_5777","TD_4080","TD_5503");
            Run("carmel","Carmel Road entrance","TD_2186","-TD_4080","TD_284591");
            Run("victoria-park","King's Road to Victoria Park Road","TD_2501","TD_4636","TD_263342");
            Run("victoria-park","Inner ramp from Victoria Park Road","TD_485","TD_1633");
            Run("victoria-park","Outer ramp from Victoria Park Road","TD_485","TD_3362");
            Run("victoria-park","From Gloucester Road to Victoria Park Road","TD_371","TD_376");
            Run("moreton","Tai Hang Road via Moreton Terrace Flyover","TD_3909","TD_4534","TD_5025","TD_3604","-ID_02995");
            Run("moreton","Tung Lo Wan Road to the flyover","TD_69","TD_2255","TD_978","TD_3978","TD_4560","TD_5065",
                "TD_3604","-ID_02995");
            // The connected underpasses and flyovers of Central and Admiralty.
            Run("central","Connaught Road Central westbound, outer branch","-TD_4280","TD_766","-TD_1301");
            Run("central","Connaught Road Central westbound, inner branch","-TD_4280","TD_766","-TD_1063");
            Run("central","Connaught Road Central eastbound, inner branch","-TD_261761","TD_3916","-TD_2193");
            Run("central","Connaught Road Central eastbound, outer branch","-TD_164690","TD_164681","-TD_2875");
            Run("underpass","Central westbound underpass, inside lane","TD_1327","TD_5202","TD_5200","TD_1868");
            Run("underpass","Central westbound underpass, outside lane","TD_5238","TD_5254","TD_4338","TD_1817");
            Run("justice","Justice Drive to the parking loop","TD_1375","TD_1390","-TD_58","-TD_189");
            Run("admiralty","Upper approach to Admiralty","-TD_1281","TD_466","-TD_4673","TD_1597");
            Run("admiralty","Lower approach to Admiralty","TD_5730","TD_4673","TD_981","-TD_4670");
            Run("garden","Garden Road inside approach","-TD_5006","TD_374","TD_5007","-TD_5334");
            Run("garden","Garden Road outside approach","-TD_5005","TD_270805","TD_5312","-TD_2464");
            Run("garden","Garden Road north exit","-TD_5005","TD_270805","TD_5312","-TD_5781");
            Run("garden","Queensway slip to Garden Road flyover","TD_4014","TD_2412","TD_998","TD_5007","-TD_5334");
            Run("harcourt","From Gloucester Road to Harcourt, outside","TD_4214","TD_3719","TD_5278","TD_5165");
            Run("harcourt","From Gloucester Road to Harcourt, inside","TD_4214","TD_3719","TD_5364","TD_5164");
            Run("harcourt","Harcourt Road eastbound","-TD_451","TD_1048","-TD_1875");
            Run("harcourt","Harcourt Road westbound, inside ramp","-TD_5245","TD_5010","TD_3540","-TD_4060","-TD_1828");
            Run("harcourt","Harcourt Road westbound, outside ramp","-TD_5009","TD_5297","TD_3540","-TD_4060","-TD_1828");
            Run("harcourt","Arsenal Street to Gloucester Road","-TD_4081","-TD_286","TD_3706","-ID_015738","-ID_015739");
            Run("queensway","Harcourt Road to Cotton Tree Drive","TD_63802","TD_368","TD_2448","TD_5773","TD_1435","TD_5003");
            Run("queensway","Cotton Tree Drive to Queen's Road Central","TD_5360","TD_2448","TD_1187","TD_958");
            Run("queensway","Cotton Tree Drive towards Queensway","TD_63802","TD_368","TD_2448","TD_1187","TD_3100",
                "TD_1435","TD_4014","TD_2412");
            // Drive the upper and lower levels of the Kennedy Road junction separately.
            Run("cotton","Cotton Tree Drive via the outside ramp","TD_4383","TD_4381","TD_2312","TD_968","TD_177",
                "TD_1736","TD_5362","TD_5355");
            Run("cotton","Cotton Tree Drive via the inside ramp","TD_4382","TD_4381","TD_2312","TD_252","TD_5378",
                "TD_4992","TD_5362","TD_5355");
            Run("tramway","Tramway Lane below Cotton Tree Drive","TD_5617");
            Run("tramway","Left fork over Tramway Lane","TD_4383","TD_4381","TD_5396");
            Run("tramway","Upper Albert Road ramp","TD_5393","TD_5378","TD_4991","TD_64842","TD_4657");
            Run("kennedy","Kennedy Road ramp to Cotton Tree Drive","-TD_4726","-TD_4722","-TD_1180","TD_2316",
                "TD_1736","TD_5362","TD_5355");
            Run("kennedy","Cotton Tree Drive to Kennedy Road","TD_2312","TD_968","TD_2511","TD_364","TD_5432",
                "TD_4990","TD_1180","TD_4722");
            Run("kennedy-lower","Cotton Tree Drive under the Kennedy ramp","TD_2312","TD_968","TD_2511","TD_5330","TD_5374");
            Run("kennedy-lower","Lower approach from Kennedy Road","-TD_4726","-TD_4722","TD_4993","TD_5374");
            Run("upper-albert","Upper Albert Road over Albany Road","TD_4888","TD_63434","TD_4886","TD_1463","TD_520");
            Run("upper-albert","Upper Albert returning east","-TD_520","-TD_1463","-TD_4886","-TD_63434","-TD_4888");
            Run("upper-albert","Albany Road under Upper Albert Road","TD_5162","TD_5392","TD_948","TD_2322");
            Run("magazine","From Robinson Road to Magazine Gap Road","TD_3738","TD_1152","TD_4718","TD_1867",
                "TD_5261","TD_4962","TD_570","-TD_508");
            Run("magazine","Estate exit to Magazine Gap Road","TD_2178","TD_323","TD_3027","TD_570","-TD_508");
            Run("magazine","Estate exit towards Robinson Road","TD_2178","TD_4945","TD_889","TD_3228");
            // Cross the old harbour streets, then take the turn onto each adjoining deck.
            Run("marsh","Marsh Road northbound over Gloucester Road","TD_4725");
            Run("marsh","Marsh Road southbound over Gloucester Road","-TD_4725");
            Run("fleming","Fleming Road northbound","-ID_030599","-ID_030598","TD_5325","-ID_016887");
            Run("fleming","Fleming Road southbound","-ID_01133","TD_5367","ID_030598","ID_030599");
            Run("gloucester","Gloucester Road slip to Harbour Road","-ID_024647","TD_2008","-ID_01272","-ID_01880");
            Run("gloucester","Gloucester Road deck to Tonnochy Road","-ID_024647","-ID_024646","-ID_028223");
            Run("gloucester","Harbour Road past the Gloucester Road slip","-ID_016054","-ID_01272","-ID_01880");
            Run("harbour-drive","Harbour Drive to Tonnochy Road","TD_267863","TD_5181","-ID_01823","-ID_028223");
            Run("harbour-drive","Harbour Road to Tonnochy Road","-ID_013293","-ID_01823","-ID_028223");
            // The crossings continue to the opposite shore in both directions.
            Run("eastern","Quarry Bay to Lam Tin","TD_4647","TD_5066","TD_491","TD_101734","TD_261327",
                "TD_100446","TD_100525","TD_277112","TD_277106","TD_277105");
            Run("eastern","Lam Tin to Quarry Bay","TD_100439","TD_261326","TD_101735","TD_1912","TD_732","TD_5043","TD_4595");
            Run("western","Lin Cheung Road ramp","TD_106822");
            Run("western","Hoi Po Road to Yau Ma Tei","TD_106820","TD_265785");
            Run("western","West Kowloon Highway under Jordan Road","TD_105600","TD_285409");
            Run("western","Sai Ying Pun to Yau Ma Tei","TD_2932","TD_3345","TD_106784","TD_285423","TD_105994","TD_105595",
                "TD_163857","TD_106932","TD_106925","TD_107168","TD_106821","TD_265785","TD_106816","TD_106550","TD_106551",
                "TD_106815","TD_106817","TD_107165","TD_105477","-TD_106879");
            Run("western","Yau Ma Tei to Sai Ying Pun","-TD_107180","TD_106934","TD_106933","TD_106921","TD_285410","TD_261298",
                "TD_267663","TD_105596","TD_105993","TD_285414","TD_106785","TD_2485","TD_808","TD_1494","TD_1806","TD_3121");
        }
        if(districts.HasFlag(DistrictDrives.TseungKwanO))
        {
            // Exercise each covered direction that the circuits miss.
            Run("westbound","Cross Bay Link westbound","TD_278128","TD_278103","TD_278088","TD_278083",
                "TD_278084","TD_278107","TD_278087","TD_278225");
            // Drivers arriving from Kowloon take these turns between the guided loops.
            Run("links","Haven of Hope Road → Ling Hong Road","-TD_271085","TD_102044","-TD_102043","TD_100716");
            Run("links","Po Fung Road → Po Hong Road","-TD_100919","TD_100892","-TD_100917","-TD_100916",
                "TD_101868","TD_100734","TD_100735","TD_100914");
            // Both bores of the two long tunnels, with the open roads at each end.
            Run("tseung-kwan-o-tunnel","Tseung Kwan O Tunnel westbound","TD_101763","TD_101972","TD_101774","TD_101960",
                "TD_101776","TD_284612","TD_284692","TD_274644","TD_101958","TD_101361");
            Run("tseung-kwan-o-tunnel","Tseung Kwan O Tunnel eastbound","TD_101464","TD_109481","TD_274623","TD_274624",
                "TD_101959","TD_101777","TD_101961","TD_101775","TD_101973","TD_101764");
            Run("lam-tin","Lam Tin Tunnel eastbound","TD_277144","TD_277145","TD_277105","TD_277045","TD_277035",
                "TD_277034","TD_278130");
            Run("lam-tin","Lam Tin Tunnel westbound","TD_278110","TD_278111","TD_276971","TD_276982");
            // The other lanes of the two underground junctions, where a wall is left out.
            Run("forks","Lam Tin Tunnel, second branch","TD_276971","TD_276991");
            Run("forks","Tseung Lam Highway slip road","TD_278083","TD_278084","TD_278085","TD_278086");
            Run("on-yu","On Yu Road uphill","TD_284745","TD_285129","TD_285131","TD_285077","TD_285078","TD_285081");
            Run("on-yu","On Yu Road downhill","TD_101541","TD_285084","-TD_285083","TD_285082","TD_285135","TD_285136",
                "-TD_285131","-TD_285129","TD_285132");
        }
        else if(districts.HasFlag(DistrictDrives.ShaTin))
        {
            Run("bypass","Ma On Shan Bypass","TD_60599","TD_62662","TD_62328");
            // Both bores of the long tunnels, with the open roads at each end.
            Run("tates-cairn","Tate's Cairn Tunnel northbound","TD_102960","TD_103709","TD_103496","TD_103280","TD_61823",
                "TD_285290","TD_261309","TD_62146","TD_63048","TD_63051","TD_61297");
            Run("tates-cairn","Tate's Cairn Tunnel southbound","TD_261311","TD_103326","TD_103498","TD_103711");
            Run("tsing-sha","Tsing Sha Highway southbound","TD_112018","TD_164279","TD_125038","TD_164140","TD_261295",
                "TD_112022","TD_164202","TD_164204","TD_112024");
            Run("tsing-sha","Tai Wai Tunnel southbound","TD_112218","TD_112061","TD_164279");
            Run("tsing-sha","Tai Wai Tunnel northbound","TD_164278","TD_112216","TD_143010");
            Run("tsing-sha","Tsing Sha Highway northbound","TD_164203","TD_164205","TD_112021","TD_164139","TD_261292",
                "TD_261293","TD_125034","TD_112019");
            Run("shing-mun","Shing Mun Tunnels westbound","TD_56780","TD_59194","TD_56782","TD_59659","TD_56944","TD_261307",
                "TD_57636","TD_58271","TD_58648","TD_58152");
            Run("shing-mun","Shing Mun Tunnels eastbound","TD_58741","TD_59916","TD_59654");
            // The outermost of its four lanes on both sides, past every ramp.
            foreach(var (way,ids) in new[]{("northbound",new[]{"TD_62229","TD_61875","TD_61826","TD_62993"}),
                ("southbound",new[]{"TD_60489","TD_61462","TD_60458","TD_61108"})})
                foreach(var (edge,side) in new[]{("left",-1f),("right",1f)})
                    if(filter is null or "--circuit=tolo")paths.Add($"Tolo Highway {way}, {edge} lane",(ids,side,null));
            // The forks where the walls of one deck once stood in the lanes of the other.
            Run("forks","Sha Tin Station Circuit, inner loop","-TD_59912","TD_63983","TD_63981","TD_63982","TD_59912");
            Run("forks","Sha Tin Station Circuit, outer loop","-TD_59912","TD_63983","TD_56776","TD_63982","TD_59912");
            Run("forks","Chak Cheung Street → Science Park Road","TD_60904","TD_163965","TD_163984");
        }
        if(paths.Count==0)throw new Exception("Unknown district circuit "+filter);
        // A long wheelbase can cut across the inside kerb between surveyed
        // samples even when the bus body is clear. Check all axles in motion.
        var contacts=wheels.Select(w=>Bus.ToLocal(w.GlobalPosition)).Select(p=>new Vector3(p.X,0,p.Z)).ToArray();
        int ticks=0,misses=0;
        bool previousFloor=true;
        const float limit=.16f;
        float maxGap=0;
        Vector3 worst=default,shown=default;
        var paving=checkWheels?PavingDistance():null;
        if(paving!=null)CheckPavingDistance(paving);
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
                    // Loops that run into the retained city also use its painted streets. There the flat ground counts
                    // within a road's width and its kerb flares, and so does the sloping side of a ramp that starts on such
                    // a street.
                    return surface!=null && (name!.StartsWith("Road_",StringComparison.Ordinal) || name.StartsWith("DistrictRoad_",StringComparison.Ordinal) ||
                        (surface==_kowloonAreaGround || name=="HarbourGround" || name.StartsWith("DeckLeft_",StringComparison.Ordinal) ||
                            name.StartsWith("DeckRight_",StringComparison.Ordinal)) &&
                            (Paved(probe) || paving!(new(probe.X,probe.Z),probe.Y).Outside<=0));
                }
                // The middle of a tyre may pass the edge by 10 cm, because the tyre is 27 cm wide. The second probe also
                // finds the road where a ray slips through the hairline between two batches.
                if(!Support(at,out var name,out float height) &&
                    !Support(pose*(contact-new Vector3(Mathf.Sign(contact.X)*.1f,0,.01f)),out name,out height))
                {
                    misses++;
                    // One line for each place, not for each tick.
                    if(at.DistanceTo(shown)>5)GD.Print($"ANTILA_WHEEL_OFF_ROAD: {shown=at}, point {index}, tick {ticks}, found {name}");
                    continue;
                }
                float gap=Mathf.Abs(at.Y-height);
                if(!floor && gap>.03f)throw new Exception($"Airborne at {at}, point {index}, tyre gap {gap:F3} m");
                if(gap>maxGap){maxGap=gap;worst=at;}
                if(gap>limit && at.DistanceTo(shown)>5)GD.Print($"ANTILA_WHEEL_GAP: {gap:F3} m at {shown=at}, point {index}, tick {ticks}");
            }
        }
        // Start far along the odometer so the return check still catches a float accumulator, whatever ran before.
        if(checkWheels)Bus.DistanceDriven+=1_000_000;
        await CheckHarbourDrives(signedDrives:paths,checkRide:checkWheels?CheckWheels:null,driverFor:paving==null?null:
            (path,lane)=>new(path,contacts,VehicleProfile.Bus,paving,lane));
        if(misses>0 || maxGap>limit)throw new Exception($"Found {misses} unsupported wheels, maximum gap {maxGap:F3} m at {worst}");
        if(checkWheels)GD.Print($"ANTILA_DISTRICT_RIDE_OK: {ticks} physics ticks, {ticks*contacts.Length} wheel probes, maximum gap {maxGap:F3} m at {worst}");
        GD.Print($"ANTILA_DISTRICT_DRIVES_OK: complete circuits={circuits}, one-way runs={paths.Count-circuits}");
    }
}
