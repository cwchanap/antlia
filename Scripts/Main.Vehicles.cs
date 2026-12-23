using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

public partial class Main
{
    // The pick lasts for the session, across the scene reload that restarts a service. Services are
    // always driven in the bus; free drive and every guided drive use the pick.
    internal static VehicleProfile Vehicle=VehicleProfile.Bus;
    internal static readonly VehicleProfile[] FreeDriveVehicles=VehicleProfile.All.Where(v=>v.Modes.HasFlag(DriveModes.FreeDrive)).ToArray();

    // The free drive card's vehicle row. [ and ] start the Beacon Hill drives only from a stopped drive.
    private bool VehicleMenuInput(InputEvent e)
    {
        if(e is InputEventMouseButton {Pressed:true,ButtonIndex:MouseButton.Left} click)
        {
            var at=Hud.Virtual(click.Position);
            for(int i=0;i<FreeDriveVehicles.Length;i++)
                if(Hud.VehicleChip(i).HasPoint(at)){Vehicle=FreeDriveVehicles[i];return true;}
        }
        if(e is not InputEventKey {Pressed:true,Echo:false} key)return false;
        var code=key.PhysicalKeycode==Key.None?key.Keycode:key.PhysicalKeycode;
        if(code is not (Key.Bracketleft or Key.Bracketright))return false;
        int next=Array.IndexOf(FreeDriveVehicles,Vehicle)+(code==Key.Bracketright?1:-1);
        Vehicle=FreeDriveVehicles[Mathf.PosMod(next,FreeDriveVehicles.Length)];
        return true;
    }

    private static void CheckVehicleHandling()
    {
        static void Check(bool ok,string message){if(!ok)throw new Exception("Vehicle handling: "+message);}
        const float dt=1f/60;
        float fullLock=Mathf.DegToRad(32);
        // Length, width, top km/h, seconds to 50 km/h and to top speed, and the modes allowed.
        foreach(var (vehicle,length,width,top,toFifty,toTop,modes) in new[]{
            (VehicleProfile.Bus,10.55f,2.48f,70f,8.2f,18.6f,DriveModes.Service|DriveModes.FreeDrive),
            (VehicleProfile.Minibus,7f,2f,80f,6f,12.7f,DriveModes.Service|DriveModes.FreeDrive),
            (VehicleProfile.Taxi,4.5f,1.7f,150f,5f,23f,DriveModes.TaxiShift|DriveModes.FreeDrive),
            (VehicleProfile.Car,4.7f,1.8f,180f,4f,20.4f,DriveModes.FreeDrive)})
        {
            string name=vehicle.Name;
            Check(vehicle.Body.Z==length && vehicle.Body.X==width && vehicle.Modes==modes,$"{name} table");
            float limit=top/3.6f,speed=0,fifty=0,reached=0;
            for(int tick=1;tick<=2400;tick++)
            {
                speed=BusController.IntegrateSpeed(vehicle,speed,1,0,false,false,dt);
                Check(speed<=limit+.001f,$"{name} exceeded {top} km/h");
                if(fifty==0 && speed>=50/3.6f)fifty=tick*dt;
                if(reached==0 && speed>=limit-.001f)reached=tick*dt;
            }
            Check(Mathf.Abs(fifty-toFifty)<.25f && Mathf.Abs(reached-toTop)<.3f,$"{name} took {fifty:0.0} s to 50 km/h and {reached:0.0} s to {top} km/h");
            for(int tick=0;tick<600 && speed!=0;tick++)
            {
                speed=BusController.IntegrateSpeed(vehicle,speed,0,1,false,false,dt);
                Check(speed>=0,$"{name} brakes must not reverse");
            }
            Check(speed==0,$"{name} brakes must stop");
            for(float at=0;at<=limit;at+=.5f)
            {
                float steer=BusController.SteeringLock(vehicle,at);
                Check(steer>0 && steer<=fullLock && at*at*Mathf.Tan(steer)/vehicle.Wheelbase<=vehicle.Grip+.01f,$"{name} lock at {at} m/s");
            }
            Check(BusController.SteeringLock(vehicle,2)==fullLock,$"{name} needs full lock at parking speed");
            float atTop=BusController.SteeringLock(vehicle,limit);
            Check(vehicle.Coach?atTop==fullLock:atTop<Mathf.DegToRad(3),$"{name} lock at top speed");
        }
        // The bus keeps its curve below the old ~52 km/h ceiling and tapers above it.
        float bus=0;
        for(int i=0;i<500;i++)bus=BusController.IntegrateSpeed(VehicleProfile.Bus,bus,1,0,false,false,dt);
        Check(Mathf.Abs(bus-1.7f*500/60)<.01f && bus<14.4f,"bus acceleration must match the legacy curve below the old ~52 km/h ceiling");
        for(int i=0;i<200;i++)bus=BusController.IntegrateSpeed(VehicleProfile.Bus,bus,1,0,false,false,dt);
        Check(bus>14.4f && bus<VehicleProfile.Bus.TopSpeed-1,"bus acceleration must taper above the old ceiling");
    }

