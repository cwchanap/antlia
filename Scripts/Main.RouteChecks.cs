using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

// Route data and service checks, the test driver and route evidence.
public partial class Main
{
    private const string DrivenRoute="281"; // the short route the automated checks drive

    private static string? RouteArgument()=>OS.GetCmdlineUserArgs().FirstOrDefault(a=>a.StartsWith("--route="))?[8..];

    // Pedal and steering inputs for one step: pure pursuit on the route lane, braking for bends, the next bay and signals.
    private static (float Throttle,float Brake,float Steer) Autopilot(ServiceRoute route,float along,Vector3 position,float yaw,float speed,float stopAt,bool signal)
    {
        var path=route.Path;
        float bend=Mathf.Max(Mathf.Abs(Mathf.AngleDifference(path.Heading(along+4),path.Heading(along+22))),Mathf.Abs(Mathf.AngleDifference(path.Heading(along),path.Heading(along+12))));
        float look=bend>.5f?9:12;
        var delta=path.At(along+look,route.LaneAt(along+look))-position;
        float error=Mathf.AngleDifference(yaw,Mathf.Atan2(-delta.X,-delta.Z));
        float limit=bend>.7f?3:bend>.35f?4.5f:bend>.15f||Mathf.Abs(error)>.2f?6:9;
        float brake=speed>limit+.3f || stopAt-along<speed*speed/8+2 || signal?1:0;
        return (brake==0 && speed<limit?1:0,brake,Mathf.Clamp(Mathf.Atan(12*Mathf.Sin(error)/look)/Mathf.DegToRad(32),-1,1));
    }

    // Every route's data, without the world: assembly, lane, stops, progress tracking and a kinematic drive.
    private void CheckRouteData()
    {
        void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        CheckRoadDirections();
        CheckDriveStarts();
        CheckLaneCounts();
        CheckLanePostings();
        Check(Routes.Count>0 && Routes.Select(r=>r.Number).Distinct().Count()==Routes.Count,"route numbers must be unique");
        int returns=0,overshoots=0,narrows=0;
        foreach(var route in Routes)
        {
            LoadLine(route);
            var path=route.Path;var stops=route.Stops;
            Check(Mathf.Abs(path.Length-route.Length)<route.Length*.01f,$"{route.Number} is {path.Length:0} m but the catalog says {route.Length:0} m");
            for(int i=0;i<stops.Count;i++)
            {
                Check(i==0?stops[i].Distance>=40:stops[i].Distance>=stops[i-1].Distance+59,$"{route.Number} stops must be in order and apart: {stops[i].Name} at {stops[i].Distance:0} m");
                Check(i==stops.Count-1?stops[i].Passengers==0:stops[i].Passengers is >=2 and <=7,$"{route.Number} {stops[i].Name} waiting passengers: {stops[i].Passengers}");
            }
            Check(stops[^1].Distance<=path.Length-19 && stops[^1].Distance>path.Length-120,$"{route.Number} terminus must close the route: {stops[^1].Distance:0}/{path.Length:0} m");
            foreach(var stop in stops)
                Check(!ArrowInBay(path.At(stop.Distance,stop.Lane),path.Forward(stop.Distance)),$"{route.Number} {stop.Name}: a lane arrow lies in the bay");
            for(float d=0;d<=path.Length;d+=5)
                Check(route.LaneAt(d)<3 && route.LaneAt(d)>-21,$"{route.Number} lane strays from the kerb side at {d} m ({path.StreetAt(d)}): {route.LaneAt(d):0.0}");
            // Where the outer lane of a wide road is missing, the whole bus keeps to the paving that is there.
            _kerbGrid=BuildKerbGrid(CellsAlong(path),retainedOnly:true);
            foreach(string id in RouteSections(route))
            {
                int index=_harbourRoadIndex[id.TrimStart('-')];bool back=id.StartsWith('-');
                if(!DistrictTapers().TryGetValue(index,out var edges))continue;
                var (_,_,_,width,line)=HarbourRoads[index];var right=RoadSides(line).Right;
                for(int k=1;k<line.Count-1;k++)
                {
                    float edge=back?edges.At[k].Y:edges.At[k].X;
                    if(edge>width/2-PlainStep)continue;
                    float d=path.Project(line[k]).Distance;
                    var body=path.At(d,route.LaneAt(d)-BusEnvelopeWidth/2);
                    float left=edge+(body-line[k]).Dot(right[k].Normalized())*(back?-1:1);
                    narrows++;
                    Check(left>0 || Carriageway(body)!=null,$"{route.Number} leaves the paving at {d:0} m ({path.StreetAt(d)}, {id}) by {-left:0.00} m");
                }
            }
            _kerbGrid=null;
            // Routes may cross and repeat their own roads, so progress must follow the bus.
            float progress=route.Start;
            for(float d=route.Start;d<=stops[^1].Distance;d+=5)
            {
                float found=Track(route,path.At(d,route.LaneAt(d)),path.Forward(d),ref progress).Distance;
                Check(Mathf.Abs(found-d)<3,$"{route.Number} progress jumps at {d} m ({path.StreetAt(d)}): {found:0} m");
            }
            // Where the nearest line is an outbound pass, a bus that lost its place must rejoin the leg back once
            // past that pass. Before it, the same pose is a bus facing the wrong way, which must not skip ahead.
            for(float d=route.Start;d<=stops[^1].Distance;d+=5)
            {
                var at=path.At(d,route.LaneAt(d));var forward=path.Forward(d);
                float outbound=path.Project(at).Distance,past=outbound+200;
                if(forward.Dot(path.Forward(outbound))>-.9f || past>=d || path.Project(at,route.Start-60,route.Start+160).Gap<=25 ||
                    path.Project(at,past-60,past+160).Gap<=25)continue;
                returns++;
                float stale=route.Start;
                if(outbound>stale)
                {
                    Track(route,at,forward,ref stale);
                    Check(stale==route.Start,$"{route.Number} skips ahead at {outbound:0} m ({path.StreetAt(outbound)}) to {stale:0} m");
                }
                stale=past;
                float found=Track(route,at,forward,ref stale).Distance;
                Check(Mathf.Abs(found-d)<3,$"{route.Number} does not rejoin the leg back at {d} m ({path.StreetAt(d)}): {found:0} m");
            }
            // A bus carrying straight on where the route turns away, its progress window still ending at the bay,
            // projects back onto it and looks lined up.
            for(int i=0;i<stops.Count;i++)
            {
                var mark=path.At(stops[i].Distance,stops[i].Lane);
                var ahead=(path.Forward(stops[i].Distance) with {Y=0}).Normalized();
                for(float past=12;past<=60;past+=4)
                {
                    var at=mark+ahead*past;float stale=stops[i].Distance-160;
                    Track(route,at,ahead,ref stale); // twice: a waiting bus is tracked until its progress settles
                    var (along,lateral,gap)=Track(route,at,ahead,ref stale);
                    if(!AtStop(route,i,along,lateral,mark,ahead))continue; // judged from the mark: the line-up alone
                    Check(!AtStop(route,i,along,lateral,at,ahead),$"{route.Number} can board {past} m past {stops[i].Name}");
                    if(gap>25)overshoots++;
                }
            }
            var (time,worst,bay)=SimulateDrive(route);
            GD.Print($"ANTILA_ROUTE_DATA: {route.Number} {path.Length:0} m, {stops.Count} stops, {route.TotalPassengers} passengers, {path.Turns.Count} turns; simulated {time:0} s, worst lane error {worst:0.00} m, worst bay offset {bay:0.0} m");
        }
        CheckOneWayArrows();
        Check(returns>0,"the rejoin check needs a route that drives a road both ways");
        Check(overshoots>0,"the boarding check needs a lost bus lined up past a bay");
        Check(narrows>0,"the paving check needs a route on a road whose outer lane ends");
        GD.Print($"ANTILA_ROUTE_DATA_OK: {Routes.Count} routes assembled and drivable");
    }

    // Clicks and keys through the real input path, as a player gives them. A button acts on release, and
    // only once the pointer has moved over it.
    private void PushClick(Vector2 at)
    {
        using(var move=new InputEventMouseMotion {Position=at,GlobalPosition=at})GetViewport().PushInput(move,true);
        foreach(bool pressed in new[]{true,false})
        {
            using var e=new InputEventMouseButton {ButtonIndex=MouseButton.Left,Pressed=pressed,Position=at,GlobalPosition=at};
            GetViewport().PushInput(e,true);
        }
    }

    private void PushClick(Control control)=>PushClick(control.GetGlobalRect().GetCenter());

