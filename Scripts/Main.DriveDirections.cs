using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

public partial class Main
{
    // The legal direction of every road section: 1 along its stored points, -1 against them, 0 both ways.
    // The guided drives, the maps and the road paint read it. RoadMap holds the streets around Nathan Road.
    private readonly Dictionary<string,int> _travelDirections=new(StringComparer.Ordinal);
    private int[]? _roadWays;
    internal int[] RoadWays=>_roadWays??=_harbourRoadIndex.OrderBy(row=>row.Value).Select(row=>_travelDirections[row.Key]).ToArray(); // by index into HarbourRoads
    // The immutable harbour and district packages are also used to rebuild the meshes.
    // Bind their exact signed sequences to the surveyed travel order before creating guides.
    private readonly Dictionary<string,string[][]> _directedPaths=new(StringComparer.Ordinal);

    // True for a known section that the traffic may take in this direction. A minus sign runs against its points.
    private bool WithTraffic(string signed)=>
        _travelDirections.TryGetValue(signed.TrimStart('-'),out int way) && way!=(signed.StartsWith('-')?1:-1);

    private string[][] DirectedPaths(string[] source)
    {
        if(!_hasNativeWaterfrontDirections)return new[]{source};
        if(!_directedPaths.TryGetValue(string.Join(' ',source),out var arms) || arms.Length==0)
            throw new InvalidOperationException("Missing signed itinerary. Rebuild Tools/import_drive_directions.py: "+source[0]);
        foreach(var path in arms)
        {
            if(path.Length==0)throw new InvalidOperationException("Empty directed path");
            foreach(var id in path)
                if(!WithTraffic(id))throw new InvalidOperationException("Unsurveyed or wrong-way road: "+id);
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

    // The side streets as the government stores them. Checks compare the paint and the lights with these lines,
    // not with the joined streets that both were built from.
    private List<(string Name,Vector3[] Points,int Way)>? _sourceSideStreets;
    private List<(string Name,Vector3[] Points,int Way)> SourceSideStreets()
    {
        if(_sourceSideStreets!=null)return _sourceSideStreets;
        using var roads=JsonDocument.Parse(FileAccess.GetFileAsBytes("res://Data/nathan-road.json"));
        using var directions=JsonDocument.Parse(FileAccess.GetFileAsBytes("res://Data/drive-directions.json"));
        return _sourceSideStreets=roads.RootElement.GetProperty("side_roads").EnumerateArray()
            .Zip(directions.RootElement.GetProperty("nathan_side_roads").EnumerateArray(),(road,way)=>(road.GetProperty("name").GetString()!,
                road.GetProperty("points").EnumerateArray().Select(p=>new Vector3(p[0].GetSingle(),0,p[1].GetSingle())).ToArray(),way.GetInt32())).ToList();
    }

    // Every government section with one-way traffic that is not raised, in the direction of travel. Open means that no
    // part of it is covered.
    internal IEnumerable<(Vector2[] Line,bool Open)> OneWaySections()
    {
        static Vector2[] Travel(IEnumerable<Vector3> points,int way)=>(way>0?points:points.Reverse()).Select(p=>new Vector2(p.X,p.Z)).ToArray();
        var covered=HarbourMapCoverage().Where(row=>row.Covered.Any(c=>c)).Select(row=>row.RoadIndex).ToHashSet();
        for(int i=0;i<HarbourRoads.Count;i++)
            if(RoadWays[i]!=0 && !HarbourRoads[i].Elevated && !ClosedToDrivers(i))yield return (Travel(HarbourRoads[i].Points,RoadWays[i]),!HarbourRoads[i].Tunnel && !covered.Contains(i));
        foreach(var (_,points,way) in SourceSideStreets())
            if(way!=0)yield return (Travel(points,way),true);
    }

    // Which way the traffic of a street runs at a point: 1 along forward, -1 against it, 0 both ways.
    // Of the government lines that pass on either side, the nearest one counts.
    private int SourceWay(string street,Vector3 at,Vector3 forward)
    {
        var (nearest,result)=(float.MaxValue,0);
        foreach(var (_,points,way) in SourceSideStreets().Where(line=>line.Name==street))
            for(int i=1;i<points.Length;i++)
            {
                var span=points[i]-points[i-1];
                if(Mathf.Abs(span.Normalized().Dot(forward))<.96f)continue;
                float t=(at-points[i-1]).Dot(forward)/span.Dot(forward);
                float across=(points[i-1]+span*t-at).Length();
                if(t<-.0001f || t>1.0001f || across>=nearest)continue;
                (nearest,result)=(across,span.Dot(forward)>0?way:-way);
            }
        return nearest<float.MaxValue?result:throw new InvalidOperationException($"No line of {street} at {at}");
    }

    // Every road needs a legal direction, and the joined streets around Nathan Road must keep theirs.
    private void CheckRoadDirections()
    {
        void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        foreach(var id in _harbourRoadIndex.Keys)Check(_travelDirections.ContainsKey(id),"No legal direction for "+id);
        Check(_harbourRoadIndex.Values.Order().SequenceEqual(Enumerable.Range(0,HarbourRoads.Count)),"every road needs one section number");
        Check(Map.SideRoads.All(road=>road.Ways.Count==road.Points.Count-1),"every span of a side street needs a direction");
        // Where a street's one-way traffic goes, over all of its length.
        static Vector3 Travel(IEnumerable<(List<Vector3> Points,Func<int,int> Way)> lines)=>lines.Aggregate(Vector3.Zero,(sum,line)=>
            sum+line.Points.Zip(line.Points.Skip(1)).Select((span,i)=>(span.Second-span.First)*line.Way(i)).Aggregate(Vector3.Zero,(a,b)=>a+b));
        Vector3 Side(string name)=>Travel(Map.SideRoads.Where(road=>road.Name==name).Select(road=>(road.Points,(Func<int,int>)(i=>road.Ways[i]))));
        Vector3 Harbour(string name)=>Travel(_harbourRoadIndex.Where(row=>HarbourRoads[row.Value].Name==name)
            .Select(row=>(HarbourRoads[row.Value].Points,(Func<int,int>)(_=>_travelDirections[row.Key]))));
        Check(Side("HAIPHONG ROAD").X>300 && Side("PARKES STREET").Z<-200,"Haiphong Road runs east and Parkes Street north");
        Check(Harbour("SHANGHAI STREET").Z>1500 && Harbour("RECLAMATION STREET").Z<-1000,"Shanghai Street runs south and Reclamation Street north");
        GD.Print($"ANTILA_ROAD_DIRECTIONS_OK: {_travelDirections.Count} sections, {_travelDirections.Values.Count(way=>way!=0)} one-way; "+
            $"{Map.SideRoads.Count} side streets, {Map.SideRoads.Count(road=>road.Ways.Any(way=>way!=0))} with one-way traffic");
    }
}
