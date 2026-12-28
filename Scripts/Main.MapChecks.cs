using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;

public partial class Main
{
    private async Task CheckMapBufferBudget()
    {
        if(DisplayServer.GetName()=="headless")throw new Exception("Map buffer budget requires the native renderer");
        await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);RenderingServer.ForceDraw(false);
        ulong buffers=RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.BufferMemUsed);
        if(buffers==0)throw new Exception("Native rendering-buffer telemetry was unavailable");
        if(buffers>512L*1024*1024)throw new Exception($"Map drawing exceeded the initial render-buffer budget: {buffers/1048576.0:0.0} MiB > 512 MiB");
        GD.Print($"ANTILA_MAP_BUFFER_BUDGET_OK: initial render buffers {buffers/1048576.0:0.0} MiB <= 512 MiB");
        void Press(Key key,bool shift=false)
        {
            using var input=new InputEventKey {Keycode=key,PhysicalKeycode=key,ShiftPressed=shift,Pressed=true};
            _UnhandledInput(input);
        }
        int Views()=>Hud.GetChildren().OfType<SubViewport>().Count();
        if(Views()!=1)throw new Exception("The corner GPS prepared an unused overview");
        Press(Key.M);
        if(!MapOpen || MapOverview || Views()!=1)throw new Exception("The local map prepared an unused overview");
        Press(Key.M,true);
        if(!MapOverview || Views()!=2)throw new Exception("Shift+M did not prepare just the regional overview");
        Press(Key.M);ShowScreen(AppScreen.FreeDrive);Press(Key.T);Press(Key.M);Press(Key.Enter);
        if(!Hud.GuideOpen || ActiveFreeDriveGuide==null || Views()!=4)
            throw new Exception("The itinerary needs a route map and a regional inset");
        await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        RenderingServer.ForceDraw(false);
        string[] MapHashes()=>Hud.GetChildren().OfType<SubViewport>().Select(view=>{
            using var image=view.GetTexture().GetImage();var data=image.GetData();
            if(!data.Any(b=>b!=0))throw new Exception("Native map canvas did not render");
            return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data));
        }).ToArray();
        var hashes=MapHashes();var window=GetWindow();var original=window.Size;
        try
        {
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            if(Hud.GetChildren().OfType<SubViewport>().Any(view=>view.GetChildCount()!=0) || !hashes.SequenceEqual(MapHashes()))
                throw new Exception("Cached maps must retain their textures and release their drawing commands");
            // Both changes happen before the next draw. Reusing the pending
            // canvas must draw the most recent route and keep all other views.
            LoadLine(Routes[1]);LoadLine(Routes[2]);
            Hud.ShowRouteMap(Routes[2]);Hud.ShowRouteMap(Routes[1]);
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            RenderingServer.ForceDraw(false);
            var changed=MapHashes();
            if(changed[0]==hashes[0] || !changed.Skip(1).SequenceEqual(hashes.Skip(1)))
                throw new Exception("Changing the route preview should refresh only its own texture");
            Hud.ShowRouteMap(Routes[2]);Hud.ShowRouteMap(Route);
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            RenderingServer.ForceDraw(false);
            if(!hashes.SequenceEqual(MapHashes()))
                throw new Exception("Rapid preview changes left a stale route map");
            GD.Print("ANTILA_OVERVIEW_CACHE_OK: local GPS, on-demand overview and inset, drawing commands released, route preview refreshed");
            window.Size=new(2880,1800);
            for(int i=0;i<4;i++)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            RenderingServer.ForceDraw(false);
            var scale=GetViewport().GetStretchTransform().Scale.Abs();
            if(scale.X<1.9f || scale.Y<1.9f)throw new Exception("Native 2x presentation size was not applied: "+scale);
            Hud.CheckMapGeometry();
            if(hashes.SequenceEqual(MapHashes()))throw new Exception("Map textures did not refresh for the larger presentation scale");
            buffers=RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.BufferMemUsed);
            if(buffers>512L*1024*1024)throw new Exception("Enlarged maps exceeded the rendering-buffer budget");
            GD.Print($"ANTILA_MAP_RESIZE_OK: {window.Size}, stretch {scale}, map textures refreshed; {buffers/1048576.0:0.0} MiB render buffers");
        }
        finally
        {
            CloseMap();
            window.Size=original;
            for(int i=0;i<3;i++)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        }
    }

    private async Task CheckRoaming()
    {
        void Check(bool ok,string message){if(!ok)throw new Exception("Free drive: "+message);}
        void KeyPress(Key key)
        {
            using var e=new InputEventKey {Keycode=key,PhysicalKeycode=key,Pressed=true};
            _UnhandledInput(e);
        }
        void Click(Rect2 button)
        {
            using var e=new InputEventMouseButton {Pressed=true,ButtonIndex=MouseButton.Left,
                Position=button.GetCenter()*GetViewport().GetVisibleRect().Size/new Vector2(1440,900)};
            _UnhandledInput(e);
        }
        ShowScreen(AppScreen.Routes);PreviewRoute(1);
        Hud.CheckExpandedMapFooter();
        Check(FreeDrivePlaces.Count==24,"expected all twenty-four reviewed starts");
        for(int i=0;i<FreeDrivePlaces.Count;i++)
        {
            // In from the lobby's card once; every return after that lands here.
            if(i==0){ShowScreen(AppScreen.Lobby);PushClick(Ui<LobbyScreen>().GetNode<Button>("Free"));}
            Check(Screen==AppScreen.FreeDrive && Menu && !Bus.IsPhysicsProcessing(),"location picker must pause driving");
            if(i==1)KeyPress(Key.Right);else Click(Hud.PlaceButton(i));
            Check(FreeDrivePlace==i,"wrong start selected");
            if(i%2==0)KeyPress(Key.Enter);else Click(Hud.FreeStartButton);
            var start=Bus.GlobalPosition;
            Check(!Menu && Roaming && ActiveFreeDriveGuide==null && !Hud.MapShowsService && !Complete &&
                Bus.IsPhysicsProcessing() && _frontBlind!.Text=="NOT IN SERVICE" && _rearBlind!.Text=="" &&
                OnBoard==0 && !Routes.SelectMany(r=>r.Waiting).Any(group=>group.Visible),"service state leaked into roaming");
            Check(start.DistanceTo(FreeDrivePose.Position)<.15f &&
                Mathf.Abs(Mathf.AngleDifference(Bus.Rotation.Y,FreeDrivePose.Heading))<.001f,"incorrect spawn");
            using var ray=PhysicsRayQueryParameters3D.Create(start+Vector3.Up,start-Vector3.Up*2,1);
            using var floor=GetWorld3D().DirectSpaceState.IntersectRay(ray);
            Check(floor.Count>0 && Mathf.Abs(floor["position"].AsVector3().Y-start.Y)<.4f,"missing pavement at "+FreeDrivePlaces[i]);
            KeyPress(Key.M);
            Check(MapOpen && !Bus.IsPhysicsProcessing(),"local map did not pause");
            Hud.CheckNavigationInput();
            Check(!MapOpen && Bus.IsPhysicsProcessing() && start==Bus.GlobalPosition,"map controls moved the bus");
            KeyPress(Key.Escape);KeyPress(Key.M);KeyPress(Key.Escape);
            Check(Paused && !MapOpen && !Bus.IsPhysicsProcessing(),"closing a map during pause resumed driving");
            KeyPress(Key.Escape);
            int contacts=Bus.Collisions;
            Bus.AutomaticTest=true;Bus.TestThrottle=1;
            for(int frame=0;frame<120;frame++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
            Bus.TestThrottle=0;Bus.AutomaticTest=false;
            Check(TripDistance>3 && Bus.Collisions==contacts && Roaming && !Complete && StopLog.Count==0,
                "cannot drive away cleanly from "+FreeDrivePlaces[i]);
            KeyPress(Key.M);
            var held=Bus.GlobalPosition;
            for(int frame=0;frame<3;frame++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
            Check(held==Bus.GlobalPosition && !Bus.IsPhysicsProcessing(),"map must hold a moving bus");
            KeyPress(Key.M);
            GD.Print($"ANTILA_ROAMING_START_OK: {FreeDrivePlaces[i]}, {CurrentStreet()}, {TripDistance:0.0} m driven");
            KeyPress(Key.R);
            Check(Roaming && start==Bus.GlobalPosition && TripDistance==0,"restart must reuse this start");
            KeyPress(Key.Tab);
            Check(Screen==AppScreen.FreeDrive && RouteIndex==1 && Hud.MapShowsService,"lost previous route selection");
        }
        KeyPress(Key.T);
        Check(Screen==AppScreen.Driving && !Roaming && ActiveFreeDriveGuide!=null,"guided shortcut from picker");
        KeyPress(Key.Tab);
        GD.Print($"ANTILA_ROAMING_OK: {FreeDrivePlaces.Count} starts, keyboard, clicks, service isolation, local GPS, restart and return");
    }

    private async void CaptureNavigation()
    {
        try
        {
            if(DisplayServer.GetName()=="headless")throw new Exception("Navigation capture needs the native renderer");
            SelfTest=true;
            bool gpsCheck=OS.GetCmdlineUserArgs().Contains("--gps-check");
            string folder=ProjectSettings.GlobalizePath(gpsCheck?"res://evidence/navigation/gps":"res://evidence/navigation");
            DirAccess.MakeDirRecursiveAbsolute(folder);
            async Task Save(string name,Action<Image>? verify=null)
            {
                NoticeTime=0;
                Bus.SetPaused(true);
                for(int frame=0;frame<3;frame++)
                {
                    await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                    Hud.QueueRedraw();RenderingServer.ForceDraw(false);
                }
                using var image=GetViewport().GetTexture().GetImage();
                if(image.SavePng($"{folder}/{name}.png")!=Error.Ok)throw new Exception("Capture failed "+name);
                verify?.Invoke(image);
                GD.Print($"ANTILA_NAVIGATION_CAPTURE: {name}");
            }
            void Press(Key key)
            {
                using var input=new InputEventKey {Pressed=true,Keycode=key,PhysicalKeycode=key};
                _UnhandledInput(input);
            }
            if(gpsCheck)
            {
                // Render the real HUD with a plain background for repeatable pixel checks.
                GetViewport().Disable3D=true;
                await CheckRenderedGps(Save,Press);
                GD.Print("ANTILA_GPS_RENDER_OK: one-way arrows, stop approaches, bridge decks, route legends and service status");
                QuitGame();return;
            }
            ShowScreen(AppScreen.Routes);await Save("menu");
            ShowScreen(AppScreen.FreeDrive);await Save("locations");
            Press(Key.Enter);await Save("roaming");
            Press(Key.M);await Save("local");
            Press(Key.Equal);Press(Key.Up);await Save("zoom");
            Press(Key.M);Press(Key.Tab);Press(Key.Comma);await Save("guided");
            Press(Key.M);await Save("tai-wai");
            Press(Key.Enter);await Save("guide");
            Press(Key.M);BeginRoute(1);
            StopIndex=2;
            PlaceOnRoute(Route.Stops[2].Distance-92);
            SetCab(false);
            await Save("service");
            Press(Key.M);await Save("stops");
            Press(Key.M);
            PlaceOnRoute(Route.Stops[2].Distance-22);
            SetCab(false);await Save("approach");
            Press(Key.M);await Save("approach-map");
            Press(Key.M);Press(Key.Tab);Press(Key.M);await Save("ended");
            GD.Print("ANTILA_NAVIGATION_REVIEW_OK");
            QuitGame();
        }
        catch(Exception error){GD.PushError(error.ToString());QuitGame(1);}
    }

    private async Task CheckRenderedGps(Func<string,Action<Image>,Task> save,Action<Key> press)
    {
        foreach(var key in new[]{Key.Bracketleft,Key.Bracketright,Key.Z,Key.Comma})
        {
            BeginRoute(0);press(key);press(Key.M); // from a stopped drive, where [ and ] still start their drives
            await save(key+"-map",Hud.CheckGpsLegendPixels);
            press(Key.M);
        }
        ShowScreen(AppScreen.FreeDrive);press(Key.Enter);
        // Canton Road and most streets around it run one way.
        Bus.ResetAt(new(-308.5f,0,-92.8f),-2.909f);
        await save("one-way-corner",Hud.CheckOneWayArrowPixels);
        press(Key.M);await save("one-way-local",Hud.CheckOneWayArrowPixels);press(Key.M);
        int crossings=0;
        foreach(var (id,lower) in new[]{("TD_106855","TD_107130"),("TD_107198","TD_107141")})
        {
            var deck=HarbourRoads[_harbourRoadIndex[id]];
            var road=HarbourRoads[_harbourRoadIndex[lower]];
            var path=new RoutePath();
            foreach(var point in road.Points)path.Add(point,0,road.Name);
            Vector3 Crossing(string below)=>FindSoUkTaiPoCrossing(id,deck.Points,HarbourRoads[_harbourRoadIndex[below]].Points).Ground;
            float d=path.Project(Crossing(lower)).Distance-70;
            Bus.ResetAt(path.At(d,-1.8f),path.Heading(d));
            var points=_kowloonAreaLandDeckCrossings[id].Select(Crossing).ToArray();
            crossings+=points.Length;
            await save(id+"-corner",image=>Hud.CheckGpsBridgePixels(image,points));
            press(Key.M);press(Key.Equal);press(Key.Equal);press(Key.Equal);
            await save(id+"-local",image=>Hud.CheckGpsBridgePixels(image,points));
            press(Key.M);
        }
        if(crossings!=5)throw new Exception("Expected five lower roads at the reviewed GPS bridges");

        // The crest of the bend at Sha Tin Station is visible near the bottom
        // edge at maximum zoom even when both ends of the deck are off-screen.
        var bend=HarbourRoads[_harbourRoadIndex["TD_282946"]].Points.MinBy(p=>p.Z);
        Bus.ResetAt(bend+Vector3.Forward*90.95f,0);
        press(Key.M);
        for(int i=0;i<5;i++)press(Key.Equal);
        await save("sha-tin-station-bend",image=>Hud.CheckGpsBridgePixels(image,new[]{bend}));
        press(Key.M);

        BeginRoute(1);StopIndex=2;
        foreach(int metres in new[]{27,22,0})
        {
            PlaceOnRoute(Route.Stops[StopIndex].Distance-metres);
            await save($"service-{metres}-corner",Hud.CheckGpsStopPixels);
            press(Key.M);
            await save($"service-{metres}-local",Hud.CheckGpsStopPixels);
            for(int i=0;i<5;i++)press(Key.Minus);
            await save($"service-{metres}-wide",Hud.CheckGpsStopPixels);
            press(Key.M);
        }
        press(Key.M);press(Key.Enter);
        await save("service-active",image=>Hud.CheckNextStopPixels(image,true));
        press(Key.M);press(Key.Tab);press(Key.M);press(Key.Enter);
        if(!Complete || !Abandoned || !Hud.GuideOpen)throw new Exception("Expected guide after leaving a service");
        await save("service-ended",image=>Hud.CheckNextStopPixels(image,false));
    }
}
