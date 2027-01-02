using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

// Lane arrows on the one-way streets at ground level outside the Nathan Road map, whose own are in Main.RoadDetails.cs.
public partial class Main
{
    private List<(Vector3 P,Vector3 F,int Road)>? _oneWayArrows;

    private bool OneWayStreet(int road)=>RoadWays[road]!=0 && !HarbourRoads[road].Tunnel && !HarbourRoads[road].Elevated && !ClosedToDrivers(road);

    // Distances along a street from the middle of a stretch outwards, up to this far either way.
    internal static IEnumerable<float> FromMiddle(float middle,float reach,float step)
    {
        yield return middle;
        for(float off=step;off<reach;off+=step){yield return middle+off;yield return middle-off;}
    }

    // One set of arrows in the middle of each section and another for every further 95 m, moved along the street to
    // where it keeps off junctions, bends, dips, bus bays and the arrows of the streets beside it. Short sections go
    // without when a set lies close by.
    private List<(Vector3 P,Vector3 F,int Road)> OneWayArrows()
    {
        if(_oneWayArrows!=null)return _oneWayArrows;
        _oneWayArrows=new();
        var sets=new Dictionary<Vector2I,List<(Vector3 Centre,Vector3 F,Vector3[] Lanes)>>();
        IEnumerable<(Vector3 Centre,Vector3 F,Vector3[] Lanes)> Near(Vector3 at)
        {
            var cell=ShaTinTerrainBin(new(at.X,at.Z),40);
            for(int i=0;i<9;i++)
                if(sets.TryGetValue(cell+new Vector2I(i%3-1,i/3-1),out var group))foreach(var near in group)yield return near;
        }
        var streets=Enumerable.Range(0,HarbourRoads.Count).Where(OneWayStreet)
            .Select(index=>
            {
                var line=new RoutePath();
                foreach(var point in RoadWays[index]>0?HarbourRoads[index].Points:Enumerable.Reverse(HarbourRoads[index].Points))
                    line.Add(point,0,"");
                return (Index:index,Line:line);
            }).Where(street=>street.Line.Length>=15).OrderByDescending(street=>street.Line.Length).ThenBy(street=>street.Index);
        var stops=StopPoints().ToArray();
        foreach(var (index,line) in streets)
        {
            var bays=stops.Where(stop=>stop.DistanceTo(line.At(line.Length/2))<line.Length/2+16).ToArray();
            float width=HarbourRoads[index].Width;
            bool district=DistrictTapers().ContainsKey(index);
            // The lanes of an older street are painted in two.
            float[] Lanes(float at)=>!district?width<5?new[]{0f}:new[]{-width/4,width/4}:
                RoadWays[index]>0?LanesAt(index,at):LanesAt(index,line.Length-at).Select(lane=>-lane).ToArray();
            int most=district?DistrictLanes(width,false):width<5?1:2;
            int count=Math.Max(1,Mathf.RoundToInt(line.Length/95));float share=line.Length/count;
            for(int k=0;k<count;k++)
            {
                (Vector3 Centre,Vector3 F,Vector3[] Lanes) set=(default,default,Array.Empty<Vector3>());
                // A tight bend may have only a short straight between two junctions.
                // Search more closely only if the usual spacing found no place at all.
                float middle=(k+.5f)*share;
                var fallback=FromMiddle(middle,share/2,.5f).TakeWhile(_=>set.Lanes.Length==0 && line.Length>=60);
                foreach(float at in FromMiddle(middle,share/2,3).Concat(fallback))
                {
                    if(at<7 || at>line.Length-7)continue;
                    var back=line.At(at-ArrowReach);var front=line.At(at+ArrowReach);var centre=(back+front)/2;
                    var sag=centre-line.At(at);
                    if(Mathf.Abs(sag.Y)>.03f || sag.Length()>.3f || bays.Any(stop=>stop.DistanceTo(centre)<16))continue;
                    var f=(front-back).Normalized();var right=f.Cross(Vector3.Up).Normalized();
                    Vector3[] Clear(float[] offsets)=>offsets.Where(lane=>ArrowClear(centre+right*lane,f,index,Mathf.Abs(lane)))
                        .Select(lane=>centre+right*lane).Where(p=>!Near(p).Any(other=>other.Lanes.Any(q=>ArrowsOverlap(p,f,q,other.F)))).ToArray();
                    var clear=Clear(Lanes(at));
                    // Between two other carriageways there is room on the line only.
                    if(clear.Length==0 && set.Lanes.Length==0)clear=Clear(new[]{0f});
                    if(clear.Length==0 && set.Lanes.Length==0 && width>=4 && line.Length>=60)
                        clear=Clear(new[]{-1f,1f}).Take(1).ToArray();
                    if(clear.Length>set.Lanes.Length)set=(centre,f,clear);
                    if(set.Lanes.Length==most)break;
                }
                if(set.Lanes.Length==0)continue;
                if(line.Length<60 && Near(set.Centre).Any(other=>other.Centre.DistanceTo(set.Centre)<40 && other.F.Dot(set.F)>.94f))continue;
                var cell=ShaTinTerrainBin(new(set.Centre.X,set.Centre.Z),40);
                if(!sets.TryGetValue(cell,out var group))sets[cell]=group=new();
                group.Add(set);
                foreach(var p in set.Lanes)_oneWayArrows.Add((p,set.F,index));
            }
        }
        return _oneWayArrows;
    }

