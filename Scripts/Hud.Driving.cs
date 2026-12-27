using Godot;
using System.Linq;

// The driving HUD: white plates in the corners, the next turn at the top and one prompt at the bottom.
public partial class Hud
{
    public static readonly Rect2 PauseButton=new(1316,22,98,94);
    private static readonly Rect2 TripCard=new(26,24,486,112);
    private static readonly Vector2 Dial=new(128,708),LimitSign=new(215,627);
    private static readonly Color[] Lamps={new("ff453a"),UiKit.Yellow,new("30d158")};

    internal readonly record struct Prompt(string Icon,string Key,string Label);

    // What the driver needs to know or do now, the most urgent first. Null leaves the road clear.
    internal Prompt? CurrentPrompt
    {
        get
        {
            if(Game.Complete)return null;
            if(Game.NoticeTime>0)return new(Game.NoticeIcon,"",Game.Notice);
            // A passenger's prompt comes first: stopping beside them may mean stopping on the wrong side.
            if(Game.Shift is {} shift && FarePrompt(shift) is {} fare)return fare;
            if(OncomingLaneWarning)return new("triangle-alert","","Keep left");
            var bus=Game.Bus;
            if(Game.HarbourDrive)
                return Game.NearbyMapLimit() is {} limit?new("triangle-alert","",limit):
                    bus.DoorsOpen?new("door-closed","E","Close doors"):null;
            var route=Game.Route;var stop=route.Stops[Game.StopIndex];
            float distance=Game.TrackRoute().Distance;
            // A key shows only while the bus would accept it: the doors and the gear need it stopped.
            if(Game.IsAtStop())
                return bus.DoorsOpen?new("users","",stop.Passengers>0?$"{stop.Passengers} boarding":"Alighting"):
                    bus.Stopped?new("door-open","E","Open doors"):new("circle-parking","","Stop here");
            // Open doors hold the bus, so they come before any advice to drive somewhere.
            if(bus.DoorsOpen)return new("door-closed","E","Close doors");
            if(!Game.NearRoute(distance,20))return new("map","M","Find the route");
            if(distance<=stop.Distance+7)return null;
            return bus.Reverse?new("arrow-up-down","","Back up to the stop"):
                bus.Stopped?new("triangle-alert","Q","Reverse"):new("triangle-alert","","Passed the stop");
        }
    }

    // A key shows only where the passenger would get in or out.
    private Prompt? FarePrompt(TaxiShift shift)=>shift.Phase switch
    {
        TaxiPhase.Boarding=>new("users","","Boarding"),
        TaxiPhase.Alighting=>new("users","","Alighting"),
        _ when !Game.AtFarePlace=>null,
        _ when !Game.Bus.Stopped=>new("circle-parking","","Stop here"),
        TaxiPhase.Pickup=>new("users","E","Pick up"),
        _=>new("flag","E","Drop off")
    };

    // How far the next stop of the service is along the route.
    internal string StopDistance=>$"{Mathf.Max(0,Game.Route.Stops[Game.StopIndex].Distance-Game.TrackRoute().Distance):0} m";

    private void DrawDrive()
    {
        if(Game.Bus==null)return;
        if(Game.PauseShown){DrawRect(new(0,0,1440,900),new Color(1,1,1,.84f));return;}
        // Free and guided drives keep no service progress: tracking there would search the whole route every draw.
        var projection=Game.HarbourDrive?default:Game.TrackRoute();
        string street=Game.CurrentStreet();
        if(Game.Complete)DrawPaper(); // the results are controls above this
        else
        {
            if(Game.Shift is {} shift)
            {
                DrawFareCard(shift);
                if(Game.Meter is {} meter)DrawMeter(meter);
            }
            else if(Game.HarbourDrive)DrawDriveCard(street);else DrawServiceCard();
            DrawSignal();
            DrawDial();
            DrawTiles();
            if(!Game.MapOpen)
            {
                DrawNavigation(street,false);
                DrawPauseButton();
                if(!Game.HarbourDrive)DrawTurn(projection.Distance);
                if(CurrentPrompt is {} prompt)DrawPrompt(prompt);
            }
        }
        if(Game.MapOpen)DrawExpandedMap(projection.Distance,street);
    }

    // The soft shadow a white disc casts on the world.
    private void Shadow(Vector2 at,float radius)=>this.Disc(at+new Vector2(0,3),radius+4,new(0,0,0,.18f));

    private void CardBlock(Color colour,float width)
    {
        var box=UiKit.Box(colour,16);
        box.CornerRadiusTopRight=box.CornerRadiusBottomRight=0;
        DrawStyleBox(box,new(TripCard.Position,new(width,TripCard.Size.Y)));
    }

