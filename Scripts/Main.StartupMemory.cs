using Godot;
using System;
using System.Linq;
using System.Runtime.InteropServices;

public partial class Main
{
    private bool _profileStartup;

    // Darwin's sys/resource.h, struct rusage_info_v4. Pass the full output
    // buffer even though we need just these two byte counters.
    [StructLayout(LayoutKind.Explicit,Size=296)]
    private struct MacUsage
    {
        [FieldOffset(72)] public ulong PhysicalFootprint;
        [FieldOffset(240)] public ulong LifetimeMaxPhysicalFootprint;
    }

    [DllImport("/usr/lib/libproc.dylib",EntryPoint="proc_pid_rusage",SetLastError=true)]
    private static extern int ReadMacUsage(int pid,int flavor,out MacUsage usage);

    // These counters overlap. In particular a working set can include driver allocations.
    private void StartupMemory(string stage)
    {
        if(_profileStartup)ReportMemory(stage);
    }

    private (double Rss,double? Footprint) ReportMemory(string stage)
    {
        const double mib=1024*1024;
        using var process=System.Diagnostics.Process.GetCurrentProcess();
        double rss=process.WorkingSet64/mib,managed=GC.GetTotalMemory(false)/mib,godot=OS.GetStaticMemoryUsage()/mib;
        double? footprint=null;
        string extra="";
        if(OperatingSystem.IsMacOS())
        {
            const int rusageInfoV4=4;
            if(ReadMacUsage(process.Id,rusageInfoV4,out var usage)==0)
            {
                footprint=usage.PhysicalFootprint/mib;
                extra=FormattableString.Invariant($" footprint_mib={footprint:F1} peak_footprint_mib={usage.LifetimeMaxPhysicalFootprint/mib:F1}");
            }
            else extra=$" footprint_unavailable_errno={Marshal.GetLastPInvokeError()}";
        }
        else if(OperatingSystem.IsLinux() || OperatingSystem.IsWindows())
            extra=FormattableString.Invariant($" peak_rss_mib={process.PeakWorkingSet64/mib:F1}");
        GD.Print(FormattableString.Invariant($"ANTILA_MEMORY {stage}: rss={rss:F1} managed={managed:F1} godot={godot:F1} MiB nodes={GetTree().GetNodeCount()}{extra}"));
        return (rss,footprint);
    }

