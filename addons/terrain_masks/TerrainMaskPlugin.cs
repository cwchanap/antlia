#if TOOLS
using Godot;
using System.Linq;

[Tool]
public partial class TerrainMaskPlugin : EditorPlugin
{
    private TerrainMaskImporter _importer=null!;
    private static readonly string[] Masks=[Main.DistrictMaskPath,Main.HarbourPagesPath,Main.ParkMaskPath];

    private bool NeedsImport(string path)
    {
        using var config=new ConfigFile();
        return config.Load(path+".import")==Error.Ok &&
            (!config.GetValue("remap","valid",true).AsBool() ||
             config.GetValue("remap","importer_version",0).AsInt32()!=_importer._GetFormatVersion());
    }

    public override void _EnterTree()
    {
        _importer=new TerrainMaskImporter();
        AddImportPlugin(_importer);
        // When the digest stays the same, Godot can keep a failed import
        // after a DVC repair, or an old layout after a plugin upgrade.
        // Recheck once after the first scan, before requesting any work.
        if(Masks.Any(NeedsImport))
            EditorInterface.Singleton.GetResourceFilesystem().Connect(EditorFileSystem.SignalName.FilesystemChanged,
                Callable.From(RefreshImports),(uint)ConnectFlags.OneShot);
    }

    private void RefreshImports()
    {
        var pending=Masks.Where(NeedsImport).ToArray();
        if(pending.Length>0)EditorInterface.Singleton.GetResourceFilesystem().ReimportFiles(pending);
    }

    public override void _ExitTree()
    {
        RemoveImportPlugin(_importer);
        _importer.Dispose();
    }
}
#endif
