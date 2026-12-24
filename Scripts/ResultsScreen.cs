using Godot;
using System.Linq;

// The finished trip: eight figures, one dot per stop with a line about the picked one, and where to go next.
public partial class ResultsScreen : UiScreen
{
    private Label _title=null!,_detail=null!;
    private readonly Label[] _values=new Label[8],_captions=new Label[8];
    private Control _dots=null!;
    protected override bool Shown=>Game.Screen==AppScreen.Results && !Game.MapOpen;

    protected override void Build()
    {
        var title=Place(this,new HBoxContainer {Alignment=BoxContainer.AlignmentMode.Center,MouseFilter=MouseFilterEnum.Ignore},0,80,1440,48);
        title.AddThemeConstantOverride("separation",18);
        title.AddChild(new TextureRect {Texture=Kit.Icon("flag",36),CustomMinimumSize=new(36,48),SelfModulate=UiKit.Gold,
            ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,StretchMode=TextureRect.StretchModeEnum.KeepAspectCentered});
        _title=new Label {Name="Title"};
        _title.AddThemeFontOverride("font",Kit.Bold);_title.AddThemeFontSizeOverride("font_size",36);
        title.AddChild(_title);

        var icons=new[]{"clock","ruler","signpost","users","target","zap","octagon-alert","gauge"};
        for(int i=0;i<icons.Length;i++)
        {
            float x=250+i%4*238.5f,y=170+i/4*146;
            Plate(this,x,y,224,132);
            Glyph(this,icons[i],x+98,y+16,28,UiKit.Mint);
            _values[i]=Write(this,"",x,y+48,224,46,34,bold:true,align:HorizontalAlignment.Center);
            _captions[i]=Write(this,"",x,y+98,224,22,12,UiKit.Muted,align:HorizontalAlignment.Center);
        }

        Plate(this,250,474,940,108);
        _dots=Place(this,new Control {Name="Stops",MouseFilter=MouseFilterEnum.Ignore},264,492,912,32);
        _detail=Write(this,"",264,540,912,26,14,UiKit.Muted);
        _detail.ClipText=true;

        Tile(this,"Again","rotate-ccw","Drive again","R",477,640,Game.Restart);
        Tile(this,"Other","route","Other route","Enter",645,640,()=>Game.ShowScreen(AppScreen.Routes),primary:true);
        Tile(this,"MainPage","house","Main page","Q",813,640,()=>Game.ShowScreen(AppScreen.Main));
    }

    protected override void Refresh()
    {
        var route=Game.Route;
        _title.Text=Game.Abandoned?$"Route {route.Number} ended early":route.Stops[^1].Name;
        var served=Game.StopLog.Where(s=>!s.Missed).ToList();
        void Stat(int i,string value,string caption,bool bad=false)
        {
            _values[i].Text=value;_captions[i].Text=caption;
            _values[i].AddThemeColorOverride("font_color",bad?UiKit.Warn:UiKit.Paper);
        }
        Stat(0,Hud.Clock(Game.Elapsed),"Time");
        Stat(1,$"{Game.TripDistance/1000:0.0} km","Distance");
        Stat(2,$"{served.Count}/{route.Stops.Count}","Stops",Game.StopsMissed>0);
        Stat(3,$"{Game.Passengers}","Passengers");
        Stat(4,served.Count>0?$"{served.Average(s=>s.Offset):0.0} m":"—","Bay accuracy");
        Stat(5,$"{Game.TripContacts}","Contacts",Game.TripContacts>0);
        Stat(6,$"{Game.TripRedLights}","Red lights",Game.TripRedLights>0);
        Stat(7,$"{Game.TripSpeedingEvents}",Game.TripSpeedingEvents>0?$"Speeding, peak +{Game.TripSpeedingPeak:0} km/h":"Speeding",Game.TripSpeedingEvents>0);

        foreach(var old in _dots.GetChildren()){_dots.RemoveChild(old);old.QueueFree();}
        int count=route.Stops.Count;
        float pitch=Mathf.Min(38,912f/count),size=Mathf.Min(28,pitch-3),left=(912-pitch*count+pitch-size)/2;
        for(int i=0;i<count;i++)
        {
            int stop=i;
            var dot=Push(_dots,$"Stop{i}",left+i*pitch,(32-size)/2,size,size,()=>Pick(stop));
            dot.FocusMode=FocusModeEnum.None;
            bool reached=i<Game.StopLog.Count,missed=reached && Game.StopLog[i].Missed;
            var fill=!reached?UiKit.Edge:missed?UiKit.Warn:UiKit.Paper;
            foreach(var state in new[]{"normal","hover","pressed"})dot.AddThemeStyleboxOverride(state,UiKit.Box(fill,(int)size/2));
            if(reached)Glyph(dot,missed?"x":"check",size*.2f,size*.2f,(int)(size*.6f),UiKit.Ink);
        }
        Pick(Mathf.Clamp(Game.ResultStop,0,count-1));
    }

    internal void Pick(int stop)
    {
        Game.ResultStop=stop;
        for(int i=0;i<_dots.GetChildCount();i++)
        {
            var dot=(Button)_dots.GetChild(i);
            var box=(StyleBoxFlat)dot.GetThemeStylebox("normal").Duplicate();
            box.BorderColor=UiKit.Mint;
            box.BorderWidthLeft=box.BorderWidthTop=box.BorderWidthRight=box.BorderWidthBottom=i==stop?3:0;
            foreach(var state in new[]{"normal","hover","pressed"})dot.AddThemeStyleboxOverride(state,box);
        }
        string name=Game.Route.Stops[stop].Name;
        _detail.Text=stop>=Game.StopLog.Count?$"{stop+1}  ·  {name}  ·  not reached":
            Game.StopLog[stop] is {Missed:true}?$"{stop+1}  ·  {name}  ·  missed":
            $"{stop+1}  ·  {name}  ·  arrived {Hud.Clock(Game.StopLog[stop].Time)}  ·  {Game.StopLog[stop].Offset:0.0} m from the mark  ·  {Game.StopLog[stop].Boarded} on";
    }
}
