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
    private static readonly (string Start,string Turn,int Launch)[] DistrictTours={
        ("Sha Tin Centre","Tai Wai",8),("Fo Tan","Sha Tin Wai",5),
        ("University Station","Science Park",4),("Ma On Shan","Shek Mun via Wu Kai Sha",9),
        ("Tai Wai","Wu Kai Sha",6)
    };
    private readonly List<string[]> _districtReturns=new();
    private readonly Dictionary<string,RoadSpeedRange[]> _districtSpeeds=new(StringComparer.Ordinal);
    private readonly Dictionary<int,byte[]> _districtVerges=new();
    private readonly List<(int Upper,int Lower,Vector2 Point)> _districtCrossings=new();
    private Vector2[] _districtShore=Array.Empty<Vector2>();
    private Vector2 _districtNorthEast;
    internal bool HasShaTinDistrict=>_districtReturns.Count==DistrictTours.Length;
    // The original mask is georeferenced. Only the map camera grows with the district.
    internal Rect2 NavigationBounds=>HasShaTinDistrict?HarbourBounds.Merge(new(-1600,-16000,9800,9000)):HarbourBounds;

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
                if(near<0)throw new InvalidOperationException("Missing Sha Tin map crossing");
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

    // Drop the straight clipping edges along the outer survey rectangle.
    internal IEnumerable<Vector2[]> DistrictMapCoast()
    {
        int start=0;
        for(int i=1;i<_districtShore.Length;i++)
        {
            var a=_districtShore[i-1];var b=_districtShore[i];
            if(!(a.X==_districtNorthEast.X && b.X==a.X || a.Y==_districtNorthEast.Y && b.Y==a.Y))continue;
            if(i-start>=2)yield return _districtShore[start..i];
            start=i;
        }
        if(_districtShore.Length-start>=2)yield return _districtShore[start..];
    }

    private void LoadShaTinDistrict()
    {
        using var document=JsonDocument.Parse(FileAccess.GetFileAsBytes("res://Data/sha-tin-district.json"));
        var data=document.RootElement;
        if(data.GetProperty("metadata").GetProperty("version").GetInt32()!=1 ||
            data.GetProperty("drives").GetArrayLength()!=DistrictTours.Length)
            throw new InvalidOperationException("Unsupported Sha Tin District network");
        static string Id(int number)=>(number<0?"-TD_":"TD_")+Math.Abs(number);
        foreach(var road in data.GetProperty("roads").EnumerateArray())
        {
            string id=Id(road.GetProperty("id").GetInt32());
            var points=road.GetProperty("points").EnumerateArray()
                .Select(p=>new Vector3(p[0].GetSingle(),p[1].GetSingle(),p[2].GetSingle())).ToList();
            _districtVerges.Add(HarbourRoads.Count,road.GetProperty("verges").EnumerateArray().Select(e=>e.GetByte()).ToArray());
            _harbourRoadIndex.Add(id,HarbourRoads.Count);
            HarbourRoads.Add((road.GetProperty("name").GetString()!,road.GetProperty("tunnel").GetBoolean(),
                road.GetProperty("deck").GetBoolean(),road.GetProperty("width").GetSingle(),points));
            _travelDirections.Add(id,road.GetProperty("one_way").GetBoolean()?1:0);
            _districtSpeeds.Add(id,ReadSpeedRanges(road.GetProperty("limits"),id));
        }
        foreach(var row in data.GetProperty("crossings").EnumerateArray())
            _districtCrossings.Add((_harbourRoadIndex[Id(row[0].GetInt32())],_harbourRoadIndex[Id(row[1].GetInt32())],
                new Vector2(row[2].GetSingle(),row[3].GetSingle())));

        foreach(var drive in data.GetProperty("drives").EnumerateArray())
        {
            var (start,turn,launch)=DistrictTours[_districtReturns.Count];
            string[] Arm(JsonElement arm)=>arm.EnumerateArray().Select(n=>Id(n.GetInt32())).ToArray();
            var outward=Arm(drive[0]);var back=Arm(drive[1]);
            foreach(string signed in outward.Concat(back))
                if(!_travelDirections.TryGetValue(signed.TrimStart('-'),out int direction) ||
                    direction!=0 && direction!=(signed.StartsWith('-')?-1:1))
                    throw new InvalidOperationException("Invalid Sha Tin District movement "+signed);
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
        using var land=JsonDocument.Parse(FileAccess.GetFileAsBytes("res://Data/sha-tin-district-landscape.json"));
        var bounds=land.RootElement.GetProperty("metadata").GetProperty("bounds_m");
        _districtNorthEast=new(bounds[2].GetSingle(),bounds[1].GetSingle());
        // Both the map and the water mesh need the last bank segment.
        var river=land.RootElement.GetProperty("river");
        _districtShore=river.EnumerateArray().Append(river[0])
            .Select(p=>new Vector2(p[0].GetSingle(),p[1].GetSingle())).ToArray();
        GD.Print($"ANTILA_SHA_TIN_DISTRICT: {_districtSpeeds.Count} sections, {_districtCrossings.Count} grade separations, {_districtReturns.Count} circuits");
    }

    private FreeDriveGuide BuildDistrictGuide(int drive)
    {
        int i=drive-ShaTinCentreIndex;
        var (start,turn,launch)=DistrictTours[i];
        var (title,points)=_harbourRoutes[drive];
        var back=SourcePath(_districtReturns[i]);
        back.AddRange(SourcePath(_harbourRouteSources[drive][0]).Skip(1).Take(launch));
        return new($"F{5+i}",title,points.ToArray(),back.ToArray(),start,turn,"Back to "+start,CabTitle:title);
    }
}
