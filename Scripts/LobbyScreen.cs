using Godot;

// Choose a mode: the left half is the bus route service, the right half is free drive.
public partial class LobbyScreen : UiScreen
{
    private Button _route=null!,_free=null!;
    private Font _titles=null!;
    private bool _freeChosen; // which half gets the focus on the way back
    protected override bool Shown=>Game.Screen==AppScreen.Lobby;

    protected override void Build()
    {
        _titles=Kit.Spaced(-2);
        _route=Half("Route",new(0,0,620,900),()=>{_freeChosen=false;Game.ShowScreen(AppScreen.Routes);},PaintRoute);
        _free=Half("Free",new(740,0,700,900),()=>{_freeChosen=true;Game.ShowScreen(AppScreen.FreeDrive);},PaintFree);
        Header("");
    }

    private Button Half(string name,Rect2 area,System.Action pressed,System.Action<Button,bool> paint)
    {
        // The pointer moves the keyboard's choice with it, so one half answers at a time.
        var half=Painted(this,name,area,pressed,(button,_,focused)=>paint(button,focused));
        half.MouseEntered+=half.GrabFocus;
        return half;
    }

    // The chosen half draws heavier lines and underlines its name.
    private void Title(Button half,string text,float x,bool chosen)
    {
        float width=_titles.Width(text,92);
        half.DrawRect(new(x,756,width+28,112),UiKit.Paper); // a line runs into the words and out below them
        half.Print(_titles,text,x+14,838,92,UiKit.Ink);
        if(chosen)half.Line(UiKit.Blue,12,new(x+20,862),new(x+width+8,862));
    }

    private void PaintRoute(Button half,bool chosen)
    {
        half.Line(Game.Route.Color,chosen?46:34,new(300,920),new(300,640),new(220,560),new(220,470),new(300,390),new(300,150));
        foreach(var at in new Vector2[]{new(300,650),new(220,515),new(300,268)})half.Station(at,chosen?23:20,UiKit.Ink,9);
        half.StationButton(new(300,150),34,UiKit.Ink,11,false,chosen);
        half.VehicleArt(Kit,VehicleProfile.Bus,new(346,200,236,364),Game.Route.Number);
        float tag=Kit.Bold.Width(Game.Route.Number,44)+36;
        half.Tag(Kit,new(364,118,tag,62),Game.Route.Color,Game.Route.Number,44);
        Title(half,"Bus route",70,chosen);
    }

    private void PaintFree(Button half,bool chosen)
    {
        float width=chosen?32:22;
        half.Line(UiKit.Green,width,new(800,160),new(980,160),new(1090,270),new(1090,520),new(1200,630),new(1460,630));
        half.Line(UiKit.Blue,width,new(860,-20),new(860,330),new(1010,480),new(1460,480));
        half.Line(UiKit.Purple,width,new(1330,-20),new(1330,210),new(1230,310),new(1000,310),new(820,490),new(820,560));
        half.Line(UiKit.Yellow,width,new(800,640),new(930,640),new(1180,390),new(1180,-20));
        foreach(var at in new Vector2[]{new(800,160),new(980,160),new(1180,150),new(860,200),new(820,560),new(800,640),new(1090,420)})
            half.Station(at,chosen?23:20,UiKit.Ink,9);
        half.StationButton(new(1010,480),30,UiKit.Ink,10,false,chosen);
        half.VehicleArt(Kit,VehicleProfile.Taxi,new(1196,527,236,100));
        half.VehicleArt(Kit,VehicleProfile.Minibus,new(1206,363,226,106));
        Title(half,"Free drive",836,chosen);
    }

    protected override void Refresh()
    {
        _route.QueueRedraw();
        (_freeChosen?_free:_route).GrabFocus();
    }
}
