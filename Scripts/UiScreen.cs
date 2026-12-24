using Godot;
using System;

// A screen made of Godot controls on the 1440×900 canvas. Main shows the one that applies and the drawn
// HUD paints the backdrop behind it.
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

    protected static Button Push(Node parent,string name,float x,float y,float w,float h,Action pressed,string variation="")
    {
        var button=Place(parent,new Button {Name=name,ThemeTypeVariation=variation},x,y,w,h);
        button.Pressed+=pressed;
        return button;
    }

    protected Label Write(Node parent,string text,float x,float y,float w,float h,int size,Color? color=null,bool bold=false,
        HorizontalAlignment align=HorizontalAlignment.Left,int spacing=0)
    {
        var label=new Label {Text=text,HorizontalAlignment=align,VerticalAlignment=VerticalAlignment.Center,MouseFilter=MouseFilterEnum.Ignore};
        Font font=bold?Kit.Bold:Kit.Font;
        label.AddThemeFontOverride("font",spacing==0?font:new FontVariation {BaseFont=font,SpacingGlyph=spacing});
        label.AddThemeFontSizeOverride("font_size",size);
        if(color is {} tint)label.AddThemeColorOverride("font_color",tint);
        return Place(parent,label,x,y,w,h);
    }

    protected TextureRect Glyph(Node parent,string icon,float x,float y,int size,Color color)=>
        Place(parent,new TextureRect {Texture=Kit.Icon(icon,size),ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,
            SelfModulate=color,MouseFilter=MouseFilterEnum.Ignore},x,y,size,size);

    protected static Label Keycap(Node parent,string key,float x,float y,float w,float h=24,bool dark=false)=>
        Place(parent,new Label {Text=key,ThemeTypeVariation=dark?"DarkKeycap":"Keycap",MouseFilter=MouseFilterEnum.Ignore,
            HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center},x,y,w,h);

    protected Panel Plate(Node parent,float x,float y,float w,float h,StyleBox? style=null)
    {
        var panel=new Panel {MouseFilter=MouseFilterEnum.Ignore};
        panel.AddThemeStyleboxOverride("panel",style??UiKit.Box(UiKit.Card));
        return Place(parent,panel,x,y,w,h);
    }

    // A button with an icon beside its label, such as the main page's or a camera segment.
    protected Button IconButton(Node parent,string name,string icon,string text,float x,float y,float w,float h,int size,
        Action pressed,string variation="")
    {
        var button=Push(parent,name,x,y,w,h,pressed,variation);
        button.Text=text;button.Icon=Kit.Icon(icon,size);
        button.AddThemeConstantOverride("icon_max_width",size);
        button.AddThemeConstantOverride("h_separation",size/2+2);
        return button;
    }

    // Pause and results actions: icon over label over the key that does the same.
    protected Button Tile(Node parent,string name,string icon,string text,string key,float x,float y,Action pressed,bool primary=false)
    {
        var tile=Push(parent,name,x,y,150,150,pressed,primary?"PrimaryTile":"Tile");
        tile.FocusMode=FocusModeEnum.None; // the keys are Main's, so Tab and Space never move a focus here
        var color=primary?UiKit.Ink:UiKit.Paper;
        Glyph(tile,icon,57,24,36,primary?UiKit.Ink:UiKit.Mint);
        Write(tile,text,0,70,150,26,17,color,align:HorizontalAlignment.Center).Name="Caption";
        float width=Mathf.Max(26,Kit.Font.GetStringSize(key,HorizontalAlignment.Left,-1,12).X+16);
        Keycap(tile,key,75-width/2,108,width,dark:primary);
        return tile;
    }

    // The round back button, the title and the Esc hint shared by the screens with a header.
    protected void Header(string title)
    {
        var back=Push(this,"Back",UiKit.BackButton.Position.X,UiKit.BackButton.Position.Y,42,42,Game.Back,"Round");
        back.Icon=Kit.Icon("arrow-left",22);back.IconAlignment=HorizontalAlignment.Center;
        back.AddThemeConstantOverride("icon_max_width",22);
        back.FocusMode=FocusModeEnum.None; // Esc does this from the keyboard
        Write(this,title,120,43,700,44,34,bold:true);
        Keycap(this,"Esc",1310,53,32);
        Write(this,"Back",1351,53,50,24,13,UiKit.Muted);
    }

    // The read-only keys. Config lists all of them; pause leaves Restart to its tile.
    protected void Controls(float y,bool restart)
    {
        var rows=new (string Icon,string Text,string[] Keys)[] {
            ("gauge","Drive / brake",new[]{"W","S"}),("move-horizontal","Steer",new[]{"A","D"}),("circle-parking","Handbrake",new[]{"Space"}),
            ("door-open","Doors",new[]{"E"}),("arrow-up-down","Gear",new[]{"Q"}),("video","Camera",new[]{"C"}),
            ("map","Map",new[]{"M"}),("megaphone","Horn",new[]{"H"}),("rotate-ccw","Restart",new[]{"R"})};
        for(int i=0;i<(restart?rows.Length:rows.Length-1);i++)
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
