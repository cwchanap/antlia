using Godot;

// Sound, fullscreen, the starting camera and the keys. Changes apply at once and are saved.
public partial class ConfigScreen : UiScreen
{
    private HSlider _sound=null!;
    private Label _level=null!;
    private CheckButton _fullscreen=null!;
    private bool _windowFull,_soundHot,_muted;
    private Control _art=null!;
    private Button _chase=null!,_cab=null!;
    protected override bool Shown=>Game.Screen==AppScreen.Config;

    protected override void Build()
    {
        _art=Canvas(Paint);
        Header("Config");

        _sound=Place(this,new HSlider {Name="Sound",MinValue=0,MaxValue=100,Step=5},734,144,472,52);
        _sound.Draw+=PaintSound;
        _sound.FocusEntered+=_sound.QueueRedraw;_sound.FocusExited+=_sound.QueueRedraw;
        _sound.MouseEntered+=()=>{_soundHot=true;_sound.QueueRedraw();};
        _sound.MouseExited+=()=>{_soundHot=false;_sound.QueueRedraw();};
        _level=Write(this,"",1224,144,80,52,28,bold:true);
        _sound.ValueChanged+=value=>{Settings.Volume=(float)value/100;AudioServer.SetBusMute(0,false);Settings.Save();_level.Text=$"{value:0}";};

        _fullscreen=Place(this,new CheckButton {Name="Fullscreen"},1060,290,120,60);
        _fullscreen.Draw+=()=>
        {
            bool on=_fullscreen.ButtonPressed;
            _fullscreen.Line(on?UiKit.Green:UiKit.Pending,16,new(30,30),new(90,30));
            _fullscreen.StationButton(new(on?90:30,30),24,UiKit.Ink,9,_fullscreen.IsHovered(),_fullscreen.HasFocus());
        };
        _fullscreen.Toggled+=Settings.SetFullscreen;

        var group=new ButtonGroup();
        _chase=Camera("Chase","video",new(822,430,116,112),880,group,false);
        _cab=Camera("Cab","armchair",new(1052,430,100,112),1100,group,true);
    }

    private void PaintSound()
    {
        float end=_sound.Size.X-26,at=26+(float)(_sound.Value/100)*(end-26),y=_sound.Size.Y/2;
        _sound.Line(UiKit.Pending,14,new(26,y),new(end,y));
        _sound.Line(_muted?UiKit.Muted:UiKit.Blue,14,new(26,y),new(at,y));
        _sound.StationButton(new(at,y),22,UiKit.Ink,9,_soundHot,_sound.HasFocus());
    }

    // The chosen camera has the larger station with the ink ring.
    private Button Camera(string name,string icon,Rect2 area,float x,ButtonGroup group,bool cab)
    {
        var button=Painted(this,name,area,()=>Game.StartInCab=cab,(b,hot,focused)=>
        {
            bool chosen=b.ButtonPressed;
            var at=new Vector2(x,470);
            b.StationButton(at,32,chosen?UiKit.Ink:UiKit.Pending,chosen?10:8,hot,focused);
            b.Symbol(Kit,icon,at,32,chosen?UiKit.Ink:UiKit.Muted);
            b.PrintCentred(Kit.Bold,name,x,534,20,chosen?UiKit.Ink:UiKit.Muted);
        });
        button.ToggleMode=true;button.ButtonGroup=group;
        return button;
    }

    // The three settings as stations on a line, then the read-only keys.
    private void Paint(Control art)
    {
        art.Line(UiKit.Red,18,new(250,170),new(250,470));
        foreach(var (icon,text,y,size) in new[]{(_muted?"volume-x":"volume-2","Sound",170f,34),("maximize","Fullscreen",320f,32),("video","Starting camera",470f,34)})
        {
            art.Station(new(250,y),34,UiKit.Ink,11);
            art.Symbol(Kit,icon,new(250,y),size,UiKit.Ink);
            art.Print(Kit.Bold,text,312,y+12,34,UiKit.Ink);
        }
        art.Line(UiKit.Pending,12,new(880,470),new(1100,470));

        var rows=new (string Icon,string Text,string[] Keys)[] {
            ("gauge","Drive, brake",new[]{"W","S"}),("move-horizontal","Steer",new[]{"A","D"}),("circle-parking","Handbrake",new[]{"Space"}),
            ("door-open","Doors",new[]{"E"}),("arrow-up-down","Gear",new[]{"Q"}),("video","Camera",new[]{"C"}),
            ("map","Map",new[]{"M"}),("megaphone","Horn",new[]{"H"}),("rotate-ccw","Restart",new[]{"R"})};
        for(int i=0;i<rows.Length;i++)
        {
            var (icon,text,keys)=rows[i];
            float left=236+i%3*330,y=590+i/3*66,end=left+280;
            art.Symbol(Kit,icon,new(left+14,y),28,UiKit.Ink);
            art.Print(Kit.Font,text,left+42,y+7,21,UiKit.Ink);
            for(int k=keys.Length-1;k>=0;k--)
            {
                float width=RouteArt.KeyWidth(Kit,keys[k]);
                end-=width;
                art.KeyCap(Kit,keys[k],new Rect2(end,y-14,width,28));
                end-=8;
            }
        }
    }

    protected override void Refresh()
    {
        _sound.SetValueNoSignal(Settings.Volume*100);
        _level.Text=$"{Settings.Volume*100:0}";
        ShowMute();
        ShowWindowMode();
        _chase.SetPressedNoSignal(!Settings.Cab);
        _cab.SetPressedNoSignal(Settings.Cab);
        _sound.GrabFocus();
    }

    // The switch follows the window, which the player can also change through the OS. It moves only when the
    // window does, so it holds still while a fullscreen animation catches up with a click.
    // The sound row follows the V key the same way.
    public override void _Process(double delta)
    {
        if(!Visible)return;
        if(_windowFull!=Settings.WindowFullscreen)ShowWindowMode();
        if(_muted!=AudioServer.IsBusMute(0))ShowMute();
    }
    private void ShowMute(){_muted=AudioServer.IsBusMute(0);_sound.QueueRedraw();_art.QueueRedraw();}
    private void ShowWindowMode()=>_fullscreen.SetPressedNoSignal(_windowFull=Settings.WindowFullscreen);
}