    private void PushKey(Key key,bool ctrl=false,long unicode=0)
    {
        foreach(bool pressed in new[]{true,false})
        {
            using var e=new InputEventKey {Keycode=key&~Alt,PhysicalKeycode=key&~Alt,AltPressed=pressed && (key&Alt)!=0,
                CtrlPressed=ctrl && pressed,Unicode=pressed?unicode:0,Pressed=pressed};
            GetViewport().PushInput(e,true);
        }
    }

    // Main page, lobby and config: keys and clicks reach their buttons, and Esc goes back one level.
    private async Task CheckMenuScreens()
    {
        void Check(bool ok,string message){if(!ok)throw new Exception("Menu screens: "+message);}
        async Task Frame()=>await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        var main=Ui<MainScreen>();var lobby=Ui<LobbyScreen>();var config=Ui<ConfigScreen>();
        ShowScreen(AppScreen.Main);await Frame();
        Check(Menu && main.Visible && !lobby.Visible && !config.Visible,"the main page must be the only screen up");
        PushKey(Key.Escape);Check(Screen==AppScreen.Main,"Esc must stay on the main page");
        PushKey(Key.Enter);Check(Screen==AppScreen.Lobby && lobby.Visible && !main.Visible,"Enter must start the game");
        await Frame();
        PushKey(Key.Enter);Check(Screen==AppScreen.Routes && !lobby.Visible,"the lobby's first card must open the routes");
        PushKey(Key.Escape);Check(Screen==AppScreen.Lobby,"Esc must leave the routes");
        await Frame();
        PushKey(Key.Right);PushKey(Key.Enter);Check(Screen==AppScreen.Taxi,"the lobby's second card must open the taxi screen");
        PushKey(Key.Right);Check(ShiftStart==1,"right must take the next shift start");
        PushKey(Key.Left);PushKey(Key.Left);Check(ShiftStart==FreeDrivePlaces.Count-1,"the shift start must wrap");
        PushClick(Hud.PlaceButton(0).GetCenter()*Hud.GetViewportRect().Size/new Vector2(1440,900));
        Check(ShiftStart==0 && !IsLoading,"a station must pick the shift start");
        PushKey(Key.Escape);Check(Screen==AppScreen.Lobby,"Esc must leave the taxi screen");
        await Frame();
        PushKey(Key.Right);PushKey(Key.Enter);Check(Screen==AppScreen.FreeDrive,"the lobby's third card must open free drive");
        PushClick(UiKit.BackButton.GetCenter());Check(Screen==AppScreen.Lobby,"the back button must leave free drive");
        await Frame();
        PushClick(lobby.GetNode<Button>("Route"));Check(Screen==AppScreen.Routes,"a click must open the routes");
        PushClick(UiKit.BackButton.GetCenter());Check(Screen==AppScreen.Lobby,"the back button must leave the routes");
        await Frame();
        PushClick(lobby.GetNode<Button>("Back"));Check(Screen==AppScreen.Main,"the lobby's back button must return");
        await Frame();
        PushClick(main.GetNode<Button>("Start"));Check(Screen==AppScreen.Lobby,"a click must start the game");
        PushKey(Key.Escape);Check(Screen==AppScreen.Main,"Esc must leave the lobby");
        await Frame();
        PushClick(main.GetNode<Button>("Config"));Check(Screen==AppScreen.Config && config.Visible,"Config must open");
        await Frame();
        float volume=Settings.Volume;
        bool Heard()=>Mathf.IsEqualApprox(AudioServer.GetBusVolumeDb(0),Mathf.LinearToDb(Mathf.Max(Settings.Volume,.0001f)));
        // A window made fullscreen through the OS keeps that mode across a volume step and a reload of the
        // settings, and the switch shows it. Headless has no window to change, so only a display proves this.
        var mode=DisplayServer.WindowGetMode();
        DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen);
        var changed=DisplayServer.WindowGetMode();
        PushKey(Key.Left);Check(Settings.Volume<volume && Heard(),"left must turn the sound down");
        PushKey(Key.Right);Check(Mathf.IsEqualApprox(Settings.Volume,volume) && Heard(),"right must turn it back up");
        Check(Settings.Fullscreen==Settings.WindowFullscreen,"a volume step must keep the window's own mode");
        Settings.Load(false);
        Check(DisplayServer.WindowGetMode()==changed,"only the fullscreen switch may set the window mode");
        await Frame();
        Check(config.GetNode<CheckButton>("Fullscreen").ButtonPressed==Settings.WindowFullscreen,"the switch must show the window mode");
        DisplayServer.WindowSetMode(mode);await Frame();
        bool full=Settings.Fullscreen;
        PushClick(config.GetNode<Button>("Fullscreen"));Check(Settings.Fullscreen!=full,"the fullscreen switch must toggle");
        PushClick(config.GetNode<Button>("Fullscreen"));Check(Settings.Fullscreen==full,"the fullscreen switch must toggle back");
        bool cab=StartInCab;
        PushClick(config.GetNode<Button>(cab?"Chase":"Cab"));Check(StartInCab!=cab,"the starting camera must change");
        PushClick(config.GetNode<Button>(cab?"Cab":"Chase"));Check(StartInCab==cab,"the starting camera must change back");
        PushKey(Key.Escape);Check(Screen==AppScreen.Main && !config.Visible,"Esc must close config");
    }

    private async void RunRouteMenuCheck()
    {
        try{await CheckRouteMenu();QuitGame();}
        catch(Exception error){GD.PushError("ANTILA_ROUTE_MENU_FAILED: "+error);QuitGame(1);}
    }

    // The menus, the route list, the briefing, the free drive screen and the results through the real input
    // path: the GUI first, then the game. It needs the HUD but no world, so it runs without the binary assets.
    private async Task CheckRouteMenu()
    {
        void Check(bool ok,string message){if(!ok)throw new Exception("Route menu: "+message);}
        async Task Frame()=>await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        void Press(Key key,bool ctrl=false,long unicode=0)=>PushKey(key,ctrl,unicode);
        // Each character arrives with the key that a shortcut would see.
        async Task Type(string text)
        {
            foreach(char c in text)Press(c==' '?Key.Space:char.IsAsciiLetterOrDigit(c)?(Key)char.ToUpperInvariant(c):Key.None,unicode:c);
            await Frame();
        }
        void Click(Rect2 button)=>PushClick(button.GetCenter()*Hud.GetViewportRect().Size/new Vector2(1440,900));
        void AreaChip(string area)=>Click(Hud.FilterChips().Areas.Single(c=>c.Area==area).Rect);
        void LengthChip(int band)=>Click(Hud.FilterChips().Lengths.Single(c=>c.Length==band).Rect);
        string Results()=>string.Join(",",Listed.Select(i=>Routes[i].Number));
        bool Idle()=>Screen==AppScreen.Routes && !IsLoading && !HarbourDrive;
        bool Briefed()=>Screen==AppScreen.Briefing && !IsLoading && !HarbourDrive;
        // What the menu should show comes from the catalog, so adding a route needs no change here.
        static string Numbers(IEnumerable<ServiceRoute> routes)=>string.Join(",",routes.Select(r=>r.Number));
        List<ServiceRoute> Found(string query)=>Routes.Where(r=>r.Number.StartsWith(query,StringComparison.OrdinalIgnoreCase) ||
            $"{r.OperatorName} {r.Number}".StartsWith(query,StringComparison.OrdinalIgnoreCase) ||
            r.StopNames.Concat(r.StopNamesChinese).Concat(new[]{r.Area,r.Origin,r.OriginChinese,r.Destination,r.DestinationChinese})
                .Any(text=>text.Contains(query,StringComparison.OrdinalIgnoreCase))).ToList();
        int Band(ServiceRoute route)=>Enumerable.Range(1,RouteFilter.Lengths.Length-1).Single(b=>RouteFilter.InBand(route,b));
        string every=Numbers(Routes);
        int Index(string number)=>Routes.FindIndex(r=>r.Number==number);
        const int cards=Hud.CardsPerPage;
        int pages=Pages(Routes.Count,cards),last=(pages-1)*cards;

        await CheckMenuScreens();
        CheckTaxiRules();
        await CheckStats();
        ShowScreen(AppScreen.Routes);Hud.ClearSearch();PreviewRoute(0);await Frame();
        bool muted=AudioServer.IsBusMute(0);
        Check(Results()==every && CardPage==0,"every route must be listed, from the first page: "+Results());

        // Keys typed past the unfocused search box must not load a drive: guided keys need the free drive screen.
        foreach(var key in FreeDriveShortcuts.Select(s=>s.Key).Concat(new[]{Key.Z,Key.Bracketleft,Key.Bracketright,Key.Slash,Key.Backslash})
            .Where(k=>k<Key.Key1 || k>=Key.Key1+cards))Press(key);
        Check(Idle() && RouteIndex==0,"a guided drive key on the route list must do nothing");

        // Card pages: arrows, pager buttons, number keys and clicks.
        Check(pages>1,"the pager checks need a second page of routes");
        for(int page=1;page<pages;page++)
        {
            Press(Key.Right);Check(CardPage==page && RouteIndex==page*cards,"right must open the next page");
        }
        Press(Key.Right);Check(CardPage==pages-1 && RouteIndex==last,"the last page must not wrap");
        for(int slot=Routes.Count-last;slot<cards;slot++)Press(Key.Key1+slot);
        Check(Idle() && RouteIndex==last,"a number without a card must do nothing");
        for(int page=pages-2;page>=0;page--)
        {
            Press(Key.Left);Check(CardPage==page && RouteIndex==page*cards,"left must open the previous page");
        }
        Press(Key.Key5);Check(Idle() && RouteIndex==4,"5 must pick the fifth card");
        Press(Key.Key2);Check(RouteIndex==1,"2 must pick the second card");
        Click(Hud.NextCards);Check(RouteIndex==cards,"the next button must page");
        Click(Hud.PreviousCards);Check(RouteIndex==0,"the previous button must page");
        Click(Hud.RouteCard(2));Check(Idle() && RouteIndex==2,"a click must select a card");
        Click(Hud.RouteCard(2));Check(Briefed() && RouteIndex==2,"a second click must open the briefing");
        Click(UiKit.BackButton);Check(Idle(),"the back button must leave the briefing");
        Click(Hud.ContinueButton);Check(Briefed() && RouteIndex==2,"Continue must open the briefing");
        Press(Key.Escape);Check(Idle(),"Esc must leave the briefing");

        // Chips come from the catalog and fit their column.
        var (areas,lengths)=Hud.FilterChips();
        Check(areas.Select(c=>c.Area).SequenceEqual(Routes.Select(r=>r.Area).Distinct().Prepend("")),"one chip per area");
        Check(areas.Select(c=>c.Rect).Concat(lengths.Select(c=>c.Rect)).All(r=>r.Position.X>=60 && r.End.X<=580) &&
            Hud.RouteCard(0).Size.Y>=70 && Hud.RouteCard(cards-1).End.Y<=Hud.PreviousCards.Position.Y,"chips and cards must fit above the pager");
        // The area with the most length bands, so that adding a length chip can narrow it.
        var area=Routes.GroupBy(r=>r.Area).MaxBy(g=>g.Select(Band).Distinct().Count())!.ToList();
        int kept=area.Contains(Route)?RouteIndex:Routes.IndexOf(area[0]);
        AreaChip(area[0].Area);Check(Results()==Numbers(area) && RouteIndex==kept,"area chip: "+Results());
        int band=Band(area[0]);
        LengthChip(band);Check(Results()==Numbers(area.Where(r=>Band(r)==band)),"area and length together: "+Results());
        // Not every catalog has an empty pair of chips, so filter by an area that has no route.
        Filter.Area="nowhere";ApplyFilter();await Frame();
        Check(Listed.Count==0,"an empty combination must list nothing: "+Results());
        int held=RouteIndex;
        Press(Key.Enter);Press(Key.Key1);Press(Key.Right);Click(Hud.RouteCard(0));Click(Hud.ContinueButton);
        Press(Key.Down);Press(Key.Up);
        Check(Idle() && RouteIndex==held,"an empty list must not open or start anything");
        Press(Key.Escape);Check(Screen==AppScreen.Lobby,"Esc must go back with no routes listed");
        await Frame();
        ShowScreen(AppScreen.FreeDrive);Press(Key.Escape);Check(Screen==AppScreen.Lobby,"free drive must stay reachable with no routes listed");
        ShowScreen(AppScreen.Routes);await Frame();
        LengthChip(band);AreaChip(""); // a second click on the chosen length lifts it
        Check(Idle() && Filter.Length==0 && Results()==every && RouteIndex==held,"clearing the chips must restore the list and selection");

        // The search box takes every key while it has focus.
        Press(Key.F,ctrl:true);Check(Idle() && Hud.Searching,"Ctrl+F must focus the search box, not start the F drive");
        await Type("tv 4");
        Press(Key.Tab);Press(Key.Left);Press(Key.Right);
        Check(Idle() && Filter.Query=="tv 4" && AudioServer.IsBusMute(0)==muted,
            $"typing must not reach shortcuts or mute: '{Filter.Query}'");
        Press(Key.Escape);Check(Idle() && !Hud.Searching && Filter.Query=="" && Results()==every,"Esc must clear and leave the search");

        PreviewRoute(0);Click(Hud.SearchBox);Check(Hud.Searching,"a click must focus the search box");
        await Type("sun tin wai");
        Check(Results()==Numbers(Found("sun tin wai")) && Listed.Contains(RouteIndex),"stop search: "+Results());
        Check(Filter.Match(Routes[Index("281")])=="stops at Sun Tin Wai Estate" && Filter.Match(Routes[Index("81K")])=="starts at Sun Tin Wai",
            "a result must say which place matched");
        var shown=Listed.ToList();int start=shown.IndexOf(RouteIndex);
        for(int step=1;step<=shown.Count;step++)
        {
            Press(Key.Down);Check(RouteIndex==shown[(start+step)%shown.Count],"down must move through the results and wrap");
        }
        int above=shown[(start+shown.Count-1)%shown.Count];
        Press(Key.Up);Press(Key.Enter);
        Check(Briefed() && !Hud.Searching && RouteIndex==above,"Enter must brief the selected result");
        Press(Key.Escape);Check(Idle() && Filter.Query=="sun tin wai","the search must survive the briefing");
        Click(UiKit.BackButton);Check(Screen==AppScreen.Lobby,"the back arrow must go back with search text present");
        ShowScreen(AppScreen.Routes);await Frame();
        Press(Key.Escape);Check(Idle() && Filter.Query=="" && Results()==every,"Esc outside the box must clear the search");
        Press(Key.Escape);Check(Screen==AppScreen.Lobby,"Esc with nothing to clear must go back to the lobby");
        ShowScreen(AppScreen.Routes);await Frame();

        // Both languages, either case, part of a number, an operator and an operator's number. New text
        // opens on its own route number, else on the first result, even from another result further down.
        var queries=new[]{"黃大仙","天虹小學","翠竹","tseung kwan","28","KAI TAK"}
            .Concat(Routes.Select(r=>r.OperatorName.ToLowerInvariant()).Distinct())
            .Concat(Routes.Select(r=>$"{r.OperatorName} {r.Number}"));
        foreach(var query in queries)
        {
            var found=Found(query);
            Hud.ClearSearch();
            if(found.Count>0)PreviewRoute(Routes.IndexOf(found[^1]));
            Click(Hud.SearchBox);await Type(query);
            Check(found.Count>0 && Results()==Numbers(found),$"search '{query}' listed {Results()}, not {Numbers(found)}");
            var opened=found.FirstOrDefault(r=>r.Number.Equals(query,StringComparison.OrdinalIgnoreCase))??found[0];
            Check(Route==opened,$"typing '{query}' selected {Route.Number}, not {opened.Number}");
        }
        // Only new text takes the exact number: after an arrow, Enter and the chips keep the result it reached.
        string number=Routes.Select(r=>r.Number).FirstOrDefault(n=>Found(n).Count>1)??"";
        Check(number!="","the arrow checks need a number that also lists another route");
        Hud.ClearSearch();Click(Hud.SearchBox);await Type(number);
        Press(Key.Down);
        int arrowed=RouteIndex;
        Press(Key.Enter);
        Check(Briefed() && RouteIndex==arrowed && Route.Number!=number,$"{number}, Down, Enter briefed {Route.Number}");
        Press(Key.Escape);AreaChip("");
        Check(Idle() && RouteIndex==arrowed,$"a chip that keeps the arrowed route selected {Route.Number}");
        // A route's number selects that route, even from another route that the number also lists.
        foreach(var route in Routes)
        {
            Hud.ClearSearch();PreviewRoute(Routes.IndexOf(Found(route.Number).LastOrDefault(r=>r!=route)??route));
            Click(Hud.SearchBox);await Type(route.Number);
            Check(Route==route,$"typing {route.Number} selected {Route.Number}");
        }
        await Type("zzz");
        Press(Key.Enter);Press(Key.Down);
        Check(Idle() && Hud.Searching && Listed.Count==0,"no match must not open or start anything");
        Click(Hud.ClearSearchButton);Check(!Hud.Searching && Filter.Query=="" && Results()==every,"the clear button must reset the search");
        Click(Hud.SearchBox);Click(Hud.ClearSearchButton);Check(!Hud.Searching,"the clear button must leave an empty search box");
        Click(Hud.SearchBox);await Type("281");Click(new Rect2(990,440,20,20));
        Check(Idle() && !Hud.Searching && Filter.Query=="281","a click elsewhere must leave the search box");
        Press(Key.F,ctrl:true);Check(Idle() && Hud.Searching,"Ctrl+F must return to the search box");
        Press(Key.Escape);

        // The vehicle picker and the starting points are on the free drive screen; the search box keeps its keys.
        var picked=Vehicle;Vehicle=FreeDriveVehicles[0];
        Click(Hud.SearchBox);Press(Key.Bracketright,unicode:']');Press(Key.Bracketleft,unicode:'[');await Frame();
        Check(Idle() && Hud.Searching && Vehicle==FreeDriveVehicles[0] && Filter.Query=="][",
            $"brackets must type in the search box: '{Filter.Query}', {Vehicle.Name}");
        Press(Key.Escape);ShowScreen(AppScreen.FreeDrive);await Frame();
        Press(Key.Bracketright);Check(Screen==AppScreen.FreeDrive && Vehicle==FreeDriveVehicles[1],"] on the free drive screen must take the next vehicle");
        Press(Key.Bracketleft);Check(Screen==AppScreen.FreeDrive && Vehicle==FreeDriveVehicles[0],"[ must go back");
        Click(Hud.VehicleChip(2));Check(Screen==AppScreen.FreeDrive && Vehicle==FreeDriveVehicles[2],"a vehicle tile must pick its vehicle");
        Vehicle=picked;
        int place=FreeDrivePlace;
        Click(Hud.PlaceButton(3));Check(Screen==AppScreen.FreeDrive && FreeDrivePlace==3,"a starting point must be clickable");
        Press(Key.Right);Check(FreeDrivePlace==4,"right must take the next starting point");
        Press(Key.Left);Check(FreeDrivePlace==3,"left must take the previous starting point");
        FreeDrivePlace=place;

        // Stop pages: the briefing's buttons and arrows.
        ShowScreen(AppScreen.Routes);PreviewRoute(Index("1"));await Frame();
        Press(Key.Enter);Check(Briefed() && StopPage==0,"the briefing starts at the first stops");
        Press(Key.Right);Press(Key.Right);Press(Key.Right);Check(StopPage==2,"briefing arrows, and the last stop page must not wrap");
        Press(Key.Left);Click(Hud.PreviousBriefingStops);Check(StopPage==0,"briefing previous button");
        Click(Hud.NextBriefingStops);Check(StopPage==1 && RouteIndex==Index("1"),"briefing next button");
        bool cab=StartInCab;
        Click(cab?Hud.ChaseButton:Hud.CabButton);Check(StartInCab!=cab,"the camera toggle must be clickable");
        Press(Key.C);Check(StartInCab==cab,"C must switch the camera back");
        Press(Key.Escape);Check(Idle() && StopPage==0,"Esc must return from the briefing");
        for(int next=0;next<Route.StopCount;next++)
        {
            var (first,count)=Hud.StopWindow(Route.StopCount,next);
            Check(next>=first && next<first+count,$"the M map must keep stop {next+1} in view");
        }

        // The results: one dot per stop, arrows and clicks pick one, and the tiles and keys lead on.
        StopLog.Clear();StopLog.AddRange(Route.Stops.Select(stop=>(stop.Name,0f,0f,0,false)));
        var results=Ui<ResultsScreen>();
        async Task Finish(){ResultStop=0;Complete=true;await Frame();}
        await Finish();
        Check(results.Visible && results.GetNode("Stops").GetChildCount()==Route.StopCount,"one result dot per stop");
        Press(Key.Right);Press(Key.Right);Check(ResultStop==2,"results arrows");
        Press(Key.Left);Check(ResultStop==1,"results back");
        for(int i=0;i<Route.StopCount;i++)Press(Key.Right);
        Check(ResultStop==Route.StopCount-1,"the last stop must not wrap");
        PushClick(results.GetNode<Button>("Stops/Stop3"));Check(ResultStop==3 && Complete,"a dot must pick its stop");
        Press(Key.Enter);Check(Screen==AppScreen.Routes && !results.Visible,"Enter must leave the results for the routes");
        await Finish();Press(Key.Q);Check(Screen==AppScreen.Main,"Q must leave the results for the main page");
        await Finish();PushClick(results.GetNode<Button>("Other"));Check(Screen==AppScreen.Routes,"the other route tile must open the routes");
        await Finish();PushClick(results.GetNode<Button>("MainPage"));Check(Screen==AppScreen.Main,"the main page tile must open the main page");
        StopLog.Clear();
        ShowScreen(AppScreen.Routes);PreviewRoute(0);
        GD.Print($"ANTILA_ROUTE_MENU_OK: {Routes.Count} routes; main page, lobby and config, card and briefing stop pages, chips, search, empty results, key capture, free drive picks and results");
    }

    // The bus model's steering and pedals without physics, so a bend it cannot take shows up before a world drive.
    private (float Time,float WorstLaneError,float WorstBayOffset) SimulateDrive(ServiceRoute route)
    {
        var path=route.Path;var position=path.At(route.Start,route.LaneAt(route.Start));
        float yaw=path.Heading(route.Start),speed=0,steering=0,progress=route.Start,time=0,worst=0,bay=0;
        const float dt=4f/60;
        for(int next=0;next<route.Stops.Count;time+=dt)
        {
            var forward=new Vector3(-Mathf.Sin(yaw),0,-Mathf.Cos(yaw));
            var (along,lateral,_)=Track(route,position,forward,ref progress);
            float off=Mathf.Abs(lateral-route.LaneAt(along));worst=Mathf.Max(worst,off);
            if(off>=3.5f || time>path.Length/3+route.Stops.Count*30)
                throw new Exception($"{route.Number} cannot be driven at {along:0} m ({path.StreetAt(along)}), stop {next+1}: lateral {lateral:0.0}, lane {route.LaneAt(along):0.0}, {time:0} s, {position}");
            if(speed*3.6f<.5f && AtStop(route,next,along,lateral,position,forward))
            {
                float offset=new Vector2(along-route.Stops[next].Distance,lateral-route.Stops[next].Lane).Length();
                bay=Mathf.Max(bay,offset);
                if(offset>=3)throw new Exception($"{route.Number} stops {offset:0.0} m from the mark at {route.Stops[next].Name}");
                next++;time+=8;continue;
            }
            var (throttle,brake,steer)=Autopilot(route,along,position,yaw,speed,route.Stops[next].Distance,false);
            steering=Mathf.MoveToward(steering,steer*Mathf.DegToRad(32),dt);
            speed=BusController.IntegrateSpeed(VehicleProfile.Bus,speed,throttle,brake,false,false,dt);
            yaw+=speed/VehicleProfile.Bus.Wheelbase*Mathf.Tan(steering)*dt;
            position+=new Vector3(-Mathf.Sin(yaw),0,-Mathf.Cos(yaw))*speed*dt;
            position.Y=path.At(along).Y;
        }
        return (time,worst,bay);
    }

    // Places the bus on its route and lets progress follow it there.
    private void PlaceOnRoute(float distance,float? lateral=null)
    {
        _progress=distance;
        Bus.ResetAt(Route.Path.At(distance,lateral??Route.LaneAt(distance)),Route.Path.Heading(distance));
    }

    // Road strips meet at slightly different heights (296M has three such edges), and a ramp comes up through
    // the flat ground a little below its edge: every vehicle must ride over both, while the same step on
    // anything else still stops it.
    private async Task CheckRoadLip()
    {
        var at=new Vector3(0,300,0); // clear of the world
        foreach(var vehicle in VehicleProfile.All)
        {
            Bus.Apply(vehicle);
            foreach(uint surface in new[]{BusController.GradeSurface,BusController.GroundSurface,0u})
            {
                var ground=new Node3D {Position=at};AddChild(ground);
                foreach(var (top,near,far) in new[]{(0f,20f,-2f),(.25f,-2f,-30f)})
                {
                    Vector3 a=new(-6,top,near),b=new(6,top,near),c=new(-6,top,far),d=new(6,top,far);
                    var slab=new StaticBody3D {CollisionLayer=1|surface};ground.AddChild(slab);
                    slab.AddChild(new CollisionShape3D {Shape=new ConcavePolygonShape3D {Data=new[]{a,c,b,b,c,d}}});
                }
                Bus.ResetAt(at+new Vector3(0,0,12),0);
                float past=-2.5f-vehicle.Nose,tilt=0; // the whole vehicle is beyond the edge at z=-2
                int contacts=Bus.Collisions;Bus.AutomaticTest=true;Bus.TestThrottle=1;
                for(int i=0;i<600 && Bus.Collisions==contacts && Bus.Position.Z>past;i++)
                {
                    await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
                    tilt=Mathf.Max(tilt,Mathf.Abs(Bus.Rotation.X));
                }
                float z=Bus.Position.Z,rise=Bus.Position.Y-at.Y;bool stopped=Bus.Collisions>contacts;
                Bus.TestThrottle=0;ground.QueueFree();
                // The step tilts the vehicle by its height over the distance between the two ends, and no further.
                if(surface!=0?stopped || z>past || rise<.15f || tilt>.13f/vehicle.PitchSpan+.01f:!stopped || z<vehicle.Nose-2.5f)
                    throw new Exception($"A 0.25 m {(surface!=0?"road or ground edge must be ridden over":"step on anything else must stop the vehicle")} ({vehicle.Name}): z={z:0.00}, rise={rise:0.00}, tilt={tilt:0.000}, contact={stopped}");
            }
        }
        Bus.Apply(VehicleProfile.Bus);
        // Overlapping roads leave low edges. Those must not stop the bus or make it hop, wherever a physics step ends: at
        // speed, on the level and downhill, and when it rolls onto a higher edge from a short run.
        foreach(var (top,skew,fall,run) in new[]{(.002f,0f,0f,70f),(.002f,.36f,0f,70f),(.016f,0f,0f,70f),(.016f,.36f,0f,70f),
            (.002f,0f,.085f,70f),(.016f,0f,.085f,70f),(.045f,-.27f,.08f,6.4f)})
        for(int phase=0;phase<4;phase++)
        {
            var ground=new Node3D {Position=at};AddChild(ground);
            foreach(var (height,near,slant) in new[]{(0f,80f,0f),(top,0f,skew)})
            {
                Vector3 Corner(float x,float z)=>new(x,height+z*fall,z);
                Vector3 a=Corner(-6,near-6*slant),b=Corner(6,near+6*slant),c=Corner(-6,-30),d=Corner(6,-30);
                var slab=new StaticBody3D {CollisionLayer=1|BusController.GradeSurface};ground.AddChild(slab);
                slab.AddChild(new CollisionShape3D {Shape=new ConcavePolygonShape3D {Data=new[]{a,c,b,b,c,d}}});
            }
            float start=run+phase*.06f;
            Bus.ResetAt(at+new Vector3(0,start*fall,start),0);
            int contacts=Bus.Collisions,lost=0;float rise=0;Bus.TestThrottle=1;Engine.TimeScale=4;
            for(int i=0;i<900 && Bus.Collisions==contacts && Bus.Position.Z>-10;i++)
            {
                await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
                if(Bus.Position.Z>Mathf.Min(10,start-.2f))continue;
                Engine.TimeScale=1;rise=Mathf.Max(rise,Bus.Position.Y-at.Y-Bus.Position.Z*fall);
                if(!Bus.IsOnFloor())lost++;
            }
            float z=Bus.Position.Z,speed=Bus.Speed;Bus.TestThrottle=0;Engine.TimeScale=1;ground.QueueFree();
            // At rest the origin is 2 cm below the road, so this leaves 2 cm for the lift, and 1 cm more where the tail crosses
            // the higher edge slowly.
            if(z>-10 || lost>0 || run>10 && speed<12 || rise>top+(run>10?0:.01f))
                throw new Exception($"A {top*1000:0} mm road edge stops or lifts the bus: z={z:0.00}, rise={rise:0.000}, {lost} steps off the floor, speed={speed:0.0}, skew={skew}, fall={fall}, phase={phase}");
        }
        GD.Print("ANTILA_ROAD_LIP_OK: every vehicle rides over a low road or ground edge and stops at the same step elsewhere (one expected test contact each above); no hop at edges of 2 and 16 mm at speed, or of 45 mm from a short run");
    }

    // The tilt comes from the road under both ends of the vehicle, also where one end is off the raised roads.
    private async Task CheckRoadPitch()
    {
        var at=new Vector3(0,300,0); // clear of the world
        const uint road=BusController.GradeSurface,flat=BusController.GroundSurface;
        float span=VehicleProfile.Bus.PitchSpan;
        // Each strip runs from z=Near to z=Far. The bus stands at z=0 and faces -Z.
        foreach(var (name,strips,rise) in new (string,(uint Surface,float Near,float Top,float Far,float End)[],float)[]{
            ("foot of a ramp",new[]{(flat,20f,0f,0f,0f),(road,0f,0f,-20f,1.6f)},span*.08f),
            ("head of a ramp that ends in a kerb",new[]{(road,20f,-1.6f,-3f,.24f)},span*.16f),
            ("level road above lower ground",new[]{(road,20f,0f,-3f,0f),(flat,20f,-.8f,-20f,-.8f)},0f),
            ("level road with the nose over a kerb",new[]{(road,20f,0f,-3.5f,0f),(flat,20f,-.3f,-20f,-.3f)},0f)})
        {
            var ground=new Node3D {Position=at};AddChild(ground);
            foreach(var (surface,near,top,far,end) in strips)
            {
                Vector3 a=new(-6,top,near),b=new(6,top,near),c=new(-6,end,far),d=new(6,end,far);
                var strip=new StaticBody3D {CollisionLayer=1|surface};ground.AddChild(strip);
                strip.AddChild(new CollisionShape3D {Shape=new ConcavePolygonShape3D {Data=new[]{a,c,b,b,c,d}}});
            }
            Bus.ResetAt(at,0);Bus.AutomaticTest=true;Bus.TestThrottle=0;
            for(int i=0;i<40;i++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
            float pitch=Bus.Rotation.X,expected=Mathf.Atan2(rise,span*2);
            ground.QueueFree();
            if(!Bus.IsOnFloor() || Mathf.Abs(pitch-expected)>.002f)
                throw new Exception($"Wrong tilt on the {name}: {pitch:0.0000}, expected {expected:0.0000}");
        }
        GD.Print("ANTILA_ROAD_PITCH_OK: the bus takes its tilt from the road under both ends, also where one end is off it");
    }

    private async Task CheckRoutes()
    {
        void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        async Task Frames(int count){for(int i=0;i<count;i++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);}
        void Press(string action)=>_UnhandledInput(new InputEventAction {Action=action,Pressed=true});
        await Frames(1);
        Check(_kerbGrid==null,"kerb index released after stop and pavement placement");
        CheckRouteData();
        int driven=Routes.FindIndex(r=>r.Number==DrivenRoute);
        Check(driven>=0,$"route {DrivenRoute} is missing");
        // Build every route's stops, as driving each one does.
        for(int i=0;i<Routes.Count;i++)
        {
            bool built=Routes[i].Furniture!=null;PreviewRoute(i);
            Check(built || Routes[i].Furniture==null,$"highlighting {Routes[i].Number} must not build its stops");
            BeginRoute(i);var route=Route;
            Check(route.Sites.Count==route.Stops.Count && route.Waiting.Count==route.Stops.Count,$"{route.Number} stops were not built");
            for(int s=0;s<route.Stops.Count;s++)
            {
                var stop=route.Stops[s];var queue=route.Waiting[s].GetChildren().Cast<Node3D>().ToList();
                Check(s==0 || stop.Distance>route.Stops[s-1].Distance+39,$"{route.Number} stops must stay in order after placement: {stop.Name}");
                Check(queue.Count==Math.Min(4,stop.Passengers),$"{route.Number} {stop.Name} waiting passengers: {queue.Count}");
                Check(!ArrowInBay(route.Path.At(stop.Distance,stop.Lane),route.Path.Forward(stop.Distance)),$"{route.Number} {stop.Name}: a lane arrow lies in the fitted bay");
                if(route.Sites[s].Clear)
                    Check(queue.All(p=>LotClear(new(p.Position.X,p.Position.Z),.2f) && _islandDetails.All(d=>d.Position.DistanceTo(p.Position)>=d.Radius)),
                        $"{route.Number} {stop.Name} queue stands in a building or scenery");
            }
            // A shelter added to the scene instead of this node would stay on the street under other routes.
            for(int s=0;s<route.Stops.Count;s++)
            {
                if(route.Sites[s].Pole)continue;
                var site=route.Path.At(route.Stops[s].Distance,route.Stops[s].Lane-4.9f);
                Check(route.Furniture!.GetChildren().OfType<Node3D>().Any(n=>n.Position.DistanceTo(site)<.1f),
                    $"{route.Number} {route.Stops[s].Name} shelter is not under the route's furniture node");
            }
            Check(Routes.All(r=>r.Furniture==null || r.Furniture.Visible==(r==route)),"only the selected route's stops may be out");
            var cramped=route.Stops.Where((_,s)=>!route.Sites[s].Clear).Select(s=>s.Name).ToList();
            GD.Print($"ANTILA_ROUTE_STOPS: {route.Number} {route.Sites.Count(s=>!s.Pole)} shelters, {route.Sites.Count(s=>s.Pole)} poles"+
                (cramped.Count==0?"":$"; kerb-edge queues at {string.Join(", ",cramped)}"));
            // Expanded-map stop labels must stay inside the map, clear of district names and of each other.
            for(int focus=0;focus<route.Stops.Count;focus++)
            {
                var (districts,labels)=Hud.ExpandedMapLabels(route,focus);
                for(int l=0;l<labels.Length;l++)Check(Hud.ExpandedMapArea.Encloses(labels[l]) && !districts.Any(d=>d.Grow(4).Intersects(labels[l])) && !labels.Take(l).Any(o=>o.Intersects(labels[l])),
                    $"{route.Number} map label {l+1} around stop {focus+1} must sit inside the map, clear of district names and other stops: {labels[l]}");
            }
        }
        Check(_walkers.All(w=>new[]{-1,0,1}.All(end=>ClearOfServiceStops(w.Center+w.Direction*w.HalfLength*end,.64f))),"walking paths must keep out of service stop queues");
        BeginRoute(driven);
        async Task OpenAtStop()
        {
            var stop=Route.Stops[StopIndex];
            PlaceOnRoute(stop.Distance,stop.Lane);
            Bus.ToggleDoors();
            AdvanceService(.1f);
            Check(!Bus.DoorsFullyOpen && _boarding.All(e=>e.Person.Figure.Transform==e.Person.Rest),"queue moved through opening doors");
            await Frames(45);
            Check(Bus.DoorsFullyOpen,"doors did not fully open");
        }
        // R restarts the service in place: part way through a trip, paused and from the results.
        string cost="";var origin=Route.Path.At(Route.Start,Route.LaneAt(Route.Start));
        // Sha Tin's buildings stream with the scenery cells; Kowloon and the island use building chunks.
        int Unloaded()=>_visuals.Cells.Concat(_roads.Cells).Count(c=>c.Live==null && BuildingDistanceSquared(c.Bounds,origin)<=(float)c.Range*c.Range)+
            _buildingChunks.Count(c=>c.Instance==null && BuildingDistanceSquared(c.Bounds,origin)<=BuildingLoadRadius*BuildingLoadRadius);
        foreach(var from in new[]{"mid-trip","pause","results"})
        {
            await OpenAtStop();AdvanceService(4);
            if(from=="pause")Press("pause");
            if(from=="results")
            {
                // Nathan Road is far enough that the start has to stream back in.
                Bus.ResetAt(Map.At(22,-7.3f),Map.Heading(22));Bus.ToggleReverse();Press("routes");
                Check(Bus.Reverse,"the results restart must begin in reverse");
                Check(Unloaded()>0,"the results restart must begin with the start's surroundings unloaded");
            }
            Check(Paused==(from=="pause") && Complete==(from=="results"),$"the {from} restart started from the wrong screen: paused {Paused}, results {Complete}");
            Check(StopIndex>0 && OnBoard>0 && !Route.Waiting[0].Visible && Elapsed>0,$"the {from} restart needs a served trip");
            var (city,bus)=(_city,Bus);
            float away=Bus.Position.DistanceTo(origin);
            long memory=System.Environment.WorkingSet;
            var watch=System.Diagnostics.Stopwatch.StartNew();
            Press("restart");
            if(from=="results")cost=$"{away/1000:0.0} km from the start, it took {watch.Elapsed.TotalMilliseconds:0} ms, process memory {(System.Environment.WorkingSet-memory)/1048576.0:+0;-0;0} MiB";
            Check(GetTree().CurrentScene==this && _city==city && Bus==bus,$"the {from} restart rebuilt the scene, world or bus");
            Check(!Menu && !Paused && !Complete && !Abandoned && !MapOpen && !HarbourDrive && Route==Routes[driven] && Bus.IsPhysicsProcessing() && !Bus.DoorInterlock && !Bus.Reverse &&
                Bus.Position.DistanceTo(origin)<.5f,$"the {from} restart must put the bus back at the start, ready to drive");
            Check(Unloaded()==0,$"the {from} restart left {Unloaded()} building, scenery or road cells unloaded around the start");
            Check(StopIndex==0 && Passengers==0 && OnBoard==0 && _riding.Count==0 && _departed.Count==0 && _seats.All(s=>!s.Visible) && StopLog.Count==0 && Elapsed==0 &&
                Route.Waiting.All(w=>w.Visible && _queues[w].All(p=>p.Figure.Visible && p.Figure.Transform==p.Rest)),$"the {from} restart kept trip state");
        }
        GD.Print("ANTILA_RESTART_OK: in place mid-trip, paused and from the results; from Nathan Road, "+cost);
        // Exercise an interruption after the first seat fills, then retry and exchange parties.
        int waiting=Route.Stops[0].Passengers,parties=Math.Min(4,waiting);
        await OpenAtStop();
        AdvanceService(1.78f);
        Check(_reader.Text.Contains("OK") && _boarding[0].Person.Figure.GetBlendShapeValue(14)>.7f,
            "lead rider must reach the reader on the top step");
        AdvanceService(.52f);
        Check(_boarding.Count(e=>e.Seat.Visible)==1 && _boarding.Count(e=>e.Person.Figure.Visible)==parties-1 &&
            _boarding.Any(e=>e.Person.Figure.Transform!=e.Person.Rest) && OnBoard==0 && Passengers==0,"boarding must be staggered before scoring");
        Bus.ToggleDoors();AdvanceService(.1f);
        Check(Boarding==0 && _seats.All(s=>!s.Visible) && _queues[Route.Waiting[0]].All(p=>p.Figure.Visible && p.Figure.Transform==p.Rest),
            "interrupted stop did not restore its queue and seats");
        await OpenAtStop();AdvanceService(3.95f);
        int firstLoad=OnBoard,alighting=_riding.Peek().Person.Count;
        Check(firstLoad==waiting && _riding.Count==parties && _riding.All(e=>e.Seat.Mesh==_fittings["Rider"+e.Person.Outfit]),"first load or outfit mismatch");
        await OpenAtStop();AdvanceService(1.16f);
        Check(_leaving is {Visible:true} && !_riding.Peek().Seat.Visible &&
            Bus.ToLocal(_leaving.GlobalPosition).DistanceTo(new(-1.23f,.10f,-.45f))<.17f,"first party must leave by the middle door");
        Bus.ToggleDoors();AdvanceService(.1f);
        Check(_leaving==null && _riding.Peek().Seat.Visible && OnBoard==firstLoad,"aborted exit changed occupancy");
        await OpenAtStop();AdvanceService(3.95f);
        Check(_departed.Count==1 && OnBoard==Passengers-alighting && _seats.Count(s=>s.Visible)==_riding.Count,"second stop must keep total carried separate from the live load");
        GD.Print("ANTILA_BOARDING_OK: staggered entry, interrupted entry and exit, matching seats and live load");
        BeginRoute(0);ShowScreen(AppScreen.Routes);
        await CheckRouteMenu();
        // Route select, briefing, pause, abandonment and the results screen run through the same input actions as play.
        BeginRoute(0);ShowScreen(AppScreen.Routes);
        Check(OnBoard==0 && _seats.All(s=>!s.Visible) && _departed.Count==0,"route change retained riders");
        Check(Screen==AppScreen.Routes && Menu && !Bus.IsPhysicsProcessing() && Route.Waiting.All(w=>w.Visible),"route select must pause the bus on the chosen route");
        Press("menu_down");Check(Route==Routes[1] && Routes[0].Waiting.All(w=>!w.Visible) && Routes[1].Waiting.All(w=>w.Visible),"menu down must preview the next route");
        Press("menu_up");Press("menu_up");Check(Route==Routes[^1],"menu up from the first route must wrap to the last");
        Press("menu_down");Check(Route==Routes[0],"menu down from the last route must wrap to the first");
        Press("confirm");Check(Screen==AppScreen.Briefing && Route==Routes[0],"enter must open the briefing");
        Press("pause");Check(Screen==AppScreen.Routes,"escape must return from the briefing");
        Press("menu_down");Press("confirm");Press("confirm");
        Check(Screen==AppScreen.Driving && !Paused && Route==Routes[1] && Bus.IsPhysicsProcessing() && StopIndex==0 && StopLog.Count==0,"enter on the briefing must start the route");
        Check(Bus.Position.DistanceTo(Route.Path.At(Route.Start,Route.LaneAt(Route.Start)))<.5f,"a route must start at its first lane position");
        // Pause: Esc and the HUD's button open it; its tiles and keys resume, configure, end or leave.
        var pause=Ui<PauseScreen>();
        Press("pause");Check(PauseShown && pause.Visible && !Menu && !Bus.IsPhysicsProcessing(),"Esc must pause the drive");
        PushKey(Key.O,ctrl:true);PushKey(Key.Q,ctrl:true);Check(PauseShown && !HarbourDrive,"a chord must not act as a pause key");
        PushKey(Key.O);Check(Screen==AppScreen.Config && !pause.Visible && !Bus.IsPhysicsProcessing(),"O on the pause must open config, not a drive");
        PushKey(Key.Escape);Check(PauseShown && pause.Visible && !Bus.IsPhysicsProcessing() && Route==Routes[1],"Esc in config must return to the pause");
        PushClick(pause.GetNode<Button>("Config"));Check(Screen==AppScreen.Config,"the config tile must open config");
        PushKey(Key.Escape);PushClick(pause.GetNode<Button>("Resume"));
        Check(!Paused && !pause.Visible && Bus.IsPhysicsProcessing(),"Resume must continue the drive");
        PushClick(Hud.PauseButton.GetCenter());Check(PauseShown && !Bus.IsPhysicsProcessing(),"the pause button must pause");
        PushKey(Key.Escape);Check(!Paused && Bus.IsPhysicsProcessing(),"Esc must resume");
        SetCab(!StartInCab);Press("restart");Check(CabView!=StartInCab,"a restart must keep the view in use");SetCab(StartInCab);
        var first=Route.Stops[0];
        PlaceOnRoute(first.Distance+35);
        AdvanceService(.1f);
        Check(StopIndex==1 && StopsMissed==1 && StopLog[0].Name==first.Name,"a stop left 30 m behind must count as missed");
        Press("sha_tin_loop");
        Check(ActiveFreeDriveGuide?.Shortcut=="F9" && StopLog.Count==0 && StopIndex==0 && Elapsed==0 && TripDistance==0,
            "F9 from a stopped service must start a new trip without service progress");
        GD.Print("ANTILA_DISTRICT_TRIP_RESET_OK: F9 cleared service progress after a missed stop");
        BeginRoute(driven);
        StopIndex=Route.Stops.Count-1;var terminus=Route.Stops[^1];
        PlaceOnRoute(Mathf.Min(terminus.Distance+20,Route.Path.Length));
        AdvanceService(.1f);Check(StopIndex==Route.Stops.Count-1 && !Complete,"the terminus is never skipped");
        Press("routes");
        Check(Complete && Abandoned && !Bus.IsPhysicsProcessing() && !AudioClip("music").Playing,"tab must end the route and show its results");
        bool view=CabView;
        Press("camera");Check(CabView==view,"the camera key must do nothing behind the results");
        PushKey(Key.Q,ctrl:true);Check(Screen==AppScreen.Results,"a chord must not act as a results key");
        Press("confirm");Check(Screen==AppScreen.Routes && Route==Routes[driven],"enter on the results must return to route select");
        BeginRoute(driven);Press("pause");
        Check(pause.GetNode<Label>("End/Caption").Text=="End route","the pause must offer to end the route");
        PushClick(pause.GetNode<Button>("End"));
        Check(Complete && Abandoned && !pause.Visible && !Bus.IsPhysicsProcessing(),"the end route tile must show the results");
        Check(TripLog.Bus.Count==0,"a trip ended early must leave no record");
        PushKey(Key.Q);Check(Screen==AppScreen.Main && !Bus.IsPhysicsProcessing(),"Q on the results must return to the main page");
        BeginRoute(driven);Press("pause");PushKey(Key.Q);
        Check(Screen==AppScreen.Main && !Paused && !Abandoned && !Bus.IsPhysicsProcessing() && Route==Routes[driven],"Q on the pause must return to the main page");
        // A free drive shows no service on the blinds or the map, whether started from the free drive screen or mid-route.
        bool NoService()=>HarbourDrive && _frontBlind!.Text=="NOT IN SERVICE" && _rearBlind!.Text=="" && !Hud.MapShowsService;
        bool Restored()=>_frontBlind!.Text==$"{Route.Number}  {Route.Destination.ToUpper()}" && _rearBlind!.Text==Route.Number && Hud.MapShowsService;
        foreach(var (key,drive) in new[]{(Key.T,0),(Key.P,12),(Key.Y,13)})
        {
            PreviewRoute(driven);ShowScreen(AppScreen.FreeDrive);_UnhandledInput(new InputEventKey {Keycode=key,Pressed=true});
            Check(!Menu && NoService(),$"{key} on the free drive screen must start a free drive without a service on the blinds or map");
            Check(Bus.Position.DistanceTo(_harbourRoutes[drive].Points[0])<3,$"{key} menu free drive must use itinerary {drive}");
            Press("routes");Check(Screen==AppScreen.FreeDrive && Route==Routes[driven] && Restored(),$"tab from a free drive must restore the service: {_frontBlind!.Text}");
        }
        if(HasDiamondHillDrive)
        {
            // Dvorak translates the physical G position to logical I.
            using var physicalG=new InputEventKey {Keycode=Key.I,PhysicalKeycode=Key.G,Pressed=true};
            var start=_harbourRoutes[DiamondHillDriveIndex].Points[0];
            ShowScreen(AppScreen.FreeDrive);_UnhandledInput(physicalG);
            Check(!Menu && NoService() && Bus.Position.DistanceTo(start)<3,"Physical G with logical I must start Diamond Hill from the free drive screen");
            Press("routes");Check(Screen==AppScreen.FreeDrive && Route==Routes[driven] && Hud.MapShowsService,"Tab from Diamond Hill must restore the selected service");
            BeginRoute(driven);_UnhandledInput(physicalG);
            Check(NoService() && Bus.Position.DistanceTo(start)<3,"Physical G with logical I must start Diamond Hill while stopped");
            GD.Print("ANTILA_FREE_DRIVE_KEY_MAPPING_OK: physical G with logical I starts Diamond Hill from the free drive screen and stopped driving");
        }
        var pick=Vehicle;Vehicle=VehicleProfile.Taxi;
        BeginRoute(driven);Press("kowloon");Check(NoService() && Bus.Profile==VehicleProfile.Taxi,"the in-game K shortcut must clear the service from the blinds and map and use the picked vehicle");
        Press("restart");Vehicle=pick;Check(Bus.Profile==VehicleProfile.Bus,"R from a guided drive in a taxi must bring back the bus");
        Check(!Menu && Route==Routes[driven] && !Complete && StopLog.Count==0 && Restored(),"R from a guided drive must start the selected service fresh");
        await CheckRoadLip();
        await CheckRoadPitch();
        BeginRoute(driven);
        // Drive through every stop with the player's steering, brakes and door interlock.
        string only=RouteArgument()??DrivenRoute;
        var drives=Routes.Where(r=>only=="all" || r.Number==only).ToList();
        Check(drives.Count>0,$"--route={only} names no route");
        Engine.TimeScale=4;
        foreach(var route in drives)
        {
            await DriveRoute(route);
            Check(OnBoard==_riding.Sum(r=>r.Person.Count) && _riding.Count==_seats.Count(s=>s.Visible) &&
                _departed.Count==route.Stops.Count-1 && _riding.All(e=>e.Seat.Mesh==_fittings["Rider"+e.Person.Outfit]),
                $"{route.Number} seat allocation does not match the final load");
            Check(Complete && !Abandoned && StopsServed==route.Stops.Count && StopsMissed==0 && Passengers==route.TotalPassengers,
                $"{route.Number} service incomplete: stop {StopIndex+1}/{route.Stops.Count}, served {StopsServed}, at {Bus.Position}");
            Check(TripLog.Bus.Count(t=>t.Route==route.Number)==1 && TripLog.Bus[^1] is {MissedStops:0,Seconds:>0} trip && trip.Passengers==Passengers &&
                Mathf.Abs(trip.Metres-TripDistance)<1,$"{route.Number} must leave one record of the finished drive: {TripLog.Bus.LastOrDefault()}");
            Check(TripContacts==0 && TripRedLights==0,$"{route.Number} contacts {TripContacts}, red lights {TripRedLights}");
            Check(TripDistance>(route.Stops[^1].Distance-route.Start)*.95f,$"{route.Number} must be physically driven: {TripDistance:0} m");
            Check(StopLog.All(s=>s.Offset<3),$"{route.Number} bay accuracy: "+string.Join(", ",StopLog.Select(s=>$"{s.Offset:0.0}")));
            GD.Print($"ANTILA_ROUTE_DRIVE_OK: {route.Number} {TripDistance:0} m in {Elapsed:0} s; {StopsServed} stops, {Passengers} passengers, bay offsets {string.Join("/",StopLog.Select(s=>$"{s.Offset:0.0}"))}; no contacts or red lights");
        }
        Bus.TestThrottle=Bus.TestBrake=Bus.TestSteer=0;Bus.AutomaticTest=false;Engine.TimeScale=1;
        Press("restart");Check(!Complete && StopIndex==0 && StopLog.Count==0 && Passengers==0 && OnBoard==0 && _departed.Count==0,"R after a completed service must start it fresh");
        BeginRoute(0);
        GD.Print($"ANTILA_ROUTE_CHECKS_OK: route select, briefing, pause, missed stop, abandoned trip, results; drove {string.Join(", ",drives.Select(r=>r.Number))} terminus to terminus");
    }

    // Test driver: the autopilot on the real bus, signals obeyed, doors at every bay.
    private async Task DriveRoute(ServiceRoute route)
    {
        void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        BeginRoute(Routes.IndexOf(route));Bus.AutomaticTest=true;
        var path=route.Path;
        // A trip can finish with a rear wheel cutting over a kerb or off a deck.
        // Check the tyre centre and the inner edge of its tread, as on the district drives.
        var wheels=Bus.Model.FindChildren("Wheel_*","Node3D",true,false).Cast<Node3D>()
            .Select(w=>Bus.ToLocal(w.GlobalPosition)).Select(p=>new Vector3(p.X,0,p.Z)).ToArray();
        Check(wheels.Length==6,"The service bus must have six wheel positions");
        using var ray=new PhysicsRayQueryParameters3D {CollisionMask=BusController.GradeSurface|BusController.GroundSurface};
        var space=GetWorld3D().DirectSpaceState;
        bool Supported(Vector3 at)
        {
            ray.From=at+Vector3.Up*.16f;ray.To=at-Vector3.Up*.16f;
            using var hit=space.IntersectRay(ray);
            return hit.Count>0;
        }
        int samples=0;
        bool closingUnderThrottle=false;
        int ticks=(int)((path.Length/3+route.Stops.Count*30)/(4f/60));
        for(int tick=0;tick<ticks && !Complete;tick++)
        {
            if(Bus.DoorInterlock && !Bus.DoorsOpen)
            {
                closingUnderThrottle|=Bus.TestThrottle>0;
                Check(Bus.Speed==0,$"{route.Number} moved before the door panels seated");
            }
            var (along,lateral,_)=TrackRoute();
            Check(Mathf.Abs(lateral-route.LaneAt(along))<3.5f,$"{route.Number} left its lane at {along:0} m ({path.StreetAt(along)}): lateral {lateral:0.0}, lane {route.LaneAt(along):0.0}, {Bus.Position}");
            Check(TripContacts==0,$"{route.Number} contact at {along:0} m ({path.StreetAt(along)}): {Bus.Position}");
            if(route.Number=="296M" && along is >=4940 and <=5055)
                Check(PostedRoadLimit(Bus.GlobalPosition,-Bus.GlobalBasis.Z)==70,$"296M lost the 70 km/h limit at the Po Hong Road fork at {along:0} m");
            var pose=Bus.GlobalTransform;
            foreach(var wheel in wheels)
            {
                var at=pose*wheel;
                if(!Supported(at) && !Supported(pose*(wheel-new Vector3(Mathf.Sign(wheel.X)*.1f,0,.01f))))
                    throw new Exception($"{route.Number} unsupported wheel at {along:0} m ({path.StreetAt(along)}): {at}");
                samples++;
            }
            (Bus.TestThrottle,Bus.TestBrake,Bus.TestSteer)=Autopilot(route,along,Bus.Position,Bus.Rotation.Y,Bus.Speed,route.Stops[StopIndex].Distance,TestSignalBrake());
            if(IsAtStop() && Bus.Kmh<.5f){if(!Bus.DoorsOpen)Bus.ToggleDoors();}
            else if(Bus.DoorsOpen)Bus.ToggleDoors();
            int logged=StopLog.Count;AdvanceService((float)GetPhysicsProcessDeltaTime());
            // ARRIVED is when the doors first opened in the bay, so it must lead the end of the 4 s boarding.
            if(StopLog.Count>logged)Check(Elapsed-StopLog[^1].Time>3.5f,$"{route.Number} {StopLog[^1].Name} arrival logged at {StopLog[^1].Time:0.0} s, boarding done at {Elapsed:0.0} s");
            if(tick%2000==0)GD.Print($"ANTILA_ROUTE_PROGRESS: {route.Number} {along:0}/{path.Length:0} m, stop {StopIndex+1}/{route.Stops.Count}, {Bus.Kmh:0} km/h");
            await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
        }
        Check(closingUnderThrottle,$"{route.Number} did not exercise the door interlock on departure");
        GD.Print($"ANTILA_SERVICE_SUPPORT_OK: {route.Number} {samples} wheel checks");
        Bus.TestThrottle=Bus.TestBrake=Bus.TestSteer=0;Bus.AutomaticTest=false;
    }

    // Rendered evidence of the playable loop: menu, briefing, staged bays and maps, then results after a driven route.
    private async void CaptureRoutes()
    {
        try
        {
            SelfTest=true; // DriveRoute owns service progression; keep _Process from boarding a second time each frame.
            string folder=ProjectSettings.GlobalizePath("res://evidence/routes");DirAccess.MakeDirRecursiveAbsolute(folder);
            async Task Save(string name)
            {
                for(int i=0;i<4;i++)
                {
                    await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);RenderingServer.ForceDraw(false);
                }
                using var image=GetViewport().GetTexture().GetImage();
                if(image.SavePng($"{folder}/{name}.png")!=Error.Ok)throw new Exception($"capture {name} failed");
                GD.Print($"ANTILA_ROUTE_CAPTURE: {name}.png");
            }
            int Index(string number)=>Routes.FindIndex(r=>r.Number==number);
            // Stops the bus short of a stop of a route, ready to be photographed.
            void Staged(string number,int stop,float before,bool cab)
            {
                BeginRoute(Index(number));StopIndex=stop;
                PlaceOnRoute(Route.Stops[stop].Distance-before);
                SetCab(cab);NoticeTime=0;Bus.SetPaused(true);UpdateCamera(1,true);
            }
            ShowScreen(AppScreen.Routes);PreviewRoute(Index(DrivenRoute));
            await ToSignal(GetTree().CreateTimer(3),SceneTreeTimer.SignalName.Timeout);
            await Save("route-select");
            OpenBriefing();await Save("briefing");ShowScreen(AppScreen.Routes);
            Staged("1",2,28,false);await Save("1-nathan-road");
            Staged("211",3,30,false);await Save("211-wong-tai-sin");
            Staged("281",3,40,true);await Save("281-cab");
            Staged("22D",4,30,false);await Save("22d-kai-tak");
            Staged("296M",8,30,false);await Save("296m-stop");
            MapOpen=true;Hud.QueueRedraw();await Save("296m-map");MapOpen=false;
            ShowScreen(AppScreen.Routes);StartFreeDrive(0);MapOpen=true;Hud.QueueRedraw();await Save("free-drive-map");MapOpen=false;
            // The drive itself needs no frames drawn; software renderers would otherwise take most of an hour.
            RenderingServer.RenderLoopEnabled=false;Engine.TimeScale=4;
            await DriveRoute(Routes[Index(DrivenRoute)]);
            RenderingServer.RenderLoopEnabled=true;Engine.TimeScale=1;
            if(!Complete || StopsServed!=Route.Stops.Count)throw new Exception("The results capture needs a completed trip");
            await Save("results-"+DrivenRoute);
            QuitGame();
        }
        catch(Exception error){GD.PushError("ANTILA_ROUTE_CAPTURE_FAILED: "+error);QuitGame(1);}
    }
}
