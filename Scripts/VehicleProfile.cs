using Godot;
using System;

[Flags] public enum DriveModes { Service=1, FreeDrive=2, TaxiShift=4 }

// Everything that differs between the drivable vehicles, in metres, seconds and km/h where named so.
// Body is width x height x length. Add a field only when something reads it.
public sealed record VehicleProfile
{
    public required string Name { get; init; }
    public required DriveModes Modes { get; init; }

    // A finished model is loaded at its own size. A placeholder is stretched to Body instead, its red
    // panels repainted and whatever stands above TrimAbove model metres (the roof sign) cut off.
    public required string Model { get; init; }
    public bool Placeholder { get; init; }
    public Color? Paint { get; init; }
    public float TrimAbove { get; init; }
    public required Vector3 Body { get; init; }
    public required float WheelRadius { get; init; }

    // Acceleration drops from Accel to Taper above Knee (m/s). Grip caps lateral acceleration, which
    // closes the steering lock as speed rises. PitchSpan is half the chord that measures road pitch.
    public required float TopKmh { get; init; }
    public required float Accel { get; init; }
    public required float Knee { get; init; }
    public required float Taper { get; init; }
    public required float Braking { get; init; }
    public required float Wheelbase { get; init; }
    public float Grip { get; init; } = float.PositiveInfinity;
    public required float PitchSpan { get; init; }

    // Cameras, in vehicle space: +X right, -Z forward.
    public required Vector3 Chase { get; init; }
    public required float LookAhead { get; init; }
    public required float LookHeight { get; init; }
    public required float SweepHeight { get; init; }
    public required float TunnelSweepHeight { get; init; }
    public required Vector3 Eye { get; init; }

    public string EngineAudio { get; init; } = "engine";
    public required float EnginePitch { get; init; }
    public required float PitchKmh { get; init; }

    // Only the bus sets these. Doors animates the model's Door_* nodes; Cockpit is the fitted cab interior.
    public bool Doors { get; init; }
    public bool Cockpit { get; init; }
    // The fitted double-decker, which carries the blinds, seats and lamps and sounds air brakes.
    public bool Coach => Model=="bus";
    public float TopSpeed => TopKmh/3.6f;
    public float Nose => Body.Z/2;

    // Hong Kong law caps a bus at 70 km/h even where the posting is higher (Road Traffic Ordinance
    // s.40(5)). Its knee is the old ~52 km/h cap: acceleration below it is unchanged.
    public static readonly VehicleProfile Bus=new() {Name="Bus",Modes=DriveModes.Service|DriveModes.FreeDrive,
        Model="bus",Doors=true,Cockpit=true,Body=new(2.48f,4.2f,10.55f),WheelRadius=.54f,
        TopKmh=70,Accel=1.7f,Knee=14.4f,Taper=.5f,Braking=5.5f,Wheelbase=6,PitchSpan=4.5f,
        // Start both camera sweeps below bridge edges, even as the bus enters a covered road.
        Chase=new(0,7.6f,15.8f),LookAhead=5,LookHeight=2.6f,SweepHeight=3.5f,TunnelSweepHeight=3.5f,Eye=new(.73f,2.02f,-4.65f),
        EnginePitch=.85f,PitchKmh=95};
    public static readonly VehicleProfile Minibus=new() {Name="Minibus",Modes=DriveModes.Service|DriveModes.FreeDrive,
        Model="taxi",Placeholder=true,Paint=new("e9eee4"),TrimAbove=1.685f,Body=new(2,2.6f,7),WheelRadius=.38f,
        TopKmh=80,Accel=2.32f,Knee=60/3.6f,Taper=1,Braking=6.5f,Wheelbase=3.9f,Grip=5,PitchSpan=2.9f,
        Chase=new(0,4.6f,10.5f),LookAhead=4,LookHeight=1.7f,SweepHeight=3.2f,TunnelSweepHeight=3,Eye=new(.5f,1.9f,-2.6f),
        EnginePitch=1.05f,PitchKmh=105};
    public static readonly VehicleProfile Taxi=new() {Name="Taxi",Modes=DriveModes.TaxiShift|DriveModes.FreeDrive,
        Model="taxi",Placeholder=true,Body=new(1.7f,1.75f,4.5f),WheelRadius=.32f,
        TopKmh=150,Accel=2.78f,Knee=80/3.6f,Taper=1.3f,Braking=8,Wheelbase=2.75f,Grip=7,PitchSpan=1.7f,
        Chase=new(0,3.2f,7.8f),LookAhead=3,LookHeight=1.2f,SweepHeight=2.6f,TunnelSweepHeight=2.4f,Eye=new(.38f,1.3f,-.2f),
        EnginePitch=1.15f,PitchKmh=140};
    public static readonly VehicleProfile Car=new() {Name="Private car",Modes=DriveModes.FreeDrive,
        Model="taxi",Placeholder=true,Paint=new("7d8fa6"),TrimAbove=1.685f,Body=new(1.8f,1.5f,4.7f),WheelRadius=.33f,
        TopKmh=180,Accel=3.47f,Knee=100/3.6f,Taper=1.8f,Braking=8.5f,Wheelbase=2.8f,Grip=8,PitchSpan=1.8f,
        Chase=new(0,3,7.8f),LookAhead=3,LookHeight=1.1f,SweepHeight=2.5f,TunnelSweepHeight=2.3f,Eye=new(.4f,1.15f,-.2f),
        EnginePitch=1.2f,PitchKmh=170};
    public static readonly VehicleProfile[] All={Bus,Minibus,Taxi,Car};
}
