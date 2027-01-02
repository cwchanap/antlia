using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

public partial class Main
{
    private const int ShaTinCentreIndex=SunTinWaiIndex+1;
    private const int FoTanIndex=ShaTinCentreIndex+1;
    private const int UniversityIndex=FoTanIndex+1;
    private const int MaOnShanIndex=UniversityIndex+1;
    private const int DistrictLoopIndex=MaOnShanIndex+1;
    private const int TseungKwanOIndex=DistrictLoopIndex+1;
    private const int HangHauIndex=TseungKwanOIndex+1;
    private const int TiuKengLengIndex=HangHauIndex+1;
    private const int PoLamIndex=TiuKengLengIndex+1;
    private const int SaiKungTownIndex=PoLamIndex+1;
    private const int HkustIndex=SaiKungTownIndex+1;
    private const int PakTamChungIndex=HkustIndex+1;
    private const int PakShaWanIndex=PakTamChungIndex+1;
    private const int TaiPoMarketIndex=PakShaWanIndex+1;
    private const int TaiMeiTukIndex=TaiPoMarketIndex+1;
    private const int TaiWoIndex=TaiMeiTukIndex+1;
    private const int PakShekKokIndex=TaiWoIndex+1;
    private const int KennedyTownIndex=PakShekKokIndex+1;
    private const int NorthPointIndex=KennedyTownIndex+1;
    private const int AberdeenIndex=NorthPointIndex+1;
    private const int StanleyIndex=AberdeenIndex+1;
    private const int PeakRoadIndex=StanleyIndex+1;
    private const int ShekOIndex=PeakRoadIndex+1;
    private const int RouteTwiskIndex=ShekOIndex+1;
    private const int TaiLamIndex=RouteTwiskIndex+1;
    private const int TsingLungTauIndex=TaiLamIndex+1;
    private const int SunnyBayIndex=TsingLungTauIndex+1;
    private const int TuenMunIndex=SunnyBayIndex+1;
    private const int LamTeiIndex=TuenMunIndex+1;
    private const int FerryPierIndex=LamTeiIndex+1;
    private const int ChekLapKokIndex=FerryPierIndex+1;
    private const int LastDistrictIndex=ChekLapKokIndex;
    private static readonly (string Start,string Turn,int Launch)[] DistrictTours={
        ("Sha Tin Centre","Tai Wai",8),("Fo Tan","Sha Tin Wai",5),
        ("University Station","Science Park",4),("Ma On Shan","Shek Mun via Wu Kai Sha",9),
        ("Tai Wai","Wu Kai Sha",6),
        ("Tseung Kwan O","Hang Hau",5),("Hang Hau","Po Lam",5),
        ("Tiu Keng Leng","LOHAS Park via Cross Bay Link",8),("Po Lam","Sau Mau Ping",7),
        ("Sai Kung Town","Ma On Shan",98),("HKUST","Clear Water Bay",202),
        ("Pak Tam Chung","Wong Shek",54),("Pak Sha Wan","Choi Hung",8),
        ("Tai Po Market","Fu Heng",4),("Tai Mei Tuk","Tai Po Centre",5),
        ("Tai Wo","Wo Hop Shek",5),("Pak Shek Kok","Tai Po Market",5),
        ("Kennedy Town","Wah Fu via Victoria Road",4),("North Point","Chai Wan",12),
        ("Aberdeen","Happy Valley",12),("Stanley","Repulse Bay",9),
        ("Stubbs Road","Gough Hill via Peak Road",10),("Chai Wan","Shek O",10),
        ("Route Twisk","Shek Kong",8),("Tai Lam Tunnel","Pat Heung",10),
        ("Tsing Lung Tau","Tsuen Wan",8),("Sunny Bay","Sham Tseng",8),
        ("Tuen Mun","Siu Lam",8),("Lam Tei","Hung Shui Kiu",8),
        ("Tuen Mun Ferry Pier","Lung Kwu Tan",8),("Chek Lap Kok Link","Hong Kong Port",8)
    };
    private readonly List<string[]> _districtReturns=new();
    private readonly Dictionary<string,RoadSpeedRange[]> _districtSpeeds=new(StringComparer.Ordinal);
    private readonly Dictionary<int,byte[]> _districtVerges=new();
    private readonly List<string> _districtApproaches=new();
    private readonly List<(int Upper,int Lower,Vector2 Point)> _districtCrossings=new();
    // A tunnel road is lined from point First to point Last. Outside them it is an ordinary road in the open air.
    private readonly record struct DistrictBore(int First,int Last,string Chinese)
    {
        public bool Lines(int span)=>span>=First && span<Last;
    }
    private readonly Dictionary<int,DistrictBore> _districtBores=new();
    // Point ranges where a surface road crosses an open road below and needs a deck.
    private readonly Dictionary<int,(int First,int Last)[]> _districtBridges=new();
    // Retaining walls of the open cuts: plan x, foot height, plan z.
    private readonly List<(Vector3[] Points,float Top)> _districtWalls=new();
    private Rect2 _districtExtent;
    // Openings in the flat city, where a road runs below it: a plan outline, then the islands of ground in it.
    private readonly List<Vector2[][]> _districtOpenings=new();
    // Parts of the flat city left whole over a road far enough below it: plan outlines.
    private readonly List<Vector2[]> _districtLids=new();
    // What each district's file added to _districtSpeeds and _districtCrossings.
    private readonly Dictionary<string,(System.Range Roads,System.Range Crossings)> _districtParts=new();
    internal bool HasShaTinDistrict=>_districtReturns.Count>=TseungKwanOIndex-ShaTinCentreIndex;
    internal bool HasSaiKung=>_districtReturns.Count>=TaiPoMarketIndex-ShaTinCentreIndex;
    internal bool HasTaiPo=>_districtReturns.Count>=KennedyTownIndex-ShaTinCentreIndex;
    internal bool HasHongKongIsland=>_districtReturns.Count>=RouteTwiskIndex-ShaTinCentreIndex;
    internal bool HasTsuenWanDistrict=>_districtReturns.Count>=TuenMunIndex-ShaTinCentreIndex;
    internal bool HasTuenMun=>_districtReturns.Count==DistrictTours.Length;
    // The original mask is georeferenced. Only the map camera grows with the district.
    internal Rect2 NavigationBounds=>HasShaTinDistrict?HarbourBounds.Merge(_districtExtent.Grow(60)):HarbourBounds;

