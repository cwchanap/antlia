using Godot;

// The main page: the title over three lines that reach Start, Config and Exit, and a bus drawn as a line.
public partial class MainScreen : UiScreen
{
    private Button _start=null!;
    private Control _art=null!;
    private Font _title=null!,_labels=null!;
    protected override bool Shown=>Game.Screen==AppScreen.Main;

    protected override void Build()
    {
        _title=Kit.Spaced(-9);_labels=Kit.Spaced(-1);
        _art=Canvas(Paint);
        _start=Entry("Start",new(52,300,364,188),new(120,420),56,13,"play",54,"Start",92,new(204,388),
            ()=>Game.ShowScreen(AppScreen.Lobby));
        Entry("Config",new(56,494,340,122),new(120,570),38,10,"settings",40,"Config",56,new(188,538),Game.OpenConfig);
        Entry("Exit",new(56,624,340,122),new(120,700),38,10,"log-out",38,"Exit",56,new(188,668),()=>Game.QuitGame());
    }

    private Button Entry(string name,Rect2 area,Vector2 station,float radius,float ring,string icon,int size,
        string label,int text,Vector2 at,System.Action pressed)=>
        Painted(this,name,area,pressed,(button,hot,focused)=>
        {
            button.StationButton(station,radius,UiKit.Ink,ring,hot,focused);
            button.Symbol(Kit,icon,station+new Vector2(icon=="play"?4:icon=="log-out"?2:0,0),size,UiKit.Ink,icon=="play"?3:2.4f);
            button.Print(_labels,label,at.X,at.Y,text,UiKit.Ink);
        });

    private void Paint(Control art)
    {
        art.Line(UiKit.Green,22,new(-20,700),new(700,700),new(838,562),new(920,562));
        art.Line(UiKit.Blue,22,new(-20,570),new(640,570),new(790,420),new(790,250),new(920,250));
        art.Line(UiKit.Red,22,new(-20,420),new(870,420));

        // The bus, drawn with the map's own strokes. Each stroke is centred on its outline.
        void Outline(Rect2 area,int radius,Color colour,Color fill)=>
            art.DrawStyleBox(UiKit.Box(fill,radius+11,colour,22),area.Grow(11));
        Outline(new(920,142,320,196),26,UiKit.Blue,Colors.White);
        art.DrawRect(new(1069,142,22,196),UiKit.Blue);
        Outline(new(920,480,320,146),26,UiKit.Green,Colors.White);
        Outline(new(870,88,420,690),54,UiKit.Red,Colors.Transparent);
        art.DrawStyleBox(UiKit.Box(UiKit.Ink,41),new(960,368,240,82));
        art.PrintCentred(_labels,Game.Route.Number,1080,430,60,Colors.White);
        art.Line(UiKit.Ink,46,new(936,790),new(936,824));
        art.Line(UiKit.Ink,46,new(1224,790),new(1224,824));
        art.Line(UiKit.Red,22,new(870,500),new(812,500),new(812,560));
        art.Line(UiKit.Red,22,new(1290,500),new(1348,500),new(1348,560));
        art.Station(new(948,704),28,UiKit.Ink,9);
        art.Station(new(1212,704),28,UiKit.Ink,9);
        art.Line(UiKit.Yellow,22,new(1030,704),new(1130,704));
        art.Print(_title,"Antila",62,252,212,UiKit.Ink);
    }

    protected override void Refresh()
    {
        _art.QueueRedraw(); // the blind shows the chosen route
        _start.GrabFocus();
    }
}
