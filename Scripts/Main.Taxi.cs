using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

// One completed fare. Metres, seconds and offences count only while the passenger is aboard.
public sealed record TaxiFare(string From,string To,float Seconds,double Metres,decimal Fare,decimal Tip,
    int Speeding,float PeakOver,int Contacts,int RedLights)
{
    public bool Clean=>Speeding==0 && Contacts==0 && RedLights==0;
}

// Boarding and Alighting are the passenger's walk between the kerb and the taxi.
public enum TaxiPhase { Pickup, Boarding, Driving, Alighting }

public sealed class TaxiShift
{
    public readonly List<TaxiFare> Fares=new();
    public TaxiPhase Phase {get;internal set;}
    internal bool Seated; // the waiting passenger has been set down on the road's surface
    public int From {get;internal set;} // free drive starting points
    public int To {get;internal set;}
    // Where the taxi is wanted next.
    public int Target=>Phase is TaxiPhase.Pickup or TaxiPhase.Boarding?From:To;
    public string Street {get;internal set;}=""; // the road at the target
    public decimal Earned=>Fares.Sum(f=>f.Fare+f.Tip);

    internal readonly Node3D Crowd=new() {Name="TaxiPassengers"};
    internal MeshInstance3D Passenger=null!;
    internal Vector3 WalkFrom,WalkTo;
    internal float Walk,Walking; // seconds walked and to walk
    internal int Outfit,Step;
    // Where the counters stood when the passenger got in, and the worst speeding since.
    internal float Since,PeakOver;
    internal double Driven;
    internal int Speeding,Contacts,RedLights;
}

// Taxi shifts: fares between the free drive starting points, on an off-service drive.
public partial class Main
{
    internal const int ShiftFares=5;
    internal TaxiShift? Shift {get;private set;}
    internal int ShiftStart {get;private set;}
    private Random _hail=new();

    // Hong Kong urban taxi fare by distance alone (Transport Department, from 14 July 2024): HK$29 for the first
    // 2 km, then HK$2.10 for each 200 m until the fare reaches HK$102.50 and HK$1.40 for each 200 m after that.
    internal static decimal TaxiMeter(double metres)
    {
        int steps=metres>2000?(int)Math.Ceiling((metres-2000)/200):0;
        return 29m+2.1m*Math.Min(steps,35)+1.4m*Math.Max(0,steps-35);
    }

    // A tenth of the fare for a ride with no speeding, contact or red light.
    internal static decimal TaxiTip(decimal fare)=>Math.Round(fare*.1m,1,MidpointRounding.AwayFromZero);

    // Where a fare can go from a place: up to four places nearby, or the two nearest where it is remote.
    internal static int[] FarePlaces(IReadOnlyList<Vector3> places,int from,int previous)
    {
        var picks=Enumerable.Range(0,places.Count)
            .Select(i=>(Place:i,Metres:new Vector2(places[i].X-places[from].X,places[i].Z-places[from].Z).Length()))
            .Where(p=>p.Metres>=800).OrderBy(p=>p.Metres).Where((p,i)=>i<2 || p.Metres<=6000).Take(4)
            .Select(p=>p.Place).ToArray();
        return picks.Length>1?picks.Where(i=>i!=previous).ToArray():picks; // not straight back
    }

    // Nearest first.
    private int[] PlacesFrom(int from,int previous)=>FarePlaces(_roamPoses.Select(p=>p.Position).ToArray(),from,previous);

    private int NextPlace(int from,int previous)
    {
        var places=PlacesFrom(from,previous);
        return places[_hail.Next(places.Length)];
    }

    internal (Vector3 Position,float Heading) FarePose(int place)=>_roamPoses[place];

