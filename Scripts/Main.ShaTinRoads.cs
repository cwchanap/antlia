using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using FileAccess=Godot.FileAccess;

public partial class Main
{
    private const float ShaTinMaximumGrade=.085f,ShaTinTunnelHeight=5.6f;
    // The hill lanes above Kowloon, the only 6 m carriageways, are steeper than any bus road.
    private const float HillLaneWidth=6,HillLaneMaximumGrade=.15f;
    private const string ShaTinRoadPath="res://Data/sha-tin-roads.json";
    // The road data names these tubes after their highway. Each name belongs to the section where the lining starts.
    private static readonly Dictionary<string,(string Chinese,string English)> TunnelNames=new(StringComparer.Ordinal)
    {
        ["TD_93492"]=("大欖隧道","Tai Lam Tunnel"),["TD_108997"]=("大欖隧道","Tai Lam Tunnel"),
        ["TD_267200"]=("屯門至赤鱲角隧道","Tuen Mun–Chek Lap Kok Tunnel"),["TD_267283"]=("屯門至赤鱲角隧道","Tuen Mun–Chek Lap Kok Tunnel")
    };
    private sealed record ShaTinRoad(string Id,string Name,float Width,int SourceLevel,Vector2[] Alignment)
    {
        public bool Tunnel=>SourceLevel<0;
        public bool Elevated=>SourceLevel>0;
        public bool ChunShekDivider=>Id is "TD_59043" or "TD_58080";
        public List<Vector3> Points {get;set;}=new();
    }

    private readonly List<ShaTinRoad> _shaTinRoads=new();
    private readonly List<(Vector3 From,Vector3 To,float Width)> _shaTinSurfaceSpans=new();
    private readonly List<(Vector3 From,Vector3 To,float Width)> _shaTinTunnelSpans=new();
    private readonly List<(Vector3 From,Vector3 To,float Width)> _shaTinPortalSpans=new();
    private readonly List<(Vector3 From,Vector3 To,float Width)> _shaTinDeckSpans=new();
    private readonly List<(string Deck,Vector3 Upper,Vector3 Lower)> _shaTinDeckCrossings=new();
    private string[][] _shaTinPhysicalDrivePaths=Array.Empty<string[]>();
    private string[] _shaTinOutwardIds=>_shaTinPhysicalDrivePaths.Length==2?_shaTinPhysicalDrivePaths[0]:Array.Empty<string>();
    private string[] _shaTinReturnIds=>_shaTinPhysicalDrivePaths.Length==2?_shaTinPhysicalDrivePaths[1]:Array.Empty<string>();
    private bool HasShaTinRoads=>_shaTinRoads.Count>0;

    private bool IsShaTinRoadFloor(string? name)
    {
        // A wheel on a shared junction can land on either asphalt mesh.
        // DistrictStructure and the terrain are never road support.
        if(name?.StartsWith("DistrictRoad_",StringComparison.Ordinal)==true)return true;
        if(name==null || !name.StartsWith("Road_",StringComparison.Ordinal))return false;
        string id=name[5..];
        return _shaTinRoads.Any(road=>road.Id==id);
    }

    private void LoadShaTinRoads(JsonElement extension)
    {
        if(!FileAccess.FileExists(ShaTinRoadPath))return;
        using var data=JsonDocument.Parse(FileAccess.GetFileAsBytes(ShaTinRoadPath));
        var package=data.RootElement;
        if(package.GetProperty("metadata").GetProperty("version").GetInt32()!=1)
            throw new Exception("Unsupported Sha Tin roads edition");
        var fresh=new Dictionary<string,ShaTinRoad>(StringComparer.Ordinal);
        foreach(var row in package.GetProperty("roads").EnumerateArray().Concat(extension.EnumerateArray()))
        {
            var id=row.GetProperty("id").GetString()!;
            var name=row.GetProperty("name").GetString()!;
            var width=row.GetProperty("width").GetSingle();
            int level=row.GetProperty("source_level").GetInt32();
            bool tunnel=row.TryGetProperty("tunnel",out var flag) && flag.GetBoolean();
            var points=row.GetProperty("points").EnumerateArray()
                .Select(p=>new Vector2(p[0].GetSingle(),p[1].GetSingle())).ToArray();
            var road=new ShaTinRoad(id,name,width,level,points);
            if(!id.StartsWith("TD_",StringComparison.Ordinal) || id.Length<=3 || id.Skip(3).Any(c=>!char.IsAsciiDigit(c)) ||
                string.IsNullOrWhiteSpace(name) || !float.IsFinite(width) || width<3.1f || width>30 ||
                level is < -1 or > 1 || tunnel!=road.Tunnel ||
                points.Length<2 || points.Any(p=>!p.IsFinite() || !HarbourBounds.HasPoint(p)) ||
                points.Zip(points.Skip(1),(a,b)=>a.DistanceTo(b)).Any(distance=>distance<.003f) ||
                _harbourRoadIndex.ContainsKey(id) || !fresh.TryAdd(id,road))
                throw new Exception("Invalid or repeated Sha Tin road "+id);
            _shaTinRoads.Add(road);
        }
        if(_shaTinRoads.Count(road=>road.Tunnel)!=2)
            throw new Exception("Sha Tin requires both reviewed Lion Rock Tunnel bores");
        _shaTinPhysicalDrivePaths=package.GetProperty("physical_drive_paths").EnumerateArray()
            .Select(path=>DirectedPaths(path.EnumerateArray().Select(id=>id.GetString()!).ToArray()).Single()).ToArray();
        if(_shaTinPhysicalDrivePaths.Length!=2)
            throw new Exception("Sha Tin requires an outward and return itinerary");
        var witnessedBores=new HashSet<string>(StringComparer.Ordinal);
        var anchors=new Dictionary<Vector2,float>();
        foreach(var path in _shaTinPhysicalDrivePaths)
        {
            if(path.Length<2 || path.Any(id=>string.IsNullOrWhiteSpace(id) || id.StartsWith("--",StringComparison.Ordinal)))
                throw new Exception("Sha Tin physical witnesses require signed road sequences");
            var members=path.Select(id=>id.TrimStart('-')).ToArray();
            var bores=members.Where(id=>fresh.TryGetValue(id,out var road) && road.Tunnel).Distinct().ToArray();
            if(bores.Length==1)witnessedBores.Add(bores[0]);
            for(int i=1;i<members.Length;i++)
            {
                bool oldFrom=_harbourRoadIndex.TryGetValue(members[i-1],out int before);
                bool oldTo=_harbourRoadIndex.TryGetValue(members[i],out int after);
                if(oldFrom==oldTo)continue;
                var retained=HarbourRoads[oldFrom?before:after].Points;
                var road=fresh[oldFrom?members[i]:members[i-1]];
                var oldPoint=oldFrom?(path[i-1].StartsWith('-')?retained[0]:retained[^1]):
                    (path[i].StartsWith('-')?retained[^1]:retained[0]);
                var newPoint=oldFrom?(path[i].StartsWith('-')?road.Alignment[^1]:road.Alignment[0]):
                    (path[i-1].StartsWith('-')?road.Alignment[0]:road.Alignment[^1]);
                if(road.Tunnel || newPoint.DistanceTo(new(oldPoint.X,oldPoint.Z))>=.12f ||
                    anchors.TryGetValue(newPoint,out var prior) && Mathf.Abs(prior-oldPoint.Y)>.001f)
                    throw new Exception("Sha Tin connection does not match its retained road endpoint: "+road.Id);
                anchors[newPoint]=oldPoint.Y;
            }
        }
        if(witnessedBores.Count!=2 || anchors.Count==0)
            throw new Exception("Sha Tin roads require a signed drive through each bore and a retained access point");

        FitShaTinRoadProfiles(anchors);
        foreach(var road in _shaTinRoads)
        {
            _harbourRoadIndex.Add(road.Id,HarbourRoads.Count);
            HarbourRoads.Add((road.Name,road.Tunnel,road.Elevated,road.Width,road.Points));
        }
        if(SourcePath(_shaTinOutwardIds)[^1].DistanceTo(SourcePath(_shaTinReturnIds)[0])>=.12f)
            throw new Exception("The Sha Tin outward and return itineraries must meet in Tai Wai");
        GD.Print($"ANTILA_SHA_TIN_ROADS: {_shaTinRoads.Count} official road sections, 2 covered bores, "+
            $"{anchors.Count} retained connections and {_shaTinPhysicalDrivePaths.Length} signed witnesses");
    }

