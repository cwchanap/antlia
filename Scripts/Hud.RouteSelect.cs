using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

// The route list: search box, filter chips, a line per route with their pager, and the map with Continue.
public partial class Hud
{
    public const int CardsPerPage=5;
    public static readonly Rect2 SearchBox=new(60,112,520,46),ClearSearchButton=new(490,121,80,28);
    public static readonly Rect2 PreviousCards=new(236,746,42,42),NextCards=new(363,746,42,42);
    public static readonly Rect2 ContinueButton=new(640,744,740,108);
    private static readonly Rect2 SearchField=new(108,118,376,34);
    private LineEdit _search=null!;
    internal bool Searching=>_search.HasFocus();

    // Chips come from the catalog and wrap, so a new area or route needs no layout code.
    internal (List<(string Area,string Label,Rect2 Rect)> Areas,List<(int Length,string Label,Rect2 Rect)> Lengths) FilterChips()
    {
        float x=60,y=172;
        Rect2 Place(string label,bool icon)
        {
            float width=Kit.Bold.Width(label,15)+24+(icon?20:0);
            if(x>60 && x+width>580){x=60;y+=40;}
            var chip=new Rect2(x,y,width,32);
            x+=width+6;
            return chip;
        }
        var areas=Game.Routes.Select(r=>r.Area).Distinct().Prepend("")
            .Select(area=>{string label=area switch {""=>"All","Tseung Kwan O"=>"TKO",_=>area};return (area,label,Place(label,area==""));}).ToList();
        x+=10;
        var bands=Enumerable.Range(1,RouteFilter.Lengths.Length-1).Where(band=>Game.Routes.Any(r=>RouteFilter.InBand(r,band))).ToList();
        var lengths=bands.Select(band=>(band,RouteFilter.Lengths[band].Label,Place(RouteFilter.Lengths[band].Label,band==bands[0]))).ToList();
        return (areas,lengths);
    }

    // Five rows share the space between the chips and the pager.
    public Rect2 RouteCard(int slot)
    {
        float top=FilterChips().Lengths[^1].Rect.End.Y+22,pitch=(736-top)/CardsPerPage;
        return new(60,top+slot*pitch,520,pitch-10);
    }

    private void CreateSearchBox()
    {
        _search=new LineEdit {PlaceholderText="Number or stop",Position=SearchField.Position,Size=SearchField.Size,
            MaxLength=40,SelectAllOnFocus=true,ContextMenuEnabled=false,Visible=false};
        _search.AddThemeFontOverride("font",_font);
        _search.AddThemeFontSizeOverride("font_size",18);
        foreach(var (name,color) in new[]{("font_color",UiKit.Ink),("font_placeholder_color",UiKit.Muted),("caret_color",UiKit.Ink),
            ("font_selected_color",UiKit.Ink),("selection_color",UiKit.Sea)})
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
        DrawPaper();
        DrawHeader("Bus route");
        DrawStyleBox(UiKit.Box(!Searching && Hot(SearchBox)?UiKit.Pale:Colors.White,23,UiKit.Ink,3),SearchBox);
        if(Searching)DrawStyleBox(UiKit.Box(Colors.Transparent,28,UiKit.Blue,3),SearchBox.Grow(5));
        this.Symbol(Kit,"search",new(86,135),20,UiKit.Ink);
        if(Searching || Game.Filter.Query!="")
        {
            this.Symbol(Kit,"x",new(503,135),18,UiKit.Ink);
            this.KeyCap(Kit,"Esc",new Rect2(520,122,44,26),13);
        }
        else this.KeyCap(Kit,"Ctrl F",new Rect2(508,122,58,26),13);

        var (areas,lengths)=FilterChips();
        foreach(var (area,label,rect) in areas)FilterChip(rect,label,area==Game.Filter.Area,area==""?"map":"");
        foreach(var (length,label,rect) in lengths)FilterChip(rect,label,length==Game.Filter.Length,length==lengths[0].Length?"ruler":"");

        var page=Game.PageRoutes;
        for(int slot=0;slot<page.Count;slot++)DrawRouteCard(slot,page[slot]);
        int listed=Game.Listed.Count,pages=Main.Pages(listed,CardsPerPage);
        if(pages>1)Pager(PreviousCards,NextCards,Game.CardPage,pages,
            new((PreviousCards.End.X+NextCards.Position.X)/2,PreviousCards.GetCenter().Y),NextCards.Position.X-PreviousCards.End.X);
        if(listed>0){DrawRoutePreview(Game.Route);return;}
        DrawStyleBox(UiKit.Box(Colors.White,20,UiKit.Hairline),RouteMapArea);
        var middle=RouteMapArea.GetCenter();
        this.Symbol(Kit,"search",middle-new Vector2(0,40),56,UiKit.Muted);
        BoldCentered("No routes match",middle.X,middle.Y+36,26,UiKit.Muted);
    }

