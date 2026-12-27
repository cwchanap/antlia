using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;

public partial class Main
{
    // The fare table and where fares can go. Needs the starting points only.
    private void CheckTaxiRules()
    {
        static void Check(bool ok,string message){if(!ok)throw new Exception("Taxi rules: "+message);}
        foreach(var (metres,fare) in new[]{(0.0,29m),(2000,29m),(2000.5,31.1m),(2200,31.1m),(2201,33.2m),
            (9000,102.5m),(9001,103.9m),(9400,105.3m)})
            Check(TaxiMeter(metres)==fare,$"{metres} m must cost {fare}, not {TaxiMeter(metres)}");
        Check(TaxiTip(29m)==2.9m && TaxiTip(37.4m)==3.7m && TaxiTip(33.5m)==3.4m,"a tip is a tenth, to ten cents");
        var spotless=new TaxiFare("","",0,0,0,0,0,0,0,0);
        Check(spotless.Clean && !(spotless with {Speeding=1}).Clean && !(spotless with {Contacts=1}).Clean &&
            !(spotless with {RedLights=1}).Clean,"speeding, contact and red lights each spoil a ride");
        var places=_roamPoses.Select(p=>p.Position).ToArray();
        for(int from=0;from<places.Length;from++)
        {
            var picks=FarePlaces(places,from,-1);
            Check(picks.Length>=Math.Min(2,places.Length-1) && picks.Length<=4 && !picks.Contains(from),$"fares from {FreeDrivePlaces[from]}");
            Check(picks.All(to=>new Vector2(places[to].X-places[from].X,places[to].Z-places[from].Z).Length()>=800),
                $"a fare from {FreeDrivePlaces[from]} is too short");
            foreach(int back in picks)Check(!FarePlaces(places,from,back).Contains(back),$"a fare from {FreeDrivePlaces[from]} goes straight back");
        }
    }

    // A whole shift through the real input path: pick up, drive under power, drop off and the results.
    private async Task CheckTaxi()
    {
        void Check(bool ok,string message){if(!ok)throw new Exception("Taxi: "+message);}
        void Press(Key key)
        {
            using var e=new InputEventKey {Keycode=key,PhysicalKeycode=key,Pressed=true};
            _UnhandledInput(e);
        }
        async Task Frames(int count){for(int i=0;i<count;i++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);}
        async Task Until(Func<bool> done,string message)
        {
            for(int i=0;i<600 && !done();i++)await Frames(1);
            Check(done(),message);
        }
        async Task Arrive()
        {
            var pose=_roamPoses[Shift!.Target];
            Bus.ResetAt(pose.Position,pose.Heading);
            await Frames(30);
        }
        async Task PickUp()
        {
            await Arrive();
            Check(Mathf.Abs(Shift!.Passenger.Position.Y-_roamPoses[Shift.From].Position.Y)<.2f,
                $"the passenger at {FreeDrivePlaces[Shift.From]} must wait at road height");
            Press(Key.E);Check(Shift!.Phase==TaxiPhase.Boarding && Bus.Held,"E must let the passenger in");
            await Until(()=>Shift!.Phase==TaxiPhase.Driving,"the passenger never got in");
            Check(!Shift!.Passenger.Visible && !Bus.Held,"the taxi must be free to go once the passenger is aboard");
        }
        async Task DropOff()
        {
            await Arrive();
            int done=Shift!.Fares.Count;
            Press(Key.E);Check(Shift.Phase==TaxiPhase.Alighting && Shift.Fares.Count==done+1,"E must settle the fare");
            await Until(()=>Shift.Phase==TaxiPhase.Pickup || Complete,"the passenger never got out");
            await Frames(2);
            Check(Shift.Crowd.GetChildCount()<=2,"earlier passengers must be gone");
        }

        CheckTaxiRules();
        TripLog.Load(null);
        // Every starting point has road under a passenger's feet.
        for(int place=0;place<_roamPoses.Count;place++)
        {
            var (position,heading)=_roamPoses[place];
            Bus.ResetAt(position,heading);await Frames(2);
            var feet=Kerb(place);
            Check(GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(
                feet+Vector3.Up*.3f,feet+Vector3.Down*.3f,1)).Count>0,$"the passenger at {FreeDrivePlaces[place]} stands on nothing");
        }
        var picked=Vehicle;bool startInCab=StartInCab;
        StartInCab=true;
        ShowScreen(AppScreen.Taxi);
        Press(Key.Right);Press(Key.Left);Press(Key.Enter);
        Check(CabView,"a shift must start in the configured view");
        Press(Key.C);ShowNotice("Check behind you","x");Press(Key.R);
        Check(!CabView,"R must keep the view in use");
        Check(NoticeTime==0,"a restart must drop the last drive's notice");
        StartInCab=startInCab;
        Check(Screen==AppScreen.Driving && Shift!=null && Bus.Profile==VehicleProfile.Taxi && Vehicle==picked,
            "Start shift must begin in a taxi and keep the free drive pick");
        var shift=Shift!;
        Check(shift.From==ShiftStart && shift.To!=shift.From && shift.Phase==TaxiPhase.Pickup,"the first fare must wait at the start");
        await Frames(30);
        Check(shift.Passenger.Visible && shift.Passenger.Position.DistanceTo(Bus.Position) is >1 and <6 &&
            Mathf.Abs(shift.Passenger.Position.Y-Bus.Position.Y)<.6f,$"the passenger must stand at the kerb, not {shift.Passenger.Position}");
        Check(AtFarePlace && Hud.CurrentPrompt is {Key:"E",Label:"Pick up"},"the pick up prompt must show at the start");
        Press(Key.K);Check(Shift==shift && Roaming,"a guided drive shortcut must not leave a shift");
        Bus.ResetAt(Map.At(120,-7.3f),Map.Heading(120));await Frames(10);
        Press(Key.E);Check(shift.Phase==TaxiPhase.Pickup && Hud.CurrentPrompt?.Key!="E","no pick up away from the passenger");

