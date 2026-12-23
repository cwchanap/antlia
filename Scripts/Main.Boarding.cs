using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class Main
{
    // One visible commuter represents a party. Passengers remains the cumulative score.
    private sealed record Passenger(MeshInstance3D Figure,Transform3D Rest,int Outfit,int Count);
    private readonly Dictionary<Node3D,List<Passenger>> _queues=new();
    private readonly List<MeshInstance3D> _seats=new();
    private readonly Queue<(Passenger Person,MeshInstance3D Seat)> _riding=new();
    private readonly List<MeshInstance3D> _departed=new();
    private readonly List<(Passenger Person,MeshInstance3D Seat)> _boarding=new();
    private MeshInstance3D? _leaving;
    private int _nextSeat;
    private Label3D _reader=null!;
    // Root offsets of the Enter and Exit poses in model_pedestrians.steps.
    private static readonly float[] StepHeights={.02f,0,0,0,.27f,.32f,.45f,.46f,.61f,.66f};
    public int OnBoard { get; private set; }

    private void FitPassengerSeats()
    {
        // One figure per double bench, alternating decks. Match the stair and doorway
        // cut-outs in model_detail_kit.saloon and the sole offset of the seated mesh.
        void Seat(int side,int row,bool upstairs)
        {
            var seat=Fit(Bus.Model,"Rider0",new(side*.87f,(upstairs?2.54f:.66f)+.433f,row*.965f-4.515f));
            seat.Rotation=new(0,Mathf.Pi,0);
            seat.VisibilityRangeEnd=75;
            seat.Visible=false;
            _seats.Add(seat);
        }
        for(int i=0;i<5;i++)
        {
            Seat(-1,i,true);
            Seat(-1,i<2?i+2:i+4,false);
            Seat(1,i+5,true);
            Seat(1,i+5,false);
            Seat(-1,i+5,true);
        }
        Seat(-1,9,false);
    }

    private void StartBoarding()
    {
        var group=Route.Waiting[StopIndex];
        var door=Bus.ToGlobal(new(-1.95f,0,-4.2f));
        foreach(var person in _queues[group].OrderBy(p=>p.Figure.GlobalPosition.DistanceSquaredTo(door)))
        {
            var seat=_seats[(_nextSeat+_boarding.Count)%_seats.Count];
            seat.Mesh=_fittings["Rider"+person.Outfit];
            person.Figure.Mesh=_fittings["Walker"+person.Outfit];
            _boarding.Add((person,seat));
        }
        if(_riding.TryPeek(out var first))
        {
            _leaving=Fit(this,"Walker"+first.Person.Outfit);
            _leaving.VisibilityRangeEnd=160;
            _leaving.Visible=false;
        }
    }

    // Progress runs from 0 on the pavement through 1 at the threshold to 2 in the aisle.
    // Both directions reserve one second for the steps, regardless of the stopping offset.
    private bool WalkThroughDoor(MeshInstance3D figure,Vector3 pavement,float doorZ,float progress,bool entering,float scale)
    {
        // Keep the approach outside the sliding leaves, even if the driver stopped off-centre.
        var outside=Bus.ToLocal(pavement);
        var threshold=new Vector3(-1.95f,outside.Y,doorZ);
        float approach=outside.DistanceTo(threshold);
        float ground=Math.Min(1,progress);
        float travel=ground*approach;
        var position=outside.Lerp(threshold,ground);
        var direction=threshold-outside;
        float yaw=Mathf.Atan2(direction.X,direction.Z);
        float frame=travel*8/(1.24f*scale);
        float weight=Mathf.Clamp(Math.Min(travel,approach-travel)*4,0,1);
        int first=Mathf.FloorToInt(frame);
        int a=first%8,b=(a+1)%8;
        float mix=frame-first;
        bool tapping=false;
        if(progress>=1)
        {
            float across=Mathf.Clamp(progress-1,0,1);
            position.X=Mathf.Lerp(threshold.X,0,across);
            yaw=Mathf.Pi/2;
            frame=Mathf.Clamp((position.X+1.9f)/.2f,0,StepHeights.Length-1);
            first=Math.Min(Mathf.FloorToInt(frame),StepHeights.Length-2);
            mix=frame-first;
            position.Y=Mathf.Lerp(StepHeights[first],StepHeights[first+1],mix);
            a=8+(entering?0:StepHeights.Length)+first;
            b=a+1;
            weight=Mathf.Clamp(across*13,0,1);
            tapping=entering && frame>=5 && frame<7.5f;
        }
        else yaw=Mathf.LerpAngle(yaw,Mathf.Pi/2,Mathf.SmoothStep(.8f,1,progress));
        if(!entering)yaw+=Mathf.Pi;
        figure.GlobalTransform=Bus.GlobalTransform*new Transform3D(
            new Basis(Vector3.Up,yaw).Scaled(Vector3.One*scale),position);
        for(int i=0;i<8+2*StepHeights.Length;i++)
            figure.SetBlendShapeValue(i,weight*(i==a?1-mix:i==b?mix:0));
        return tapping;
    }

    private void AnimateBoarding()
    {
        if(!Bus.DoorsFullyOpen)return;
        // The door takes .625 s to open. Let each party reach the reader in turn.
        bool tapped=false;
        for(int i=0;i<_boarding.Count;i++)
        {
            var (person,seat)=_boarding[i];
            float arrival=1.24f+i*.57f;
            float start=.63f+i*.18f;
            float progress=Boarding<arrival ? (Boarding-start)/(arrival-start) : 1+Boarding-arrival;
            seat.Visible=progress>=2;
            person.Figure.Visible=!seat.Visible;
            if(progress>0 && !seat.Visible)
                tapped|=WalkThroughDoor(person.Figure,person.Rest.Origin,-4.2f,progress,true,person.Rest.Basis.Scale.Y);
        }
        _reader.Text=tapped?"成功  /  OK":"拍卡  /  TAP";
        _reader.Modulate=tapped?new Color("a4ffd7"):Colors.White;
        if(_leaving==null)return;
        var first=_riding.Peek();
        first.Seat.Visible=false;
        _leaving.Visible=true;
        var stop=Route.Stops[StopIndex];
        var kerb=Route.Path.At(stop.Distance-2.7f,stop.Lane-Route.QueueOffset(StopIndex));
        float exit=Boarding<1.63f?2-Mathf.Clamp(Boarding-.63f,0,1):1-Mathf.Clamp((Boarding-1.63f)/2.24f,0,1);
        WalkThroughDoor(_leaving,kerb,-.45f,exit,false,first.Person.Rest.Basis.Scale.Y);
    }

    private void CompleteBoarding()
    {
        if(_leaving!=null)
        {
            var first=_riding.Dequeue();
            OnBoard-=first.Person.Count;
            first.Seat.Visible=false;
            _leaving.Mesh=_fittings["Resident"+first.Person.Outfit];
            _departed.Add(_leaving);
            _leaving=null;
        }
        foreach(var entry in _boarding)
        {
            entry.Seat.Visible=true;
            _riding.Enqueue(entry);
            OnBoard+=entry.Person.Count;
            _nextSeat=(_nextSeat+1)%_seats.Count;
        }
        // Long routes board more parties than the bus seats: the longest-riding make room for the next stop.
        while(_riding.Count>_seats.Count-4)
        {
            var (person,seat)=_riding.Dequeue();
            seat.Visible=false;OnBoard-=person.Count;
        }
        RestoreQueue();
    }

    private void RestoreQueue()
    {
        _reader.Text="拍卡  /  TAP";
        _reader.Modulate=Colors.White;
        foreach(var (person,_) in _boarding)
        {
            person.Figure.Mesh=_fittings["Resident"+person.Outfit];
            person.Figure.Transform=person.Rest;
            person.Figure.Visible=true;
        }
        _boarding.Clear();
    }

    private void CancelBoarding()
    {
        foreach(var entry in _boarding)entry.Seat.Visible=false;
        if(_leaving!=null)
        {
            _riding.Peek().Seat.Visible=true;
            _leaving.QueueFree();
            _leaving=null;
        }
        RestoreQueue();
    }

    private void ResetPassengers()
    {
        CancelBoarding();
        foreach(var seat in _seats)seat.Visible=false;
        foreach(var figure in _departed)figure.QueueFree();
        _departed.Clear();
        _riding.Clear();
        _nextSeat=OnBoard=0;
    }
}
