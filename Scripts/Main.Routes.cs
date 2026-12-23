using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

public sealed class ServiceRoute
{
    public string Number="",Name="",Chinese="",Area="",Difficulty="",Summary="";
    public Color Color;
    public float Start;
    public bool Nathan;
    public readonly RoutePath Path=new();
    public readonly List<(string Name,string Chinese,float Distance,float Lane,int Passengers)> Stops=new();
    public readonly List<Node3D> Waiting=new();
    public readonly List<(bool Pole,bool Clear)> Sites=new();
    public int TotalPassengers=>Stops.Sum(s=>s.Passengers);
    public string Heading=>Name.ToUpper().Replace(" → ","  →  ");

    // Bays draw the bus from its running lane to the kerb over the approach, then back after departure.
    public float LaneAt(float distance)
    {
        float lane=Path.BaseLane(distance);
        foreach(var stop in Stops)
        {
            float d=distance-stop.Distance;
            float weight=d< -60 || d>45?0:d< -12?Mathf.SmoothStep(-60,-12,d):d>10?1-Mathf.SmoothStep(10,45,d):1;
            lane=Mathf.Lerp(lane,stop.Lane,weight);
        }
        return lane;
    }
}

public partial class Main
{
    public readonly List<ServiceRoute> Routes=new();
    public ServiceRoute Route=null!;
    public int RouteIndex;
    public bool Menu,Briefing,Abandoned,BriefingCab;
    public readonly List<(string Name,float Time,float Offset,int Boarded,bool Missed)> StopLog=new();
    private int _tripContacts,_tripRedLights;
    private double _tripDistance;
    private float _menuOrbit;
    private static int _pendingRoute=-1;
    private readonly Dictionary<string,int> _harbourRoadIndex=new();
    private readonly List<string[]> _harbourRouteSources=new();
    public int TripContacts=>Bus.Collisions-_tripContacts;
    public int TripRedLights=>RedLightCrossings-_tripRedLights;
    public double TripDistance=>Bus.DistanceDriven-_tripDistance;
    public int StopsServed=>StopLog.Count(s=>!s.Missed);
    public int StopsMissed=>StopLog.Count(s=>s.Missed);
    private static readonly (string Action,Key Key,int Drive)[] FreeDriveShortcuts={
        ("tunnel",Key.T,0),("island",Key.I,3),("central",Key.J,4),("kowloon",Key.K,5),("west",Key.L,6),
        ("northwest",Key.N,8),("kwai_chung",Key.B,9),("tsuen_wan",Key.U,10),("west_coast",Key.O,11),
        ("east_kowloon",Key.P,12),("wong_tai_sin",Key.Y,13),("kai_tak",Key.F,KaiTakDriveIndex),("diamond_hill",Key.G,DiamondHillDriveIndex),
        ("choi_hung",Key.X,ChoiHungDriveIndex),("stonecutters",Key.Z,StonecuttersDriveIndex),
        ("diamond_hill_interchange",Key.Key4,DiamondHillInterchangeDriveIndex),("prince_edward_road_east",Key.Key5,PrinceEdwardRoadEastDriveIndex),
        ("kwun_tong",Key.Key6,KwunTongDriveIndex),("kwun_tong_town_centre",Key.Key7,KwunTongTownCentreDriveIndex),
        ("west_kowloon_infill",Key.Key8,WestKowloonInfillIndex),("tsz_wan_shan",Key.Key9,TszWanShanInfillIndex),
        ("east_kowloon_infill",Key.Key0,EastKowloonInfillIndex),("choi_wan",Key.Minus,ChoiWanInfillIndex),
        ("sha_tin",Key.Equal,ShaTinDriveIndex),("sun_tin_wai",Key.Comma,SunTinWaiIndex),
        ("sha_tin_centre",Key.F5,ShaTinCentreIndex),("fo_tan",Key.F6,FoTanIndex),
        ("university_station",Key.F7,UniversityIndex),("ma_on_shan",Key.F8,MaOnShanIndex),
        ("sha_tin_loop",Key.F9,DistrictLoopIndex),
        ("tseung_kwan_o",Key.F1,TseungKwanOIndex),("hang_hau",Key.F2,HangHauIndex),
        ("tiu_keng_leng",Key.F3,TiuKengLengIndex),("po_lam",Key.F4,PoLamIndex)};

    private static string StreetName(string name)=>string.IsNullOrWhiteSpace(name) || name is "-99" or "<Null>" or "&lt;Null&gt;"?"":name;

    private void LoadRoutes()
    {
        // Services follow each drive in its surveyed legal direction, never the archived point order.
        if(!_hasNativeWaterfrontDirections)
            throw new InvalidOperationException($"Service drive legs need the surveyed travel directions in res://Data/drive-directions.json, enabled by waterfront_native_directions in {KowloonAreaRoadPath}");
        using var doc=JsonDocument.Parse(FileAccess.GetFileAsString("res://Data/routes.json"));
        foreach(var row in doc.RootElement.GetProperty("routes").EnumerateArray())
        {
            var route=new ServiceRoute {Number=row.GetProperty("number").GetString()!,Name=row.GetProperty("name").GetString()!,
                Chinese=row.GetProperty("zh").GetString()!,Area=row.GetProperty("area").GetString()!,Difficulty=row.GetProperty("difficulty").GetString()!,
                Summary=row.GetProperty("summary").GetString()!,Color=new Color(row.GetProperty("color").GetString()!),Start=row.GetProperty("start").GetSingle()};
            foreach(var leg in row.GetProperty("legs").EnumerateArray())
            {
                if(leg.TryGetProperty("nathan",out var lane))
                {
                    route.Nathan=true;
                    for(int i=0;i<Map.Points.Count;i++)route.Path.Add(Map.Points[i],lane.GetSingle(),"NATHAN ROAD",i*5);
                    foreach(var s in Map.Stops)route.Stops.Add((s.Name,s.Chinese,s.Distance,lane.GetSingle(),s.Passengers));
                    continue;
                }
                int drive=leg.GetProperty("drive").GetInt32();
                float since=leg.TryGetProperty("from",out var from)?from.GetSingle():0;
                float until=leg.TryGetProperty("to",out var to)?to.GetSingle():float.MaxValue;
                if(since<0 || since>=until)throw new InvalidOperationException($"{route.Number} drive {drive} has an invalid cut from {since} m to {until} m");
                var points=_harbourRoutes[drive].Points;var names=new List<string>();
                foreach(var (id,member) in _harbourRouteSources[drive].Select((id,i)=>(id,i)))
                {
                    var road=HarbourRoads[_harbourRoadIndex[id.TrimStart('-')]];
                    names.AddRange(Enumerable.Repeat(StreetName(road.Name),road.Points.Count-(member==0?0:1)));
                }
                if(names.Count!=points.Count)throw new InvalidOperationException($"Drive {drive} street names do not match its points");
                float along=0,before=route.Path.Length;bool joined=route.Path.Points.Count==0;
                for(int i=0;i<points.Count && along<=until;i++)
                {
                    if(i>0)along+=points[i].DistanceTo(points[i-1]);
                    if(along<since)continue;
                    // Legs must meet: a gap would become a straight jump across the city.
                    if(!joined && route.Path.Points[^1].DistanceTo(points[i])>=.12f)throw new InvalidOperationException($"{route.Number} drive {drive} does not start where the previous leg ends");
                    joined=true;route.Path.Add(points[i],0,names[i]);
                }
                // A single point, or only the join itself, is an empty leg.
                if(route.Path.Length-before<.12f)throw new InvalidOperationException($"{route.Number} drive {drive} adds no length: its cut holds no stretch of the drive");
            }
            if(!route.Nathan){route.Path.Smooth();FitKerbLanes(route.Path);}
            // Bays sit 0.4 m nearer the kerb than the running lane unless the data names a lane.
            if(row.TryGetProperty("stops",out var stops))
                foreach(var s in stops.EnumerateArray())
                {
                    float d=s.GetProperty("distance").GetSingle();
                    route.Stops.Add((s.GetProperty("name").GetString()!,s.GetProperty("zh").GetString()!,d,
                        s.TryGetProperty("lane",out var bay)?bay.GetSingle():route.Path.BaseLane(d)-.4f,s.GetProperty("passengers").GetInt32()));
                }
            route.Path.FindTurns();
            Routes.Add(route);
        }
        Route=Routes[0];
    }

