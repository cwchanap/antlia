using Godot;
using System.Linq;

// The driving HUD: a card in each corner, the next turn at the top and one prompt at the bottom.
public partial class Hud
{
    public static readonly Rect2 PauseButton=new(1317,28,96,42);
    private static readonly Vector2 Dial=new(128,738),LimitSign=new(194,674);
    private static readonly Color Pending=new("35504d"),LimitRing=new("c85236"),LimitInk=new("253735");

    internal readonly record struct Prompt(string Icon,string Key,string Label);

    // What the driver needs to know or do now, the most urgent first. Null leaves the road clear.
    internal Prompt? CurrentPrompt
    {
        get
        {
            if(Game.Complete)return null;
            if(Game.NoticeTime>0)return new(Game.NoticeIcon,"",Game.Notice);
            if(OncomingLaneWarning)return new("triangle-alert","","Keep left");
            var bus=Game.Bus;
            if(Game.HarbourDrive)
                return Game.NearbyMapLimit() is {} limit?new("triangle-alert","",limit):
                    bus.DoorsOpen?new("door-closed","E","Close doors"):null;
            var route=Game.Route;var stop=route.Stops[Game.StopIndex];
            float distance=Game.TrackRoute().Distance;
            if(Game.IsAtStop())
                return !bus.DoorsOpen?new("door-open","E","Open doors"):
                    new("users","",stop.Passengers>0?$"{stop.Passengers} boarding":"Alighting");
            // Open doors hold the bus, so they come before any advice to drive somewhere.
            if(bus.DoorsOpen)return new("door-closed","E","Close doors");
            if(!Game.NearRoute(distance,20))return new("map","M","Find the route");
            return distance>stop.Distance+7?new("triangle-alert","R","Reverse or reset"):null;
        }
    }

    // How far the next stop of the service is along the route.
    internal string StopDistance=>$"{Mathf.Max(0,Game.Route.Stops[Game.StopIndex].Distance-Game.TrackRoute().Distance):0} m";

