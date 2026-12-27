using Godot;
using System;
using System.Collections.Generic;

// The palette, fonts, icons and the one Theme shared by the control screens and the drawn HUD.
public sealed class UiKit
{
    // A printed transit map: white paper, black ink and a few line colours.
    public static readonly Color Paper=new("f6f7f4"),Ink=new("16181d"),Muted=new("5b6470"),Pending=new("c9ced6"),
        Hairline=new("dde1e7"),Road=new("d5dae1"),Sea=new("cfe8f5"),Pale=new("e9ecf0"),Red=new("e2231a"),Blue=new("0b6bd3"),
        Green=new("00954c"),Yellow=new("ffc20e"),Purple=new("8e44ad"),Orange=new("d9730d"),Teal=new("0097a7");
    // The back button of every screen with a header, for the controls and the drawn screens alike.
    public static readonly Rect2 BackButton=new(40,32,64,64);
    // Cabin has no Chinese and few arrows; those come from the system.
    private static readonly string[] Fallback={"PingFang HK","Noto Sans CJK TC","sans-serif"};

    public readonly Font Font,Bold;
    public readonly Theme Theme;
    private readonly FontFile _cabin=new();
    private readonly Dictionary<(string,int,float),ImageTexture> _icons=new();
    private readonly Dictionary<(string,int),ImageTexture> _art=new();

    public UiKit()
    {
        if(_cabin.LoadDynamicFont("res://Assets/Fonts/Cabin.ttf")!=Error.Ok)throw new InvalidOperationException("Cannot load Cabin");
        _cabin.Fallbacks=new() {new SystemFont {FontNames=Fallback}};
        Font=_cabin;Bold=Spaced(0);
        Theme=BuildTheme();
    }

    // The bold weight with the letters drawn closer or further apart.
    public FontVariation Spaced(int spacing)=>new() {BaseFont=_cabin,SpacingGlyph=spacing,
        VariationOpentype=new() {{TextServerManager.GetPrimaryInterface().NameToTag("wght"),700}},
        Fallbacks=new() {new SystemFont {FontNames=Fallback,FontWeight=700}}};

    // Lucide icons (Assets/Icons) drawn white, so any colour can tint them, at twice the size asked for.
    public ImageTexture Icon(string name,int size,float stroke=2.4f)
    {
        if(_icons.TryGetValue((name,size,stroke),out var icon))return icon;
        string svg=Read(name).Replace("currentColor","#ffffff")
            .Replace("stroke-width=\"2\"",$"stroke-width=\"{stroke.ToString(System.Globalization.CultureInfo.InvariantCulture)}\"");
        return _icons[(name,size,stroke)]=Rasterize(svg,size*2/24f,"icon "+name);
    }

    // The vehicles' own drawings (Assets/Icons/vehicles) keep their colours. Height is the size on screen.
    public ImageTexture Art(VehicleProfile vehicle,int height)
    {
        string name=vehicle==VehicleProfile.Bus?"bus":vehicle==VehicleProfile.Minibus?"minibus":vehicle==VehicleProfile.Taxi?"taxi":"car";
        if(_art.TryGetValue((name,height),out var art))return art;
        string svg=Read("vehicles/"+name);
        using var probe=new Image();
        if(svg=="" || probe.LoadSvgFromString(svg)!=Error.Ok)throw new InvalidOperationException("Cannot draw "+name);
        return _art[(name,height)]=Rasterize(svg,height*2f/probe.GetHeight(),name);
    }

    private static string Read(string name)=>FileAccess.GetFileAsString($"res://Assets/Icons/{name}.svg");

    private static ImageTexture Rasterize(string svg,float scale,string name)
    {
        using var image=new Image();
        if(svg=="" || image.LoadSvgFromString(svg,scale)!=Error.Ok)throw new InvalidOperationException("Cannot draw "+name);
        return ImageTexture.CreateFromImage(image);
    }

    public static StyleBoxFlat Box(Color fill,int radius=12,Color? border=null,int width=2)
    {
        var box=new StyleBoxFlat {BgColor=fill,CornerRadiusTopLeft=radius,CornerRadiusTopRight=radius,
            CornerRadiusBottomLeft=radius,CornerRadiusBottomRight=radius,AntiAliasing=true,CornerDetail=12};
        if(border is {} colour)
        {
            box.BorderColor=colour;
            box.BorderWidthLeft=box.BorderWidthTop=box.BorderWidthRight=box.BorderWidthBottom=width;
        }
        return box;
    }

    // Screens draw their own controls (RouteArt), so the theme's boxes and handles stay blank.
    private Theme BuildTheme()
    {
        var theme=new Theme {DefaultFont=Font,DefaultFontSize=16};
        theme.SetColor("font_color","Label",Ink);
        foreach(var type in new[]{"Button","CheckButton","HSlider"})
        foreach(var state in new[]{"normal","hover","pressed","hover_pressed","disabled","focus","slider","grabber_area","grabber_area_highlight"})
            theme.SetStylebox(state,type,new StyleBoxEmpty());
        ImageTexture Blank(int size)=>ImageTexture.CreateFromImage(Image.CreateEmpty(size,size,false,Image.Format.Rgba8));
        foreach(var name in new[]{"checked","unchecked","checked_disabled","unchecked_disabled"})theme.SetIcon(name,"CheckButton",Blank(1));
        // The slider's handle keeps its size, which sets how far it travels.
        foreach(var name in new[]{"grabber","grabber_highlight","grabber_disabled"})theme.SetIcon(name,"HSlider",Blank(52));
        return theme;
    }
}
