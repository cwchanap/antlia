using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public enum SignalAspect { Red, RedAmber, Green, Amber }

public sealed class TrafficSignal
{
    public string Name = "";
    public Vector3 Stop, Forward;
    public float Width, Offset;
    public bool SideRoad;
    public SignalAspect Aspect = (SignalAspect)(-1);
    public MeshInstance3D[] Lamps = Array.Empty<MeshInstance3D>();

    public float DistanceFrom(Transform3D vehicle, float nose)
    {
        var offset = vehicle.Origin - vehicle.Basis.Z * nose - Stop;
        float lateral = offset.Dot(Forward.Cross(Vector3.Up));
        if ((-vehicle.Basis.Z).Dot(Forward) < .75f || lateral < -Width / 2 - .2f || lateral > .2f)
            return float.PositiveInfinity;
        return -offset.Dot(Forward);
    }
}

public partial class Main
{
    private readonly List<TrafficSignal> _signals = new();
    private readonly List<Vector3> _signalPoles = new();
    private readonly List<(Vector3 P,Vector3 F)> _crossingStudChecks = new();
    private readonly StandardMaterial3D[] _litLamps = new StandardMaterial3D[3];
    private StandardMaterial3D _darkLamp = null!;
    private float _signalClock;
    public int RedLightCrossings { get; private set; }

    public static SignalAspect SignalPhase(float seconds, bool sideRoad)
    {
        float t = Mathf.PosMod(seconds, 54);
        if (sideRoad)
            return t < 29 ? SignalAspect.Red : t < 31 ? SignalAspect.RedAmber :
                t < 47 ? SignalAspect.Green : t < 50 ? SignalAspect.Amber : SignalAspect.Red;
        return t < 24 ? SignalAspect.Green : t < 27 ? SignalAspect.Amber :
            t < 52 ? SignalAspect.Red : SignalAspect.RedAmber;
    }

    private void BuildTrafficLights()
    {
        _darkLamp = Material("131c1b");
        var colors = new[] { "ff3025", "ffb522", "39ff8b" };
        for (int i = 0; i < 3; i++)
            _litLamps[i] = new StandardMaterial3D { AlbedoColor = new(colors[i]),
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                EmissionEnabled = true, Emission = new(colors[i]), EmissionEnergyMultiplier = 2 };

        // ponytail: authored junction coverage; use a surveyed inventory if exact installations are needed.
        foreach (var (distance, name, west, east, offset) in new[] {
            (350f, "Haiphong / Humphreys", "HAIPHONG ROAD", "HUMPHREYS AVENUE", 0f),
            (410f, "Cameron Road", "", "CAMERON ROAD", 8f),
            (503f, "Granville Road", "", "GRANVILLE ROAD", 16f),
            (600f, "Kimberley Road", "", "KIMBERLEY ROAD", 24f),
            (920f, "Austin Road", "AUSTIN ROAD", "AUSTIN ROAD", 32f),
            (165f, "Peking Road", "PEKING ROAD", "", 30f),
            (215f, "Mody Road", "", "MODY ROAD", 38f),
            (298f, "Carnarvon Road", "", "CARNARVON ROAD", 46f),
            (855f, "Hillwood Road", "", "HILLWOOD ROAD", 24f) })
        {
            AddSignal(name, Map.At(distance - 16), Map.Forward(distance - 16), 20, offset, false);
            AddSignal(name, Map.At(distance + 16), -Map.Forward(distance + 16), 20, offset, false);
            foreach (var (road, side) in new[] { (west, -1), (east, 1) })
            {
                if (road == "") continue;
                var target = Map.At(distance) + Map.Forward(distance).Cross(Vector3.Up) * side * 18;
                AddStreetSignal(name, road, target, Map.At(distance), offset, true, 36);
            }
        }
        // Junction centres come from intersections in the bundled government road extract.
        foreach (var (name, center, main, west, east, offset) in new[] {
            ("Jordan / Nathan", new Vector3(-69.8f,0,-1152.3f), "NATHAN ROAD", "JORDAN ROAD", "JORDAN ROAD", 12f),
            ("Canton / Haiphong", new Vector3(-361.4f,0,-338.6f), "CANTON ROAD", "", "HAIPHONG ROAD", 8f),
            ("Canton / Austin", new Vector3(-439f,0,-891.2f), "CANTON ROAD", "AUSTIN ROAD WEST", "AUSTIN ROAD", 24f),
            ("Chatham / Granville", new Vector3(397.4f,0,-611.2f), "CHATHAM ROAD SOUTH", "GRANVILLE ROAD", "GRANVILLE ROAD", 16f),
            ("Chatham / Mody", new Vector3(329.7f,0,-252.4f), "CHATHAM ROAD SOUTH", "MODY ROAD", "MODY ROAD", 40f) })
        {
            var axis = Map.NearestStreet(center, main).Forward;
            if (axis.Z > 0) axis = -axis;
            foreach (int side in new[] { -1, 1 })
                AddStreetSignal(name, main, center + axis * side * 22, center, offset, false, 44);
            foreach (var (road, side) in new[] { (west, -1), (east, 1) })
            {
                if (road == "") continue;
                var cross = Map.NearestStreet(center, road).Forward;
                if (cross.Dot(axis.Cross(Vector3.Up)) < 0) cross = -cross;
                AddStreetSignal(name, road, center + cross * side * 22, center, offset, true, 44);
            }
        }
        UpdateSignals();
        GD.Print($"ANTILA_SIGNALS_READY: {_signals.Select(s=>s.Name).Distinct().Count()} junctions, {_signals.Count} approaches, 54-second cycles");
    }

