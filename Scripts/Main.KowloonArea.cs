using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

public partial class Main
{
    private const string KowloonAreaRoadPath="res://Data/kowloon-area-roads.json";
    private const string KowloonAreaTerrainPath="res://Data/kowloon-area-terrain.json";
    private readonly List<(string Name,string[] SourceIds,string[][] Connections)> _kowloonAreas=new();
    private readonly HashSet<string> _kowloonAreaDeckIds=new(StringComparer.Ordinal);
    private readonly HashSet<string> _chingCheungDeckIds=new(StringComparer.Ordinal);
    private readonly HashSet<string> _soUkTaiPoDeckIds=new(StringComparer.Ordinal);
    private readonly HashSet<string> _chingCheungModelDeckIds=new(StringComparer.Ordinal);
    private readonly HashSet<string> _chingCheungModelJunctions=new(StringComparer.Ordinal);
    private readonly Dictionary<int,(string Name,bool Tunnel,bool Elevated,float Width,List<Vector3> Points)> _chingCheungPriorRoads=new();
    private string? _chingCheungProfileName;
    private readonly HashSet<int> _kowloonAreaReprofiledIndexes=new();
    private readonly Dictionary<int,Vector2[][]> _kowloonAreaAsphaltBoundaries=new();
    private readonly HashSet<string> _kowloonAreaPhysicalPaths=new(StringComparer.Ordinal);
    private readonly Dictionary<string,List<Vector3>> _kowloonAreaDriveGuides=new(StringComparer.Ordinal);
    private sealed record KowloonAreaLeftLaneExit(List<Vector3> Centreline,float[] Stations,float CheckAfter);
    private readonly Dictionary<string,KowloonAreaLeftLaneExit> _kowloonAreaLeftLaneExits=new(StringComparer.Ordinal);
    private int _kowloonAreaRoadStart;
    private string? _kowloonAreaRoadSha256;
    private MeshInstance3D? _kowloonAreaGround;
    private bool _hasKowloonAreaTerrain;
    private Vector2[][] _kowloonAreaLand=Array.Empty<Vector2[]>();
    private bool HasKowloonArea=>_kowloonAreas.Count>0;
    private bool HasKowloonAreaBuildings {get;set;}