    private void FitShaTinRoadProfiles(Dictionary<Vector2,float> anchors)
    {
        var nodes=new Dictionary<Vector2,int>();
        var adjacency=new List<List<(int Node,float Distance)>>();
        var heights=new List<float>();
        var fixedNodes=new HashSet<int>();
        var gradePins=new HashSet<int>();
        int Node(Vector2 point)
        {
            if(nodes.TryGetValue(point,out int index))return index;
            index=nodes.Count;
            nodes.Add(point,index);
            adjacency.Add(new());
            bool fixedHeight=anchors.TryGetValue(point,out float height);
            if(fixedHeight)fixedNodes.Add(index);
            else height=ShaTinSurveyHeight(point);
            if(!float.IsFinite(height))throw new Exception("Missing Sha Tin height survey at "+point);
            heights.Add(height);
            return index;
        }
        foreach(var road in _shaTinRoads.Where(road=>!road.Tunnel))
            for(int i=1;i<road.Alignment.Length;i++)
            {
                var p=road.Alignment[i-1];
                var q=road.Alignment[i];
                int a=Node(p),b=Node(q);
                float distance=p.DistanceTo(q);
                adjacency[a].Add((b,distance));
                adjacency[b].Add((a,distance));
            }

        // Even nearby survey points can sample different levels of a cut or embankment.
        // Smooth along the reviewed surface graph before fitting its maximum vehicle grade.
        var smoothed=heights.ToArray();
        for(int pass=0;pass<12;pass++)
        {
            for(int i=0;i<smoothed.Length;i++)
            {
                smoothed[i]=heights[i];
                if(fixedNodes.Contains(i))continue;
                float sum=0,weight=0;
                foreach(var (neighbor,distance) in adjacency[i])
                {
                    sum+=heights[neighbor]/distance;
                    weight+=1/distance;
                }
                smoothed[i]=Mathf.Lerp(heights[i],sum/weight,.6f);
            }
            for(int i=0;i<smoothed.Length;i++)heights[i]=smoothed[i];
        }
        const float retainedApproachEasing=18;
        foreach(var road in _shaTinRoads.Where(road=>road.SourceLevel==0))
            foreach(bool start in new[]{true,false})
            {
                var line=road.Alignment;
                if(!anchors.TryGetValue(line[start?0:line.Length-1],out float anchor) || Mathf.Abs(anchor)>.001f)continue;
                float distance=0;
                for(int i=1;i<line.Length && distance<retainedApproachEasing;i++)
                {
                    int at=start?i:line.Length-1-i;
                    distance+=line[at].DistanceTo(line[start?at-1:at+1]);
                    float eased=Mathf.Min(distance,retainedApproachEasing);
                    float rise=ShaTinMaximumGrade*(eased*eased/(2*retainedApproachEasing)+distance-eased);
                    int node=nodes[line[at]];
                    heights[node]=Mathf.Min(heights[node],anchor+rise);
                    gradePins.Add(node);
                }
            }
        var roadDegree=adjacency.Select(edges=>edges.Count).ToArray();
        var forks=_shaTinRoads.Where(road=>road.SourceLevel==0)
            .SelectMany(road=>new[]{(Point:road.Alignment[0],Road:road,Start:true),
                (Point:road.Alignment[^1],Road:road,Start:false)})
            .GroupBy(ending=>ending.Point).Where(group=>group.Count()>=3).ToArray();
        foreach(var fork in forks)
        {
            int center=nodes[fork.Key];
            gradePins.Add(center);
            foreach(var (_,road,start) in fork)
            {
                var line=road.Alignment;
                float distance=0;
                // Equalise the full shoulder span before the distinct grades diverge.
                // Zero-length graph constraints also join the aprons of very short adjoining arms.
                // Transition from level pavement to the hill over several bus
                // lengths at both Sha Tin Tau forks. Keep the Hung Mui Kuk fit.
                float easing=road.Id=="TD_57201" && !start?12:
                    road.Id is "TD_56804" or "TD_58555" or "TD_56950"?36:0;
                float run=0;
                for(int i=1;i<line.Length && (distance<road.Width/2+4 || run<easing);i++)
                {
                    int at=start?i:line.Length-1-i;
                    float step=line[at].DistanceTo(line[start?at-1:at+1]);
                    if(distance>=road.Width/2+4)run+=step;
                    distance+=step;
                    int neighbor=nodes[line[at]];
                    if(run==0 || !_sunTinWaiRoads.Contains(road.Id))gradePins.Add(neighbor);
                    float effectiveRun=run==0?0:run*run/(2*easing);
                    adjacency[center].Add((neighbor,effectiveRun));
                    adjacency[neighbor].Add((center,effectiveRun));
                }
            }
        }
        GD.Print($"ANTILA_SHA_TIN_JUNCTIONS: {forks.Length} level multiarm joins");
        var lowPoints=new PriorityQueue<int,float>();
        for(int i=0;i<heights.Count;i++)lowPoints.Enqueue(i,heights[i]);
        while(lowPoints.TryDequeue(out int node,out float from))
        {
            if(from!=heights[node])continue;
            foreach(var (neighbor,distance) in adjacency[node])
            {
                float ceiling=from+distance*ShaTinMaximumGrade;
                if(ceiling>=heights[neighbor]-.0001f)continue;
                if(fixedNodes.Contains(neighbor))throw new Exception("Sha Tin surface grade cannot reach a retained road");
                heights[neighbor]=ceiling;
                lowPoints.Enqueue(neighbor,ceiling);
            }
        }

        // The centreline archive records structural level, not metric height. Keep
        // existing flat approach anchors and fit sufficient clearance at real crossings.
        var highPoints=new PriorityQueue<int,float>();
        void Raise(int node,float height)
        {
            if(height<=heights[node]+.0001f)return;
            if(fixedNodes.Contains(node))throw new Exception("Sha Tin deck grade cannot reach a retained road");
            heights[node]=height;
            highPoints.Enqueue(node,-height);
        }
        float HeightOn(ShaTinRoad road,int edge,Vector2 point)
        {
            var a=road.Alignment[edge-1];
            var b=road.Alignment[edge];
            float along=Mathf.Clamp((point-a).Dot(b-a)/(b-a).LengthSquared(),0,1);
            return Mathf.Lerp(heights[nodes[a]],heights[nodes[b]],along);
        }
        var crossings=new List<(ShaTinRoad Upper,int DeckEdge,ShaTinRoad Lower,int LowerEdge,Vector2 Point)>();
        var grounds=_shaTinRoads.Where(road=>road.SourceLevel==0).ToArray();
        foreach(var bridge in _shaTinRoads.Where(road=>road.Elevated))
        {
            var at=bridge.Alignment[bridge.Alignment.Length/2];
            gradePins.Add(nodes[at]);
            Raise(nodes[at],ShaTinSurveyHeight(at)+5.6f);
            foreach(var ground in grounds)
                for(int i=1;i<bridge.Alignment.Length;i++)
                    for(int j=1;j<ground.Alignment.Length;j++)
                    {
                        var upperA=bridge.Alignment[i-1];var upperB=bridge.Alignment[i];
                        var lowerA=ground.Alignment[j-1];var lowerB=ground.Alignment[j];
                        var result=Geometry2D.SegmentIntersectsSegment(upperA,upperB,lowerA,lowerB);
                        if(result.VariantType==Variant.Type.Nil)continue;
                        var point=result.AsVector2();
                        bool upperJoin=point.DistanceTo(bridge.Alignment[0])<.12f || point.DistanceTo(bridge.Alignment[^1])<.12f;
                        bool lowerJoin=point.DistanceTo(ground.Alignment[0])<.12f || point.DistanceTo(ground.Alignment[^1])<.12f;
                        if(upperJoin && lowerJoin)continue;
                        float required=HeightOn(ground,j,point)+6.3f;
                        Raise(nodes[upperA],required);
                        Raise(nodes[upperB],required);
                        gradePins.Add(nodes[upperA]);gradePins.Add(nodes[upperB]);
                        gradePins.Add(nodes[lowerA]);gradePins.Add(nodes[lowerB]);
                        crossings.Add((bridge,i,ground,j,point));
                    }
        }
        // TD_58097 closes the downhill side of Hung Mui Kuk Road. Keep its
        // two previously independent ends within a continuous 7.5% descent.
        int descent=nodes[_shaTinRoads.Single(r=>r.Id=="TD_59081").Alignment[0]];
        int merge=nodes[_shaTinRoads.Single(r=>r.Id=="TD_56784").Alignment[0]];
        const float descentRun=28.15f*.075f/ShaTinMaximumGrade;
        adjacency[descent].Add((merge,descentRun));
        Raise(merge,heights[descent]-descentRun*ShaTinMaximumGrade);
        while(highPoints.TryDequeue(out int node,out float negativeHeight))
        {
            if(-negativeHeight!=heights[node])continue;
            foreach(var (neighbor,distance) in adjacency[node])
                Raise(neighbor,heights[node]-distance*ShaTinMaximumGrade);
        }
        gradePins.UnionWith(fixedNodes);
        var extensionNodes=new HashSet<int>();
        foreach(var road in _shaTinRoads.Where(road=>!road.Tunnel))
        {
            if(_sunTinWaiRoads.Contains(road.Id))
            {
                // Two-arm section boundaries on the hill share one height and
                // can relax together. The level forks above remain pinned.
                foreach(var point in road.Alignment)extensionNodes.Add(nodes[point]);
                continue;
            }
            gradePins.Add(nodes[road.Alignment[0]]);
            gradePins.Add(nodes[road.Alignment[^1]]);
        }
        // The slope cap still permits a steep descent immediately followed by a
        // steep climb. Ease those short vertical bends for the rigid bus body.
        // Keep the original twelve passes elsewhere. The closely spaced hill
        // samples need a longer smoothing window across the estate hairpins.
        var free=Enumerable.Range(0,heights.Count).Where(i=>!gradePins.Contains(i)).ToArray();
        for(int pass=0;pass<100;pass++)
        {
            if(pass==12)free=free.Where(extensionNodes.Contains).ToArray();
            for(int i=0;i<free.Length;i++)
            {
                int node=free[pass%2==0?i:free.Length-1-i];
                float lower=float.NegativeInfinity,upper=float.PositiveInfinity,sum=0,weight=0;
                for(int j=0;j<adjacency[node].Count;j++)
                {
                    var (neighbor,distance)=adjacency[node][j];
                    float height=heights[neighbor],limit=ShaTinMaximumGrade*distance;
                    lower=Mathf.Max(lower,height-limit);
                    upper=Mathf.Min(upper,height+limit);
                    // Fork constraints cap the rise without adding new road neighbours.
                    if(j>=roadDegree[node])continue;
                    sum+=height/distance;
                    weight+=1/distance;
                }
                if(lower<=upper)heights[node]=Mathf.Clamp(Mathf.Lerp(heights[node],sum/weight,.6f),lower,upper);
            }
        }
        // The Lion Rock exit used to dip to an isolated low point at this
        // merge. Ease from the new descent to the existing tunnel approach.
        var exit=_shaTinRoads.Single(r=>r.Id=="TD_56784").Alignment;
        var distances=new float[exit.Length];
        for(int i=1;i<exit.Length;i++)distances[i]=distances[i-1]+exit[i].DistanceTo(exit[i-1]);
        float head=heights[merge],tail=heights[nodes[exit[^1]]];
        for(int i=1;i<exit.Length-1;i++)
        {
            float t=distances[i]/distances[^1];
            heights[nodes[exit[i]]]=Mathf.Lerp(head,tail,ShaTinFeather(t))+
                distances[^1]*t*(1-t)*(.075f*(1-t)-ShaTinMaximumGrade*t);
        }
        foreach(var (deck,deckEdge,ground,groundEdge,at) in crossings)
        {
            float upper=HeightOn(deck,deckEdge,at),lower=HeightOn(ground,groundEdge,at);
            if(upper-lower-.5f<4.55f)throw new Exception("Sha Tin bridge lacks clearance over "+ground.Id);
            _shaTinDeckCrossings.Add((deck.Id,new(at.X,upper,at.Y),new(at.X,lower,at.Y)));
        }

        float SurfaceHeight(Vector2 point)
        {
            if(nodes.TryGetValue(point,out int index))return heights[index];
            float best=.12f;
            float found=float.NaN;
            foreach(var (location,node) in nodes)
            {
                float distance=location.DistanceTo(point);
                if(distance>=best)continue;
                best=distance;
                found=heights[node];
            }
            if(!float.IsFinite(found))throw new Exception("Lion Rock portal has no reviewed surface approach at "+point);
            return found;
        }
        float PortalGrade(Vector2 portal,bool entering)
        {
            foreach(var approach in grounds)
            {
                var line=approach.Alignment;
                bool fromStart=line[0].DistanceTo(portal)<.12f;
                if(!fromStart && line[^1].DistanceTo(portal)>=.12f)continue;
                var at=fromStart?line[0]:line[^1];
                var inside=fromStart?line[1]:line[^2];
                float away=(heights[nodes[inside]]-heights[nodes[at]])/at.DistanceTo(inside);
                return entering?-away:away;
            }
            throw new Exception("Lion Rock portal requires a signed ground approach to fit its grade");
        }
        foreach(var road in _shaTinRoads)
        {
            var points=road.Alignment;
            if(!road.Tunnel)
            {
                road.Points=points.Select(point=>new Vector3(point.X,heights[nodes[point]],point.Y)).ToList();
                continue;
            }
            var stations=new float[points.Length];
            for(int i=1;i<points.Length;i++)stations[i]=stations[i-1]+points[i].DistanceTo(points[i-1]);
            float start=SurfaceHeight(points[0]),finish=SurfaceHeight(points[^1]);
            float length=stations[^1],blend=Mathf.Min(32,length/4);
            float startGrade=PortalGrade(points[0],true),endGrade=PortalGrade(points[^1],false);
            float grade=(finish-start-(startGrade+endGrade)*blend/2)/(length-blend);
            if(Mathf.Abs(grade)>ShaTinMaximumGrade)
                throw new Exception("Lion Rock Tunnel floor cannot meet its surveyed portals at the approved grade");
            float firstBlend=start+(startGrade+grade)*blend/2;
            float lastBlend=finish-(grade+endGrade)*blend/2;
            float FloorAt(float station)
            {
                if(station<=blend)return start+startGrade*station+(grade-startGrade)*station*station/(2*blend);
                if(station<length-blend)return firstBlend+grade*(station-blend);
                float tail=station-(length-blend);
                return lastBlend+grade*tail+(endGrade-grade)*tail*tail/(2*blend);
            }
            road.Points=points.Select((point,i)=>new Vector3(point.X,FloorAt(stations[i]),point.Y)).ToList();
            // Use identically fitted endpoint values on both sides of each portal weld.
            road.Points[0]=new(points[0].X,start,points[0].Y);
            road.Points[^1]=new(points[^1].X,finish,points[^1].Y);
        }
    }