        // Hailed from across the map, before its road has loaded: set down at the road's edge once the taxi is there.
        int first=shift.From,afar=FreeDrivePlaces.IndexOf("Fo Tan");
        shift.From=afar;HailFare();
        await Arrive();
        var stand=shift.Passenger.Position-_roamPoses[afar].Position;
        Check(Mathf.Abs(stand.Y)<.2f && new Vector2(stand.X,stand.Z).Length()>1.5f,
            $"a distant passenger must be set down at the road's edge on arrival, not {stand} from the start");
        shift.Passenger.Visible=false;
        shift.From=first;HailFare();

        await PickUp();
        Bus.AutomaticTest=true;Bus.TestThrottle=1;await Frames(120);
        Check(Bus.Kmh>10 && Meter is {Fare:29m},"the taxi must drive off with the meter running");
        Bus.TestThrottle=0;Bus.AutomaticTest=false;
        double driven=Meter!.Metres;
        Bus.DistanceDriven+=3000; // the rest of the way, without driving it
        await Arrive();
        Bus.StageSpeed(5);
        Check(AtFarePlace && !Bus.Stopped,"the taxi must be rolling at the destination");
        Press(Key.E);Check(shift.Phase==TaxiPhase.Driving && shift.Fares.Count==0,"no drop off while moving");
        Bus.StageSpeed(0);
        await DropOff();
        var paid=shift.Fares[0];
        Check(driven>5 && paid.Metres>=3000+driven && paid.Fare==TaxiMeter(paid.Metres) && paid.Seconds>1 &&
            paid.Clean && paid.Tip==TaxiTip(paid.Fare) && shift.Earned==paid.Fare+paid.Tip,$"the first fare: {paid}");
        Check(paid.From==FreeDrivePlaces[ShiftStart] && paid.To!=paid.From,"the record must name both places");
        Check(shift.From!=shift.To && shift.Target==shift.From && shift.Passenger.Visible,"the next passenger must be waiting elsewhere");

        await PickUp();
        _speedingEvents++; // counted as the overspeed warning counts it
        await DropOff();
        Check(shift.Fares[1] is {Speeding:1,Tip:0m,Clean:false},$"speeding must lose the tip: {shift.Fares[1]}");
        await PickUp();
        RedLightCrossings++; // counted as a crossing counts it
        await DropOff();
        Check(shift.Fares[2] is {RedLights:1,Tip:0m},$"a red light must lose the tip: {shift.Fares[2]}");
        await PickUp();
        Bus.Collisions++; // counted as a contact counts it
        await DropOff();
        Check(shift.Fares[3] is {Contacts:1,Tip:0m},$"a contact must lose the tip: {shift.Fares[3]}");
        while(shift.Fares.Count<ShiftFares){await PickUp();await DropOff();}
        Check(Complete && !Abandoned && !Bus.IsPhysicsProcessing(),"the fifth fare must end the shift");
        await Frames(2);
        var results=Ui<ResultsScreen>();
        Check(results.Visible && results.Count==ShiftFares && results.GetNode<Label>("Title").Text==$"HK$ {shift.Earned:0.0} earned",
            "the shift results must show");
        Check(TripLog.Taxi.Select(t=>t.Fare).SequenceEqual(shift.Fares) && TripLog.Bus.Count==0,"a shift must record its fares and no bus trip");
        Press(Key.Right);Check(ResultStop==1,"the arrows must pick a fare");
        Press(Key.Enter);Check(Screen==AppScreen.Taxi && Shift==null && !results.Visible,"Enter must return to the taxi screen");

        // Restart begins a fresh shift; ending one early keeps only the fares already paid.
        Press(Key.Enter);await PickUp();await DropOff();await PickUp();
        Press(Key.R);
        Check(Shift is {Fares.Count:0,Phase:TaxiPhase.Pickup} && !Bus.Held,"R must start a new shift");
        await PickUp();await DropOff();await PickUp();
        Press(Key.Escape);Check(PauseShown && Ui<PauseScreen>().GetNode<Label>("End/Caption").Text=="End shift","pause must offer to end the shift");
        Press(Key.Tab);
        Check(Complete && Abandoned && Shift!.Fares.Count==1,"Tab must end the shift keeping only the paid fare");
        await Frames(2);
        Check(results.GetNode<Label>("Title").Text.StartsWith("Ended early"),"the results must say the shift ended early");
        Press(Key.Q);Check(Screen==AppScreen.Main && Shift==null,"Q must leave for the main page");
        Check(TripLog.Taxi.Count==ShiftFares+2,"fares already paid must stay on record when a shift is restarted or ended early");
        BeginShift();Press(Key.Tab);Press(Key.S);
        Check(Screen==AppScreen.Stats && Ui<StatsScreen>().Taxi && Shift==null,"S must open the taxi stats");
        TripLog.Load(null);

        BeginRoute(0);Check(Shift==null && Bus.Profile==VehicleProfile.Bus,"a service must follow a shift");
        GD.Print("ANTILA_TAXI_CHECKS_OK: fare table, fare places, pick up, drive, drop off, tips, five fares, results, records, restart and early end");
    }
}
