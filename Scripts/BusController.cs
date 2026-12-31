using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class BusController : CharacterBody3D
{
    public float Speed { get; private set; }
    internal void StageSpeed(float kmh) => Speed = kmh / 3.6f; // for checks and captures
    public float Steering { get; private set; }
    public bool DoorsOpen { get; private set; }
    // The service request ends on close, but the plug doors still have to slide and seat.
    public bool DoorsFullyOpen => DoorsOpen && _doorAmount>=1;
    public bool DoorInterlock => DoorsOpen || _doorAmount>0;
    public string DoorStatus => DoorsOpen?"DOORS OPEN":DoorInterlock?"DOORS CLOSING":"DOORS CLOSED";
    public bool Braking { get; private set; }
    public bool Reverse { get; private set; }
    public int Collisions { get; internal set; }
    // Keep centimetre-scale steps accurate after hundreds of kilometres.
    public double DistanceDriven { get; internal set; }
    public float Kmh => Mathf.Abs(Speed) * 3.6f;
    public bool Stopped => Mathf.Abs(Speed) <= .15f; // slow enough for the doors and the gear
    // The vehicle being driven. Coach is the fitted double-decker, which stays built while another
    // vehicle is in use; Model is whichever one is on the road.
    public VehicleProfile Profile { get; private set; } = VehicleProfile.Bus;
    public float Nose => Profile.Nose;
    public Node3D Coach = null!;
    public Node3D Model = null!;
    public Action<string,string>? Notify; // label and icon
    public Action<Transform3D, Transform3D>? Moved;
    public Action<Vector3>? BeforeReset;
    public Action? BeforePhysics;
    public bool AutomaticTest;
    public float TestThrottle, TestBrake, TestSteer;
    public bool Held; // brought to a stop and kept there, as open doors do
    private float _collisionCooldown;
    private readonly KinematicCollision3D _steeringHit = new();
    private readonly Dictionary<string, AudioStreamPlayer> _audio = new();
    private bool _brakeArmed;
    public bool CabAudio;
    private readonly Dictionary<VehicleProfile,(Node3D Node,(Node3D Node,Basis Initial)[] Wheels,(Node3D Node,Vector3 Closed)[] Doors)> _models = new();
    private (Node3D Node,Basis Initial)[] _wheels = [];
    private readonly BoxShape3D _box = new();
    private CollisionShape3D _collider = null!;
    private float _wheelAngle;
    private (Node3D Node,Vector3 Closed)[] _doors = [];
    private float _doorAmount;

    public override void _Ready()
    {
        Name = "Bus";
        CollisionLayer = 2;
        CollisionMask = 1;
        FloorSnapLength = .4f;
        _collider=new CollisionShape3D { Shape = _box };
        AddChild(_collider);
        Coach = Model = Load("bus");
        // Every vehicle is built here, so choosing one later only toggles which is shown.
        foreach (var vehicle in VehicleProfile.All)
        {
            var model = vehicle.Coach ? Coach : vehicle.Placeholder ? Stretched(vehicle) : Load(vehicle.Model);
            AddChild(model);
            Node3D[] Parts(string pattern) => model.FindChildren(pattern, "Node3D", true, false).Cast<Node3D>().ToArray();
            _models[vehicle]=(model,Parts("Wheel_*").Select(n => (n, n.Basis)).ToArray(),Parts("Door_*").Select(n => (n, n.Position)).ToArray());
        }
        foreach(var (name,volume,loop) in new[]{("engine",-14f,true),("rolling",-60f,true),("city",-18f,true),
            ("door-open",-9f,false),("door-close",-9f,false),("air-brake",-10f,false),
            ("horn",-8f,false),("stop-bell",-10f,false),("contact",-8f,false)})
        {
            var player=new AudioStreamPlayer {Name="Audio_"+name,Stream=Wav(name,loop),VolumeDb=volume};
            AddChild(player);_audio[name]=player;
            if(loop)player.Play();
        }
        var music=GD.Load<AudioStreamOggVorbis>("res://Assets/Audio/kowloon-drive.ogg");
        music.Loop=true;
        var musicPlayer=new AudioStreamPlayer {Name="Audio_music",Stream=music,VolumeDb=-16};
        AddChild(musicPlayer);_audio["music"]=musicPlayer;musicPlayer.Play();
        Apply(VehicleProfile.Bus);
    }

    // Swaps the vehicle on this body. Callers follow it with ResetAt, so no motion or door state carries over.
    public void Apply(VehicleProfile vehicle)
    {
        var (model,wheels,doors)=_models[vehicle];
        bool shown=Model.Visible; // the cab view hides the vehicle
        foreach(var other in _models.Values)other.Node.Visible=false;
        model.Visible=shown;
        Model=model;_wheels=wheels;_doors=doors;Profile=vehicle;
        _box.Size=vehicle.Body;
        _collider.Position=new(0,vehicle.Body.Y/2+.02f,0);
        var engine=_audio["engine"];
        if(engine.Stream.ResourcePath!=$"res://Assets/Audio/{vehicle.EngineAudio}.wav")
        {
            engine.Stream=Wav(vehicle.EngineAudio,true);engine.Play();
        }
    }

    private static AudioStreamWav Wav(string name,bool loop)
    {
        var sound=GD.Load<AudioStreamWav>($"res://Assets/Audio/{name}.wav");
        sound.LoopMode=loop?AudioStreamWav.LoopModeEnum.Forward:AudioStreamWav.LoopModeEnum.Disabled;
        sound.LoopEnd=(int)Math.Round(sound.GetLength()*sound.MixRate);
        return sound;
    }

    internal static Node3D Load(string model) => GD.Load<PackedScene>($"res://Assets/Models/{model}.glb").Instantiate<Node3D>();

    // Stretches a stand-in model to the vehicle's body size, centred and standing on the ground.
    private static Node3D Stretched(VehicleProfile vehicle)
    {
        var root=new Node3D {Name="Model_"+vehicle.Name.Replace(" ",""),Visible=false};
        var asset=Load(vehicle.Model);
        root.AddChild(asset);
        var points=new List<Vector3>();
        foreach(var part in asset.FindChildren("*","MeshInstance3D",true,false).Cast<MeshInstance3D>())
        {
            var place=part.Transform;
            for(var node=part.GetParent();node!=root;node=node.GetParent())
                if(node is Node3D parent)place=parent.Transform*place;
            if(vehicle.TrimAbove>0)part.Mesh=Trimmed(part.Mesh,place,vehicle.TrimAbove);
            points.AddRange(part.Mesh.GetFaces().Select(point=>place*point));
            if(vehicle.Paint is not Color paint)continue;
            for(int surface=0;surface<part.Mesh.GetSurfaceCount();surface++)
                if(part.Mesh.SurfaceGetMaterial(surface) is BaseMaterial3D enamel && enamel.ResourceName.Contains("vermilion"))
                {
                    // Override a copy: the parked and ambient taxis share the imported material.
                    var tinted=(BaseMaterial3D)enamel.Duplicate();
                    tinted.AlbedoColor=paint;
                    part.SetSurfaceOverrideMaterial(surface,tinted);
                }
        }
        var bounds=points.Aggregate(new Aabb(points[0],Vector3.Zero),(box,point)=>box.Expand(point));
        var scale=vehicle.Body/bounds.Size;
        var centre=bounds.GetCenter();
        asset.Scale=scale;
        asset.Position=-new Vector3(centre.X,bounds.Position.Y,centre.Z)*scale;
        return root;
    }

    // The stand-in is one merged mesh, so its roof sign can only come off by height.
    private static ArrayMesh Trimmed(Mesh source,Transform3D place,float height)
    {
        var result=new ArrayMesh();
        for(int surface=0;surface<source.GetSurfaceCount();surface++)
        {
            var arrays=source.SurfaceGetArrays(surface);
            var vertices=arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var indices=arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            if(indices.Length==0)indices=Enumerable.Range(0,vertices.Length).ToArray();
            var kept=indices.Chunk(3).Where(face=>face.Any(i=>(place*vertices[i]).Y<=height)).SelectMany(face=>face).ToArray();
            if(kept.Length==0)continue;
            arrays[(int)Mesh.ArrayType.Index]=kept;
            result.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles,arrays);
            result.SurfaceSetMaterial(result.GetSurfaceCount()-1,source.SurfaceGetMaterial(surface));
        }
        return result;
    }

    public static float IntegrateSpeed(VehicleProfile vehicle, float speed, float throttle, float brake, bool reverse, bool doorsOpen, float dt)
    {
        if (doorsOpen) return Mathf.MoveToward(speed, 0, 8 * dt);
        if (brake > 0) return Mathf.MoveToward(speed, 0, vehicle.Braking * brake * dt);
        if (throttle > 0)
        {
            if (reverse) return Mathf.MoveToward(speed, -3.5f, vehicle.Accel * throttle * dt);
            return Mathf.MoveToward(speed, vehicle.TopSpeed, (speed < vehicle.Knee ? vehicle.Accel : vehicle.Taper) * throttle * dt);
        }
        return Mathf.MoveToward(speed, 0, .27f * dt);
    }

    private static readonly float FullLock = Mathf.DegToRad(32);
    // tan(lock) <= grip * wheelbase / v^2 holds lateral acceleration at or below grip. The bus has
    // unlimited grip here, so it keeps the full lock at every speed.
    public static float SteeringLock(VehicleProfile vehicle, float speed) =>
        Mathf.Min(FullLock, Mathf.Atan(vehicle.Grip * vehicle.Wheelbase / (speed * speed)));

    // This extra query layer marks every road with a surface of its own: raised roads, hill roads and tunnels.
    // Ordinary collision still uses layer 1, so a wall or podium cannot set the road pitch.
    internal const uint GradeSurface=1u<<2;
    // The ground: the hills, and the flat city, which ends in open edges where a ramp comes up through it.
    internal const uint GroundSurface=1u<<3;
    private readonly PhysicsRayQueryParameters3D _gradeRay=new();

    private float? RoadPitch(Vector3 forward)
    {
        // A single contact normal can alternate between the nose and tail on
        // a crest. Measure the chord just inside the collision box.
        float span=Profile.PitchSpan;
        var space=GetWorld3D().DirectSpaceState;
        float? Height(Vector3 at,uint surface=GradeSurface)
        {
            _gradeRay.CollisionMask=surface;
            _gradeRay.From=at+Vector3.Up;
            _gradeRay.To=at-Vector3.Up;
            using var hit=space.IntersectRay(_gradeRay);
            return hit.Count==0?null:hit["position"].AsVector3().Y;
        }
        Vector3 nose=GlobalPosition+forward*span,tail=GlobalPosition-forward*span;
        float? front=Height(nose),rear=Height(tail);
        if(front==null || rear==null)
        {
            // An end off the raised roads stands on the ground, as at the foot of a ramp. The contact normal would not
            // do there: where a vehicle on flat ground meets the edge of a road, it can lean by 45 degrees. An end can
            // also hang over a kerb, where the ground lies well off the road under its axle, or off the line from the
            // other end through the middle. Then that line carries on.
            float? middle=Height(GlobalPosition);
            float axle=Profile.Wheelbase/2;
            float? End(Vector3 at,float? other)
            {
                float? onward=2*middle-other,wheel=Height(GlobalPosition+(at-GlobalPosition).Normalized()*axle);
                bool Meets(float ground,float? road,float reach)=>road==null || Mathf.Abs(ground-road.Value)<reach*.1f;
                return Height(at,GroundSurface) is float ground && Meets(ground,onward,span) && Meets(ground,wheel,span-axle)?ground:onward;
            }
            (front,rear)=(front??End(nose,rear),rear??End(tail,front));
        }
        return front is float high && rear is float low?Mathf.Atan2(high-low,span*2):null;
    }

    // Each road is its own thin strip. Where two overlap at a junction or merge, one can sit a little proud of the
    // other, or of a pitched bus's nose. Its open edge would stop the bus dead, or throw it up where the contact leans
    // less. Roads and the ground are not walls: ride over an edge no higher than this above the underside.
    private const float MaxRoadLip=.35f;
    private float RoadLip(Transform3D from)
    {
        float lip=0;
        for(int i=0;i<GetSlideCollisionCount();i++)
        {
            var hit=GetSlideCollision(i);
            Vector3 normal=hit.GetNormal(),at=hit.GetPosition();
            if(normal.Y is >.9999f or <-.6f || hit.GetCollider() is not CollisionObject3D surface ||
                (surface.CollisionLayer&(GradeSurface|GroundSurface))==0)continue;
            float height=(from.AffineInverse()*at).Y;
            if(height>MaxRoadLip)continue;
            // At an edge the contact leans away from the surface just behind it. On a slope both lean alike.
            var behind=at-new Vector3(normal.X,0,normal.Z).Normalized()*.05f;
            _gradeRay.CollisionMask=GradeSurface|GroundSurface;
            _gradeRay.From=behind+Vector3.Up*.3f;_gradeRay.To=behind-Vector3.Up*.1f;
            using var face=GetWorld3D().DirectSpaceState.IntersectRay(_gradeRay);
            if(face.Count>0 && face["normal"].AsVector3().Dot(normal)<.999f)lip=Mathf.Max(lip,Mathf.Max(height,0)+.02f);
        }
        return lip;
    }

    public override void _PhysicsProcess(double delta)
    {
        BeforePhysics?.Invoke();
        var beforeMove = GlobalTransform;
        float dt = (float)delta;
        _collisionCooldown -= dt;
        float throttle = AutomaticTest ? TestThrottle : Input.GetActionStrength("accelerate");
        float brake = AutomaticTest ? TestBrake : Input.GetActionStrength("brake");
        float steer = AutomaticTest ? TestSteer : Input.GetAxis("steer_right", "steer_left");
        if (!AutomaticTest && Input.IsActionPressed("handbrake")) brake = 1;
        Braking=brake>.01f;
        Speed = IntegrateSpeed(Profile, Speed, throttle, brake, Reverse, DoorInterlock || Held, dt);
        if(Mathf.Abs(Speed)>2)_brakeArmed=true;
        if(Profile.Coach && _brakeArmed && Mathf.Abs(Speed)<.3f && brake>0)
        {
            Sound("air-brake");_brakeArmed=false;
        }
        // The wheel takes as long to reach a narrowed lock as a full one, so a tap stays a small correction.
        float wheelLock = SteeringLock(Profile, Speed);
        Steering = Mathf.Clamp(Mathf.MoveToward(Steering, steer * wheelLock, dt * (wheelLock / FullLock)), -wheelLock, wheelLock);
        // ponytail: kinematic bicycle model; add suspension/weight transfer when handling needs it.
        float yaw = Speed / Profile.Wheelbase * Mathf.Tan(Steering) * dt;
        // Test the full body rotation so a stopped bus cannot steer through a wall.
        var prior = Rotation;
        var flatForward=new Vector3(-Mathf.Sin(Rotation.Y),0,-Mathf.Cos(Rotation.Y));
        // Follow the floor grade so a long nose cannot catch a rising road triangle.
        float? grade=IsOnFloor()?RoadPitch(flatForward):null;
        float pitch=grade??(IsOnFloor() && GetFloorNormal().Y>.7f?Mathf.Asin(flatForward.Slide(GetFloorNormal()).Normalized().Y):Rotation.X);
        Rotation=new(pitch,Rotation.Y+yaw,0);
        if (TestMove(GlobalTransform, -GlobalBasis.Z * Speed * dt, _steeringHit, .01f) && Mathf.Abs(_steeringHit.GetNormal().Y)<.6f)
            Rotation = prior;
        var forward = -GlobalBasis.Z;
        Velocity = (IsOnFloor()?forward:flatForward) * Speed + Vector3.Up * (IsOnFloor() ? -.4f : Velocity.Y - 20 * dt);
        var before = GlobalPosition;
        var from = GlobalTransform;var velocity = Velocity;
        MoveAndSlide();
        float lip=RoadLip(from);
        if(lip>0)
        {
            // Redo the move from just above the edge; floor snapping settles the bus back onto it.
            GlobalTransform=from;Velocity=velocity;
            GlobalPosition+=Vector3.Up*lip;
            MoveAndSlide();
        }
        // Uphill velocity can disable automatic snapping even at a gentle crest.
        if(grade.HasValue && !IsOnFloor())ApplyFloorSnap();
        if(lip>0 && !IsOnFloor())
        {
            // The edge can lie just under the nose, where the contact leans almost like a wall. It carries the vehicle all the same.
            float slope=FloorMaxAngle;FloorMaxAngle=1.55f;
            ApplyFloorSnap();
            FloorMaxAngle=slope;
        }
        Moved?.Invoke(beforeMove, GlobalTransform);
        DistanceDriven += new Vector2(GlobalPosition.X - before.X, GlobalPosition.Z - before.Z).Length();
        for (int i = 0; i < GetSlideCollisionCount(); i++)
        {
            var hit = GetSlideCollision(i);
            if (Mathf.Abs(hit.GetNormal().Y) > .6f) continue;
            if (Mathf.Abs(Speed) > 1.5f && _collisionCooldown <= 0)
            {
                Collisions++;
                if(AutomaticTest)GD.Print($"ANTILA_TEST_CONTACT: at={GlobalPosition}, point={hit.GetPosition()}, normal={hit.GetNormal()}, collider={(hit.GetCollider() as Node)?.GetPath()}");
                _collisionCooldown = 2;
                Sound("contact");
                Notify?.Invoke("Contact","zap");
            }
            Speed = 0;
            break;
        }
        // The bus moves along local -Z. The top of each tyre must travel in that direction.
        // Rebuild from the imported axes so long drives cannot accumulate hub tilt.
        _wheelAngle=(_wheelAngle-Speed/Profile.WheelRadius*dt)%Mathf.Tau;
        var roll=new Basis(Vector3.Right,_wheelAngle);
        foreach(var (wheel,rest) in _wheels)wheel.Basis=roll*rest;
        _doorAmount = Mathf.MoveToward(_doorAmount, DoorsOpen?1:0, dt*1.6f);
        foreach (var (node,closed) in _doors)
            node.Position=closed+DoorOffset(node,_doorAmount);
        float blend=1-Mathf.Exp(-4*dt);
        var engine=_audio["engine"];
        // ponytail: one pitched engine loop; add RPM layers with a simulated gearbox.
        engine.PitchScale=Mathf.Lerp(engine.PitchScale,Profile.EnginePitch+Kmh/Profile.PitchKmh+throttle*.18f,blend);
        // Godot 4.6 retires playback bus data after two main frames. During
        // fast drives the mixer can still be reading it. Update between mixes.
        AudioServer.Lock();
        try
        {
            engine.VolumeDb=Mathf.Lerp(engine.VolumeDb,-14+throttle*5-(CabAudio?2:0),blend);
            _audio["rolling"].VolumeDb=Mathf.Lerp(_audio["rolling"].VolumeDb,
                Mathf.Lerp(-60,-12,Mathf.Clamp(Kmh/40,0,1)),blend);
            _audio["city"].VolumeDb=CabAudio?(DoorsOpen?-18:-24):-18;
            _audio["music"].VolumeDb=Mathf.Lerp(_audio["music"].VolumeDb,
                DoorsOpen || _audio["stop-bell"].Playing?-22:-16,blend);
        }
        finally {AudioServer.Unlock();}
    }

    // Plug doors pull clear of the coachwork before sliding along the wheel arches.
    private const float DoorPullFraction=.25f;
    private static Vector3 DoorOffset(Node3D node,float amount)
    {
        float outboard=Mathf.Min(1,amount/DoorPullFraction);
        float slide=Mathf.Max(0,(amount-DoorPullFraction)/(1-DoorPullFraction));
        return new(-.18f*outboard,0,(node.Name.ToString().Contains("_L")?1:-1)*.55f*slide);
    }

    internal IEnumerable<Aabb> DoorSweep()
    {
        // Both legs translate along one axis, so merging their endpoints covers every pose.
        foreach(var (node,closed) in _doors)
        {
            var bounds=((MeshInstance3D)node).GetAabb();
            Aabb At(float amount)=>new(bounds.Position+closed+DoorOffset(node,amount),bounds.Size);
            var outboard=At(DoorPullFraction);
            yield return At(0).Merge(outboard);
            yield return outboard.Merge(At(1));
        }
    }

    public bool ToggleDoors()
    {
        if (!Profile.Doors) return false;
        if (!Stopped)
        {
            Notify?.Invoke("Stop first","door-open");
            return false;
        }
        DoorsOpen = !DoorsOpen;
        Speed = 0;
        _audio["door-open"].Stop();_audio["door-close"].Stop();
        Sound(DoorsOpen?"door-open":"door-close");
        return true;
    }

    public void ToggleReverse()
    {
        if (!Stopped) { Notify?.Invoke("Stop first","arrow-up-down"); return; }
        Reverse = !Reverse;
        if(Reverse)Notify?.Invoke("Check behind you","arrow-up-down");
    }

    public void Sound(string name) => _audio[name].Play();

    public void Horn() => Sound("horn");

    public void SetPaused(bool paused)
    {
        SetPhysicsProcess(!paused);
        foreach(var player in _audio.Values)player.StreamPaused=paused;
    }

    public void StopAudio() { foreach(var player in _audio.Values)player.Stop(); }

    public void RestartAudio() { foreach(var name in new[]{"engine","rolling","city","music"})if(!_audio[name].Playing)_audio[name].Play(); }

    public override void _ExitTree() => StopAudio();

    public void ResetAt(Vector3 position, float heading)
    {
        BeforeReset?.Invoke(position);
        GlobalPosition = position + Vector3.Up * .1f;
        Rotation = new(0, heading, 0);
        Speed = 0;
        Steering = 0;
        Velocity = Vector3.Zero;
        DoorsOpen = false;
        Held = false;
        Braking = false;
        Reverse = false;
        _brakeArmed=false;
        _collisionCooldown=0;
        _doorAmount=0;
        foreach(var (node,closed) in _doors)node.Position=closed;
        foreach(var (name,player) in _audio)
            if(name is not ("engine" or "rolling" or "city" or "music"))player.Stop();
    }
}