    // The starting points and Start shift.
    private void TaxiInput(InputEvent e,Vector2? at)
    {
        if(at is {} point)
        {
            if(Hud.FreeStartButton.HasPoint(point)){LaunchShift();return;}
            for(int i=0;i<FreeDrivePlaces.Count;i++)
                if(Hud.PlaceButton(i).HasPoint(point)){ShiftStart=i;return;}
        }
        if(e.IsActionPressed("confirm"))LaunchShift();
        else if(e.IsActionPressed("pause"))Back();
        else if(Arrow(e) is var turn && turn!=0)ShiftStart=Mathf.PosMod(ShiftStart+turn,FreeDrivePlaces.Count);
    }

    private void LaunchShift()=>LaunchDrive(FreeDrivePlaces[ShiftStart],BeginShift);

    private void BeginShift()
    {
        bool cab=Menu?StartInCab:CabView; // a restart keeps the view in use
        Screen=AppScreen.Driving;Paused=MapOpen=Abandoned=false;
        _freeDriveGuide=null;
        var pose=_roamPoses[ShiftStart];
        StartOffDuty(pose.Position,pose.Heading,cab,VehicleProfile.Taxi);
        _hail=SelfTest?new(1):new();
        Shift=new() {From=ShiftStart,To=NextPlace(ShiftStart,-1)};
        AddChild(Shift.Crowd);
        HailFare();
        NoticeTime=0; // a restart drops the last drive's notice
    }

    private void ClearShift()
    {
        if(Shift==null)return;
        Bus.Held=false;
        Shift.Crowd.QueueFree();
        Shift=null;
    }

    // Passengers wait and get out to the left of a starting point, as far out as the road's own surface
    // goes: district roads are narrow and stand above the ground beside them.
    private Vector3 Kerb(int place)=>RoadKerb(place)??_roamPoses[place].Position+
        new Basis(Vector3.Up,_roamPoses[place].Heading)*Vector3.Left*1.2f;

    private static readonly float[] TaxiKerbReach={2.8f,2.4f,2,1.6f};

    // Null until there is a surface under the place.
    private Vector3? RoadKerb(int place)
    {
        var (position,heading)=_roamPoses[place];
        var left=new Basis(Vector3.Up,heading)*Vector3.Left;
        foreach(float reach in TaxiKerbReach)
        {
            var at=position+left*reach;
            var hit=GetWorld3D().DirectSpaceState.IntersectRay(
                PhysicsRayQueryParameters3D.Create(at+Vector3.Up*2.5f,at+Vector3.Down*.2f,1));
            if(hit.Count>0)return (Vector3)hit["position"];
        }
        return null;
    }

    // The next passenger stands at the kerb, facing the road.
    private void HailFare()
    {
        var shift=Shift!;
        // Only the passenger who has just got out stays on the street.
        foreach(var old in shift.Crowd.GetChildren())if(old!=shift.Passenger)old.QueueFree();
        shift.Phase=TaxiPhase.Pickup;
        shift.Seated=false;
        shift.Outfit=shift.Fares.Count%8;
        shift.Passenger=Fit(shift.Crowd,"Resident"+shift.Outfit,Kerb(shift.From));
        shift.Passenger.Rotation=new(0,_roamPoses[shift.From].Heading+Mathf.Pi/2,0);
        Aim();
    }

    // Close enough to pick up or drop off, facing either way.
    internal Vector3 FareTarget=>_roamPoses[Shift!.Target].Position;

    // Names the road the way the corner map will on arrival.
    private void Aim()
    {
        var (position,heading)=_roamPoses[Shift!.Target];
        var name=NearestStreetName(position);
        if(!IsUnnamedStreetName(name))name=MatchedStreetName(position,new(-Mathf.Sin(heading),-Mathf.Cos(heading)))??name;
        Shift.Street=IsUnnamedStreetName(name)?"":name;
    }

    internal bool AtFarePlace
    {
        get
        {
            if(Shift==null)return false;
            var away=Bus.GlobalPosition-FareTarget;
            return new Vector2(away.X,away.Z).Length()<=14 && Mathf.Abs(away.Y)<3;
        }
    }

