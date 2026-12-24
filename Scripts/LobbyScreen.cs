using Godot;

// Choose a mode: a bus route service or free drive.
public partial class LobbyScreen : UiScreen
{
    private Button _route=null!,_free=null!;
    private Control _routeArt=null!;
    private Label _routes=null!,_places=null!;
    private bool _freeChosen; // which card gets the focus on the way back
    protected override bool Shown=>Game.Screen==AppScreen.Lobby;

    protected override void Build()
    {
        Header("Choose a mode");
        _route=Mode("Route",130,"route","Bus route",()=>{_freeChosen=false;Game.ShowScreen(AppScreen.Routes);});
        _free=Mode("Free",750,"compass","Free drive",()=>{_freeChosen=true;Game.ShowScreen(AppScreen.FreeDrive);});
        // Stand-ins drawn in code until the lobby has key art.
        _routeArt=Picture(_route,canvas=>Game.Hud.DrawRouteArt(canvas,new(Vector2.Zero,canvas.Size)));
        Picture(_free,canvas=>Game.Hud.DrawVehicleArt(canvas,canvas.Size));
        _routes=Stat(_route,"signpost",150,"");
        Stat(_route,"bus-front",290,"Double-decker");
        Stat(_free,"car",150,$"{Main.FreeDriveVehicles.Length} vehicles");
        _places=Stat(_free,"map-pin",290,"");
    }

    private Button Mode(string name,float x,string icon,string title,System.Action pressed)
    {
        var card=Push(this,name,x,210,560,560,pressed,"ModeCard");
        card.MouseEntered+=card.GrabFocus;
        Plate(card,32,436,80,80,UiKit.Box(UiKit.Mint,40));
        Glyph(card,icon,50,454,44,UiKit.Ink);
        Write(card,title,134,436,400,46,34,bold:true);
        return card;
    }

    private Control Picture(Button card,System.Action<Control> draw)
    {
        var art=Place(card,new Control {ClipContents=true,MouseFilter=MouseFilterEnum.Ignore},2,2,556,378);
        art.Draw+=()=>draw(art);
        return art;
    }

    private Label Stat(Button card,string icon,float x,string text)
    {
        Glyph(card,icon,x-16,494,19,UiKit.Mint);
        return Write(card,text,x+9,491,160,24,15);
    }

    protected override void Refresh()
    {
        _routes.Text=$"{Game.Routes.Count} routes";
        _places.Text=$"{Game.FreeDrivePlaces.Count} places";
        Game.Hud.ShowRouteMap(Game.Route);
        _routeArt.QueueRedraw();
        (_freeChosen?_free:_route).GrabFocus();
    }
}
