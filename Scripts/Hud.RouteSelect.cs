using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

// Route select: search box, filter chips, route cards with their pager and the free drive picker.
public partial class Hud
{
    public const int CardsPerPage=5;
    public static readonly Rect2 SearchBox=new(60,164,520,40),ClearSearchButton=new(496,170,80,28);
    public static readonly Rect2 PreviousCards=new(60,708,110,28),NextCards=new(470,708,110,28);
    public static readonly Rect2 FreeCard=new(60,746,520,70),FreeStartButton=new(640,758,720,50);
    private const float GuidedHintY=718;
    private static string GuidedShortcutHint=>$"Shift+1–4  Tseung Kwan O     Shift+5–9  Sha Tin     {Main.KeyName(Key.Alt)}+1–4  Sai Kung     Shift+M lists all";
    private static readonly Rect2 SearchField=new(102,166,388,36);
    private LineEdit _search=null!;
    internal bool Searching=>_search.HasFocus();
    internal Rect2 PlaceButton(int i)=>new(640+i%4*182,478+i/4*46,174,40);

    // Chips come from the catalog and wrap, so a new area or route needs no layout code.
    internal (List<(string Area,string Label,Rect2 Rect)> Areas,List<(int Length,string Label,Rect2 Rect)> Lengths) FilterChips()
    {
        float x=60,y=214;
        Rect2 Place(string label)
        {
            float width=TextWidth(label,13)+28;
            if(x>60 && x+width>580){x=60;y+=34;}
            var chip=new Rect2(x,y,width,28);
            x+=width+8;
            return chip;
        }
        var areas=Game.Routes.Select(r=>r.Area).Distinct().Prepend("")
            .Select(area=>{string label=area==""?"All areas":area;return (area,label,Place(label));}).ToList();
        x=60;y+=34;
        var lengths=Enumerable.Range(0,RouteFilter.Lengths.Length).Where(band=>Game.Routes.Any(r=>RouteFilter.InBand(r,band)))
            .Select(band=>(band,RouteFilter.Lengths[band].Label,Place(RouteFilter.Lengths[band].Label))).ToList();
        return (areas,lengths);
    }

    // Five cards share the space between the chips and the pager.
    public Rect2 RouteCard(int slot)
    {
        float top=FilterChips().Lengths[^1].Rect.End.Y+10,pitch=(706-top)/CardsPerPage;
        return new(60,top+slot*pitch,520,pitch-4);
    }

    private void CreateSearchBox()
    {
        _search=new LineEdit {PlaceholderText="Search route number, stop or area",Position=SearchField.Position,Size=SearchField.Size,
            MaxLength=40,SelectAllOnFocus=true,ContextMenuEnabled=false,Visible=false};
        _search.AddThemeFontOverride("font",_font);
        _search.AddThemeFontSizeOverride("font_size",15);
        foreach(var (name,color) in new[]{("font_color",_paper),("font_placeholder_color",_muted),("caret_color",_paper)})
            _search.AddThemeColorOverride(name,color);
        // _Draw paints the box, so the field itself is bare.
        foreach(var name in new[]{"normal","focus","read_only"})_search.AddThemeStyleboxOverride(name,new StyleBoxEmpty());
        _search.TextChanged+=text=>Game.Search(text,typing:true);
        _search.FocusEntered+=()=>Game.BeginSearch();
        _search.FocusExited+=QueueRedraw;
        _search.GuiInput+=SearchInput;
        AddChild(_search);
    }

    public override void _Process(double delta)=>_search.Visible=Game.Menu && !Game.Briefing && !Game.IsLoading;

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

    private void DrawRouteSelect()
    {
        if(Game.Bus==null)DrawMapBackdrop();
        else DrawRect(new(0,0,1440,900),new Color(.03f,.08f,.08f,.5f));
        Text("ANTILA  /  BUS DRIVING",60,62,14,_mint);
        Text(Game.Briefing?"Route briefing":"Choose a drive",60,110,36);
        Text(Game.Briefing?"Check the stops, pick a camera, then start.":"Real Hong Kong bus routes from Transport Department open data.",60,144,16,_muted);
        if(Game.Briefing)DrawBriefing(Game.Route);
        else DrawRouteList();
        Panel(620,64,760,756);
        if(Game.ChoosingFreeDrive)DrawPlacePicker();
        else if(Game.Briefing || Game.Listed.Count>0)DrawServicePreview(Game.Route);
        else TextCentered("No route to preview.",1000,430,18,_muted);
        Panel(60,836,1320,40);
        string sound="V  "+(AudioServer.IsBusMute(0)?"Unmute":"Sound");
        Text(Game.Briefing?$"ENTER  Start driving        ← / →  Stop page        C  Camera        ESC  Back to routes        {sound}":
            Searching?"Type to search        ↑ / ↓  Choose        ENTER  Briefing        ESC  Clear search":
            Game.ChoosingFreeDrive?"← / →  Starting point        [ / ]  Vehicle        ENTER  Start free drive        ↑ / ↓  Change mode        ESC  Back":
            $"↑ / ↓  Choose        ← / →  Page        1–{CardsPerPage}  Pick card        Ctrl+F  Search        SPACE  Free drive        ENTER  Briefing        {sound}",80,862,13,_paper);
        Text(DataCredit,31,889,9,_muted);
    }