    private async Task CheckVehicles()
    {
        void Check(bool ok,string message){if(!ok)throw new Exception("Vehicle: "+message);}
        void Press(Key key)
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
        async Task Frames(int count){for(int i=0;i<count;i++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);}
        static IEnumerable<MeshInstance3D> Meshes(Node model)=>model.FindChildren("*","MeshInstance3D",true,false).Cast<MeshInstance3D>();
        static int Faces(Node model)=>Meshes(model).Sum(mesh=>mesh.Mesh.GetFaces().Length);

        CheckVehicleHandling();
        var box=Bus.GetChildren().OfType<CollisionShape3D>().Single();
        bool Fitted(VehicleProfile vehicle)=>box.Shape is BoxShape3D shape && shape.Size==vehicle.Body &&
            Mathf.IsEqualApprox(box.Position.Y,vehicle.Body.Y/2+.02f) &&
            Bus.GetChildren().OfType<Node3D>().Count(node=>node!=box && node.Visible)==1;

        ShowRouteSelect();Press(Key.Space);
        Vehicle=VehicleProfile.Bus;
        Press(Key.Bracketright);
        Check(Menu && ChoosingFreeDrive && Vehicle==FreeDriveVehicles[1],"] must select the next vehicle");
        Press(Key.Bracketleft);Press(Key.Bracketleft);
        Check(Vehicle==FreeDriveVehicles[^1],"[ must wrap to the last vehicle");

        using var sphere=new SphereShape3D {Radius=.4f};
        for(int i=0;i<FreeDriveVehicles.Length;i++)
        {
            var vehicle=FreeDriveVehicles[i];string name=vehicle.Name;
            ShowRouteSelect();Press(Key.Space);Click(Hud.VehicleChip(i));
            Check(Vehicle==vehicle && ChoosingFreeDrive,$"the {name} chip must select it");
            FreeDrivePlace=0;Press(Key.Enter);
            Check(!Menu && Roaming && Bus.Profile==vehicle && Bus.IsPhysicsProcessing(),$"free drive did not start in the {name}");
            Check(Fitted(vehicle) && Bus.Model.Visible && Bus.Coach.Visible==vehicle.Coach,$"{name} collision box or model");
            // Only stand-ins are reshaped; a finished model keeps the size it was made at.
            if(vehicle.Placeholder)
            {
                var points=Meshes(Bus.Model).SelectMany(mesh=>
                {
                    var place=Bus.GlobalTransform.AffineInverse()*mesh.GlobalTransform;
                    return mesh.Mesh.GetFaces().Select(point=>place*point);
                }).ToArray();
                var bounds=points.Aggregate(new Aabb(points[0],Vector3.Zero),(a,point)=>a.Expand(point));
                Check((bounds.Size-vehicle.Body).Length()<.02f && Mathf.Abs(bounds.Position.Y)<.02f,$"{name} model {bounds.Size} must fill its {vehicle.Body} box");
                Check(vehicle.Paint is not Color paint || Meshes(Bus.Model).Any(mesh=>Enumerable.Range(0,mesh.Mesh.GetSurfaceCount())
                    .Any(s=>mesh.GetSurfaceOverrideMaterial(s) is BaseMaterial3D enamel && enamel.AlbedoColor==paint)),$"{name} paint");
                if(vehicle.TrimAbove>0)
                {
                    var untrimmed=BusController.Load(vehicle.Model);
                    Check(Faces(Bus.Model)<Faces(untrimmed),$"the {name} must lose the stand-in's roof sign");
                    untrimmed.Free();
                }
            }
            if(!vehicle.Doors)
            {
                Press(Key.E);
                Check(!Bus.ToggleDoors() && !Bus.DoorInterlock,$"the {name} has no doors to open");
            }

            await Frames(10);
            var start=Bus.GlobalPosition;int contacts=Bus.Collisions;
            Bus.TestSteer=Bus.TestBrake=0;Bus.AutomaticTest=true;Bus.TestThrottle=1;
            await Frames(240);
            float reached=Bus.Speed;
            Bus.TestThrottle=0;Bus.TestBrake=1;
            await Frames(150);
            Bus.TestBrake=0;Bus.AutomaticTest=false;
            Check(Mathf.Abs(reached-4*vehicle.Accel)<.4f,$"four seconds of throttle took the {name} to {reached:0.0} m/s");
            Check(Bus.Kmh<.5f && Bus.Collisions==contacts && Bus.IsOnFloor() && Bus.GlobalPosition.DistanceTo(start)>6*vehicle.Accel,
                $"{name} did not drive cleanly: {Bus.GlobalPosition}, {Bus.Collisions-contacts} contacts");
            Check(vehicle.Coach || !AudioClip("air-brake").Playing,$"the {name} has no air brakes");

            SetCab(false);UpdateCamera(1,true);
            using(var query=new PhysicsShapeQueryParameters3D {Shape=sphere,CollisionMask=1,Transform=new(Basis.Identity,Camera.GlobalPosition)})
                Check(GetWorld3D().DirectSpaceState.IntersectShape(query,1).Count==0 && Bus.ToLocal(Camera.GlobalPosition).Z>vehicle.Nose,
                    $"the {name} chase camera must sit clear behind it");
            SetCab(true);
            Check(Camera.GlobalPosition.DistanceTo(Bus.ToGlobal(vehicle.Eye))<.01f && _cab.Visible==vehicle.Cockpit && !Bus.Model.Visible,$"{name} cab view");
            SetCab(false);

            // Stop lines are measured from this vehicle's nose.
            var signal=_signals[0];
            var facing=new Basis(Vector3.Up,Mathf.Atan2(-signal.Forward.X,-signal.Forward.Z));
            var lane=signal.Stop-signal.Forward.Cross(Vector3.Up)*5;
            Transform3D Short(float metres)=>new(facing,lane-signal.Forward*(vehicle.Nose+metres));
            float clock=_signalClock;_signalClock=30;UpdateSignals();
            int crossings=RedLightCrossings;
            var (next,distance)=NextSignal(Short(2));
            CheckSignalCrossing(Short(.3f),Short(-.3f));
            Check(next==signal && Mathf.Abs(distance-2)<.05f && RedLightCrossings==crossings+1,$"signals must see the {name}'s nose");
            RedLightCrossings=crossings;_signalClock=clock;UpdateSignals();
            GD.Print($"ANTILA_VEHICLE_OK: {name}, {reached*3.6f:0} km/h after 4 s of throttle");
        }

        // On any other card [ and ] do nothing. From a stopped drive they start their guided drives, which use the pick.
        ShowRouteSelect();Press(Key.Bracketleft);
        Check(Menu && !HarbourDrive && !ChoosingFreeDrive && Vehicle==FreeDriveVehicles[^1],"[ on a route card must do nothing");
        BeginRoute(0);Press(Key.Bracketleft);
        Check(!Menu && !Roaming && ActiveFreeDriveGuide!=null && Vehicle==FreeDriveVehicles[^1] && Bus.Profile==Vehicle && !CabView,
            "a guided drive must keep [ and use the picked vehicle, in chase view without a cockpit");

        await CheckTopSpeed();

        // A service goes back to the bus, with its doors, seats and blinds.
        BeginRoute(0);
        Check(Bus.Profile==VehicleProfile.Bus && Bus.Model==Bus.Coach && Fitted(VehicleProfile.Bus),"services must use the bus");
        var stop=Route.Stops[0];
        PlaceOnRoute(stop.Distance,stop.Lane);
        var doors=Bus.Coach.FindChildren("Door_*","Node3D",true,false).Cast<Node3D>().ToArray();
        var closed=doors.Select(door=>door.Position).ToArray();
        await Frames(10);
        Check(Bus.ToggleDoors(),"the bus doors must open again");
        await Frames(45);
        Check(Bus.DoorsFullyOpen && doors.Select((door,i)=>door.Position.DistanceTo(closed[i])).Min()>.1f,"the bus doors must slide again");
        AdvanceService(4);
        Check(OnBoard>0 && _seats.Any(seat=>seat.IsVisibleInTree()),"boarded passengers must be seated again");
        Check(_frontBlind!.IsVisibleInTree() && _frontBlind.Text.StartsWith(Route.Number),"the destination blind must return");
        Vehicle=VehicleProfile.Bus;BeginRoute(0);
        GD.Print("ANTILA_VEHICLE_CHECKS_OK: four vehicles picked, driven and viewed; handling curves; top speed on a grade; bus doors, seats and blinds restored");
    }