    private static Vector3[] ShaTinRoadSides(List<Vector3> points)
        =>points.Select((_,i)=>(points[Math.Min(i+1,points.Count-1)]-points[Math.Max(0,i-1)])
            .Cross(Vector3.Up).Normalized()).ToArray();

    private static List<Vector3> ShaTinMeshSamples(ShaTinRoad road)
    {
        var source=road.Points;
        var distance=new float[source.Count];
        for(int i=1;i<source.Count;i++)distance[i]=distance[i-1]+source[i-1].DistanceTo(source[i]);
        // At near-square terminal turns the inside miter extends up to 6 m
        // along the street. Keep the neighbouring cross-section beyond it.
        bool tight=road.Id is "TD_56950" or "TD_57240" or "TD_59973" or "TD_164234" or
            "TD_164489" or "TD_164494" or "TD_164496" or "TD_268527";
        int count=tight?Math.Max(1,Mathf.FloorToInt(distance[^1]/7)):Mathf.CeilToInt(distance[^1]/4);
        var points=new List<Vector3>(count+1){source[0]};
        int segment=1;
        for(int i=1;i<count;i++)
        {
            float at=distance[^1]*i/count;
            while(at>distance[segment])segment++;
            float t=(at-distance[segment-1])/(distance[segment]-distance[segment-1]);
            points.Add(source[segment-1].Lerp(source[segment],t));
        }
        points.Add(source[^1]);
        return points;
    }

