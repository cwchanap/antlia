using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

// What route select lists: the search text plus one area and one length chip. It reads catalog
// fields only, so filtering never loads a route line.
public sealed class RouteFilter
{
    public static readonly (string Label,float From,float To)[] Lengths={
        ("Any length",0,float.MaxValue),("Under 5 km",0,5000),("5–9 km",5000,9000),("Over 9 km",9000,float.MaxValue)};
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

// Route select, briefing and results input. The selected route is always one of the results while
// there are any, so the card page follows from it.
public partial class Main
{
    public const int StopsPerPage=10;
    public readonly RouteFilter Filter=new();
    public List<int> Listed=new(); // catalog indexes that pass the filter
    public int StopPage,ResultPage;
    public int CardPage=>Math.Max(0,Listed.IndexOf(RouteIndex))/Hud.CardsPerPage;
    public List<int> PageRoutes=>Listed.Skip(CardPage*Hud.CardsPerPage).Take(Hud.CardsPerPage).ToList();
    public static int Pages(int items,int size)=>Math.Max(1,(items+size-1)/size);
    private static int Turned(int page,int delta,int items,int size)=>Math.Clamp(page+delta,0,Pages(items,size)-1);

    // Enter passes the box's text again, so there only a change counts as typing.
    public void Search(string text,bool typing=false){bool typed=typing || text!=Filter.Query;Filter.Query=text;ApplyFilter(typed);}
    public void BeginSearch(){ChoosingFreeDrive=false;Hud.QueueRedraw();}

