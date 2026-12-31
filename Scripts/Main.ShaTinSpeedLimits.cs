using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;

public partial class Main
{
    private const string RoadSpeedLimitPath="res://Data/sha-tin-speed-limits.json";
    private readonly record struct RoadSpeedRange(float Start,float End,int? Limit);
    // From and to: the middle of the lanes to the right of the road's line and half their width, at the ends of the segment.
    private sealed record SpeedLanes((float Middle,float Half) From,(float Middle,float Half) To,float Station,float NextStation,int[] Counts,int Way);
    private readonly record struct RoadSpeedSegment(string Name,Vector3 From,Vector3 To,float HalfWidth,
        float Start,float End,RoadSpeedRange[] Ranges,bool VerifiedOneWayOverlap,SpeedLanes? Lanes);
    private List<RoadSpeedSegment> _roadSpeedSegments=new();
    private Dictionary<long,List<int>> _roadSpeedIndex=null!;
    private RoadSpeedRange[]? _limitRoad; // the postings of the road that the vehicle is on, updated in every physics step

    private static RoadSpeedRange[] ReadSpeedRanges(JsonElement rows,string road)
    {
        var ranges=rows.EnumerateArray().Select(row=>
            new RoadSpeedRange(row[0].GetSingle(),row[1].GetSingle(),
                row[2].ValueKind==JsonValueKind.Null?null:row[2].GetInt32())).ToArray();
        float previous=0;
        foreach(var range in ranges)
        {
            if(range.Start!=previous || !(range.End>range.Start && range.End<=1) ||
                range.Limit is not (null or 30 or 50 or 70 or 80 or 100 or 110))
                throw new InvalidOperationException($"Invalid posted speed intervals for {road}");
            previous=range.End;
        }
        if(previous!=1)throw new InvalidOperationException($"Incomplete speed intervals for {road}");
        return ranges;
    }

    private static float[] SpeedStations(List<Vector3> points)
    {
        var stations=new float[points.Count];
        for(int i=1;i<points.Count;i++)
        {
            var by=points[i]-points[i-1];
            stations[i]=stations[i-1]+new Vector2(by.X,by.Z).Length();
        }
        return stations;
    }

