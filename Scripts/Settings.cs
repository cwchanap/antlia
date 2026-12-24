using Godot;

// The choices kept between launches. Only a normal launch reads and writes the file, so checks and
// captures always start from the same values.
internal static class Settings
{
    private const string FilePath="user://settings.cfg";
    private static bool _stored;
    public static float Volume=1; // 0–1 of the recorded mix
    public static bool Fullscreen,Cab; // Cab is the camera a drive starts in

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
        Apply();
    }

    public static void Save()
    {
        Apply();
        if(!_stored)return;
        using var file=new ConfigFile();
        file.SetValue("audio","volume",Volume);
        file.SetValue("display","fullscreen",Fullscreen);
        file.SetValue("drive","cab",Cab);
        var error=file.Save(FilePath);
        if(error!=Error.Ok)GD.PushWarning($"Settings were not saved: {error}");
    }

    private static void Apply()
    {
        AudioServer.SetBusVolumeDb(0,Mathf.LinearToDb(Mathf.Max(Volume,.0001f)));
        // Leave a window the player sized or maximized alone unless fullscreen itself changes.
        bool full=DisplayServer.WindowGetMode() is DisplayServer.WindowMode.Fullscreen or DisplayServer.WindowMode.ExclusiveFullscreen;
        if(full!=Fullscreen)DisplayServer.WindowSetMode(Fullscreen?DisplayServer.WindowMode.Fullscreen:DisplayServer.WindowMode.Windowed);
    }
}