    internal IEnumerable<Vector2[]> DistrictMapBridges()
    {
        // Clip the GPS casing to the actual overpasses. A single level-one
        // section can extend hundreds of metres beyond a crossing.
        foreach(var group in _districtCrossings.GroupBy(c=>c.Upper))
        {
            var points=HarbourRoads[group.Key].Points.Select(p=>new Vector2(p.X,p.Z)).ToArray();
            int start=-1,end=-1;
            foreach(int near in group.Select(c=>Array.FindIndex(points,p=>p.DistanceSquaredTo(c.Point)<5)).Order())
            {
                if(near<0)throw new InvalidOperationException("Missing district map crossing");
                int low=Math.Max(0,near-4);
                if(start<0 || end<low)
                {
                    if(start>=0)yield return points[start..(end+1)];
                    start=low;
                }
                end=Math.Min(near+4,points.Length-1);
            }
            yield return points[start..(end+1)];
        }
    }

    internal IEnumerable<Vector2[]> DistrictMapCoast()=>_districtCoast;

    private void LoadShaTinDistrict()
    {
        LoadDistrictNetwork("sha-tin-district",TseungKwanOIndex-ShaTinCentreIndex);
        LoadDistrictNetwork("sai-kung",TaiPoMarketIndex-TseungKwanOIndex);
        LoadDistrictNetwork("tai-po",KennedyTownIndex-TaiPoMarketIndex);
        LoadDistrictNetwork("hong-kong-island",RouteTwiskIndex-KennedyTownIndex);
        // The coast of Stanley Peninsula runs another kilometre beyond the last road.
        _districtExtent=_districtExtent.Expand(new(4380,11230));
        // The packages that meet the flat city's own streets come last: their roads are all those from here on.
        _kowloonDistrictRoadStart=HarbourRoads.Count;
        LoadDistrictNetwork(KowloonDistricts,0);
        _tsuenWanRoadStart=HarbourRoads.Count;
        LoadDistrictNetwork(TsuenWanHills,0);
        LoadDistrictNetwork(TsuenWanTown,TuenMunIndex-RouteTwiskIndex);
        LoadDistrictNetwork(TuenMun,LastDistrictIndex-TuenMunIndex+1);
        LoadDistrictLandscape();
    }