    private const float ArrowReach=2.25f; // from the middle of an arrow to its tip

    // True where an arrow lies in its own street alone: in no junction, clear of flyovers and their ramps, 2 m nearer to
    // its own line than to that of a parallel carriageway and not under its asphalt. The far limb of a loop counts as
    // another street.
    private bool ArrowClear(Vector3 p,Vector3 f,int own,float offset)
    {
        var right=f.Cross(Vector3.Up).Normalized();
        if(!Map.ClearOfRoads(p,1) || PaintCrossesKowloonAreaOpening(p,right*.75f,f*ArrowReach))return false;
        var (spans,road,cells)=EveryRoadSpan();
        foreach(int along in new[]{0,-1,1})foreach(int across in new[]{-1,1})
        {
            var at=p+f*along*ArrowReach+right*across*.75f;
            // The walls of an open cut in the flat city stand up to half a metre outside it.
            var beside=at+right*across*.5f;
            if(!cells.TryGetValue(ShaTinTerrainBin(new(at.X,at.Z),RoadBinSize),out var near) ||
                own<RetainedHarbourRoadCount && OpenCutAt(new(beside.X,beside.Z)))return false;
            float nearest=float.MaxValue,surface=at.Y;
            foreach(int index in near)
            {
                int other=road[index].Index;
                var (from,to,width)=spans[index];
                var (height,distance)=OnSpan(from,to,new(at.X,at.Z));
                // A raised flyover has a rail or a wall along its edge.
                bool flyover=HarbourRoads[other].Elevated && height>LaidDeck;
                if(distance>=width/2 || height<at.Y-1.5f || height>at.Y+(flyover?ClosedRamp:1.5f))continue;
                if(other==own && distance<nearest)(nearest,surface)=(distance,height);
                float heading=(to-from).Normalized().Dot(f);
                if(other==own && heading*RoadWays[own]>.5f || other!=own && CarriesOn(own,other) ||
                    !flyover && Mathf.Abs(heading)>.94f && height<at.Y+.05f && OnSpan(from,to,new(p.X,p.Z)).Distance>=offset+2)continue;
                return false;
            }
            // Where a slope has a kink, its outer lanes lie higher or lower than the line beside them.
            if(Mathf.Abs(surface-at.Y)>.07f)return false;
        }
        return true;
    }

