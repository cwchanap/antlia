using Godot;
using System;
using System.Linq;

// --ui-capture: one rendered PNG of every screen and HUD state in evidence/ui/, then quit. The menu
// screens are saved before the world is built, so they come out even without the binary assets. The
// drive states are staged (position, doors, speed and trip figures are set directly), not driven.
public partial class Main
{
    // A made-up history for the stats board. The staged results beat its best time later on.
    private void StageTrips(int driven)
    {
        string route=Routes[driven].Number;float par=Routes[driven].Stops.Count*55+58;
        foreach(var (over,missed,speeding,contacts,red) in new[]{(171,0,3,2,1),(140,1,2,1,0),(152,0,1,1,1),(96,0,2,0,0),(118,0,0,1,0),
            (61,0,1,0,0),(74,0,0,0,1),(33,1,0,0,0),(28,0,1,0,0),(12,0,0,0,0),(0,0,0,0,0)})
            TripLog.Add(SampleTrip(route,par+over,missed,speeding,speeding*6,contacts,red));
        for(int i=0;i<Routes.Count-1;i++)
            for(int n=0;n<(i==driven?0:7-i);n++)TripLog.Add(SampleTrip(Routes[i].Number,700+n*31,speeding:n%2,peak:5));
        for(int i=0;i<FreeDrivePlaces.Count-5;i++)
            for(int n=0;n<=(FreeDrivePlaces.Count-i)/4;n++)TripLog.Add(SampleFare((i+n+1)%FreeDrivePlaces.Count,i,62+i*4,n%3/2,n%4/3));
    }

