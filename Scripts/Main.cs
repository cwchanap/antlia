using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class Main : Node3D
{
    public RoadMap Map = null!;
    public BusController Bus = null!;
    public Hud Hud = null!;
    public Camera3D Camera = null!;
    public bool CabView;
    public int StopIndex, Passengers;
    public float Boarding, Elapsed;
    private float? _arrivedAt;
    public string Notice="", NoticeIcon="info"; // a short prompt that names what just happened
    public float NoticeTime;
    public bool SelfTest;
    private OverspeedState _overspeed;
    private int _speedingEvents, _tripSpeedingEvents;
    private float _tripSpeedingPeak;
    public bool Overspeeding => _overspeed.Warning;
    public int TripSpeedingEvents => _speedingEvents - _tripSpeedingEvents;
    public float TripSpeedingPeak => _tripSpeedingPeak;
    private Node3D _cab = null!, _stopMarker = null!;
    private readonly List<(StaticBody3D Body, float Distance)> _traffic = new();
    private Vector3 _followEye;
    private readonly PhysicsShapeQueryParameters3D _tightSweep = new() {
        Shape=new SphereShape3D {Radius=.85f},CollisionMask=1,Margin=.02f};
    private readonly PhysicsShapeQueryParameters3D _cameraSweep = new() {
        Shape=new SphereShape3D {Radius=1.2f},CollisionMask=1,Margin=.02f};
    private readonly Dictionary<string,SurfaceTool> _paint = new();
    private readonly List<(Vector3 Center,float Height,Vector2[] Polygon,Rect2 Bounds)> _lots = new();
    private readonly List<(Vector2 Center,Vector2[] Polygon)> _pavementPatches = new();
    private Node3D _city = null!;
    private readonly Vector2[] _park = {new(-26,-368),new(-193,-361),new(-378,-570),new(-415,-903),new(-63,-920)};
    private ShaderMaterial _terrain = null!;
    private readonly List<Vector3> _parkPath = new(){new(-80,0,-430),new(-145,0,-520),new(-180,0,-660),new(-328,0,-720),new(-328,0,-835),new(-100,0,-880)};
    private readonly List<Vector2[]> _parkBuildings = new();
    private readonly Dictionary<string, StandardMaterial3D> _materials = new();
    private readonly Dictionary<Vector3,BoxMesh> _boxMeshes = new();
    private readonly Dictionary<string, PackedScene?> _assetScenes = new();
    private readonly SystemFont _font = new() { FontNames = new[] { "PingFang HK", "Noto Sans CJK TC", "sans-serif" } };
    private Node3D _steeringWheel = null!;
    private Label3D _cabSpeed = null!, _cabState = null!;

    public override void _Ready()
    {
        try{BuildScene();}
        catch(Exception error){GD.PushError((SelfTest?"ANTILA_SELF_TEST_FAILED: ":"ANTILA_STARTUP_FAILED: ")+error);QuitGame(1);}
    }

    private void BuildScene()
    {
        var args=OS.GetCmdlineUserArgs();
        // Flags mark a check, a capture or a replay, which must not depend on what a player saved.
        Settings.Load(args.Length==0);
        TripLog.Load(args.Length==0?TripLog.PlayerFile:null);
        var shards=args.Where(a=>a.StartsWith("--shard")).ToArray();
        string[] parts={"core","harbour","shatin","tko","saikung","taipo","island","tsuenwan","tuenmun"};
        if(shards.Length>0 && (shards.Length>1 || !args.Contains("--self-test") || !parts.Contains(shards[0].Replace("--shard=",""))))
            throw new Exception($"Use --self-test with one --shard={string.Join("|",parts)}, not {string.Join(" ",shards)}");
        bool driveMemory=args.Contains("--drive-memory");
        _profileStartup=args.Contains("--startup-memory") || driveMemory;
        StartupMemory("initial");
        BeforeKowloonGradeReview=args.Contains("--kowloon-grade-review") && args.Contains("--before");
        if(args.Contains("--sparse-recreation-bake")){Map=new RoadMap();BakeSparseRecreation();QuitGame();return;}
        if(args.Contains("--sparse-recreation-check")){Map=new RoadMap();SelfTest=true;SetProcessUnhandledInput(false);CallDeferred(MethodName.RunSparseRecreationCheck);return;}
        if(args.Contains("--harbour-rg8-check")){SelfTest=true;SetProcessUnhandledInput(false);CallDeferred(MethodName.RunHarbourRg8Check);return;}
        if(args.Contains("--harbour-rg8-bake")){BakeHarbourRg8();QuitGame();return;}
        if(OS.GetCmdlineUserArgs().Contains("--harbour-data-check")){SelfTest=true;CheckHarbourRuntimeData();QuitGame();return;}
        if(OS.GetCmdlineUserArgs().Contains("--streaming-loader-check")){CallDeferred(nameof(RunBuildingLoaderCheck));return;}
        SelfTest = OS.GetCmdlineUserArgs().Contains("--map-check") || OS.GetCmdlineUserArgs().Contains("--self-test") || OS.GetCmdlineUserArgs().Contains("--signal-check") || OS.GetCmdlineUserArgs().Contains("--building-check") || OS.GetCmdlineUserArgs().Contains("--footpath-check") || OS.GetCmdlineUserArgs().Contains("--road-check") || OS.GetCmdlineUserArgs().Contains("--harbour-check") || OS.GetCmdlineUserArgs().Contains("--island-check") || OS.GetCmdlineUserArgs().Contains("--central-check") || OS.GetCmdlineUserArgs().Contains("--kowloon-check") || OS.GetCmdlineUserArgs().Contains("--west-check") || OS.GetCmdlineUserArgs().Contains("--northwest-check") || OS.GetCmdlineUserArgs().Contains("--kwai-chung-check") || OS.GetCmdlineUserArgs().Contains("--east-kowloon-check") || OS.GetCmdlineUserArgs().Contains("--wong-tai-sin-check") || OS.GetCmdlineUserArgs().Contains("--west-coast-check") || OS.GetCmdlineUserArgs().Contains("--tsuen-wan-check") || OS.GetCmdlineUserArgs().Contains("--hud-check") || OS.GetCmdlineUserArgs().Contains("--route-check");
        RegisterInput();
        SelfTest |= OS.GetCmdlineUserArgs().Contains("--streaming-check");
        SelfTest |= OS.GetCmdlineUserArgs().Contains("--map-buffer-check");
        SelfTest |= args.Contains("--kai-tak-check");
        SelfTest |= args.Contains("--diamond-hill-check");
        SelfTest |= args.Contains("--wong-tai-sin-district-check");
        SelfTest |= args.Contains("--kwun-tong-check");
        SelfTest |= args.Contains("--kwun-tong-town-centre-check");
        SelfTest |= args.Contains("--kowloon-infill-check");
        SelfTest |= args.Contains("--kowloon-area-check");
        SelfTest |= args.Contains("--ching-cheung-check");
        SelfTest |= args.Contains(SoUkTaiPoCheckFlag);
        SelfTest |= args.Contains("--sham-shui-po-waterfront-check");
        SelfTest |= args.Contains("--east-open-spaces-check");
        SelfTest |= args.Contains("--kowloon-city-north-check");
        SelfTest |= args.Contains("--hong-kong-island-check") || args.Contains("--hong-kong-island-drives");
        SelfTest |= args.Contains("--sai-kung-check") || args.Contains("--sai-kung-drives");
        SelfTest |= args.Contains("--tai-po-check") || args.Contains("--tai-po-drives");
        SelfTest |= args.Contains("--tsuen-wan-district-check") || args.Contains("--tsuen-wan-district-drives");
        SelfTest |= args.Contains("--tuen-mun-check") || args.Contains("--tuen-mun-drives");
        SelfTest |= args.Contains("--sha-tin-district-check") || args.Contains("--sha-tin-district-drives");
        SelfTest |= args.Contains("--kowloon-districts-check");
        SelfTest |= args.Contains("--sha-tin-check") || args.Contains("--sun-tin-wai-check") || args.Contains("--detail-check");
        SelfTest |= args.Contains("--vehicle-check") || args.Contains("--taxi-check");
        Map = new RoadMap();
        if(OS.GetCmdlineUserArgs().Contains("--surface-check")){CallDeferred(MethodName.RunChecks);return;}
        // Route selection needs the road network and stops, but no playable scene.
        LoadHarbourMap();
        LoadShaTinMap();
        if(args.Contains("--sha-tin-profiles-bake")){BakeShaTinProfiles();QuitGame();return;}
        LoadRoutes();
        // Route data needs no scene or binary assets.
        if(args.Contains("--route-data-check")){SelfTest=true;CheckRouteData();LoadFreeDriveStarts();CreateHud();CallDeferred(MethodName.RunRouteMenuCheck);return;}
        LoadFreeDriveStarts();
        StartupMemory("services");
        bool loadingCheck=args.Contains("--loading-check");
        if(args.All(a=>a is "--startup-memory" or "--loading-check" or "--drive-memory" or "--ui-capture" || DistrictReviews.ContainsKey(a)))
        {
            _kerbGrid=null; // Rebuild the placement lookup only when a drive starts.
            CreateHud();
            ShowScreen(AppScreen.Main);
            ReleaseStartupBuffers();
            GD.Print($"ANTILA_MENU_READY: {Routes.Count} routes, {FreeDrivePlaces.Count} free drive starts");
            if(args.Any(DistrictReviews.ContainsKey))CallDeferred(MethodName.CaptureDistrict);
            else if(loadingCheck)CallDeferred(MethodName.RunLoadingCheck);
            else if(driveMemory)CallDeferred(MethodName.MeasureDriveMemory);
            else if(args.Contains("--ui-capture"))CallDeferred(MethodName.CaptureUi);
            else if(_profileStartup)MeasureMenuMemory();
            return;
        }

        // Direct launches and developer checks need the world synchronously.
        foreach(var _ in BuildWorld()){}
        if(Bus==null)return; // Terrain mask baking and verification stop before the vehicle.
        Bus.ResetAt(Map.At(22, -7.3f), Map.Heading(22));
        CreateHud();
        UpdateCamera(1, true);
        UpdateWalkers(0);
        if(OS.GetCmdlineUserArgs().Contains("--harbour"))StartHarbourDrive();
        if(OS.GetCmdlineUserArgs().Contains("--east-kowloon-review"))CallDeferred(MethodName.CaptureEastKowloon);
        if(OS.GetCmdlineUserArgs().Contains("--harbour-review"))CallDeferred(MethodName.CaptureHarbour);
        if(args.Contains("--kai-tak-review"))CallDeferred(MethodName.CaptureKaiTak);
        if(args.Contains("--diamond-hill-review"))CallDeferred(MethodName.CaptureDiamondHill);
        if(args.Contains("--kowloon-grade-review"))CallDeferred(MethodName.CaptureKowloonGrades);
        if(args.Contains("--sha-tin-review") || args.Contains("--sun-tin-wai-review"))CallDeferred(MethodName.CaptureShaTinCountryside);
        if(args.Contains("--harbour-clearance-check"))CallDeferred(MethodName.RunHarbourClearanceCheck);
        if(args.Contains("--map-guides-check"))CallDeferred(MethodName.RunMapGuidesCheck);
        if(args.Contains("--navigation-review") || args.Contains("--gps-check"))CallDeferred(MethodName.CaptureNavigation);
        if(args.Contains("--west-drive-check"))CallDeferred(MethodName.RunWestDriveCheck);
        if(args.Contains("--northwest-drive-routes-check"))CallDeferred(MethodName.RunNorthwestDriveRoutesCheck);
        if (SelfTest) CallDeferred(MethodName.RunChecks);
        if (OS.GetCmdlineUserArgs().Contains("--capture")) CallDeferred(MethodName.CaptureViews);
        if (OS.GetCmdlineUserArgs().Contains("--audio-review")) CallDeferred(MethodName.ReviewAudio);
        if (OS.GetCmdlineUserArgs().Contains("--signal-capture")) CallDeferred(MethodName.CaptureSignals);
        if (OS.GetCmdlineUserArgs().Contains("--route-capture")) CallDeferred(MethodName.CaptureRoutes);
        if (args.Contains("--vehicle-capture")) CallDeferred(MethodName.CaptureVehicles);
        if (OS.GetCmdlineUserArgs().Contains("--building-review") || OS.GetCmdlineUserArgs().Contains("--footpath-review") || OS.GetCmdlineUserArgs().Contains("--road-review")) CallDeferred(MethodName.ReviewScenery);
        // A fresh launch opens the main page unless a check or capture drives it.
        if(!SelfTest && !args.Any(a=>a is "--kai-tak-review" or "--diamond-hill-review" or "--kowloon-grade-review" or "--sha-tin-review" or "--harbour" or "--harbour-review" or "--east-kowloon-review" or "--capture" or "--audio-review" or "--signal-capture" or "--building-review" or "--footpath-review" or "--road-review"))ShowScreen(AppScreen.Main);
        ReleaseStartupBuffers();
        if(_profileStartup)MeasureMenuMemory();
    }

    private void ReleaseStartupBuffers()
    {
        // Release the large, short-lived survey buffers before the renderer uploads the first frame.
        // This runs only at scene construction, never while driving or streaming districts.
        GC.Collect(GC.MaxGeneration,GCCollectionMode.Aggressive,blocking:true,compacting:true);
        StartupMemory("ready");
        if(Bus!=null)GD.Print($"ANTILA_READY: government map loaded; {Routes.Count} routes, {Routes.Sum(r=>r.StopCount)} stops; Blender GLBs; C# driving");
    }

    private void CreateHud()
    {
        var layer = new CanvasLayer();
        AddChild(layer);
        Hud = new Hud { Game = this };
        layer.AddChild(Hud);
        CreateScreens(layer);
    }

    private IEnumerable<(int Percent,string Stage)> BuildWorld()
    {
        yield return (0,"Preparing street fixtures");
        PrepareParkEntrances();
        LoadFittings();
        StartupMemory("fittings");
        yield return (6,"Loading terrain and harbour crossings");
        PrepareHarbourPages();
        BuildEnvironment();
        yield return (12,"Shaping the Sha Tin hills");
        BuildShaTinCountryside();
        IndexStreetNames();
        StartupMemory("environment");
        yield return (20,"Building the skyline");
        BuildGovernmentBuildings();
        StartupMemory("buildings");
        yield return (29,"Planting parks and gardens");
        BuildMongKokOpenSpaces();
        BuildEasternOpenSpaces();
        BuildKowloonAreaParks();
        StartupMemory("parks");
        yield return (35,"Placing street lights and scenery");
        foreach(int step in BuildHarbourScenery())
            yield return (35+step,step<10?"Placing street lights and scenery":"Preparing the waterfront");
        StartupMemory("harbour-scenery");
        yield return (48,"Setting up street signs");
        BuildStreet();
        BuildNeighborhoods();
        yield return (53,"Preparing bus stops and passengers");
        BuildTrafficLights(); // before the stops, whose bays keep off the stop lines
        BuildStops();
        StartupMemory("streets");
        yield return (58,"Painting road markings");
        BuildRoads();
        yield return (65,"Marking junctions and crossings");
        BuildRoadDetails();
        BuildOneWayArrows();
        yield return (72,"Laying footpaths");
        BuildFootpaths();
        BuildKowloonAreaRoadPaint();
        BatchHarbourPaint();
        StartupMemory("road-geometry");
        yield return (80,"Finishing street surfaces");
        FinishStreetMeshes();
        FinishFittings();
        StartupMemory("terrain");
        if(FinishTerrainMasks())yield break;
        yield return (87,"Preparing pedestrian paths");
        BuildCityWalks();
        StartupMemory("walks");
        yield return (93,"Preparing your vehicle and starting area");
        _roadSpeedIndex=BuildRoadSpeedIndex();
        Bus = new BusController { Notify = ShowNotice, Moved = CheckSignalCrossing, BeforeReset = PrepareWorldAt, BeforePhysics = UpdateWorldPhysics };
        AddChild(Bus);
        Camera = new Camera3D { Fov = 62, Far = 3200, Near = .7f, Current = true };
        AddChild(Camera);
        FitBus();
        BuildCab();
        StartupMemory("vehicle");
        _vehicleMeshes=Bus.FindChildren("*","MeshInstance3D",true,false).Concat(_cab.FindChildren("*","MeshInstance3D",true,false)).Cast<MeshInstance3D>().ToArray();
    }

    // Call once per launch: the input map is global and nothing here guards against adding a key twice.
    private static void RegisterInput()
    {
        foreach (var (name, key) in new (string, Key)[] {
            ("accelerate", Key.W), ("brake", Key.S), ("steer_left", Key.A), ("steer_right", Key.D),
            ("handbrake", Key.Space), ("doors", Key.E), ("camera", Key.C), ("reverse", Key.Q),
            ("restart", Key.R), ("horn", Key.H), ("pause", Key.Escape), ("map", Key.M), ("mute", Key.V),
            ("routes", Key.Tab), ("confirm", Key.Enter), ("menu_up", Key.Up), ("menu_down", Key.Down),
            ("beacon_hill_east", Key.Bracketleft), ("beacon_hill_west", Key.Bracketright),
            ("hing_wah_link", Key.Backslash), ("ching_cheung_westbound", Key.Slash) }
            .Concat(FreeDriveShortcuts.Select(s=>(s.Action,s.Key))))
        {
            InputMap.AddAction(name);
            InputMap.ActionAddEvent(name, new InputEventKey { PhysicalKeycode = key & ~IslandKeys, ShiftPressed = (key & IslandKeys) == IslandKeys, AltPressed = (key & Alt) != 0 });
        }
        foreach (var (name, key) in new[] { ("accelerate", Key.Up), ("brake", Key.Down), ("steer_left", Key.Left), ("steer_right", Key.Right),
            ("confirm", Key.KpEnter), ("menu_up", Key.W), ("menu_down", Key.S) })
            InputMap.ActionAddEvent(name, new InputEventKey { PhysicalKeycode = key });
    }

    private StandardMaterial3D Material(string hex, float roughness = .85f)
    {
        if (_materials.TryGetValue(hex, out var material)) return material;
        material = new StandardMaterial3D { AlbedoColor = new Color(hex), Roughness = roughness };
        _materials[hex] = material;
        return material;
    }

    private BoxMesh SharedBox(Vector3 size)
    {
        if(!_boxMeshes.TryGetValue(size,out var mesh))_boxMeshes[size]=mesh=new BoxMesh {Size=size};
        return mesh;
    }

    private MeshInstance3D Box(Node3D parent, Vector3 at, Vector3 size, string color, bool solid = false)
    {
        var mesh=SharedBox(size);
        var box = new MeshInstance3D { Position = at, Mesh = mesh, MaterialOverride = Material(color) };
        parent.AddChild(box);
        if (solid)
        {
            var body = new StaticBody3D { Position = at };
            parent.AddChild(body);
            body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        }
        return box;
    }

    private Node3D InstantiateAsset(string name)
    {
        // Retain scene wrappers while instancing repeatedly; avoid a stale Godot/.NET GC handle.
        if(!_assetScenes.TryGetValue(name,out var scene))
        {
            string path=$"res://Assets/Models/{name}.glb";
            _assetScenes[name]=scene=ResourceLoader.Exists(path)?GD.Load<PackedScene>(path):null;
        }
        if(scene!=null)return scene.Instantiate<Node3D>();
        // A source checkout has original Blender commuters even without the optional local scans.
        if(name is "passenger_mei" or "passenger_dennis" or "passenger_family" or "passenger_headphones")
            return Resident();
        throw new InvalidOperationException("Missing model: "+name);
    }

    private Node3D Asset(string name, Vector3 at, float heading = 0, Vector3? scale = null, Node3D? parent = null)
    {
        var n = InstantiateAsset(name);
        if(name=="shelter")
            foreach(var mesh in n.FindChildren("*","MeshInstance3D",true,false).Cast<MeshInstance3D>())
                foreach(var material in Enumerable.Range(0,mesh.Mesh.GetSurfaceCount()).Select(mesh.Mesh.SurfaceGetMaterial).OfType<StandardMaterial3D>().Where(m=>m.ResourceName.Contains("shelter tinted glass")))
                    material.Transparency=BaseMaterial3D.TransparencyEnum.Alpha; // glTF's depth-prepass default casts an opaque pane shadow.
        n.Position = at;
        n.Rotation = new(0, heading, 0);
        if (scale.HasValue) n.Scale = scale.Value;
        RegisterFootpathObstacle(name,at,n.Scale.X);
        (parent??this).AddChild(n);
        return n;
    }

    private void RegisterFootpathObstacle(string name,Vector3 at,float scale)
    {
        float clearance=name switch {"banyan"=>.8f*scale,"planter"=>1.1f,"bin"=>.45f,"bench"=>1.6f,"shelter"=>3.4f,_=>0};
        if(clearance>0)_footpathObstacles.Add((at,clearance));
    }

    private Label3D Label(Node3D parent, string value, Vector3 at, float pixelSize = .01f, int fontSize = 48)
    {
        var label = new Label3D { Text = value, Position = at, Font = _font, FontSize = fontSize,
            PixelSize = pixelSize, OutlineSize = 0, Modulate = new Color("f3e9cd"), NoDepthTest = false };
        parent.AddChild(label);
        return label;
    }

    private void BuildEnvironment()
    {
        var sky = new ProceduralSkyMaterial {
            SkyTopColor = new("56828d"), SkyHorizonColor = new("cbd5cb"),
            GroundBottomColor = new("4b5757"), GroundHorizonColor = new("cbd5cb"), SkyCurve = .18f };
        AddChild(new WorldEnvironment { Environment = new Godot.Environment {
            BackgroundMode = Godot.Environment.BGMode.Sky, Sky = new Sky { SkyMaterial = sky },
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new("c4d6da"), AmbientLightEnergy = .35f,
            ReflectedLightSource = Godot.Environment.ReflectionSource.Sky,
            TonemapMode = Godot.Environment.ToneMapper.Filmic,
            FogEnabled = true, FogLightColor = new("a3b8bf"), FogDensity = .00045f,
            FogLightEnergy = .65f, FogSkyAffect = .15f } });
        AddChild(new DirectionalLight3D { RotationDegrees = new(-48,-38,0), LightColor = new("ffe0af"),
            LightEnergy = .65f, LightCullMask = 1, ShadowEnabled = true, DirectionalShadowMaxDistance = 170 });
        var bounds=Map.Bounds;
        LoadDistrictGround();
        var ground=BuildHarbour();
        _terrain=new ShaderMaterial {Shader=GD.Load<Shader>("res://Assets/Materials/terrain.gdshader")};
        ground.MaterialOverride=_terrain;
        if(_kowloonAreaGround!=null)_kowloonAreaGround.MaterialOverride=_terrain;
        _terrain.SetShaderParameter("map_origin",bounds.Position);_terrain.SetShaderParameter("map_size",bounds.Size);
        _terrain.SetShaderParameter("asphalt",GD.Load<Texture2D>("res://Assets/Textures/asphalt.png"));
        _terrain.SetShaderParameter("paving",GD.Load<Texture2D>("res://Assets/Textures/paving.png"));
        _terrain.SetShaderParameter("grass",GD.Load<Texture2D>("res://Assets/Textures/park-ground.png"));
        _terrain.SetShaderParameter("stone",GD.Load<Texture2D>("res://Assets/Textures/pavement-stone.png"));
    }

    private static void Triangle(SurfaceTool surface,Vector3 a,Vector3 b,Vector3 c)
    {
        foreach(var v in new[]{a,b,c})
        {
            surface.SetNormal(Vector3.Up);surface.SetUV(new Vector2(v.X,v.Z)/2);surface.AddVertex(v);
        }
    }

    private bool Stripe(Vector3 p,Vector3 forward,float width,float length,string color)
    {
        var r=forward.Cross(Vector3.Up)*width/2;var f=forward*length/2;
        if(PaintCrossesKowloonAreaOpening(p,r,f))return false;
        if(!_paint.TryGetValue(color,out var surface))
        {
            surface=new SurfaceTool();surface.Begin(Mesh.PrimitiveType.Triangles);_paint[color]=surface;
        }
        p.Y=.072f;
        // Godot front faces wind clockwise; reversed paint faces get lit from below.
        Triangle(surface,p-r-f,p-r+f,p+r-f);Triangle(surface,p+r-f,p-r+f,p+r+f);
        return true;
    }

    private void Mark(float distance,float lane,float width,float length,string color)
        =>Stripe(Map.At(distance,lane),Map.Forward(distance),width,length,color);

    // The line on the left of a lane, counting lanes from the left. The first is the kerb.
    private static Vector3 LaneEdge(Vector3 center,Vector3 forward,float width,int[] ways,float lane)
        =>center+forward.Cross(Vector3.Up)*width*(lane/ways.Length-.5f);

    private void BuildRoads()
    {
        // Opposing lanes of a wide street part at a double line, all others at a dashed one.
        var previous=new List<(Vector3 Point,float Across,int Road)>();
        foreach(var (name,p,f,id,width,ways) in Map.LaneSamples(6))
        {
            var current=new List<(Vector3 Point,float Across,int Road)>();
            for(int lane=1;width>=16 && lane<ways.Length;lane++)
                if(ways[lane-1]!=ways[lane])current.Add((LaneEdge(p,f,width,ways,lane),(float)lane/ways.Length,id));
            foreach(var (to,across,_) in current)foreach(var (from,_,_) in previous.Where(l=>l.Road==id && l.Across==across && l.Point.DistanceTo(to)<9))
            {
                var direction=(to-from).Normalized();float length=from.DistanceTo(to);
                foreach(int side in new[]{-1,1})
                    LaneStripe((to+from)/2+direction.Cross(Vector3.Up)*side*.16f,direction,.12f,length+.02f,id,"d8d4b9");
                if(SelfTest)_doubleLineChecks.Add((LaneEdge(p,f,width,ways,across*ways.Length-.5f),LaneEdge(p,f,width,ways,across*ways.Length+.5f),f,id));
            }
            previous=current;
        }
        foreach(var (name,p,f,id,width,ways) in Map.LaneSamples(12))
            for(int lane=1;lane<ways.Length;lane++)
                if(width<16 || ways[lane-1]==ways[lane])LaneStripe(LaneEdge(p,f,width,ways,lane),f,.14f,3,id);
        foreach(var (name,p,f,id) in Map.StreetSamples(2))
            foreach(int side in new[]{-1,1})
            {
                var outwards=f.Cross(Vector3.Up)*side;
                var edge=p+outwards*(RoadMap.Width(name)/2-.3f);
                if(Map.NearOtherRoad(edge+outwards*.7f,id,.4f) ||
                    Map.NearOtherRoad(edge+f,id,.5f) || Map.NearOtherRoad(edge-f,id,.5f))continue;
                Stripe(edge,f,.13f,2.04f,"e5bd58");
            }
        for (float s = 4; s < Map.Length-4; s+=7)
        {
            bool junction = Map.NearSideRoad(Map.At(s), 9);
            if (!junction)
            {
                LaneStripe(Map.At(s,-.16f),Map.Forward(s),.12f,7.03f,-1,"d8d4b9");
                LaneStripe(Map.At(s,.16f),Map.Forward(s),.12f,7.03f,-1,"d8d4b9");
                foreach (var side in new[] {-1,1})
                {
                    LaneStripe(Map.At(s,side*5),Map.Forward(s),.13f,2.3f,-1);
                    Mark(s, side*9.60f, .12f, 7.03f, "e5bd58");
                    Mark(s, side*9.83f, .12f, 7.03f, "e5bd58");
                }
            }
        }
        // Ground markings aligned to actual side-road junctions.
        foreach (float s in new[] {110f,740f})
        {
            for (int x=-8;x<=8;x+=2) Mark(s,x,1,3.6f,"dedec7");
            Mark(s-7,-5,9,.24f,"e3dfc9");
        }
        // The harbour model encloses the joined mainland; the original district is internal.

    }

    private void BuildStreet()
    {
        var rng = new Random(7);
        for (float s=20; s<Map.Length; s+=23)
        {
            for(int side=-1;side<=1;side+=2)
            {
                var center=Map.At(s,side*23);
                bool park = side==-1 && InPark(center);
                if(Map.NearSideRoad(center,24)) continue;
                if(park)
                {
                    float start=s-11.4f;
                    foreach(var entrance in _parkEntrances.Where(e=>Mathf.Abs(e.Distance-s)<14).OrderBy(e=>e.Distance))
                    {
                        ParkWall(start,Mathf.Min(s+11.4f,entrance.Distance-2.6f));
                        start=Mathf.Max(start,entrance.Distance+2.6f);
                    }
                    ParkWall(start,s+11.4f);
                    for(int row=0;row<3;row++)
                    {
                        var tree=Map.At(s+rng.Next(-6,6),-20-row*10);float rotation=rng.NextSingle()*3;
                        if(!NearParkEntrance(tree,5))PlaceScenery("banyan",tree,rotation,new Vector3(1.5f,1.8f,1.5f));
                    }
                    if(Map.Stops.All(stop=>Mathf.Abs(s-stop.Distance)>18) && !NearParkEntrance(Map.At(s,-12.7f),4))
                        PlaceScenery("planter",Map.At(s,-12.7f),Map.Heading(s),Vector3.One);
                    continue;
                }
                rng.Next(3);rng.NextSingle(); // Keep the established roadside tree variation.
            }
        }
        for(float s=35;s<Map.Length;s+=42)
        {
            for(int side=-1;side<=1;side+=2)
            {
                if(Map.NearSideRoad(Map.At(s,side*11.5f),8))continue;
                var lamp=new Node3D {Position=Map.At(s,side*11.6f),Rotation=new(0,Map.Heading(s),0)};
                AddChild(lamp);
                _pavementPoles.Add(lamp.Position);
                Box(lamp,new(0,4.2f,0),new(.12f,8.4f,.12f),"89918a");
                Box(lamp,new(-side*.9f,8.3f,0),new(1.9f,.10f,.10f),"89918a");
                Box(lamp,new(-side*1.75f,8.25f,0),new(.55f,.12f,.35f),"e7d6ad");
                if(side==1 && (int)s%2==1 && !Map.NearSideRoad(Map.At(s+13,12.7f),9))
                {
                    var at=Map.At(s+13,12.7f);
                    var pit=Box(this,at+Vector3.Up*.07f,new(2.3f,.05f,2.3f),"444339");
                    pit.Rotation=new(0,Map.Heading(s),0);
                    PlaceScenery("banyan",at,rng.NextSingle()*Mathf.Tau,new(.65f,.95f,.65f));
                }
            }
        }
        // Readable place signs give the corridor its real-world context.
        foreach(var (s,name,zh) in new[]{(95f,"NATHAN ROAD","彌敦道"),(370f,"HAIPHONG ROAD","海防道"),(990f,"JORDAN","佐敦")})
        {
            var sign=new Node3D {Position=Map.At(s,10.9f),Rotation=new(0,Map.Heading(s),0)};
            AddChild(sign);
            _pavementPoles.Add(sign.Position);
            Box(sign,new(0,2.8f,0),new(.12f,5.6f,.12f),"969d94");
            Box(sign,new(-1.5f,4.9f,0),new(4.6f,1.25f,.12f),"226255");
            Label(sign,zh+"\n"+name,new(-1.5f,4.9f,.075f),.013f,34);
        }
        for(int i=0;i<7;i++)
        {
            float distance=TaxiSpawnDistance(i);
            var body=new StaticBody3D {CollisionMask=3,Position=Map.At(distance,7.35f),Rotation=new(0,Map.Heading(distance)+Mathf.Pi,0)};
            AddChild(body);
            var taxi=GD.Load<PackedScene>("res://Assets/Models/taxi.glb").Instantiate<Node3D>();
            body.AddChild(taxi);
            body.AddChild(new CollisionShape3D {Shape=new BoxShape3D {Size=new(1.8f,1.6f,4.5f)},Position=new(0,.85f,0)});
            _traffic.Add((body,distance));
        }
    }

    private bool InPark(Vector3 p)=>Geometry2D.IsPointInPolygon(new(p.X,p.Z),_park);

    // Sha Tin uses its own graded asphalt meshes and does not participate in the legacy surface atlas.
    private IEnumerable<(Vector2 A,Vector2 B,float HalfWidth)> SurfaceSegments(int index)
    {
        var road=HarbourRoads[index];
        var (width,points)=_rampGroundAlignments.GetValueOrDefault(index,(road.Width,road.Points));
        for(int i=1;i<points.Count;i++)
        {
            var from=points[i-1];var to=points[i];
            if(Mathf.Max(from.Y,to.Y)<.05f && Mathf.Min(from.Y,to.Y)>-.05f)
                yield return (new(from.X,from.Z),new(to.X,to.Z),road.Elevated?6f:width/2);
        }
    }
    private IEnumerable<(Vector2 A,Vector2 B,float HalfWidth)> HarbourSurfaceRoads()=>Enumerable.Range(0,RetainedHarbourRoadCount)
        .Where(index=>!HarbourRoads[index].Tunnel && !_kowloonAreaAsphaltBoundaries.ContainsKey(index))
        .Concat(_kowloonAreaUnderpassIds.Select(id=>_harbourRoadIndex[id])).SelectMany(SurfaceSegments);

    private void FinishStreetMeshes()
    {
        foreach(var (color,surface) in _paint)
        {
            var mesh=surface.Commit();
            if(SelfTest)
            {
                var vertices=mesh.SurfaceGetArrays(0)[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                for(int i=0;i<vertices.Length;i+=3)
                    if((vertices[i+1]-vertices[i]).Cross(vertices[i+2]-vertices[i]).Y>=0)
                        throw new Exception("Road paint must face upward with clockwise winding");
            }
            AddChild(new MeshInstance3D {Mesh=mesh,MaterialOverride=new StandardMaterial3D {AlbedoColor=new(color),Roughness=.95f},CastShadow=GeometryInstance3D.ShadowCastingSetting.Off});
            surface.Dispose();
        }
        _paint.Clear();
        var pads=_lots.SelectMany(l=>Geometry2D.OffsetPolygon(l.Polygon,3)).Concat(_pavementPatches.Select(p=>p.Polygon));
        if(_terrainMaskMode==TerrainMaskMode.Runtime)
        {
            RegisterTerrainMask("surface_mask");
            GetTerrainMaskMetadata("surface_mask",Map.Bounds);
        }
        else BindDistrictMask(TerrainMask("surface_mask",Map.Bounds,()=>Map.CreateSurfaceMask(_park,ParkPaths(),pads)));
        var surveyedRoads=_kowloonAreaAsphaltBoundaries.SelectMany(pair=>SurfaceSegments(pair.Key)
            .Select(segment=>(segment.A,segment.B,segment.HalfWidth,pair.Value)));
        _terrain.SetShaderParameter("harbour_mask",TerrainMask("harbour_mask",HarbourBounds,
            ()=>Map.CreateSurfaceMask(Array.Empty<Vector2>(),Array.Empty<(Vector3,Vector3)>(),pads.Concat(_harbourPaving),HarbourBounds,
                HarbourSurfaceRoads(),2,pavingExclusions:_harbourPavingExclusions,surveyedRoads:surveyedRoads)));
        BindHarbourPages();
        _terrain.SetShaderParameter("harbour_origin",HarbourBounds.Position);_terrain.SetShaderParameter("harbour_size",HarbourBounds.Size);
    }

    private void BuildNeighborhoods()
    {
        var rng=new Random(41);
        var path=_parkPath;
        var trees=new List<Vector3>();
        for(int i=0;i<400;i++)
        {
            var p=new Vector3(rng.Next(-410,-65),0,rng.Next(-900,-375));
            bool nearPath=Enumerable.Range(0,path.Count-1).Any(j=>p.DistanceTo(Geometry3D.GetClosestPointToSegment(p,path[j],path[j+1]))<8);
            if(InPark(p) && !nearPath && Map.ClearOfRoads(p,7) && trees.All(t=>t.DistanceTo(p)>14))
            {
                trees.Add(p);float size=.85f+rng.NextSingle()*.65f;
                float rotation=rng.NextSingle()*Mathf.Tau;
                if(!NearParkEntrance(p,7) && LotClear(new(p.X,p.Z),size*5) && !_parkBuildings.Any(ring=>InsideLot(new(p.X,p.Z),ring,size*5)))
                    PlaceScenery("banyan",p,rotation,new(size,size*1.15f,size));
            }
        }
        foreach(var (name,p,f,id) in Map.StreetSamples(20))
        {
            float heading=Mathf.Atan2(-f.X,-f.Z);var right=f.Cross(Vector3.Up);
            foreach(int side in new[]{-1,1})
            {
                rng.Next(3);rng.NextSingle(); // Preserve the decoration sequence from the former building grid.
                if(id%2!=0 || Map.NearOtherRoad(p,id,10))continue;
                var tree=p+right*(side*(RoadMap.Width(name)/2+1.8f));
                if(Map.ClearOfRoads(tree,1.2f) && trees.All(t=>t.DistanceTo(tree)>22))
                {
                    trees.Add(tree);
                    if(PlaceScenery("banyan",tree,heading,new(.5f,.8f,.5f)))Box(this,tree+Vector3.Up*.025f,new(1.6f,.03f,1.6f),"4a4e40");
                }
            }
        }
        foreach(var (at,name,zh) in new[]{
            (new Vector3(-307,0,-339),"CANTON ROAD","廣東道"),
            (new Vector3(263,0,-479),"CHATHAM ROAD SOUTH","漆咸道南"),
            (new Vector3(595,0,-509),"SCIENCE MUSEUM ROAD","科學館道")})
        {
            Box(this,at+Vector3.Up*2.8f,new(.12f,5.6f,.12f),"969d94");
            Box(this,at+new Vector3(0,5,0),new(5.5f,1.2f,.12f),"226255");
            Label(this,zh+"\n"+name,at+new Vector3(0,5,.075f),.012f,32);
        }
        GD.Print($"ANTILA_MAP: {Map.Bounds.Size.X:0} × {Map.Bounds.Size.Y:0} m; {Map.SideRoads.Select(r=>r.Name).Distinct().Count()} side streets; {Map.SourceSections} sections joined to {Map.SideRoads.Count} polylines");
    }

    private void BuildCab()
    {
        _cab=new Node3D();Camera.AddChild(_cab);_cab.Visible=false;
        Fit(_cab,"Cockpit");
        _cabSpeed=Label(_cab,"0 km/h",new(0,-.3f,-.812f),.00113f,40);
        _cabState=Label(_cab,"D  •  READY",new(0,-.372f,-.812f),.00091f,30);
        Label(_cab,"A N T I L A",new(0,-.251f,-.812f),.00065f,23);
        _reader=Label(_cab,"拍卡  /  TAP",new(-.762f,-.146f,-.84f),.00086f,29);
        Label(_cab,"km/h",new(-.288f,-.362f,-.818f),.00065f,23);
        Label(_cab,"STEER",new(.288f,-.362f,-.818f),.00065f,23);
        for(int i=0;i<=6;i++)
        {
            float a=Mathf.DegToRad(-125+250*i/6f);
            Label(_cab,(i*20).ToString(),new(-.288f+.057f*Mathf.Sin(a),-.318f+.057f*Mathf.Cos(a),-.827f),.00057f,23);
        }
        _speedNeedle=Fit(_cab,"Needle",new(-.288f,-.318f,-.819f));
        _steerNeedle=Fit(_cab,"Needle",new(.288f,-.318f,-.819f));
        _steeringWheel=Fit(_cab,"Rim",new(0,-.539f,-.478f));
    }

    private void PoseSteering(float steering)
    {
        // Spin about the rim's local axle before tilting the column toward the driver.
        _steeringWheel.Basis=new Basis(Vector3.Right,Mathf.DegToRad(62))*new Basis(Vector3.Up,steering*2);
        _steerNeedle.Rotation=new(0,0,steering*3.9f);
    }

    private void UpdateCabInstruments()
    {
        _speedNeedle.Rotation=new(0,0,Mathf.DegToRad(125-250*Mathf.Clamp(Bus.Kmh/120,0,1)));
        PoseSteering(Bus.Steering);
        _cabSpeed.Text=$"{Bus.Kmh:0} km/h";
        _cabState.Text=$"{(Bus.Reverse?"R":"D")}  •  {(Bus.DoorInterlock?Bus.DoorStatus:"READY")}";
        _cabState.Modulate=new Color(Bus.DoorInterlock?"f3bb55":"9fdbbb");
    }

    internal void CloseMap()
    {
        MapOpen=_showMapOverview=false;
        Hud.ResetLocalMap();
        Bus.SetPaused(Paused || Complete);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if(IsLoading)return;
        if(Screen is not (AppScreen.Driving or AppScreen.Results))
        {
            if(e is InputEventKey or InputEventMouseButton or InputEventAction){MenuInput(e);Hud.QueueRedraw();}
            else if(e is InputEventMouseMotion)Hud.QueueRedraw(); // the drawn menus light up under the pointer
            return;
        }
        if(e.IsActionPressed("pause"))
        {
            if(MapOpen)CloseMap();
            else if(Complete)Back();
            else TogglePause();
            return;
        }
        if(e.IsActionPressed("map"))
        {
            Hud.ResetLocalMap();
            if(e is InputEventKey {ShiftPressed:true})
            {
                _showMapOverview=!MapOpen || !_showMapOverview;
                MapOpen=true;
                if(MapOverview)Hud.Overview(true);
            }
            else
            {
                MapOpen=!MapOpen;
                _showMapOverview=false;
            }
            Bus.SetPaused(Paused || Complete || MapOpen);
            return;
        }
        if(MapOpen)
        {
            if(!MapOverview && Hud.HandleMapInput(e))return;
            if(!e.IsActionPressed("mute") && e is not InputEventKey {Keycode:Key.F12})return;
        }
        // Pause reads its own keys first: O is also the west coast drive.
        if(PauseShown && KeyOf(e)==Key.O){OpenConfig();return;}
        if((PauseShown || Complete) && KeyOf(e)==Key.Q){ShowScreen(AppScreen.Main);return;}
        if(Complete && KeyOf(e)==Key.S){OpenResultStats();return;} // a brake still held from the drive only repeats
        if(TryFreeDriveShortcut(e))return;
        if(e.IsActionPressed("routes") && !MapOpen)
        {
            if(Complete)LeaveResults(); else EndDrive();
            return;
        }
        if(Complete && e.IsActionPressed("confirm")){LeaveResults();return;}
        if(Complete && !MapOpen && ResultsInput(e))return;
        if(e.IsActionPressed("restart")){Restart();return;}
        if(e.IsActionPressed("camera") && !Complete) { SetCab(!CabView); return; } // the results hide the view
        if(e.IsActionPressed("mute")) { AudioServer.SetBusMute(0,!AudioServer.IsBusMute(0)); return; }
        if(e is InputEventKey { Pressed:true, Keycode:Key.F12 }) { Capture(); return; }
        if(Paused || Complete || MapOpen)return;
        if(e is InputEventMouseButton {Pressed:true,ButtonIndex:MouseButton.Left} click && Hud.PauseButton.HasPoint(Hud.Virtual(click.Position)))
        { TogglePause(); return; }
        if(e.IsActionPressed("doors")){if(Shift!=null)UseTaxiDoor();else Bus.ToggleDoors();}
        if(e.IsActionPressed("reverse"))Bus.ToggleReverse();
        if(e.IsActionPressed("horn"))Bus.Horn();
    }

    public void SetCab(bool cab)
    {
        CabView=cab;
        Bus.CabAudio=cab;
        Bus.Model.Visible=!cab;
        _cab.Visible=cab && Bus.Profile.Cockpit; // other vehicles have no cockpit model yet
        Camera.Fov=cab?73:62;
        Camera.Near=cab?.25f:.7f;
        UpdateCamera(1,true);
        UpdateCabInstruments();
    }

    public void ShowNotice(string text,string icon) { Notice=text; NoticeIcon=icon; NoticeTime=4; }

    internal void QuitGame(int code=0)
    {
        // Release temporary C# resource wrappers before Godot 4.6 tears down its instance bindings.
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GetTree().Quit(code);
    }

    private async void Capture()
    {
        await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
        // An exported game has no writable project folder.
        string folder=ProjectSettings.GlobalizePath(OS.HasFeature("editor")?"res://evidence":"user://screenshots");
        DirAccess.MakeDirRecursiveAbsolute(folder);
        string path=$"{folder}/{(CabView?"cab":"chase")}.png";
        GetViewport().GetTexture().GetImage().SavePng(path);
        GD.Print("CAPTURE_SAVED: "+path);
    }

    private async void CaptureViews()
    {
        SelfTest=true; // Keep automatic boarding from advancing while shaders compile for captures.
        await ToSignal(GetTree().CreateTimer(2),SceneTreeTimer.SignalName.Timeout);
        foreach(bool cab in new[]{false,true})
        {
            SetCab(cab);
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
            GetViewport().GetTexture().GetImage().SavePng(ProjectSettings.GlobalizePath($"res://evidence/{(cab?"cab":"chase")}.png"));
        }
        SetCab(false);
        float parkStop=ParkBay;
        PlaceOnRoute(Route.Stops[1].Distance,Route.Stops[1].Lane);
        StopIndex=1;
        Bus.ToggleDoors();
        await ToSignal(GetTree().CreateTimer(1),SceneTreeTimer.SignalName.Timeout);
        await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng(ProjectSettings.GlobalizePath("res://evidence/park-stop.png"));
        SetProcess(false);
        PrepareWorldAt(Map.At(parkStop,-9.5f));
        Camera.Position=Map.At(parkStop+18,-9.8f)+Vector3.Up*3.5f;
        Camera.LookAt(Map.At(parkStop,-9.5f)+Vector3.Up*1.8f);
        await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng(ProjectSettings.GlobalizePath("res://evidence/bus-and-shelter.png"));
        Hud.Visible=false;
        Camera.Position=Map.At(parkStop+28,-9)+Vector3.Up*3.5f;
        Camera.LookAt(Map.At(parkStop+11,-18)+Vector3.Up*4.8f);
        await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng(ProjectSettings.GlobalizePath("res://evidence/decoration.png"));
        Bus.Model.Visible=false;
        Camera.Position=Map.At(parkStop+1,-6.8f)+Vector3.Up*1.7f;
        Camera.LookAt(Map.At(parkStop-1,-11.1f)+Vector3.Up*1.10f);
        await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng(ProjectSettings.GlobalizePath("res://evidence/passengers.png"));
        Bus.Model.Visible=true;
        Hud.Visible=true;
        NoticeTime=0;
        Bus.ResetAt(Map.At(220,-7.3f),-Mathf.Pi/2);
        UpdateCamera(1,true);Hud.QueueRedraw();
        await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng(ProjectSettings.GlobalizePath("res://evidence/camera-wall.png"));
        foreach(var (name,position,heading) in new[]{
            ("west-street",new Vector3(-225,0,-337),Mathf.Pi/2),
            ("east-street",new Vector3(485,0,-598),-1.2f)})
        {
            Bus.ResetAt(position,heading);
            UpdateCamera(1,true);Hud.QueueRedraw();
            await ToSignal(GetTree().CreateTimer(.5f),SceneTreeTimer.SignalName.Timeout);
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
            GetViewport().GetTexture().GetImage().SavePng(ProjectSettings.GlobalizePath($"res://evidence/{name}.png"));
        }
        MapOpen=true;Hud.QueueRedraw();
        await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng(ProjectSettings.GlobalizePath("res://evidence/map.png"));
        Hud.Visible=false;
        // A clear survey view makes the full extent readable above the street-level haze.
        GetChildren().OfType<WorldEnvironment>().First().Environment.FogEnabled=false;
        PrepareWorldAt(new(0,0,-600));
        Camera.Near=10;Camera.Far=3200;Camera.Position=new(20,1200,200);Camera.LookAt(new(0,0,-600));
        await ToSignal(GetTree().CreateTimer(.5f),SceneTreeTimer.SignalName.Timeout);
        await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng(ProjectSettings.GlobalizePath("res://evidence/wide-map.png"));
        foreach(var (name,position,target) in new[]{
            ("junction-salisbury",new Vector3(140,95,100),new Vector3(15,0,5)),
            ("junction-chatham",new Vector3(485,95,-390),new Vector3(355,0,-510)),
            ("density-block",new Vector3(80,175,-780),new Vector3(-210,0,-1030))})
        {
            PrepareWorldAt(target);
            Camera.Position=position;Camera.LookAt(target);
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
            GetViewport().GetTexture().GetImage().SavePng(ProjectSettings.GlobalizePath($"res://evidence/{name}.png"));
        }
        GD.Print($"ANTILA_CAPTURE_OK: chase, cab, park stop, bus/shelter, decoration, passengers, west/east streets, map and aerial; FPS {Engine.GetFramesPerSecond()}");
        QuitGame();
    }

    public override void _Process(double delta)
    {
        if(IsLoading || Bus==null)return;
        float dt=(float)delta;
        if(!Paused && !Complete && !MapOpen && !Menu)
        {
            Elapsed+=dt;
            NoticeTime=Mathf.Max(0,NoticeTime-dt);
            if(!SelfTest && !HarbourDrive)AdvanceService(dt);
            MovePassenger(dt);
        }
        // The ring marks where to stop: the service's next stop or the shift's fare.
        _stopMarker.Visible=!Complete && (!HarbourDrive || Shift!=null);
        if(!Complete)_stopMarker.Position=(Shift!=null?FareTarget:
            Route.Path.At(Route.Stops[StopIndex].Distance,Route.Stops[StopIndex].Lane))+Vector3.Up*.08f;
        if(!Menu)UpdateCamera(dt,false);
        UpdateWorldView(Camera.GlobalPosition,StreamLead(Bus.GlobalBasis,Bus.Speed),false);
        if(!Paused && !Complete && !MapOpen && !Menu)UpdateWalkers(dt);
        UpdateVehicleLighting();
        UpdateCabInstruments();
        Hud.QueueRedraw();
    }

    public override void _PhysicsProcess(double delta)
    {
        if(IsLoading || Bus==null || Paused || Complete || MapOpen)return;
        var (overspeed,speedingStarted)=Overspeed.Step(_overspeed,Bus.Kmh,PostedRoadLimit(Bus.GlobalPosition,-Bus.GlobalTransform.Basis.Z,ref _limitRoad),(float)delta);
        _overspeed=overspeed;
        if(speedingStarted)_speedingEvents++;
        if(Overspeeding)_tripSpeedingPeak=Mathf.Max(_tripSpeedingPeak,_overspeed.Peak);
        if(Overspeeding && Shift is {Phase:TaxiPhase.Driving} shift)shift.PeakOver=Mathf.Max(shift.PeakOver,_overspeed.Peak);
        _signalClock=Mathf.PosMod(_signalClock+(float)delta,54);
        UpdateSignals();
        // ponytail: fixed-speed lane followers; add junction decisions with network traffic routing.
        for(int i=0;i<_traffic.Count;i++)
        {
            var (body,distance)=_traffic[i];
            float travel=(float)delta*6.5f;
            var (signal,metres)=NextSignal(body.Transform,2.25f);
            if(signal!=null && signal.Aspect!=SignalAspect.Green)travel=Mathf.Min(travel,Mathf.Max(0,metres-1.2f));
            // Taxis share one lane, so they queue by distance along it. On a bend the lane point can step back up to
            // 0.9 m; without this 1.5 m gap a taxi stepped into the one queued behind it and both stayed stuck for good.
            foreach(var (other,at) in _traffic)
                if(other!=body)travel=Mathf.Min(travel,Mathf.Max(0,Mathf.PosMod(distance-at,Map.Length-25)-6));
            float next=Mathf.PosMod(distance-12-travel,Map.Length-25)+12;
            var destination=new Transform3D(new Basis(Vector3.Up,Map.Heading(next)+Mathf.Pi),Map.At(next,7.35f));
            bool wraps=next>distance;
            var from=wraps?destination:new Transform3D(destination.Basis,body.Position);
            var motion=wraps?Vector3.Zero:destination.Origin-body.Position;
            if(body.TestMove(from,motion,null,.02f,true))continue;
            body.Transform=destination;
            _traffic[i]=(body,next);
        }
    }

    public bool IsAtStop()
    {
        if(Complete)return false;
        var (distance,lateral,_)=TrackRoute();
        return AtStop(Route,StopIndex,distance,lateral,Bus.GlobalPosition,-Bus.GlobalBasis.Z);
    }

    public void AdvanceService(float dt)
    {
        if(Complete)return;
        var stop=Route.Stops[StopIndex];
        if(IsAtStop() && Bus.DoorsOpen && Bus.Kmh<.5f)
        {
            _arrivedAt??=Elapsed; // The results' ARRIVED column is when service first began at the bay, not when boarding finished.
            if(Boarding==0)StartBoarding();
            Boarding+=dt;
            AnimateBoarding();
            if(Boarding>=4)
            {
                var (distance,lateral,_)=TrackRoute();
                StopLog.Add((stop.Name,_arrivedAt.Value,new Vector2(distance-stop.Distance,lateral-stop.Lane).Length(),stop.Passengers,false));
                _arrivedAt=null;
                CompleteBoarding();
                Passengers+=stop.Passengers;
                Route.Waiting[StopIndex].Visible=false;
                StopIndex++;
                Boarding=0;
                if(StopIndex==Route.Stops.Count)FinishRoute(false);
                Bus.Sound("stop-bell");
            }
            return;
        }
        if(Boarding>0)CancelBoarding();
        Boarding=0;
        // A stop left well behind counts as missed so the trip can go on; the terminus always has to be served.
        if(StopIndex<Route.Stops.Count-1)
        {
            float distance=TrackRoute().Distance;
            if(NearRoute(distance,12) && distance>stop.Distance+30)
            {
                StopLog.Add((stop.Name,Elapsed,0,0,true));_arrivedAt=null;
                StopIndex++;
                ShowNotice($"Missed {stop.Name}","x");
            }
        }
    }

    private void UpdateCamera(float dt,bool snap)
    {
        Vector3 target;
        var vehicle=Bus.Profile;
        if(CabView)
        {
            Camera.GlobalTransform=Bus.GlobalTransform*new Transform3D(Basis.Identity,vehicle.Eye);
            return;
        }
        float Travel(Vector3 from,Vector3 to,PhysicsShapeQueryParameters3D sweep)
        {
            sweep.Transform=new(Basis.Identity,from);
            sweep.Motion=to-from;
            return GetWorld3D().DirectSpaceState.CastMotion(sweep)[0];
        }
        // A tunnel roof or a low bridge can force a tall chase camera inside the
        // double-decker. Check the full boom before smoothing, then lower it as a unit.
        var chase=vehicle.Chase;
        var pivot=Bus.GlobalPosition+Vector3.Up*vehicle.TunnelSweepHeight;
        bool low=Bus.Position.Y< -1 || chase.Y>4 && Travel(pivot,Bus.ToGlobal(chase),_cameraSweep)<1;
        if(low)chase.Y=Mathf.Min(chase.Y,vehicle.TunnelSweepHeight+.35f);
        target=Bus.ToGlobal(chase);
        // Above the bus's top speed the follow rate rises with speed, so a fast car does not leave the camera behind.
        // Keep the follow path independent of the short lateral detour around a pillar.
        target=snap?target:_followEye.Lerp(target,1-Mathf.Exp(-5*dt*Mathf.Max(1,Mathf.Abs(Bus.Speed)/VehicleProfile.Bus.TopSpeed)));
        var origin=low?pivot:Bus.GlobalPosition+Vector3.Up*vehicle.SweepHeight;
        _followEye=origin.Lerp(target,Travel(origin,target,_cameraSweep));
        // A sweep from below can miss the back face of a bridge as the camera rises past it.
        if(!low && chase.Y>4)
        {
            _tightSweep.Transform=new(Basis.Identity,_followEye);
            _tightSweep.Motion=Vector3.Zero;
            var overlaps=GetWorld3D().DirectSpaceState.IntersectShape(_tightSweep,1);
            if(overlaps.Count>0)_followEye=_followEye.MoveToward(origin,1.1f);
        }
        var eye=_followEye;
        // Even outside the near plane, the vehicle can fill the view. Sweep a low
        // arm from the roofline, trying the current side before either neighbour.
        float clearance=vehicle.Nose+vehicle.Body.X*.8f;
        var local=Bus.ToLocal(eye);
        if(local.Z<=clearance)
        {
            var start=Bus.ToGlobal(Vector3.Up*vehicle.TunnelSweepHeight);
            float side=Mathf.Clamp(local.X,-3,3);
            for(int i=0;i<=8;i++)
            {
                float offset=side+(i%2==0?-1:1)*((i+1)/2)*.65f;
                var next=start+Bus.GlobalBasis.Z*(clearance+.05f)+Bus.GlobalBasis.X*offset;
                if(Travel(start,next,_tightSweep)<1)continue;
                eye=next;
                break;
            }
        }
        // Ease abrupt zooms only while the intermediate view is clear of the vehicle and scenery.
        float step=60*dt;
        if(!snap && Camera.GlobalPosition.DistanceSquaredTo(eye)>step*step)
        {
            var next=Camera.GlobalPosition.MoveToward(eye,step);
            if(Bus.ToLocal(next).Z>clearance && Travel(pivot,next,_tightSweep)>=1)eye=next;
        }
        // A wall directly behind the bus can still leave no room.
        Bus.Model.Visible=Bus.ToLocal(eye).Z>clearance;
        Camera.GlobalPosition=eye;
        Camera.LookAt(Bus.GlobalPosition-Bus.GlobalBasis.Z*vehicle.LookAhead+Vector3.Up*vehicle.LookHeight);
    }

    // These drives test the surface and the kerbs of a side street, so they may run against its one-way traffic.
    private async System.Threading.Tasks.Task CheckSideStreet(string name,float junction,bool west)
    {
        var parts=Map.SideRoads.Where(r=>r.Name==name).Select(r=>new List<Vector3>(r.Points)).ToList();
        var source=new List<Vector3>();
        var cursor=Map.At(junction);
        while(parts.Count>0)
        {
            var line=parts.OrderBy(p=>Mathf.Min(p[0].DistanceTo(cursor),p[^1].DistanceTo(cursor))).First();
            if(line[^1].DistanceTo(cursor)<line[0].DistanceTo(cursor))line.Reverse();
            if(source.Count>0 && line[0].DistanceTo(cursor)>1)throw new Exception(name+" source junction gap");
            source.AddRange(line);cursor=line[^1];parts.Remove(line);
        }
        var path=new List<Vector3>();
        for(float d=junction-45;d<junction+(west?-6:9);d+=5)path.Add(Map.At(d,-7.3f));
        float travelled=0;
        for(int i=0;i<source.Count-1;i++)
        {
            var delta=source[i+1]-source[i];float length=delta.Length();
            if(length<.01f)continue;
            var f=delta/length;
            for(float d=0;d<length;d+=4)
                if(travelled+d>25)path.Add(source[i]+f*d-f.Cross(Vector3.Up)*2.5f);
            travelled+=length;
        }
        Bus.ResetAt(path[0],Map.Heading(junction-45));
        int contacts=Bus.Collisions;
        int redLights=RedLightCrossings;
        double before=Bus.DistanceDriven;
        for(int tick=0;tick<5000;tick++)
        {
            int closest=0;float best=float.MaxValue;
            for(int i=0;i<path.Count;i++)
            {
                float distance=Bus.Position.DistanceTo(path[i]);
                if(distance<best){best=distance;closest=i;}
            }
            if(closest>=path.Count-2)break;
            var target=path[closest];
            float ahead=8;
            for(int i=closest+1;i<path.Count;i++)
            {
                float step=target.DistanceTo(path[i]);
                if(step>=ahead){target=target.Lerp(path[i],ahead/step);break;}
                ahead-=step;target=path[i];
            }
            var direction=target-Bus.Position;
            float error=Mathf.AngleDifference(Bus.Rotation.Y,Mathf.Atan2(-direction.X,-direction.Z));
            Bus.TestSteer=Mathf.Clamp(Mathf.Atan(12*Mathf.Sin(error)/Mathf.Max(6,direction.Length()))/Mathf.DegToRad(32),-1,1);
            Bus.TestBrake=Bus.Speed>6 || TestSignalBrake()?1:0;
            // The test driver yields before a right turn across the southbound taxi lane.
            float toJunctionLine=junction-16-5.275f-Map.Project(Bus.Position).Distance;
            if(!west && toJunctionLine>=0 && toJunctionLine<Bus.Speed*Bus.Speed/8+2 &&
                _traffic.Any(t=>t.Distance>junction-12 && t.Distance<junction+65))Bus.TestBrake=1;
            Bus.TestThrottle=Bus.TestBrake==0 && Bus.Speed<5.5f?1:0;
            if(Map.NearestStreet(Bus.Position).Distance>11)throw new Exception(name+" left the road at "+Bus.Position);
            await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
        }
        if(Bus.Position.DistanceTo(path[^1])>12 || Bus.Collisions!=contacts || RedLightCrossings!=redLights || Bus.DistanceDriven-before<travelled-25)
            throw new Exception($"{name} driving failed: {Bus.Position}, contacts {Bus.Collisions-contacts}, distance {Bus.DistanceDriven-before:0}");
        if(west?Bus.Position.X>=-340:Bus.Position.X<=600)throw new Exception(name+" did not reach the expansion");
        GD.Print($"ANTILA_SIDE_STREET_OK: turned from Nathan Road onto {name}; {Bus.DistanceDriven-before:0} m; x={Bus.Position.X:0}; no contacts");
        Bus.TestThrottle=0;Bus.TestBrake=0;Bus.TestSteer=0;
    }

    private async System.Threading.Tasks.Task CheckStreetClearance()
    {
        using var roadQuery=new PhysicsShapeQueryParameters3D {
            Shape=new BoxShape3D {Size=new(2.48f,4.2f,10.55f)},CollisionMask=1,
            Exclude=new Godot.Collections.Array<Rid>(_traffic.Select(t=>t.Body.GetRid()))};
        int roadSamples=0;
        var driveSamples=Map.StreetSamples(10).Select(s=>(s.Point,s.Forward))
            .Concat(Map.RoadPoints.Take(Map.RoadPoints.Count-1).Select((p,i)=>(p,(Map.RoadPoints[i+1]-p).Normalized())));
        bool streamingCheck=_buildingStreamingCheck;_buildingStreamingCheck=true;
        try
        {
            foreach(var (p,f) in driveSamples)
            {
                if(PrepareBuildingProbe(p))await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
                roadQuery.Transform=new(new Basis(Vector3.Up,Mathf.Atan2(-f.X,-f.Z)),p+Vector3.Up*2.3f);
                var hits=GetWorld3D().DirectSpaceState.IntersectShape(roadQuery,1);
                if(hits.Count>0)throw new Exception($"road obstructed near {Map.NearestStreet(p).Name}: {p}; {(hits[0]["collider"].AsGodotObject() as Node)?.GetPath()}");roadSamples++;
            }
        }
        finally{PrepareWorldAt(Bus.Position);_buildingStreamingCheck=streamingCheck;}
        GD.Print($"ANTILA_ROAD_AUDIT_OK: {roadSamples} bus-sized road clearance queries, including both former Nathan Road barriers");
    }

    private async void RunChecks()
    {
        try
        {
            void Check(bool ok,string message) { if(!ok)throw new Exception(message); }
            if(OS.GetCmdlineUserArgs().Contains("--map-buffer-check")){Hud.CheckMapGeometry();await CheckMapBufferBudget();QuitGame();return;}
            await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
            // CI runs --self-test as eight shards. The full run calls the same blocks; core is the rest of the cascade.
            string? shard=OS.GetCmdlineUserArgs().FirstOrDefault(a=>a.StartsWith("--shard="))?[8..];
            async System.Threading.Tasks.Task CheckShaTinSuite()
            {
                await CheckShaTinTerrain();
                await CheckShaTinBuildingSeats();
                await CheckCityJoin();
                await CheckShaTinRoads();
                CheckDistrictNetwork();
                CheckKowloonDistricts();
                await CheckDistrictDrives(DistrictDrives.ShaTin);
            }
            // The drives of Sai Kung District take two shards: Tseung Kwan O, and the four long loops of the country.
            async System.Threading.Tasks.Task CheckSaiKungSuite(DistrictDrives drives)
            {
                if(drives.HasFlag(DistrictDrives.SaiKungCountry))CheckSaiKung();
                await CheckDistrictDrives(drives);
            }
            async System.Threading.Tasks.Task CheckIslandSuite()
            {
                CheckHongKongIsland();
                await CheckDistrictDrives(DistrictDrives.Island);
            }
            async System.Threading.Tasks.Task CheckTaiPoSuite()
            {
                CheckTaiPo();
                await CheckDistrictDrives(DistrictDrives.TaiPo);
            }
            async System.Threading.Tasks.Task CheckTsuenWanSuite()
            {
                CheckTsuenWanDistrict();
                await CheckShaTinBuildingSeats(west:true);
                await CheckDistrictDrives(DistrictDrives.TsuenWan);
            }
            async System.Threading.Tasks.Task CheckTuenMunSuite()
            {
                CheckTuenMun();
                await CheckDistrictDrives(DistrictDrives.TuenMun);
            }
            if(shard is not (null or "core"))
            {
                await (shard switch
                {
                    "harbour"=>CheckHarbour(),
                    "shatin"=>CheckShaTinSuite(),
                    "tko"=>CheckSaiKungSuite(DistrictDrives.TseungKwanO),
                    "saikung"=>CheckSaiKungSuite(DistrictDrives.SaiKungCountry),
                    "island"=>CheckIslandSuite(),
                    "tsuenwan"=>CheckTsuenWanSuite(),
                    "tuenmun"=>CheckTuenMunSuite(),
                    _=>CheckTaiPoSuite()
                });
                GD.Print("ANTILA_SELF_TEST_SHARD_OK: "+shard);
                QuitGame();return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--detail-check")){CheckAssetDetails();QuitGame();return;}
            if(OS.GetCmdlineUserArgs().Contains("--sun-tin-wai-check"))
            {
                CheckTaiWaiArrival();
                Hud.CheckExpandedMapFooter();
                await CheckSunTinWai();
                QuitGame();return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--hong-kong-island-check")){await CheckIslandSuite();QuitGame();return;}
            if(OS.GetCmdlineUserArgs().Contains("--hong-kong-island-drives")){await CheckDistrictDrives(DistrictDrives.Island);QuitGame();return;}
            if(OS.GetCmdlineUserArgs().Contains("--tsuen-wan-district-check")){await CheckTsuenWanSuite();QuitGame();return;}
            if(OS.GetCmdlineUserArgs().Contains("--tsuen-wan-district-drives")){await CheckDistrictDrives(DistrictDrives.TsuenWan);QuitGame();return;}
            if(OS.GetCmdlineUserArgs().Contains("--tuen-mun-check")){await CheckTuenMunSuite();QuitGame();return;}
            if(OS.GetCmdlineUserArgs().Contains("--tuen-mun-drives")){await CheckDistrictDrives(DistrictDrives.TuenMun);QuitGame();return;}
            if(OS.GetCmdlineUserArgs().Contains("--sai-kung-check") || OS.GetCmdlineUserArgs().Contains("--sai-kung-drives"))
            {
                if(OS.GetCmdlineUserArgs().Contains("--sai-kung-check"))CheckSaiKung();
                await CheckDistrictDrives(DistrictDrives.SaiKung);
                QuitGame();return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--kowloon-districts-check"))
            {
                CheckKowloonDistricts();
                CheckDistrictBores();
                await CheckCityJoin();
                QuitGame();return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--tai-po-check") || OS.GetCmdlineUserArgs().Contains("--tai-po-drives"))
            {
                if(OS.GetCmdlineUserArgs().Contains("--tai-po-check"))CheckTaiPo();
                await CheckDistrictDrives(DistrictDrives.TaiPo);
                QuitGame();return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--sha-tin-district-drives")){await CheckDistrictDrives(DistrictDrives.ShaTin);QuitGame();return;}
            if(OS.GetCmdlineUserArgs().Contains("--sha-tin-district-check"))
            {
                CheckDistrictNetwork();
                await CheckDistrictDrives(DistrictDrives.ShaTin);
                QuitGame();return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--sha-tin-check"))
            {
                await CheckShaTinTerrain();
                await CheckShaTinBuildingSeats();
                await CheckCityJoin();
                Hud.CheckMapGeometry();
                Hud.CheckExpandedMapFooter();
                await CheckShaTinRoads();
                QuitGame();return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--kowloon-city-north-check")){CheckKowloonCityNorth();QuitGame();return;}
            if(OS.GetCmdlineUserArgs().Contains("--self-test"))CheckHarbourRuntimeData();
            CheckSurfaceMasks();
            CheckSharedBoxMeshes();
            if(OS.GetCmdlineUserArgs().Contains("--surface-check")){QuitGame();return;}
            CheckHarbourRg8Binding();
            if(OS.GetCmdlineUserArgs().Contains("--east-open-spaces-check"))
            {
                CheckEasternOpenSpaces();
                QuitGame();return;
            }
            Hud.CheckMapGeometry();
            if(OS.GetCmdlineUserArgs().Contains("--kai-tak-check"))
            {
                await CheckKaiTak();
                await CheckHarbourDrives(KaiTakDriveIndex);
                QuitGame();return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--diamond-hill-check"))
            {
                await CheckDiamondHill();
                await CheckHarbourDrives(DiamondHillDriveIndex);
                QuitGame();return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--wong-tai-sin-district-check"))
            {
                await CheckWongTaiSinDistrictScenery();
                await CheckHarbourDrives(CheckChoiHungDistrictDrive());
                QuitGame();return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--kwun-tong-check"))
            {
                await CheckKwunTong();
                await CheckHarbourDrives(KwunTongDriveIndex);
                QuitGame();return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--kwun-tong-town-centre-check"))
            {
                await CheckKwunTongTownCentre();
                await CheckHarbourDrives(KwunTongTownCentreDriveIndex);
                QuitGame();return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--kowloon-infill-check"))
            {
                await RunKowloonInfillCheck(OS.GetCmdlineUserArgs());
                QuitGame();return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--kowloon-area-check"))
            {
                CheckKowloonAreaParks();
                await CheckKowloonArea();
                QuitGame();return;
            }
            if(OS.GetCmdlineUserArgs().Contains("--ching-cheung-check"))
            {
                await CheckChingCheungDrive();
                QuitGame();return;
            }
            if(OS.GetCmdlineUserArgs().Contains(SoUkTaiPoCheckFlag))
            {
                await CheckSoUkTaiPoCrossings();
                QuitGame();return;
            }
            if(HasKowloonArea && OS.GetCmdlineUserArgs().Contains("--self-test"))
            {
                CheckKowloonAreaParks();
                await CheckKowloonArea();
            }
            if(OS.GetCmdlineUserArgs().Contains("--sham-shui-po-waterfront-check"))
            {
                CheckShamShuiPoWaterfront();
                await CheckStonecuttersDrive();
                await CheckWaterfrontDrives();
                QuitGame();return;
            }
            CheckHarbourSceneryFiltering();
            if(OS.GetCmdlineUserArgs().Contains("--self-test"))await CheckBuildingStreaming();
            if(OS.GetCmdlineUserArgs().Contains("--streaming-check")){await CheckBuildingStreaming();QuitGame();return;}
            if(OS.GetCmdlineUserArgs().Contains("--route-check")){await CheckRoutes();QuitGame();return;}
            if(OS.GetCmdlineUserArgs().Contains("--vehicle-check")){await CheckVehicles();QuitGame();return;}
            if(OS.GetCmdlineUserArgs().Contains("--taxi-check")){await CheckTaxi();QuitGame();return;}
            if(OS.GetCmdlineUserArgs().Contains("--hud-check")){CheckHud();await CheckReviewRegressions();QuitGame();return;}
            if(OS.GetCmdlineUserArgs().Contains("--map-check")){await CheckGovernmentMap();QuitGame();return;}
            await CheckStreetClearance();
            if(OS.GetCmdlineUserArgs().Contains("--harbour-check") || OS.GetCmdlineUserArgs().Contains("--island-check") || OS.GetCmdlineUserArgs().Contains("--central-check") || OS.GetCmdlineUserArgs().Contains("--kowloon-check") || OS.GetCmdlineUserArgs().Contains("--west-check") || OS.GetCmdlineUserArgs().Contains("--northwest-check") || OS.GetCmdlineUserArgs().Contains("--kwai-chung-check") || OS.GetCmdlineUserArgs().Contains("--east-kowloon-check") || OS.GetCmdlineUserArgs().Contains("--wong-tai-sin-check") || OS.GetCmdlineUserArgs().Contains("--west-coast-check") || OS.GetCmdlineUserArgs().Contains("--tsuen-wan-check")){await CheckHarbour();QuitGame();return;}
            CheckRoadMarkings();
            CheckOneWayArrowSeats();
            if(OS.GetCmdlineUserArgs().Contains("--road-check")) { QuitGame(); return; }
            await CheckBuildings();
            await CheckMongKokOpenSpaces();
            // A self-test runs this once, inside CheckHarbour.
            if(!OS.GetCmdlineUserArgs().Contains("--self-test"))CheckEasternOpenSpaces();
            await CheckPocketGardenRendering();
            CheckAssetDetails();
            await CheckFootpaths();
            if(OS.GetCmdlineUserArgs().Contains("--footpath-check")) { QuitGame(); return; }
            if(OS.GetCmdlineUserArgs().Contains("--building-check")) { QuitGame(); return; }
            await CheckAudio();
            CheckHud();
            await CheckReviewRegressions();
            await CheckTrafficSignals();
            if(OS.GetCmdlineUserArgs().Contains("--signal-check")) { QuitGame(); return; }
            // Only the full run gets past here with these, so add their checks inside what the shards call.
            if(shard!="core")
            {
                await CheckHarbour();
                if(HasShaTinDrive && OS.GetCmdlineUserArgs().Contains("--self-test"))
                {
                    await CheckShaTinSuite();
                    await CheckSaiKungSuite(DistrictDrives.SaiKung);
                    await CheckTaiPoSuite();
                    await CheckIslandSuite();
                    await CheckTsuenWanSuite();
                    await CheckTuenMunSuite();
                }
            }
            await CheckRoutes();
            Check(Map.Points.Count==231 && Map.Length==1150,"map geometry");
            Check(Map.Bounds.Size.X>2000 && Map.SourceSections==437,"expanded road extract");
            Check(Map.SideRoads.Any(r=>r.Name=="SCIENCE MUSEUM ROAD") && Map.SideRoads.Any(r=>r.Name=="CANTON ROAD"),"east/west streets");
            _UnhandledInput(new InputEventAction {Action="map",Pressed=true});
            Check(MapOpen && !Bus.IsPhysicsProcessing(),"overview must pause driving");
            _UnhandledInput(new InputEventAction {Action="map",Pressed=true});
            Check(!MapOpen && Bus.IsPhysicsProcessing(),"closing overview must resume driving");
            int haiphong=Map.SideRoads.FindIndex(r=>r.Name=="HAIPHONG ROAD");
            Check(!Map.CanPaintLane(Map.At(350),Vector3.Left,haiphong),"lane paint must stop at Nathan/Haiphong junction");
            Check(Map.CanPaintLane(new(-200,0,-342),Vector3.Left,haiphong),"open street lane paint must remain");
            using(var mask=DistrictSurveyImage())
            {
                Color SurfaceAt(Vector3 p)
                {
                    var uv=(new Vector2(p.X,p.Z)-Map.Bounds.Position)/Map.Bounds.Size;
                    return mask.GetPixel((int)(uv.X*mask.GetWidth()),(int)(uv.Y*mask.GetHeight()));
                }
                Check(SurfaceAt(Map.At(220)).R>.99f,"terrain asphalt must follow Nathan Road");
                Check(SurfaceAt(new(-250,0,-550)).B>.99f,"terrain park mask");
                Check(SurfaceAt(_lots[0].Center).G>.99f,"terrain pavement under building lots");
            }
            Check(_lots.Count>1500 && _lots.Count(l=>l.Height>75)>70,"government building density and tower variation");
            Check(Map.RoadPoints[0].Z>0 && Map.RoadPoints[^1].Z<-Map.Length,"Nathan Road must reach the surrounding junctions");
            await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
            Check(Route.Waiting.Count==Route.Stops.Count && Route.Waiting.Select((group,i)=>group.GetChildCount()==Math.Min(4,Route.Stops[i].Passengers)).All(ok=>ok),"passenger models at every stop");
            await CheckVehicles();
            await CheckTaxi();
            var coach=VehicleProfile.Bus;float v=coach.TopSpeed;
            for(int i=0;i<230;i++)v=BusController.IntegrateSpeed(coach,v,0,1,false,false,1f/60);
            Check(v==0,"brakes must stop without reversing");
            Check(BusController.IntegrateSpeed(coach,0,1,0,false,true,1)==0,"door interlock");
            Check(BusController.IntegrateSpeed(coach,0,1,0,true,false,1)<0,"reverse");
            var ov=new OverspeedState();
            bool speedingStarted;
            (ov,_)=Overspeed.Step(ov,53,50,1); // exactly 3 km/h over must not itself start an excursion
            Check(ov.OverDuration==0 && !ov.Warning,"exactly the threshold must not count as over it");
            (ov,speedingStarted)=Overspeed.Step(ov,54,50,.6f); // +4 km/h, under a second so far
            Check(Mathf.IsEqualApprox(ov.OverDuration,.6f) && !ov.Warning && !speedingStarted,"the warning must wait a full second over the threshold");
            (ov,speedingStarted)=Overspeed.Step(ov,54,50,.5f); // crosses a full second
            Check(ov.Warning && speedingStarted && Mathf.IsEqualApprox(ov.Peak,4),"the event must count as soon as the warning starts");
            (ov,speedingStarted)=Overspeed.Step(ov,60,50,1); // a bigger excess
            Check(!speedingStarted && Mathf.IsEqualApprox(ov.Peak,10),"peak excess must track the worst point of the excursion");
            (ov,speedingStarted)=Overspeed.Step(ov,52,50,1); // eased off, still above the limit
            Check(ov.Warning && !speedingStarted,"one drifting offence must stay one event until the bus is back at the limit");
            (ov,_)=Overspeed.Step(ov,60,null,5); // an unposted stretch mid-excursion
            Check(ov.Warning && Mathf.IsEqualApprox(ov.Peak,10),"an unknown posting must hold the excursion without judging it");
            (ov,_)=Overspeed.Step(ov,50,null,1); // slowed to the last known limit while unposted
            Check(!ov.Warning && ov.OverDuration==0,"an excursion must close against the last known limit off the posted road");
            (ov,speedingStarted)=Overspeed.Step(ov,70,null,1); // fast while unposted
            Check(!ov.Warning && !speedingStarted,"an unposted road must never start an excursion");
            (ov,speedingStarted)=Overspeed.Step(ov,54,50,1);
            Check(ov.Warning && speedingStarted,"a new excursion must count again");
            (ov,_)=Overspeed.Step(ov,50,50,1);
            Check(!ov.Warning && ov.OverDuration==0,"the excursion must end back at the limit");
            for(int i=0;i<59;i++)(ov,_)=Overspeed.Step(ov,54,50,1f/60);
            Check(!ov.Warning,"59 physics ticks are still short of a second");
            (ov,speedingStarted)=Overspeed.Step(ov,54,50,1f/60);
            Check(ov.Warning && speedingStarted,"the 60th physics tick must complete the second");
            var initial=Bus.Position;
            Bus.AutomaticTest=true;Bus.TestThrottle=1;
            for(int i=0;i<90;i++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
            Check(Bus.Position.DistanceTo(initial)>1,"bus must move through physics");
            Check(!Bus.ToggleDoors(),"moving door lock");
            Bus.TestThrottle=0;Bus.TestBrake=1;
            for(int i=0;i<60;i++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
            Check(Bus.Kmh<.5f,"physics brake");
            Bus.TestBrake=0;
            var firstStop=Route.Stops[0];
            PlaceOnRoute(firstStop.Distance,-firstStop.Lane);
            Bus.ToggleDoors();AdvanceService(5);
            Check(StopIndex==0,"wrong side must not board");
            Engine.TimeScale=4;
            Bus.ResetAt(Map.At(80,-7.3f),Map.Heading(80));
            Bus.ToggleReverse();Bus.TestThrottle=1;
            initial=Bus.Position;
            for(int i=0;i<30;i++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
            Check(Bus.Position.Z>initial.Z+1,"physical reverse travel");
            var outerWall=FindEastBoundaryProbe();
            Bus.ResetAt(outerWall-Vector3.Right*15,-Mathf.Pi/2);
            int wallContacts=Bus.Collisions;
            for(int i=0;i<85;i++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
            Check(Bus.Collisions>wallContacts && Bus.Position.X<outerWall.X-2,$"outer barrier must block the bus: contacts={Bus.Collisions-wallContacts}, position={Bus.Position}");
            Bus.TestThrottle=0;Bus.TestBrake=0;
            await CheckSideStreet("HAIPHONG ROAD",350,true);
            await CheckSideStreet("GRANVILLE ROAD",503,false);
            // A short physical drive on Nathan Road proves the HUD warning, one trip event recorded
            // while still speeding and that a restart clears it, on top of the step checks above.
            Bus.ResetAt(Map.At(22,-7.3f),Map.Heading(22));
            int postedLimit=VehicleRoadLimit()??throw new Exception("Nathan Road must have a posted limit for the overspeed check");
            Bus.TestThrottle=1;Bus.TestBrake=Bus.TestSteer=0;
            int framesToThreshold=0;
            for(;framesToThreshold<900 && Bus.Kmh<=postedLimit+Overspeed.Threshold;framesToThreshold++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
            Check(framesToThreshold<900,"full throttle on Nathan Road must clear the posted limit");
            Check(!Overspeeding,"the HUD must not warn the instant the limit is cleared");
            for(int i=0;i<70;i++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
            Check(Overspeeding,"HUD must warn after a second more than 3 km/h over the posted limit");
            Check(TripSpeedingEvents==1 && TripSpeedingPeak>Overspeed.Threshold,"the event must be recorded while still speeding, so ending the route keeps it");
            Bus.TestThrottle=0;Bus.TestBrake=1;
            for(int i=0;i<300 && Overspeeding;i++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
            Bus.TestBrake=0;
            Check(!Overspeeding && Bus.Kmh<=postedLimit && TripSpeedingEvents==1,"the warning must close back at the limit without counting again");
            _overspeed=new OverspeedState(2,10,postedLimit);ResetTrip();
            Check(!Overspeeding && TripSpeedingEvents==0 && TripSpeedingPeak==0,"a restart must clear the speeding stats and any live warning");
            int contacts=Bus.Collisions;
            int redLights=RedLightCrossings;
            double serviceStartDistance=Bus.DistanceDriven;
            Bus.ResetAt(Map.At(22,-7.3f),Map.Heading(22));
            // Drive the complete Nathan Road corridor using the same steering, brakes and body collision path.
            for(int tick=0;tick<7500 && Map.Project(Bus.Position).Distance<1100;tick++)
            {
                var projected=Map.Project(Bus.Position);
                float lookahead=12;
                var direction=Map.At(projected.Distance+lookahead,-7.3f)-Bus.Position;
                float desired=Mathf.Atan2(-direction.X,-direction.Z);
                float error=Mathf.AngleDifference(Bus.Rotation.Y,desired);
                Bus.TestSteer=Mathf.Clamp(Mathf.Atan(12*Mathf.Sin(error)/lookahead)/Mathf.DegToRad(32),-1,1);
                Bus.TestBrake=TestSignalBrake()?1:0;
                Bus.TestThrottle=Bus.TestBrake==0 && Bus.Speed<9?1:0;
                await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
            }
            Check(Map.Project(Bus.Position).Distance>=1100,"corridor drive did not finish");
            Check(Bus.Collisions==contacts,"corridor must be drivable without collision");
            Check(RedLightCrossings==redLights,"route driver must obey red traffic lights");
            Check(Bus.DistanceDriven-serviceStartDistance>1070,"full corridor must be physically driven");
            GD.Print("ANTILA_SELF_TEST_OK: map, acceleration, brakes, overspeed warning and trip count, physical reverse, moving-door lock, barrier collision, wrong-side rejection; drove 1.08 km of Nathan Road with steering, no contacts or red lights");
            if(shard!=null)GD.Print("ANTILA_SELF_TEST_SHARD_OK: "+shard);
            QuitGame();
        }
        catch(Exception error) { GD.PushError("ANTILA_SELF_TEST_FAILED: "+error); QuitGame(1); }
    }

    private void CheckHud()
    {
        Hud.CheckExpandedMapFooter();
        var failures=new List<string>();
        void Check(bool ok,string message){if(!ok)failures.Add(message);}
        var saved=Bus.GlobalTransform;float notice=NoticeTime;bool harbour=HarbourDrive;
        int stopIndex=StopIndex;StopIndex=0;float progress=_progress;
        NoticeTime=0;
        foreach(bool freeDrive in new[]{false,true})
        {
            HarbourDrive=freeDrive;
            foreach(int node in new[]{709,899})
            {
                var points=_harbourRoutes[3].Points;var p=points[node];var f=(points[node+1]-p).Normalized();
                Bus.GlobalPosition=p-f.Cross(Vector3.Up)*1.8f;
                Check(!Hud.OncomingLaneWarning,$"False island lane warning at node {node}, free drive {freeDrive}");
                if(!freeDrive)Check(Hud.CurrentPrompt?.Label=="Find the route",$"Island node {node} must ask to find the route");
            }
            foreach(bool southbound in new[]{false,true})
                foreach(float lane in new[]{-7.3f,7.3f})
                {
                    Bus.GlobalPosition=Map.At(700,lane);Bus.Rotation=new(0,Map.Heading(700)+(southbound?Mathf.Pi:0),0);
                    bool wrongSide=southbound?lane<0:lane>0;
                    Check(Hud.OncomingLaneWarning==wrongSide,$"Lane warning: southbound={southbound}, lane={lane}, free drive={freeDrive}");
                }
            Bus.GlobalPosition=Map.At(700,7.3f);Bus.Rotation=new(0,Map.Heading(700)+Mathf.Pi/2,0);
            Check(!Hud.OncomingLaneWarning,"Perpendicular turning pose must not receive a directional lane warning");
            Bus.Rotation=new(0,Map.Heading(350),0);
            Bus.GlobalPosition=Map.At(350,7.3f);
            Check(!Hud.OncomingLaneWarning,"Haiphong junction must allow turning across Nathan Road");
            Bus.GlobalPosition=Map.At(120,7.3f)+Vector3.Down*32;
            Check(!Hud.OncomingLaneWarning,"Below-road tunnel pose must not warn about Nathan Road");
            if(!freeDrive)Check(Hud.CurrentPrompt?.Label=="Find the route","Below-road pose displays service guidance");
            var south=Map.At(0,7.3f)-Map.Forward(0)*2000;
            var north=Map.At(Map.Length,7.3f)+Map.Forward(Map.Length)*2000;
            foreach(var p in new[]{south,north})
            {
                Bus.GlobalPosition=p;Check(!Hud.OncomingLaneWarning,"Lane warning extends beyond corridor endpoint");
            }
        }
        HarbourDrive=false;
        var bay=Route.Stops[0];
        void Pose(float distance){PlaceOnRoute(distance);NoticeTime=0;}
        Pose(bay.Distance-33);
        Check(Hud.StopDistance=="33 m" && Hud.CurrentPrompt==null,"approach distance changed");
        Pose(bay.Distance);
        Check(Hud.CurrentPrompt is {Key:"E",Label:"Open doors"},"boarding instruction missing");
        Bus.StageSpeed(5);Check(Hud.CurrentPrompt is {Key:"",Label:"Stop here"},"a bus rolling through the bay must be told to stop, not to open the doors");
        Bus.StageSpeed(0);Check(Hud.CurrentPrompt is {Key:"E"},"the door key must show once the bus stops");
        Bus.ToggleDoors();Check(Hud.CurrentPrompt is {Icon:"users",Key:""},"Open-door boarding instruction missing");Bus.ToggleDoors();
        Pose(bay.Distance+10);
        Bus.StageSpeed(5);Check(Hud.CurrentPrompt is {Key:"",Label:"Passed the stop"},"a moving bus past the stop must get no gear key");
        Bus.StageSpeed(0);Check(Hud.CurrentPrompt is {Key:"Q",Label:"Reverse"},"a bus stopped past the stop must be offered reverse, never the restart");
        Bus.ToggleReverse();NoticeTime=0;Check(Hud.CurrentPrompt is {Key:"",Label:"Back up to the stop"},"reverse gear must lead back to the stop");
        Bus.ToggleReverse();
        Bus.ToggleDoors();Check(Hud.CurrentPrompt is {Key:"E",Label:"Close doors"},"open doors past a stop must be named first");
        PlaceOnRoute(bay.Distance-33,40);NoticeTime=0;Check(Hud.CurrentPrompt is {Label:"Find the route"},"off-route instruction missing");
        Bus.ToggleDoors();Check(Hud.CurrentPrompt is {Label:"Close doors"},"open doors off the route must be named first");Bus.ToggleDoors();

        Bus.Position=Map.At(220);var street=CurrentStreet();var anchor=Bus.Position;
        Check(street=="NATHAN ROAD","Initial street lookup must find Nathan Road");
        for(int i=0;i<20;i++)Check(CurrentStreet()==street,"Stationary street label changed");
        Bus.Position=anchor+Map.Forward(220);
        Check(CurrentStreet()==street && _streetLookupPosition==anchor,"Small movements must reuse the street lookup");
        Bus.Position=anchor+Map.Forward(220)*3.1f;
        Check(CurrentStreet()==street && _streetLookupPosition==Bus.Position,"Accumulated movement must refresh the street lookup");
        var tunnel=HarbourRoads.First(r=>r.Tunnel && r.Points.Any(p=>p.Y<-20));
        var underground=tunnel.Points.First(p=>p.Y<-20);
        Bus.Position=new(underground.X,0,underground.Z);CurrentStreet();
        Bus.Position=underground;
        Check(CurrentStreet()==tunnel.Name && _streetLookupPosition==Bus.Position,"Vertical relocation must refresh the tunnel street");
        Bus.Position=Map.At(220);
        Check(CurrentStreet()=="NATHAN ROAD" && _streetLookupPosition==Bus.Position,"Returning from a route jump must refresh the street");
        Bus.Position+=Vector3.Down*.5f;CurrentStreet();
        Bus.Position+=Vector3.Down;
        CurrentStreet();
        Check(_streetLookupPosition==Bus.Position,"Crossing the below-ground cutoff must bypass the movement threshold");
        var unnamed=HarbourRoads.Take(_kowloonAreaRoadStart).Where(r=>r.Name is "-99" or "&lt;Null&gt;").ToArray();
        var unnamedSources=new List<string>{"TD_110626","TD_110628","TD_107211","TD_107575","TD_107576","TD_107598",
            "TD_107601","TD_107564","TD_107580","TD_107235","TD_8457","TD_9137","TD_9138"};
        if(HasDiamondHillDrive)unnamedSources.AddRange(new[]{"TD_103019","TD_103025","TD_103024","TD_103020","TD_103027","TD_103026"});
        if(HasShamShuiPoWaterfront)unnamedSources.AddRange(new[]{"TD_112035","TD_8013","TD_9036","TD_9667","TD_8022"});
        if(HasKowloonInfill)unnamedSources.Add("TD_141356");
        Check(unnamed.Count(r=>r.Name=="&lt;Null&gt;")==unnamedSources.Count,"Unnamed Transport Department connector count changed");
        foreach(var id in unnamedSources)
            Check(_harbourRoadIndex.TryGetValue(id,out int index) && HarbourRoads[index].Name=="&lt;Null&gt;","Missing unnamed Transport Department connector "+id);
        foreach(var road in unnamed)
        {
            Bus.Position=road.Points[road.Points.Count/2];
            Check(CurrentStreet()=="UNNAMED CONNECTION",$"Missing source street name leaked into HUD at {Bus.Position}");
        }
        foreach(var road in HarbourRoads.Skip(_kowloonAreaRoadStart).Where(r=>r.Name is "-99" or "<Null>" or "&lt;Null&gt;"))
        {
            Bus.Position=road.Points[road.Points.Count/2];
            Check(CurrentStreet() is not ("-99" or "<Null>" or "&lt;Null&gt;"),"Area connection placeholder leaked into HUD");
        }
        Bus.Position=Map.At(220);
        Check(CurrentStreet()=="NATHAN ROAD","Named street must restore after an unnamed connector");
        Bus.GlobalTransform=saved;NoticeTime=notice;HarbourDrive=harbour;StopIndex=stopIndex;_progress=progress;
        if(failures.Count>0)throw new Exception(string.Join("; ",failures));
        GD.Print($"ANTILA_HUD_CHECKS_OK: north/south correct and oncoming lanes in both modes; turning/junction guards; island, depth and endpoint exploration; distance, boarding and missed-stop prompts; street cache movement and vertical/route jumps; {unnamed.Length} unnamed links and named-street restore");
    }

    private static float TaxiSpawnDistance(int index)=>172+index*145;

    private async System.Threading.Tasks.Task CheckReviewRegressions()
    {
        var failures=new List<string>();
        void Check(bool ok,string message) { if(!ok)failures.Add(message); }
        _UnhandledInput(new InputEventAction {Action="map",Pressed=true});
        _UnhandledInput(new InputEventAction {Action="doors",Pressed=true});
        _UnhandledInput(new InputEventAction {Action="reverse",Pressed=true});
        Check(!Bus.DoorsOpen && !Bus.Reverse,"map permits door and gear changes");
        _UnhandledInput(new InputEventAction {Action="pause",Pressed=true});
        Check(!MapOpen && !Paused && Bus.IsPhysicsProcessing(),"Escape must close the map and resume");
        _UnhandledInput(new InputEventAction {Action="pause",Pressed=true});
        _UnhandledInput(new InputEventAction {Action="map",Pressed=true});
        _UnhandledInput(new InputEventAction {Action="map",Pressed=true});
        Check(Paused && !Bus.IsPhysicsProcessing(),"closing a map opened during pause must stay paused");
        _UnhandledInput(new InputEventAction {Action="pause",Pressed=true});
        SetProcess(false);SetPhysicsProcess(false);Bus.SetPaused(true);
        var savedTraffic=_traffic.ToArray();
        float savedElapsed=Elapsed;
        Bus.ResetAt(Map.At(220,-7.3f),-Mathf.Pi/2);
        await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
        UpdateCamera(1,true);
        var cameraQuery=new PhysicsShapeQueryParameters3D {Shape=new SphereShape3D {Radius=.4f},
            CollisionMask=1,Transform=new(Basis.Identity,Camera.GlobalPosition)};
        Check(GetWorld3D().DirectSpaceState.IntersectShape(cameraQuery,1).Count==0,"chase camera enters a building beside Nathan Road");
        Check(Camera.Position.DistanceTo(Bus.ToGlobal(new(0,7.6f,15.8f)))>3,"obstructed camera must pull forward");
        for(int i=0;i<30;i++)
        {
            UpdateCamera(1f/60,false);
            cameraQuery.Transform=new(Basis.Identity,Camera.GlobalPosition);
            Check(GetWorld3D().DirectSpaceState.IntersectShape(cameraQuery,1).Count==0,"camera smoothing re-enters the wall");
        }
        if(HasHongKongIsland)
        {
            var link=HarbourRoads[_harbourRoadIndex["TD_266464"]];
            Bus.ResetAt(link.Points[0],0);
            for(int i=10;i<=280;i++)
            {
                var at=GradeReviewPoint(link.Points,i*.1f);
                var pose=Basis.LookingAt(GradeReviewPoint(link.Points,(i+1)*.1f)-at,Vector3.Up);
                Bus.GlobalTransform=new(pose,at-pose.X*BusLaneCenterOffset(link.Width,link.Elevated)+Vector3.Up*.04f);
                UpdateCamera(.01f,i==10);
                Check(Bus.Model.Visible && Bus.ToLocal(Camera.GlobalPosition).Z>Bus.Profile.Nose+Camera.Near,
                    "chase camera loses the bus under Man Po Street");
            }
            Bus.ResetAt(new(-2078.635f,.206702f,792.4922f),-2.791128f);
            UpdateCamera(1,true);
            Check(Bus.Model.Visible && Bus.ToLocal(Camera.GlobalPosition).Z>=Bus.Profile.Nose+Bus.Profile.Body.X*.8f,
                "chase camera loses the view on Chung Kong Road");
            // Sweep ten metres through each bridge entrance at 3 m/s.
            void CheckRamp(string road,Vector3 at,Vector3 rotation)
            {
                Bus.ResetAt(at,rotation.Y);
                Bus.Rotation=rotation;
                var back=Bus.GlobalBasis.Z;
                const int steps=100;
                for(int i=-steps;i<=steps;i++)
                {
                    Bus.GlobalPosition=at-back*(i*.05f);
                    var previous=Camera.GlobalPosition;
                    UpdateCamera(1f/60,i==-steps);
                    cameraQuery.Transform=new(Basis.Identity,Camera.GlobalPosition);
                    Check(i==-steps || previous.DistanceTo(Camera.GlobalPosition)<2,$"chase camera jumps at {road}");
                    var blocked=GetWorld3D().DirectSpaceState.IntersectShape(cameraQuery,1);
                    Check(Bus.Model.Visible && blocked.Count==0,
                        $"chase camera obstructed at {road}");
                }
            }
            CheckRamp("Kennedy Road",new(-1495.6f,2.985f,2031.19f),new(-.082f,Mathf.Pi/2,0));
            CheckRamp("Magazine Gap Road",new(-1674.312f,24.852f,2224.861f),new(-.052f,1.227f,0));
        }
        Bus.ResetAt(Map.At(220,-7.3f),Map.Heading(220));UpdateCamera(1,true);
        Check(Camera.Position.DistanceTo(Bus.ToGlobal(new(0,7.6f,15.8f)))<.01f,"clear chase camera must retain its full distance");
        SetCab(true);
        Check(Camera.Position.DistanceTo(Bus.ToGlobal(new(.73f,2.02f,-4.65f)))<.01f,"cab camera must stay in the driver seat");
        SetCab(false);
        var savedClock=_signalClock;
        _signalClock=0;UpdateSignals();
        void PlaceTaxi(int index,float distance)
        {
            var body=_traffic[index].Body;
            body.Transform=new Transform3D(new Basis(Vector3.Up,Map.Heading(distance)+Mathf.Pi),Map.At(distance,7.35f));
            _traffic[index]=(body,distance);
        }
        for(int i=0;i<_traffic.Count;i++)PlaceTaxi(i,TaxiSpawnDistance(i));
        Bus.ResetAt(Map.At(120,7.35f),Map.Heading(120)+Mathf.Pi);
        await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
        var taxiQuery=new PhysicsShapeQueryParameters3D {Shape=new BoxShape3D {Size=new(1.8f,1.6f,4.5f)},CollisionMask=2};
        float taxiStart=_traffic[0].Distance;
        bool overlap=false;
        for(int i=0;i<600;i++)
        {
            _Process(1.0/60);_PhysicsProcess(1.0/60);
            taxiQuery.Transform=_traffic[0].Body.GlobalTransform.TranslatedLocal(new(0,.85f,0));
            overlap|=GetWorld3D().DirectSpaceState.IntersectShape(taxiQuery,1).Count>0;
        }
        Check(!overlap,"ambient taxi passes through a stopped bus");
        Check(taxiStart-_traffic[0].Distance>30 && _traffic[0].Distance>127,"taxi must approach and wait before the stopped bus");
        float stoppedDistance=_traffic[0].Distance;
        for(int i=0;i<120;i++)_PhysicsProcess(1.0/60);
        Check(_traffic[0].Distance==stoppedDistance,"blocked taxi must remain stopped");
        Bus.ResetAt(Map.At(22,-7.3f),Map.Heading(22));
        await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
        for(int i=0;i<60;i++)_PhysicsProcess(1.0/60);
        Check(stoppedDistance-_traffic[0].Distance>6,"taxi must resume after the lane clears");
        MapOpen=true;
        var held=_traffic[0].Body.Position;
        _PhysicsProcess(1);
        Check(_traffic[0].Body.Position==held,"map must pause traffic");
        MapOpen=false;
        var taxi=_traffic[0].Body;
        _traffic[0]=(taxi,12.01f);taxi.Position=Map.At(12.01f,7.35f);
        float wrap=12+Map.Length-25-.1f;
        Bus.ResetAt(Map.At(wrap,7.35f),Map.Heading(wrap)+Mathf.Pi);
        await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
        _PhysicsProcess(1.0/60);
        Check(_traffic[0].Distance==12.01f,"taxi must not wrap into an occupied destination");
        Bus.ResetAt(Map.At(22,-7.3f),Map.Heading(22));
        await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
        _PhysicsProcess(1.0/60);
        Check(_traffic[0].Distance>1100,"taxi must wrap after its destination clears");
        for(int i=0;i<savedTraffic.Length;i++)PlaceTaxi(i,savedTraffic[i].Distance);
        _signalClock=savedClock;UpdateSignals();
        Elapsed=savedElapsed;UpdateCamera(1,true);
        Bus.SetPaused(false);SetProcess(true);SetPhysicsProcess(true);
        if(failures.Count>0)throw new Exception(string.Join("; ",failures));
        GD.Print("ANTILA_REVIEW_CHECKS_OK: map input lock, nested pause, camera obstruction/smoothing/cab, taxi approach/wait/resume/pause and occupied wrap");
    }
}
