using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

// The route list: search box, filter chips, route cards with their pager, and the preview with Continue.
public partial class Hud
{
    public const int CardsPerPage=5;
    public static readonly Rect2 SearchBox=new(60,112,520,46),ClearSearchButton=new(490,121,80,28);
    public static readonly Rect2 PreviousCards=new(236,746,42,42),NextCards=new(363,746,42,42);
    public static readonly Rect2 ContinueButton=new(640,766,720,70);
    private static readonly Rect2 SearchField=new(102,118,376,34),PreviewCard=new(620,112,760,744);
    private LineEdit _search=null!;
    internal bool Searching=>_search.HasFocus();

    // Chips come from the catalog and wrap, so a new area or route needs no layout code.
    internal (List<(string Area,string Label,Rect2 Rect)> Areas,List<(int Length,string Label,Rect2 Rect)> Lengths) FilterChips()
    {
        float x=60,y=170;
        Rect2 Place(string label,bool icon)
        {
            float width=TextWidth(label,13)+28+(icon?20:0);
            if(x>60 && x+width>580){x=60;y+=38;}
            var chip=new Rect2(x,y,width,30);
            x+=width+8;
            return chip;
        }
        var areas=Game.Routes.Select(r=>r.Area).Distinct().Prepend("")
            .Select(area=>{string label=area switch {""=>"All","Tseung Kwan O"=>"TKO",_=>area};return (area,label,Place(label,area==""));}).ToList();
        x+=10;
        var bands=Enumerable.Range(1,RouteFilter.Lengths.Length-1).Where(band=>Game.Routes.Any(r=>RouteFilter.InBand(r,band))).ToList();
        var lengths=bands.Select(band=>(band,RouteFilter.Lengths[band].Label,Place(RouteFilter.Lengths[band].Label,band==bands[0]))).ToList();
        return (areas,lengths);
    }

    // Five cards share the space between the chips and the pager.
    public Rect2 RouteCard(int slot)
    {
        float top=FilterChips().Lengths[^1].Rect.End.Y+22,pitch=(732-top)/CardsPerPage;
        return new(60,top+slot*pitch,520,pitch-10);
    }

    private void CreateSearchBox()
    {
        _search=new LineEdit {PlaceholderText="Number or stop",Position=SearchField.Position,Size=SearchField.Size,
            MaxLength=40,SelectAllOnFocus=true,ContextMenuEnabled=false,Visible=false};
        _search.AddThemeFontOverride("font",_font);
        _search.AddThemeFontSizeOverride("font_size",16);
        foreach(var (name,color) in new[]{("font_color",_paper),("font_placeholder_color",_muted),("caret_color",_paper)})
            _search.AddThemeColorOverride(name,color);
        // _Draw paints the box, so the field itself is bare.
        foreach(var name in new[]{"normal","focus","read_only"})_search.AddThemeStyleboxOverride(name,new StyleBoxEmpty());
        _search.TextChanged+=text=>Game.Search(text,typing:true);
        _search.FocusEntered+=QueueRedraw;
        _search.FocusExited+=QueueRedraw;
        _search.GuiInput+=SearchInput;
        AddChild(_search);
    }

    public override void _Process(double delta)=>_search.Visible=Game.Screen==AppScreen.Routes && !Game.IsLoading;

    // Runs before the field's own handling, which would otherwise keep these keys.
    private void SearchInput(InputEvent e)
    {
        if(e is not InputEventKey {Pressed:true} key || _search.HasImeText())return; // an input method owns them while composing
        var code=key.Keycode;
        if(code is not (Key.Escape or Key.Up or Key.Down or Key.Enter or Key.KpEnter))return;
        _search.AcceptEvent();
        if(code==Key.Escape)ClearSearch();
        else if(code is Key.Up or Key.Down)Game.StepResult(code==Key.Down?1:-1);
        else if(!key.Echo){Game.Search(_search.Text);Game.OpenBriefing();} // typing reports its text a frame late
        QueueRedraw();
    }

    internal void FocusSearch(){_search.Visible=true;_search.Edit();}
    internal void LeaveSearch()=>_search.ReleaseFocus();
    internal void ClearSearch(){_search.Clear();LeaveSearch();Game.Search("");}

