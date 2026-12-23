using Godot;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

public partial class Main
{
    private static RestartLog? _restartLog;
    private static int _restartCycle, _restartMeshes, _restartShapes;

    private partial class RestartLog : Logger
    {
        public int Errors;
        public override void _LogError(string function,string file,int line,string code,string rationale,
            bool editorNotify,int errorType,Godot.Collections.Array<ScriptBacktrace> scriptBacktraces)
        {
            if(errorType!=(int)ErrorType.Warning)Interlocked.Increment(ref Errors);
        }
    }

    private async Task CheckRestart()
    {
        if(_restartCycle==0)BeginRoute(0); // every reload resumes this service, so compare from the same start
        int meshes,shapes,detailed;var original=Bus.Position;bool priorStreamingCheck=_buildingStreamingCheck;_buildingStreamingCheck=true;
        try
        {
            PrepareWorldAt(original);
            meshes=_city.FindChildren("*","MeshInstance3D",true,false).Count;
            shapes=_city.FindChildren("*","CollisionShape3D",true,false).Count;
            detailed=_buildingChunks.Count(c=>c.Instance!=null);
            if(_buildingChunks.Count<3170 || _buildingChunks.Any(c=>!GodotObject.IsInstanceValid(c.Proxy) || c.Proxy.Visible!=(c.Instance==null)) ||
                _buildingChunks.Select(c=>c.Proxy.GetInstanceId()).Distinct().Count()!=_buildingChunks.Count || detailed>=1000)
                throw new Exception($"Restart building residency invalid: {_buildingChunks.Count} manifest chunks, {detailed} detailed chunks");
        }
        finally { _buildingStreamingCheck=priorStreamingCheck; }
        if(_restartLog==null)
        {
            _restartLog=new RestartLog();OS.AddLogger(_restartLog);
            _restartMeshes=meshes;_restartShapes=shapes;
        }
        if(Volatile.Read(ref _restartLog.Errors)>0)
            throw new Exception($"Restart emitted {_restartLog.Errors} engine errors on cycle {_restartCycle}");
        if(meshes!=_restartMeshes || shapes!=_restartShapes || Complete || Paused || MapOpen || HarbourDrive ||
            StopIndex!=0 || Passengers!=0 || Bus.DoorsOpen || Bus.Reverse || !Bus.IsPhysicsProcessing() ||
            Mathf.Abs(Route.Stops[0].Distance-TrackRoute().Distance-33)>3)throw new Exception("Restart did not restore the service and world state");
        await CheckBuildings();
        if(_restartCycle==0)await CheckPocketGardenRendering();
        if(DisplayServer.GetName()!="headless")
        {
            RenderingServer.ForceDraw(false);
            string folder=ProjectSettings.GlobalizePath("res://evidence/restart-check");
            DirAccess.MakeDirRecursiveAbsolute(folder);
            using var image=GetViewport().GetTexture().GetImage();
            if(image.SavePng($"{folder}/restart-{_restartCycle}.png")!=Error.Ok)throw new Exception("Restart capture failed");
        }
        if(Volatile.Read(ref _restartLog.Errors)>0)throw new Exception("Restart world validation emitted engine errors");
        GD.Print($"ANTILA_RESTART_STATE_OK: cycle {_restartCycle}; {meshes} meshes / {shapes} collision shapes; {detailed}/{_buildingChunks.Count} building chunks detailed; service ready");
        if(_restartCycle==9)
        {
            OS.RemoveLogger(_restartLog);_restartLog.Dispose();_restartLog=null;
            GD.Print("ANTILA_RESTART_CHECKS_OK: 9 reloads after closing a paused map, island drive, northwest drive, Kwai Chung drive, Tsuen Wan drive, west coast drive, east Kowloon drive, Wong Tai Sin drive and completed service; no engine errors");
            if(OS.GetCmdlineUserArgs().Contains("--restart-capture")){CaptureEastKowloon();return;}
            QuitGame();return;
        }
        if(_restartCycle==0)
        {
            _UnhandledInput(new InputEventAction {Action="pause",Pressed=true});
            _UnhandledInput(new InputEventAction {Action="map",Pressed=true});
            if(!MapOpen || !Paused)throw new Exception("Restart setup did not open the map from pause");
            // The GPS consumes driving actions while open. Escape closes it
            // and restores the pause that was active before opening the map.
            _UnhandledInput(new InputEventAction {Action="pause",Pressed=true});
            if(MapOpen || !Paused || Bus.IsPhysicsProcessing())throw new Exception("Closing the GPS lost the paused state");
        }
        else if(_restartCycle==1)StartHarbourDrive(3);
        else if(_restartCycle==2)StartHarbourDrive(8);
        else if(_restartCycle==3)StartHarbourDrive(9);
        else if(_restartCycle==4)StartHarbourDrive(10);
        else if(_restartCycle==5)StartHarbourDrive(11);
        else if(_restartCycle==6)StartHarbourDrive(12);
        else if(_restartCycle==7)StartHarbourDrive(13);
        else
        {
            foreach(var stop in Route.Stops)
            {
                PlaceOnRoute(stop.Distance,stop.Lane);
                Bus.ToggleDoors();AdvanceService(4);
            }
            if(!Complete || Passengers!=Route.TotalPassengers)throw new Exception("Restart completion setup failed");
        }
        _restartCycle++;
        var tree=GetTree();
        _UnhandledInput(new InputEventAction {Action="restart",Pressed=true});
        if(tree.CurrentScene==this)throw new Exception($"Restart input did not reload the scene on cycle {_restartCycle}");
    }
}
