using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public enum AppScreen { Main, Lobby, Routes, Briefing, FreeDrive, Taxi, Config, Stats, Driving, Results }

// Which screen is up and how to move between them. Pause and the maps lie over the Driving screen.
public partial class Main
{
    private readonly List<UiScreen> _screens=new();
    // Direct launches and checks start out driving; a fresh launch opens the main page.
    private AppScreen _screen=AppScreen.Driving,_configReturn;
    private bool _paused,_mapOpen;
    internal int ResultStop; // the stop whose line the results show

    public AppScreen Screen {get=>_screen; private set{_screen=value;SyncScreens();}}
    public bool Paused {get=>_paused; set{_paused=value;SyncScreens();}}
    public bool MapOpen {get=>_mapOpen; set{_mapOpen=value;SyncScreens();}}
    // Menu screens cover the world. Config opened from pause is still in the drive.
    public bool Menu=>Screen is not (AppScreen.Driving or AppScreen.Results) && !Paused;
    // The trip is over and its results are up.
    public bool Complete {get=>Screen==AppScreen.Results; set{if(value)Screen=AppScreen.Results;else if(Complete)Screen=AppScreen.Driving;}}
    public bool PauseShown=>Screen==AppScreen.Driving && Paused && !MapOpen;
    internal bool StartInCab {get=>Settings.Cab; set{Settings.Cab=value;Settings.Save();Hud.QueueRedraw();}}

    internal T Ui<T>() where T:UiScreen=>_screens.OfType<T>().Single();

    private void CreateScreens(CanvasLayer layer)
    {
        foreach(var screen in new UiScreen[]{new MainScreen(),new LobbyScreen(),new ConfigScreen(),new StatsScreen(),new PauseScreen(),new ResultsScreen()})
        {
            screen.Game=this;_screens.Add(screen);layer.AddChild(screen);
        }
    }

    private void SyncScreens()
    {
        foreach(var screen in _screens)screen.Sync();
        if(Hud!=null)Hud.QueueRedraw();
    }

    // Leaves any drive for a menu screen, with the selected service previewed behind it.
    public void ShowScreen(AppScreen screen)
    {
        Hud.LeaveSearch();
        ClearShift();
        Paused=false;MapOpen=false;HarbourDrive=false;Abandoned=false;NoticeTime=0;
        Screen=screen;
        if(Bus!=null)SetCab(false);
        PreviewRoute(RouteIndex);
    }

    public void OpenConfig(){_configReturn=Screen;Screen=AppScreen.Config;}

    // From the main page it opens on the most driven route, from the results on the one just
    // driven or on the taxi tab.
    public void OpenStats(ServiceRoute? route=null,bool taxi=false)
    {
        Ui<StatsScreen>().Choose(route,taxi);
        ShowScreen(AppScreen.Stats);
    }
    internal void OpenResultStats()=>OpenStats(Shift==null?Route:null,Shift!=null);

    // One level up, for Esc and the back buttons. Esc on the route list clears a search before it gets here.
    public void Back()
    {
        switch(Screen)
        {
            case AppScreen.Lobby or AppScreen.Stats:ShowScreen(AppScreen.Main);break;
            case AppScreen.Routes:ShowScreen(AppScreen.Lobby);break;
            case AppScreen.Briefing:StopPage=0;Screen=AppScreen.Routes;break;
            case AppScreen.FreeDrive or AppScreen.Taxi:ShowScreen(AppScreen.Lobby);break;
            case AppScreen.Config:Screen=_configReturn;break;
            case AppScreen.Results:LeaveResults();break;
        }
    }

    // From the results back to where the next drive is picked.
    internal void LeaveResults()=>ShowScreen(Shift!=null?AppScreen.Taxi:AppScreen.Routes);

    public void TogglePause(){Paused=!Paused;Bus.SetPaused(Paused || Complete);}

    // A free drive goes back to its start and a service or shift starts again, keeping the view in use.
    // From a guided drive this starts the selected service.
    public void Restart()
    {
        if(Shift!=null){BeginShift();return;}
        if(Roaming){BeginRoaming();return;}
        bool cab=HarbourDrive?StartInCab:CabView;
        BeginRoute(RouteIndex);SetCab(cab);
    }

    // A free or guided drive returns to the free drive screen; a service or shift ends early with its results.
    public void EndDrive()
    {
        if(HarbourDrive && Shift==null)ShowScreen(AppScreen.FreeDrive);
        else FinishRoute(true);
    }

    // The key pressed on its own; a chord such as Ctrl+Q is none.
    private static Key KeyOf(InputEvent e)=>e is InputEventKey {Pressed:true,Echo:false,ShiftPressed:false,CtrlPressed:false,AltPressed:false,MetaPressed:false} key?
        key.PhysicalKeycode==Key.None?key.Keycode:key.PhysicalKeycode:Key.None;

    // Keys and clicks on every screen before the drive. Buttons made of controls take their own.
    private void MenuInput(InputEvent e)
    {
        // The search box owns the keyboard while it has focus.
        if(e is InputEventKey or InputEventAction && Hud.Searching)return;
        if(e.IsActionPressed("mute")){AudioServer.SetBusMute(0,!AudioServer.IsBusMute(0));return;}
        if(e is InputEventKey {Pressed:true,Keycode:Key.F12}){Capture();return;}
        Vector2? at=e is InputEventMouseButton {Pressed:true,ButtonIndex:MouseButton.Left} click?Hud.Virtual(click.Position):null;
        if(Screen is AppScreen.Routes or AppScreen.Briefing or AppScreen.FreeDrive or AppScreen.Taxi && at is {} point && UiKit.BackButton.HasPoint(point))Back();
        else if(Screen==AppScreen.Routes)RoutesInput(e,at);
        else if(Screen==AppScreen.Briefing)BriefingInput(e,at);
        else if(Screen==AppScreen.FreeDrive)FreeDriveInput(e,at);
        else if(Screen==AppScreen.Taxi)TaxiInput(e,at);
        else if(e.IsActionPressed("pause"))Back();
        else if(Screen==AppScreen.Stats)Ui<StatsScreen>().Keys(e);
    }

    // Left and right pick a stop; the dots and tiles take the mouse themselves.
    private bool ResultsInput(InputEvent e)
    {
        int turn=Arrow(e);
        if(turn==0)return false;
        var results=Ui<ResultsScreen>();
        results.Pick(Math.Clamp(ResultStop+turn,0,results.Count-1));
        return true;
    }
}
