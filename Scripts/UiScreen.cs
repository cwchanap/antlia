using Godot;
using System;

// A screen made of Godot controls on the 1440×900 canvas. Main shows the one that applies and the drawn
// HUD paints the paper behind it.
public abstract partial class UiScreen : Control
{
    public Main Game=null!;
    protected UiKit Kit=>Game.Hud.Kit;
    protected abstract bool Shown {get;}

    public override void _Ready()
    {
        Theme=Kit.Theme;Size=new(1440,900);MouseFilter=MouseFilterEnum.Ignore;Visible=false;
        Build();
    }

    public void Sync()
    {
        bool shown=Shown && !Game.IsLoading;
        if(shown==Visible)return;
        Visible=shown;
        if(shown)Refresh();
    }

    protected abstract void Build();
    // Brings the values up to date and takes the keyboard focus each time the screen appears.
    protected virtual void Refresh(){}

    protected static T Place<T>(Node parent,T node,float x,float y,float w,float h) where T:Control
    {
        node.Position=new(x,y);node.Size=new(w,h);parent.AddChild(node);
        return node;
    }

    protected static Button Push(Node parent,string name,float x,float y,float w,float h,Action pressed)
    {
        var button=Place(parent,new Button {Name=name},x,y,w,h);
        button.Pressed+=pressed;
        return button;
    }

    // A button that draws itself, in the screen's coordinates: paint learns whether the pointer is over it
    // and whether the keyboard is on it. The parent sits at the screen's origin.
    protected static Button Painted(Node parent,string name,Rect2 area,Action pressed,Action<Button,bool,bool> paint)
    {
        var button=Push(parent,name,area.Position.X,area.Position.Y,area.Size.X,area.Size.Y,pressed);
        button.Draw+=()=>
        {
            button.DrawSetTransform(-button.Position);
            paint(button,button.IsHovered(),button.HasFocus());
        };
        return button;
    }

    // The lines and pictures under a screen's buttons.
    protected Control Canvas(Action<Control> paint)
    {
        var art=Place(this,new Control {MouseFilter=MouseFilterEnum.Ignore},0,0,1440,900);
        art.Draw+=()=>paint(art);
        return art;
    }

    protected Label Write(Node parent,string text,float x,float y,float w,float h,int size,Color? color=null,bool bold=false,
        HorizontalAlignment align=HorizontalAlignment.Left)
    {
        var label=new Label {Text=text,HorizontalAlignment=align,VerticalAlignment=VerticalAlignment.Center,MouseFilter=MouseFilterEnum.Ignore};
        label.AddThemeFontOverride("font",bold?Kit.Bold:Kit.Font);
        label.AddThemeFontSizeOverride("font_size",size);
        if(color is {} tint)label.AddThemeColorOverride("font_color",tint);
        return Place(parent,label,x,y,w,h);
    }

    // The round back button and the title shared by the screens with a header.
    protected void Header(string title)
    {
        var back=Painted(this,"Back",UiKit.BackButton,Game.Back,(button,hot,_)=>button.Back(Kit,hot));
        back.FocusMode=FocusModeEnum.None; // Esc does this from the keyboard
        if(title!="")Write(this,title,122,34,700,56,42,bold:true);
    }
}