    private static string DistrictId(int number)=>(number<0?"-TD_":"TD_")+Math.Abs(number);

    private void LoadDistrictNetwork(string area,int circuits)
    {
        int firstRoad=_districtSpeeds.Count,firstCrossing=_districtCrossings.Count;
        using var document=JsonDocument.Parse(FileAccess.GetFileAsBytes($"res://Data/{area}.json"));
        var data=document.RootElement;
        if(data.GetProperty("metadata").GetProperty("version").GetInt32()!=1 ||
            data.GetProperty("drives").GetArrayLength()!=circuits)
            throw new InvalidOperationException("Unsupported district network "+area);
        if(data.TryGetProperty("profiles",out var profiles))
            foreach(var profile in profiles.EnumerateObject())
                FitHarbourProfile(profile.Name,profile.Value.EnumerateArray().Select(v=>v.GetSingle()).ToArray());
        // Formerly painted on flat ground, these streets now need pavement down to the tunnel mouths.
        if(data.TryGetProperty("approaches",out var approaches))
        foreach(var entry in approaches.EnumerateObject())
        {
            int index=_harbourRoadIndex[entry.Name];
            var road=HarbourRoads[index];
            var points=entry.Value.GetProperty("points");
            if(points.GetArrayLength()!=road.Points.Count)throw new InvalidOperationException("Stale district approach "+entry.Name);
            var path=points.EnumerateArray()
                .Select(p=>new Vector3(p[0].GetSingle(),p[1].GetSingle(),p[2].GetSingle()));
            FitHarbourPath(entry.Name,road.Points.Zip(path).ToDictionary(p=>p.First,p=>p.Second));
            road.Width=entry.Value.GetProperty("width").GetSingle();
            HarbourRoads[index]=road;
            _districtApproaches.Add(entry.Name);
            _districtVerges.Add(index,new byte[road.Points.Count-1]);
        }
        foreach(var road in data.GetProperty("roads").EnumerateArray())
        {
            string id=DistrictId(road.GetProperty("id").GetInt32());
            var points=road.GetProperty("points").EnumerateArray()
                .Select(p=>new Vector3(p[0].GetSingle(),p[1].GetSingle(),p[2].GetSingle())).ToList();
            bool tunnel=road.GetProperty("tunnel").GetBoolean();
            _districtVerges.Add(HarbourRoads.Count,road.GetProperty("verges").EnumerateArray().Select(e=>e.GetByte()).ToArray());
            // Without a covered range the whole tunnel road is lined.
            if(tunnel)
                _districtBores.Add(HarbourRoads.Count,road.TryGetProperty("covered",out var covered)
                    ?new(covered[0].GetInt32(),covered[1].GetInt32(),road.GetProperty("zh").GetString()!)
                    :new(0,points.Count-1,road.GetProperty("zh").GetString()!));
            if(road.TryGetProperty("bridges",out var bridges))
                _districtBridges.Add(HarbourRoads.Count,bridges.EnumerateArray().Select(r=>(r[0].GetInt32(),r[1].GetInt32())).ToArray());
            foreach(var at in points)
                _districtExtent=_districtExtent.Size==Vector2.Zero?new(at.X,at.Z,.1f,.1f):_districtExtent.Expand(new(at.X,at.Z));
            _harbourRoadIndex.Add(id,HarbourRoads.Count);
            HarbourRoads.Add((road.GetProperty("name").GetString()!,tunnel,
                road.GetProperty("deck").GetBoolean(),road.GetProperty("width").GetSingle(),points));
            _travelDirections.Add(id,road.GetProperty("one_way").GetBoolean()?1:0);
            _districtSpeeds.Add(id,ReadSpeedRanges(road.GetProperty("limits"),id));
        }
        // The harbour map uses the original placemark IDs for some of the roads over the bypass.
        bool haveAliases=data.TryGetProperty("retained",out var aliases);
        int CrossingRoad(int number)=>_harbourRoadIndex[haveAliases && aliases.TryGetProperty(number.ToString(),out var key)
            ?key.GetString()!:DistrictId(number)];
        foreach(var row in data.GetProperty("crossings").EnumerateArray())
            _districtCrossings.Add((CrossingRoad(row[0].GetInt32()),CrossingRoad(row[1].GetInt32()),
                new Vector2(row[2].GetSingle(),row[3].GetSingle())));

        foreach(var opening in data.GetProperty("openings").EnumerateArray())
            _districtOpenings.Add(opening.EnumerateArray().Select(ring=>ring.EnumerateArray()
                .Select(p=>new Vector2(p[0].GetSingle(),p[1].GetSingle())).ToArray()).ToArray());
        if(data.TryGetProperty("lids",out var lids))
            foreach(var lid in lids.EnumerateArray())
                _districtLids.Add(lid.EnumerateArray().Select(p=>new Vector2(p[0].GetSingle(),p[1].GetSingle())).ToArray());
        var flush=data.TryGetProperty("flush_walls",out var lowWalls)
            ?lowWalls.EnumerateArray().Select(v=>v.GetInt32()).ToHashSet():new HashSet<int>();
        int wallIndex=0;
        foreach(var wall in data.GetProperty("walls").EnumerateArray())
        {
            var points=wall.EnumerateArray().Select(p=>new Vector3(p[0].GetSingle(),p[2].GetSingle(),p[1].GetSingle())).ToArray();
            // The tables repeat a corner here and there. A wall needs a direction at every step.
            var line=points.Where((p,i)=>i==0 || new Vector2(p.X-points[i-1].X,p.Z-points[i-1].Z).Length()>=.05f).ToArray();
            _districtWalls.Add((line,flush.Contains(wallIndex++)?0:ShaTinWallTop));
        }

        foreach(var drive in data.GetProperty("drives").EnumerateArray())
        {
            var (start,turn,launch)=DistrictTours[_districtReturns.Count];
            string[] Arm(JsonElement arm)=>arm.EnumerateArray().Select(n=>DistrictId(n.GetInt32())).ToArray();
            var outward=Arm(drive[0]);var back=Arm(drive[1]);
            foreach(string signed in outward.Concat(back))
                if(!WithTraffic(signed))throw new InvalidOperationException("Invalid district movement "+signed);
            var there=SourcePath(outward);var returning=SourcePath(back);
            if(there[^1].DistanceTo(returning[0])>=.12f || returning[^1].DistanceTo(there[0])>=.12f)
                throw new InvalidOperationException("Open district tour at "+start);
            // Leave the full bus clear of the starting junction. The return
            // includes the same stretch so the guide closes at the launch.
            there.RemoveRange(0,launch);
            _harbourRoutes.Add(($"{start} → {turn}",there));
            _harbourRouteSources.Add(outward);
            _districtReturns.Add(back);
        }
        _districtParts.Add(area,(firstRoad.._districtSpeeds.Count,firstCrossing.._districtCrossings.Count));
        GD.Print($"ANTILA_DISTRICT: {area}, {_districtSpeeds.Count-firstRoad} sections, {_districtCrossings.Count-firstCrossing} grade separations, {circuits} circuits");
    }

    private FreeDriveGuide BuildDistrictGuide(int drive)
    {
        int i=drive-ShaTinCentreIndex;
        var (start,turn,launch)=DistrictTours[i];
        var (title,points)=_harbourRoutes[drive];
        var back=SourcePath(_districtReturns[i]);
        back.AddRange(SourcePath(_harbourRouteSources[drive]).Skip(1).Take(launch));
        string key=KeyName(FreeDriveShortcuts.Single(s=>s.Drive==drive).Key);
        return new(key,title,points.ToArray(),back.ToArray(),start,turn,"Back to "+start,CabTitle:title.Split(" via ",2)[0]);
    }
}