    private void DrawDrive()
    {
        if(Game.Bus==null)return;
        if(Game.PauseShown){DrawRect(new(0,0,1440,900),UiKit.Dim);return;}
        // Free and guided drives keep no service progress: tracking there would search the whole route every draw.
        var projection=Game.HarbourDrive?default:Game.TrackRoute();
        string street=Game.CurrentStreet();
        if(Game.Complete)DrawRect(new(0,0,1440,900),UiKit.Dim); // the results are controls above this
        else
        {
            float below=Game.HarbourDrive?DrawDriveCard(street):DrawServiceCard();
            DrawSignal(below+12);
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

    // Route number, next stop, distance and a bar with one mark per stop. Returns the card's lower edge.
    private float DrawServiceCard()
    {
        var route=Game.Route;int next=Game.StopIndex,count=route.Stops.Count;
        Panel(28,28,390,92);
        NumberBlock(new(28,28,76,92),route.Color,route.Number,40);
        TextFit(route.Stops[next].Name,118,62,286,22);
        Symbol("map-pin",118,71,14,_mint);
        Text(StopDistance,137,83,13);
        TextRight($"{next+1}/{count}",404,83,13,_muted);
        float gap=count>40?1:3,unit=(286-gap*(count-1))/(count+2),x=118;
        for(int i=0;i<count;i++)
        {
            float width=i==next?unit*3:unit;
            var color=i==next?UiKit.Gold:i>next?Pending:i<Game.StopLog.Count && Game.StopLog[i].Missed?UiKit.Warn:_mint;
            DrawRect(new(x,100,width,5),color);
            x+=width+gap;
        }
        return 120;
    }

    // Vehicle and street, with the itinerary's name on a guided drive.
    private float DrawDriveCard(string street)
    {
        var guide=Game.ActiveFreeDriveGuide;
        street=TitleCase(street);
        float width=guide!=null?446:Mathf.Clamp(116+TextWidth(street,22),288,446);
        Panel(28,28,width,66);
        DrawVehicleIcon(this,Game.Bus.Profile,new(40,46),1.15f);
        TextFit(street,120,guide==null?68:57,width-108,22);
        if(guide!=null)Text(FreeDriveCabLabel(guide),120,81,12,_mint);
        return 94;
    }

    // A rounded block of the route's colour on the left side of a card.
    private void NumberBlock(Rect2 area,Color color,string number,int size,bool roundBottom=true)
    {
        var box=UiKit.Box(color);
        box.CornerRadiusTopRight=box.CornerRadiusBottomRight=0;
        if(!roundBottom)box.CornerRadiusBottomLeft=0;
        DrawStyleBox(box,area);
        while(TextWidth(number,size)>area.Size.X-10)size--; // "296M" and "81K" do not fit at full size
        TextCentered(number,area.GetCenter().X,area.GetCenter().Y+size*.36f,size,_paper);
    }

    private void DrawSignal(float top)
    {
        var (signal,metres)=Game.NextSignal(Game.Bus.GlobalTransform);
        if(signal==null)return;
        string distance=$"{metres:0} m";
        Panel(28,top,112+TextWidth(distance,18),48);
        for(int i=0;i<3;i++)
        {
            bool on=i==0?signal.Aspect is SignalAspect.Red or SignalAspect.RedAmber:
                i==1?signal.Aspect is SignalAspect.Amber or SignalAspect.RedAmber:signal.Aspect==SignalAspect.Green;
            DrawCircle(new(53+i*24,top+24),9,on?new Color(new[]{"ff6551","ffc453","71edac"}[i]):new Color("34423e"),true,-1,true);
        }
        Text(distance,120,top+31,18);
    }

    private void DrawTurn(float distance)
    {
        if(!Game.NearRoute(distance,20) || Game.Route.Path.NextTurn(distance,220) is not { } turn)return;
        float metres=Mathf.Max(0,turn.Distance-distance);
        string head=metres<10?"NOW":$"{metres:0} m",street=turn.Street==""?"":TitleCase(turn.Street);
        float text=Mathf.Max(Kit.Bold.GetStringSize(head,HorizontalAlignment.Left,-1,28).X,TextWidth(street,13));
        float width=Mathf.Max(194,text+112),left=720-width/2;
        Panel(left,28,width,76);
        Symbol(turn.Direction>0?"corner-up-left":"corner-up-right",left+22,40,52,_mint);
        Bold(head,left+90,street==""?76:64,28,_paper);
        if(street!="")Text(street,left+90,88,13,_muted);
    }

    private void Bold(string text,float x,float y,int size,Color color)=>
        DrawString(Kit.Bold,new(x,y),text,HorizontalAlignment.Left,-1,size,color);
    private void BoldCentered(string text,float middle,float y,int size,Color color)=>
        Bold(text,middle-Kit.Bold.GetStringSize(text,HorizontalAlignment.Left,-1,size).X/2,y,size,color);

    private void DrawPauseButton()
    {
        var centre=new Vector2(1338,49);
        DrawCircle(centre,21,_panel,true,-1,true);
        DrawArc(centre,21,0,Mathf.Tau,40,_edge,1,true);
        Symbol("pause",centre.X-9,centre.Y-9,18,_paper);
        DrawStyleBox(UiKit.Box(_panel,13),new(1368,37,44,25));
        TextCentered("Esc",1390,54,12,_paper);
        if(!AudioServer.IsBusMute(0))return;
        DrawCircle(new(1286,49),17,_panel,true,-1,true); // muted with V
        Symbol("volume-x",1277,40,18,_muted);
    }

    // A round dial filled up to the vehicle's top speed, with the posted limit on its shoulder.
    private void DrawDial()
    {
        var bus=Game.Bus;bool over=Game.Overspeeding;
        const float start=Mathf.Pi*.75f,sweep=Mathf.Pi*1.5f;
        DrawCircle(Dial,86,_panel,true,-1,true);
        DrawArc(Dial,77,start,start+sweep,64,_edge,9,true);
        float fill=Mathf.Clamp(bus.Kmh/bus.Profile.TopKmh,0,1);
        if(fill>.005f)DrawArc(Dial,77,start,start+sweep*fill,64,over?UiKit.Danger:_mint,9,true);
        BoldCentered($"{bus.Kmh:0}",Dial.X,Dial.Y+17,58,over?UiKit.Danger:_paper);
        TextCentered("km/h",Dial.X,Dial.Y+40,13,_muted);
        if(SpeedLimitBadge is not int limit)return;
        if(over)DrawCircle(LimitSign,36,new Color(UiKit.Danger,.35f),true,-1,true);
        float ring=over?8:6;
        DrawCircle(LimitSign,28,over?UiKit.Gold:_paper,true,-1,true);
        DrawArc(LimitSign,28-ring/2,0,Mathf.Tau,48,over?UiKit.Danger:LimitRing,ring,true);
        BoldCentered(limit.ToString(),LimitSign.X,LimitSign.Y+8,22,LimitInk);
    }

    // Gear, doors and who is aboard. Off a service the last tile counts kilometres instead.
    private void DrawTiles()
    {
        var bus=Game.Bus;float x=36;
        Rect2 Tile(float width)
        {
            var area=new Rect2(x,834,width,48);x+=width+8;
            DrawStyleBox(UiKit.Box(_panel,10),area);
            return area;
        }
        BoldCentered(bus.Reverse?"R":"D",Tile(52).GetCenter().X,866,24,_mint);
        if(bus.Profile.Doors)
        {
            var area=Tile(52);
            Symbol(bus.DoorInterlock?"door-open":"door-closed",area.Position.X+14,846,24,bus.DoorInterlock?UiKit.Gold:_mint);
        }
        string icon=Game.HarbourDrive?"ruler":"users";
        string value=Game.HarbourDrive?$"{Game.TripDistance/1000:0.00} km":$"{Game.OnBoard}";
        var last=Tile(56+TextWidth(value,17));
        Symbol(icon,last.Position.X+14,848,20,_mint);
        Text(value,last.Position.X+42,864,17);
    }

    // One action or warning: an icon, the key that answers it and a few words. The cab's instruments
    // take the bottom of the view, so there it moves up, below the corner card: a long notice reaches over it.
    private void DrawPrompt(Prompt prompt)
    {
        bool boarding=prompt.Icon=="users",key=prompt.Key!="";
        float icon=boarding?56:40,label=TextWidth(prompt.Label,20);
        float width=24+icon+16+(key?68:0)+label+24,left=720-width/2;
        float top=Game.CabView?130:798;
        Panel(left,top,width,80);
        var color=prompt.Icon switch {"triangle-alert" or "zap" or "x"=>UiKit.Warn,"octagon-alert"=>UiKit.Danger,"map"=>UiKit.Gold,_=>_mint};
        float x=left+24;
        if(boarding)
        {
            var centre=new Vector2(x+28,top+40);
            DrawArc(centre,25,0,Mathf.Tau,48,_edge,5,true);
            if(Game.Boarding>0)DrawArc(centre,25,-Mathf.Pi/2,-Mathf.Pi/2+Mathf.Tau*Mathf.Min(1,Game.Boarding/4),48,_mint,5,true);
            Symbol(prompt.Icon,x+14,top+26,28,color);
        }
        else Symbol(prompt.Icon,x,top+20,40,color);
        x+=icon+16;
        if(key)
        {
            var cap=UiKit.Box(_paper,10);
            cap.BorderColor=new("9aa89f");cap.BorderWidthBottom=5;
            DrawStyleBox(cap,new(x,top+14,52,52));
            BoldCentered(prompt.Key,x+26,top+47,28,UiKit.Ink);
            x+=68;
        }
        Text(prompt.Label,x,top+47,20);
    }
}