    // A segment overlaps at least nine cells. Store its geometry once, keeping the surveyed order in every cell.
    private sealed class KerbGrid
    {
        internal readonly List<(Vector2 A,Vector2 B,float Ya,float Yb,float Half,float Width,bool Tube,bool Raised)> Segments;
        internal readonly Dictionary<(int,int),List<int>> Cells=new();
        internal KerbGrid(int capacity)=>Segments=new(capacity);
    }
    private KerbGrid? _kerbGrid;

    // Same-level carriageway covering a point: its kind, or null where the ground is paving or a drop.
    private (bool Tube,bool Raised,float Width)? Carriageway(Vector3 p)
    {
        if(_kerbGrid==null)
        {
            _kerbGrid=new(HarbourRoads.Sum(r=>r.Points.Count));
            foreach(var r in HarbourRoads)
                for(int j=1;j<r.Points.Count;j++)
                {
                    var a=r.Points[j-1];var b=r.Points[j];
                    // Tube ledges stand 3.95 m out; the carriageway between them is the drivable width.
                    var segment=(new Vector2(a.X,a.Z),new Vector2(b.X,b.Z),a.Y,b.Y,r.Tunnel?3.95f:r.Width/2,r.Tunnel?7.9f:r.Width,r.Tunnel,r.Elevated);
                    int index=_kerbGrid.Segments.Count;
                    _kerbGrid.Segments.Add(segment);
                    for(int x=Mathf.FloorToInt(Mathf.Min(a.X,b.X)/32)-1;x<=Mathf.FloorToInt(Mathf.Max(a.X,b.X)/32)+1;x++)
                        for(int z=Mathf.FloorToInt(Mathf.Min(a.Z,b.Z)/32)-1;z<=Mathf.FloorToInt(Mathf.Max(a.Z,b.Z)/32)+1;z++)
                        {
                            if(!_kerbGrid.Cells.TryGetValue((x,z),out var cell))_kerbGrid.Cells[(x,z)]=cell=new();
                            cell.Add(index);
                        }
                }
        }
        var flat=new Vector2(p.X,p.Z);(bool Tube,bool Raised,float Width)? hit=null;float nearest=float.MaxValue;
        if(_kerbGrid.Cells.TryGetValue((Mathf.FloorToInt(p.X/32),Mathf.FloorToInt(p.Z/32)),out var near))
            foreach(int index in near)
            {
                var s=_kerbGrid.Segments[index];
                var closest=Geometry2D.GetClosestPointToSegment(flat,s.A,s.B);float gap=flat.DistanceTo(closest);
                float t=s.A.DistanceTo(s.B)<.01f?0:s.A.DistanceTo(closest)/s.A.DistanceTo(s.B);
                if(gap<s.Half && gap<nearest && Mathf.Abs(Mathf.Lerp(s.Ya,s.Yb,t)-p.Y)<1.5f){nearest=gap;hit=(s.Tube,s.Raised,s.Width);}
            }
        if(hit==null && Mathf.Abs(p.Y)<1.5f && Map.Bounds.Grow(30).HasPoint(flat) && !Map.ClearOfRoads(p,0))hit=(false,false,12);
        return hit;
    }

    // Harbour drives run in the kerbside lane of every same-level carriageway to their left.
    // Painted gaps under 2.5 m between twin carriageways are crossed (street lamps need 2.6 m); tube ledges and deck edges are not.
    private void FitKerbLanes(RoutePath path)
    {
        var samples=new List<(float Lane,float Floor)>();
        for(float d=0;d<=path.Length+2.5f;d+=2.5f)
        {
            var centre=Carriageway(path.At(d));bool hard=centre is {Tube:true} or {Raised:true};
            float first=float.NaN,kerb=float.NaN;int clear=0;
            for(float lateral=-.5f;lateral>-30;lateral-=.5f)
            {
                if(Carriageway(path.At(d,lateral))!=null){clear=0;continue;}
                if(float.IsNaN(first))first=lateral;
                if(++clear==6){kerb=lateral+2.5f;break;}
            }
            float edge=hard?first:kerb;
            samples.Add((float.IsNaN(edge)?float.NaN:edge+(centre is {Tube:true}?2.15f:2.4f),hard && !float.IsNaN(first)?first+1.55f:float.NegativeInfinity));
        }
        // A median rejects junction mouths; hard edges bind a bus length either side so the body is inside a tube before its portal.
        int n=samples.Count;float[] target=new float[n],lanes=new float[n];
        for(int i=0;i<n;i++)
        {
            var window=samples.Skip(Math.Max(0,i-10)).Take(21).Select(s=>s.Lane).Where(l=>!float.IsNaN(l)).OrderBy(l=>l).ToList();
            target[i]=Mathf.Max(window.Count==0?-3.6f:window[window.Count/2],samples.Skip(Math.Max(0,i-5)).Take(11).Max(s=>s.Floor));
            // Inside a left turn the lane radius is the line's radius less the offset; keep 11 m for the bus to steer round.
            float d=i*2.5f,left=Mathf.AngleDifference(path.Heading(d-12),path.Heading(d+12));
            if(left>.05f)target[i]=Mathf.Max(target[i],Mathf.Min(-1.5f,11-24/left));
        }
        // Lane changes are capped at 0.12 m per metre, always resolved toward the line: the bus never runs further out than the kerb allows.
        for(int i=0;i<n;i++)
        {
            lanes[i]=float.NegativeInfinity;
            for(int j=Math.Max(0,i-60);j<Math.Min(n,i+61);j++)lanes[i]=Mathf.Max(lanes[i],target[j]-.12f*2.5f*Math.Abs(i-j));
        }
        for(int i=0;i<path.Points.Count;i++)
        {
            float at=path.Along[i]/2.5f;int k=Math.Min((int)at,lanes.Length-2);
            path.Lanes[i]=Mathf.Lerp(lanes[k],lanes[k+1],Mathf.Clamp(at-k,0,1));
        }
    }

