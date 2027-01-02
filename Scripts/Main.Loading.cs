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
            // A fresh launch starts on the main page: Start game, then Bus route, then the third card.
            if(Screen!=AppScreen.Main || Bus!=null)throw new Exception("A fresh launch must open the main page without a world");
            PushKey(Key.Enter);PushKey(Key.Enter);PushKey(Key.Key3);PushKey(Key.Enter);
            if(Screen!=AppScreen.Briefing || RouteIndex!=2 || IsLoading)throw new Exception("Briefing started loading the world");
            // Back to the lobby, across to Free drive and left from the first starting point to the last.
            PushKey(Key.Escape);PushKey(Key.Escape);PushKey(Key.Right);PushKey(Key.Right);PushKey(Key.Enter);PushKey(Key.Left);
            if(Screen!=AppScreen.FreeDrive || FreeDrivePlaces.Count!=36 || FreeDrivePlaces[FreeDrivePlace]!="Chek Lap Kok Link" ||
                Bus!=null || Camera!=null || _assetScenes.Count!=0 || _buildingChunks.Count!=0 ||
                FindChildren("*","MeshInstance3D",true,false).Count>0)
                throw new Exception("Expected map-only preview for Chek Lap Kok Link");
            var pose=FreeDrivePose;
            PushKey(Key.Enter);PushKey(Key.Enter);PushKey(Key.Right);PushKey(Key.Escape);
            if(!IsLoading || FreeDrivePose!=pose)throw new Exception("Repeated input changed the requested start");
            int previous=-1;
            while(IsLoading)
            {
                if(LoadingStep.Percent<previous || (Bus!=null && Bus.IsPhysicsProcessing()))throw new Exception("Invalid load order");
                previous=LoadingStep.Percent;
                await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            }
            if(previous!=100 || Menu || !Roaming || Camera==null || Bus==null || !Bus.IsPhysicsProcessing() ||
                Bus.GlobalPosition.DistanceTo(pose.Position)>1 || _buildingChunks.Count==0 ||
                _buildingChunks.Any(c=>c.Instance==null && BuildingDistanceSquared(c.Bounds,pose.Position)<=BuildingLoadRadius*BuildingLoadRadius))
                throw new Exception("First drive did not prepare Chek Lap Kok Link");
            // Unlike self-test worlds, a normal launch releases the road strips before building the arcades.
            if(!GetChildren().OfType<OmniLight3D>().Any(light=>light.LightCullMask==1))
                throw new Exception("Missing arcade lights after loading the first drive");
            for(int i=0;i<3;i++)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            StartupMemory("driving-frame-3");
            GD.Print($"ANTILA_DISTRICT_TEXTURE: Chek Lap Kok Link {(_districtMask==null?"deferred":"resident")}, position {pose.Position}");
            if(Mathf.Sqrt(BuildingDistanceSquared(Map.Bounds,Camera.GlobalPosition))>DistrictViewRadius()+1000 &&
                (_districtMask!=null || _districtRequest!=null))
                throw new Exception("Distant start retained the district texture");
            var bus=Bus;
            // Out of the free drive, over to Bus route and into the second card's service.
            PushKey(Key.Tab);PushKey(Key.Escape);PushKey(Key.Left);PushKey(Key.Left);PushKey(Key.Enter);PushKey(Key.Key2);PushKey(Key.Enter);PushKey(Key.Enter);
            if(Screen!=AppScreen.Driving || HarbourDrive || RouteIndex!=1 || IsLoading || bus!=Bus)
                throw new Exception("Expected a warm switch to the second service");
            if(_districtMask==null || _terrain.GetShaderParameter("surface_mask").As<Texture2D>()!=_districtMask ||
                _districtTiles==null || _terrain.GetShaderParameter("district_tiles").As<Texture2D>()!=_districtTiles ||
                _harbourPaint.GetShaderParameter("district_mask").As<Texture2D>()!=_districtTiles)
                throw new Exception("The second service did not restore the shared district mask");
            // Exercise an approach followed by a jump while a background request is pending.
            var edge=new Vector3(Map.Bounds.End.X+DistrictViewRadius(),0,Map.Bounds.GetCenter().Y);
            var retired=_districtMask;var fine=_districtTiles;
            UpdateDistrictMask(edge+Vector3.Right*1200);
            if(_districtMask!=null || _districtTiles!=null || retired.NativeInstance!=IntPtr.Zero || fine.NativeInstance!=IntPtr.Zero)
                throw new Exception("Distant drive kept the district texture alive");
            UpdateDistrictMask(edge+Vector3.Right*500);
            if(_districtRequest==null && _districtMask==null)throw new Exception("District prefetch did not start");
            UpdateDistrictMask(Camera.GlobalPosition);
            if(_districtRequest!=null || _districtMask==null)throw new Exception("Destination failed to finish district prefetch");
            GD.Print("ANTILA_LOADING_OK: map previews, Chek Lap Kok Link, repeated input, warm service switch, district texture eviction and prefetch");
            QuitGame();
        }
        catch(Exception error){GD.PushError("ANTILA_LOADING_CHECK_FAILED: "+error);QuitGame(1);}
    }
}