    // Newly typed text takes the listed route with that number, else the first result, so it opens on the
    // first page. Otherwise the selected route stays while it is still listed.
    private void ApplyFilter(bool typed=false)
    {
        Listed=Enumerable.Range(0,Routes.Count).Where(i=>Filter.Match(Routes[i])!=null).ToList();
        ChoosingFreeDrive=false;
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

    // Up and down go through every result, then the free drive card.
    private void SelectDriveCard(int delta)
    {
        int count=Listed.Count+1,at=ChoosingFreeDrive?-1:Listed.IndexOf(RouteIndex);
        int next=((at<0?Listed.Count:at)+delta+count)%count;
        if(next==Listed.Count)ChoosingFreeDrive=true;
        else PreviewRoute(Listed[next]);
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
        ChoosingFreeDrive=false;Briefing=true;StopPage=0;
        Hud.LeaveSearch();
    }

    private void LaunchService()=>LaunchDrive($"{Route.Number}    {Route.Name}",()=>BeginRoute(RouteIndex));

    private static int Arrow(InputEvent e)=>e is InputEventKey {Pressed:true,Keycode:Key.Left or Key.Right} key?key.Keycode==Key.Right?1:-1:0;

    // The card slot an unmodified number key names, or -1. Shift and digit is a guided circuit.
    private static int CardKey(InputEvent e)
    {
        if(e is not InputEventKey {Pressed:true,Echo:false,ShiftPressed:false,CtrlPressed:false,AltPressed:false,MetaPressed:false} key)return -1;
        var code=key.PhysicalKeycode==Key.None?key.Keycode:key.PhysicalKeycode;
        return code>=Key.Key1 && code<Key.Key1+Hud.CardsPerPage?(int)(code-Key.Key1):-1;
    }

    private void MenuInput(InputEvent e)
    {
        // The search box owns the keyboard while it has focus.
        if(e is InputEventKey or InputEventAction && Hud.Searching)return;
        if(e.IsActionPressed("mute")){AudioServer.SetBusMute(0,!AudioServer.IsBusMute(0));return;}
        if(e is InputEventKey {Pressed:true,Keycode:Key.F12}){Capture();return;}
        Vector2? at=e is InputEventMouseButton {Pressed:true,ButtonIndex:MouseButton.Left} click?Hud.Virtual(click.Position):null;
        if(Briefing){BriefingInput(e,at);return;}
        bool searching=Hud.Searching; // a click leaves the box before its target is read
        if(e is InputEventMouseButton {Pressed:true})Hud.LeaveSearch();
        // Ahead of the shortcuts, where F starts the Kai Tak drive.
        if(e is InputEventKey {Pressed:true,Keycode:Key.F} find && (find.CtrlPressed || find.MetaPressed)){Hud.FocusSearch();return;}
        if(at is {} point && ListClick(point,searching))return;
        if(FreeDriveMenuInput(e))return;
        int slot=CardKey(e),turn=Arrow(e);
        if(e.IsActionPressed("menu_up"))SelectDriveCard(-1);
        else if(e.IsActionPressed("menu_down"))SelectDriveCard(1);
        else if(e.IsActionPressed("confirm"))OpenBriefing();
        else if(e.IsActionPressed("pause") && Filter.Query!="")Hud.ClearSearch();
        else if(turn!=0)TurnCards(turn);
        // Guided drive keys work only on the free drive card, so typing with the box unfocused cannot start a load.
        else if(ChoosingFreeDrive && TryFreeDriveShortcut(e))return;
        else if(slot>=0)PickCard(slot); // in free drive, 4 and 5 are guided drives and 1–3 still pick
    }

    // Mouse targets of the result list: search box, chips, cards and both pagers.
    private bool ListClick(Vector2 at,bool searching)
    {
        bool preview=!ChoosingFreeDrive && Listed.Count>0;
        var (areas,lengths)=Hud.FilterChips();
        int area=areas.FindIndex(c=>c.Rect.HasPoint(at)),length=lengths.FindIndex(c=>c.Rect.HasPoint(at));
        var page=PageRoutes;
        int slot=Enumerable.Range(0,page.Count).FirstOrDefault(i=>Hud.RouteCard(i).HasPoint(at),-1);
        // The box reads "ESC  Clear" while it has focus, even when empty.
        if((searching || Filter.Query!="") && Hud.ClearSearchButton.HasPoint(at))Hud.ClearSearch();
        else if(Hud.SearchBox.HasPoint(at))Hud.FocusSearch();
        else if(area>=0){Filter.Area=areas[area].Area;ApplyFilter();}
        else if(length>=0){Filter.Length=lengths[length].Length;ApplyFilter();}
        else if(Hud.PreviousCards.HasPoint(at))TurnCards(-1);
        else if(Hud.NextCards.HasPoint(at))TurnCards(1);
        else if(preview && Hud.PreviousStops.HasPoint(at))TurnStops(-1);
        else if(preview && Hud.NextStops.HasPoint(at))TurnStops(1);
        else if(slot<0)return false;
        else if(!ChoosingFreeDrive && page[slot]==RouteIndex)OpenBriefing();
        else PreviewRoute(page[slot]);
        return true;
    }

    private void BriefingInput(InputEvent e,Vector2? at)
    {
        bool Clicked(Rect2 button)=>at is {} point && button.HasPoint(point);
        int turn=Clicked(Hud.PreviousBriefingStops)?-1:Clicked(Hud.NextBriefingStops)?1:Arrow(e);
        if(e.IsActionPressed("confirm") || Clicked(Hud.StartButton))LaunchService();
        else if(e.IsActionPressed("pause") || e.IsActionPressed("routes") || Clicked(Hud.BackButton)){Briefing=false;StopPage=0;}
        else if(e.IsActionPressed("camera") || Clicked(Hud.CameraButton))BriefingCab=!BriefingCab;
        else if(turn!=0)TurnStops(turn);
    }

    // The results table pages with the arrows or its buttons.
    private bool ResultsInput(InputEvent e)
    {
        int turn=Arrow(e);
        if(e is InputEventMouseButton {Pressed:true,ButtonIndex:MouseButton.Left} click)
        {
            var at=Hud.Virtual(click.Position);
            turn=Hud.PreviousResults.HasPoint(at)?-1:Hud.NextResults.HasPoint(at)?1:0;
        }
        if(turn==0)return false;
        ResultPage=Turned(ResultPage,turn,StopLog.Count,StopsPerPage);
        return true;
    }
}