    // E lets the passenger in, or out.
    private void UseTaxiDoor()
    {
        var shift=Shift!;
        if(shift.Phase is TaxiPhase.Boarding or TaxiPhase.Alighting || !AtFarePlace || !Bus.Stopped)return;
        Bus.Held=true; // the taxi stays put while the passenger walks
        var door=Bus.ToGlobal(new(-1.1f,0,.6f));
        if(shift.Phase==TaxiPhase.Pickup){Walk(TaxiPhase.Boarding,shift.Passenger.Position,door);return;}
        shift.Fares.Add(ReadMeter()); // the fare is settled as the door opens
        TripLog.Add(new TaxiTrip(DateTime.UtcNow,shift.Fares[^1]));
        shift.Passenger.Visible=true;
        Walk(TaxiPhase.Alighting,door,Kerb(shift.To));
    }

    private void Walk(TaxiPhase phase,Vector3 from,Vector3 to)
    {
        var shift=Shift!;
        shift.Phase=phase;shift.WalkFrom=from;shift.WalkTo=to;
        shift.Walk=0;shift.Walking=Mathf.Clamp(from.DistanceTo(to)/1.8f,.8f,2.5f);
        shift.Passenger.Mesh=_fittings["Walker"+shift.Outfit];
        MovePassenger(0);
    }

    private void MovePassenger(float dt)
    {
        // Road colliders stream in around the taxi, so a distant passenger is set down again as it gets near.
        if(Shift is {Phase:TaxiPhase.Pickup,Seated:false} waiting && Bus.GlobalPosition.DistanceTo(FareTarget)<200 &&
            RoadKerb(waiting.From) is {} kerb){waiting.Passenger.Position=kerb;waiting.Seated=true;}
        if(Shift is not {Phase:TaxiPhase.Boarding or TaxiPhase.Alighting} shift)return;
        shift.Walk+=dt;
        float share=Mathf.Min(1,shift.Walk/shift.Walking);
        var path=shift.WalkTo-shift.WalkFrom;
        shift.Passenger.Position=shift.WalkFrom+path*share;
        shift.Passenger.Rotation=new(0,Mathf.Atan2(path.X,path.Z),0);
        Stride(shift.Passenger,ref shift.Step,path.Length()*share,1,Mathf.Clamp(Mathf.Min(share,1-share)*6,0,1));
        if(share<1)return;
        Bus.Held=false;
        if(shift.Phase==TaxiPhase.Boarding)StartMeter();
        else if(shift.Fares.Count>=ShiftFares)FinishRoute(false);
        else
        {
            int left=shift.To;
            shift.From=PlacesFrom(left,-1)[0]; // the nearest place, to keep the unpaid drive short
            shift.To=NextPlace(shift.From,left);
            HailFare();
        }
    }

    private void StartMeter()
    {
        var shift=Shift!;
        shift.Passenger.Visible=false;
        shift.Phase=TaxiPhase.Driving;
        Aim();
        shift.Since=Elapsed;shift.Driven=Bus.DistanceDriven;shift.PeakOver=0;
        shift.Speeding=_speedingEvents;shift.Contacts=Bus.Collisions;shift.RedLights=RedLightCrossings;
    }

    private TaxiFare ReadMeter()
    {
        var shift=Shift!;
        double metres=Bus.DistanceDriven-shift.Driven;
        var reading=new TaxiFare(FreeDrivePlaces[shift.From],FreeDrivePlaces[shift.To],Elapsed-shift.Since,metres,TaxiMeter(metres),0,
            _speedingEvents-shift.Speeding,shift.PeakOver,Bus.Collisions-shift.Contacts,RedLightCrossings-shift.RedLights);
        return reading.Clean?reading with {Tip=TaxiTip(reading.Fare)}:reading;
    }

    // The running fare with a passenger aboard, then the one just settled while they get out.
    internal TaxiFare? Meter=>Shift?.Phase switch
    {
        TaxiPhase.Driving=>ReadMeter(),
        TaxiPhase.Alighting=>Shift.Fares[^1],
        _=>null
    };
}