    private static (float[] Left,float[] Right) ShaTinParallelInsets(ShaTinRoad road,List<Vector3> own,
        Vector3[] sides,ShaTinRoad peer,List<Vector3> opposite)
    {
        var left=new float[own.Count];
        var right=new float[own.Count];
        float halfWidth=road.Width/2;
        float needed=BusLaneCenterOffset(road.Width,road.Elevated)+BusEnvelopeWidth/2+.2f;
        // Ground-level shoulders also need separation on divided roads.
        bool wideDivider=road.Id is "TD_56942" or "TD_56943";
        bool lowApproach=road.Id is "TD_57381" or "TD_59197";
        bool gradedFork=road.Id is "TD_57201" or "TD_58094";
        bool dividedCarriageway=wideDivider || lowApproach || gradedFork || road.ChunShekDivider;
        for(int i=0;i<own.Count;i++)
        {
            var at=new Vector2(own[i].X,own[i].Z);
            var side=new Vector2(sides[i].X,sides[i].Z).Normalized();
            var closest=at;
            float best=float.PositiveInfinity;
            float peerHeight=0,parallel=0;
            for(int j=1;j<opposite.Count;j++)
            {
                var a=opposite[j-1];var b=opposite[j];
                var origin=new Vector2(a.X,a.Z);
                var axis=new Vector2(b.X-a.X,b.Z-a.Z);
                float along=Mathf.Clamp((at-origin).Dot(axis)/axis.LengthSquared(),0,1);
                var point=origin+axis*along;
                float distance=at.DistanceSquaredTo(point);
                if(distance>=best)continue;
                best=distance;closest=point;
                peerHeight=Mathf.Lerp(a.Y,b.Y,along);
                parallel=Mathf.Abs(side.Dot(new Vector2(-axis.Y,axis.X).Normalized()));
            }
            float lateral=(closest-at).Dot(side);
            float margin=Mathf.Abs(lateral)/2-(wideDivider?1.25f:.12f);
            if(dividedCarriageway)margin=Mathf.Max(needed,margin);
            if(parallel<(gradedFork?.75f:.94f) || margin<needed || margin>=halfWidth ||
                (lowApproach || gradedFork) && Mathf.Abs(lateral)<.001f ||
                !dividedCarriageway && (!road.Elevated || !peer.Elevated) && Mathf.Abs(peerHeight-own[i].Y)<.1f)continue;
            if(lateral<0)left[i]=Mathf.Max(0,halfWidth-margin);
            else right[i]=Mathf.Max(0,halfWidth-margin);
        }
        return (left,right);
    }