    // Route number, next stop, distance and the stops as a line.
    private void DrawServiceCard()
    {
        var route=Game.Route;int next=Game.StopIndex,count=route.Stops.Count;
        this.Plate(TripCard);
        CardBlock(route.Color,122);
        int size=60;
        while(size>30 && Kit.Bold.Width(route.Number,size)>108)size--; // "296M" does not fit at full size
        BoldCentered(route.Number,87,80+size*.34f,size,Colors.White);
        this.PrintRight(Kit.Bold,StopDistance,496,66,22,UiKit.Muted);
        TextFit(route.Stops[next].Name,172,68,324-Kit.Bold.Width(StopDistance,22)-16,34);

        // Passed stops are filled, a missed one yellow, the next one larger.
        float step=298f/Mathf.Max(1,count-1),r=Mathf.Clamp(step*.24f,2.5f,8),big=Mathf.Clamp(step*.6f,8,14);
        Vector2 At(int i)=>new(184+i*step,104);
        this.Line(UiKit.Pending,Mathf.Min(10,r*1.6f),At(0),At(count-1));
        if(next>0)this.Line(route.Color,Mathf.Min(10,r*1.6f),At(0),At(next));
        for(int i=0;i<count;i++)
        {
            bool passed=i<next,missed=passed && i<Game.StopLog.Count && Game.StopLog[i].Missed;
            if(i!=next)this.Station(At(i),r,missed?UiKit.Ink:passed?route.Color:UiKit.Pending,r*.5f,
                missed?UiKit.Yellow:passed?route.Color:null);
        }
        this.Station(At(next),big,UiKit.Ink,big*.5f);
    }

    // Off a service there is no route number: the vehicle on ink, then the street or place.
    private void DrawDriveCard(string street)
    {
        var guide=Game.ActiveFreeDriveGuide;
        street=TitleCase(street);
        float text=Mathf.Max(Kit.Bold.Width(street,32),guide==null?0:_font.Width(FreeDriveCabLabel(guide),15));
        var card=new Rect2(TripCard.Position,new(Mathf.Clamp(150+text,360,560),TripCard.Size.Y));
        this.Plate(card);
        CardBlock(UiKit.Ink,112);
        this.VehicleArt(Kit,Game.Bus.Profile,new(38,36,88,88));
        float width=card.End.X-158-14;
        TextFit(street,158,guide==null?91:76,width,32);
        if(guide!=null)Text(Elide(FreeDriveCabLabel(guide),width,15),158,112,15,UiKit.Blue);
    }

    // Lamps keep their red, amber and green in a dark housing, with the distance to the stop line beside them.
    private void DrawSignal()
    {
        var (signal,metres)=Game.NextSignal(Game.Bus.GlobalTransform);
        if(signal==null)return;
        string distance=$"{metres:0} m";
        this.Plate(new(26,148,146+Kit.Bold.Width(distance,22),56),28);
        DrawStyleBox(UiKit.Box(UiKit.Ink,22),new(32,154,108,44));
        for(int i=0;i<3;i++)
        {
            bool on=i==0?signal.Aspect is SignalAspect.Red or SignalAspect.RedAmber:
                i==1?signal.Aspect is SignalAspect.Amber or SignalAspect.RedAmber:signal.Aspect==SignalAspect.Green;
            this.Disc(new(54+i*32,176),11,on?Lamps[i]:new Color("3b3f47"));
        }
        Bold(distance,152,184,22);
    }

    private void DrawTurn(float distance)
    {
        if(!Game.NearRoute(distance,20) || Game.Route.Path.NextTurn(distance,220) is not { } turn)return;
        float metres=Mathf.Max(0,turn.Distance-distance);
        string head=metres<10?"NOW":$"{metres:0} m",street=turn.Street==""?"":TitleCase(turn.Street);
        float text=Mathf.Max(Kit.Bold.Width(head,52),_font.Width(street,18));
        float width=Mathf.Clamp(148+text,250,420),left=720-width/2;
        this.Plate(new(left,24,width,112));
        // A 45 degree bend with an arrowhead, mirrored for a left turn.
        Vector2 At(float x,float y)=>new(left+(turn.Direction>0?146-x:x),24+y);
        this.Line(UiKit.Blue,16,At(44,88),At(44,58),At(64,38),At(84,38));
        this.Fill(UiKit.Blue,At(80,14),At(110,38),At(80,62));
        Bold(head,left+124,street==""?99:81,52);
        if(street!="")Text(Elide(street,width-140,18),left+124,116,18,UiKit.Muted);
    }

    private void DrawPauseButton()
    {
        var at=new Vector2(1365,69);
        Shadow(at,43);
        this.StationButton(at,38.5f,UiKit.Ink,9,Hot(PauseButton));
        this.Symbol(Kit,"pause",at,38,UiKit.Ink,3.4f);
        if(!AudioServer.IsBusMute(0))return;
        var muted=new Vector2(1288,69); // muted with V
        Shadow(muted,20);
        this.Disc(muted,24,Colors.White);
        this.Symbol(Kit,"volume-x",muted,24,UiKit.Muted);
    }

