using Godot;
using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

public partial class Main
{
    private const string NorthwestDriveRoutesPath="res://Data/northwest-drive-routes.json";
    private const int NorthwestDriveIndex=8;
    private static readonly (int Index,Key Key,string Start,string Finish,float Metres)[] NorthwestDriveRoutes={
        (NorthwestDriveIndex,Key.N,"Sham Shui Po","Lai Chi Kok",3494.774f),
        (9,Key.B,"Kwai Chung","Mei Foo",5573.343f),
        (10,Key.U,"Tsuen Wan","Kwai Chung",3644.216f),
        (11,Key.O,"Sham Tseng","Tsuen Wan",8386.490f),
    };

    private void LoadNorthwestDriveRoutes(byte[] baseRuntime)
    {
        if(!HasKowloonInfill)return;
        if(!FileAccess.FileExists(NorthwestDriveRoutesPath))
            throw new InvalidOperationException("Missing northwest drive corrections. Replay Tools/import_kowloon_infill.py.");
        using var document=JsonDocument.Parse(FileAccess.GetFileAsBytes(NorthwestDriveRoutesPath));
        var metadata=document.RootElement.GetProperty("metadata");
        var rows=document.RootElement.GetProperty("routes").EnumerateArray().ToArray();
        if(metadata.GetProperty("version").GetInt32()!=1 || rows.Length!=NorthwestDriveRoutes.Length ||
            !string.Equals(metadata.GetProperty("base_runtime_sha256").GetString(),
                Convert.ToHexString(SHA256.HashData(baseRuntime)),StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Northwest drive corrections require their reviewed harbour runtime.");
        for(int i=0;i<rows.Length;i++)
        {
            var row=rows[i];int index=NorthwestDriveRoutes[i].Index;
            var original=_harbourRoutes[index];
            var members=row.GetProperty("source_ids").EnumerateArray().Select(id=>id.GetString()!).ToArray();
            if(row.GetProperty("index").GetInt32()!=index || row.GetProperty("name").GetString()!=original.Name ||
                members.Length<2 || members.Any(id=>string.IsNullOrEmpty(id) ||
                    !_harbourRoadIndex.ContainsKey(id.StartsWith('-')?id[1..]:id)))
                throw new InvalidOperationException("Invalid northwest drive correction at "+original.Name);
            var path=SourcePath(members);
            if(path[0].DistanceTo(original.Points[0])>=.12f || path[^1].DistanceTo(original.Points[^1])>=.12f)
                throw new InvalidOperationException("Northwest drive correction changes the endpoint at "+original.Name);
            _harbourRouteSources[index]=members;
            _harbourRoutes[index]=(original.Name,path);
        }
    }

    private void LoadWestDrive(byte[] baseRuntime)
    {
        if(!HasKowloonInfill)return;
        using var document=JsonDocument.Parse(FileAccess.GetFileAsBytes("res://Data/west-drive-route.json"));
        var root=document.RootElement;
        if(!string.Equals(root.GetProperty("base_runtime_sha256").GetString(),
            Convert.ToHexString(SHA256.HashData(baseRuntime)),StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Rebuild the West Kowloon itinerary with Tools/import_west_drive.py");
        var ids=root.GetProperty("source_ids").EnumerateArray().Select(s=>s.GetString()!).ToArray();
        var points=SourcePath(ids);
        var prior=_harbourRoutes[6].Points;
        if(points[0].DistanceTo(prior[^1])>=.12f || points[^1].DistanceTo(prior[0])>=.12f ||
            !ids.Contains("-TD_107090") || !ids.Contains("-TD_272324") || ids[^1]!="-TD_260907")
            throw new InvalidOperationException("L must follow the northwest carriageway and finish on Austin Road West");
        _harbourRouteSources[6]=ids;
        _harbourRoutes[6]=("Sham Shui Po → Tai Kok Tsui → West Kowloon",points);
    }

    private FreeDriveGuide? BuildNorthwestDriveGuide(int index)
    {
        if(!HasKowloonInfill || index<NorthwestDriveIndex || index>=NorthwestDriveIndex+NorthwestDriveRoutes.Length)return null;
        var details=NorthwestDriveRoutes[index-NorthwestDriveIndex];
        var (name,path)=_harbourRoutes[index];
        return new(details.Key.ToString(),name,path.ToArray(),Array.Empty<Vector3>(),details.Start,details.Finish,
            IsInfill:true);
    }

    private void CheckNorthwestDriveLengths()
    {
        if(!HasKowloonInfill)return;
        foreach(var (index,_,_,_,metres) in NorthwestDriveRoutes)
        {
            var route=_harbourRoutes[index];
            float distance=route.Points.Zip(route.Points.Skip(1),(from,to)=>from.DistanceTo(to)).Sum();
            if(Mathf.Abs(distance-metres)>1)
                throw new InvalidOperationException("Unexpected distance for the corrected drive at "+route.Name);
        }
    }

    private async void RunWestDriveCheck()
    {
        try
        {
            SelfTest=true;
            BeginRoute(0);
            await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
            await CheckHarbourDrives(6);
            int support=CheckSourceDriveLanes(6);
            int clearance=await CheckKowloonInfillClearance(6);
            GD.Print($"ANTILA_WEST_DRIVE_OK: {support} lane and {clearance} body probes");
            QuitGame();
        }
        catch(Exception error){GD.PushError(error.ToString());QuitGame(1);}
    }

    private async void RunNorthwestDriveRoutesCheck()
    {
        try
        {
            CheckNorthwestDriveLengths();
            foreach(var (index,key,_,_,_) in NorthwestDriveRoutes)
            {
                int selected=RouteIndex;
                ShowScreen(AppScreen.FreeDrive);
                using var launch=new InputEventKey {PhysicalKeycode=key,Pressed=true};
                _UnhandledInput(launch);
                var route=_harbourRoutes[index];
                var forward=(route.Points[1]-route.Points[0]).Normalized();
                if(!HarbourDrive || Bus.Position.DistanceTo(route.Points[0])>=3 ||
                    (-Bus.GlobalTransform.Basis.Z).Dot(forward)<.99f ||
                    ActiveFreeDriveGuide is not {} guide || !guide.Outward.SequenceEqual(route.Points))
                    throw new InvalidOperationException("Wrong northwest launch, heading or map trace for "+route.Name);
                int support=CheckSourceDriveLanes(index);
                int clearance=await CheckHarbourBusClearance(route,RouteLaneData(index));
                GD.Print($"ANTILA_NORTHWEST_DRIVE_ROUTE_OK: {key} {route.Name}; {support} lane probes, {clearance} bus clearance probes");
                BeginRoute(selected);
                await CheckHarbourDrives(index);
            }
            QuitGame();
        }
        catch(Exception error){GD.PushError(error.ToString());QuitGame(1);}
    }
}