    private void BuildStops()
    {
        foreach(var route in Routes)
            for(int i=0;i<route.Stops.Count;i++)
            {
                var stop=route.Stops[i];var path=route.Path;float d=stop.Distance,lane=stop.Lane;
                bool shelterFits=route.Nathan || ShelterFits(path,d,lane),pole=!shelterFits;
                if(OS.GetCmdlineUserArgs().Contains("--stop-survey"))GD.Print($"ANTILA_STOP_SITE {route.Number} {stop.Name}: {path.At(d,lane)}; shelter={shelterFits}; pole={PoleFits(path,d,lane)}; shelter obstruction={SiteFailure(path.At(d,lane-4.9f),1.2f)}");
                route.Sites.Add((pole,shelterFits || PoleFits(path,d,lane)));
                if(pole)
                {
                    // Narrow Kowloon pavements take a flag pole beside the bay door instead of a shelter.
                    var flag=new Node3D {Name="StopPole",Position=path.At(d+4,lane-2.6f),Rotation=new(0,path.Heading(d)+Mathf.Pi/2,0)};AddChild(flag);
                    Box(flag,new(0,1.45f,0),new(.09f,2.9f,.09f),"7b817a",true);
                    Box(flag,new(0,2.62f,.07f),new(.72f,.62f,.05f),"efe6c8");
                    Label(flag,"BUS STOP\n巴士站",new(0,2.74f,.1f),.006f,40).Modulate=new("203631");
                    Label(flag,stop.Name.ToUpper()+"\n"+stop.Chinese,new(0,2.47f,.1f),.0035f,30).Modulate=new("203631");
                }
                else
                {
                    var shelter=Asset("shelter",path.At(d,lane-4.9f),path.Heading(d)+Mathf.Pi/2);
                    Fit(shelter,"Shelter");
                    Label(shelter,route.Number+"   路線  /  ROUTE",new(-2.226f,2.023f,-.55f),.0027f,33);
                    var poster=new MeshInstance3D {Mesh=new QuadMesh {Size=new(1.19f,1.83f)},Position=new(2,1.4f,-.622f),
                        MaterialOverride=new StandardMaterial3D {AlbedoTexture=GD.Load<Texture2D>("res://Assets/Textures/kowloon-poster.png"),Roughness=.9f}};
                    shelter.AddChild(poster);
                    Label(shelter,stop.Name.ToUpper()+"  /  "+stop.Chinese,new(0,2.48f,1.32f),.009f,30);
                }
                foreach(var (name,along,offset,heading) in new[]{("bench",12f,-5.2f,path.Heading(d)+Mathf.Pi/2),("bin",-7f,-5.4f,0f),("planter",15f,-5.2f,path.Heading(d))})
                    if(route.Nathan || StopSiteClear(path.At(d+along,lane+offset),1))Asset(name,path.At(d+along,lane+offset),heading);
                for(float s=d-7;s<d+8;s+=3)
                    Stripe(path.At(s,lane+2.2f),path.Forward(s),.15f,1.5f,"e1b954");
                Stripe(path.At(d-8,lane),path.Forward(d-8),4.4f,.15f,"e1b954");
                Stripe(path.At(d+8,lane),path.Forward(d+8),4.4f,.15f,"e1b954");
                if(!route.Nathan)
                {
                    // Nathan Road bays are lettered with the other district road details.
                    var text=Label(this,"BUS\nSTOP",path.At(d,lane)+Vector3.Up*.078f,.022f,64);
                    text.Rotation=new(-Mathf.Pi/2,path.Heading(d),0);
                    text.Scale=new(1,1.55f,1);text.Modulate=new("e5bd58");
                }
                var people=new Node3D {Visible=route==Route};AddChild(people);route.Waiting.Add(people);
                var queue=new List<Passenger>();
                _queues.Add(people,queue);
                for(int p=0;p<Mathf.Min(4,stop.Passengers);p++)
                {
                    var at=path.At(d+3.05f-p*.85f,lane-(pole?3.3f:3.8f));
                    int outfit=_nextResident++%8;
                    var person=Fit(people,"Resident"+outfit,at);
                    person.Rotation=new(0,path.Heading(d)+Mathf.Pi/2+(p%2==0?-.12f:.10f),0);
                    person.Scale=Vector3.One*(.89f+.067f*_peopleRandom.NextSingle());
                    person.VisibilityRangeEnd=160;
                    // Split the authored headcount between up to four representative parties.
                    int count=stop.Passengers/4+(p<stop.Passengers%4?1:0);
                    queue.Add(new(person,person.Transform,outfit,count));
                }
            }
        _stopMarker=new Node3D();AddChild(_stopMarker);
        var targetMat=new StandardMaterial3D {AlbedoColor=new Color(.39f,.85f,.7f,.32f),Transparency=BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode=BaseMaterial3D.ShadingModeEnum.Unshaded,CullMode=BaseMaterial3D.CullModeEnum.Disabled};
        _stopMarker.AddChild(new MeshInstance3D {Mesh=new CylinderMesh {TopRadius=2,BottomRadius=2,Height=.03f,RadialSegments=48},MaterialOverride=targetMat});
        GD.Print($"ANTILA_ROUTES: {Routes.Count} services; {Routes.Sum(r=>r.Stops.Count)} stops; "+string.Join(", ",Routes.Select(r=>$"{r.Number} {r.Path.Length/1000:0.00} km")));
    }

    private bool ShelterFits(RoutePath path,float d,float lane)=>StopSiteClear(path.At(d,lane-4.9f),1.2f) && Enumerable.Range(-1,3).All(k=>StopSiteClear(path.At(d+k*3-1,lane-3.8f),.4f));
    private bool PoleFits(RoutePath path,float d,float lane)=>StopSiteClear(path.At(d+4,lane-2.6f),.3f) && Enumerable.Range(-1,3).All(k=>StopSiteClear(path.At(d+k*3-1,lane-3.3f),.4f));

    private static bool ClearOfStopCorridor(Vector2 p,float radius,Vector2 a,Vector2 b)=>
        p.DistanceTo(Geometry2D.GetClosestPointToSegment(p,a,b))>=radius+2.2f;

    // Shelters, queues and their bench/bin space of the services as they are now.
    private bool ClearOfServiceStops(Vector3 position,float radius)
    {
        var p=new Vector2(position.X,position.Z);
        foreach(var route in Routes)
            foreach(var stop in route.Stops)
            {
                var a=route.Path.At(stop.Distance-9,stop.Lane-4.7f);var b=route.Path.At(stop.Distance+17,stop.Lane-4.7f);
                if(!ClearOfStopCorridor(p,radius,new(a.X,a.Z),new(b.X,b.Z)))return false;
            }
        return true;
    }

    // Seeded scenery and the baked terrain masks are pinned to the original stop sites, so moving a service stop never moves scenery.
    private static readonly (Vector2 A,Vector2 B)[] SceneryStopReservations={
        // H1: Middle Road, Kowloon Park, Jordan Road
        (new(-11.756571f,-45.17158f),new(-13.769575f,-70.528f)),
        (new(-43.604034f,-525.20496f),new(-45.331432f,-551.20496f)),
        (new(-78.86155f,-1090.2312f),new(-80.53375f,-1116.2312f)),
        // H2: Saigon, Waterloo, Shantung, Bute, Wong Chuk, Cheung Sha Wan Road, Kweilin, Pei Ho
        (new(-98.61371f,-1307.1307f),new(-101.21193f,-1333.05f)),
        (new(-169.21118f,-1907.0542f),new(-173.73933f,-1932.657f)),
        (new(-258.8692f,-2390.2551f),new(-263.70642f,-2415.8013f)),
        (new(-383.755f,-3042.8762f),new(-388.6217f,-3069.03f)),
        (new(-709.18085f,-3686.3213f),new(-724.1933f,-3698.6875f)),
        (new(-993.22296f,-3926.3748f),new(-1013.16736f,-3943.0435f)),
        (new(-1184.9053f,-3957.8696f),new(-1165.1824f,-3940.929f)),
        (new(-1145.9939f,-3735.1682f),new(-1163.5801f,-3716.0178f)),
        // H3: Hong Chong Road, Tunnel Interchange, Hung Hing Road, Marsh Road
        (new(896.8576f,-1026.6708f),new(886.3206f,-1002.9017f)),
        (new(813.9769f,-800.0919f),new(812.37427f,-774.9252f)),
        (new(954.58954f,1378.7749f),new(930.7572f,1390.2137f)),
        (new(656.8842f,1384.7255f),new(632.8162f,1391.5728f))};

    private static bool ClearOfSceneryReservations(Vector3 position,float radius)
    {
        var p=new Vector2(position.X,position.Z);
        foreach(var (a,b) in SceneryStopReservations)
            if(!ClearOfStopCorridor(p,radius,a,b))return false;
        return true;
    }

    // Footprints, not their bounding boxes: Mong Kok blocks sit at an angle to the axes.
    private static bool InsideLot(Vector2 p,Vector2[] polygon,float margin)
    {
        if(Geometry2D.IsPointInPolygon(p,polygon))return true;
        for(int i=0;i<polygon.Length;i++)
            if(Geometry2D.GetClosestPointToSegment(p,polygon[i],polygon[(i+1)%polygon.Length]).DistanceTo(p)<margin)return true;
        return false;
    }

    private bool LotClear(Vector2 p,float margin)=>!_lots.Any(l=>l.Bounds.Grow(margin).HasPoint(p) && InsideLot(p,l.Polygon,margin));

    // Street furniture and queues need pavement: no building, scenery, carriageway or tunnel mouth underfoot.
    private bool StopSiteClear(Vector3 p,float margin)
    {
        var flat=new Vector2(p.X,p.Z);
        return LotClear(flat,margin) && !_islandDetails.Any(d=>p.DistanceTo(d.Position)<d.Radius+margin) &&
            !_footpathObstacles.Any(o=>o.Center.DistanceTo(p)<o.Radius+margin) && Map.ClearOfRoads(p,margin) &&
            !HarbourRoads.Any(r=>Enumerable.Range(1,r.Points.Count-1).Any(j=>r.Points[j].Y>-6 &&
                flat.DistanceTo(Geometry2D.GetClosestPointToSegment(flat,new(r.Points[j-1].X,r.Points[j-1].Z),new(r.Points[j].X,r.Points[j].Z)))<6+margin));
    }