    private void BuildShaTinRoadMeshes()
    {
        var model=new Node3D {Name="ShaTinRoads"};
        using var banks=new SurfaceTool();
        banks.Begin(Mesh.PrimitiveType.Triangles);
        AddChild(model);
        var asphalt=new StandardMaterial3D {AlbedoTexture=GD.Load<Texture2D>("res://Assets/Textures/asphalt.png"),Roughness=.94f};
        var concrete=Formwork();
        var marking=Material("e4decb",.95f);
        // Only surveyed opposing carriageways with overlapping modeled shoulders.
        var parallelPairs=new (string A,string B)[]{
            ("TD_59043","TD_58080"), // Sha Tin Tau Road at Chun Shek
            ("TD_285596","TD_285602"),("TD_56943","TD_56942"),("TD_56951","TD_61350"),("TD_57201","TD_58094"),
            ("TD_57381","TD_59197"),("TD_59485","TD_60375"),("TD_59506","TD_56784"),("TD_59507","TD_58562")
        };
        var oppositeRoads=parallelPairs.SelectMany(pair=>new[]{pair,(A:pair.B,B:pair.A)})
            .ToDictionary(pair=>pair.A,pair=>pair.B,StringComparer.Ordinal);
        var roadsById=_shaTinRoads.ToDictionary(road=>road.Id,StringComparer.Ordinal);
        // Even spacing keeps narrow final source samples from folding the full-width strip.
        // The route and HUD continue to use the exact compact centreline samples.
        var modeled=_shaTinRoads.ToDictionary(road=>road.Id,road=>ShaTinMeshSamples(road),StringComparer.Ordinal);
        var sides=modeled.ToDictionary(row=>row.Key,row=>ShaTinRoadSides(row.Value),StringComparer.Ordinal);
        var joints=new Dictionary<Vector3,List<(ShaTinRoad Road,int Index,int Sign)>>();
        foreach(var road in _shaTinRoads)
        {
            var points=modeled[road.Id];
            foreach(var (index,sign) in new[]{(0,1),(points.Count-1,-1)})
            {
                var point=points[index];
                if(!joints.TryGetValue(point,out var at))joints[point]=at=new();
                at.Add((road,index,sign));
            }
        }
        foreach(var joint in joints.Values)
        {
            // Weld the two through sections across the level terminus fork.
            // The side road ends on this apron and keeps its own tangent.
            var arms=joint.Count==3 && joint.Any(a=>a.Road.Id=="TD_56950")
                ?joint.Where(a=>a.Road.Id!="TD_56950").ToList():joint;
            if(arms.Count!=2 || arms[0].Road.Id==arms[1].Road.Id)continue;
            var (a,i,asign)=arms[0];
            var (b,j,bsign)=arms[1];
            var left=sides[a.Id][i]*asign;
            var right=sides[b.Id][j]*bsign;
            var direction=(left-right).Normalized();
            float projection=direction.Dot(left);
            if(projection<=.5f)continue;
            var miter=direction/projection;
            sides[a.Id][i]=miter*asign;
            sides[b.Id][j]=-miter*bsign;
        }
        foreach(var road in _shaTinRoads)
        {
            var points=modeled[road.Id];
            var right=sides[road.Id];
            var stations=new float[points.Count];
            for(int i=1;i<points.Count;i++)
            {
                var a=points[i-1];var b=points[i];
                stations[i]=stations[i-1]+a.DistanceTo(b);
                if(road.Tunnel)_shaTinTunnelSpans.Add((a,b,road.Width));
                else if(road.Elevated)_shaTinDeckSpans.Add((a,b,road.Width));
                else _shaTinSurfaceSpans.Add((a,b,road.Width));
            }
            float edge=road.Width/2;
            (float[] Left,float[] Right)? insets=oppositeRoads.TryGetValue(road.Id,out var opposite) &&
                roadsById.TryGetValue(opposite,out var peer)?ShaTinParallelInsets(road,points,right,peer,modeled[peer.Id]):null;
            // The rear tyres on 281 need space at Tai Wai Station and at the
            // two short joins on Sha Tin Tau Road and Che Kung Miu Road.
            if(road.Id is "TD_164494" or "TD_59043" or "TD_58101")
            {
                insets??=(new float[points.Count],new float[points.Count]);
                var left=insets.Value.Left;
                if(road.Id=="TD_164494")
                    for(int i=1;i<=4;i++)left[i]=left[^(i+1)]=-.45f;
                else left[0]=left[1]=-.25f;
            }
            uint layer=road.Tunnel?2u:1u;
            BuildShaTinStrip(model,"Road_"+road.Id,points,right,stations,-edge,.035f,edge,.035f,asphalt,layer,
                insets:insets,banks:road.Elevated || road.Tunnel?null:banks);
            // Close the median at the same inset as the asphalt and edge line.
            if(road.ChunShekDivider)
                BuildShaTinStrip(model,"Median_"+road.Id,points,right,stations,edge,.035f,edge,-3,concrete,layer,false,10,insets);
            float trim=road.Tunnel?0:3.5f;
            if(stations[^1]>trim*2+4)
            {
                BuildShaTinStrip(model,"ShaTinEdgeLeft_"+road.Id,points,right,stations,
                    -edge+.46f,.06f,-edge+.62f,.06f,marking,layer,false,trim,insets);
                BuildShaTinStrip(model,"ShaTinEdgeRight_"+road.Id,points,right,stations,
                    edge-.62f,.06f,edge-.46f,.06f,marking,layer,false,trim,insets);
            }
            if(road.Elevated)
            {
                BuildShaTinStrip(model,"ShaTinSoffit_"+road.Id,points,right,stations,edge,-.5f,-edge,-.5f,concrete,1,insets:insets);
                BuildShaTinStrip(model,"ShaTinDeckLeft_"+road.Id,points,right,stations,-edge,.035f,-edge,-.5f,concrete,1,insets:insets);
                BuildShaTinStrip(model,"ShaTinDeckRight_"+road.Id,points,right,stations,edge,-.5f,edge,.035f,concrete,1,insets:insets);
            }
            if(road.Elevated && insets==null)FitDeck(points,road.Width);
            if(!road.Tunnel)continue;
            BuildShaTinCover(model,road.Id,road.Width,points,right,stations,"獅子山隧道","Lion Rock Tunnel",new[]{(0,points.Count-1)});
        }
        banks.Index();
        model.AddChild(new MeshInstance3D {Name="ShaTinBanks",Mesh=banks.Commit(),MaterialOverride=concrete});
    }