    // The arrows come and go with the view, as other scenery does. They have the shape of those on Nathan Road.
    private void BuildOneWayArrows()
    {
        using var shape=new SurfaceTool();shape.Begin(Mesh.PrimitiveType.Triangles);
        Triangle(shape,new(-.125f,0,2.25f),new(-.125f,0,-.85f),new(.125f,0,2.25f));Triangle(shape,new(.125f,0,2.25f),new(-.125f,0,-.85f),new(.125f,0,-.85f));
        Triangle(shape,new(-.75f,0,-.6f),new(0,0,-ArrowReach),new(.75f,0,-.6f));
        var mesh=shape.Commit();
        int batches=0;
        foreach(var cell in OneWayArrows().GroupBy(arrow=>ShaTinTerrainBin(new(arrow.P.X,arrow.P.Z),128)))
        {
            RegisterBatch(new SceneryBatch(mesh,cell.Select(arrow=>new Transform3D(Basis.LookingAt(arrow.F,Vector3.Up),arrow.P+Vector3.Up*.072f)).ToArray(),
                265,25,Material:Material("e3dfc9",.95f)));
            batches++;
        }
        GD.Print($"ANTILA_ONE_WAY_ARROWS: {OneWayArrows().Count} lane arrows in {batches} batches");
    }

    // True where an arrow would lie among the paint of a bus bay.
    private bool ArrowInBay(Vector3 bay,Vector3 forward)=>OneWayArrows().Any(arrow=>arrow.P.DistanceSquaredTo(bay)<144 &&
        MarkingOverlaps(arrow.P,arrow.F,1.5f,ArrowReach*2,bay,forward,2.2f,-8,8));

    private void CheckOneWayArrowSeats()
    {
        using var survey=new RoadSurvey(this);
        var space=GetWorld3D().DirectSpaceState;
        foreach(var (p,f,road) in OneWayArrows())
        {
            var right=f.Cross(Vector3.Up).Normalized();
            Vector3 tip=p+f*ArrowReach,tail=p-f*ArrowReach,left=p+f*.6f-right*.75f,far=p+f*.6f+right*.75f;
            foreach(var corner in new[]{tip,tail,left,far})
            {
                using var ray=PhysicsRayQueryParameters3D.Create(corner+Vector3.Up*.3f,corner+Vector3.Down*.3f,1);
                using var hit=space.IntersectRay(ray);
                if(hit.Count==0 || Mathf.Abs(hit["position"].AsVector3().Y-corner.Y)>.07f)throw new Exception($"Lane arrow does not lie on {HarbourRoads[road].Name} at {corner}");
            }
            // Only the wall at the edge of the city, which stands across two of these roads, may cross an arrow.
            foreach(var (from,to) in new[]{(tail,tip),(left,far)})
            {
                using var ray=PhysicsRayQueryParameters3D.Create(from+Vector3.Up*.16f,to+Vector3.Up*.16f,1);
                using var hit=space.IntersectRay(ray);
                if(hit.Count>0 && (hit["collider"].AsGodotObject() as Node)?.GetParent().Name!="KowloonBoundary")
                    throw new Exception($"A wall stands on the lane arrow of {HarbourRoads[road].Name} at {p}");
            }
        }
        GD.Print($"ANTILA_ONE_WAY_ARROW_SEATS_OK: {OneWayArrows().Count} lane arrows lie on their road, clear of ramps");
    }

