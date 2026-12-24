using Godot;

// Over a paused drive: resume, restart, end the route, config or the main page.
public partial class PauseScreen : UiScreen
{
    private Label _restart=null!,_end=null!;
    protected override bool Shown=>Game.PauseShown;

    protected override void Build()
    {
        var title=Place(this,new HBoxContainer {Alignment=BoxContainer.AlignmentMode.Center,MouseFilter=MouseFilterEnum.Ignore},0,194,1440,48);
        title.AddThemeConstantOverride("separation",18);
        title.AddChild(new TextureRect {Texture=Kit.Icon("pause",36),CustomMinimumSize=new(36,48),SelfModulate=UiKit.Mint,
            ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,StretchMode=TextureRect.StretchModeEnum.KeepAspectCentered});
        var paused=new Label {Text="Paused"};
        paused.AddThemeFontOverride("font",Kit.Bold);paused.AddThemeFontSizeOverride("font_size",38);
        title.AddChild(paused);

        Tile(this,"Resume","play","Resume","Esc",309,300,Game.TogglePause,primary:true);
        _restart=Tile(this,"Restart","rotate-ccw","Restart","R",477,300,Game.Restart).GetNode<Label>("Caption");
        _end=Tile(this,"End","flag","End route","Tab",645,300,Game.EndDrive).GetNode<Label>("Caption");
        Tile(this,"Config","settings","Config","O",813,300,Game.OpenConfig);
        Tile(this,"MainPage","house","Main page","Q",981,300,()=>Game.ShowScreen(AppScreen.Main));

        Plate(this,300,520,840,155);
        Controls(542,false);
    }

    protected override void Refresh()
    {
        // A guided drive has no start of its own to go back to: R starts the selected bus service.
        _restart.Text=Game.HarbourDrive && !Game.Roaming?$"Route {Game.Route.Number}":"Restart";
        _end.Text=Game.HarbourDrive?"End drive":"End route";
    }
}
