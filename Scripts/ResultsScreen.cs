using Godot;
using System;
using System.Linq;

// The finished trip: the route's stops or the shift's fares on a line with the picked one named, eight
// figures and where to go next.
public partial class ResultsScreen : UiScreen
{
    // What a finished service or shift shows. A stop is flagged when it went wrong and null if never reached.
    private sealed record Report(string Title,Color Line,int Count,Func<int,bool?> Flagged,Func<int,string> Detail,
        (string Icon,string Value,string Caption,bool Bad)[] Stats);

    private Label _title=null!;
    private Control _art=null!,_dots=null!;
    private Report _report=null!;
    private string _detail="";
    protected override bool Shown=>Game.Screen==AppScreen.Results && !Game.MapOpen;
    internal int Count=>_report.Count;

    protected override void Build()
    {
        _art=Canvas(Paint);
        _title=Write(this,"",296,70,1080,76,54,bold:true);_title.Name="Title";
        _dots=Place(this,new Control {Name="Stops",MouseFilter=MouseFilterEnum.Ignore},0,0,1440,900);
        Action("Again",new(230,660,200,170),330,46,UiKit.Blue,()=>("rotate-ccw","Again"),"R",Game.Restart);
        Action("Other",new(460,650,260,190),590,60,UiKit.Green,()=>Game.Shift==null?("route","Routes"):("map-pin","Taxi"),
            "Enter",Game.LeaveResults);
        Action("Stats",new(750,660,200,170),850,46,UiKit.Yellow,()=>("chart-column","Stats"),"S",Game.OpenResultStats);
        Action("MainPage",new(1010,660,200,170),1110,46,UiKit.Purple,()=>("house","Main"),"Q",()=>Game.ShowScreen(AppScreen.Main));
    }

    // The keys are Main's, so these never take the keyboard.
    private void Action(string name,Rect2 area,float x,float radius,Color ring,Func<(string Icon,string Text)> face,string key,
        System.Action pressed)=>
        Painted(this,name,area,pressed,(button,hot,_)=>
        {
            var (icon,text)=face();
            var at=new Vector2(x,730);
            button.StationButton(at,radius,ring,11,hot);
            button.Symbol(Kit,icon,at,(int)(radius*.9f),UiKit.Ink);
            button.PrintCentred(Kit.Bold,text,x,730+radius+40,26,UiKit.Ink);
            button.KeyCap(Kit,key,new Rect2(x+radius+14,698,RouteArt.KeyWidth(Kit,key),27));
        }).FocusMode=FocusModeEnum.None;

    protected override void Refresh()
    {
        _report=Game.Shift is {} shift?ShiftReport(shift):RouteReport();
        _title.Text=_report.Title;
        _title.AddThemeFontSizeOverride("font_size",Kit.Bold.FitSize(_title.Text,1080,54,30));
        foreach(Button action in GetChildren().OfType<Button>())action.QueueRedraw();

        foreach(var old in _dots.GetChildren()){_dots.RemoveChild(old);old.QueueFree();}
        int count=_report.Count;
        float pitch=1140f/Mathf.Max(1,count-1),radius=Mathf.Min(22,pitch*.36f),hit=Mathf.Min(70,pitch);
        for(int i=0;i<count;i++)
        {
            int stop=i;
            Painted(_dots,$"Stop{i}",new(StopX(i)-hit/2,196,hit,80),()=>Pick(stop),(dot,hot,_)=>PaintStop(dot,stop,radius,hot))
                .FocusMode=FocusModeEnum.None;
        }
        Pick(Mathf.Clamp(Game.ResultStop,0,count-1));
    }

    // The figures both kinds of trip end with.
    private (string,string,string,bool)[] Offences=>new[]
    {
        ("zap",$"{Game.TripContacts}","Contacts",Game.TripContacts>0),
        ("octagon-alert",$"{Game.TripRedLights}","Red lights",Game.TripRedLights>0),
        ("gauge",$"{Game.TripSpeedingEvents}",Game.TripSpeedingEvents>0?$"Speeding, peak +{Game.TripSpeedingPeak:0} km/h":"Speeding",
            Game.TripSpeedingEvents>0)
    };

    private Report RouteReport()
    {
        var route=Game.Route;
        return new(Game.Abandoned?"Ended early":route.Stops[^1].Name,route.Color,route.Stops.Count,
            i=>i<Game.StopLog.Count?Game.StopLog[i].Missed:null,
            i=>
            {
                string name=route.Stops[i].Name;
                return i>=Game.StopLog.Count?$"{i+1}  ·  {name}  ·  not reached":
                    Game.StopLog[i] is {Missed:true}?$"{i+1}  ·  {name}  ·  missed":
                    $"{i+1}  ·  {name}  ·  arrived {Hud.Clock(Game.StopLog[i].Time)}  ·  {Game.StopLog[i].Offset:0.0} m from the mark  ·  {Game.StopLog[i].Boarded} on";
            },
            new[]{
                Game.BeatenTime is {} beaten?("trophy",Hud.Clock(Game.Elapsed),$"New best, was {Hud.Clock(beaten)}",false):
                    ("clock",Hud.Clock(Game.Elapsed),"Time",false),
                ("ruler",$"{Game.TripDistance/1000:0.0} km","Distance",false),
                ("users",$"{Game.Passengers}","Passengers",false),
                ("target",Game.BayAccuracy is {} offset?$"{offset:0.0} m":"—","Bay accuracy",false),
                ("signpost",$"{Game.StopsServed}/{route.Stops.Count}","Stops",Game.StopsMissed>0)
            }.Concat(Offences).ToArray());
    }