    private async void MeasureDriveMemory()
    {
        try
        {
            bool native=DisplayServer.GetName()!="headless";
            bool manual=native && !RenderingServer.RenderLoopEnabled;
            void Press(Key key)
            {
                using var e=new InputEventKey {Keycode=key,PhysicalKeycode=key,Pressed=true};
                _UnhandledInput(e);
            }
            void Draw(){if(manual)RenderingServer.ForceDraw(false);}
            SetProcessUnhandledInput(false);
            GD.Print($"ANTILA_DRIVE_PROFILE: {OS.GetName()} {RenderingServer.GetVideoAdapterName()} window={GetWindow().Size} draws={(!native?"headless":manual?"scheduled":"all")}");
            for(int i=0;i<4;i++){await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);Draw();}
            ReportMemory("menu");
            (double Rss,double? Footprint) first=default,last=default;
            for(int visit=1;visit<=5;visit++)
            {
                bool distant=visit%2==1;
                string place=distant?"Tai Wai":"Tsim Sha Tsui";
                if(visit>1){Press(Key.Tab);await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);}
                else ShowScreen(AppScreen.FreeDrive);
                for(int i=0;i<FreeDrivePlaces.Count && FreeDrivePlaces[FreeDrivePlace]!=place;i++)
                    Press(distant?Key.Left:Key.Right);
                await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                if(Screen!=AppScreen.FreeDrive || FreeDrivePlaces[FreeDrivePlace]!=place)throw new Exception($"Could not select {place}");
                Press(Key.Enter);
                while(IsLoading)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                if(!Roaming || Menu || Bus==null || !Bus.IsPhysicsProcessing())throw new Exception($"Could not start {place}");
                Bus.AutomaticTest=true;Bus.TestThrottle=1;Bus.TestBrake=0;
                for(int tick=1;tick<=240;tick++)
                {
                    await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                    if(tick==160){Bus.TestThrottle=0;Bus.TestBrake=1;}
                    if(tick is not (60 or 240))continue;
                    Draw();
                    string stage=$"visit-{visit}-{tick}";
                    last=ReportMemory(stage);
                    if(!native)continue;
                    double MiB(RenderingServer.RenderingInfo info)=>RenderingServer.GetRenderingInfo(info)/1048576.0;
                    double textures=MiB(RenderingServer.RenderingInfo.TextureMemUsed),buffers=MiB(RenderingServer.RenderingInfo.BufferMemUsed);
                    var calls=RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame);
                    var primitives=RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalPrimitivesInFrame);
                    GD.Print(FormattableString.Invariant($"ANTILA_DRIVE_RENDER {stage}: textures={textures:F1} buffers={buffers:F1} MiB calls={calls} primitives={primitives}"));
                }
                Bus.TestBrake=0;
                if(Bus.Collisions!=0 || TripDistance is <7 or >9 || Bus.Kmh>.01f)
                    throw new Exception($"Unexpected driving state at {place}. Use --fixed-fps 60 for this test.");
                if(visit==1)first=last;
                int chunks=_buildingChunks.Count(c=>c.Instance!=null),pending=_buildingChunks.Count(c=>c.Pending!=null);
                int visuals=_visuals.Cells.Count(c=>c.Live!=null),roads=_roads.Cells.Count(c=>c.Live!=null);
                double resources=Performance.GetMonitor(Performance.Monitor.ObjectResourceCount),orphans=Performance.GetMonitor(Performance.Monitor.ObjectOrphanNodeCount);
                GD.Print(FormattableString.Invariant($"ANTILA_DRIVE_VISIT {visit}: {place} metres={TripDistance:F2} contacts={Bus.Collisions} chunks={chunks} pending={pending} visuals={visuals} roads={roads} district={_districtMask!=null} resources={resources} orphans={orphans}"));
            }
            string physical=last.Footprint-first.Footprint is double change?FormattableString.Invariant($" footprint_delta_mib={change:F1}"):"";
            GD.Print(FormattableString.Invariant($"ANTILA_DRIVE_MEMORY_OK: 5 visits, first to last Tai Wai rss_delta_mib={last.Rss-first.Rss:F1}{physical}"));
            QuitGame();
        }
        catch(Exception error){GD.PushError("ANTILA_DRIVE_MEMORY_FAILED: "+error);QuitGame(1);}
    }

    private async void MeasureMenuMemory()
    {
        try
        {
            bool native=DisplayServer.GetName()!="headless";
            SetProcessUnhandledInput(false);
            // Sample early frames, then allow fast GPUs a few more seconds to settle.
            for(int i=0;i<3;i++)
                await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            StartupMemory("menu-frame-3");
            ulong until=native?Time.GetTicksMsec()+5000:0;
            for(int i=3;i<12 || Time.GetTicksMsec()<until;i++)
                await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            StartupMemory("menu");
            if(native)
            {
                double MiB(RenderingServer.RenderingInfo info)=>RenderingServer.GetRenderingInfo(info)/1048576.0;
                double textures=MiB(RenderingServer.RenderingInfo.TextureMemUsed),buffers=MiB(RenderingServer.RenderingInfo.BufferMemUsed);
                GD.Print(FormattableString.Invariant($"ANTILA_RENDER_MEMORY: textures={textures:F1} buffers={buffers:F1} MiB window={GetWindow().Size}"));
            }
            // A diagnostic collection separates temporary loading allocations from live state.
            GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            StartupMemory("menu-after-gc");
            QuitGame();
        }
        catch(Exception error){GD.PushError(error.ToString());QuitGame(1);}
    }
}
