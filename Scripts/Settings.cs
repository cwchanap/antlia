using Godot;

// The choices kept between launches. Only a normal launch reads and writes the file, so checks and
// captures always start from the same values.
internal static class Settings
{
    private const string FilePath="user://settings.cfg";
    private static bool _stored,_launched;
    public static float Volume=1; // 0–1 of the recorded mix
    public static bool Fullscreen,Cab; // Cab is the camera a drive starts in
    public static bool WindowFullscreen=>DisplayServer.WindowGetMode() is DisplayServer.WindowMode.Fullscreen or DisplayServer.WindowMode.ExclusiveFullscreen;

    public static void Load(bool stored)
    {
        _stored=stored;Volume=1;Fullscreen=Cab=false;
        using var file=new ConfigFile();
        if(stored && file.Load(FilePath)==Error.Ok)
        {
            Volume=Mathf.Clamp(file.GetValue("audio","volume",1f).AsSingle(),0,1);
            Fullscreen=file.GetValue("display","fullscreen",false).AsBool();
            Cab=file.GetValue("drive","cab",false).AsBool();
        }
        ApplyVolume();
        // Only at launch: a restart comes through here again and must leave the window as the player has it.
        if(!_launched && Fullscreen)DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen);
        _launched=true;
    }

    public static void SetFullscreen(bool on)
    {
        Fullscreen=on;
        DisplayServer.WindowSetMode(on?DisplayServer.WindowMode.Fullscreen:DisplayServer.WindowMode.Windowed);
        Write();
    }

    // The window may have changed through the OS since the switch was used, so keep the mode it is in.
    public static void Save(){Fullscreen=WindowFullscreen;Write();}

    private static void Write()
    {
        ApplyVolume();
        if(!_stored)return;
        using var file=new ConfigFile();
        file.SetValue("audio","volume",Volume);
        file.SetValue("display","fullscreen",Fullscreen);
        file.SetValue("drive","cab",Cab);
        var error=file.Save(FilePath);
        if(error!=Error.Ok)GD.PushWarning($"Settings were not saved: {error}");
    }

    private static void ApplyVolume()=>AudioServer.SetBusVolumeDb(0,Mathf.LinearToDb(Mathf.Max(Volume,.0001f)));
}
