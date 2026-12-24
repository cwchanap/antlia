using Godot;
using System;
using System.Collections.Generic;

// The palette, fonts, icons and the one Theme shared by the control screens and the drawn HUD.
public sealed class UiKit
{
    public static readonly Color Paper=new("f4edda"),Muted=new("afc0b8"),Mint=new("95dbc0"),Ink=new("12201f"),
        Card=new(.047f,.095f,.102f,.93f),Selected=new("122627"),Edge=new("2c4644"),Gold=new("ffd084"),
        Warn=new("ffa94d"),Danger=new("ff6551"),Dim=new(.03f,.08f,.083f,.86f);
    private static readonly string[] Families={"Avenir Next","Noto Sans","sans-serif"};
    // The back button of every screen with a header, for the controls and the drawn screens alike.
    public static readonly Rect2 BackButton=new(60,44,42,42);

    public readonly SystemFont Font=new() {FontNames=Families};
    public readonly SystemFont Bold=new() {FontNames=Families,FontWeight=600};
    public readonly Theme Theme;
    private readonly Dictionary<(string,int),ImageTexture> _icons=new();

    public UiKit()=>Theme=BuildTheme();

    // Lucide icons (Assets/Icons) drawn white, so any colour can tint them, at twice the size asked for.
    public ImageTexture Icon(string name,int size)
    {
        if(_icons.TryGetValue((name,size),out var icon))return icon;
        string svg=FileAccess.GetFileAsString($"res://Assets/Icons/{name}.svg").Replace("currentColor","#ffffff");
        return _icons[(name,size)]=Rasterize(svg,size*2/24f,"icon "+name);
    }

    private static ImageTexture Rasterize(string svg,float scale,string name)
    {
        using var image=new Image();
        if(svg=="" || image.LoadSvgFromString(svg,scale)!=Error.Ok)throw new InvalidOperationException("Cannot draw "+name);
        return ImageTexture.CreateFromImage(image);
    }

    public static StyleBoxFlat Box(Color fill,int radius=12,Color? border=null,int width=2)
    {
        var box=new StyleBoxFlat {BgColor=fill,CornerRadiusTopLeft=radius,CornerRadiusTopRight=radius,
            CornerRadiusBottomLeft=radius,CornerRadiusBottomRight=radius,AntiAliasing=true};
        if(border is {} colour)
        {
            box.BorderColor=colour;
            box.BorderWidthLeft=box.BorderWidthTop=box.BorderWidthRight=box.BorderWidthBottom=width;
        }
        return box;
    }

    private Theme BuildTheme()
    {
        var theme=new Theme {DefaultFont=Font,DefaultFontSize=15};
        theme.SetColor("font_color","Label",Paper);

        // One Button look per job. The focus box is drawn over the others and marks the keyboard choice.
        void Look(string type,int radius,Color fill,Color hover,Color border,int width,Color text,Color icon,Color focus)
        {
            if(type!="Button")theme.SetTypeVariation(type,"Button");
            theme.SetStylebox("normal",type,Box(fill,radius,border,width));
            theme.SetStylebox("hover",type,Box(hover,radius,border,width));
            theme.SetStylebox("pressed",type,Box(hover,radius,border,width));
            theme.SetStylebox("disabled",type,Box(fill,radius,border,width));
            theme.SetStylebox("focus",type,Box(Colors.Transparent,radius,focus,2));
            foreach(var state in new[]{"font_color","font_hover_color","font_pressed_color","font_focus_color","font_hover_pressed_color"})
                theme.SetColor(state,type,text);
            foreach(var state in new[]{"icon_normal_color","icon_hover_color","icon_pressed_color","icon_focus_color","icon_hover_pressed_color"})
                theme.SetColor(state,type,icon);
        }
        var mintHover=new Color("aee8d2");
        Look("Button",14,Card,Selected,Colors.Transparent,0,Paper,Mint,Mint);
        Look("Primary",14,Mint,mintHover,Colors.Transparent,0,Ink,Ink,Paper);
        Look("ModeCard",12,Card,Selected,Colors.Transparent,0,Paper,Mint,Mint);
        Look("Round",21,Card,Selected,Edge,1,Paper,Paper,Mint);
        Look("Tile",16,Card,Selected,Edge,2,Paper,Mint,Mint);
        Look("PrimaryTile",16,Mint,mintHover,Mint,2,Ink,Ink,Paper);
        Look("Segment",12,Card,Selected,Edge,2,Paper,Paper,Mint);
        // The chosen segment stays mint while the pointer is elsewhere.
        theme.SetStylebox("pressed","Segment",Box(Card,12,Mint));
        theme.SetStylebox("hover_pressed","Segment",Box(Selected,12,Mint));
        foreach(var state in new[]{"font_pressed_color","font_hover_pressed_color","icon_pressed_color","icon_hover_pressed_color"})
            theme.SetColor(state,"Segment",Mint);

        theme.SetTypeVariation("Keycap","Label");
        theme.SetTypeVariation("DarkKeycap","Label");
        foreach(var (type,fill,line,text) in new[]{("Keycap",new Color(.84f,.9f,.83f,.14f),new Color(.84f,.9f,.83f,.3f),Paper),
            ("DarkKeycap",new Color(Ink,.16f),new Color(Ink,.35f),Ink)})
        {
            var cap=Box(fill,5);
            cap.BorderColor=line;cap.BorderWidthBottom=2;
            theme.SetStylebox("normal",type,cap);
            theme.SetColor("font_color",type,text);
            theme.SetFontSize("font_size",type,12);
        }

        var track=Box(Edge,4);track.ContentMarginTop=track.ContentMarginBottom=4;
        var filled=Box(Mint,4);filled.ContentMarginTop=filled.ContentMarginBottom=4;
        theme.SetStylebox("slider","HSlider",track);
        theme.SetStylebox("grabber_area","HSlider",filled);
        theme.SetStylebox("grabber_area_highlight","HSlider",filled);
        var knob=Rasterize("<svg xmlns='http://www.w3.org/2000/svg' width='22' height='22'><circle cx='11' cy='11' r='11' fill='#f4edda'/></svg>",1,"slider knob");
        foreach(var name in new[]{"grabber","grabber_highlight","grabber_disabled"})theme.SetIcon(name,"HSlider",knob);

        ImageTexture Toggle(string track,string dot,int at)=>Rasterize("<svg xmlns='http://www.w3.org/2000/svg' width='58' height='30'>"+
            $"<rect width='58' height='30' rx='15' fill='#{track}'/><circle cx='{at}' cy='15' r='11' fill='#{dot}'/></svg>",1,"toggle");
        theme.SetIcon("checked","CheckButton",Toggle("95dbc0","12201f",43));
        theme.SetIcon("unchecked","CheckButton",Toggle("2c4644","f4edda",15));
        foreach(var state in new[]{"normal","hover","pressed","hover_pressed","disabled"})
            theme.SetStylebox(state,"CheckButton",new StyleBoxEmpty());
        theme.SetStylebox("focus","CheckButton",Box(Colors.Transparent,15,Paper,1));
        return theme;
    }
}