    // The lining covers the given point ranges, which follow on from each other. It may be only part of a road.
    private void BuildShaTinCover(Node3D model,string id,float width,List<Vector3> points,Vector3[] right,
        float[] stations,string chinese,string english,(int From,int To)[] pieces,bool start=true,bool end=true)
    {
        float edge=width/2;
        int first=pieces[0].From,last=pieces[^1].To;
        var tiles=new StandardMaterial3D {AlbedoTexture=GD.Load<Texture2D>("res://Assets/Textures/tunnel-tiles.png"),
            Roughness=.82f,CullMode=BaseMaterial3D.CullModeEnum.Disabled};
        var concrete=Formwork();
        concrete.CullMode=BaseMaterial3D.CullModeEnum.Disabled;
        int own=_harbourRoadIndex[id];
        FitTunnel(points.GetRange(first,last-first+1),width,own);
        for(int k=0;k<pieces.Length;k++)
        {
            var (from,to)=pieces[k];
            var line=points.GetRange(from,to-from+1);
            var sides=right[from..(to+1)];var along=stations[from..(to+1)];
            var name=pieces.Length==1?id:$"{id}_{k}";
            Func<int,IEnumerable<(float,float)>> Wall(float offset)
                =>i=>ClearWall(line[i-1]+sides[i-1]*offset,line[i]+sides[i]*offset,own);
            BuildShaTinStrip(model,"ShaTinWallLeft_"+name,line,sides,along,-edge,ShaTinTunnelHeight,-edge,.035f,tiles,2,parts:Wall(-edge));
            BuildShaTinStrip(model,"ShaTinWallRight_"+name,line,sides,along,edge,.035f,edge,ShaTinTunnelHeight,tiles,2,parts:Wall(edge));
            IEnumerable<(float,float)> Ceiling(int i)
            {
                if(!RoofCrosses(line[i-1],line[i],sides[i-1],sides[i],own))yield return (0,1);
            }
            BuildShaTinStrip(model,"ShaTinCeiling_"+name,line,sides,along,edge,ShaTinTunnelHeight,-edge,ShaTinTunnelHeight,concrete,2,parts:Ceiling);
        }
        void Portal(Vector3 at,Vector3 forward,string suffix)
        {
            var facade=new Node3D {
                Name="ShaTinPortal_"+id+"_"+suffix,Position=at,
                Rotation=new(0,Mathf.Atan2(-forward.X,-forward.Z),0)
            };
            model.AddChild(facade);
            Box(facade,new(0,ShaTinTunnelHeight+.35f,0),new(width+1.4f,.7f,1.15f),"a3a9a2");
            if(suffix=="Entry")
            {
                // The entire sign sits above the modeled 5.6 m vehicle opening.
                Box(facade,new(0,6.4f,.62f),new(Mathf.Min(9.5f,width+1.4f),1.55f,.16f),"f4f1dc");
                Box(facade,new(0,6.4f,.71f),new(Mathf.Min(9.35f,width+1.25f),1.41f,.04f),"174687");
                Label(facade,chinese,new(0,6.73f,.75f),.011f,48);
                // A long name keeps between the arrows.
                Label(facade,english,new(0,6.08f,.75f),Mathf.Min(.011f,6.2f/_font.GetStringSize(english,fontSize:48).X),48);
                foreach(float x in new[]{-3.55f,3.55f})Label(facade,"↑",new(x,6.4f,.75f),.02f,56);
            }
            foreach(float side in new[]{-1f,1f})
            {
                float middle=side*(edge+.35f);
                // No pier stands in the lane of a road that turns off at the mouth.
                bool Lane(float x,float z)=>Paved(facade.Transform*new Vector3(middle+x,0,z),own);
                if(Lane(-.35f,-.575f) || Lane(.35f,-.575f) || Lane(-.35f,.575f) || Lane(.35f,.575f))continue;
                Box(facade,new(middle,ShaTinTunnelHeight/2,0),new(.7f,ShaTinTunnelHeight,1.15f),"a3a9a2");
                Fit(facade,"PortalPier",new(middle,0,0));
            }
        }
        bool reverse=_travelDirections.GetValueOrDefault(id)<0;
        if(start)Portal(points[first],points[first+1]-points[first],reverse?"Exit":"Entry");
        if(end)Portal(points[last],points[last-1]-points[last],reverse?"Entry":"Exit");
        for(int i=first+1;i<=last;i++)
        {
            if(start && stations[i-1]-stations[first]<20 || end && stations[last]-stations[i]<20)_shaTinPortalSpans.Add((points[i-1],points[i],width));
            if((int)((stations[i]+15)/30)==(int)((stations[i-1]+15)/30))continue;
            AddHarbourTunnelLight((points[i]+points[i-1])/2+Vector3.Up*4.7f);
        }
    }

