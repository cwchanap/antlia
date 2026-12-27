using Godot;

// Over a paused drive: resume, restart, end the route, config or the main page, as stations on one line.
public partial class PauseScreen : UiScreen
{
    private Label _restart=null!,_end=null!;
    protected override bool Shown=>Game.PauseShown;

    protected override void Build()
    {
        Canvas(art=>art.Line(UiKit.Ink,26,new(-20,430),new(1220,430)));
        Stop("Resume",new(118,278,304,390),270,140,UiKit.Green,"play","","Resume",Game.TogglePause);
        _restart=Stop("Restart",new(456,336,208,296),560,82,UiKit.Blue,"rotate-ccw","R","Restart",Game.Restart);
        _end=Stop("End",new(676,336,208,296),780,82,UiKit.Red,"flag","Tab","End route",Game.EndDrive);
        Stop("Config",new(896,336,208,296),1000,82,UiKit.Yellow,"settings","O","Config",Game.OpenConfig);
        Stop("MainPage",new(1116,336,208,296),1220,82,UiKit.Purple,"house","Q","Main page",()=>Game.ShowScreen(AppScreen.Main));
    }

    // The words under Resume always show. The others show theirs while the pointer is on them.
    private Label Stop(string name,Rect2 area,float x,float radius,Color ring,string icon,string key,string text,System.Action pressed)
    {
        var stop=Painted(this,name,area,pressed,(button,hot,_)=>
        {
            var at=new Vector2(x,430);
            button.StationButton(at,radius,ring,Mathf.Floor(radius*.17f),hot);
            button.Symbol(Kit,icon,at+new Vector2(icon=="play"?6:0,0),(int)(radius*.95f),UiKit.Ink,icon=="play"?2.6f:2.4f);
            if(key!="")button.KeyCap(Kit,key,new Vector2(x,430+radius+52),26);
        });
        stop.FocusMode=FocusModeEnum.None; // the keys are Main's, so Tab and Space never move a focus here
        bool always=key=="";
        var caption=Write(stop,text,0,always?314:area.Size.Y-40,area.Size.X,always?80:40,
            always?64:28,bold:true,align:HorizontalAlignment.Center);
        caption.Name="Caption";caption.Visible=always;
        if(!always){stop.MouseEntered+=()=>caption.Visible=true;stop.MouseExited+=()=>caption.Visible=false;}
        return caption;
    }

    protected override void Refresh()
    {
        // A guided drive has no start of its own to go back to: R starts the selected bus service.
        _restart.Text=Game.HarbourDrive && !Game.Roaming?$"Route {Game.Route.Number}":"Restart";
        _end.Text=Game.Shift!=null?"End shift":Game.HarbourDrive?"End drive":"End route";
    }
}