    private void AddStreetSignal(string name, string road, Vector3 target, Vector3 center, float offset, bool sideRoad, float span)
    {
        var street = Map.NearestStreet(target, road);
        if (street.Distance > 8) throw new InvalidOperationException("Missing signal approach near " + name + ": " + road);
        var forward = street.Forward;
        if (forward.Dot(center - street.Point) < 0) forward = -forward;
        var carriageway=Map.Carriageway(street.Point,forward,road);
        AddSignal(name, carriageway.Center, forward, carriageway.Width, offset, sideRoad, span);
    }

    private void AddSignal(string name, Vector3 stop, Vector3 forward, float width, float offset, bool sideRoad, float span=32)
    {
        var right = forward.Cross(Vector3.Up);
        var lamps = new List<MeshInstance3D>();
        foreach (float ahead in new[] { 0f, span })
        {
            var pole = SignalKerb(stop + forward * ahead - right * (width / 2 + .9f));
            var model = Asset("traffic-signal", pole, Mathf.Atan2(-forward.X, -forward.Z));
            // Keep all aspects and timing active. Beyond this range a lamp is subpixel at 1080p.
            foreach(var mesh in model.FindChildren("*","MeshInstance3D",true,false).Cast<MeshInstance3D>())
                mesh.VisibilityRangeEnd=450;
            _signalPoles.Add(pole);
            foreach (string color in new[] { "Red", "Amber", "Green" })
                lamps.Add((MeshInstance3D)model.FindChild("Lamp" + color, true, false));
        }
        _signals.Add(new TrafficSignal { Name = name, Stop = stop, Forward = forward, Width = width,
            Offset = offset, SideRoad = sideRoad, Lamps = lamps.ToArray() });
        Stripe(stop - right * width / 4, forward, width / 2 - .3f, .35f, "e3dfc9");
        // Short crossing boundary studs beyond the stop line; leave the junction surface clear.
        for (float x = -width / 2 + .5f; x <= width / 2 - .5f; x += 1)
            foreach (float ahead in new[] { 2.5f, 5.5f })
            {
                var p=stop+forward*ahead+right*x;
                if(!PaintOnRoad(p,forward,.3f,.3f))continue;
                Stripe(p,forward,.3f,.3f,"e3dfc9");
                if(SelfTest)_crossingStudChecks.Add((p,forward));
            }
    }