    private void FilterChip(Rect2 r,string label,bool selected,string icon="")
    {
        DrawStyleBox(UiKit.Box(selected?UiKit.Ink:Hot(r)?UiKit.Pale:Colors.White,16,selected?null:UiKit.Pending),r);
        var ink=selected?Colors.White:UiKit.Ink;
        if(icon!="")this.Symbol(Kit,icon,new(r.Position.X+19,r.GetCenter().Y),16,ink);
        BoldCentered(label,r.GetCenter().X+(icon!=""?10:0),r.GetCenter().Y+5,15,ink);
    }

    // Chevrons either side and a station per page.
    private void Pager(Rect2 previous,Rect2 next,int page,int pages,Vector2 dots,float room)
    {
        foreach(var (r,icon,enabled) in new[]{(previous,"chevron-left",page>0),(next,"chevron-right",page<pages-1)})
        {
            if(enabled && Hot(r))this.Disc(r.GetCenter(),r.Size.X/2,UiKit.Pale);
            this.Symbol(Kit,icon,r.GetCenter(),30,enabled?UiKit.Ink:UiKit.Pending,3);
        }
        float step=Mathf.Min(30,room/pages),x=dots.X-step*(pages-1)/2;
        for(int i=0;i<pages;i++,x+=step)
            if(i==page)this.Station(new(x,dots.Y),Mathf.Min(9,step*.3f),UiKit.Ink,Mathf.Min(5,step*.2f));
            else this.Station(new(x,dots.Y),Mathf.Min(6,step*.22f),UiKit.Pending,Mathf.Min(4,step*.16f));
    }

    private void DrawRouteCard(int slot,int index)
    {
        var route=Game.Routes[index];var r=RouteCard(slot);
        float At(float on92)=>r.Position.Y+r.Size.Y*on92/92; // the row is 92 high unless chips wrap
        bool selected=index==Game.RouteIndex;
        if(!selected && Hot(r))DrawStyleBox(UiKit.Box(UiKit.Pale,14),r.Grow(2));
        this.Tag(Kit,new(r.Position.X,At(6),92,46),route.Color,route.Number,32);
        TextFit(route.Circular?route.Destination+" ↻":route.Destination,170,At(29),320,25);
        // A search that hit a place says which; otherwise the Chinese name.
        if(Game.Filter.Match(route) is {Length:>0} found)
        {
            this.Symbol(Kit,"map-pin",new(177,At(45)),15,UiKit.Muted);
            Text(Elide(found,300,15),188,At(50),15,UiKit.Muted);
        }
        else Text(Elide(route.Chinese,320,15),170,At(50),15,UiKit.Muted);
        this.PrintRight(Kit.Bold,$"{route.Length/1000:0.0} km",574,At(26),18,UiKit.Ink);
        this.PrintRight(_font,$"{route.StopCount} stops",574,At(49),15,UiKit.Muted);

        // The route as a line with a station per stop. The chosen one is heavier and runs into the map.
        float y=At(74),step=500f/Mathf.Max(1,route.StopCount-1);
        this.Line(route.Color,selected?14:7,new(72,y),new(selected?638:572,y));
        for(int stop=0;stop<route.StopCount;stop++)
        {
            var at=new Vector2(72+stop*step,y);
            bool end=stop==0 || stop==route.StopCount-1;
            if(selected)this.Station(at,end?13:Mathf.Min(7,step*.28f),UiKit.Ink,end?6:Mathf.Min(5,step*.2f));
            else if(end)this.Station(at,9,UiKit.Ink,4);
            else this.Disc(at,Mathf.Min(3.4f,step*.3f),Colors.White);
        }
    }

    // A rough timetable for the preview: 30 km/h between stops and 20 s at each, to the nearest five minutes.
    private static int Minutes(ServiceRoute route)=>Math.Max(1,Mathf.RoundToInt((route.Length/500+route.StopCount/3f)/5))*5;

    private void DrawRoutePreview(ServiceRoute route)
    {
        int first=Game.StopPage*Main.StopsPerPage;
        DrawRouteMapBox(route,RouteMapArea,first,Math.Min(Main.StopsPerPage,route.Stops.Count-first));
        string time=$"~{Minutes(route)} min";
        float end=1380-Kit.Bold.Width(time,20);
        Bold(time,end,718,20,UiKit.Muted);
        this.Symbol(Kit,"clock",new(end-16,711),18,UiKit.Muted);
        TextFit(route.Name+(route.Circular?" ↻":""),640,720,end-40-640,30);
        this.Go(Kit,ContinueButton.Position.X,ContinueButton.End.X,806,route.Color,"arrow-right","Continue","Enter",Hot(ContinueButton));
    }

    // The back button and title; the control screens build the same ones.
    private void DrawHeader(string title,float width=700)
    {
        this.Back(Kit,Hot(UiKit.BackButton));
        TextFit(title,122,77,width,42);
    }
}
