using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

public partial class Main
{
    // The immutable harbour and district packages are also used to rebuild the meshes.
    // Bind their exact signed sequences to the surveyed travel order before creating guides.
    private readonly Dictionary<string,int> _travelDirections=new(StringComparer.Ordinal);
    private readonly Dictionary<string,string[][]> _directedPaths=new(StringComparer.Ordinal);

    private string[][] DirectedPaths(string[] source)
    {
        if(!_hasNativeWaterfrontDirections)return new[]{source};
        if(!_directedPaths.TryGetValue(string.Join(' ',source),out var arms) || arms.Length==0)
            throw new InvalidOperationException("Missing signed itinerary. Rebuild Tools/import_drive_directions.py: "+source[0]);
        foreach(var path in arms)
        {
            if(path.Length==0)throw new InvalidOperationException("Empty directed path");
            foreach(var id in path)
                if(!_travelDirections.TryGetValue(id.TrimStart('-'),out int direction) ||
                    direction!=0 && (id.StartsWith('-')?-1:1)!=direction)
                    throw new InvalidOperationException("Unsurveyed or wrong-way road: "+id);
        }
        return arms;
    }

    private void BindAreaDrives()
    {
        foreach(var (name,_,paths) in _kowloonAreas)
        {
            if(name==BeaconHillAreaName)_beaconHillConnections=paths;
            if(name==ShamShuiPoLocalAreaName)_hingWahLink=paths.Single(path=>path.Contains("-TD_9659"));
        }
        LoadChingCheungDrive();
        if(HasChingCheungDrive!=(_chingCheungDeckIds.Count>0))
            throw new InvalidOperationException("Ching Cheung Road requires both its signed route and modeled decks");
    }

    private void LoadDriveDirections()
    {
        if(!_hasNativeWaterfrontDirections)return;
        using var data=JsonDocument.Parse(FileAccess.GetFileAsBytes("res://Data/drive-directions.json"));
        foreach(var row in data.RootElement.GetProperty("directions").EnumerateObject())
            _travelDirections.Add(row.Name,row.Value.GetInt32());
        foreach(var row in data.RootElement.GetProperty("paths").EnumerateObject())
            _directedPaths.Add(row.Name,row.Value.Deserialize<string[][]>()!);

        for(int i=0;i<_harbourRoutes.Count;i++)
        {
            var ids=DirectedPaths(_harbourRouteSources[i]).Single();
            string original=_harbourRoutes[i].Name;
            string name=i switch
            {
                0 or 1 or 2 or 3 or 4 or 6 or 8 or 17 or 18 or 20 or 21 or 22=>original,
                25=>"Choi Wan → Choi Hung via New Clear Water Bay Road",
                _=>string.Join(" → ",original.Split(" → ").Reverse())
            };
            _harbourRouteSources[i]=ids;
            _harbourRoutes[i]=(name,SourcePath(ids));
        }
        _kwunTongReturnSourceIds=DirectedPaths(_kwunTongReturnSourceIds).Single();
        for(int i=0;i<_kowloonAreas.Count;i++)
        {
            var (name,roads,connections)=_kowloonAreas[i];
            var arms=connections.SelectMany(DirectedPaths).ToArray();
            foreach(var arm in arms)SourcePath(arm);
            _kowloonAreas[i]=(name,roads,arms);
        }
        foreach(var key in _kowloonAreaPhysicalPaths.ToArray())
        {
            string signed=string.Join(' ',DirectedPaths(key.Split(' ')).Single());
            if(key==signed)continue;
            _kowloonAreaPhysicalPaths.Remove(key);
            if(!_kowloonAreaPhysicalPaths.Add(signed))throw new InvalidOperationException("Duplicate directed drive "+signed);
            // An authored steering line belongs only to its original movement.
            _kowloonAreaDriveGuides.Remove(key);
            _kowloonAreaLeftLaneExits.Remove(key);
        }
        // The northbound Lin Cheung turn uses the western approach. Drive the
        // other side of the depressed junction separately up to the turn ban.
        var austinArm=_kowloonAreas.SelectMany(area=>area.Connections).Single(path=>path.Contains("-TD_260906"));
        _kowloonAreaPhysicalPaths.Add(string.Join(' ',austinArm));
        GD.Print($"ANTILA_DIRECTED_PATHS: {_travelDirections.Count} surveyed sections, {_kowloonAreas.Sum(a=>a.Connections.Length)} directed arms");
    }
}