    private Vector3 SignalKerb(Vector3 target)
    {
        bool Clear(Vector3 p)
        {
            var flat = new Vector2(p.X,p.Z);
            return Map.ClearOfRoads(p,.35f) && _signalPoles.All(other=>other.DistanceSquaredTo(p)>9) &&
                !_lots.Any(l=>l.Bounds.Grow(.4f).HasPoint(flat) &&
                    (Geometry2D.IsPointInPolygon(flat,l.Polygon) || Enumerable.Range(0,l.Polygon.Length).Any(i=>
                        Geometry2D.GetClosestPointToSegment(flat,l.Polygon[i],l.Polygon[(i+1)%l.Polygon.Length]).DistanceSquaredTo(flat)<.16f)));
        }
        if (Clear(target)) return target;
        // Skewed crossings and split centrelines can put a straight-line repeater in a lane.
        for (float radius=.5f; radius<=32; radius+=.5f)
            for (int direction=0; direction<16; direction++)
            {
                float angle=direction*Mathf.Tau/16;
                var p=target+new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*radius;
                if (Clear(p)) return p;
            }
        throw new InvalidOperationException("No clear signal kerb near " + target);
    }

    private void UpdateSignals()
    {
        foreach (var signal in _signals)
        {
            var aspect = SignalPhase(_signalClock + signal.Offset, signal.SideRoad);
            if (signal.Aspect == aspect) continue;
            signal.Aspect = aspect;
            for (int i = 0; i < signal.Lamps.Length; i++)
            {
                int color = i % 3;
                bool on = color == 0 ? signal.Aspect is SignalAspect.Red or SignalAspect.RedAmber :
                    color == 1 ? signal.Aspect is SignalAspect.Amber or SignalAspect.RedAmber : signal.Aspect == SignalAspect.Green;
                signal.Lamps[i].MaterialOverride = on ? _litLamps[color] : _darkLamp;
            }
        }
    }

    public (TrafficSignal? Signal, float Distance) NextSignal(Transform3D vehicle, float nose = 5.275f)
    {
        TrafficSignal? next = null;
        float distance = 95;
        foreach (var signal in _signals)
        {
            float d = signal.DistanceFrom(vehicle, nose);
            if (d < -.05f || d >= distance) continue;
            next = signal; distance = Math.Max(0, d);
        }
        return (next, distance);
    }

    private void CheckSignalCrossing(Transform3D before, Transform3D after)
    {
        foreach (var signal in _signals)
            if (signal.Aspect is SignalAspect.Red or SignalAspect.RedAmber &&
                float.IsFinite(signal.DistanceFrom(before, 5.275f)) && signal.DistanceFrom(before, 5.275f) > 0 &&
                signal.DistanceFrom(after, 5.275f) <= 0)
            {
                RedLightCrossings++;
                ShowNotice("Red light crossed — stop behind the white line next time");
            }
    }

    private bool TestSignalBrake()
    {
        var (signal, distance) = NextSignal(Bus.GlobalTransform);
        return signal != null && signal.Aspect != SignalAspect.Green && distance < Bus.Speed * Bus.Speed / 8 + 2;
    }