    public bool NearRoute(float distance,float clearance)=>Bus.GlobalPosition.DistanceTo(Route.Path.At(distance,Route.LaneAt(distance)))<clearance;

    public void ShowRouteSelect()
    {
        Menu=true;Briefing=false;Paused=false;MapOpen=false;HarbourDrive=false;Complete=false;Abandoned=false;
        NoticeTime=0;
        if(Bus!=null)SetCab(false);
        PreviewRoute(RouteIndex);
    }

    private Label3D? _frontBlind,_rearBlind;

    // The modelled blinds read "H1  JORDAN"; lit overlays show the chosen service and its terminus instead.
    private void SetBlinds()
    {
        if(_frontBlind==null || _rearBlind==null)
        {
            Box(Bus.Coach,new(0,2.59f,-5.415f),new(2.15f,.35f,.01f),"0b0d0c");
            Box(Bus.Coach,new(0,3.7f,5.405f),new(.7f,.3f,.01f),"0b0d0c");
            _frontBlind=Label(Bus.Coach,"",new(0,2.59f,-5.425f),.0045f,48);_frontBlind.Rotation=new(0,Mathf.Pi,0);
            _rearBlind=Label(Bus.Coach,"",new(0,3.7f,5.415f),.0048f,48);
            _frontBlind.Modulate=_rearBlind.Modulate=new("f2b53a");
        }
        // A free drive carries no service, so the front blind reads NOT IN SERVICE and the rear one is wound blank.
        _frontBlind.Text=HarbourDrive?"NOT IN SERVICE":$"{Route.Number}  {Route.Name.Split(" → ")[^1].ToUpper()}";_rearBlind.Text=HarbourDrive?"":Route.Number;
        foreach(var blind in _sideBlinds)blind.Text=_frontBlind.Text;
    }

    private void PreviewRoute(int index)
    {
        ChoosingFreeDrive=false;_freeDriveGuide=null;
        if(Bus!=null)ResetPassengers();
        RouteIndex=index;Route=Routes[index];StopIndex=0;Passengers=0;Boarding=0;_arrivedAt=null;
        Hud.ShowRouteMap(Route);
        if(Bus==null)return;
        Bus.Apply(VehicleProfile.Bus); // services run with the bus
        SetBlinds();
        foreach(var route in Routes)foreach(var group in route.Waiting)group.Visible=route==Route;
        Bus.ResetAt(Route.Path.At(Route.Start,Route.LaneAt(Route.Start)),Route.Path.Heading(Route.Start));
        Bus.SetPaused(true);
    }

    private void ResetTrip()
    {
        StopIndex=0;Elapsed=0;StopLog.Clear();
        _tripContacts=Bus.Collisions;_tripRedLights=RedLightCrossings;_tripDistance=Bus.DistanceDriven;
        _tripSpeedingEvents=_speedingEvents;_tripSpeedingPeak=0;_overspeed=default;
    }

    public void BeginRoute(int index)
    {
        Menu=Briefing=false;Paused=MapOpen=HarbourDrive=Complete=Abandoned=false;
        PreviewRoute(index);_pendingRoute=index;
        ResetTrip();
        Bus.SetPhysicsProcess(true);Bus.SetPaused(false);Bus.RestartAudio();
        SetCab(BriefingCab);
        Notice=$"Welcome aboard {Route.Number}. Pull into {Route.Stops[0].Name}, stop and press E.";NoticeTime=9;
    }

    private void FinishRoute(bool abandoned)
    {
        if(abandoned){CancelBoarding();Boarding=0;}
        Complete=true;Abandoned=abandoned;Paused=false;MapOpen=false;_overspeed=default;
        Bus.SetPhysicsProcess(false);
        Bus.StopAudio();
        ShowNotice(abandoned?$"{Route.Number} ended before the terminus.":$"Service complete. Thank you for driving {Route.Number}.");
    }

    private void StartFreeDrive(int drive,bool linCheung=false)
    {
        if(!HasHarbourDrive(drive) || (linCheung && !HasLinCheungWaterfrontDrive))return;
        StartHarbourDrive(drive,linCheung);
    }

    private async void RunMapGuidesCheck()
    {
        void Press(Key key,bool shift=false)
        {
            using var input=new InputEventKey {Pressed=true,PhysicalKeycode=key,Keycode=key,ShiftPressed=shift};
            _UnhandledInput(input);
        }
        void CheckMaps(string name)
        {
            var start=Bus.Position;
            Press(Key.M);
            if(!MapOpen || MapOverview || Hud.GuideOpen || Bus.IsPhysicsProcessing())throw new Exception(name+" local map failed");
            Press(Key.Enter);
            if(!Hud.GuideOpen || Bus.IsPhysicsProcessing())throw new Exception(name+" itinerary failed");
            Press(Key.Enter);
            if(Hud.GuideOpen || !MapOpen)throw new Exception(name+" local map restore failed");
            Press(Key.M,true);
            if(!MapOverview || Bus.IsPhysicsProcessing())throw new Exception(name+" overview failed");
            Press(Key.M,true);
            if(!MapOpen || MapOverview || Bus.IsPhysicsProcessing())throw new Exception(name+" guide restore failed");
            Press(Key.M);
            if(MapOpen || !Bus.IsPhysicsProcessing() || Bus.Position!=start)throw new Exception(name+" map resume failed");
        }
        try
        {
            SelfTest=true;
            CheckAustinSurfaceWarning();
            CheckHarbourRg8Binding();
            await CheckRoaming();
            for(int i=1;i<=DistrictTours.Length;i++)
            {
                ShowRouteSelect();
                Press(Key.Key0+i,true);
                if(ActiveFreeDriveGuide?.Shortcut!=$"F{i}")throw new Exception($"Shift+{i} lost its district circuit");
            }
            var shortcuts=FreeDriveShortcuts.Select(s=>(s.Key,false))
                .Concat(new[]{(Key.Z,true),(Key.Bracketleft,false),(Key.Bracketright,false),(Key.Slash,false),(Key.Backslash,false)});
            int count=0;
            foreach(var (key,shift) in shortcuts)
            {
                ShowRouteSelect();
                Press(key,shift);
                if(!HarbourDrive || ActiveFreeDriveGuide is not {Outward.Length:>1} guide)
                    throw new Exception($"Missing guide for {key}, shift={shift}");
                int sample=key==Key.Slash?ChingCheungLaunchSample:0;
                var forward=(guide.Outward[sample+1]-guide.Outward[sample]).Normalized();
                if(Bus.Position.DistanceTo(guide.Outward[sample])>=3 || (-Bus.GlobalBasis.Z).Dot(forward)<.98f)
                    throw new Exception($"Start position or heading disagrees with {guide.Shortcut} guide");
                CheckMaps(guide.Shortcut);
                Hud.CheckFreeDriveGuideMap(guide);
                count++;
            }
            for(int i=0;i<Routes.Count;i++)
            {
                BeginRoute(i);
                Hud.CheckServiceMarkerSpacing(Route);
                CheckMaps(Route.Number);
            }
            GD.Print($"ANTILA_MAP_GUIDES_OK: {count} free drives and {Routes.Count} services, local, overview and resume");
            QuitGame();
        }
        catch(Exception error){GD.PushError(error.ToString());QuitGame(1);}
    }

