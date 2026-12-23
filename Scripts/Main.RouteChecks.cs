using Godot;
using System;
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
        Check(Routes.Count>0 && Routes.Select(r=>r.Number).Distinct().Count()==Routes.Count,"route numbers must be unique");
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
            for(float d=0;d<=path.Length;d+=5)
                Check(route.LaneAt(d)<3 && route.LaneAt(d)>-21,$"{route.Number} lane strays from the kerb side at {d} m ({path.StreetAt(d)}): {route.LaneAt(d):0.0}");
            // Routes may cross and repeat their own roads, so progress must follow the bus.
            float progress=route.Start;
            for(float d=route.Start;d<=stops[^1].Distance;d+=5)
            {
                float found=Track(route,path.At(d,route.LaneAt(d)),path.Forward(d),ref progress).Distance;
                Check(Mathf.Abs(found-d)<3,$"{route.Number} progress jumps at {d} m ({path.StreetAt(d)}): {found:0} m");
            }
            var (time,worst,bay)=SimulateDrive(route);
            GD.Print($"ANTILA_ROUTE_DATA: {route.Number} {path.Length:0} m, {stops.Count} stops, {route.TotalPassengers} passengers, {path.Turns.Count} turns; simulated {time:0} s, worst lane error {worst:0.00} m, worst bay offset {bay:0.0} m");
        }
        GD.Print($"ANTILA_ROUTE_DATA_OK: {Routes.Count} routes assembled and drivable");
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
            if(speed*3.6f<.5f && AtStop(route,next,along,lateral,forward))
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
        // Build every route's stops, as selecting each one does.
        for(int i=0;i<Routes.Count;i++)
        {
            BeginRoute(i);var route=Route;
            Check(route.Sites.Count==route.Stops.Count && route.Waiting.Count==route.Stops.Count,$"{route.Number} stops were not built");
            for(int s=0;s<route.Stops.Count;s++)
            {
                var stop=route.Stops[s];var queue=route.Waiting[s].GetChildren().Cast<Node3D>().ToList();
                Check(s==0 || stop.Distance>route.Stops[s-1].Distance+39,$"{route.Number} stops must stay in order after placement: {stop.Name}");
                Check(queue.Count==Math.Min(4,stop.Passengers),$"{route.Number} {stop.Name} waiting passengers: {queue.Count}");
                if(route.Sites[s].Clear)
                    Check(queue.All(p=>LotClear(new(p.Position.X,p.Position.Z),.2f) && _islandDetails.All(d=>d.Position.DistanceTo(p.Position)>=d.Radius)),
                        $"{route.Number} {stop.Name} queue stands in a building or scenery");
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
        // Exercise an interruption after the first seat fills, then retry and exchange parties.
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
        // Route select, briefing, abandonment and the results screen run through the same input actions as play.
        BeginRoute(0);ShowRouteSelect();
        Check(OnBoard==0 && _seats.All(s=>!s.Visible) && _departed.Count==0,"route change retained riders");
        Check(Menu && !Briefing && !Bus.IsPhysicsProcessing() && Route.Waiting.All(w=>w.Visible),"route select must pause the bus on the chosen route");
        Press("menu_down");Check(Route==Routes[1] && Routes[0].Waiting.All(w=>!w.Visible) && Routes[1].Waiting.All(w=>w.Visible),"menu down must preview the next route");
        Press("menu_up");Press("menu_up");Check(ChoosingFreeDrive,"menu up must wrap to free drive");
        Press("menu_up");Check(Route==Routes[^1] && !ChoosingFreeDrive,"menu up from free drive must select the last route");
        Press("menu_down");Check(ChoosingFreeDrive,"menu down from the last route must select free drive");
        Press("menu_down");Press("confirm");Check(Briefing && Route==Routes[0],"enter must open the briefing");
        Press("pause");Check(Menu && !Briefing,"escape must return from the briefing");
        void Click(Rect2 card)=>_UnhandledInput(new InputEventMouseButton {ButtonIndex=MouseButton.Left,Pressed=true,
            Position=card.GetCenter()*Hud.GetViewportRect().Size/new Vector2(1440,900)});
        if(Routes.Count>Hud.CardsPerPage)
        {
            PreviewRoute(Hud.CardsPerPage);Click(Hud.RouteCard(1));
            Check(RouteIndex==Math.Min(Hud.CardsPerPage+1,Routes.Count-1),$"a card on the second page must select its own route: {Route.Number}");
            PreviewRoute(0);
        }
        Press("menu_down");Press("confirm");Press("confirm");
        Check(!Menu && !Briefing && Route==Routes[1] && Bus.IsPhysicsProcessing() && StopIndex==0 && StopLog.Count==0,"enter on the briefing must start the route");
        Check(Bus.Position.DistanceTo(Route.Path.At(Route.Start,Route.LaneAt(Route.Start)))<.5f,"a route must start at its first lane position");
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
        Press("confirm");Check(Menu && !Complete && Route==Routes[driven],"enter on the results must return to route select");
        // A free drive shows no service on the blinds or the map, whether started from route select or mid-route.
        bool NoService()=>HarbourDrive && _frontBlind!.Text=="NOT IN SERVICE" && _rearBlind!.Text=="" && !Hud.MapShowsService;
        bool Restored()=>_frontBlind!.Text==$"{Route.Number}  {Route.Destination.ToUpper()}" && _rearBlind!.Text==Route.Number && Hud.MapShowsService;
        foreach(var (key,drive) in new[]{(Key.T,0),(Key.P,12),(Key.Y,13)})
        {
            PreviewRoute(driven);_UnhandledInput(new InputEventKey {Keycode=key,Pressed=true});
            Check(!Menu && NoService(),$"{key} on route select must start a free drive without a service on the blinds or map");
            Check(Bus.Position.DistanceTo(_harbourRoutes[drive].Points[0])<3,$"{key} menu free drive must use itinerary {drive}");
            Press("routes");Check(Menu && Route==Routes[driven] && Restored(),$"tab from a free drive must restore the service: {_frontBlind!.Text}");
        }
        if(HasDiamondHillDrive)
        {
            // Dvorak translates the physical G position to logical I.
            using var physicalG=new InputEventKey {Keycode=Key.I,PhysicalKeycode=Key.G,Pressed=true};
            var start=_harbourRoutes[DiamondHillDriveIndex].Points[0];
            _UnhandledInput(physicalG);
            Check(!Menu && NoService() && Bus.Position.DistanceTo(start)<3,"Physical G with logical I must start Diamond Hill from route select");
            Press("routes");Check(Menu && Route==Routes[driven] && Hud.MapShowsService,"Tab from Diamond Hill must restore the selected service");
            BeginRoute(driven);_UnhandledInput(physicalG);
            Check(NoService() && Bus.Position.DistanceTo(start)<3,"Physical G with logical I must start Diamond Hill while stopped");
            GD.Print("ANTILA_FREE_DRIVE_KEY_MAPPING_OK: physical G with logical I starts Diamond Hill from route select and stopped driving");
        }
        BeginRoute(driven);Press("kowloon");Check(NoService(),"the in-game K shortcut must clear the service from the blinds and map");
        BeginRoute(driven);Check(!Menu && Route==Routes[driven] && !Complete && StopLog.Count==0 && Restored(),"each route starts fresh");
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
            Check(TripContacts==0 && TripRedLights==0,$"{route.Number} contacts {TripContacts}, red lights {TripRedLights}");
            Check(TripDistance>(route.Stops[^1].Distance-route.Start)*.95f,$"{route.Number} must be physically driven: {TripDistance:0} m");
            Check(StopLog.All(s=>s.Offset<3),$"{route.Number} bay accuracy: "+string.Join(", ",StopLog.Select(s=>$"{s.Offset:0.0}")));
            GD.Print($"ANTILA_ROUTE_DRIVE_OK: {route.Number} {TripDistance:0} m in {Elapsed:0} s; {StopsServed} stops, {Passengers} passengers, bay offsets {string.Join("/",StopLog.Select(s=>$"{s.Offset:0.0}"))}; no contacts or red lights");
        }
        Bus.TestThrottle=Bus.TestBrake=Bus.TestSteer=0;Bus.AutomaticTest=false;Engine.TimeScale=1;
        BeginRoute(0);
        GD.Print($"ANTILA_ROUTE_CHECKS_OK: route select, briefing, missed stop, abandoned trip, results; drove {string.Join(", ",drives.Select(r=>r.Number))} terminus to terminus");
    }

    // Test driver: the autopilot on the real bus, signals obeyed, doors at every bay.
    private async Task DriveRoute(ServiceRoute route)
    {
        void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        BeginRoute(Routes.IndexOf(route));Bus.AutomaticTest=true;
        var path=route.Path;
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
            ShowRouteSelect();PreviewRoute(Index(DrivenRoute));
            await ToSignal(GetTree().CreateTimer(3),SceneTreeTimer.SignalName.Timeout);
            await Save("route-select");
            Briefing=true;await Save("briefing");Briefing=false;
            Staged("1",2,28,false);await Save("1-nathan-road");
            Staged("211",3,30,false);await Save("211-wong-tai-sin");
            Staged("281",3,40,true);await Save("281-cab");
            Staged("22D",4,30,false);await Save("22d-kai-tak");
            Staged("296M",8,30,false);await Save("296m-stop");
            MapOpen=true;Hud.QueueRedraw();await Save("296m-map");MapOpen=false;
            ShowRouteSelect();StartFreeDrive(0);MapOpen=true;Hud.QueueRedraw();await Save("free-drive-map");MapOpen=false;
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