    private void LoadKowloonArea(byte[] baseRuntime)
    {
        _kowloonAreaRoadStart=HarbourRoads.Count;
        if(!FileAccess.FileExists(KowloonAreaRoadPath))
        {
            if(FileAccess.FileExists(KowloonAreaTerrainPath))
                throw new Exception("Kowloon area terrain requires its reviewed roads");
            return;
        }
        var bytes=FileAccess.GetFileAsBytes(KowloonAreaRoadPath);
        _kowloonAreaRoadSha256=Convert.ToHexString(SHA256.HashData(bytes));
        using var data=JsonDocument.Parse(bytes);
        var root=data.RootElement;
        var metadata=root.GetProperty("metadata");
        if(!HasKowloonInfill || metadata.GetProperty("version").GetInt32()!=1 ||
            metadata.GetProperty("previous_road_count").GetInt32()!=_kowloonAreaRoadStart ||
            !string.Equals(metadata.GetProperty("base_runtime_sha256").GetString(),
                Convert.ToHexString(SHA256.HashData(baseRuntime)),StringComparison.OrdinalIgnoreCase))
            throw new Exception("Kowloon area roads require their reviewed base runtime map");
        HasKowloonAreaBuildings=metadata.GetProperty("building_layout").GetBoolean();
        LoadKowloonAreaTerrain(metadata);
        LoadKowloonAreaGradeSeparation(metadata);
        LoadAreaRoadIds(metadata,"land_deck_ids",_kowloonAreaLandDeckIds);
        LoadAreaRoadIds(metadata,"ching_cheung_deck_ids",_chingCheungDeckIds);
        LoadAreaRoadIds(metadata,"so_uk_tai_po_deck_ids",_soUkTaiPoDeckIds);
        if(!_kowloonAreaLandDeckIds.IsSubsetOf(_kowloonAreaDeckIds))
            throw new Exception("Kowloon area road markings require the reviewed land decks");
        if(!_chingCheungDeckIds.IsSubsetOf(_kowloonAreaLandDeckIds) || !_soUkTaiPoDeckIds.IsSubsetOf(_kowloonAreaLandDeckIds) ||
            _chingCheungDeckIds.Overlaps(_soUkTaiPoDeckIds))
            throw new Exception("The Ching Cheung corridor requires distinct reviewed land profiles");
        _chingCheungModelDeckIds.UnionWith(_chingCheungDeckIds);
        _chingCheungModelDeckIds.UnionWith(_soUkTaiPoDeckIds);

        var remaining=new HashSet<string>(StringComparer.Ordinal);
        var modeledRemaining=new HashSet<string>(_kowloonAreaDeckIds.Concat(_kowloonAreaUnderpassIds),StringComparer.Ordinal);
        var reprofiledRemaining=new HashSet<string>(StringComparer.Ordinal);
        var chingCheungProfiles=new SortedDictionary<string,string>(StringComparer.Ordinal);
        LoadAreaRoadIds(metadata,"reprofiled_ids",reprofiledRemaining);
        if(metadata.TryGetProperty("reprofiled_ids",out _)!=root.TryGetProperty("reprofiled_roads",out var replacements))
            throw new Exception("Kowloon area replacement roads require a declared inventory");
        bool IsRoadId(string? id)=>id!=null && id.StartsWith("TD_",StringComparison.Ordinal) && id.Length>3 &&
            id.Skip(3).All(char.IsAsciiDigit);
        bool IsSignedRoadId(string? id)=>id!=null && IsRoadId(id.StartsWith('-')?id[1..]:id);
        void LoadRoad(JsonElement row,bool reprofiled)
        {
            var id=row.GetProperty("id").GetString()!;
            var name=row.GetProperty("name").GetString()!;
            var width=row.GetProperty("width").GetSingle();
            int sourceLevel=row.GetProperty("source_level").GetInt32();
            bool drivableDeck=_kowloonAreaDeckIds.Contains(id),underpass=_kowloonAreaUnderpassIds.Contains(id);
            bool modeled=modeledRemaining.Remove(id);
            bool elevated=row.GetProperty("elevated").GetBoolean();
            bool tunnel=row.GetProperty("tunnel").GetBoolean();
            bool ramp=row.GetProperty("ramp").GetBoolean();
            if(!IsRoadId(id) ||
                string.IsNullOrWhiteSpace(name) || !float.IsFinite(width) || width<=0 || width>40 ||
                sourceLevel<(underpass?-1:0) || sourceLevel>(drivableDeck?1:0) || tunnel!=underpass ||
                elevated!=drivableDeck || (ramp && !modeled))
                throw new Exception("Invalid Kowloon area road level or deck declaration "+id);
            var points=row.GetProperty("points").EnumerateArray()
                .Select(p=>new Vector3(p[0].GetSingle(),p[1].GetSingle(),p[2].GetSingle())).ToList();
            if(points.Count<2 || points.Any(p=>!p.IsFinite() || (underpass?p.Y>0:p.Y<0) || (!modeled && p.Y!=0) ||
                !HarbourBounds.HasPoint(new(p.X,p.Z))) ||
                points.Zip(points.Skip(1),(from,to)=>from.X==to.X && from.Z==to.Z).Any(equal=>equal) ||
                (modeled && (points.All(p=>p.Y==0) || ramp!=points.Any(p=>p.Y!=points[0].Y))))
                throw new Exception("Invalid Kowloon area road geometry "+id);
            if(reprofiled)
            {
                if(!modeled || !reprofiledRemaining.Remove(id) || !_harbourRoadIndex.TryGetValue(id,out int index) ||
                    index>=_kowloonAreaRoadStart)
                    throw new Exception("Kowloon area replacement requires a declared retained road and profile: "+id);
                var original=HarbourRoads[index];
                float HorizontalDistance(Vector3 a,Vector3 b)=>new Vector2(a.X,a.Z).DistanceTo(new Vector2(b.X,b.Z));
                if(original.Name!=name || original.Tunnel || original.Elevated ||
                    HorizontalDistance(original.Points[0],points[0])>.12f ||
                    HorizontalDistance(original.Points[^1],points[^1])>.12f)
                    throw new Exception("Kowloon area replacement must keep the retained road name and signed alignment: "+id);
                if(_chingCheungModelDeckIds.Contains(id))_chingCheungPriorRoads.Add(index,original);
                HarbourRoads[index]=(name,tunnel,elevated,width,points);
                _kowloonAreaReprofiledIndexes.Add(index);
            }
            else
            {
                if(!_harbourRoadIndex.TryAdd(id,HarbourRoads.Count))
                    throw new Exception("Kowloon area road repeats an existing Transport Department ID "+id);
                HarbourRoads.Add((name,tunnel,elevated,width,points));
                remaining.Add(id);
            }
            LoadKowloonAreaCoveredSections(row,id,points,width);
            if(_chingCheungModelDeckIds.Contains(id))chingCheungProfiles.Add(id,row.GetRawText());
        }
        if(replacements.ValueKind!=JsonValueKind.Undefined)
            foreach(var row in replacements.EnumerateArray())LoadRoad(row,true);
        if(reprofiledRemaining.Count>0)throw new Exception("Kowloon area replacement inventory references an unloaded road");
        foreach(var row in root.GetProperty("roads").EnumerateArray())LoadRoad(row,false);
        if(modeledRemaining.Count>0)throw new Exception("Kowloon area grade separation references an unloaded road");
        if(metadata.TryGetProperty("covered_ranges_m",out var coverage) &&
            !_kowloonAreaCoveredIds.SetEquals(coverage.EnumerateObject().Select(row=>row.Name)))
            throw new Exception("Kowloon area covered road inventory does not match its source ranges");
        LoadKowloonAreaJunctions(metadata);
        LoadKowloonAreaSharedTunnelWalls(metadata);
        LoadKowloonAreaMiteredSegments();

        var names=new HashSet<string>(StringComparer.Ordinal);
        var signedConnections=new HashSet<string>(StringComparer.Ordinal);
        foreach(var row in metadata.GetProperty("areas").EnumerateArray())
        {
            var name=row.GetProperty("name").GetString()!;
            var ids=row.GetProperty("source_ids").EnumerateArray().Select(id=>id.GetString()!).ToArray();
            var paths=row.GetProperty("connection_paths").EnumerateArray().Select(path=>
                path.EnumerateArray().Select(id=>id.GetString()!).ToArray()).ToArray();
            if(string.IsNullOrWhiteSpace(name) || !names.Add(name) || ids.Length==0 || paths.Length==0 ||
                ids.Any(id=>!remaining.Remove(id)))
                throw new Exception("Kowloon area road group is empty, repeated or has an invalid road ID: "+name);
            var areaIds=ids.ToHashSet(StringComparer.Ordinal);
            if(name=="So Uk and Tai Po crossings")areaIds.UnionWith(_soUkTaiPoDeckIds);
            foreach(var path in paths)
            {
                if(path.Length<2 || path.Any(id=>!IsSignedRoadId(id)) ||
                    !path.Any(id=>areaIds.Contains(id.TrimStart('-'))))
                    throw new Exception("Kowloon area connection must include one of the area's reviewed roads: "+name);
                SourcePath(path);
                signedConnections.Add(string.Join(' ',path));
            }
            _kowloonAreas.Add((name,ids,paths));
        }
        if(!HasKowloonArea || remaining.Count!=0)
            throw new Exception("Kowloon area road groups do not account for every added road");
        if(_kowloonAreas.Any(area=>area.Name=="So Uk and Tai Po crossings")!=(_soUkTaiPoDeckIds.Count>0))
            throw new Exception("So Uk and Tai Po crossings require both signed connections and modeled decks");
        if(_chingCheungModelDeckIds.Count>0)
        {
            var corridorJunctions=new SortedDictionary<string,string>(StringComparer.Ordinal);
            if(metadata.TryGetProperty("road_junctions",out var junctions))
                foreach(var row in junctions.EnumerateArray())
                {
                    var members=row.GetProperty("ends").EnumerateObject().Select(end=>end.Name).ToArray();
                    if(!members.Any(_chingCheungModelDeckIds.Contains))continue;
                    if(!members.All(_chingCheungModelDeckIds.Contains) || row.GetProperty("height_m").GetSingle()<=0)
                        throw new Exception("A Ching Cheung junction crosses the separate deck model partition");
                    string name=row.GetProperty("name").GetString()!;
                    _chingCheungModelJunctions.Add(name);
                    corridorJunctions.Add(name,row.GetRawText());
                }
            // The exporter hashes the same compact road and junction rows in this order.
            string profiles="["+string.Join(",",chingCheungProfiles.Values.Concat(corridorJunctions.Values))+"]";
            string hash=Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(profiles))).TrimEnd('=').Replace('+','-').Replace('/','_');
            _chingCheungProfileName="ChingCheungProfile_"+hash;
        }
        LoadKowloonAreaAsphaltBoundaries(metadata);
        LoadWaterfrontDirections(metadata);
        if(metadata.TryGetProperty("physical_drive_paths",out var physicalPaths))
        {
            foreach(var row in physicalPaths.EnumerateArray())
            {
                var path=row.EnumerateArray().Select(id=>id.GetString()).ToArray();
                var key=string.Join(' ',path);
                if(path.Length<2 || path.Any(id=>!IsSignedRoadId(id)) ||
                    !signedConnections.Contains(key) || !_kowloonAreaPhysicalPaths.Add(key))
                    throw new Exception("Kowloon area physical drive must match a unique signed area connection: "+key);
            }
            if(_kowloonAreaPhysicalPaths.Count==0)throw new Exception("Kowloon area physical drive inventory is empty");
        }
        if(metadata.TryGetProperty("physical_drive_guides",out var guides))
            foreach(var row in guides.EnumerateArray())
            {
                var ids=row.GetProperty("source_ids").EnumerateArray().Select(id=>id.GetString()!).ToArray();
                var key=string.Join(' ',ids);
                if(ids.Any(id=>!IsSignedRoadId(id)) || !_kowloonAreaPhysicalPaths.Contains(key))
                    throw new Exception("Kowloon area drive guide has no required signed path: "+key);
                var guide=row.GetProperty("points").EnumerateArray()
                    .Select(p=>new Vector3(p[0].GetSingle(),p[1].GetSingle(),p[2].GetSingle())).ToList();
                bool hasLeftLaneExit=row.TryGetProperty("left_lane_exit_after_m",out var leftLaneExit);
                CheckKowloonAreaDriveGuide(guide,ids,hasLeftLaneExit);
                if(!_kowloonAreaDriveGuides.TryAdd(key,guide))
                    throw new Exception("Kowloon area drive guide repeats a signed path: "+key);
                if(hasLeftLaneExit)
                    _kowloonAreaLeftLaneExits.Add(key,LoadKowloonAreaLeftLaneExit(ids[^1],leftLaneExit.GetSingle()));
            }
        for(int index=0;index<_harbourRoutes.Count;index++)
        {
            if(!KowloonAreaReprofiledRoute(index))continue;
            var name=_harbourRoutes[index].Name;
            _harbourRoutes[index]=(name,SourcePath(_harbourRouteSources[index]));
        }
        GD.Print($"ANTILA_KOWLOON_AREA_LOADED: {HarbourRoads.Count-_kowloonAreaRoadStart} added roads across {_kowloonAreas.Count} areas");
        if(_kowloonAreaReprofiledIndexes.Count>0 || _kowloonAreaPhysicalPaths.Count>0)
            GD.Print($"ANTILA_KOWLOON_AREA_PROFILES_LOADED: {_kowloonAreaReprofiledIndexes.Count} retained profiles, "+
                $"{_kowloonAreaPhysicalPaths.Count} required signed drives");
    }

    private bool KowloonAreaReprofiledRoute(int index)
        =>_kowloonAreaReprofiledIndexes.Count>0 && _harbourRouteSources[index]
            .Any(id=>_kowloonAreaReprofiledIndexes.Contains(_harbourRoadIndex[id.TrimStart('-')]));

    private void LoadKowloonAreaAsphaltBoundaries(JsonElement metadata)
    {
        if(!metadata.TryGetProperty("asphalt_boundaries",out var boundaries))return;
        foreach(var boundary in boundaries.EnumerateObject())
        {
            var rings=boundary.Value.EnumerateArray().Select(ring=>ring.EnumerateArray()
                .Select(p=>new Vector2(p[0].GetSingle(),p[1].GetSingle())).ToArray()).ToArray();
            if(!_harbourRoadIndex.TryGetValue(boundary.Name,out int index) || index<_kowloonAreaRoadStart ||
                HarbourRoads[index].Tunnel || HarbourRoads[index].Elevated || rings.Length==0 ||
                rings.Any(ring=>ring.Length<4 || ring[0]!=ring[^1] ||
                    ring.Any(p=>!p.IsFinite() || !HarbourBounds.HasPoint(p))) ||
                !_kowloonAreaAsphaltBoundaries.TryAdd(index,rings))
                throw new Exception("Invalid surveyed Kowloon asphalt boundary for "+boundary.Name);
        }
    }

    private IEnumerable<(string Name,bool Tunnel,bool Elevated,float Width,List<Vector3> Points)> CanonicalHarbourTunnels()
        =>HarbourRoads.Take(_kowloonAreaRoadStart).Where((road,index)=>road.Tunnel && !_kowloonAreaReprofiledIndexes.Contains(index));

    private void CheckKowloonAreaDriveGuide(List<Vector3> guide,string[] ids,bool hasLeftLaneExit)
    {
        var source=SourcePath(ids);
        var lanes=SourceLaneData(ids);
        if(guide.Count<4 || guide.Any(point=>!point.IsFinite()) || guide[0].DistanceTo(source[0])>=.12f ||
            guide.Zip(guide.Skip(1),(from,to)=>from.DistanceTo(to)).Any(distance=>distance<.05f || distance>5))
            throw new Exception("Kowloon area drive guide must retain its signed endpoints and continuous samples");
        var endDelta=guide[^1]-source[^1];
        var endTangent=source[^1]-source[^2];
        endTangent.Y=0;
        endTangent=endTangent.Normalized();
        // A lane exit keeps the source endpoint's station and height, with a leftward offset.
        bool matchesEnd=hasLeftLaneExit
            ?Mathf.Abs(endDelta.Dot(endTangent))<.12f && Mathf.Abs(endDelta.Y)<.12f &&
                endDelta.Dot(endTangent.Cross(Vector3.Up))<=-BusEnvelopeWidth/2
            :endDelta.Length()<.12f;
        if(!matchesEnd)throw new Exception("Kowloon area drive guide must reach the signed endpoint");
        int segment=0;
        foreach(var point in guide)
        {
            int nearest=segment;
            float distance=float.MaxValue;
            Vector3 projection=source[segment];
            for(int i=Math.Max(0,segment-1);i<Math.Min(source.Count-1,segment+9);i++)
            {
                var candidate=Geometry3D.GetClosestPointToSegment(point,source[i],source[i+1]);
                float gap=point.DistanceSquaredTo(candidate);
                if(gap>=distance)continue;
                distance=gap;projection=candidate;nearest=i;
            }
            float halfClearance=(lanes[source[nearest]].Width-BusEnvelopeWidth)/2;
            if(halfClearance<=0 || distance>halfClearance*halfClearance ||
                Mathf.Abs(point.Y-projection.Y)>.20f)
                throw new Exception($"Kowloon area drive guide leaves the signed carriageway at {point}");
            segment=Math.Max(nearest,segment);
        }
    }

    private KowloonAreaLeftLaneExit LoadKowloonAreaLeftLaneExit(string id,float checkAfter)
    {
        var centreline=SourcePath(id);
        var stations=new float[centreline.Count];
        for(int i=1;i<centreline.Count;i++)
        {
            var step=centreline[i]-centreline[i-1];
            stations[i]=stations[i-1]+new Vector2(step.X,step.Z).Length();
        }
        if(!float.IsFinite(checkAfter) || checkAfter<=0 || checkAfter>=stations[^1]-GuidedDriveEndTolerance)
            throw new Exception("Invalid left-lane check station on "+id);
        return new(centreline,stations,checkAfter);
    }

    private (float Station,float Clearance) KowloonAreaExitLanePose(KowloonAreaLeftLaneExit exit)
    {
        var position=Bus.Position;
        position.Y=0;
        var busBasis=Bus.Transform.Basis;
        float best=float.PositiveInfinity,station=0,clearance=0;
        for(int i=0;i<exit.Centreline.Count-1;i++)
        {
            var from=exit.Centreline[i];var to=exit.Centreline[i+1];
            from.Y=to.Y=0;
            if(from==to)continue;
            var projection=Geometry3D.GetClosestPointToSegment(position,from,to);
            float distance=position.DistanceSquaredTo(projection);
            if(distance>=best)continue;
            var right=(to-from).Normalized().Cross(Vector3.Up);
            float halfWidth=BusEnvelopeWidth/2*Mathf.Abs(busBasis.X.Dot(right));
            float halfLength=BusEnvelopeLength/2*Mathf.Abs(busBasis.Z.Dot(right));
            best=distance;
            station=exit.Stations[i]+projection.DistanceTo(from);
            clearance=(projection-position).Dot(right)-halfWidth-halfLength;
        }
        return (station,clearance);
    }

    private void LoadKowloonAreaTerrain(JsonElement metadata)
    {
        _hasKowloonAreaTerrain=metadata.TryGetProperty("terrain_sha256",out var terrainSha256);
        if(_hasKowloonAreaTerrain!=FileAccess.FileExists(KowloonAreaTerrainPath))
            throw new Exception("Kowloon area roads and terrain companion must be published together");
        if(!_hasKowloonAreaTerrain)return;
        var bytes=FileAccess.GetFileAsBytes(KowloonAreaTerrainPath);
        if(!string.Equals(terrainSha256.GetString(),Convert.ToHexString(SHA256.HashData(bytes)),StringComparison.OrdinalIgnoreCase))
            throw new Exception("Kowloon area roads require their reviewed terrain companion");
        using var terrain=JsonDocument.Parse(bytes);
        var bounds=terrain.RootElement.GetProperty("bounds").EnumerateArray().Select(value=>value.GetSingle()).ToArray();
        if(bounds.Length!=4 || bounds.Any(value=>!float.IsFinite(value)) || bounds[0]!=HarbourBounds.Position.X ||
            bounds[1]!=HarbourBounds.Position.Y || bounds[2]<HarbourBounds.End.X || bounds[3]!=HarbourBounds.End.Y)
            throw new Exception("Kowloon area terrain may only extend the east edge of the harbour frame");
        HarbourBounds=new Rect2(bounds[0],bounds[1],bounds[2]-bounds[0],bounds[3]-bounds[1]);
        LoadKowloonAreaOpenings(terrain.RootElement);
        Vector2[] Points(JsonElement row)=>row.EnumerateArray().Select(p=>new Vector2(p[0].GetSingle(),p[1].GetSingle())).ToArray();
        bool IsWithinFrame(Vector2 p)=>p.IsFinite() && HarbourBounds.HasPoint(p);
        var land=terrain.RootElement.GetProperty("land");
        if(land.GetProperty("type").GetString()!="Polygon")throw new Exception("Kowloon area land must be a polygon");
        _kowloonAreaLand=land.GetProperty("coordinates").EnumerateArray().Select(Points).ToArray();
        if(_kowloonAreaLand.Length==0 || _kowloonAreaLand.Any(ring=>ring.Length<4 || ring[0]!=ring[^1] || !ring.All(IsWithinFrame)))
            throw new Exception("Invalid Kowloon area land outline");
        _kowloonBoundary.Clear();
        foreach(var line in terrain.RootElement.GetProperty("boundary").EnumerateArray())
        {
            var points=Points(line);
            if(points.Length<2 || !points.All(IsWithinFrame))
                throw new Exception("Invalid Kowloon area terrain boundary");
            _kowloonBoundary.Add(points);
        }
        if(_kowloonBoundary.Count==0)throw new Exception("Kowloon area terrain must retain the playable boundary");
    }

    private void BuildKowloonAreaRoadPaint()
    {
        if(!HasKowloonArea)return;
        BuildKowloonAreaGradeMarkings();
        var segments=new List<(int Road,Vector2 Start,Vector2 End,float Clearance)>();
        var byCell=new Dictionary<long,List<int>>();
        foreach(var (areaName,ids,_) in _kowloonAreas)
        {
            var points=ids.SelectMany(id=>HarbourRoads[_harbourRoadIndex[id]].Points).ToArray();
            var bounds=new Rect2(new Vector2(points[0].X,points[0].Z),Vector2.Zero);
            foreach(var point in points)bounds=bounds.Expand(new(point.X,point.Z));
            bounds=bounds.Grow(16);
            segments.Clear();byCell.Clear();
            for(int roadIndex=0;roadIndex<HarbourRoads.Count;roadIndex++)
            {
                var road=HarbourRoads[roadIndex];
                if(road.Tunnel)continue;
                for(int i=1;i<road.Points.Count;i++)
                {
                    var from=road.Points[i-1];var to=road.Points[i];
                    if(Mathf.Max(from.Y,to.Y)>.05f)continue;
                    var a=new Vector2(from.X,from.Z);var b=new Vector2(to.X,to.Z);
                    var envelope=new Rect2(a,Vector2.Zero).Expand(b).Grow(road.Width/2+2);
                    if(!bounds.Intersects(envelope))continue;
                    AddHarbourSceneryBounds(byCell,envelope,segments.Count);
                    segments.Add((roadIndex,a,b,road.Width/2+2));
                }
            }
            int markings=0;
            foreach(var id in ids)
            {
                var roadIndex=_harbourRoadIndex[id];
                var road=HarbourRoads[roadIndex];
                // Leave narrow streets and the approach to junctions clear of lane dashes.
                if(road.Tunnel || road.Elevated || road.Width<9)continue;
                float total=0;
                for(int i=1;i<road.Points.Count;i++)total+=road.Points[i-1].DistanceTo(road.Points[i]);
                float along=0,next=10;
                for(int i=1;i<road.Points.Count && next<total-8;i++)
                {
                    var a=road.Points[i-1];var b=road.Points[i];
                    float length=a.DistanceTo(b);
                    while(next<=along+length && next<total-8)
                    {
                        var point=a.Lerp(b,(next-along)/length);
                        var xz=new Vector2(point.X,point.Z);
                        if(!Map.Bounds.HasPoint(xz) && (!byCell.TryGetValue(HarbourSceneryCellKey(xz),out var nearby) ||
                            nearby.All(index=>
                            {
                                var other=segments[index];
                                return other.Road==roadIndex ||
                                    xz.DistanceTo(Geometry2D.GetClosestPointToSegment(xz,other.Start,other.End))>=other.Clearance;
                            })))
                        {
                            if(Stripe(point,(b-a).Normalized(),.12f,2.6f,"e3dfc9"))markings++;
                        }
                        next+=10;
                    }
                    along+=length;
                }
            }
            GD.Print($"ANTILA_KOWLOON_AREA_MARKINGS: {areaName}; {markings} clear carriageway dashes");
        }
    }

    // Finish the map-wide ray queries together. Release both the full mask
    // and the survey bodies before the first shortcut, clearance run or drive.
    private (Dictionary<string,(int Support,int Lanes)> Areas,Dictionary<int,int> Routes) CheckKowloonAreaSurfaces()
    {
        using var survey=new RoadSurvey(this);
        CheckKowloonAreaGround();
        CheckKowloonAreaUnderpass();
        CheckKowloonAreaLandDecks();
        using var mask=HarbourSurveyImage();
        var space=GetWorld3D().DirectSpaceState;
        int CheckSupport(string id,string name)
        {
            var road=HarbourRoads[_harbourRoadIndex[id]];
            var points=road.Points;
            bool modeled=IsKowloonAreaModeledRoad(id);
            var offsets=modeled?BusEnvelopeOffsets(road.Width,road.Elevated):new[]{0f};
            // Only the signed westbound lane continues through this asymmetric, single-lane taper.
            if(id=="TD_106669" && _soUkTaiPoDeckIds.Contains(id))offsets=new[]{0f,BusLaneCenterOffset(road.Width,road.Elevated)};
            int support=0;
            for(int i=1;i<points.Count;i++)
            {
                var point=(points[i-1]+points[i])/2;
                if(!modeled && SampleHarbourSurface(mask,HarbourBounds,point).R<=.5f)
                    throw new Exception($"{name}: {id} lacks baked carriageway at {point}");
                var direction=(points[i]-points[i-1]).Normalized();
                var right=direction.Cross(Vector3.Up).Normalized();
                (string? Name,float Y) Probe(Vector3 at)
                {
                    using var ground=PhysicsRayQueryParameters3D.Create(at+Vector3.Up*.35f,at+Vector3.Down*.35f,1);
                    using var hit=space.IntersectRay(ground);
                    return hit.Count==0?(null,float.NaN):((hit["collider"].AsGodotObject() as Node)?.GetParent()?.Name.ToString(),
                        hit["position"].AsVector3().Y);
                }
                bool ReviewedFloor(string? floor)
                    =>floor=="Road_"+id || floor=="CoveredRoad_"+id ||
                        _kowloonAreaTrimmedSegments.TryGetValue((id,i-1),out var junction) && floor=="Road_"+junction.Name ||
                        _kowloonAreaMiteredSegments.TryGetValue((id,i-1),out var neighbor) && floor=="Road_"+neighbor ||
                        _kowloonAreaCoveredSegments.Contains((id,i-1)) && IsKowloonAreaSharedTunnelMesh(id,floor,"Road_");
                foreach(float offset in offsets)
                {
                    var sample=point+right*offset;
                    var hit=Probe(sample);
                    if(float.IsNaN(hit.Y) && modeled && Mathf.Abs(sample.Y)>.05f)
                    {
                        // The physics ray can land exactly on a shared triangle edge.
                        var step=direction*Mathf.Min(.01f,points[i].DistanceTo(points[i-1])/4);
                        var before=Probe(sample-step);var after=Probe(sample+step);
                        GD.Print($"ANTILA_KOWLOON_AREA_RAY_SEAM: {id} at {sample}; before {before.Name} y={before.Y:0.0000}, "+
                            $"after {after.Name} y={after.Y:0.0000}");
                        if(before.Name==after.Name && ReviewedFloor(before.Name) &&
                            Mathf.Abs(before.Y-(sample-step).Y)<=.12f && Mathf.Abs(after.Y-(sample+step).Y)<=.12f)
                            hit=(before.Name,(before.Y+after.Y)/2);
                    }
                    if(float.IsNaN(hit.Y))
                        throw new Exception($"{name}: {id} lacks collision support at {sample}");
                    // A newer street may lie on this one, no higher than the bus rides over.
                    bool newer=hit.Name?.StartsWith("DistrictRoad_",StringComparison.Ordinal)==true && hit.Y-sample.Y>-.12f && hit.Y-sample.Y<.35f;
                    if(modeled && Mathf.Abs(sample.Y)>.05f && !newer && (Mathf.Abs(hit.Y-sample.Y)>.12f || !ReviewedFloor(hit.Name)))
                        throw new Exception($"{name}: {id} lacks its reviewed road surface at {sample}");
                    support++;
                }
            }
            return support;
        }
        if(_kowloonAreaReprofiledIndexes.Count>0)
        {
            var ids=_harbourRoadIndex.Where(road=>_kowloonAreaReprofiledIndexes.Contains(road.Value)).Select(road=>road.Key);
            int support=ids.Sum(id=>CheckSupport(id,"Retained Kowloon profiles"));
            GD.Print($"ANTILA_KOWLOON_AREA_REPROFILED_OK: {_kowloonAreaReprofiledIndexes.Count} retained "+
                $"road profiles; {support} pavement and collision probes");
        }
        var areas=new Dictionary<string,(int,int)>();
        foreach(var (name,ids,connections) in _kowloonAreas)
        {
            int support=ids.Sum(id=>CheckSupport(id,name)),lanes=0;
            foreach(var path in connections)
                lanes+=CheckSourceDriveLanes(KowloonConnection(name,path),path,mask,KowloonLaneSide(path));
            areas.Add(name,(support,lanes));
        }
        var routes=new Dictionary<int,int>();
        for(int i=0;i<_harbourRoutes.Count;i++)
            if(KowloonAreaReprofiledRoute(i))routes.Add(i,CheckSourceDriveLanes(_harbourRoutes[i],_harbourRouteSources[i],mask));
        return (areas,routes);
    }

    private (string Name,List<Vector3> Points) KowloonConnection(string name,string[] path)
        =>($"{name} connection {path[0]} to {path[^1]}",SourcePath(path));

    // Follow the centre of the single lane through the K51 fork.
    private float KowloonLaneSide(string[] path)
        =>_kowloonAreaDeckIds.Contains("TD_101781") && path.Any(id=>id.TrimStart('-') is "TD_99993" or "TD_100012" or "TD_101781")?0:-1;

    private async Task CheckKowloonArea()
    {
        if(!HasKowloonArea)throw new Exception("Kowloon area data is missing; import the reviewed area roads first");
        if(HasChingCheungDrive)await CheckChingCheungGuide();
        if(HasBeaconHillDrives)CheckBeaconHillDrives();
        if(HasHingWahLinkDrive)
        {
            CheckHingWahLinkDrive();
            CheckShamShuiPoWesternSpeedLimits();
        }
        var probes=CheckKowloonAreaSurfaces();
        await CheckKaiTakBridgeOpenStructure();
        var checkedStructures=new HashSet<string>(StringComparer.Ordinal);
        var legacyStructures=new HashSet<string>(StringComparer.Ordinal);
        var physicalPaths=new HashSet<string>(_kowloonAreaPhysicalPaths,StringComparer.Ordinal);
        var lowerCrossings=_kowloonAreaLandDeckCrossings.Values.SelectMany(ids=>ids).ToHashSet(StringComparer.Ordinal);
        bool HasPhysicalPaths(string[][] connections)=>_kowloonAreaPhysicalPaths.Count>0 &&
            connections.Any(path=>_kowloonAreaPhysicalPaths.Contains(string.Join(' ',path)));
        int ReviewOrder((string Name,string[] SourceIds,string[][] Connections) area)
        {
            if(HasPhysicalPaths(area.Connections))return -1;
            if(area.SourceIds.Any(_kowloonAreaLandDeckCrossings.ContainsKey))return 0;
            if(area.Connections.Any(path=>path.Any(id=>lowerCrossings.Contains(id.TrimStart('-')))))return 1;
            return area.SourceIds.Any(IsKowloonAreaModeledRoad)?2:3;
        }
        foreach(var (name,ids,connections) in _kowloonAreas.OrderBy(ReviewOrder))
        {
            bool useExplicitPaths=HasPhysicalPaths(connections);
            var structureDrives=new Dictionary<string,(string[] SourceIds,float LaneSide,List<Vector3>? Guide)>(StringComparer.Ordinal);
            bool singleLaneK51=_kowloonAreaDeckIds.Contains("TD_101781");
            if(ids.Contains("TD_101955") && _kowloonAreaDeckIds.Contains("TD_101955"))
            {
                var retainedShun=new[]{"-TD_100012","-TD_99993"};
                structureDrives.Add("Retained Shun Lee Tsuen Road beside the ramp",(retainedShun,singleLaneK51?0:-1,null));
                var retainedStructures=retainedShun.Select(id=>id.TrimStart('-')).Where(IsKowloonAreaModeledRoad);
                checkedStructures.UnionWith(retainedStructures);
                legacyStructures.UnionWith(retainedStructures);
            }
            var (support,lanes)=probes.Areas[name];
            int envelopes=0;
            foreach(var path in connections)
            {
                var connection=KowloonConnection(name,path);
                float laneSide=KowloonLaneSide(path);
                var structures=path.Select(id=>id.TrimStart('-')).Where(IsKowloonAreaModeledRoad).ToArray();
                envelopes+=await CheckHarbourBusClearance(connection,SourceLaneData(path),laneSide,structures.Length>0);
                var signedPath=string.Join(' ',path);
                if(physicalPaths.Remove(signedPath) || (!useExplicitPaths && structures.Any(id=>!legacyStructures.Contains(id))))
                {
                    checkedStructures.UnionWith(structures);
                    if(!useExplicitPaths)legacyStructures.UnionWith(structures);
                    var driveName=structureDrives.ContainsKey(connection.Name)?$"{connection.Name} via {signedPath}":connection.Name;
                    _kowloonAreaDriveGuides.TryGetValue(signedPath,out var guide);
                    // Approach the eastbound Austin bend on the central line through the shared bore.
                    float driveSide=path.Contains("-TD_105608") && path.Contains("-TD_260895")?0:laneSide;
                    structureDrives.Add(driveName,(path,driveSide,guide));
                }
            }
            GD.Print($"ANTILA_KOWLOON_AREA_OK: {name}; {ids.Length} roads, {support} pavement/ground probes, "+
                $"{connections.Length} signed connections, {lanes} lane probes and {envelopes} bus clearance probes");
            if(structureDrives.Count>0)await CheckHarbourDrives(signedDrives:structureDrives);
        }
        if(physicalPaths.Count>0 || !checkedStructures.SetEquals(_kowloonAreaDeckIds.Concat(_kowloonAreaUnderpassIds)))
            throw new Exception("Every Kowloon area grade separation must have a signed drive through its approaches");
        for(int index=0;index<_harbourRoutes.Count;index++)
        {
            if(!probes.Routes.TryGetValue(index,out int lanes))continue;
            var route=_harbourRoutes[index];
            int clearance=await CheckHarbourBusClearance(route,RouteLaneData(index),fitAreaProfile:true);
            GD.Print($"ANTILA_KOWLOON_AREA_REPROFILED_ROUTE_OK: {route.Name}; {lanes} lane and {clearance} clearance probes");
            if(index==6 && _kowloonAreaReprofiledIndexes.Contains(_harbourRoadIndex["TD_260907"]))
            {
                int selected=RouteIndex;
                ShowScreen(AppScreen.FreeDrive);
                using var shortcut=new InputEventKey {PhysicalKeycode=Key.L,Pressed=true};
                _UnhandledInput(shortcut);
                for(int frame=0;frame<12;frame++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
                var start=route.Points[0];
                if(!HarbourDrive || !CabView || !Bus.IsOnFloor() || Bus.Position.DistanceTo(start)>=3 ||
                    Mathf.Abs(Bus.Position.Y-start.Y)>.15f)
                    throw new Exception("West Kowloon shortcut must start on Yen Chow Street at "+start);
                GD.Print($"ANTILA_KOWLOON_AREA_WEST_SHORTCUT_OK: physical L starts on Yen Chow Street at y={Bus.Position.Y:0.00}");
                BeginRoute(selected);
                var rampDrive=new Dictionary<string,(string[] SourceIds,float LaneSide,List<Vector3>? Guide)> {
                    ["Austin Road West ramp at the end of L"]=(_harbourRouteSources[index].TakeLast(3).ToArray(),-1,null)
                };
                await CheckHarbourDrives(signedDrives:rampDrive);
            }
        }
        if(HasKowloonAreaBuildings)
        {
            using var layout=JsonDocument.Parse(FileAccess.GetFileAsBytes($"res://Data/{AreaBuildingLayout}.json"));
            var roofs=layout.RootElement.GetProperty("buildings").EnumerateArray()
                .Where(part=>!part.TryGetProperty("open_top_support",out var openTop) || !openTop.GetBoolean())
                .Select(part=>
                {
                    var center=part.GetProperty("center");
                    return (new Vector3(center[0].GetSingle(),0,center[1].GetSingle()),part.GetProperty("height").GetSingle());
                });
            int checkedRoofs=await CheckBuildingRoofs(roofs);
            GD.Print($"ANTILA_KOWLOON_AREA_BUILDINGS_OK: {checkedRoofs} streamed survey roof collision probes");
        }
    }

    private void CheckKowloonAreaGround()
    {
        if(_kowloonAreaGround==null)return;
        var faces=_kowloonAreaGround.Mesh.GetFaces();
        var transform=_kowloonAreaGround.GlobalTransform;
        var space=GetWorld3D().DirectSpaceState;
        int samples=0;
        for(int i=0;i<faces.Length;i+=3)
        {
            var a=transform*faces[i];var b=transform*faces[i+1];var c=transform*faces[i+2];
            if(new[]{a,b,c}.Any(p=>!p.IsFinite() || Mathf.Abs(p.Y)>.01f || !HarbourBounds.HasPoint(new(p.X,p.Z))))
                throw new Exception("Kowloon area ground geometry must be flat and within the active map bounds");
            if((b-a).Cross(c-a).LengthSquared()<.01f)continue;
            var sample=(a+b+c)/3;
            using var ground=PhysicsRayQueryParameters3D.Create(sample+Vector3.Up*.2f,sample+Vector3.Down*.2f,1);
            using var hit=space.IntersectRay(ground);
            if(hit.Count==0 || Mathf.Abs(hit["position"].AsVector3().Y)>.01f ||
                (hit["collider"].AsGodotObject() as Node)?.GetParent()!=_kowloonAreaGround)
                throw new Exception("Extended Kowloon ground lacks its mesh collision at "+sample);
            samples++;
        }
        if(samples==0)throw new Exception("Kowloon area model has no playable terrain triangles");
        GD.Print($"ANTILA_KOWLOON_AREA_TERRAIN_OK: {samples} extended ground collision probes");
    }
}
