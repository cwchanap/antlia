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
        string[] MapHashes()=>Hud.GetChildren().OfType<SubViewport>().Select(view=>{
            using var image=view.GetTexture().GetImage();var data=image.GetData();
            if(!data.Any(b=>b!=0))throw new Exception("Native map canvas did not render");
            return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data));
        }).ToArray();
        var hashes=MapHashes();var window=GetWindow();var original=window.Size;
        try
        {
            MapOpen=true;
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
            MapOpen=false;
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
        ShowRouteSelect();PreviewRoute(1);
        Hud.CheckExpandedMapFooter();
        Check(FreeDrivePlaces.Count==8,"expected all eight reviewed starts");
        for(int i=0;i<FreeDrivePlaces.Count;i++)
        {
            if(i==0)Click(Hud.RouteCard(Routes.Count));else KeyPress(Key.Space);
            Check(ChoosingFreeDrive && Menu && !Bus.IsPhysicsProcessing(),"location picker must pause driving");
            if(i==1)KeyPress(Key.Right);else Click(Hud.PlaceButton(i));
            Check(FreeDrivePlace==i,"wrong start selected");
            if(i%2==0)KeyPress(Key.Enter);else Click(Hud.StartButton);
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
            Check(Menu && RouteIndex==1 && Hud.MapShowsService && !ChoosingFreeDrive,"lost previous route selection");
        }
        KeyPress(Key.Space);KeyPress(Key.T);
        Check(!Menu && !ChoosingFreeDrive && !Roaming && ActiveFreeDriveGuide!=null,"guided shortcut from picker");
        KeyPress(Key.Tab);
        GD.Print("ANTILA_ROAMING_OK: eight starts, keyboard, clicks, service isolation, local GPS, restart and return");
    }

    private async void CaptureNavigation()
    {
        try
        {
            if(DisplayServer.GetName()=="headless")throw new Exception("Navigation capture needs the native renderer");
            SelfTest=true;
            string folder=ProjectSettings.GlobalizePath("res://evidence/navigation");
            DirAccess.MakeDirRecursiveAbsolute(folder);
            async Task Save(string name)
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
                GD.Print($"ANTILA_NAVIGATION_CAPTURE: {name}");
            }
            void Press(Key key)
            {
                using var input=new InputEventKey {Pressed=true,Keycode=key,PhysicalKeycode=key};
                _UnhandledInput(input);
            }
            ShowRouteSelect();await Save("menu");
            Press(Key.Space);await Save("locations");
            Press(Key.Enter);await Save("roaming");
            Press(Key.M);await Save("local");
            Press(Key.Equal);Press(Key.Up);await Save("zoom");
            Press(Key.M);Press(Key.Tab);Press(Key.Comma);await Save("guided");
            Press(Key.M);await Save("tai-wai");
            Press(Key.Enter);await Save("guide");
            Press(Key.M);BeginRoute(1);
            StopIndex=2;
            float d=Route.Stops[2].Distance-92;
            Bus.ResetAt(Route.Path.At(d,Route.LaneAt(d)),Route.Path.Heading(d));
            SetCab(false);
            await Save("service");
            Press(Key.M);await Save("stops");
            Press(Key.M);Press(Key.Tab);Press(Key.M);await Save("ended");
            GD.Print("ANTILA_NAVIGATION_REVIEW_OK");
            QuitGame();
        }
        catch(Exception error){GD.PushError(error.ToString());QuitGame(1);}
    }
}
