using Godot;

// The main page: title, Start game, Config and Exit.
public partial class MainScreen : UiScreen
{
    private Button _start=null!;
    protected override bool Shown=>Game.Screen==AppScreen.Main;

    protected override void Build()
    {
        Glyph(this,"bus-front",94,158,68,UiKit.Gold);
        Write(this,"ANTILA",180,140,600,100,76,bold:true,spacing:6);
        Write(this,"HONG KONG BUS DRIVING",100,238,600,28,18,UiKit.Mint,spacing:5);
        _start=Entry("Start","play","Start game",390,()=>Game.ShowScreen(AppScreen.Lobby),"Primary");
        Entry("Config","settings","Config",476,Game.OpenConfig);
        Entry("Exit","log-out","Exit",562,()=>Game.QuitGame());
    }

    private Button Entry(string name,string icon,string text,float y,System.Action pressed,string variation="")
    {
        var button=IconButton(this,name,icon,text,96,y,340,70,28,pressed,variation);
        button.Alignment=HorizontalAlignment.Left;
        button.AddThemeFontOverride("font",Kit.Bold);
        button.AddThemeFontSizeOverride("font_size",24);
        // The theme's boxes have no inner margin, so shift the content with one of its own.
        foreach(var state in new[]{"normal","hover","pressed"})
        {
            var box=(StyleBox)Kit.Theme.GetStylebox(state,variation==""?"Button":variation).Duplicate();
            box.ContentMarginLeft=28;
            button.AddThemeStyleboxOverride(state,box);
        }
        return button;
    }

    protected override void Refresh()=>_start.GrabFocus();
}