    // Arrows point with the traffic of the line they stand on, and no street of some length goes without.
    private void CheckOneWayArrows()
    {
        void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        var arrows=OneWayArrows();
        var (spans,roads,cells)=EveryRoadSpan();
        foreach(var (p,f,own) in arrows)
        {
            var plan=new Vector2(p.X,p.Z);var heading=new Vector2(f.X,f.Z).Normalized();
            float nearest=float.MaxValue;int way=0;
            foreach(int index in cells[ShaTinTerrainBin(plan,RoadBinSize)])
            {
                var (from,to,width)=spans[index];
                var (height,distance)=OnSpan(from,to,plan);
                float along=new Vector2(to.X-from.X,to.Z-from.Z).Normalized().Dot(heading);
                if(distance>=nearest || distance>width/2 && roads[index].Index!=own || Mathf.Abs(height-p.Y)>1 || Mathf.Abs(along)<.9f)continue;
                (nearest,way)=(distance,(along>0?1:-1)*RoadWays[roads[index].Index]);
            }
            Check(way>0,$"Arrow faces against the traffic at {p} on {HarbourRoads[own].Name}");
            Check(!ClosedToDrivers(own),$"Arrow on a closed turn at {p} on {HarbourRoads[own].Name}");
            Check(Map.ClearOfRoads(p,.75f),$"Arrow of {HarbourRoads[own].Name} at {p} lies on a street of the Nathan Road map");
        }
        var eastwards=arrows.OrderBy(arrow=>arrow.P.X).ToArray();
        for(int i=0;i<eastwards.Length;i++)
            for(int j=i+1;j<eastwards.Length && eastwards[j].P.X-eastwards[i].P.X<5;j++)
                if(ArrowsOverlap(eastwards[i].P,eastwards[i].F,eastwards[j].P,eastwards[j].F))
                    throw new Exception($"Lane arrows of {HarbourRoads[eastwards[i].Road].Name} and {HarbourRoads[eastwards[j].Road].Name} overlap at {eastwards[i].P}");
        var marked=arrows.Select(arrow=>arrow.Road).ToHashSet();
        // The two surveys trace the same one-way carriageway at Wan Chai Interchange.
        // The retained line runs in reverse and already carries the arrows for both.
        if(_harbourRoadIndex.TryGetValue("ID_02171",out int interchange) && marked.Contains(interchange) &&
            _harbourRoadIndex.TryGetValue("TD_65371",out int shared))marked.Add(shared);
        // Both lanes of this link are also lanes of the carriageways of Tuen Mun Road beside it, which carry the arrows.
        marked.Add(_harbourRoadIndex["TD_260222"]);
        var bare=_harbourRoadIndex.Where(row=>OneWayStreet(row.Value) && !marked.Contains(row.Value))
            .Select(row=>(Id:row.Key,HarbourRoads[row.Value].Name,HarbourRoads[row.Value].Points))
            .Where(row=>row.Points.Zip(row.Points.Skip(1),(a,b)=>a.DistanceTo(b)).Sum()>=60 && Map.ClearOfRoads(row.Points[row.Points.Count/2],0)).ToArray();
        Check(bare.Length==0,$"{bare.Length} one-way streets have no arrow: "+string.Join(", ",bare.Take(12).Select(row=>$"{row.Id} {row.Name}")));
        // Every lane of a wide district street has an arrow of its own at one place at least, but for tight loops and lanes
        // that begin just before the end of a street.
        var missing=new List<string>();int wide=0;
        var byStreet=arrows.ToLookup(arrow=>arrow.Road);
        foreach(string id in _districtSpeeds.Keys)
        {
            int road=_harbourRoadIndex[id];float length=DistrictTapers()[road].Station[^1];
            if(length<60 || !marked.Contains(road))continue;
            int lanes=Enumerable.Range(7,(int)length-13).Max(at=>LanesAt(road,at).Length);
            if(lanes<3)continue;
            int most=byStreet[road].Max(a=>byStreet[road].Count(b=>Mathf.Abs((b.P-a.P).Dot(a.F))<.5f && b.P.DistanceTo(a.P)<20));
            wide++;
            if(most<lanes)missing.Add($"{id} {HarbourRoads[road].Name} {most}/{lanes}");
        }
        Check(missing.Count<=10,$"{missing.Count} streets have lanes without an arrow: "+string.Join(", ",missing.Take(20)));
        GD.Print($"ANTILA_ONE_WAY_ARROWS_OK: {arrows.Count} lane arrows on {marked.Count} street sections, all with the traffic, in every lane of {wide-missing.Count} of {wide} wide ones");
    }
}
