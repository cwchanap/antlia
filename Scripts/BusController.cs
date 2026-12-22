using Godot;
using System;
using System.Collections.Generic;

public partial class BusController : CharacterBody3D
{
    public float Speed { get; private set; }
    public float Steering { get; private set; }
    public bool DoorsOpen { get; private set; }
    // The service request ends on close, but the plug doors still have to slide and seat.
    public bool DoorsFullyOpen => DoorsOpen && _doorAmount>=1;
    public bool DoorInterlock => DoorsOpen || _doorAmount>0;
    public string DoorStatus => DoorsOpen?"DOORS OPEN":DoorInterlock?"DOORS CLOSING":"DOORS CLOSED";
    public bool Braking { get; private set; }
    public bool Reverse { get; private set; }
    public int Collisions { get; private set; }
    // Keep centimetre-scale steps accurate after hundreds of kilometres.
    public double DistanceDriven { get; private set; }
    public float Kmh => Mathf.Abs(Speed) * 3.6f;
    public Node3D Model = null!;
    public Action<string>? Notify;
    public Action<Transform3D, Transform3D>? Moved;
    public Action<Vector3>? BeforeReset;
    public Action? BeforePhysics;
    public bool AutomaticTest;
    public float TestThrottle, TestBrake, TestSteer;
    private float _collisionCooldown;
    private readonly KinematicCollision3D _steeringHit = new();
    private readonly Dictionary<string, AudioStreamPlayer> _audio = new();
    private bool _brakeArmed;
    public bool CabAudio;
    private readonly List<(Node3D Node,Basis Initial)> _wheels = new();
    private float _wheelAngle;
    private readonly List<(Node3D Node, Vector3 Closed)> _doors = new();
    private float _doorAmount;