    private bool TryFreeDriveShortcut(InputEvent e)
    {
        // A synthetic key event can omit the physical key; real input uses the registered action.
        var fallback=e is InputEventKey {Pressed:true,Echo:false,PhysicalKeycode:Key.None} keyEvent?keyEvent.Keycode:Key.None;
        if(e.IsActionPressed("ching_cheung_westbound",exactMatch:true) || fallback==Key.Slash &&
            e is InputEventKey {AltPressed:false,CtrlPressed:false,ShiftPressed:false,MetaPressed:false})
        {
            if(HasChingCheungDrive)LaunchDrive(ChingCheungDriveName,StartChingCheungDrive);
            return true;
        }
        if(e.IsActionPressed("hing_wah_link") || fallback==Key.Backslash)
        {
            if(HasHingWahLinkDrive)LaunchDrive("Hing Wah Street",StartHingWahLinkDrive);
            return true;
        }
        bool east=e.IsActionPressed("beacon_hill_east") || fallback==Key.Bracketleft;
        if(east || e.IsActionPressed("beacon_hill_west") || fallback==Key.Bracketright)
        {
            if(HasBeaconHillDrives)LaunchDrive(east?"Beacon Hill East":"Beacon Hill West",()=>StartBeaconHillDrive(east));
            return true;
        }
        // Match Shift+1–9 before Godot matches the same digits without modifiers.
        Key circuit=Key.None;
        if(e is InputEventKey {Pressed:true,Echo:false,ShiftPressed:true,AltPressed:false,CtrlPressed:false,MetaPressed:false} shifted)
        {
            var digit=shifted.PhysicalKeycode==Key.None?shifted.Keycode:shifted.PhysicalKeycode;
            if(digit>=Key.Key1 && digit<=Key.Key9)circuit=Key.F1+(digit-Key.Key1);
        }
        foreach(var (action,key,drive) in FreeDriveShortcuts)
            if(circuit!=Key.None ? key==circuit : e.IsActionPressed(action) || fallback==key)
            {
                bool linCheung=drive==StonecuttersDriveIndex && e is InputEventKey {ShiftPressed:true};
                if(HasHarbourDrive(drive) && (!linCheung || HasLinCheungWaterfrontDrive))
                    LaunchDrive(linCheung?"Lin Cheung Road":_harbourRoutes[drive].Name,()=>StartFreeDrive(drive,linCheung));
                return true;
            }
        return false;
    }

    private void LaunchService()=>LaunchDrive($"{Route.Number}    {Route.Name}",()=>BeginRoute(RouteIndex));
    private void MenuInput(InputEvent e)
    {
        if(e.IsActionPressed("mute")){AudioServer.SetBusMute(0,!AudioServer.IsBusMute(0));return;}
        if(e is InputEventKey {Pressed:true,Keycode:Key.F12}){Capture();return;}
        if(Briefing)
        {
            if(e.IsActionPressed("confirm"))LaunchService();
            else if(e.IsActionPressed("pause") || e.IsActionPressed("routes"))Briefing=false;
            else if(e.IsActionPressed("camera"))BriefingCab=!BriefingCab;
            else if(e is InputEventMouseButton {Pressed:true,ButtonIndex:MouseButton.Left} click && Hud.StartButton.HasPoint(Hud.Virtual(click.Position)))LaunchService();
            return;
        }
        if(FreeDriveMenuInput(e))return;
        if(e.IsActionPressed("menu_up"))SelectDriveCard(-1);
        else if(e.IsActionPressed("menu_down"))SelectDriveCard(1);
        else if(e.IsActionPressed("confirm"))Briefing=true;
        else if(TryFreeDriveShortcut(e))return;
        else if(e is InputEventKey {Pressed:true,Echo:false} key && key.Keycode>=Key.Key1 && key.Keycode<Key.Key1+Routes.Count)
            PreviewRoute((int)(key.Keycode-Key.Key1));
        else if(e is InputEventMouseButton {Pressed:true,ButtonIndex:MouseButton.Left} click)
        {
            var at=Hud.Virtual(click.Position);
            for(int i=0;i<Routes.Count;i++)
                if(Hud.RouteCard(i).HasPoint(at)){if(!ChoosingFreeDrive && i==RouteIndex)Briefing=true;else PreviewRoute(i);}
        }
    }

    private void UpdateMenuCamera(float dt)
    {
        _menuOrbit+=dt*.09f;
        var focus=Bus.GlobalPosition+Vector3.Up*2.5f;
        var target=focus+new Vector3(Mathf.Sin(_menuOrbit)*30,13,Mathf.Cos(_menuOrbit)*30);
        _cameraSweep.Transform=new(Basis.Identity,focus+Vector3.Up*3);
        _cameraSweep.Motion=target-_cameraSweep.Transform.Origin;
        float fraction=GetWorld3D().DirectSpaceState.CastMotion(_cameraSweep)[0];
        Camera.GlobalPosition=_cameraSweep.Transform.Origin+_cameraSweep.Motion*fraction;
        Camera.LookAt(focus);
    }