    private Report ShiftReport(TaxiShift shift)
    {
        var fares=shift.Fares;
        return new((Game.Abandoned?"Ended early  ·  ":"")+$"HK$ {shift.Earned:0.0} earned",UiKit.Yellow,Main.ShiftFares,
            i=>i<fares.Count?!fares[i].Clean:null,
            i=>
            {
                if(i>=fares.Count)return $"{i+1}  ·  no fare";
                var fare=fares[i];
                string lost=string.Join(", ",new[]{(fare.Speeding,"speeding"),(fare.Contacts,"contact"),(fare.RedLights,"red light")}
                    .Where(o=>o.Item1>0).Select(o=>o.Item2));
                return $"{i+1}  ·  {fare.From} → {fare.To}  ·  {fare.Metres/1000:0.0} km  ·  {Hud.Clock(fare.Seconds)}  ·  HK$ {fare.Fare:0.0}  ·  "+
                    (fare.Clean?$"tip {fare.Tip:0.0}":$"no tip ({lost})");
            },
            new[]{
                ("clock",Hud.Clock(Game.Elapsed),"Time",false),
                ("ruler",$"{Game.TripDistance/1000:0.0} km","Distance",false),
                ("users",$"{fares.Count}/{Main.ShiftFares}","Fares",false),
                ("banknote",$"HK$ {fares.Sum(f=>f.Fare):0.0}","Meter",false),
                ("hand-coins",$"HK$ {fares.Sum(f=>f.Tip):0.0}","Tips",false)
            }.Concat(Offences).ToArray());
    }

    private float StopX(int i)=>_report.Count<2?720:150+i*1140f/(_report.Count-1);

    // Good stops are ticked, flagged ones yellow with a cross; the picked one is larger.
    private void PaintStop(Button dot,int i,float radius,bool hot)
    {
        var flagged=_report.Flagged(i);
        float r=i==Game.ResultStop?radius*1.36f:radius;
        var at=new Vector2(StopX(i),236);
        dot.StationButton(at,r,flagged!=null?UiKit.Ink:UiKit.Pending,Mathf.Min(9,r*.42f),hot,fill:flagged==true?UiKit.Yellow:null);
        if(flagged!=null && r>=12)dot.Symbol(Kit,flagged==true?"x":"check",at,(int)(r*1.1f),UiKit.Ink,3.2f);
    }

    internal void Pick(int stop)
    {
        Game.ResultStop=stop;
        foreach(var dot in _dots.GetChildren().Cast<Button>())
        {
            dot.ZIndex=dot.GetIndex()==stop?1:0; // the larger station lies over its neighbours
            dot.QueueRedraw();
        }
        _detail=_report.Detail(stop);
        _art.QueueRedraw();
    }

    private void Paint(Control art)
    {
        if(Game.Shift==null)art.Tag(Kit,new(120,70,150,76),Game.Route.Color,Game.Route.Number,56,14);
        else
        {
            art.DrawStyleBox(UiKit.Box(UiKit.Ink,14),new(120,70,150,76));
            art.VehicleArt(Kit,VehicleProfile.Taxi,new(128,76,134,64));
        }
        art.Line(_report.Line,20,new(150,236),new(1290,236));
        int stop=Mathf.Clamp(Game.ResultStop,0,_report.Count-1);
        int size=Kit.Bold.FitSize(_detail,1320,22);
        float width=Kit.Bold.Width(_detail,size);
        art.Print(Kit.Bold,_detail,Mathf.Clamp(StopX(stop)-width/2,60,Mathf.Max(60,1380-width)),312,size,
            _report.Flagged(stop)==true?UiKit.Red:UiKit.Ink);
        for(int i=0;i<_report.Stats.Length;i++)
        {
            var (icon,value,caption,bad)=_report.Stats[i];
            float x=170+i%4*290,y=430+i/4*130;
            bool best=i==0 && Game.BeatenTime!=null;
            art.Stat(Kit,icon,value,caption,new(x+34,y),30,Kit.Bold.FitSize(value,200,42),18,best?UiKit.Green:bad?UiKit.Red:UiKit.Ink,best);
        }
        art.Line(UiKit.Ink,20,new(330,730),new(1110,730));
    }
}