    private static void BuildShaTinStrip(Node3D parent,string name,List<Vector3> points,Vector3[] right,float[] stations,
        float left,float leftHeight,float rightEdge,float rightHeight,Material material,uint layer,bool collidable=true,
        float trim=0,(float[] Left,float[] Right)? insets=null,SurfaceTool? banks=null,
        Func<int,IEnumerable<(float From,float To)>>? parts=null)
    {
        using var surface=new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        bool floor=name.StartsWith("Road_",StringComparison.Ordinal);
        float width=new Vector2(rightEdge-left,rightHeight-leftHeight).Length();
        float At(float offset,int i)=>insets is { } fitted?(offset<0?offset+fitted.Left[i]:offset-fitted.Right[i]):offset;
        for(int i=1;i<points.Count;i++)
        {
            if(stations[i-1]<trim || stations[^1]-stations[i]<trim)continue;
            var a=points[i-1]+right[i-1]*At(left,i-1)+Vector3.Up*leftHeight;
            var b=points[i]+right[i]*At(left,i)+Vector3.Up*leftHeight;
            var c=points[i-1]+right[i-1]*At(rightEdge,i-1)+Vector3.Up*rightHeight;
            var d=points[i]+right[i]*At(rightEdge,i)+Vector3.Up*rightHeight;
            // The ground falls away where a new road branches from an older hill.
            // Close both exposed edges at the same inset as the driving surface.
            if(banks!=null && Mathf.Max(a.Y,b.Y)>.04f)
            {
                var drop=Vector3.Down*6;
                StreetQuad(banks,a+drop,b+drop,a,b,Colors.White);
                StreetQuad(banks,c,d,c+drop,d+drop,Colors.White);
            }
            float first=stations[i-1]/3,last=stations[i]/3;
            var normal=(c-a).Cross(b-a).Normalized();
            if(normal.LengthSquared()<.5f || (floor && (normal.Y<=0 || (d-c).Cross(b-c).Y<=0)))
                throw new Exception($"Folded or collapsed Sha Tin road geometry: {name} segment {i-1}");
            void Vertex(Vector3 point,float along,float across)
            {
                surface.SetNormal(normal);
                surface.SetUV(new(along,across));
                surface.AddVertex(point);
            }
            foreach(var (from,to) in parts?.Invoke(i)??new[]{(0f,1f)})
            {
                float near=Mathf.Lerp(first,last,from),far=Mathf.Lerp(first,last,to);
                Vertex(a.Lerp(b,from),near,0);Vertex(a.Lerp(b,to),far,0);Vertex(c.Lerp(d,from),near,width/3);
                Vertex(c.Lerp(d,from),near,width/3);Vertex(a.Lerp(b,to),far,0);Vertex(c.Lerp(d,to),far,width/3);
            }
        }
        var mesh=surface.Commit();
        if(mesh==null || mesh.GetSurfaceCount()==0)return;
        var instance=new MeshInstance3D {Name=name,Mesh=mesh,MaterialOverride=material,Layers=layer};
        parent.AddChild(instance);
        if(!collidable){instance.CastShadow=GeometryInstance3D.ShadowCastingSetting.Off;return;}
        var shape=mesh.CreateTrimeshShape();
        shape.BackfaceCollision=!floor;
        var collision=new StaticBody3D {Name="Solid",Position=floor?Vector3.Down*.035f:Vector3.Zero};
        if(floor)collision.CollisionLayer|=BusController.GradeSurface;
        instance.AddChild(collision);
        collision.AddChild(new CollisionShape3D {Shape=shape});
    }

    // Built on first use, after every lining is known. The long tunnels hold thousands of spans.
    // Indexed a metre wide of the road, for the walls of the lining.
    private Dictionary<Vector2I,List<int>>? _shaTinTunnelCells;
    private Dictionary<Vector2I,List<int>> ShaTinTunnelCells=>_shaTinTunnelCells??=ShaTinTerrainIndex(_shaTinTunnelSpans,1);

    private bool InsideShaTinTunnel(Vector3 position)
    {
        var at=new Vector2(position.X,position.Z);
        if(!ShaTinTunnelCells.TryGetValue(ShaTinTerrainBin(at),out var near))return false;
        bool PastJoint((Vector3 From,Vector3 To,float Width) span,Vector3 joint)
        {
            bool starts=span.From.DistanceTo(joint)<.01f;
            if(!starts && span.To.DistanceTo(joint)>=.01f)return false;
            var away=(starts?span.To:span.From)-joint;
            return (position-joint).Dot(away.Slide(Vector3.Up))<=0;
        }
        foreach(int span in near)
        {
            var (from,to,width)=_shaTinTunnelSpans[span];
            var start=new Vector2(from.X,from.Z);
            var axis=new Vector2(to.X-from.X,to.Z-from.Z);
            float along=(at-start).Dot(axis)/axis.LengthSquared();
            float past=along;along=Mathf.Clamp(along,0,1);
            if(at.DistanceSquaredTo(start+axis*along)>=width*width/4)continue;
            // On the outside of a bend a point is past the ends of both spans. A portal has only one, and stays flat.
            if(past!=along && !near.Exists(other=>other!=span && PastJoint(_shaTinTunnelSpans[other],past<0?from:to)))continue;
            float overFloor=position.Y-Mathf.Lerp(from.Y,to.Y,along);
            if(overFloor>=0 && overFloor<ShaTinTunnelHeight)return true;
        }
        return false;
    }

    private bool SignedDriveBodySupported(float expectedY,Godot.Collections.Dictionary centreFloor,Func<string?,bool> signedFloor)
    {
        if(!Bus.IsOnFloor() || centreFloor.Count==0)return false;
        bool SignedFloor(GodotObject? collider)=>signedFloor((collider as Node)?.GetParent()?.Name.ToString());
        var support=centreFloor["position"].AsVector3();
        if(!SignedFloor(centreFloor["collider"].AsGodotObject()) || Mathf.Abs(support.Y-expectedY)>.15f)return false;

        // The pitched bus may still sit on the adjacent signed strip at a join.
        var transform=Bus.GlobalTransform;
        var inverse=transform.AffineInverse();
        for(int slide=0;slide<Bus.GetSlideCollisionCount();slide++)
        {
            var hit=Bus.GetSlideCollision(slide);
            for(int contact=0;contact<hit.GetCollisionCount();contact++)
            {
                if(hit.GetNormal(contact).Y<=.6f || !SignedFloor(hit.GetCollider(contact)))continue;
                var local=inverse*hit.GetPosition(contact);
                if(Mathf.Abs(local.X)<=BusEnvelopeWidth/2+.12f && Mathf.Abs(local.Z)<=BusEnvelopeLength/2+.12f &&
                    Mathf.Abs(local.Y-.02f)<=.12f)return true;
            }
        }

        var space=GetWorld3D().DirectSpaceState;
        for(int step=0;step<=10;step++)
            foreach(float side in new[]{-1.2f,0,1.2f})
            {
                var underside=transform*new Vector3(side,.02f,BusEnvelopeLength*(step/10f-.5f));
                using var ray=PhysicsRayQueryParameters3D.Create(underside+Vector3.Up*.035f,underside+Vector3.Down*.12f,1);
                using var contact=space.IntersectRay(ray);
                if(contact.Count>0 && SignedFloor(contact["collider"].AsGodotObject()) &&
                    Mathf.Abs(contact["position"].AsVector3().Y-underside.Y)<=.12f)return true;
            }
        return false;
    }