    private async Task CheckRoutes()
    {
        void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        async Task Frames(int count){for(int i=0;i<count;i++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);}
        void Press(string action)=>_UnhandledInput(new InputEventAction {Action=action,Pressed=true});
        await Frames(1);
        Check(_kerbGrid==null,"kerb index released after route and pavement placement");
        Check(Routes.Select(r=>r.Number).SequenceEqual(new[]{"H1","H2","H3"}),"three services H1, H2 and H3");
        var h1=Routes[0];
        Check(h1.Nathan && h1.Path.Points.Count==231 && Mathf.Abs(h1.Path.Length-Map.Length)<.5f && h1.Stops.Count==3 && h1.TotalPassengers==26,$"H1 keeps the Nathan Road corridor and its three stops: {h1.Path.Points.Count} points, {h1.Path.Length} m");
        for(float d=0;d<=Map.Length;d+=37)Check(h1.Path.At(d,-7.3f).DistanceTo(Map.At(d,-7.3f))<.05f && Mathf.Abs(h1.LaneAt(d)+7.3f)<.01f,$"H1 path leaves Nathan Road at {d} m");
        Check(Mathf.Abs(Routes[1].Path.Length-3283.3f)<1 && Mathf.Abs(Routes[2].Path.Length-5018.6f)<1,$"H2 and H3 route lengths: {Routes[1].Path.Length:0.0} m, {Routes[2].Path.Length:0.0} m");
        Check(Routes[1].Stops.Count==8 && Routes[1].TotalPassengers==60 && Routes[1].Sites.Count(s=>s.Pole)==2 && Routes[2].Stops.Count==4 && Routes[2].TotalPassengers==33 && Routes[2].Sites.All(s=>!s.Pole),"H2 and H3 stop tables: "+string.Join("; ",Routes.Skip(1).Select(r=>$"{r.Number} {r.TotalPassengers} passengers: {string.Join(", ",r.Stops.Select((s,i)=>$"{s.Name}={(r.Sites[i].Pole?"pole":"shelter")}/{r.Sites[i].Clear}"))}")));
        Check(Routes[1].Path.Turns.Count==0 && Routes[2].Path.Turns.Count==5,"junction turn prompts: "+string.Join("; ",Routes.Skip(1).Select(r=>$"{r.Number} {r.Path.Turns.Count} ({string.Join(", ",r.Path.Turns.Select(t=>$"{t.Distance:0}{(t.Direction>0?"L":"R")} {t.Street}"))})")));
        Check(Routes.All(r=>r.Stops.Count<=9),"the results table lists at most nine stops: "+string.Join(", ",Routes.Select(r=>$"{r.Number} {r.Stops.Count}")));
        // Pin the fitted lanes and stop centres on the legal-direction service paths.
        foreach(var (route,distance,lane) in new[]{(1,150f,-4.1f),(1,500f,-3.6f),(1,900f,-4.1f),(1,1500f,-4.1f),(1,2800f,-6.2f),(2,150f,-3.6f),(2,500f,-4.1f),(2,900f,-4.6f),(2,1500f,-2.44f),(2,2800f,-1.85f)})
            Check(Mathf.Abs(Routes[route].Path.BaseLane(distance)-lane)<.08f,$"{Routes[route].Number} fitted lane changed at {distance} m: {Routes[route].Path.BaseLane(distance):0.00}");
        foreach(var (route,name,position) in new[]{
            (1,"Cheung Sha Wan Road",new Vector3(-1020.6894f,0,-3982.8005f)),(1,"Wong Chuk Street",new Vector3(-697.0921f,0,-3708.8389f)),
            (1,"Prince Edward",new Vector3(-407.01974f,0,-3296.9167f)),(1,"Mong Kok Road",new Vector3(-327.47943f,0,-2864.3394f)),
            (1,"Nelson Street",new Vector3(-273.4168f,0,-2598.4526f)),(1,"Waterloo Road",new Vector3(-154.68663f,0,-1966.7549f)),
            (1,"Gascoigne Road",new Vector3(-100.27879f,0,-1581.9524f)),(1,"Saigon Street",new Vector3(-72.38014f,0,-1280.8292f)),
            (2,"Hong Chong Road",new Vector3(799.179f,0,-643.1974f)),(2,"Tunnel Interchange",new Vector3(851.0881f,0,-852.4131f)),
            (2,"Marsh Road",new Vector3(646.4852f,0,1373.7025f)),(2,"Hung Hing Road",new Vector3(824.5292f,0,1411.2773f))})
        {
            var service=Routes[route];var stop=service.Stops.Single(s=>s.Name==name);
            var actual=service.Path.At(stop.Distance,stop.Lane);
            Check(actual.DistanceTo(position)<.08f,$"{service.Number} {name} stop centre moved from its pinned site: {actual}");
        }
        Check(_islandDetails.All(d=>ClearOfServiceStops(d.Position,d.Radius)),"decorative scenery must leave service stop furniture and queues clear");
        Check(_walkers.All(w=>new[]{-1,0,1}.All(end=>ClearOfServiceStops(w.Center+w.Direction*w.HalfLength*end,.64f))),"walking paths must keep out of service stop queues");
        // Guidance and stop logic take the nearest point of the whole line, so a service must not double back on itself.
        foreach(var route in Routes)
            for(float d=0;d<=route.Path.Length;d+=5)
            {
                float found=route.Path.Project(route.Path.At(d,route.LaneAt(d))).Distance;
                Check(Mathf.Abs(found-d)<3,$"{route.Number} overlaps itself: {d} m projects to {found:0} m");
            }
        // Expanded-map stop labels must stay inside the map, above its footer, clear of district names and of each other.
        foreach(var route in Routes)
        {
            var (districts,labels)=Hud.ExpandedMapLabels(route);
            for(int i=0;i<labels.Length;i++)Check(Hud.ExpandedMapArea.Encloses(labels[i]) && !districts.Any(d=>d.Grow(4).Intersects(labels[i])) && !labels.Take(i).Any(l=>l.Intersects(labels[i])),$"{route.Number} map label {i+1} must sit inside the map, clear of district names and other stops: {labels[i]}");
        }
        foreach(var route in Routes.Skip(1))
        {
            for(float d=0;d<route.Path.Length;d+=5)Check(route.LaneAt(d)<-.3f && route.LaneAt(d)>-21,$"{route.Number} lane must stay left of the line at {d} m: {route.LaneAt(d)}");
            foreach(var (stop,i) in route.Stops.Select((s,i)=>(s,i)))
            {
                Check(i==0 || stop.Distance>route.Stops[i-1].Distance+150,$"{route.Number} stops must be in order and spaced: {stop.Name}");
                Check(route.Sites[i].Clear,$"{route.Number} {stop.Name} needs clear pavement for its {(route.Sites[i].Pole?"pole":"shelter")}");
                Check(Mathf.Abs(route.Path.At(stop.Distance).Y)<.05f,$"{route.Number} {stop.Name} must be at ground level: {route.Path.At(stop.Distance).Y:0.00} m");
                Check(route.Waiting[i].GetChildCount()>0 && route.Waiting[i].GetChildCount()<=4,$"{route.Number} {stop.Name} waiting passengers");
            }
            Check(route.Stops[^1].Distance>route.Path.Length-120,$"{route.Number} terminus must close the route");
        }
        // Exercise an interruption after the first seat fills, then retry and exchange parties.
        BeginRoute(0);
        async Task OpenAtStop()
        {
            var stop=Route.Stops[StopIndex];
            Bus.ResetAt(Route.Path.At(stop.Distance,stop.Lane),Route.Path.Heading(stop.Distance));
            Bus.ToggleDoors();
            AdvanceService(.1f);
            Check(!Bus.DoorsFullyOpen && _boarding.All(e=>e.Person.Figure.Transform==e.Person.Rest),"queue moved through opening doors");
            await Frames(45);
            Check(Bus.DoorsFullyOpen,"doors did not fully open");
        }
        await OpenAtStop();
        AdvanceService(1.78f);
        Check(_reader.Text.Contains("OK") && _boarding[0].Person.Figure.GetBlendShapeValue(14)>.7f,
            "lead rider must reach the reader on the top step");
        AdvanceService(.52f);
        Check(_boarding.Count(e=>e.Seat.Visible)==1 && _boarding.Count(e=>e.Person.Figure.Visible)==3 &&
            _boarding.Any(e=>e.Person.Figure.Transform!=e.Person.Rest) && OnBoard==0 && Passengers==0,"boarding must be staggered before scoring");
        Bus.ToggleDoors();AdvanceService(.1f);
        Check(Boarding==0 && _seats.All(s=>!s.Visible) && _queues[Route.Waiting[0]].All(p=>p.Figure.Visible && p.Figure.Transform==p.Rest),
            "interrupted stop did not restore its queue and seats");
        await OpenAtStop();AdvanceService(3.95f);
        int firstLoad=OnBoard;
        Check(firstLoad==h1.Stops[0].Passengers && _riding.Count==4 && _riding.All(e=>e.Seat.Mesh==_fittings["Rider"+e.Person.Outfit]),"first load or outfit mismatch");
        await OpenAtStop();AdvanceService(1.16f);
        Check(_leaving is {Visible:true} && !_riding.Peek().Seat.Visible &&
            Bus.ToLocal(_leaving.GlobalPosition).DistanceTo(new(-1.23f,.10f,-.45f))<.17f,"first party must leave by the middle door");
        Bus.ToggleDoors();AdvanceService(.1f);
        Check(_leaving==null && _riding.Peek().Seat.Visible && OnBoard==firstLoad,"aborted exit changed occupancy");
        await OpenAtStop();AdvanceService(3.95f);
        Check(_departed.Count==1 && OnBoard==Passengers-2 && _seats.Count(s=>s.Visible)==7,"second stop must keep total carried separate from the live load");
        GD.Print("ANTILA_BOARDING_OK: staggered entry, interrupted entry and exit, matching seats and live load");
        // Route select, briefing, abandonment and the results screen run through the same input actions as play.
        ShowRouteSelect();
        Check(OnBoard==0 && _seats.All(s=>!s.Visible) && _departed.Count==0,"route change retained riders");
        Check(Menu && !Briefing && !Bus.IsPhysicsProcessing() && Routes[RouteIndex].Waiting.All(w=>w.Visible),"route select must pause the bus on the chosen route");
        Press("menu_down");Check(Route==Routes[1] && Routes[0].Waiting.All(w=>!w.Visible) && Routes[1].Waiting.All(w=>w.Visible),"menu down must preview H2");
        Press("menu_up");Press("menu_up");Check(ChoosingFreeDrive,"menu up must wrap to free drive");
        Press("menu_up");Check(Route==Routes[2] && !ChoosingFreeDrive,"menu up from free drive must select H3");
        Press("menu_down");Check(ChoosingFreeDrive,"menu down from H3 must select free drive");
        Press("menu_down");Press("confirm");Check(Briefing && Route==Routes[0],"enter must open the briefing");
        Press("pause");Check(Menu && !Briefing,"escape must return from the briefing");
        Press("menu_down");Press("confirm");Press("confirm");
        Check(!Menu && !Briefing && Route==Routes[1] && Bus.IsPhysicsProcessing() && StopIndex==0 && StopLog.Count==0,"enter on the briefing must start H2");
        Check(Bus.Position.DistanceTo(Routes[1].Path.At(Routes[1].Start,Routes[1].LaneAt(Routes[1].Start)))<.5f,"H2 must start at its first lane position");
        var first=Route.Stops[0];
        Bus.ResetAt(Route.Path.At(first.Distance+35,Route.LaneAt(first.Distance+35)),Route.Path.Heading(first.Distance+35));
        AdvanceService(.1f);
        Check(StopIndex==1 && StopsMissed==1 && StopLog[0].Name==first.Name,"a stop left 30 m behind must count as missed");
        Press("sha_tin_loop");
        Check(ActiveFreeDriveGuide?.Shortcut=="F9" && StopLog.Count==0 && StopIndex==0 && Elapsed==0 && TripDistance==0,
            "F9 from a stopped H2 must start a new trip without service progress");
        GD.Print("ANTILA_DISTRICT_TRIP_RESET_OK: F9 cleared H2 progress after a missed stop");
        BeginRoute(1);
        StopIndex=Route.Stops.Count-1;var terminus=Route.Stops[^1];
        Bus.ResetAt(Route.Path.At(terminus.Distance+20,Route.LaneAt(terminus.Distance+20)),Route.Path.Heading(terminus.Distance+20));
        AdvanceService(.1f);Check(StopIndex==Route.Stops.Count-1 && !Complete,"the terminus is never skipped");
        Press("routes");
        Check(Complete && Abandoned && !Bus.IsPhysicsProcessing() && !AudioClip("music").Playing,"tab must end the route and show its results");
        Press("confirm");Check(Menu && !Complete && Route==Routes[1],"enter on the results must return to route select");
        // A free drive shows no service on the blinds or the map, whether started from route select or mid-route.
        bool NoService()=>HarbourDrive && _frontBlind!.Text=="NOT IN SERVICE" && _rearBlind!.Text=="" && !Hud.MapShowsService;
        foreach(var (key,drive) in new[]{(Key.T,0),(Key.P,12),(Key.Y,13)})
        {
            PreviewRoute(2);_UnhandledInput(new InputEventKey {Keycode=key,Pressed=true});
            Check(!Menu && NoService(),$"{key} on route select must start a free drive without H3 on the blinds or map");
            Check(Bus.Position.DistanceTo(_harbourRoutes[drive].Points[0])<3,$"{key} menu free drive must use itinerary {drive}");
            Press("routes");Check(Menu && Route==Routes[2] && _frontBlind!.Text=="H3  WAN CHAI" && _rearBlind!.Text=="H3" && Hud.MapShowsService,$"tab from a free drive must restore H3: {_frontBlind!.Text}");
        }
        if(HasDiamondHillDrive)
        {
            // Dvorak translates the physical G position to logical I.
            using var physicalG=new InputEventKey {Keycode=Key.I,PhysicalKeycode=Key.G,Pressed=true};
            var start=_harbourRoutes[DiamondHillDriveIndex].Points[0];
            _UnhandledInput(physicalG);
            Check(!Menu && NoService() && Bus.Position.DistanceTo(start)<3,"Physical G with logical I must start Diamond Hill from route select");
            Press("routes");Check(Menu && Route==Routes[2] && Hud.MapShowsService,"Tab from Diamond Hill must restore the selected H3 service");
            BeginRoute(2);_UnhandledInput(physicalG);
            Check(NoService() && Bus.Position.DistanceTo(start)<3,"Physical G with logical I must start Diamond Hill while stopped");
            GD.Print("ANTILA_FREE_DRIVE_KEY_MAPPING_OK: physical G with logical I starts Diamond Hill from route select and stopped driving");
        }
        BeginRoute(2);Press("kowloon");Check(NoService(),"the in-game K shortcut must clear the service from the blinds and map");
        BeginRoute(2);Check(!Menu && Route==Routes[2] && !Complete && StopLog.Count==0 && _frontBlind!.Text=="H3  WAN CHAI","each route starts fresh");
        // Drive every route through its stops with the player's steering, brakes and door interlock.
        Engine.TimeScale=4;
        var only=OS.GetCmdlineUserArgs().FirstOrDefault(a=>a.StartsWith("--route="))?[8..];
        foreach(var route in Routes.Where(r=>only==null || r.Number==only))
        {
            float minY=await DriveRoute(route);var path=route.Path;
            Check(OnBoard==_riding.Sum(r=>r.Person.Count) && _riding.Count==_seats.Count(s=>s.Visible) &&
                _departed.Count==route.Stops.Count-1 && _riding.All(e=>e.Seat.Mesh==_fittings["Rider"+e.Person.Outfit]),
                $"{route.Number} seat allocation does not match the final load");
            Check(Complete && !Abandoned && StopsServed==route.Stops.Count && StopsMissed==0 && Passengers==route.TotalPassengers,
                $"{route.Number} service incomplete: stop {StopIndex+1}/{route.Stops.Count}, served {StopsServed}, at {Bus.Position}");
            Check(TripContacts==0 && TripRedLights==0,$"{route.Number} contacts {TripContacts}, red lights {TripRedLights}");
            Check(TripDistance>(route.Stops[^1].Distance-route.Start)*.95f,$"{route.Number} must be physically driven: {TripDistance:0} m");
            Check(StopLog.All(s=>s.Offset<3),$"{route.Number} bay accuracy: "+string.Join(", ",StopLog.Select(s=>$"{s.Offset:0.0}")));
            if(route==Routes[2])Check(minY<-30,"H3 must descend through the harbour tunnel");
            GD.Print($"ANTILA_ROUTE_DRIVE_OK: {route.Number} {TripDistance:0} m in {Elapsed:0} s; {StopsServed} stops, {Passengers} passengers, bay offsets {string.Join("/",StopLog.Select(s=>$"{s.Offset:0.0}"))}; no contacts or red lights");
        }
        Bus.TestThrottle=Bus.TestBrake=Bus.TestSteer=0;Bus.AutomaticTest=false;Engine.TimeScale=1;
        BeginRoute(0);
        GD.Print("ANTILA_ROUTE_CHECKS_OK: route select, briefing, missed stop, abandoned trip, results; drove H1, H2 and H3 terminus to terminus");
    }