    // Full throttle in the private car down 1.8 km of the Ma On Shan Bypass, climbing 44 m at up to 7.7%
    // to a crest and dropping 34 m beyond. Bends are about 400 m radius or more; at top speed the car needs 312 m.
    private async Task CheckTopSpeed()
    {
        var vehicle=Vehicle=VehicleProfile.Car;
        var path=SourcePath("TD_60955","TD_60565","TD_279746","TD_62546");
        const int start=5; // clear of the join behind
        var forward=path[start+1]-path[start];
        StartOffDuty(path[start],Mathf.Atan2(-forward.X,-forward.Z),false);
        Bus.TestThrottle=Bus.TestBrake=Bus.TestSteer=0;Bus.AutomaticTest=true;
        for(int i=0;i<10;i++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame); // settle onto the road
        // The follow camera trails about 3.5 m at top speed; at the bus's follow rate it would trail 10 m.
        float reach=vehicle.Chase.Length()+7,fastest=0,furthest=0,low=Bus.Position.Y,high=low;
        int contacts=Bus.Collisions,closest=start,tick=0;
        Bus.TestThrottle=1;
        for(;tick<3600 && closest<path.Count-40;tick++)
        {
            // Pure pursuit, aiming further ahead as speed rises.
            float look=Mathf.Max(10,Bus.Speed*.8f);
            int aim=closest;
            while(aim<path.Count-1 && Bus.Position.DistanceTo(path[aim])<look)aim++;
            var to=path[aim]-Bus.Position;
            float error=Mathf.AngleDifference(Bus.Rotation.Y,Mathf.Atan2(-to.X,-to.Z));
            Bus.TestSteer=Mathf.Clamp(Mathf.Atan(2*vehicle.Wheelbase*Mathf.Sin(error)/look)/BusController.SteeringLock(vehicle,Bus.Speed),-1,1);
            await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
            for(int i=closest+1;i<Math.Min(path.Count,closest+20);i++)
                if(Bus.Position.DistanceSquaredTo(path[i])<Bus.Position.DistanceSquaredTo(path[closest]))closest=i;
            float off=Bus.Position.DistanceTo(Geometry3D.GetClosestPointToSegment(Bus.Position,path[closest-1],path[closest]));
            off=Mathf.Min(off,Bus.Position.DistanceTo(Geometry3D.GetClosestPointToSegment(Bus.Position,path[closest],path[closest+1])));
            float camera=Camera.GlobalPosition.DistanceTo(Bus.GlobalPosition);
            // The 6.8 m carriageway leaves 2.5 m either side of the car.
            if(!Bus.IsOnFloor() || Bus.Collisions!=contacts || off>2.5f || camera>reach)
                throw new Exception($"Vehicle: top speed drive failed at tick {tick}, {Bus.Position}, {Bus.Kmh:0} km/h: on floor {Bus.IsOnFloor()}, "+
                    $"contacts {Bus.Collisions-contacts}, {off:0.00} m off the centreline, camera {camera:0.0} m away (limit {reach:0.0})");
            fastest=Mathf.Max(fastest,Bus.Speed);furthest=Mathf.Max(furthest,camera);
            low=Mathf.Min(low,Bus.Position.Y);high=Mathf.Max(high,Bus.Position.Y);
        }
        Bus.TestThrottle=Bus.TestSteer=0;Bus.AutomaticTest=false;
        if(closest<path.Count-40 || fastest<vehicle.TopSpeed-1 || high-low<30)
            throw new Exception($"Vehicle: top speed drive proved too little by tick {tick}, {Bus.Position}, {Bus.Kmh:0} km/h: "+
                $"node {closest}/{path.Count}, fastest {fastest*3.6f:0} km/h, climbed {high-low:0.0} m");
        GD.Print($"ANTILA_VEHICLE_TOP_SPEED_OK: {fastest*3.6f:0} km/h, {high-low:0} m of grade, camera within {furthest:0.0} m, {tick} grounded ticks");
    }