    private async System.Threading.Tasks.Task CheckTrafficSignals()
    {
        void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
        Check(_signals.Count == 48 && _signals.Select(s=>s.Name).Distinct().Count() == 14, "14 junctions must cover 48 road approaches");
        Check(_signals.Min(s=>s.Stop.X)<-430 && _signals.Max(s=>s.Stop.X)>410 && _signals.Min(s=>s.Stop.Z)<-1170,
            "signal coverage must reach Canton Road, Chatham Road and Jordan Road");
        foreach (var signal in _signals)
        {
            var road=Map.NearestStreet(signal.Stop);
            var carriageway=Map.Carriageway(signal.Stop,signal.Forward,road.Name);
            Check(carriageway.Center.DistanceTo(signal.Stop)<.5f, "stop line must follow its carriageway at " + signal.Name);
            int lanes=RoadMap.LanesPerDirection(signal.Width);
            for(int lane=0;lane<lanes;lane++)
            {
                var pose = new Transform3D(new Basis(Vector3.Up, Mathf.Atan2(-signal.Forward.X,-signal.Forward.Z)),
                    signal.Stop - signal.Forward*8.275f - signal.Forward.Cross(Vector3.Up)*(lane+.5f)*signal.Width/(lanes*2));
                Check(NextSignal(pose).Signal == signal, "every lane must see the correct approach at " + signal.Name);
            }
        }
        using var poleQuery=new PhysicsShapeQueryParameters3D {Shape=new BoxShape3D {Size=new(.3f,3.8f,.3f)},CollisionMask=1};
        var original=Bus.Position;bool priorStreamingCheck=_buildingStreamingCheck;_buildingStreamingCheck=true;
        Vector3? lastProbe=null;
        try
        {
            foreach(var pole in _signals.SelectMany(s=>s.Lamps.Where((_,i)=>i%3==0)).Select(l=>l.GetParent<Node3D>()))
            {
                Check(Map.ClearOfRoads(pole.GlobalPosition,.3f), "signal pole must stay off the road");
                if(lastProbe==null || lastProbe.Value.DistanceSquaredTo(pole.GlobalPosition)>400)
                {
                    if(PrepareBuildingProbe(pole.GlobalPosition))await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
                    lastProbe=pole.GlobalPosition;
                }
                poleQuery.Transform=new(Basis.Identity,pole.GlobalPosition+Vector3.Up*2);
                Check(GetWorld3D().DirectSpaceState.IntersectShape(poleQuery,1).Count==0,"signal pole intersects a building at " + pole.GlobalPosition);
            }
        }
        finally
        {
            try { PrepareWorldAt(original);await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame); }
            finally { _buildingStreamingCheck=priorStreamingCheck; }
        }
        for (float t = 0; t < 108; t += .25f)
        {
            var main = SignalPhase(t, false); var side = SignalPhase(t, true);
            Check(main != SignalAspect.Green || side == SignalAspect.Red, "conflicting main green");
            Check(side != SignalAspect.Green || main == SignalAspect.Red, "conflicting side green");
        }
        Check(SignalPhase(24, false) == SignalAspect.Amber && SignalPhase(27, false) == SignalAspect.Red &&
            SignalPhase(52, false) == SignalAspect.RedAmber && SignalPhase(54, false) == SignalAspect.Green,
            "Hong Kong signal sequence boundaries");
        SetPhysicsProcess(false); Bus.SetPaused(true);
        var savedTraffic = _traffic.Select(t=>t.Distance).ToArray();
        float clock = _signalClock;
        _signalClock = 30; UpdateSignals();
        var north = _signals[0];
        var right = north.Forward.Cross(Vector3.Up);
        var before = new Transform3D(new Basis(Vector3.Up, Mathf.Atan2(-north.Forward.X, -north.Forward.Z)),
            north.Stop - north.Forward * 5.575f - right * 7.3f);
        var after = before.Translated(north.Forward * .6f);
        int violations = RedLightCrossings;
        CheckSignalCrossing(before, after);
        CheckSignalCrossing(after, after.Translated(north.Forward));
        Check(RedLightCrossings == violations + 1, "red crossing counted once at the front bumper");
        CheckSignalCrossing(before.Translated(right * 14), after.Translated(right * 14));
        Check(RedLightCrossings == violations + 1, "opposite lane must not count");
        Bus.ResetAt(after.Origin, 0);
        Check(RedLightCrossings == violations + 1, "reset must not count as crossing");
        _signalClock = 0; UpdateSignals(); CheckSignalCrossing(before, after);
        Check(RedLightCrossings == violations + 1, "green crossing must not count");
        _signalClock = 53; UpdateSignals(); CheckSignalCrossing(before, after);
        Check(RedLightCrossings == violations + 2, "red and amber still means stop");
        Check(north.Lamps[0].MaterialOverride == _litLamps[0] && north.Lamps[1].MaterialOverride == _litLamps[1] &&
            north.Lamps[2].MaterialOverride == _darkLamp, "red and amber lens materials");
        RedLightCrossings = violations;
        Check(_traffic.Count==30 && _traffic.Count(t=>t.Direction>0)==10 &&
            _traffic.Select(t=>t.Lane).Distinct().Count()==3,"Nathan Road must carry 30 vehicles across three lanes");
        foreach(var lane in _traffic.GroupBy(t=>t.Lane))
        {
            Check(lane.Select(t=>t.Kind).Distinct().Count()==5,"each lane must carry all five vehicle types");
            // Straddle each 5 m road sample with one tick. Route distance alone can hide a backwards jump.
            var vehicle=lane.First();
            float step=vehicle.Speed/60,halfStep=vehicle.Direction*step/2;
            for(float station=15;station<Map.Length-TrafficEndMargin;station+=5)
            {
                var start=TrafficPose(vehicle,station-halfStep);
                var motion=TrafficPose(vehicle,station+halfStep).Origin-start.Origin;
                Check(motion.Dot(-start.Basis.Z)>0 && motion.Length()<1.5f*step,
                    $"traffic jumped on lane {lane.Key} at {station} m: {motion}");
            }
        }
        // A bus close behind must not block a car moving away through the Granville bend.
        foreach(var vehicle in _traffic)PlaceVehicle(vehicle,vehicle.Spawn);
        var car=_traffic.First(t=>t.Lane==7.35f && t.Kind==TrafficKind.Car);
        PlaceVehicle(car,500.05f);
        var poseBefore=car.Body.Transform;
        Bus.ResetAt(poseBefore.Origin+poseBefore.Basis.Z*(car.HalfLength+5.275f+.3f),poseBefore.Basis.GetEuler().Y);
        await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
        _signalClock=0;UpdateSignals();
        _PhysicsProcess(1.0/60);
        Check((car.Body.Position-poseBefore.Origin).Dot(-poseBefore.Basis.Z)>0,"following bus blocked the car at Granville");
        GD.Print("ANTILA_TRAFFIC_MOTION_OK: forward travel across road samples in all three lanes and close follower at Granville");
        Bus.ResetAt(Map.At(22, -7.3f), Map.Heading(22));
        foreach(var vehicle in _traffic)PlaceVehicle(vehicle,vehicle.Spawn);
        var lead = _traffic.Single(t=>t.Lane==7.35f && t.Kind==TrafficKind.DoubleDecker);
        var follower = _traffic.Single(t=>t.Leader==lead);
        PlaceVehicle(follower,410);
        var northbound = _traffic.Single(t=>t.Direction>0 && t.Kind==TrafficKind.DoubleDecker);
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        _signalClock = 30; UpdateSignals();
        // Let Jolt refresh static body positions before a follower reaches the leader's previous pose.
        async System.Threading.Tasks.Task AdvanceTraffic(int ticks)
        {
            for(int i=0;i<ticks;i++)
            {
                _PhysicsProcess(1.0/60);
                if(i%10==9)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
            }
        }
        await AdvanceTraffic(600);
        float stopped = lead.Distance;
        Check(stopped < 375 && stopped > 368, "bus must approach and stop before red line");
        Check(Mathf.Abs(_signals[1].DistanceFrom(lead.Body.Transform, lead.HalfLength) - 1.2f) < .03f, "bus front clearance at stop line");
        Check(Mathf.Abs(follower.Distance-stopped-follower.QueueSpacing)<.03f,"following minibus must leave a gap in the queue");
        Check(Mathf.Abs(north.DistanceFrom(northbound.Body.Transform,northbound.HalfLength)-1.2f)<.03f,"northbound bus must stop at its own line");
        float northStopped=northbound.Distance;
        await AdvanceTraffic(60);
        Check(Mathf.Abs(lead.Distance - stopped) < .001f, "red bus must remain stopped");
        _signalClock = 52; UpdateSignals();
        await AdvanceTraffic(60);
        Check(Mathf.Abs(lead.Distance - stopped) < .001f, "bus must wait through red and amber");
        _signalClock = 0; UpdateSignals();
        await AdvanceTraffic(120);
        Check(stopped - lead.Distance > 12, "bus must resume on green");
        Check(stopped+follower.QueueSpacing-follower.Distance>6 && follower.Distance-lead.Distance>follower.QueueSpacing+4,
            "following minibus must restart and open a moving gap");
        Check(northbound.Distance-northStopped>14,"northbound bus must resume on green");
        foreach (string gate in new[] { "pause", "map", "complete" })
        {
            Paused = gate == "pause"; MapOpen = gate == "map"; Complete = gate == "complete";
            float heldClock = _signalClock; var heldVehicle = lead.Body.Position;
            _PhysicsProcess(10);
            Check(_signalClock == heldClock && lead.Body.Position == heldVehicle, gate + " must freeze signals and traffic");
        }
        Paused = MapOpen = Complete = false;
        for (int i = 0; i < savedTraffic.Length; i++)PlaceVehicle(_traffic[i],savedTraffic[i]);
        _signalClock = clock; UpdateSignals();
        SetPhysicsProcess(true); Bus.SetPaused(false);
        NoticeTime = 0;
        GD.Print("ANTILA_SIGNALS_OK: 14 junctions / 48 approaches; road alignment and direction; safe phases; red/red-amber crossings; reset/lane rejection; bidirectional bus stops, queue spacing and green restart; pause/map/completion freeze");
    }

    private async void CaptureSignals()
    {
        SelfTest = true;
        SetPhysicsProcess(false); Bus.SetPaused(true);
        Bus.ResetAt(Map.At(322, -7.3f), Map.Heading(322));
        StopIndex = 1; Passengers = 8;
        SetCab(true); NoticeTime = 0;
        await ToSignal(GetTree().CreateTimer(2), SceneTreeTimer.SignalName.Timeout);
        foreach (var (name, time) in new[] { ("red", 35f), ("red-amber", 53f), ("green", 5f), ("amber", 25f) })
        {
            _signalClock = time; UpdateSignals(); Hud.QueueRedraw();
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            GetViewport().GetTexture().GetImage().SavePng(ProjectSettings.GlobalizePath($"res://evidence/signal-{name}.png"));
        }
        SetProcess(false); SetCab(false); Hud.Visible = false;
        _signalClock = 35; UpdateSignals();
        Bus.Model.Visible = false;
        Camera.Position = Map.At(323, -7) + Vector3.Up * 3.2f;
        Camera.LookAt(Map.At(343, -10) + Vector3.Up * 2.7f);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng(ProjectSettings.GlobalizePath("res://evidence/signal-junction.png"));
        foreach (var (file, signal) in new[] {
            ("peking", _signals.First(s=>s.Name=="Peking Road" && !s.SideRoad && s.Forward.Z<0)),
            ("canton", _signals.First(s=>s.Name=="Canton / Haiphong" && s.SideRoad)),
            ("chatham", _signals.First(s=>s.Name=="Chatham / Granville" && s.SideRoad && s.Forward.X>0)),
            ("jordan", _signals.First(s=>s.Name=="Jordan / Nathan" && !s.SideRoad && s.Forward.Z<0)) })
        {
            _signalClock=Mathf.PosMod((signal.SideRoad?5:35)-signal.Offset,54); UpdateSignals();
            Camera.Position=signal.Stop-signal.Forward*15-signal.Forward.Cross(Vector3.Up)*signal.Width/4+Vector3.Up*3.2f;
            Camera.LookAt(signal.Stop+signal.Forward*14+Vector3.Up*2.7f);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            GetViewport().GetTexture().GetImage().SavePng(ProjectSettings.GlobalizePath($"res://evidence/signal-{file}.png"));
        }
        Bus.ResetAt(Map.At(22,-7.3f),Map.Heading(22));
        Camera.Position=Map.At(28,-.5f)+Vector3.Up*3.5f;
        Camera.LookAt(Map.At(59,5.5f)+Vector3.Up*1.9f);
        Camera.Fov=32;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng(ProjectSettings.GlobalizePath("res://evidence/nathan-traffic.png"));
        GD.Print("ANTILA_SIGNAL_CAPTURE_OK: four aspects, Haiphong, Peking, Canton, Chatham and Jordan junctions, Nathan Road traffic");
        QuitGame();
    }
}