    public override void _Ready()
    {
        Name = "Bus";
        CollisionLayer = 2;
        CollisionMask = 1;
        FloorSnapLength = .4f;
        AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(2.48f, 4.2f, 10.55f) }, Position = new(0, 2.12f, 0) });
        Model = GD.Load<PackedScene>("res://Assets/Models/bus.glb").Instantiate<Node3D>();
        AddChild(Model);
        foreach (var node in Model.FindChildren("Wheel_*", "Node3D", true, false))
        {
            var wheel=(Node3D)node;
            _wheels.Add((wheel,wheel.Basis));
        }
        foreach (var node in Model.FindChildren("Door_*", "Node3D", true, false))
            _doors.Add(((Node3D)node,((Node3D)node).Position));
        foreach(var (name,volume,loop) in new[]{("engine",-14f,true),("rolling",-60f,true),("city",-18f,true),
            ("door-open",-9f,false),("door-close",-9f,false),("air-brake",-10f,false),
            ("horn",-8f,false),("stop-bell",-10f,false),("contact",-8f,false)})
        {
            var sound=GD.Load<AudioStreamWav>($"res://Assets/Audio/{name}.wav");
            sound.LoopMode=loop?AudioStreamWav.LoopModeEnum.Forward:AudioStreamWav.LoopModeEnum.Disabled;
            sound.LoopEnd=(int)Math.Round(sound.GetLength()*sound.MixRate);
            var player=new AudioStreamPlayer {Name="Audio_"+name,Stream=sound,VolumeDb=volume};
            AddChild(player);_audio[name]=player;
            if(loop)player.Play();
        }
        var music=GD.Load<AudioStreamOggVorbis>("res://Assets/Audio/kowloon-drive.ogg");
        music.Loop=true;
        var musicPlayer=new AudioStreamPlayer {Name="Audio_music",Stream=music,VolumeDb=-16};
        AddChild(musicPlayer);_audio["music"]=musicPlayer;musicPlayer.Play();
    }

    // Hong Kong law caps a bus at 70 km/h even where the posting is higher (Road Traffic Ordinance
    // s.40(5)). LegacyCeiling is the old ~52 km/h cap: acceleration below it is unchanged, and the
    // bus tapers to a slower rate above it rather than keeping full acceleration all the way up.
    public const float TopSpeed = 70f / 3.6f;
    private const float LegacyCeiling = 14.4f, BaseAccel = 1.7f, TaperAccel = .5f;

    public static float IntegrateSpeed(float speed, float throttle, float brake, bool reverse, bool doorsOpen, float dt)
    {
        if (doorsOpen) return Mathf.MoveToward(speed, 0, 8 * dt);
        if (brake > 0) return Mathf.MoveToward(speed, 0, 5.5f * brake * dt);
        if (throttle > 0)
        {
            if (reverse) return Mathf.MoveToward(speed, -3.5f, BaseAccel * throttle * dt);
            return Mathf.MoveToward(speed, TopSpeed, (speed < LegacyCeiling ? BaseAccel : TaperAccel) * throttle * dt);
        }
        return Mathf.MoveToward(speed, 0, .27f * dt);
    }

    // This extra query layer marks continuous road profiles. Ordinary collision
    // still uses layer 1, so a wall or podium cannot set the road pitch.
    internal const uint GradeSurface=1u<<2;
    private readonly PhysicsRayQueryParameters3D _gradeRay=new() {CollisionMask=GradeSurface};

    private float? RoadPitch(Vector3 forward)
    {
        // A single contact normal can alternate between the nose and tail on
        // a crest. Measure the chord just inside the 10.55 m collision box.
        const float span=4.5f;
        var space=GetWorld3D().DirectSpaceState;
        float? Height(Vector3 at)
        {
            _gradeRay.From=at+Vector3.Up;
            _gradeRay.To=at-Vector3.Up;
            using var hit=space.IntersectRay(_gradeRay);
            return hit.Count==0?null:hit["position"].AsVector3().Y;
        }
        return Height(GlobalPosition+forward*span) is float front && Height(GlobalPosition-forward*span) is float rear
            ?Mathf.Atan2(front-rear,span*2):null;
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
        Speed = IntegrateSpeed(Speed, throttle, brake, Reverse, DoorInterlock, dt);
        if(Mathf.Abs(Speed)>2)_brakeArmed=true;
        if(_brakeArmed && Mathf.Abs(Speed)<.3f && brake>0)
        {
            Sound("air-brake");_brakeArmed=false;
        }
        Steering = Mathf.MoveToward(Steering, steer * Mathf.DegToRad(32), dt * 1.0f);
        // ponytail: kinematic bicycle model; add suspension/weight transfer when handling needs it.
        float yaw = Speed / 6.0f * Mathf.Tan(Steering) * dt;
        // Test the full body rotation so a stopped bus cannot steer through a wall.
        var prior = Rotation;
        var flatForward=new Vector3(-Mathf.Sin(Rotation.Y),0,-Mathf.Cos(Rotation.Y));
        // Follow the floor grade so the long bus nose cannot catch a rising road triangle.
        float? grade=IsOnFloor()?RoadPitch(flatForward):null;
        float pitch=grade??(IsOnFloor()?Mathf.Asin(flatForward.Slide(GetFloorNormal()).Normalized().Y):Rotation.X);
        Rotation=new(pitch,Rotation.Y+yaw,0);
        if (TestMove(GlobalTransform, -GlobalBasis.Z * Speed * dt, _steeringHit, .01f) && Mathf.Abs(_steeringHit.GetNormal().Y)<.6f)
            Rotation = prior;
        var forward = -GlobalBasis.Z;
        Velocity = (IsOnFloor()?forward:flatForward) * Speed + Vector3.Up * (IsOnFloor() ? -.4f : Velocity.Y - 20 * dt);
        var before = GlobalPosition;
        MoveAndSlide();
        // Uphill velocity can disable automatic snapping even at a gentle crest.
        if(grade.HasValue && !IsOnFloor())ApplyFloorSnap();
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
                Notify?.Invoke("Contact — brake and give yourself more room");
            }
            Speed = 0;
            break;
        }
        // The bus moves along local -Z. The top of each tyre must travel in that direction.
        // Rebuild from the imported axes so long drives cannot accumulate hub tilt.
        _wheelAngle=(_wheelAngle-Speed/.54f*dt)%Mathf.Tau;
        var roll=new Basis(Vector3.Right,_wheelAngle);
        foreach(var (wheel,rest) in _wheels)wheel.Basis=roll*rest;
        bool wasClosing = !DoorsOpen && DoorInterlock;
        _doorAmount = Mathf.MoveToward(_doorAmount, DoorsOpen?1:0, dt*1.6f);
        foreach (var (node,closed) in _doors)
            node.Position=closed+DoorOffset(node,_doorAmount);
        if(wasClosing && !DoorInterlock)Notify?.Invoke("Doors closed — ready to depart");
        float blend=1-Mathf.Exp(-4*dt);
        var engine=_audio["engine"];
        // ponytail: one pitched engine loop; add RPM layers with a simulated gearbox.
        engine.PitchScale=Mathf.Lerp(engine.PitchScale,.85f+Kmh/95+throttle*.18f,blend);
        engine.VolumeDb=Mathf.Lerp(engine.VolumeDb,-14+throttle*5-(CabAudio?2:0),blend);
        _audio["rolling"].VolumeDb=Mathf.Lerp(_audio["rolling"].VolumeDb,
            Mathf.Lerp(-60,-12,Mathf.Clamp(Kmh/40,0,1)),blend);
        _audio["city"].VolumeDb=CabAudio?(DoorsOpen?-18:-24):-18;
        _audio["music"].VolumeDb=Mathf.Lerp(_audio["music"].VolumeDb,
            DoorsOpen || _audio["stop-bell"].Playing?-22:-16,blend);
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
        if (Mathf.Abs(Speed) > .15f)
        {
            Notify?.Invoke("Stop completely before opening the doors");
            return false;
        }
        DoorsOpen = !DoorsOpen;
        Speed = 0;
        _audio["door-open"].Stop();_audio["door-close"].Stop();
        Sound(DoorsOpen?"door-open":"door-close");
        Notify?.Invoke(DoorsOpen ? "Doors open — parking brake engaged" :
            DoorInterlock ? "Doors closing — parking brake engaged" : "Doors closed — ready to depart");
        return true;
    }

    public void ToggleReverse()
    {
        if (Kmh > .5f) { Notify?.Invoke("Stop before changing gear"); return; }
        Reverse = !Reverse;
        Notify?.Invoke(Reverse ? "Reverse selected — check behind you" : "Drive selected");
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
        Braking = false;
        Reverse = false;
        _brakeArmed=false;
        _doorAmount=0;
        foreach(var (node,closed) in _doors)node.Position=closed;
        foreach(var (name,player) in _audio)
            if(name is not ("engine" or "rolling" or "city" or "music"))player.Stop();
    }
}