    private async void CaptureUi()
    {
        try
        {
            if(DisplayServer.GetName()=="headless")throw new Exception("UI capture needs the native renderer");
            SelfTest=true; // keeps _Process from boarding anyone while a state is staged
            string folder=ProjectSettings.GlobalizePath("res://evidence/ui");DirAccess.MakeDirRecursiveAbsolute(folder);
            GetWindow().Size=new(1440,900); // one image pixel per HUD unit
            async System.Threading.Tasks.Task Save(string name)
            {
                for(int i=0;i<4;i++)
                {
                    await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                    Hud.QueueRedraw();RenderingServer.ForceDraw(false);
                }
                using var image=GetViewport().GetTexture().GetImage();
                if(image.SavePng($"{folder}/{name}.png")!=Error.Ok)throw new Exception($"capture {name} failed");
                GD.Print($"ANTILA_UI_CAPTURE: {name}.png");
            }
            // The loading line otherwise only shows while the world builds.
            async System.Threading.Tasks.Task Loading(string name,string title,int percent,string stage)
            {
                IsLoading=true;LoadingTitle=title;LoadingStep=(percent,stage);SyncScreens();
                await Save(name);
                IsLoading=false;SyncScreens();
            }
            int driven=Routes.FindIndex(r=>r.Number==DrivenRoute);
            ShowScreen(AppScreen.Main);await Save("main");
            ShowScreen(AppScreen.Lobby);await Save("lobby");
            ShowScreen(AppScreen.Routes);PreviewRoute(driven);ApplyFilter();await Save("routes");
            OpenBriefing();await Save("briefing");
            await Loading("loading",Route.Destination,60,"Painting road markings");
            ShowScreen(AppScreen.FreeDrive);await Save("free-drive");
            Vehicle=VehicleProfile.Taxi;
            await Loading("loading-free-drive",FreeDrivePlaces[FreeDrivePlace],35,"Placing street lights and scenery");
            Vehicle=VehicleProfile.Bus;
            ShowScreen(AppScreen.Main);OpenConfig();await Save("config");
            ShowScreen(AppScreen.Taxi);await Save("taxi");
            StageTrips(driven);
            ShowScreen(AppScreen.Main);OpenStats();await Save("stats-bus");
            ShowScreen(AppScreen.Main);OpenStats(Routes[^1]);await Save("stats-undriven");
            ShowScreen(AppScreen.Main);OpenStats(taxi:true);await Save("stats-taxi");

            foreach(var _ in BuildWorld()){}
            ReleaseStartupBuffers();
            await CaptureTaxi(Save);
            var route=Routes[driven];
            // Puts the bus short of or past a stop of the route and holds it there.
            void Staged(int stop,float past,float? lane=null)
            {
                BeginRoute(driven);StopIndex=stop;
                PlaceOnRoute(route.Stops[stop].Distance+past,lane);
                SetCab(false);NoticeTime=0;Bus.SetPaused(true);UpdateCamera(1,true);
            }
            async System.Threading.Tasks.Task Doors()
            {
                Bus.SetPaused(false);Bus.ToggleDoors();
                for(int tick=0;tick<60;tick++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
                NoticeTime=0;Bus.SetPaused(true);
            }
            // Speed and the overspeed warning normally build up over a second of driving.
            void Speeding()
            {
                if(Hud.SpeedLimitBadge is not int limit)throw new Exception("The over-limit capture needs a posted limit");
                Bus.StageSpeed(limit+9);_overspeed=new OverspeedState(2,9,limit);
            }

            Staged(3,-60);await Save("drive-route");
            SetCab(true);await Save("drive-route-cab");
            Staged(3,-60);Speeding();await Save("prompt-over-limit");
            Staged(3,0,route.Stops[3].Lane);await Save("prompt-open-doors");
            Bus.StageSpeed(5);await Save("prompt-stop-here");Bus.StageSpeed(0);
            await Doors();Boarding=2.4f;await Save("prompt-boarding");
            Boarding=0;
            Staged(3,-60);await Doors();await Save("prompt-close-doors");
            Staged(3,24);await Save("prompt-reverse");
            Bus.StageSpeed(5);await Save("prompt-stop-passed");
            Staged(3,-60,40);await Save("prompt-off-route");
            Staged(3,-60);ShowNotice($"Missed {route.Stops[2].Name}","x");await Save("prompt-notice");

            // The local map, the route guide behind Enter and the overview behind Shift+M.
            using var confirm=new InputEventAction {Action="confirm",Pressed=true};
            MapOpen=true;await Save("map");
            Hud.HandleMapInput(confirm);await Save("map-guide");
            _showMapOverview=true;Hud.Overview(true);await Save("map-overview");
            CloseMap();

            // Pause over a service, then its config.
            Staged(3,-60);TogglePause();await Save("pause");
            OpenConfig();await Save("pause-config");Back();TogglePause();

            // A finished trip with one missed stop and one of each fault, so every tile has a value.
            Staged(route.Stops.Count-1,0);
            StopLog.Clear();
            for(int i=0;i<route.Stops.Count;i++)
                StopLog.Add((route.Stops[i].Name,40+i*55,i==4?0:.4f+i%3*.3f,i==4?0:route.Stops[i].Passengers,i==4));
            Elapsed=route.Stops.Count*55+40;Passengers=route.TotalPassengers-route.Stops[4].Passengers;
            _tripDistance=Bus.DistanceDriven-route.Length;_tripContacts=Bus.Collisions-1;
            _tripRedLights=RedLightCrossings-1;_tripSpeedingEvents=_speedingEvents-1;_tripSpeedingPeak=8;
            FinishRoute(false);Ui<ResultsScreen>().Pick(4);await Save("results");
            // The same trip with every stop served beats the best of the staged history.
            Staged(route.Stops.Count-1,0);StopLog.Clear();
            for(int i=0;i<route.Stops.Count;i++)StopLog.Add((route.Stops[i].Name,40+i*55,.4f+i%3*.3f,route.Stops[i].Passengers,false));
            Elapsed=route.Stops.Count*55+40;Passengers=route.TotalPassengers;_tripDistance=Bus.DistanceDriven-route.Length;
            FinishRoute(false);await Save("results-new-best");

            ShowScreen(AppScreen.Main);await Save("main-after-drive");

            // Free drive: the plain HUD, the lane warning, a mapped limit and a guided drive.
            ShowScreen(AppScreen.FreeDrive);FreeDrivePlace=0;Vehicle=VehicleProfile.Taxi;await Save("free-drive-after-drive");
            void Roamed(Vector3? position=null,float heading=0)
            {
                BeginRoaming();
                if(position is {} at)Bus.ResetAt(at,heading);
                NoticeTime=0;Bus.SetPaused(true);UpdateCamera(1,true);
            }
            Roamed();await Save("free-drive-driving");
            ShowNotice(FreeDrivePlaces[0],"map-pin");await Save("free-drive-arrival");
            Roamed(Map.At(700,4),Map.Heading(700));await Save("prompt-keep-left");
            Roamed(new Vector3(5474,0,-3999));await Save("prompt-map-limit");
            // Canton Road and most streets around it run one way: arrows on the road and on both maps.
            Roamed(new Vector3(-308.5f,0,-92.8f),-2.909f);await Save("drive-one-way");
            MapOpen=true;await Save("map-one-way");CloseMap();
            if(HasHarbourDrive(0))
            {
                StartFreeDrive(0);NoticeTime=0;Bus.SetPaused(true);UpdateCamera(1,true);await Save("guided-drive");
            }
            if(HasKwunTongDrive)
            {
                StartFreeDrive(KwunTongDriveIndex);NoticeTime=0;Bus.SetPaused(true);UpdateCamera(1,true);
                MapOpen=true;Hud.HandleMapInput(confirm);await Save("guided-drive-map");CloseMap();
            }
            QuitGame();
        }
        catch(Exception error){GD.PushError("ANTILA_UI_CAPTURE_FAILED: "+error);QuitGame(1);}
    }

    // A taxi shift: on the way to the first passenger, the pick up, the ride, the drop off and the results.
    private async System.Threading.Tasks.Task CaptureTaxi(Func<string,System.Threading.Tasks.Task> save)
    {
        ShowScreen(AppScreen.Taxi);ShiftStart=0;BeginShift();
        void Put(Vector3 position,float heading){Bus.ResetAt(position,heading);NoticeTime=0;Bus.SetPaused(true);UpdateCamera(1,true);}
        void PutAtFare(){var pose=_roamPoses[Shift!.Target];Put(pose.Position,pose.Heading);}
        async System.Threading.Tasks.Task Walked(){while(Shift!.Phase is TaxiPhase.Boarding or TaxiPhase.Alighting && !Complete)
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);}

        Put(Map.At(260,-7.3f),Map.Heading(260));await save("taxi-on-the-way");
        PutAtFare();await save("taxi-pick-up");
        Engine.TimeScale=.05;UseTaxiDoor();await save("taxi-boarding");Engine.TimeScale=1;await Walked();
        Bus.DistanceDriven+=2600;Put(Map.At(180,-7.3f),Map.Heading(180));Bus.StageSpeed(42);await save("taxi-aboard");
        Bus.StageSpeed(0);_speedingEvents++;_tripSpeedingPeak=8;PutAtFare();await save("taxi-drop-off");
        UseTaxiDoor();await Walked();
        for(int i=1;i<ShiftFares;i++)
        {
            PutAtFare();UseTaxiDoor();await Walked();
            Bus.DistanceDriven+=1500+i*900;Elapsed+=150+i*40;
            if(i==2){MapOpen=true;await save("taxi-map");CloseMap();TogglePause();await save("taxi-pause");TogglePause();}
            PutAtFare();UseTaxiDoor();await Walked();
        }
        Ui<ResultsScreen>().Pick(0);await save("taxi-results");
        ShowScreen(AppScreen.Main);
    }
}