    // Test driver: pure-pursuit steering on the route lane, bend and stop braking, signals obeyed, doors at every bay.
    private async Task<float> DriveRoute(ServiceRoute route)
    {
        void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        BeginRoute(Routes.IndexOf(route));Bus.AutomaticTest=true;
        var path=route.Path;float minY=0;
        bool closingUnderThrottle=false;
        for(int tick=0;tick<24000 && !Complete;tick++)
        {
            if(Bus.DoorInterlock && !Bus.DoorsOpen)
            {
                closingUnderThrottle|=Bus.TestThrottle>0;
                Check(Bus.Speed==0,$"{route.Number} moved before the door panels seated");
            }
            var (along,lateral,_)=path.Project(Bus.Position);
            Check(Mathf.Abs(lateral-route.LaneAt(along))<3.5f,$"{route.Number} left its lane at {along:0} m ({path.StreetAt(along)}): lateral {lateral:0.0}, lane {route.LaneAt(along):0.0}, {Bus.Position}");
            Check(TripContacts==0,$"{route.Number} contact at {along:0} m ({path.StreetAt(along)}): {Bus.Position}");
            float bend=Mathf.Max(Mathf.Abs(Mathf.AngleDifference(path.Heading(along+4),path.Heading(along+22))),Mathf.Abs(Mathf.AngleDifference(path.Heading(along),path.Heading(along+12))));
            float look=bend>.5f?9:12;
            var target=path.At(along+look,route.LaneAt(along+look));var delta=target-Bus.Position;
            float error=Mathf.AngleDifference(Bus.Rotation.Y,Mathf.Atan2(-delta.X,-delta.Z));
            Bus.TestSteer=Mathf.Clamp(Mathf.Atan(12*Mathf.Sin(error)/look)/Mathf.DegToRad(32),-1,1);
            float limit=bend>.7f?3:bend>.35f?4.5f:bend>.15f||Mathf.Abs(error)>.2f?6:9;
            float remaining=route.Stops[StopIndex].Distance-along;
            Bus.TestBrake=Bus.Speed>limit+.3f || remaining<Bus.Speed*Bus.Speed/8+2 || TestSignalBrake()?1:0;
            Bus.TestThrottle=Bus.TestBrake==0 && Bus.Speed<limit?1:0;
            if(IsAtStop() && Bus.Kmh<.5f){if(!Bus.DoorsOpen)Bus.ToggleDoors();}
            else if(Bus.DoorsOpen)Bus.ToggleDoors();
            int logged=StopLog.Count;AdvanceService((float)GetPhysicsProcessDeltaTime());
            // ARRIVED is when the doors first opened in the bay, so it must lead the end of the 4 s boarding.
            if(StopLog.Count>logged)Check(Elapsed-StopLog[^1].Time>3.5f,$"{route.Number} {StopLog[^1].Name} arrival logged at {StopLog[^1].Time:0.0} s, boarding done at {Elapsed:0.0} s");
            minY=Mathf.Min(minY,Bus.Position.Y);
            if(tick%2000==0)GD.Print($"ANTILA_ROUTE_PROGRESS: {route.Number} {along:0}/{path.Length:0} m, stop {StopIndex+1}/{route.Stops.Count}, {Bus.Kmh:0} km/h");
            await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
        }
        Check(closingUnderThrottle,$"{route.Number} did not exercise the door interlock on departure");
        Bus.TestThrottle=Bus.TestBrake=Bus.TestSteer=0;Bus.AutomaticTest=false;
        return minY;
    }