    private Dictionary<long,List<int>> BuildRoadSpeedIndex()
    {
        var index=new Dictionary<long,List<int>>();
        if(!FileAccess.FileExists(RoadSpeedLimitPath))return index;
        using var document=JsonDocument.Parse(FileAccess.GetFileAsBytes(RoadSpeedLimitPath));
        var root=document.RootElement;
        var metadata=root.GetProperty("metadata");
        if(metadata.GetProperty("version").GetInt32()!=3 || metadata.GetProperty("nathan_road_limit_kmh").GetInt32()!=50)
            throw new InvalidOperationException("Unsupported road speed limit package");
        var segments=new List<RoadSpeedSegment>();

        void AddRoad(string id,string name,List<Vector3> points,float width,RoadSpeedRange[] ranges)
        {
            var stations=SpeedStations(points);
            float distance=stations[^1];
            if(distance<=0)throw new InvalidOperationException($"Missing speed-limit centreline for {id}");
            float halfWidth=width/2+.35f;
            // Both TD Road Centreline records have TRAVEL_DIRECTION=3 and use the reverse of the stored paths.
            // https://portal.csdi.gov.hk/server/rest/services/common/td_rcd_1638949160594_2844/FeatureServer/10
            bool verifiedOneWayOverlap=id is "TD_107141" or "TD_106670";
            var edges=_harbourRoadIndex.TryGetValue(id,out int road)?DistrictTapers().GetValueOrDefault(road):null;
            for(int i=1;i<points.Count;i++)
            {
                if(stations[i]==stations[i-1])continue;
                var a=new Vector2(points[i-1].X,points[i-1].Z);
                var b=new Vector2(points[i].X,points[i].Z);
                var low=a.Min(b);
                var lanes=edges==null?null:new SpeedLanes(LaneBand(width/2,edges.At[i-1]),LaneBand(width/2,edges.At[i]),edges.Station[i-1],edges.Station[i],edges.Lanes,RoadWays[road]);
                float reach=lanes==null?halfWidth:.35f+Mathf.Max(Mathf.Abs(lanes.From.Middle)+lanes.From.Half,Mathf.Abs(lanes.To.Middle)+lanes.To.Half);
                AddHarbourSceneryBounds(index,new Rect2(low,a.Max(b)-low).Grow(reach),segments.Count);
                segments.Add(new(name,points[i-1],points[i],halfWidth,stations[i-1]/distance,stations[i]/distance,ranges,verifiedOneWayOverlap,lanes));
            }
        }
        var missing=new HashSet<string>(_harbourRoadIndex.Keys,StringComparer.Ordinal);
        foreach(var entry in root.GetProperty("roads").EnumerateObject())
        {
            if(!_harbourRoadIndex.TryGetValue(entry.Name,out int roadIndex))continue;
            if(!missing.Remove(entry.Name))
                throw new InvalidOperationException($"Duplicate road speed limits for {entry.Name}");
            var road=HarbourRoads[roadIndex];
            AddRoad(entry.Name,road.Name,road.Points,road.Width,ReadSpeedRanges(entry.Value,entry.Name));
        }
        // The Sun Tin Wai extract was checked against the newer posting archive separately.
        foreach(string id in _sunTinWaiRoads)
        {
            if(!missing.Remove(id))throw new InvalidOperationException("Overlapping speed packages for "+id);
            var road=HarbourRoads[_harbourRoadIndex[id]];
            AddRoad(id,road.Name,road.Points,road.Width,new[]{new RoadSpeedRange(0,1,50)});
        }
        foreach(var (id,ranges) in _districtSpeeds)
        {
            if(!missing.Remove(id))throw new InvalidOperationException("Overlapping speed packages for "+id);
            var road=HarbourRoads[_harbourRoadIndex[id]];
            AddRoad(id,road.Name,road.Points,road.Width,ranges);
        }
        if(missing.Count!=0)
            throw new InvalidOperationException($"The speed-limit package omits {missing.Count} installed roads, including {missing.First()}. Rebuild it for this map.");
        AddRoad("NATHAN ROAD","NATHAN ROAD",Map.RoadPoints,RoadMap.Width("NATHAN ROAD"),new[]{new RoadSpeedRange(0,1,50)});

        // RoadMap joins source lines for rendering. Postings apply to the original
        // sections, so read the same runtime geometry before that join.
        using var nathan=JsonDocument.Parse(FileAccess.GetFileAsBytes("res://Data/nathan-road.json"));
        var sideRoads=nathan.RootElement.GetProperty("side_roads");
        var canonical=new JsonSerializerOptions {Encoder=JavaScriptEncoder.UnsafeRelaxedJsonEscaping};
        string geometryHash=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(sideRoads,canonical)));
        if(!string.Equals(geometryHash,metadata.GetProperty("nathan_side_geometry_sha256").GetString(),StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Nathan side-road speed limits need the reviewed runtime geometry");
        var sideRanges=root.GetProperty("nathan_side_roads");
        if(sideRoads.GetArrayLength()!=sideRanges.GetArrayLength())
            throw new InvalidOperationException("Nathan side-road speed limits omit part of the source network");
        for(int i=0;i<sideRoads.GetArrayLength();i++)
        {
            var row=sideRoads[i];
            string name=row.GetProperty("name").GetString()!;
            var points=row.GetProperty("points").EnumerateArray()
                .Select(point=>new Vector3(point[0].GetSingle(),0,point[1].GetSingle())).ToList();
            AddRoad(name,name,points,RoadMap.Width(name),ReadSpeedRanges(sideRanges[i],name));
        }
        _roadSpeedSegments=segments;
        return index;
    }

    private static (float Score,float Fraction) MatchRoadSegment(RoadSpeedSegment segment,Vector2 at,float height,Vector2 heading)
    {
        var from=new Vector2(segment.From.X,segment.From.Z);
        var axis=new Vector2(segment.To.X,segment.To.Z)-from;
        float t=Mathf.Clamp((at-from).Dot(axis)/axis.LengthSquared(),0,1);
        var off=at-from-axis*t;
        float vertical=height-Mathf.Lerp(segment.From.Y,segment.To.Y,t);
        float half=segment.HalfWidth,against=0;
        if(segment.Lanes is { } lanes)
        {
            // Measure from the middle of the nearest lane, as wide roads can share asphalt where they run together.
            var right=new Vector2(-axis.Y,axis.X).Normalized();
            float middle=Mathf.Lerp(lanes.From.Middle,lanes.To.Middle,t);
            half=Mathf.Lerp(lanes.From.Half,lanes.To.Half,t);
            if((off-right*middle).LengthSquared()>(half+.35f)*(half+.35f))return (float.PositiveInfinity,0);
            int count=lanes.Counts[Math.Min((int)(Mathf.Lerp(lanes.Station,lanes.NextStation,t)/LaneDash),lanes.Counts.Length-1)];
            int lane=Mathf.Clamp(Mathf.FloorToInt(((off.Dot(right)-middle)/half+1)*count/2),0,count-1);
            off-=right*(middle+((2*lane+1f)/count-1)*half);
            half=half/count+.35f;
            // The other carriageway of the road only counts where there is no lane in the vehicle's direction.
            if(lanes.Way*axis.Dot(heading)<0)against=1;
        }
        float lateral=off.LengthSquared(),halfWidthSquared=half*half;
        if(lateral>halfWidthSquared || Mathf.Abs(vertical)>1.65f)return (float.PositiveInfinity,0);
        // The sine distinguishes gently diverging carriageways before centreline
        // distance alone can pull the match onto the wrong road.
        float alignment=Mathf.Abs(axis.Normalized().Cross(heading));
        return (lateral/halfWidthSquared+4*vertical*vertical+1.5f*alignment+against,Mathf.Lerp(segment.Start,segment.End,t));
    }

    private (int Index,float Score,float Fraction) ClosestRoadSegment(List<int> candidates,Vector2 at,float height,Vector2 heading,RoadSpeedRange[]? from)
    {
        (int Index,float Score,float Fraction) Closest(RoadSpeedRange[]? road)
        {
            var closest=(Index:-1,Score:float.PositiveInfinity,Fraction:0f);
            foreach(int candidate in candidates)
            {
                var segment=_roadSpeedSegments[candidate];
                if(road!=null && !(segment.Lanes!=null && ReferenceEquals(segment.Ranges,road)))continue;
                var match=MatchRoadSegment(segment,at,height,heading);
                if(match.Score<closest.Score)closest=(candidate,match.Score,match.Fraction);
            }
            return closest;
        }
        // Lanes of two roads can overlap. A vehicle stays on the road that it came in on, until it leaves the lanes of
        // that road, turns away or reaches its end. No other road competes with it, hence the score.
        if(from!=null && Closest(from) is {Score:<1,Fraction:>0 and <1} kept)return kept with {Score=-1};
        return Closest(null);
    }

    private string? MatchedStreetName(Vector3 position,Vector2 heading,RoadSpeedRange[]? from=null)
    {
        var at=new Vector2(position.X,position.Z);
        if(!_roadSpeedIndex.TryGetValue(HarbourSceneryCellKey(at),out var candidates))return null;
        var (closest,best,_)=ClosestRoadSegment(candidates,at,position.Y,heading,from);
        if(closest<0)return null;
        var nearest=_roadSpeedSegments[closest];
        static float StoredAlignment(RoadSpeedSegment segment,Vector2 direction)
            =>new Vector2(segment.To.X-segment.From.X,segment.To.Z-segment.From.Z).Normalized().Dot(direction);
        // Across the shared asphalt, only a close fit in the other carriageway's legal direction can win.
        const float aligned=.9f,overlapScoreMargin=.23f;
        if(nearest.VerifiedOneWayOverlap && StoredAlignment(nearest,heading)>aligned)
            foreach(int candidate in candidates)
            {
                var other=_roadSpeedSegments[candidate];
                if(other.VerifiedOneWayOverlap && other.Name!=nearest.Name && StoredAlignment(other,heading)<-aligned &&
                    MatchRoadSegment(other,at,position.Y,heading).Score<=best+overlapScoreMargin)return other.Name;
            }
        return nearest.Name;
    }

    // A turning bus can leave both running lanes while still on the paved corner.
    // Index only the triangles that were built, since tight turns can fold an edge back on itself.
    private readonly List<(Vector2 A,Vector2 B,Vector2 C,float Height,int? Limit)> _postedCorners=new();
    private readonly Dictionary<long,List<int>> _cornerPostingCells=new();

    // A road can change speed well beyond the junction. A change within
    // the widened span itself leaves that part of the turn unposted.
    private static int? CornerLimit(RoadSpeedRange[]? limits,float[] stations,int i)
    {
        if(limits==null)return null;
        if(limits.Length==1)return limits[0].Limit;
        float from=stations[i-1]/stations[^1],to=stations[i]/stations[^1];
        foreach(var range in limits)
            if(range.Start<=from && range.End>=to)return range.Limit;
        return null;
    }

    private void AddCornerPosting(int? limit,Vector3 a,Vector3 b,Vector3 c)
    {
        var x=new Vector2(a.X,a.Z);var y=new Vector2(b.X,b.Z);var z=new Vector2(c.X,c.Z);
        // Skip sub-millimetre slivers at the end of a flare. Physics can miss those faces.
        if(z.DistanceSquaredTo(x)<1e-6f || z.DistanceSquaredTo(y)<1e-6f)return;
        AddHarbourSceneryBounds(_cornerPostingCells,new Rect2(x,Vector2.Zero).Expand(y).Expand(z),_postedCorners.Count);
        _postedCorners.Add((x,y,z,(a.Y+b.Y+c.Y)/3,limit));
    }

    private int? CornerPosting(Vector2 at,float height)
    {
        if(!_cornerPostingCells.TryGetValue(HarbourSceneryCellKey(at),out var corners))return null;
        int? posting=null;
        foreach(int index in corners)
        {
            var corner=_postedCorners[index];
            if(Mathf.Abs(corner.Height-height)>1.65f || !Geometry2D.PointIsInsideTriangle(at,corner.A,corner.B,corner.C))continue;
            if(corner.Limit==null || posting!=null && posting!=corner.Limit)return null;
            posting=corner.Limit;
        }
        return posting;
    }

    internal int? VehicleRoadLimit()
    {
        var road=_limitRoad;
        return PostedRoadLimit(Bus.GlobalPosition,-Bus.GlobalTransform.Basis.Z,ref road);
    }

    private int? PostedRoadLimit(Vector3 position,Vector3 forward)
    {
        RoadSpeedRange[]? none=null;
        return PostedRoadLimit(position,forward,ref none);
    }

    // Road is the one that the vehicle was on before, and becomes the one that it is on now.
    private int? PostedRoadLimit(Vector3 position,Vector3 forward,ref RoadSpeedRange[]? road)
    {
        var from=road;road=null;
        var at=new Vector2(position.X,position.Z);
        if(!_roadSpeedIndex.TryGetValue(HarbourSceneryCellKey(at),out var candidates))return CornerPosting(at,position.Y);
        var heading=new Vector2(forward.X,forward.Z).Normalized();

        static int? LimitAt(RoadSpeedSegment segment,float fraction)
        {
            foreach(var range in segment.Ranges)
            {
                if(fraction>=range.End && range.End<1)continue;
                return range.Limit;
            }
            return null;
        }

        var (closest,best,fraction)=ClosestRoadSegment(candidates,at,position.Y,heading,from);
        if(closest<0)return CornerPosting(at,position.Y);
        var nearest=_roadSpeedSegments[closest];
        int? limit=LimitAt(nearest,fraction);
        if(!limit.HasValue || best<0){road=nearest.Ranges;return limit;}

        // Matching neighbouring segments of one road must not hide a posting
        // transition. Only competing roads with different limits are ambiguous, and less so where the lanes of both are known.
        foreach(int candidate in candidates)
        {
            var segment=_roadSpeedSegments[candidate];
            if(ReferenceEquals(segment.Ranges,nearest.Ranges))continue;
            var match=MatchRoadSegment(segment,at,position.Y,heading);
            float ambiguityMargin=segment.Lanes!=null && nearest.Lanes!=null?.01f:.035f;
            if(match.Score<=best+ambiguityMargin && LimitAt(segment,match.Fraction)!=limit)return null;
        }
        road=nearest.Ranges;
        return limit;
    }

    // Every lane of every district road shows the limit of its own road, also where another road runs close beside it: in
    // the middle of the lane, and for a vehicle that drives along it 80 cm to either side of the middle.
    private void CheckLanePostings()
    {
        _roadSpeedIndex??=BuildRoadSpeedIndex();
        int probes=0;var wrong=new List<string>();
        foreach(var (id,ranges) in _districtSpeeds)
        {
            // Both share 200 m of asphalt with a street that the game had before.
            if(id is "TD_103648" or "TD_112149")continue;
            int index=_harbourRoadIndex[id];var points=HarbourRoads[index].Points;
            var (right,station)=RoadSides(points);float length=station[^1];
            foreach(int way in RoadWays[index]!=0?new[]{RoadWays[index]}:new[]{1,-1})
            foreach(float aside in new[]{0,-.8f,.8f})
            {
                var on=new RoadSpeedRange[]?[4];
                for(int step=1;step<points.Count;step++)
                {
                    int i=way>0?step:points.Count-step;
                    float along=(station[i-1]+station[i])/2;
                    if(Mathf.Min(along,length-along)<3)continue;
                    // The first metres of TD_112223 lie on Kowloon City Road, which the game had before.
                    bool shared=id=="TD_112223" && along<10;
                    bool change=ranges.Any(range=>range.End<1 && Mathf.Abs(range.End*length-along)<4);
                    int? limit=ranges.First(range=>along<range.End*length || range.End>=1).Limit;
                    int lane=0;
                    foreach(float middle in LanesAt(index,along).Where(lane=>RoadWays[index]!=0 || lane*way<0))
                    {
                        if(aside==0)on[lane]=null;
                        var found=PostedRoadLimit((points[i-1]+points[i]+(right[i-1]+right[i])*(middle+aside))/2,(points[i]-points[i-1])*way,ref on[lane++]);
                        if(change || shared)continue;
                        probes++;
                        if(found!=limit)wrong.Add($"{id} {HarbourRoads[index].Name} at {along:0} m, lane {middle:0.0}, {aside:0.0} m aside: {found?.ToString()??"none"} for {limit?.ToString()??"none"}");
                    }
                }
            }
        }
        if(wrong.Count>0)throw new InvalidOperationException($"{wrong.Count} of {probes} places in a lane have another speed limit than their road: "+string.Join("; ",wrong.Take(12)));
        GD.Print($"ANTILA_LANE_POSTINGS_OK: {probes} places in the lanes of the district roads show the limit of their own road");
    }

    private void CheckWaterfrontStreetPostings()
    {
        var probes=_hasNativeWaterfrontDirections
            ? new (string,float,int)[]{
                ("-TD_7415",105,50),("-TD_7415",127,80),("-TD_8627",115,80),("-TD_8627",127,50),
                ("-TD_9648",125,50),("-TD_9622",155,50),
                ("-TD_8691",110,80),("-TD_8316",76,80),("-TD_8316",87,50),
                ("-TD_8659",96,80),("-TD_9619",180,80)}
            : new (string,float,int)[]{
                ("TD_9648",125,50),("TD_9622",155,50),("TD_8316",270,50),("TD_8316",299,80),
                ("TD_8659",96,80)};
        CheckSignedCabPostings(probes,true);
        GD.Print($"ANTILA_SHAM_SHUI_PO_POSTINGS_OK: {probes.Length} signed left-lane street and speed readings on the Stonecutters and Lin Cheung drives");
    }

    private void CheckBeaconHillSpeedLimits()
    {
        // Stations are metres from the start of each signed drive, in the native TD travel direction.
        var probes=new (string SignedId,float Station,int Limit)[]{
            ("-TD_108074",150,70),("-TD_260867",60,70),("-TD_260864",150,70),
            ("-TD_260863",24,70),("-TD_108073",14,70),("-TD_260859",40,70),
            ("-TD_260866",29,50),("-TD_260866",40,70),("-TD_260865",55,70),("-TD_260865",64,50),
            ("TD_260840",48,50),("-TD_260840",48,50),("TD_108069",15,50),("-TD_108069",15,50),
            ("-TD_163988",40,50)
        };
        CheckSignedCabPostings(probes);
        GD.Print($"ANTILA_BEACON_HILL_SPEED_LIMITS_OK: {probes.Length} signed left-lane cab postings, including both Lung Kui Road transitions and the lookout return");
    }

    private void CheckShamShuiPoWesternSpeedLimits()
    {
        // Signed travel meets the 80 km/h event about 72 m along the retained Lin Cheung Road section.
        CheckSignedCabPostings(new[]{
            ("-TD_9659",165f,50),("-TD_9647",119f,50),("-TD_9382",25f,50),
            ("-TD_110054",73f,50),("-TD_7377",18f,50),("-TD_8288",64f,50),("-TD_8288",80f,80)
        });
        GD.Print("ANTILA_SHAM_SHUI_PO_WESTERN_SPEED_LIMITS_OK: five new signed roads and the retained 50 to 80 km/h transition");
    }

    private void CheckSignedCabPostings((string SignedId,float Station,int Limit)[] probes,bool checkStreetNames=false,bool rightLane=false)
    {
        var original=Bus.GlobalTransform;
        try
        {
            foreach(var (signedId,station,limit) in probes)
            {
                int index=_harbourRoadIndex[signedId.TrimStart('-')];
                var road=HarbourRoads[index];
                var path=SourcePath(signedId);
                var centre=GradeReviewPoint(path,station);
                var forward=(GradeReviewPoint(path,station+1)-centre).Normalized();
                float offset=(rightLane?1:-1)*BusLaneCenterOffset(road.Width,road.Elevated);
                // The painted lanes follow the local taper. A single-lane connector
                // can share its old nominal kerb position with the through road.
                if(DistrictTapers().TryGetValue(index,out var edges))
                {
                    bool reverse=signedId.StartsWith('-');
                    float at=Mathf.Clamp(reverse?edges.Station[^1]-station:station,0,edges.Station[^1]);
                    var lanes=LanesAt(index,at);
                    offset=(reverse?-1:1)*(rightLane!=reverse?lanes[^1]:lanes[0]);
                }
                var lane=centre+forward.Cross(Vector3.Up)*offset;
                Bus.GlobalTransform=new(Basis.LookingAt(forward,Vector3.Up),lane);
                // Independent probes on adjacent ramps can share the same 3 m street-name cache.
                _streetName=null;
                if(Hud.SpeedLimitBadge!=limit || checkStreetNames && CurrentStreet()!=road.Name)
                    throw new InvalidOperationException($"Expected {road.Name} and {limit} km/h on {signedId} at {station} m, got {CurrentStreet()} and {Hud.SpeedLimitBadge}");
            }
        }
        finally{Bus.GlobalTransform=original;_streetName=null;}
    }

    private void CheckShaTinSpeedLimits()
    {
        if(Hud.SpeedLimitBadge!=70)throw new InvalidOperationException("The Sha Tin drive must start with a 70 km/h badge");
        var shaTinGuide=ActiveFreeDriveGuide;
        var infillGuide=BuildKowloonInfillGuide(WestKowloonInfillIndex);
        var contexts=new (bool FreeDrive,FreeDriveGuide? Guide)[]{
            (false,null),(true,null),(true,shaTinGuide),(true,infillGuide)
        };
        var original=Bus.GlobalTransform;
        bool wasFreeDrive=HarbourDrive;
        var originalGuide=_freeDriveGuide;

        void CheckBadge(Vector3 position,Vector3 heading,int? expected,string road)
        {
            Bus.GlobalTransform=new(Basis.LookingAt(heading,Vector3.Up),position);
            foreach(var (freeDrive,guide) in contexts)
            {
                HarbourDrive=freeDrive;
                _freeDriveGuide=guide;
                if(Hud.SpeedLimitBadge!=expected)
                    throw new InvalidOperationException($"Wrong speed badge on {road} with guide {guide?.Shortcut}: expected {expected}, got {Hud.SpeedLimitBadge}");
            }
        }

        try
        {
            CheckBadge(Map.At(22,-7.3f),Map.Forward(22),50,"Nathan Road");
            CheckBadge(new Vector3(357.514f,.03f,-396.255f),Vector3.Forward,50,"Chatham Road South in the Nathan map");
            CheckBadge(new Vector3(915.18709f,.03f,-1022.21401f),new Vector3(.16177f,0,-.98683f),70,"signed Salisbury Road approach in the Nathan map");
            CheckBadge(new Vector3(1500,430,-6400),Vector3.Forward,null,"off-road hillside");
            CheckBadge(new Vector3(521.828f,.03f,-2272.303f),new Vector3(-.44965f,0,.89320f),70,"Princess Margaret Road beside Chung Man Street");
            CheckBadge(new Vector3(2843.722f,.03f,-5121.597f),new Vector3(-.92006f,0,-.39178f),70,"Tai Hom Road at the diverging carriageways");
            CheckBadge(new Vector3(2096.19f,.03f,-5203.531f),new Vector3(1,0,-.00137f),70,"Lung Cheung Road at the diverging carriageways");
            CheckBadge(new Vector3(3661.094f,.03f,-2699.08f),new Vector3(-.84485f,0,-.535f),null,"overlapping Sheung Yee Road sections");
            // The adjacent lanes of TD_2142 and TD_1643 share asphalt but disagree at the 70 to 50 sign.
            CheckBadge(new Vector3(4222.555f,.384f,535.609f),new Vector3(.92304f,0,.38469f),null,"Island Eastern Corridor changeover");
            foreach(var (id,station,limit) in new (string,float,int?)[]{
                ("TD_106247",.5f,30),("TD_107448",.5f,30),("TD_7668",.35f,100),
                ("TD_107776",.35f,70),("TD_107936",.5f,70),("TD_107937",.5f,70),
                ("TD_107772",.125f,70),("TD_107772",.155f,null),("TD_107772",.3f,null),
                ("TD_107772",.44f,null),("TD_107772",.48f,50),
                ("TD_164284",.19f,70),("TD_164284",.58f,50),
                ("TD_59485",.012f,50),("TD_59485",.48f,80),
                ("TD_60375",.5f,80),("TD_56951",.45f,50),
                ("TD_102695",.5f,30)}) // the turning circle of Pui Man Street, whose line closes
            {
                var points=HarbourRoads[_harbourRoadIndex[id]].Points;
                float length=0;
                for(int i=1;i<points.Count;i++)
                    length+=new Vector2(points[i].X-points[i-1].X,points[i].Z-points[i-1].Z).Length();
                float left=length*station;
                for(int i=1;i<points.Count;i++)
                {
                    var a=points[i-1];var b=points[i];
                    var delta=b-a;
                    float step=new Vector2(delta.X,delta.Z).Length();
                    if(left>step){left-=step;continue;}
                    var sample=a.Lerp(b,left/step);
                    CheckBadge(sample,delta,limit,$"{id} at {station}");
                    CheckBadge(sample+Vector3.Up*60,delta,null,$"above {id} at {station}");
                    if(id=="TD_107772" && station==.3f)
                        CheckBadge(sample-delta.Cross(Vector3.Up).Normalized()*1.8f,delta,null,"left lane in the unverified interval");
                    break;
                }
            }
        }
        finally
        {
            HarbourDrive=wasFreeDrive;
            _freeDriveGuide=originalGuide;
            Bus.GlobalTransform=original;
        }
        GD.Print("ANTILA_SHA_TIN_SPEED_BADGE_OK: 30/50/70/80/100 km/h, off-road and unverified sections across guides and service");
    }
}