    private const string ShaTinProfilePath="res://Data/sha-tin-road-profiles.json";

    // The district bake lays its roads against the profiles fitted here, so keep a copy that it can read.
    private void BakeShaTinProfiles()
    {
        static double Round(float value)=>Math.Round(value,3);
        var roads=_shaTinRoads.Select(r=>new {id=int.Parse(r.Id.AsSpan(3)),width=Round(r.Width),level=r.SourceLevel,
            points=r.Points.Select(p=>new[]{Round(p.X),Round(p.Y),Round(p.Z)})});
        System.IO.File.WriteAllText(ProjectSettings.GlobalizePath(ShaTinProfilePath),JsonSerializer.Serialize(new {roads})+"\n");
        GD.Print($"ANTILA_SHA_TIN_PROFILES_BAKED: {_shaTinRoads.Count} roads");
    }

    private void CheckShaTinProfiles()
    {
        using var data=JsonDocument.Parse(FileAccess.GetFileAsBytes(ShaTinProfilePath));
        var rows=data.RootElement.GetProperty("roads");
        if(rows.GetArrayLength()!=_shaTinRoads.Count || rows.EnumerateArray().Zip(_shaTinRoads).Any(pair=>
            "TD_"+pair.First.GetProperty("id").GetInt32()!=pair.Second.Id || pair.First.GetProperty("level").GetInt32()!=pair.Second.SourceLevel ||
            Mathf.Abs(pair.First.GetProperty("width").GetSingle()-pair.Second.Width)>.001f || pair.First.GetProperty("points").GetArrayLength()!=pair.Second.Points.Count ||
            pair.First.GetProperty("points").EnumerateArray().Zip(pair.Second.Points).Any(p=>
                new Vector3(p.First[0].GetSingle(),p.First[1].GetSingle(),p.First[2].GetSingle()).DistanceTo(p.Second)>.01f)))
            throw new Exception("Stale Sha Tin road profiles; run --sha-tin-profiles-bake, then rebake the district");
    }

    private async Task CheckShaTinRoads()
    {
        CheckShaTinProfiles();
        if(!HasShaTinRoads)throw new Exception("Sha Tin roads are missing");
        var space=GetWorld3D().DirectSpaceState;
        int floors=0,roofs=0;
        foreach(var road in _shaTinRoads)
            for(int i=1;i<road.Points.Count;i+=5)
            {
                var from=road.Points[i-1];
                var to=road.Points[i];
                var point=from.Lerp(to,.37f);
                var side=(to-from).Cross(Vector3.Up).Normalized();
                foreach(float offset in BusEnvelopeOffsets(road.Width,false))
                {
                    var lane=point+side*offset;
                    using var query=PhysicsRayQueryParameters3D.Create(lane+Vector3.Up*.4f,lane+Vector3.Down*.4f,1);
                    using var hit=space.IntersectRay(query);
                    if(hit.Count==0)
                        throw new Exception($"Sha Tin road {road.Id} lacks pavement under the bus at {lane}");
                    var support=hit["position"].AsVector3();
                    if(Mathf.Abs(support.Y-lane.Y)>.15f)
                        throw new Exception($"Sha Tin road {road.Id} hits {(hit["collider"].AsGodotObject() as Node)?.GetPath()} at {support}, expected {lane}");
                    floors++;
                }
                if(!road.Tunnel)continue;
                using var up=PhysicsRayQueryParameters3D.Create(point+Vector3.Up*4.3f,
                    point+Vector3.Up*(ShaTinTunnelHeight+.2f),1);
                using var ceiling=space.IntersectRay(up);
                if(ceiling.Count==0 || (ceiling["collider"].AsGodotObject() as Node)?.GetParent()?.Name!="ShaTinCeiling_"+road.Id ||
                    Mathf.Abs(ceiling["position"].AsVector3().Y-point.Y-ShaTinTunnelHeight)>.12f ||
                    !InsideShaTinTunnel(point+Vector3.Up*2))
                    throw new Exception($"Lion Rock Tunnel {road.Id} has invalid covered headroom at {point}");
                roofs++;
            }
        GD.Print($"ANTILA_SHA_TIN_ROAD_GEOMETRY_OK: {floors} pavement probes and {roofs} covered headroom probes");
        foreach(var (id,upper,lower) in _shaTinDeckCrossings)
        {
            using var ray=PhysicsRayQueryParameters3D.Create(lower+Vector3.Up*4.25f,upper+Vector3.Up*.2f,1);
            using var hit=space.IntersectRay(ray);
            if(hit.Count==0 || (hit["collider"].AsGodotObject() as Node)?.GetParent()?.Name!="ShaTinSoffit_"+id ||
                hit["position"].AsVector3().Y-lower.Y<4.55f)
                throw new Exception("Sha Tin bridge has insufficient modeled clearance at "+lower);
        }
        GD.Print($"ANTILA_SHA_TIN_DECKS_OK: {_shaTinDeckCrossings.Count} separate lower-road crossings");
        var drives=new Dictionary<string,(string[] SourceIds,float LaneSide,List<Vector3>? Guide)>();
        foreach(var path in _shaTinPhysicalDrivePaths)
        {
            var route=(Name:$"Sha Tin signed connection {path[0]} to {path[^1]}",Points:SourcePath(path));
            await CheckHarbourBusClearance(route,SourceLaneData(path),fitAreaProfile:true);
            drives.Add(route.Name,(path,-1f,null));
        }
        await CheckHarbourDrives(signedDrives:drives,checkShaTinChassis:true);
        await CheckSunTinWai();
    }
}