    private async void CaptureVehicles()
    {
        try
        {
            SelfTest=true;
            string folder=ProjectSettings.GlobalizePath("res://evidence/vehicles");DirAccess.MakeDirRecursiveAbsolute(folder);
            async Task Save(string name)
            {
                for(int i=0;i<4;i++)
                {
                    await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);RenderingServer.ForceDraw(false);
                }
                using var image=GetViewport().GetTexture().GetImage();
                if(image.SavePng($"{folder}/{name}.png")!=Error.Ok)throw new Exception($"capture {name} failed");
                GD.Print($"ANTILA_VEHICLE_CAPTURE: {name}.png");
            }
            ShowRouteSelect();ChoosingFreeDrive=true;FreeDrivePlace=0;
            Vehicle=VehicleProfile.Taxi;Hud.QueueRedraw();
            await ToSignal(GetTree().CreateTimer(3),SceneTreeTimer.SignalName.Timeout);
            await Save("picker");
            foreach(var vehicle in FreeDriveVehicles)
            {
                Vehicle=vehicle;BeginRoaming();
                for(int tick=0;tick<10;tick++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame); // settle onto the road
                NoticeTime=0;Bus.SetPaused(true);
                string name=vehicle.Name.ToLowerInvariant().Replace(' ','-');
                foreach(var (view,cab) in new[]{("chase",false),("cab",true)})
                {
                    SetCab(cab);Hud.QueueRedraw();await Save($"{name}-{view}");
                }
            }
            QuitGame();
        }
        catch(Exception error){GD.PushError("ANTILA_VEHICLE_CAPTURE_FAILED: "+error);QuitGame(1);}
    }
}