    private void DrawRouteList()
    {
        RoundBox(SearchBox,_panel,Searching?_mint:_edge,Searching?2:1);
        DrawArc(new(82,183),7,0,Mathf.Tau,24,_muted,2,true);
        DrawLine(new(87,188),new(93,194),_muted,2,true);
        TextRight(Searching || Game.Filter.Query!=""?"ESC  Clear":"Ctrl+F",566,189,12,_mint);

        var (areas,lengths)=FilterChips();
        foreach(var (area,label,rect) in areas)FilterChip(rect,label,area==Game.Filter.Area);
        foreach(var (length,label,rect) in lengths)FilterChip(rect,label,length==Game.Filter.Length);
        int listed=Game.Listed.Count,total=Game.Routes.Count;
        TextRight(listed==total?$"{total} routes":$"{listed} of {total} routes",580,lengths[^1].Rect.Position.Y+19,12,_muted);

        var page=Game.PageRoutes;
        for(int slot=0;slot<page.Count;slot++)DrawRouteCard(slot,page[slot]);
        int pages=Main.Pages(listed,CardsPerPage);
        if(pages>1)Pager(PreviousCards,NextCards,Game.CardPage,pages,$"Page {Game.CardPage+1} of {pages}");
        else if(listed<total && listed<CardsPerPage)
        {
            float below=RouteCard(listed).Position.Y;
            if(listed==0)TextCentered("No routes match.",320,below+30,18,_paper);
            TextCentered("Clear the search or choose other filters to see more routes.",320,below+56,13,_muted);
        }

        Card(FreeCard,Game.ChoosingFreeDrive);
        DrawRect(new(FreeCard.Position,new(76,FreeCard.Size.Y)),new Color("29695e"));
        DrawCompass(FreeCard.Position+new Vector2(38,35),-.53f,18);
        Text("Free drive",154,776,18);
        Text("Any vehicle, any starting point. No timetable or scoring.",154,798,13,_muted);
        TextRight("SPACE",566,770,12,_mint);
    }

    private void DrawRouteCard(int slot,int index)
    {
        var route=Game.Routes[index];var r=RouteCard(slot);
        float Baseline(float on80)=>r.Position.Y+r.Size.Y*on80/80; // the card is 80 high unless chips wrap
        Card(r,!Game.ChoosingFreeDrive && index==Game.RouteIndex);
        DrawRect(new(r.Position,new(76,r.Size.Y)),route.Color);
        TextCentered(route.Number,98,Baseline(50),route.Number.Length>3?24:30);
        TextFit(route.Title,154,Baseline(27),390,17);
        TextRight($"{slot+1}",566,Baseline(24),12,_muted);
        Text(Elide(route.Chinese,400,13),154,Baseline(48),13,_muted);
        // A search that hit a place says which; otherwise the area and operator.
        string detail=Game.Filter.Match(route) is {Length:>0} found?found:$"{route.Area}   •   {route.OperatorName}";
        Text(Elide($"{route.Length/1000:0.0} km   •   {route.StopCount} stops   •   {detail}",412,12),154,Baseline(69),12,_mint);
    }

    private void DrawPlacePicker()
    {
        var (position,heading)=Game.FreeDrivePose;
        Text("STARTING POINT",640,96,14,_mint);
        Text(Game.FreeDrivePlaces[Game.FreeDrivePlace],640,136,29);
        if(Game.FreeDriveCircuitKey is {} key)
            Text($"{(key<=Key.F9?$"{key} or Shift+{1+(key-Key.F1)}":Main.KeyName(key))}   Guided circuit",1120,132,15,_mint);
        var area=new Rect2(640,150,720,244);
        DrawGpsSurface(new(area,Flat(position),.72f,0,area.GetCenter()),position,heading,true);
        DrawVehiclePicker();
        for(int i=0;i<Game.FreeDrivePlaces.Count;i++)
        {
            var r=PlaceButton(i);
            bool selected=i==Game.FreeDrivePlace;
            Card(r,selected);
            DrawCircle(r.Position+new Vector2(15,20),5,selected?_mint:new Color("516c67"));
            Text(Game.FreeDrivePlaces[i],r.Position.X+29,r.Position.Y+26,15,selected?_mint:_paper);
        }
        Text("GUIDED DRIVES",640,GuidedHintY,12,_mint);
        Text("T  Cross-Harbour     F  Kai Tak     ,  Sun Tin Wai     4 / 5  Diamond Hill / Prince Edward Rd East",760,GuidedHintY,13,_muted);
        Text(GuidedShortcutHint,760,GuidedHintY+22,13,_muted);
        DrawRect(FreeStartButton,_mint);
        Text($"ENTER    Start free drive in a {Main.Vehicle.Name.ToLowerInvariant()}",FreeStartButton.Position.X+20,FreeStartButton.Position.Y+32,19,new Color("12201f"));
    }
}
