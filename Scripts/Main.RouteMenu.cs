using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

// What the route screen lists: the search text plus one area and one length chip. It reads catalog
// fields only, so filtering never loads a route line.
public sealed class RouteFilter
{
    public static readonly (string Label,float From,float To)[] Lengths={
        ("Any length",0,float.MaxValue),("<5",0,5000),("5–9",5000,9000),("9+",9000,float.MaxValue)};
    public string Query="",Area=""; // an empty area means all of them
    public int Length; // index into Lengths

    public static bool InBand(ServiceRoute route,int band)=>route.Length>=Lengths[band].From && route.Length<Lengths[band].To;

    // Null when the route is filtered out. Otherwise the place the search text found, or "" when
    // there is nothing to point out: no text, or it matched the number, operator or area.
    public string? Match(ServiceRoute route)
    {
        if((Area!="" && route.Area!=Area) || !InBand(route,Length))return null;
        string query=Query.Trim();
        bool Has(string text)=>text.Contains(query,StringComparison.OrdinalIgnoreCase);
        bool Starts(string text)=>text.StartsWith(query,StringComparison.OrdinalIgnoreCase);
        if(query=="" || Starts(route.Number) || Starts($"{route.OperatorName} {route.Number}") || Has(route.Area))return "";
        if(Has(route.Origin))return "starts at "+route.Origin;
        if(Has(route.OriginChinese))return "starts at "+route.OriginChinese;
        if(route.StopNames.Concat(route.StopNamesChinese).FirstOrDefault(Has) is {} stop)return "stops at "+stop;
        string end=route.Circular?"via ":"ends at ";
        if(Has(route.Destination))return end+route.Destination;
        return Has(route.DestinationChinese)?end+route.DestinationChinese:null;
    }
}

// Route list and briefing input. The selected route is always one of the results while there are any,
// so the card page follows from it.
public partial class Main
{
    public const int StopsPerPage=10;
    public readonly RouteFilter Filter=new();
    public List<int> Listed=new(); // catalog indexes that pass the filter
    public int StopPage;
    public int CardPage=>Math.Max(0,Listed.IndexOf(RouteIndex))/Hud.CardsPerPage;
    public List<int> PageRoutes=>Listed.Skip(CardPage*Hud.CardsPerPage).Take(Hud.CardsPerPage).ToList();
    public static int Pages(int items,int size)=>Math.Max(1,(items+size-1)/size);
    private static int Turned(int page,int delta,int items,int size)=>Math.Clamp(page+delta,0,Pages(items,size)-1);

    // Enter passes the box's text again, so there only a change counts as typing.
    public void Search(string text,bool typing=false){bool typed=typing || text!=Filter.Query;Filter.Query=text;ApplyFilter(typed);}

    // Newly typed text takes the listed route with that number, else the first result, so it opens on the
    // first page. Otherwise the selected route stays while it is still listed.
    private void ApplyFilter(bool typed=false)
    {
        Listed=Enumerable.Range(0,Routes.Count).Where(i=>Filter.Match(Routes[i])!=null).ToList();
        string query=Filter.Query.Trim();
        bool fresh=typed && query!=""; // clearing the box keeps the selection
        int exact=fresh?Listed.FindIndex(i=>Routes[i].Number.Equals(query,StringComparison.OrdinalIgnoreCase)):-1;
        int pick=exact>=0?Listed[exact]:Listed.Count==0 || !fresh && Listed.Contains(RouteIndex)?RouteIndex:Listed[0];
        if(pick!=RouteIndex)PreviewRoute(pick);
        Hud.QueueRedraw();
    }

    public void StepResult(int delta)
    {
        if(Listed.Count>0)PreviewRoute(Listed[(Math.Max(0,Listed.IndexOf(RouteIndex))+delta+Listed.Count)%Listed.Count]);
    }

    private void TurnCards(int delta)
    {
        int page=Turned(CardPage,delta,Listed.Count,Hud.CardsPerPage);
        if(page!=CardPage)PreviewRoute(Listed[page*Hud.CardsPerPage]);
    }

    private void TurnStops(int delta)=>StopPage=Turned(StopPage,delta,Route.StopCount,StopsPerPage);

    private void PickCard(int slot)
    {
        var page=PageRoutes;
        if(slot<page.Count)PreviewRoute(page[slot]);
    }