    private void DrawRouteList()
    {
        DrawBackdrop();
        DrawHeader("Pick a route");
        RoundBox(SearchBox,_panel,Searching?_mint:_edge,Searching?2:1,12);
        Symbol("search",76,126,18,_muted);
        if(Searching || Game.Filter.Query!="")
        {
            Symbol("x",500,127,16,_muted);
            KeyCap("Esc",new(524,123,44,24));
        }
        else KeyCap("Ctrl F",new(516,123,52,24));

        var (areas,lengths)=FilterChips();
        foreach(var (area,label,rect) in areas)FilterChip(rect,label,area==Game.Filter.Area,area==""?"map":"");
        foreach(var (length,label,rect) in lengths)FilterChip(rect,label,length==Game.Filter.Length,length==lengths[0].Length?"ruler":"");

        var page=Game.PageRoutes;
        for(int slot=0;slot<page.Count;slot++)DrawRouteCard(slot,page[slot]);
        int listed=Game.Listed.Count,pages=Main.Pages(listed,CardsPerPage);
        if(pages>1)Pager(PreviousCards,NextCards,Game.CardPage,pages);
        DrawStyleBox(UiKit.Box(_panel),PreviewCard);
        if(listed==0)
        {
            Symbol("search",976,380,48,_muted);
            TextCentered("No routes match",1000,470,20,_muted);
            return;
        }
        DrawRoutePreview(Game.Route);
    }

    private void DrawRouteCard(int slot,int index)
    {
        var route=Game.Routes[index];var r=RouteCard(slot);
        float Baseline(float on92)=>r.Position.Y+r.Size.Y*on92/92; // the card is 92 high unless chips wrap
        bool selected=index==Game.RouteIndex;
        Card(r,selected);
        NumberBlock(new(r.Position,new(88,r.Size.Y)),route.Color,route.Number,34);
        TextFit(route.Circular?route.Destination+" ↻":route.Destination,166,Baseline(32),398,19);
        Text(Elide(route.Chinese,398,13),166,Baseline(53),13,_muted);
        // A search that hit a place says which; otherwise the area.
        string detail=Game.Filter.Match(route) is {Length:>0} found?found:route.Area;
        float x=166,middle=Baseline(72);
        void Stat(string icon,string text)
        {
            Symbol(icon,x,middle-8,16,_mint);
            Text(text,x+22,middle+5,14);
            x+=44+TextWidth(text,14);
        }
        Stat("ruler",$"{route.Length/1000:0.0}");
        Stat("signpost",$"{route.StopCount}");
        Stat("map-pin",Elide(detail,556-x,14));
    }

    // A rough timetable for the preview: 30 km/h between stops and 20 s at each, to the nearest five minutes.
    private static int Minutes(ServiceRoute route)=>Math.Max(1,Mathf.RoundToInt((route.Length/500+route.StopCount/3f)/5))*5;

    private void DrawRoutePreview(ServiceRoute route)
    {
        float end=1360;
        foreach(var (icon,text) in new[]{("clock",$"~{Minutes(route)} min"),("signpost",$"{route.StopCount}"),("ruler",$"{route.Length/1000:0.0} km")})
        {
            end-=TextWidth(text,15);
            Text(text,end,148,15);
            end-=24;
            Symbol(icon,end,134,18,_mint);
            end-=20;
        }
        TextFit(route.Name+(route.Circular?" ↻":""),640,148,end-640,20);
        int first=Game.StopPage*Main.StopsPerPage;
        DrawRouteMapBox(route,RouteMapArea,first,Math.Min(Main.StopsPerPage,route.Stops.Count-first));
        DrawStyleBox(UiKit.Box(_mint,14),ContinueButton);
        ActionLabel(ContinueButton,"arrow-right","Continue","Enter");
    }

    // Icon, words and the key on a mint button, centred together.
    private void ActionLabel(Rect2 button,string icon,string text,string key="")
    {
        float words=Kit.Bold.GetStringSize(text,HorizontalAlignment.Left,-1,22).X;
        float cap=key==""?0:TextWidth(key,12)+20;
        float x=button.GetCenter().X-(36+words+(key==""?0:16+cap))/2,middle=button.GetCenter().Y;
        Symbol(icon,x,middle-12,24,UiKit.Ink);
        Bold(text,x+36,middle+8,22,UiKit.Ink);
        if(key!="")KeyCap(key,new(x+36+words+16,middle-12,cap,24),dark:true);
    }

    private void KeyCap(string key,Rect2 area,bool dark=false)
    {
        DrawStyleBox(Kit.Theme.GetStylebox("normal",dark?"DarkKeycap":"Keycap"),area);
        TextCentered(key,area.GetCenter().X,area.GetCenter().Y+4,12,dark?UiKit.Ink:_paper);
    }

    // The back button, title and Esc hint; the control screens build the same ones.
    private void DrawHeader(string title)
    {
        var back=UiKit.BackButton;
        DrawCircle(back.GetCenter(),21,_panel,true,-1,true);
        DrawArc(back.GetCenter(),21,0,Mathf.Tau,40,_edge,1,true);
        Symbol("arrow-left",back.GetCenter().X-11,back.GetCenter().Y-11,22,_paper);
        Bold(title,120,77,34,_paper);
        KeyCap("Esc",new(1310,53,32,24));
        Text("Back",1351,70,13,_muted);
    }
}