    // Rendered evidence of the playable loop: menu, briefing, staged bays and the tunnel, then results after a driven H1.
    private async void CaptureRoutes()
    {
        try
        {
            SelfTest=true; // DriveRoute owns service progression; keep _Process from boarding a second time each frame.
            string folder=ProjectSettings.GlobalizePath("res://evidence/routes");DirAccess.MakeDirRecursiveAbsolute(folder);
            async Task Save(string name)
            {
                for(int i=0;i<4;i++)
                {
                    await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);RenderingServer.ForceDraw(false);
                }
                using var image=GetViewport().GetTexture().GetImage();
                if(image.SavePng($"{folder}/{name}.png")!=Error.Ok)throw new Exception($"capture {name} failed");
                GD.Print($"ANTILA_ROUTE_CAPTURE: {name}.png");
            }
            void Staged(int route,float distance,bool cab)
            {
                BeginRoute(route);var r=Routes[route];
                Bus.ResetAt(r.Path.At(distance,r.LaneAt(distance)),r.Path.Heading(distance));
                SetCab(cab);NoticeTime=0;Bus.SetPaused(true);UpdateCamera(1,true);
            }
            ShowRouteSelect();PreviewRoute(1);
            await ToSignal(GetTree().CreateTimer(3),SceneTreeTimer.SignalName.Timeout);
            await Save("route-select");
            Briefing=true;await Save("briefing");Briefing=false;
            Staged(1,Routes[1].Stops[2].Distance-28,false);StopIndex=2;await Save("h2-prince-edward-pole-stop");
            Staged(1,Routes[1].Stops[3].Distance-70,true);StopIndex=3;await Save("h2-mong-kok-cab");
            Staged(1,Routes[1].Stops[1].Distance-32,false);StopIndex=1;await Save("h2-wong-chuk-street");
            Staged(2,Routes[2].Stops[1].Distance-30,false);StopIndex=1;await Save("h3-tunnel-interchange");
            Staged(2,2400,true);StopIndex=2;await Save("h3-tube-cab");
            Staged(1,Routes[1].Stops[3].Distance-70,false);StopIndex=3;MapOpen=true;Hud.QueueRedraw();await Save("h2-map");MapOpen=false;
            Staged(2,Routes[2].Stops[1].Distance-30,false);StopIndex=1;MapOpen=true;Hud.QueueRedraw();await Save("h3-map");MapOpen=false;
            ShowRouteSelect();StartFreeDrive(0);MapOpen=true;Hud.QueueRedraw();await Save("free-drive-map");MapOpen=false;
            // The drive itself needs no frames drawn; software renderers would otherwise take most of an hour.
            RenderingServer.RenderLoopEnabled=false;Engine.TimeScale=4;
            await DriveRoute(Routes[0]);
            RenderingServer.RenderLoopEnabled=true;Engine.TimeScale=1;
            if(!Complete || StopsServed!=3)throw new Exception("H1 results capture needs a completed trip");
            await Save("results-h1");
            QuitGame();
        }
        catch(Exception error){GD.PushError("ANTILA_ROUTE_CAPTURE_FAILED: "+error);QuitGame(1);}
    }

    private string SiteFailure(Vector3 p,float margin)
    {
        var flat=new Vector2(p.X,p.Z);
        if(!LotClear(flat,margin))return "lot";
        if(_islandDetails.Any(d=>p.DistanceTo(d.Position)<d.Radius+margin))return "detail";
        if(_footpathObstacles.Any(o=>o.Center.DistanceTo(p)<o.Radius+margin))return "footpath";
        if(!Map.ClearOfRoads(p,margin))return "map";
        if(!StopSiteClear(p,margin))return "road";
        return "";
    }

    private async Task SurveyStops()
    {
        var original=Bus.Position;bool priorStreamingCheck=_buildingStreamingCheck;_buildingStreamingCheck=true;
        var envelope=new PhysicsShapeQueryParameters3D {Shape=new BoxShape3D {Size=new(2.6f,3,11)},CollisionMask=1};
        Vector3? lastProbe=null;
        try
        {
            await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
            foreach(var route in Routes.Where(r=>!r.Nathan))
            {
                var path=route.Path;var runs=new List<string>();float runStart=-1,last=-1;string kinds="";
                GD.Print($"ANTILA_SURVEY_LANES {route.Number}: "+string.Join(" ",Enumerable.Range(0,(int)(path.Length/25)).Select(k=>$"{k*25}:{path.BaseLane(k*25):0.0}")));
                for(float d=40;d<path.Length-15;d+=5)
                {
                    float lane=path.BaseLane(d)-.4f;var position=path.At(d,lane);
                    bool ground=Enumerable.Range(-4,9).All(k=>Mathf.Abs(path.At(d+k*5).Y)<.05f);
                    bool straight=Mathf.Abs(Mathf.AngleDifference(path.Heading(d-12),path.Heading(d+12)))<Mathf.DegToRad(6);
                    bool steady=Enumerable.Range(-4,9).All(k=>Mathf.Abs(path.BaseLane(d+k*5)-lane-.4f)<.35f);
                    bool shelter=ShelterFits(path,d,lane),pole=PoleFits(path,d,lane);
                    string why=shelter || pole?"":SiteFailure(path.At(d+4,lane-2.6f),.3f);
                    foreach(int k in new[]{-1,0,1})if(why=="" && !shelter && !pole)why=SiteFailure(path.At(d+k*3-1,lane-3.3f),.4f);
                    if(lastProbe==null || lastProbe.Value.DistanceSquaredTo(position)>400)
                    {
                        if(PrepareBuildingProbe(position))await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
                        lastProbe=position;
                    }
                    envelope.Transform=new(new Basis(Vector3.Up,path.Heading(d)),position+Vector3.Up*2.3f);
                    bool body=GetWorld3D().DirectSpaceState.IntersectShape(envelope,1).Count==0;
                    bool ok=ground && straight && steady && (shelter || pole) && body;
                    if(ok && runStart<0){runStart=d;kinds="";}
                    if(ok)kinds+=shelter?"S":"P";
                    if(!ok && runStart>=0){runs.Add($"{runStart:0}-{last:0} {kinds}");runStart=-1;}
                    if(ok)last=d;
                    if(d%25==0)GD.Print($"ANTILA_SURVEY_ROW {route.Number} {d:0}: lane={lane:0.0} g={ground} s={straight} steady={steady} shelter={shelter} pole={pole} site={why} b={body} at=({position.X:0},{position.Z:0}) {path.StreetAt(d)}");
                }
                if(runStart>=0)runs.Add($"{runStart:0}-{last:0} {kinds}");
                GD.Print($"ANTILA_SURVEY {route.Number} length {path.Length:0}: "+string.Join(", ",runs));
                GD.Print($"ANTILA_SURVEY_TURNS {route.Number}: "+string.Join(", ",path.Turns.Select(t=>$"{t.Distance:0}{(t.Direction>0?"L":"R")} {t.Street}")));
            }
        }
        finally
        {
            try { PrepareWorldAt(original);await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame); }
            finally { _buildingStreamingCheck=priorStreamingCheck; }
        }
        QuitGame();
    }
}
