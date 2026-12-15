using Godot;
using System;

public partial class Main
{
    private bool _profileStartup;

    // These counters overlap. In particular a working set can include driver allocations.
    private void StartupMemory(string stage)
    {
        if(!_profileStartup)return;
        const double mib=1024*1024;
        using var process=System.Diagnostics.Process.GetCurrentProcess();
        double rss=process.WorkingSet64/mib,managed=GC.GetTotalMemory(false)/mib,godot=OS.GetStaticMemoryUsage()/mib;
        GD.Print(FormattableString.Invariant($"ANTILA_MEMORY {stage}: rss={rss:F1} managed={managed:F1} godot={godot:F1} MiB nodes={GetTree().GetNodeCount()}"));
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
