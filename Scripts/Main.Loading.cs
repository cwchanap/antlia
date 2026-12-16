using Godot;
using System;
using System.Linq;

public partial class Main
{
    internal bool IsLoading {get;private set;}
    internal string LoadingTitle {get;private set;}="";
    internal (int Percent,string Stage) LoadingStep {get;private set;}

    private async void LaunchDrive(string title,Action start)
    {
        if(IsLoading)return;
        if(Bus!=null){start();return;}
        IsLoading=true;
        LoadingTitle=title;
        try
        {
            // Scene nodes, materials and physics bodies must be built on the main thread.
            // Let the HUD present each stage before doing its work.
            foreach(var step in BuildWorld())
            {
                LoadingStep=step;
                Hud.QueueRedraw();
                await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                if(!IsInsideTree())return;
            }
            // The first reset streams building detail at the chosen start, including distant free drives.
            if(Bus==null)throw new InvalidOperationException("World construction ended before the bus was ready");
            Hud.BuildDrivingMaps();
            start();
            UpdateWalkers(0);
            // Render the initial view behind the overlay. Shader uploads must not advance the trip.
            Bus.SetPaused(true);
            ReleaseStartupBuffers();
            LoadingStep=(100,"Ready to drive");
            Hud.QueueRedraw();
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            if(!IsInsideTree())return;
            Bus.SetPaused(false);
            IsLoading=false;
            Hud.QueueRedraw();
        }
        catch(Exception error){GD.PushError("ANTILA_LOADING_FAILED: "+error);QuitGame(1);}
    }

    private async void RunLoadingCheck()
    {
        try
        {
            void Press(Key key)
            {
                using var e=new InputEventKey {Keycode=key,PhysicalKeycode=key,Pressed=true};
                _UnhandledInput(e);
            }
            Press(Key.Key3);Press(Key.Enter);
            if(!Menu || !Briefing || RouteIndex!=2 || IsLoading)throw new Exception("Briefing started loading the world");
            Press(Key.Escape);Press(Key.Space);Press(Key.Left);
            if(!ChoosingFreeDrive || FreeDrivePlaces.Count!=8 || FreeDrivePlaces[FreeDrivePlace]!="Tai Wai" ||
                Bus!=null || Camera!=null || _assetScenes.Count!=0 || _buildingChunks.Count!=0 ||
                FindChildren("*","MeshInstance3D",true,false).Count>0)
                throw new Exception("Expected map-only preview for Tai Wai");
            var pose=FreeDrivePose;
            Press(Key.Enter);Press(Key.Enter);Press(Key.Right);Press(Key.Escape);
            if(!IsLoading || FreeDrivePose!=pose)throw new Exception("Repeated input changed the requested start");
            int previous=-1;
            while(IsLoading)
            {
                if(LoadingStep.Percent<previous || (Bus!=null && Bus.IsPhysicsProcessing()))throw new Exception("Invalid load order");
                previous=LoadingStep.Percent;
                await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            }
            if(previous!=100 || Menu || !Roaming || Bus==null || !Bus.IsPhysicsProcessing() ||
                Bus.GlobalPosition.DistanceTo(pose.Position)>1 || _buildingChunks.Count==0 ||
                _buildingChunks.Any(c=>c.Instance==null && BuildingDistanceSquared(c.Bounds,pose.Position)<=BuildingLoadRadius*BuildingLoadRadius))
                throw new Exception("First drive did not prepare Tai Wai");
            for(int i=0;i<3;i++)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            StartupMemory("driving-frame-3");
            var bus=Bus;
            Press(Key.Tab);Press(Key.Key2);Press(Key.Enter);Press(Key.Enter);
            if(Menu || HarbourDrive || RouteIndex!=1 || IsLoading || bus!=Bus)
                throw new Exception("Expected a warm switch to H2");
            GD.Print("ANTILA_LOADING_OK: map previews, Tai Wai, repeated input, H2 reuse");
            QuitGame();
        }
        catch(Exception error){GD.PushError("ANTILA_LOADING_CHECK_FAILED: "+error);QuitGame(1);}
    }
}