    // A round dial filled up to the vehicle's top speed, with the posted limit on its shoulder.
    private void DrawDial()
    {
        var bus=Game.Bus;bool over=Game.Overspeeding;
        const float start=Mathf.Pi*.75f,sweep=Mathf.Pi*1.5f;
        Shadow(Dial,98);
        this.Disc(Dial,102,Colors.White);
        void Gauge(Color colour,float share)
        {
            DrawArc(Dial,86,start,start+sweep*share,96,colour,14,true);
            foreach(float angle in new[]{start,start+sweep*share})this.Disc(Dial+Vector2.Right.Rotated(angle)*86,7,colour);
        }
        Gauge(UiKit.Hairline,1);
        float fill=Mathf.Clamp(bus.Kmh/bus.Profile.TopKmh,0,1);
        if(fill>.005f)Gauge(over?UiKit.Red:UiKit.Green,fill);
        string speed=$"{bus.Kmh:0}";
        int size=speed.Length>2?84:104;
        BoldCentered(speed,Dial.X,Dial.Y+size*.34f,size,over?UiKit.Red:UiKit.Ink);
        if(SpeedLimitBadge is not int limit)return;
        Shadow(LimitSign,35);
        this.Station(LimitSign,33.5f,UiKit.Red,11);
        BoldCentered(limit.ToString(),LimitSign.X,LimitSign.Y+12,34);
    }

    // Gear, doors and who is aboard as stations on a line. Off a service the last one counts kilometres.
    private void DrawTiles()
    {
        var bus=Game.Bus;bool doors=bus.Profile.Doors;
        // A taxi shift counts what it has earned.
        var shift=Game.Shift;
        string value=shift!=null?$"HK$ {shift.Earned:0.0}":Game.HarbourDrive?$"{Game.TripDistance/1000:0.00} km":$"{Game.OnBoard}";
        var pill=new Rect2(doors?198:112,824,Mathf.Max(120,78+Kit.Bold.Width(value,32)),64);
        var end=new Vector2(pill.Position.X+30,856);
        this.Line(new(0,0,0,.18f),28,new(58,859),end+new Vector2(0,3));
        this.Line(Colors.White,26,new(58,856),end);
        this.Line(UiKit.Blue,12,new(58,856),end);
        void Stop(float x,Color? fill=null){Shadow(new(x,856),28);this.Station(new(x,856),28,UiKit.Ink,8,fill);}
        Stop(58);
        BoldCentered(bus.Reverse?"R":"D",58,866,30);
        if(doors)
        {
            Stop(144,bus.DoorInterlock?UiKit.Yellow:null); // yellow while the open doors hold the bus
            this.Symbol(Kit,bus.DoorInterlock?"door-open":"door-closed",new(144,856),30,UiKit.Ink);
        }
        this.Plate(pill,32);
        DrawStyleBox(UiKit.Box(Colors.Transparent,32,UiKit.Ink,8),pill);
        this.Symbol(Kit,shift!=null?"banknote":Game.HarbourDrive?"ruler":"users",new(pill.Position.X+36,856),28,UiKit.Ink,2.8f);
        Bold(value,pill.Position.X+58,867,32);
    }

    // One action or warning: an icon, a few words and a line to the station with the key that answers it.
    // The doors need no words. The cab's instruments take the bottom of the view, so there it moves up.
    private void DrawPrompt(Prompt prompt)
    {
        bool key=prompt.Key!="",boarding=prompt.Icon=="users" && !key; // the ring fills while passengers move
        bool danger=prompt.Icon=="octagon-alert",warning=prompt.Icon is "triangle-alert" or "zap" or "x" or "map";
        var ink=danger?Colors.White:UiKit.Ink;
        string label=key && prompt.Icon is "door-open" or "door-closed"?"":prompt.Label;
        int size=Kit.Bold.FitSize(label,470,30); // clear of the kilometres beside it
        label=Elide(label,470,size,Kit.Bold);
        float words=label==""?0:18+Kit.Bold.Width(label,size);
        float width=words+(key?278:138),left=720-width/2,top=Game.CabView?150:764,middle=top+56;
        this.Plate(new(left,top,width,112),56,danger?UiKit.Red:warning?UiKit.Yellow:null);
        var icon=new Vector2(left+66,middle);
        if(boarding)
        {
            DrawArc(icon,36,0,Mathf.Tau,64,UiKit.Pending,7,true);
            float done=Game.Shift is {} fare?fare.Walk/fare.Walking:Game.Boarding/4;
            if(done>0)DrawArc(icon,36,-Mathf.Pi/2,-Mathf.Pi/2+Mathf.Tau*Mathf.Min(1,done),64,UiKit.Green,7,true);
        }
        this.Symbol(Kit,prompt.Icon,icon,boarding?38:64,ink,2.2f);
        if(label!="")Bold(label,left+116,middle+size*.34f,size,ink);
        if(!key)return;
        var station=new Vector2(left+width-72,middle);
        this.Line(danger?Colors.White:warning?UiKit.Ink:Game.HarbourDrive?UiKit.Blue:Game.Route.Color,16,
            new(left+122+words,middle),station);
        this.Station(station,36,UiKit.Ink,10);
        BoldCentered(prompt.Key,station.X,middle+15,42);
    }
}
