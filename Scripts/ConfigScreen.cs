using Godot;

// Sound, fullscreen, the starting camera and the keys. Changes apply at once and are saved.
public partial class ConfigScreen : UiScreen
{
    private HSlider _sound=null!;
    private Label _level=null!;
    private CheckButton _fullscreen=null!;
    private bool _windowFull;
    private Button _chase=null!,_cab=null!;
    protected override bool Shown=>Game.Screen==AppScreen.Config;

    protected override void Build()
    {
        Header("Config");
        Row(130,"volume-2","Sound");
        _sound=Place(this,new HSlider {Name="Sound",MinValue=0,MaxValue=100,Step=5},746,160,300,24);
        _level=Write(this,"",1070,160,46,24,16,align:HorizontalAlignment.Right);
        _sound.ValueChanged+=value=>{Settings.Volume=(float)value/100;AudioServer.SetBusMute(0,false);Settings.Save();_level.Text=$"{value:0}";};

        Row(226,"maximize","Fullscreen");
        _fullscreen=Place(this,new CheckButton {Name="Fullscreen"},1052,253,58,30);
        _fullscreen.Toggled+=Settings.SetFullscreen;

        Row(322,"video","Starting camera");
        var group=new ButtonGroup();
        _chase=Segment("Chase","video",886,114,group,false);
        _cab=Segment("Cab","armchair",1012,98,group,true);

        Plate(this,300,434,840,340);
        Glyph(this,"keyboard",330,462,22,UiKit.Mint);
        Write(this,"Controls",362,460,300,26,19);
        Controls(512);
    }

    private void Row(float y,string icon,string text)
    {
        Plate(this,300,y,840,84);
        Glyph(this,icon,330,y+30,24,UiKit.Mint);
        Write(this,text,368,y+28,400,28,19);
    }

    private Button Segment(string name,string icon,float x,float w,ButtonGroup group,bool cab)
    {
        var button=IconButton(this,name,icon,name,x,339,w,50,18,()=>Game.StartInCab=cab,"Segment");
        button.ToggleMode=true;button.ButtonGroup=group;
        // A Button keeps its icon at the edge, so the margin centres the icon and the word together.
        button.Alignment=HorizontalAlignment.Left;
        float margin=(w-29-Kit.Font.GetStringSize(name,HorizontalAlignment.Left,-1,15).X)/2;
        foreach(var state in new[]{"normal","hover","pressed","hover_pressed"})
        {
            var box=(StyleBox)Kit.Theme.GetStylebox(state,"Segment").Duplicate();
            box.ContentMarginLeft=margin;
            button.AddThemeStyleboxOverride(state,box);
        }
        return button;
    }

    protected override void Refresh()
    {
        _sound.SetValueNoSignal(Settings.Volume*100);
        _level.Text=$"{Settings.Volume*100:0}";
        ShowWindowMode();
        _chase.SetPressedNoSignal(!Settings.Cab);
        _cab.SetPressedNoSignal(Settings.Cab);
        _sound.GrabFocus();
    }

    // The switch follows the window, which the player can also change through the OS. It moves only when the
    // window does, so it holds still while a fullscreen animation catches up with a click.
    public override void _Process(double delta){if(Visible && _windowFull!=Settings.WindowFullscreen)ShowWindowMode();}
    private void ShowWindowMode()=>_fullscreen.SetPressedNoSignal(_windowFull=Settings.WindowFullscreen);

    // The read-only keys.
    private void Controls(float y)
    {
        var rows=new (string Icon,string Text,string[] Keys)[] {
            ("gauge","Drive / brake",new[]{"W","S"}),("move-horizontal","Steer",new[]{"A","D"}),("circle-parking","Handbrake",new[]{"Space"}),
            ("door-open","Doors",new[]{"E"}),("arrow-up-down","Gear",new[]{"Q"}),("video","Camera",new[]{"C"}),
            ("map","Map",new[]{"M"}),("megaphone","Horn",new[]{"H"}),("rotate-ccw","Restart",new[]{"R"})};
        for(int i=0;i<rows.Length;i++)
        {
            var (icon,text,keys)=rows[i];
            float left=330+i%3*272,top=y+i/3*42,end=left+237;
            Glyph(this,icon,left,top+2,20,UiKit.Mint);
            Write(this,text,left+30,top,150,24,15);
            for(int k=keys.Length-1;k>=0;k--)
            {
                float width=Mathf.Max(26,Kit.Font.GetStringSize(keys[k],HorizontalAlignment.Left,-1,12).X+16);
                end-=width;
                Keycap(this,keys[k],end,top,width);
                end-=10;
            }
        }
    }
}