    public void OpenBriefing()
    {
        if(Listed.Count==0)return;
        StopPage=0;Screen=AppScreen.Briefing;
        Hud.LeaveSearch();
    }

    // Any route's briefing, for the stats. Filters that hide the route are lifted, as the route list lies behind.
    public void BriefRoute(ServiceRoute route)
    {
        int index=Routes.IndexOf(route);
        if(!Listed.Contains(index)){Hud.ClearSearch();Filter.Area="";Filter.Length=0;ApplyFilter();}
        PreviewRoute(index);OpenBriefing();
    }

    private void LaunchService()=>LaunchDrive(Route.Destination,()=>BeginRoute(RouteIndex));

    internal static int Arrow(InputEvent e)=>e is InputEventKey {Pressed:true,Keycode:Key.Left or Key.Right} key?key.Keycode==Key.Right?1:-1:0;

    // The card slot an unmodified number key names, or -1.
    private static int CardKey(InputEvent e)
    {
        var code=KeyOf(e);
        return code>=Key.Key1 && code<Key.Key1+Hud.CardsPerPage?(int)(code-Key.Key1):-1;
    }

    private void RoutesInput(InputEvent e,Vector2? at)
    {
        bool searching=Hud.Searching; // a click leaves the box before its target is read
        if(e is InputEventMouseButton {Pressed:true})Hud.LeaveSearch();
        if(e is InputEventKey {Pressed:true,Keycode:Key.F} find && (find.CtrlPressed || find.MetaPressed)){Hud.FocusSearch();return;}
        if(at is {} point && ListClick(point,searching))return;
        int slot=CardKey(e),turn=Arrow(e);
        if(e.IsActionPressed("menu_up"))StepResult(-1);
        else if(e.IsActionPressed("menu_down"))StepResult(1);
        else if(e.IsActionPressed("confirm"))OpenBriefing();
        else if(e.IsActionPressed("pause")){if(Filter.Query!="")Hud.ClearSearch();else Back();}
        else if(turn!=0)TurnCards(turn);
        else if(slot>=0)PickCard(slot);
    }

    // Mouse targets of the route list: search box, chips, cards, pager and Continue.
    private bool ListClick(Vector2 at,bool searching)
    {
        var (areas,lengths)=Hud.FilterChips();
        int area=areas.FindIndex(c=>c.Rect.HasPoint(at)),length=lengths.FindIndex(c=>c.Rect.HasPoint(at));
        var page=PageRoutes;
        int slot=Enumerable.Range(0,page.Count).FirstOrDefault(i=>Hud.RouteCard(i).HasPoint(at),-1);
        // The box offers "Esc Clear" while it has focus, even when empty.
        if((searching || Filter.Query!="") && Hud.ClearSearchButton.HasPoint(at))Hud.ClearSearch();
        else if(Hud.SearchBox.HasPoint(at))Hud.FocusSearch();
        else if(area>=0){Filter.Area=areas[area].Area;ApplyFilter();}
        // A second click on the chosen length band lifts it again.
        else if(length>=0){int band=lengths[length].Length;Filter.Length=Filter.Length==band?0:band;ApplyFilter();}
        else if(Hud.PreviousCards.HasPoint(at))TurnCards(-1);
        else if(Hud.NextCards.HasPoint(at))TurnCards(1);
        else if(Hud.ContinueButton.HasPoint(at))OpenBriefing();
        else if(slot<0)return false;
        else if(page[slot]==RouteIndex)OpenBriefing();
        else PreviewRoute(page[slot]);
        return true;
    }

    private void BriefingInput(InputEvent e,Vector2? at)
    {
        bool Clicked(Rect2 button)=>at is {} point && button.HasPoint(point);
        int turn=Clicked(Hud.PreviousBriefingStops)?-1:Clicked(Hud.NextBriefingStops)?1:Arrow(e);
        if(e.IsActionPressed("confirm") || Clicked(Hud.StartButton))LaunchService();
        else if(e.IsActionPressed("pause") || e.IsActionPressed("routes"))Back();
        else if(e.IsActionPressed("camera"))StartInCab=!StartInCab;
        else if(Clicked(Hud.ChaseButton))StartInCab=false;
        else if(Clicked(Hud.CabButton))StartInCab=true;
        else if(turn!=0)TurnStops(turn);
    }
}
