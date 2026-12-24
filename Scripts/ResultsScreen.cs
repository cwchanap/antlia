using Godot;
using System.Linq;

// The finished trip: the route's stops on its line with the picked one named, eight figures and where to go next.
public partial class ResultsScreen : UiScreen
{
    private static readonly string[] Icons={"clock","ruler","users","target","signpost","zap","octagon-alert","gauge"};
    private Label _title=null!;
    private Control _art=null!,_dots=null!;
    private readonly (string Value,string Caption,bool Bad)[] _stats=new (string,string,bool)[8];
    private string _detail="";
    protected override bool Shown=>Game.Screen==AppScreen.Results && !Game.MapOpen;

    protected override void Build()
    {
        _art=Canvas(Paint);
        _title=Write(this,"",296,70,1080,76,54,bold:true);_title.Name="Title";
        _dots=Place(this,new Control {Name="Stops",MouseFilter=MouseFilterEnum.Ignore},0,0,1440,900);
        Action("Again",new(320,660,200,170),420,46,UiKit.Blue,"rotate-ccw","R","Again",Game.Restart);
        Action("Other",new(590,650,260,190),720,60,UiKit.Green,"route","Enter","Routes",()=>Game.ShowScreen(AppScreen.Routes));
        Action("MainPage",new(920,660,200,170),1020,46,UiKit.Purple,"house","Q","Main",()=>Game.ShowScreen(AppScreen.Main));
    }

    // The keys are Main's, so these never take the keyboard.
    private void Action(string name,Rect2 area,float x,float radius,Color ring,string icon,string key,string text,System.Action pressed)=>
        Painted(this,name,area,pressed,(button,hot,_)=>
        {
            var at=new Vector2(x,730);
            button.StationButton(at,radius,ring,11,hot);
            button.Symbol(Kit,icon,at,(int)(radius*.9f),UiKit.Ink);
            button.PrintCentred(Kit.Bold,text,x,730+radius+40,26,UiKit.Ink);
            button.KeyCap(Kit,key,new Rect2(x+radius+14,698,RouteArt.KeyWidth(Kit,key),27));
        }).FocusMode=FocusModeEnum.None;

    protected override void Refresh()
    {
        var route=Game.Route;
        _title.Text=Game.Abandoned?"Ended early":route.Stops[^1].Name;
        int size=54;
        while(size>30 && Kit.Bold.Width(_title.Text,size)>1080)size--;
        _title.AddThemeFontSizeOverride("font_size",size);

        var served=Game.StopLog.Where(s=>!s.Missed).ToList();
        _stats[0]=(Hud.Clock(Game.Elapsed),"Time",false);
        _stats[1]=($"{Game.TripDistance/1000:0.0} km","Distance",false);
        _stats[2]=($"{Game.Passengers}","Passengers",false);
        _stats[3]=(served.Count>0?$"{served.Average(s=>s.Offset):0.0} m":"—","Bay accuracy",false);
        _stats[4]=($"{served.Count}/{route.Stops.Count}","Stops",Game.StopsMissed>0);
        _stats[5]=($"{Game.TripContacts}","Contacts",Game.TripContacts>0);
        _stats[6]=($"{Game.TripRedLights}","Red lights",Game.TripRedLights>0);
        _stats[7]=($"{Game.TripSpeedingEvents}",Game.TripSpeedingEvents>0?$"Speeding, peak +{Game.TripSpeedingPeak:0} km/h":"Speeding",
            Game.TripSpeedingEvents>0);

        foreach(var old in _dots.GetChildren()){_dots.RemoveChild(old);old.QueueFree();}
        int count=route.Stops.Count;
        float pitch=1140f/Mathf.Max(1,count-1),radius=Mathf.Min(22,pitch*.36f),hit=Mathf.Min(70,pitch);
        for(int i=0;i<count;i++)
        {
            int stop=i;
            Painted(_dots,$"Stop{i}",new(StopX(i)-hit/2,196,hit,80),()=>Pick(stop),(dot,hot,_)=>PaintStop(dot,stop,radius,hot))
                .FocusMode=FocusModeEnum.None;
        }
        Pick(Mathf.Clamp(Game.ResultStop,0,count-1));
    }

    private float StopX(int i)=>Game.Route.Stops.Count<2?720:150+i*1140f/(Game.Route.Stops.Count-1);

    // Served stops are ticked, missed ones yellow with a cross; the picked one is larger.
    private void PaintStop(Button dot,int i,float radius,bool hot)
    {
        bool reached=i<Game.StopLog.Count,missed=reached && Game.StopLog[i].Missed;
        float r=i==Game.ResultStop?radius*1.36f:radius;
        var at=new Vector2(StopX(i),236);
        dot.StationButton(at,r,reached?UiKit.Ink:UiKit.Pending,Mathf.Min(9,r*.42f),hot,fill:missed?UiKit.Yellow:null);
        if(reached && r>=12)dot.Symbol(Kit,missed?"x":"check",at,(int)(r*1.1f),UiKit.Ink,3.2f);
    }

    internal void Pick(int stop)
    {
        Game.ResultStop=stop;
        foreach(var dot in _dots.GetChildren().Cast<Button>())
        {
            dot.ZIndex=dot.GetIndex()==stop?1:0; // the larger station lies over its neighbours
            dot.QueueRedraw();
        }
        string name=Game.Route.Stops[stop].Name;
        _detail=stop>=Game.StopLog.Count?$"{stop+1}  ·  {name}  ·  not reached":
            Game.StopLog[stop] is {Missed:true}?$"{stop+1}  ·  {name}  ·  missed":
            $"{stop+1}  ·  {name}  ·  arrived {Hud.Clock(Game.StopLog[stop].Time)}  ·  {Game.StopLog[stop].Offset:0.0} m from the mark  ·  {Game.StopLog[stop].Boarded} on";
        _art.QueueRedraw();
    }

    private void Paint(Control art)
    {
        var route=Game.Route;
        art.Tag(Kit,new(120,70,150,76),route.Color,route.Number,56,14);
        art.Line(route.Color,20,new(150,236),new(1290,236));
        int stop=Mathf.Clamp(Game.ResultStop,0,route.Stops.Count-1);
        bool missed=stop<Game.StopLog.Count && Game.StopLog[stop].Missed;
        float width=Kit.Bold.Width(_detail,22);
        art.Print(Kit.Bold,_detail,Mathf.Clamp(StopX(stop)-width/2,60,Mathf.Max(60,1380-width)),312,22,missed?UiKit.Red:UiKit.Ink);
        for(int i=0;i<_stats.Length;i++)
        {
            var (value,caption,bad)=_stats[i];
            float x=170+i%4*290,y=430+i/4*130;
            var colour=bad?UiKit.Red:UiKit.Ink;
            art.Station(new(x+34,y),30,colour,8);
            art.Symbol(Kit,Icons[i],new(x+34,y),30,colour);
            art.Print(Kit.Bold,value,x+84,y+4,42,colour);
            art.Print(Kit.Font,caption,x+85,y+30,18,UiKit.Muted);
        }
        art.Line(UiKit.Ink,20,new(420,730),new(1020,730));
    }
}
