using Godot;

// Choose a mode, left to right: the bus route service, a taxi shift or free drive.
public partial class LobbyScreen : UiScreen
{
    private Button _route=null!,_taxi=null!,_free=null!,_chosen=null!; // which one gets the focus on the way back
    private Font _titles=null!;
    protected override bool Shown=>Game.Screen==AppScreen.Lobby;

    protected override void Build()
    {
        _titles=Kit.Spaced(-2);
        _route=Choice("Route",new(0,0,456,900),AppScreen.Routes,PaintRoute);
        _taxi=Choice("Taxi",new(504,0,432,900),AppScreen.Taxi,PaintTaxi);
        _free=Choice("Free",new(984,0,456,900),AppScreen.FreeDrive,PaintFree);
        _chosen=_route;
        Header("");
    }

    private Button Choice(string name,Rect2 area,AppScreen screen,System.Action<Button,bool> paint)
    {
        // The pointer moves the keyboard's choice with it, so one column answers at a time.
        var choice=Painted(this,name,area,()=>{_chosen=GetNode<Button>(name);Game.ShowScreen(screen);},
            (button,_,focused)=>paint(button,focused));
        choice.MouseEntered+=choice.GrabFocus;
        return choice;
    }

    // The chosen column draws heavier lines and underlines its name.
    private void Title(Button choice,string text,float x,bool chosen)
    {
        float width=_titles.Width(text,84);
        choice.DrawRect(new(x,756,width+28,112),UiKit.Paper); // a line runs into the words and out below them
        choice.Print(_titles,text,x+14,836,84,UiKit.Ink);
        if(chosen)choice.Line(UiKit.Blue,12,new(x+20,862),new(x+width+8,862));
    }

    private void PaintRoute(Button choice,bool chosen)
    {
        choice.Line(Game.Route.Color,chosen?46:34,new(130,920),new(130,640),new(80,590),new(80,450),new(130,400),new(130,170));
        foreach(var at in new Vector2[]{new(130,660),new(80,520),new(130,290)})choice.Station(at,chosen?23:20,UiKit.Ink,9);
        choice.StationButton(new(130,170),34,UiKit.Ink,11,false,chosen);
        choice.VehicleArt(Kit,VehicleProfile.Bus,new(168,215,236,364),Game.Route.Number);
        float tag=Kit.Bold.Width(Game.Route.Number,44)+36;
        choice.Tag(Kit,new(192,138,tag,62),Game.Route.Color,Game.Route.Number,44);
        Title(choice,"Bus route",40,chosen);
    }

    // One line from a fare's pick up to its drop off.
    private void PaintTaxi(Button choice,bool chosen)
    {
        choice.Line(UiKit.Yellow,chosen?46:34,new(600,920),new(600,620),new(700,520),new(820,520),new(850,490),new(850,210));
        foreach(var at in new Vector2[]{new(720,520),new(850,370)})choice.Station(at,chosen?21:18,UiKit.Ink,9);
        foreach(var (at,icon,focus) in new[]{(new Vector2(600,660),"users",false),(new Vector2(850,210),"flag",chosen)})
        {
            choice.StationButton(at,34,UiKit.Ink,11,false,focus);
            choice.Symbol(Kit,icon,at,32,UiKit.Ink,2.6f);
        }
        choice.VehicleArt(Kit,VehicleProfile.Taxi,new(545,240,260,110.5f));
        Title(choice,"Taxi",625,chosen);
    }

    private void PaintFree(Button choice,bool chosen)
    {
        float width=chosen?32:22;
        choice.Line(UiKit.Green,width,new(1010,170),new(1140,170),new(1250,280),new(1250,520),new(1350,620),new(1460,620));
        choice.Line(UiKit.Blue,width,new(1060,-20),new(1060,340),new(1190,470),new(1460,470));
        choice.Line(UiKit.Purple,width,new(1380,-20),new(1380,210),new(1280,310),new(1110,310),new(1010,410),new(1010,640));
        foreach(var at in new Vector2[]{new(1010,170),new(1140,170),new(1060,230),new(1010,640),new(1250,270)})
            choice.Station(at,chosen?23:20,UiKit.Ink,9);
        choice.StationButton(new(1190,470),30,UiKit.Ink,10,false,chosen);
        choice.VehicleArt(Kit,VehicleProfile.Minibus,new(1140,340,226,106));
        choice.VehicleArt(Kit,VehicleProfile.Car,new(1110,520,236,96));
        Title(choice,"Free drive",1006,chosen);
    }

    protected override void Refresh()
    {
        _route.QueueRedraw();
        _chosen.GrabFocus();
    }
}
