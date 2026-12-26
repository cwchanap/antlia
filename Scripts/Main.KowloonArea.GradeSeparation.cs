using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

public partial class Main
{
    private const float KowloonAreaCeilingY=-.60f;
    private sealed record KowloonAreaJunction(string Name,float Height,bool Covered);
    private readonly HashSet<string> _kowloonAreaUnderpassIds=new(StringComparer.Ordinal);
    private readonly HashSet<string> _kowloonAreaCoveredIds=new(StringComparer.Ordinal);
    private readonly HashSet<string> _kowloonAreaOpenCutIds=new(StringComparer.Ordinal);
    private readonly Dictionary<string,string[]> _kowloonAreaLandDeckCrossings=new(StringComparer.Ordinal);
    private readonly List<(string Id,int Segment,Vector3 From,Vector3 To,float Width)> _kowloonAreaCoveredSections=new();
    private readonly HashSet<(string Id,int Segment)> _kowloonAreaCoveredSegments=new();
    private readonly Dictionary<string,KowloonAreaJunction> _kowloonAreaJunctions=new(StringComparer.Ordinal);
    private readonly Dictionary<(string Id,int Segment),KowloonAreaJunction> _kowloonAreaTrimmedSegments=new();
    private readonly Dictionary<(string Id,int Segment),string> _kowloonAreaMiteredSegments=new();
    private readonly List<(float Floor,Vector2[] Triangle)> _kowloonAreaCoveredAprons=new();
    private readonly Dictionary<string,HashSet<string>> _kowloonAreaSharedTunnelWalls=new(StringComparer.Ordinal);
    private readonly List<OmniLight3D> _kowloonAreaTunnelLights=new();
    private readonly List<(Rect2 Bounds,Vector2[][] Rings)> _kowloonAreaOpenings=new();
    private Godot.Environment? _kowloonAreaCoveredEnvironment;

    private static void LoadAreaRoadIds(JsonElement metadata,string key,HashSet<string> ids)
    {
        if(!metadata.TryGetProperty(key,out var rows))return;
        foreach(var row in rows.EnumerateArray())
        {
            var id=row.GetString();
            if(string.IsNullOrWhiteSpace(id) || !ids.Add(id))
                throw new Exception($"Kowloon area {key} contains an empty or repeated road ID");
        }
    }

    private void LoadKowloonAreaGradeSeparation(JsonElement metadata)
    {
        LoadAreaRoadIds(metadata,"deck_ids",_kowloonAreaDeckIds);
        LoadAreaRoadIds(metadata,"underpass_ids",_kowloonAreaUnderpassIds);
        if(_kowloonAreaDeckIds.Overlaps(_kowloonAreaUnderpassIds))
            throw new Exception("Kowloon area decks and underpasses must have distinct road IDs");
        if((_kowloonAreaUnderpassIds.Count>0)!=(_kowloonAreaOpenings.Count>0))
            throw new Exception("Kowloon area underpasses require their reviewed terrain openings");
        if(metadata.TryGetProperty("land_deck_crossings",out var crossings))
            foreach(var row in crossings.EnumerateObject())
            {
                var lowerIds=row.Value.EnumerateArray().Select(id=>id.GetString()!).ToArray();
                if(!_kowloonAreaDeckIds.Contains(row.Name) || lowerIds.Length==0 || lowerIds.Any(string.IsNullOrWhiteSpace) ||
                    lowerIds.Distinct(StringComparer.Ordinal).Count()!=lowerIds.Length || !_kowloonAreaLandDeckCrossings.TryAdd(row.Name,lowerIds))
                    throw new Exception("Kowloon area has invalid lower road references for "+row.Name);
            }
    }

    private bool IsKowloonAreaModeledRoad(string id)=>_kowloonAreaDeckIds.Contains(id) || _kowloonAreaUnderpassIds.Contains(id);

    private void LoadKowloonAreaMiteredSegments()
    {
        var endpoints=new Dictionary<Vector3,List<(string Id,int Segment,float Width)>>();
        foreach(var id in _kowloonAreaDeckIds.Concat(_kowloonAreaUnderpassIds))
        {
            var road=HarbourRoads[_harbourRoadIndex[id]];
            foreach(var (point,segment) in new[]{(road.Points[0],0),(road.Points[^1],road.Points.Count-2)})
            {
                if(Mathf.Abs(point.Y)<=.01f)continue;
                if(!endpoints.TryGetValue(point,out var members))endpoints[point]=members=new();
                members.Add((id,segment,road.Width));
            }
        }
        foreach(var members in endpoints.Values)
        {
            if(members.Count!=2 || members[0].Id==members[1].Id || members[0].Width!=members[1].Width)continue;
            var a=members[0];var b=members[1];
            _kowloonAreaMiteredSegments[(a.Id,a.Segment)]=b.Id;
            _kowloonAreaMiteredSegments[(b.Id,b.Segment)]=a.Id;
        }
    }

    private void LoadKowloonAreaSharedTunnelWalls(JsonElement metadata)
    {
        if(!metadata.TryGetProperty("shared_tunnel_walls",out var groups))return;
        foreach(var group in groups.EnumerateArray())
        {
            var members=group.EnumerateArray().Select(row=>row.GetString()!).ToArray();
            var ids=members.ToHashSet(StringComparer.Ordinal);
            if(ids.Count<2 || ids.Count!=members.Length || !ids.All(_kowloonAreaCoveredIds.Contains))
                throw new Exception("Kowloon area shared tunnel walls must join distinct covered roads");
            foreach(var id in ids)
                if(!_kowloonAreaSharedTunnelWalls.TryAdd(id,ids))
                    throw new Exception("Kowloon area covered road has overlapping shared-wall groups: "+id);
        }
    }

    private bool IsKowloonAreaSharedTunnelMesh(string id,string? name,string prefix)
        =>name!=null && name.StartsWith(prefix,StringComparison.Ordinal) &&
            _kowloonAreaSharedTunnelWalls.TryGetValue(id,out var group) && group.Contains(name[prefix.Length..]);

    private void LoadKowloonAreaJunctions(JsonElement metadata)
    {
        if(!metadata.TryGetProperty("road_junctions",out var rows))return;
        foreach(var row in rows.EnumerateArray())
        {
            var name=row.GetProperty("name").GetString();
            float height=row.GetProperty("height_m").GetSingle();
            bool covered=row.TryGetProperty("covered",out var isCovered) && isCovered.GetBoolean();
            if(string.IsNullOrWhiteSpace(name) || name.Any(c=>!char.IsAsciiLetterOrDigit(c) && c!='_') ||
                name=="HammerHillMerge" || name.StartsWith("TD_",StringComparison.Ordinal) ||
                !float.IsFinite(height) || height==0 || (covered && height>KowloonAreaCeilingY-4.55f))
                throw new Exception("Invalid Kowloon area graded junction: "+name);
            var junction=new KowloonAreaJunction(name,height,covered);
            var ends=row.GetProperty("ends").EnumerateObject().ToDictionary(entry=>entry.Name,entry=>entry.Value.GetInt32());
            var trims=row.GetProperty("trim_m").EnumerateObject().ToDictionary(entry=>entry.Name,entry=>entry.Value.GetSingle());
            if(ends.Count<3 || ends.Count!=trims.Count || !_kowloonAreaJunctions.TryAdd(name,junction))
                throw new Exception("Invalid Kowloon area junction inventory: "+name);
            Vector3? center=null;
            foreach(var (id,end) in ends)
            {
                if(end is not (-1 or 0) || !trims.TryGetValue(id,out float trim) || !float.IsFinite(trim) || trim<=0 ||
                    !(height<0?_kowloonAreaUnderpassIds:_kowloonAreaDeckIds).Contains(id) ||
                    !_harbourRoadIndex.TryGetValue(id,out int index))
                    throw new Exception($"Invalid Kowloon area junction {name} approach {id}");
                var points=HarbourRoads[index].Points;
                int step=end==0?1:-1;
                int at=end==0?0:points.Count-1;
                center??=points[at];
                if(points[at].DistanceTo(center.Value)>.001f || Mathf.Abs(points[at].Y-height)>.001f)
                    throw new Exception($"Kowloon area junction {name} has a mismatched {id} endpoint");
                if(height>0)
                {
                    // The deck exporter resamples raised strips at equal intervals before trimming.
                    float length=points.Zip(points.Skip(1),(from,to)=>from.DistanceTo(to)).Sum();
                    float stepLength=length/Mathf.CeilToInt(length/4);
                    trim=Mathf.CeilToInt(trim/stepLength)*stepLength;
                }
                float distance=0;
                while(distance<trim)
                {
                    int next=at+step;
                    int segment=Math.Min(at,next);
                    if(next<=0 || next>=points.Count-1)
                        throw new Exception($"Kowloon area junction {name} exceeds {id}");
                    float span=points[at].DistanceTo(points[next]);
                    if(height>0 && distance+span/2>trim)break;
                    float fraction=height>0?Mathf.Min(1,(trim-distance)/span):1;
                    if(Mathf.Abs(Mathf.Lerp(points[at].Y,points[next].Y,fraction)-height)>.001f ||
                        _kowloonAreaCoveredSegments.Contains((id,segment))!=covered ||
                        !_kowloonAreaTrimmedSegments.TryAdd((id,segment),junction))
                        throw new Exception($"Kowloon area junction {name} exceeds the reviewed level apron on {id}");
                    distance+=span;
                    at=next;
                }
            }
        }
    }

    private IEnumerable<string> KowloonAreaStructureMeshes()
    {
        foreach(var id in _kowloonAreaDeckIds.Concat(_kowloonAreaUnderpassIds))yield return "Road_"+id;
        foreach(var id in _kowloonAreaCoveredSections.Where(section=>
            !_kowloonAreaTrimmedSegments.ContainsKey((section.Id,section.Segment))).Select(section=>section.Id).Distinct())
        {
            yield return "Ceiling_"+id;
            yield return "CoveredWallLeft_"+id;
            yield return "CoveredWallRight_"+id;
        }
        foreach(var id in _kowloonAreaOpenCutIds)
        {
            var points=HarbourRoads[_harbourRoadIndex[id]].Points;
            if(!Enumerable.Range(0,points.Count-1).Any(i=>Mathf.Min(points[i].Y,points[i+1].Y)<0 &&
                !_kowloonAreaCoveredSegments.Contains((id,i)) && !_kowloonAreaTrimmedSegments.ContainsKey((id,i))))continue;
            yield return "TrenchWallLeft_"+id;
            yield return "TrenchWallRight_"+id;
        }
        foreach(var (name,junction) in _kowloonAreaJunctions)
        {
            yield return "Road_"+name;
            if(junction.Covered)
            {
                yield return "Ceiling_"+name;
                yield return "CoveredWall_"+name;
            }
            else if(junction.Height<0)yield return "TrenchWall_"+name;
            else
            {
                yield return "DeckSoffit_"+name;
                yield return "DeckFascia_"+name;
            }
        }
    }

    private void LoadKowloonAreaOpenings(JsonElement terrain)
    {
        if(!terrain.TryGetProperty("underpass_cut",out var cut))return;
        if(terrain.GetProperty("underpass_ceiling_y").GetSingle()!=KowloonAreaCeilingY)
            throw new Exception("Kowloon area terrain does not match the reviewed underpass ceiling");
        var coordinates=cut.GetProperty("coordinates");
        IEnumerable<JsonElement> polygons=cut.GetProperty("type").GetString() switch {
            "Polygon"=>new[]{coordinates},
            "MultiPolygon"=>coordinates.EnumerateArray(),
            _=>throw new Exception("Kowloon area terrain has an invalid underpass opening shape"),
        };
        foreach(var polygon in polygons)
        {
            var rings=polygon.EnumerateArray().Select(row=>row.EnumerateArray()
                .Select(p=>new Vector2(p[0].GetSingle(),p[1].GetSingle())).ToArray()).ToArray();
            if(rings.Length==0 || rings.Any(ring=>ring.Length<4 || ring[0]!=ring[^1] ||
                ring.Any(p=>!p.IsFinite() || !HarbourBounds.HasPoint(p))))
                throw new Exception("Invalid Kowloon area underpass opening outline");
            var bounds=new Rect2(rings[0][0],Vector2.Zero);
            foreach(var point in rings[0])bounds=bounds.Expand(point);
            _kowloonAreaOpenings.Add((bounds,rings));
        }
        if(_kowloonAreaOpenings.Count==0)throw new Exception("Kowloon area underpass opening is empty");
    }

    private bool PaintCrossesKowloonAreaOpening(Vector3 p,Vector3 halfWidth,Vector3 halfLength)
    {
        if(_kowloonAreaOpenings.Count==0)return false;
        var center=new Vector2(p.X,p.Z);
        var r=new Vector2(halfWidth.X,halfWidth.Z);var f=new Vector2(halfLength.X,halfLength.Z);
        var extent=r.Abs()+f.Abs();
        var paintBounds=new Rect2(center-extent,extent*2);
        foreach(var (bounds,rings) in _kowloonAreaOpenings)
        {
            if(!bounds.Intersects(paintBounds,true))continue;
            var quad=new[]{center-r-f,center+r-f,center+r+f,center-r+f};
            if(quad.Any(at=>Geometry2D.IsPointInPolygon(at,rings[0]) &&
                !rings.Skip(1).Any(hole=>Geometry2D.IsPointInPolygon(at,hole))))return true;
            foreach(var ring in rings)
                for(int i=1;i<ring.Length;i++)
                {
                    if(Geometry2D.IsPointInPolygon(ring[i],quad))return true;
                    for(int j=0;j<quad.Length;j++)
                        if(Geometry2D.SegmentIntersectsSegment(ring[i-1],ring[i],quad[j],quad[(j+1)%quad.Length]).VariantType!=Variant.Type.Nil)
                            return true;
                }
        }
        return false;
    }

    private bool IsKowloonAreaInteriorMesh(string name)
    {
        if(!name.StartsWith("Ceiling_",StringComparison.Ordinal) && !name.StartsWith("Covered",StringComparison.Ordinal))
            return false;
        if(_kowloonAreaCoveredIds.Any(id=>name.EndsWith("_"+id,StringComparison.Ordinal)))return true;
        return _kowloonAreaJunctions.Values.Any(junction=>junction.Covered &&
            (name=="Ceiling_"+junction.Name || name=="CoveredWall_"+junction.Name));
    }

    private bool IsKowloonAreaRoadFloor(string? name)
        =>name!=null && (name.StartsWith("Road_",StringComparison.Ordinal) &&
            (IsKowloonAreaModeledRoad(name[5..]) || _kowloonAreaJunctions.ContainsKey(name[5..])) ||
            name.StartsWith("CoveredRoad_",StringComparison.Ordinal) && _kowloonAreaCoveredIds.Contains(name[12..]));

    private bool IsKowloonAreaUnderpassFloor(string name)
        =>name.StartsWith("Road_",StringComparison.Ordinal) && (_kowloonAreaUnderpassIds.Contains(name[5..]) ||
            _kowloonAreaJunctions.TryGetValue(name[5..],out var junction) && junction.Height<0);

    private void RegisterKowloonAreaCoveredApron(string name,MeshInstance3D mesh)
    {
        if(!name.StartsWith("Road_",StringComparison.Ordinal) ||
            !_kowloonAreaJunctions.TryGetValue(name[5..],out var junction) || !junction.Covered)return;
        var vertices=mesh.Mesh.GetFaces();
        var transform=mesh.GlobalTransform;
        for(int i=0;i<vertices.Length;i+=3)
        {
            var a=transform*vertices[i];var b=transform*vertices[i+1];var c=transform*vertices[i+2];
            _kowloonAreaCoveredAprons.Add((junction.Height,new[]{new Vector2(a.X,a.Z),new Vector2(b.X,b.Z),new Vector2(c.X,c.Z)}));
        }
    }

    private void LoadKowloonAreaCoveredSections(JsonElement road,string id,List<Vector3> points,float width)
    {
        int previous=-1,coveredCount=0;
        if(road.TryGetProperty("covered_segments",out var rows))
        foreach(var row in rows.EnumerateArray())
        {
            int i=row.GetInt32();
            if(!_kowloonAreaUnderpassIds.Contains(id) || i<=previous || i>=points.Count-1)
                throw new Exception("Kowloon area has invalid covered segment indexes for "+id);
            if(Mathf.Max(points[i].Y,points[i+1].Y)>KowloonAreaCeilingY-4.55f)
                throw new Exception("Kowloon area covered road lacks full-bus headroom for "+id);
            _kowloonAreaCoveredIds.Add(id);
            _kowloonAreaCoveredSections.Add((id,i,points[i],points[i+1],width));
            _kowloonAreaCoveredSegments.Add((id,i));
            previous=i;
            coveredCount++;
        }
        if(_kowloonAreaUnderpassIds.Contains(id) &&
            points.Zip(points.Skip(1),(from,to)=>Mathf.Min(from.Y,to.Y)).Count(y=>y<0)>coveredCount)
            _kowloonAreaOpenCutIds.Add(id);
    }

    private bool InsideKowloonAreaCover(Vector3 p)
    {
        if(p.Y>=KowloonAreaCeilingY)return false;
        var at=new Vector2(p.X,p.Z);
        foreach(var (floor,triangle) in _kowloonAreaCoveredAprons)
            if(p.Y>=floor && Geometry2D.IsPointInPolygon(at,triangle))return true;
        foreach(var (id,segment,from,to,width) in _kowloonAreaCoveredSections)
        {
            if(_kowloonAreaTrimmedSegments.ContainsKey((id,segment)))continue;
            var a=new Vector2(from.X,from.Z);var b=new Vector2(to.X,to.Z);var axis=b-a;
            float along=(at-a).Dot(axis)/axis.LengthSquared();
            if(along<0 || along>1 || at.DistanceSquaredTo(a+axis*along)>=width*width/4)continue;
            if(p.Y>=Mathf.Lerp(from.Y,to.Y,along))return true;
        }
        return false;
    }

    private void UpdateKowloonAreaCameraFog()
    {
        if(_kowloonAreaCoveredSections.Count==0 && !HasShaTinRoads)return;
        if(InsideKowloonAreaCover(Camera.GlobalPosition) || InsideShaTinTunnel(Camera.GlobalPosition))
        {
            if(_kowloonAreaCoveredEnvironment==null)
            {
                var world=GetChildren().OfType<WorldEnvironment>().Single().Environment;
                _kowloonAreaCoveredEnvironment=(Godot.Environment)world.Duplicate();
                _kowloonAreaCoveredEnvironment.FogEnabled=false;
            }
            if(Camera.Environment!=_kowloonAreaCoveredEnvironment)Camera.Environment=_kowloonAreaCoveredEnvironment;
        }
        else if(_kowloonAreaCoveredEnvironment!=null && Camera.Environment==_kowloonAreaCoveredEnvironment)
            Camera.Environment=null;
    }

    private OmniLight3D AddHarbourTunnelLight(Vector3 position)
    {
        var light=new OmniLight3D {Position=position,LightColor=new("d5e8e8"),LightEnergy=.8f,LightCullMask=2,
            OmniRange=24,ShadowEnabled=false,DistanceFadeEnabled=true,DistanceFadeBegin=70,DistanceFadeLength=30};
        AddChild(light);
        // Removing displaced scenery flushes the renderer before the first frame.
        // Publish each light's position now to avoid pairing them all with meshes at the origin.
        light.ForceUpdateTransform();
        return light;
    }

    private void BuildKowloonAreaTunnelLights()
    {
        var fixtures=new List<Transform3D>();
        foreach(var (_,_,from,to,_) in _kowloonAreaCoveredSections)
        {
            var point=(from+to)/2+Vector3.Up*4.7f;
            point.Y=Mathf.Min(point.Y,KowloonAreaCeilingY-.4f);
            if(_kowloonAreaTunnelLights.Any(light=>light.Position.DistanceSquaredTo(point)<24*24))continue;
            _kowloonAreaTunnelLights.Add(AddHarbourTunnelLight(point));
            if(!BeforeKowloonGradeReview)
            {
                var forward=new Vector3(to.X-from.X,0,to.Z-from.Z).Normalized();
                fixtures.Add(new(Basis.LookingAt(forward,Vector3.Up),new(point.X,KowloonAreaCeilingY-.052f,point.Z)));
            }
        }
        if(fixtures.Count==0)return;
        var mesh=new BoxMesh {Size=new(.29f,.10f,1.5f),Material=new StandardMaterial3D {
            ShadingMode=BaseMaterial3D.ShadingModeEnum.Unshaded,AlbedoColor=new("e5f2ee")}};
        var batch=new MultiMesh {TransformFormat=MultiMesh.TransformFormatEnum.Transform3D,Mesh=mesh,InstanceCount=fixtures.Count};
        for(int i=0;i<fixtures.Count;i++)batch.SetInstanceTransform(i,fixtures[i]);
        AddChild(new MultiMeshInstance3D {Name="AustinCeilingFixtures",Multimesh=batch,Layers=2,
            CastShadow=GeometryInstance3D.ShadowCastingSetting.Off});
    }

    private void CheckKowloonAreaLandDecks()
    {
        var space=GetWorld3D().DirectSpaceState;
        int witnessed=0,referenceOnly=0;
        foreach(var (id,lowerIds) in _kowloonAreaLandDeckCrossings)
        {
            var road=HarbourRoads[_harbourRoadIndex[id]];
            var upper=road.Points;
            var locations=new HashSet<(Vector3 Upper,float LowerY)>();
            foreach(var lowerId in lowerIds)
            {
                if(!_harbourRoadIndex.TryGetValue(lowerId,out int lowerIndex)){referenceOnly++;continue;}
                var lower=HarbourRoads[lowerIndex];
                if((lower.Elevated || lower.Tunnel) && !_soUkTaiPoDeckIds.Contains(id))
                    throw new Exception("Kowloon area lower crossing is not at grade: "+lowerId);
                int crossings=0;
                for(int i=1;i<upper.Count;i++)
                    for(int j=1;j<lower.Points.Count;j++)
                    {
                        var a=new Vector2(upper[i-1].X,upper[i-1].Z);var b=new Vector2(upper[i].X,upper[i].Z);
                        var c=lower.Points[j-1];var d=lower.Points[j];
                        var lowStart=new Vector2(c.X,c.Z);var lowEnd=new Vector2(d.X,d.Z);
                        var intersection=Geometry2D.SegmentIntersectsSegment(a,b,lowStart,lowEnd);
                        if(intersection.VariantType==Variant.Type.Nil)continue;
                        var xz=intersection.AsVector2();
                        float along=(xz-a).Dot(b-a)/a.DistanceSquaredTo(b);
                        float lowAlong=(xz-lowStart).Dot(lowEnd-lowStart)/lowStart.DistanceSquaredTo(lowEnd);
                        float lowerY=Mathf.Lerp(c.Y,d.Y,lowAlong);
                        locations.Add((new(xz.X,Mathf.Lerp(upper[i-1].Y,upper[i].Y,along),xz.Y),lowerY));
                        crossings++;
                    }
                if(crossings==0)throw new Exception($"Kowloon area upper {id} does not cross its lower road {lowerId}");
            }
            if(locations.Count==0)
            {
                // The retained drivable ground still passes under the surveyed deck before lower centreline rows are added.
                locations.Add((upper[upper.Count/2],0));
            }
            foreach(var (point,lowerY) in locations)
            {
                var groundPoint=new Vector3(point.X,lowerY,point.Z);
                using var lowerRay=PhysicsRayQueryParameters3D.Create(groundPoint+Vector3.Up*.3f,groundPoint+Vector3.Down*.3f,1);
                using var upperRay=PhysicsRayQueryParameters3D.Create(point+Vector3.Up*.25f,point+Vector3.Down*.25f,1);
                using var headroomRay=PhysicsRayQueryParameters3D.Create(groundPoint+Vector3.Up*4.25f,point+Vector3.Up*.15f,1);
                using var floor=space.IntersectRay(lowerRay);
                using var deck=space.IntersectRay(upperRay);
                using var underside=space.IntersectRay(headroomRay);
                if(floor.Count==0 || Mathf.Abs(floor["position"].AsVector3().Y-lowerY)>.12f ||
                    deck.Count==0 || (deck["collider"].AsGodotObject() as Node)?.GetParent()?.Name!="Road_"+id ||
                    underside.Count==0 || underside["position"].AsVector3().Y-lowerY<4.55f ||
                    (underside["collider"].AsGodotObject() as Node)?.GetParent()?.Name!="DeckSoffit_"+id)
                    throw new Exception($"Kowloon area {id} lacks independent upper deck and lower bus clearance at {point}");
                witnessed++;
            }
        }
        if(witnessed>0)GD.Print($"ANTILA_KOWLOON_AREA_LAND_DECKS_OK: {witnessed} grade-separated floor and soffit probes; {referenceOnly} lower source rows awaiting runtime inclusion");
    }

    private void CheckKowloonAreaUnderpass()
    {
        if(_kowloonAreaUnderpassIds.Count==0)return;
        var space=GetWorld3D().DirectSpaceState;
        int ceilings=0,openCuts=0,wallChecks=0;
        var coveredViews=new Dictionary<string,Vector3>(StringComparer.Ordinal);
        Vector3? openView=null;
        foreach(var group in _kowloonAreaCoveredSections.GroupBy(section=>section.Id))
            foreach(var (id,segment,from,to,width) in group.Where((section,i)=>i%4==0 ||
                _kowloonAreaTrimmedSegments.ContainsKey((section.Id,section.Segment))))
            {
                _kowloonAreaTrimmedSegments.TryGetValue((id,segment),out var junction);
                var point=(from+to)/2;
                var overhead=new Vector3(point.X,KowloonAreaCeilingY+.2f,point.Z);
                using var roof=PhysicsRayQueryParameters3D.Create(point+Vector3.Up*4.25f,overhead,1);
                using var hit=space.IntersectRay(roof);
                if(hit.Count==0 || Mathf.Abs(hit["position"].AsVector3().Y-KowloonAreaCeilingY)>.12f ||
                    (hit["collider"].AsGodotObject() as Node)?.GetParent() is not MeshInstance3D ceiling ||
                    (ceiling.Name!="Ceiling_"+(junction?.Name??id) && !ceiling.Name.ToString().StartsWith("ShaTinCeiling_",StringComparison.Ordinal) &&
                        !IsKowloonAreaSharedTunnelMesh(id,ceiling.Name,"Ceiling_")) || ceiling.Layers!=2)
                    throw new Exception($"Kowloon area {id} lacks the reviewed inside ceiling at {point}");
                using var upperRay=PhysicsRayQueryParameters3D.Create(new(point.X,.25f,point.Z),new(point.X,-.25f,point.Z),1);
                using var upper=space.IntersectRay(upperRay);
                if(upper.Count==0 || Mathf.Abs(upper["position"].AsVector3().Y)>.12f)
                    throw new Exception($"Kowloon area {id} loses the retained upper surface at {point}");
                if(junction==null)
                {
                    CheckKowloonAreaUnderpassWalls(space,id,point,to-from,width,true);
                    wallChecks++;
                }
                coveredViews.TryAdd(id,point+Vector3.Up*2);
                ceilings++;
            }
        foreach(var id in _kowloonAreaOpenCutIds)
        {
            var road=HarbourRoads[_harbourRoadIndex[id]];
            var points=road.Points;
            for(int i=2;i<points.Count-1;i+=5)
            {
                var point=(points[i-1]+points[i])/2;
                if(point.Y>-2.5f || InsideKowloonAreaCover(point+Vector3.Up*.2f))continue;
                using var sky=PhysicsRayQueryParameters3D.Create(point+Vector3.Up*.2f,new(point.X,1,point.Z),1);
                using var hit=space.IntersectRay(sky);
                if(hit.Count!=0)throw new Exception($"Kowloon area open cut {id} is blocked overhead at {point}");
                if(!_kowloonAreaTrimmedSegments.ContainsKey((id,i-1)))
                {
                    CheckKowloonAreaUnderpassWalls(space,id,point,points[i]-points[i-1],road.Width,false);
                    wallChecks++;
                }
                openView??=point+Vector3.Up*2;
                openCuts++;
            }
        }
        if(coveredViews.Count>0)
        {
            if(_kowloonAreaTunnelLights.Count==0 || _kowloonAreaTunnelLights.Any(light=>light.LightCullMask!=2 || !InsideKowloonAreaCover(light.Position)))
                throw new Exception("Kowloon area tunnel lights must stay inside the covered structure");
            foreach(var (id,view) in coveredViews)CheckKowloonAreaInteriorView(id,view,openView);
        }
        GD.Print($"ANTILA_KOWLOON_AREA_UNDERPASS_OK: {ceilings} roof and upper-surface samples, {wallChecks} side-wall profiles, "+
            $"{openCuts} open-air probes, {_kowloonAreaTunnelLights.Count} indoor lamps");
    }

    private void CheckKowloonAreaUnderpassWalls(PhysicsDirectSpaceState3D space,string id,Vector3 point,Vector3 forward,float width,bool covered)
    {
        var origin=point+Vector3.Up*(covered?2.5f:1.25f);
        string meshPrefix=covered?"CoveredWall":"TrenchWall";
        uint layer=covered?2u:1u;
        var side=forward.Cross(Vector3.Up).Normalized();
        foreach(float sign in new[]{-1f,1f})
        {
            using var wall=PhysicsRayQueryParameters3D.Create(origin,origin+side*(sign*(width/2+.7f)),1);
            using var hit=space.IntersectRay(wall);
            if(hit.Count>0 && (hit["collider"].AsGodotObject() as Node)?.GetParent() is MeshInstance3D panel &&
                panel.Name.ToString().StartsWith(meshPrefix,StringComparison.Ordinal) && panel.Layers==layer)continue;
            if(SharedWithNewerStreet(space,hit,point+side*(sign*(width/2+.35f))))continue;
            if(hit.Count==0 && covered && _kowloonAreaSharedTunnelWalls.ContainsKey(id))
            {
                // At the covered fork, a missing inner wall must open into another surveyed driveway.
                var seam=point+side*(sign*(width/2+.35f));
                using var floorRay=PhysicsRayQueryParameters3D.Create(seam+Vector3.Up*.2f,seam+Vector3.Down*.2f,1);
                using var ceilingRay=PhysicsRayQueryParameters3D.Create(seam+Vector3.Up*4.25f,
                    new Vector3(seam.X,KowloonAreaCeilingY+.2f,seam.Z),1);
                using var floor=space.IntersectRay(floorRay);
                using var ceiling=space.IntersectRay(ceilingRay);
                var floorName=floor.Count==0?null:(floor["collider"].AsGodotObject() as Node)?.GetParent()?.Name.ToString();
                var ceilingMesh=ceiling.Count==0?null:(ceiling["collider"].AsGodotObject() as Node)?.GetParent() as MeshInstance3D;
                if(IsKowloonAreaSharedTunnelMesh(id,floorName,"Road_") && floorName!="Road_"+id &&
                    ceilingMesh?.Layers==2 && IsKowloonAreaSharedTunnelMesh(id,ceilingMesh.Name,"Ceiling_"))continue;
            }
            throw new Exception($"Kowloon area {id} lacks its {meshPrefix} collision at {origin}");
        }
    }

    // A newer street may run beside this one in the same cut or tunnel. Then its wall, or its road, takes the older wall's place.
    private static bool SharedWithNewerStreet(PhysicsDirectSpaceState3D space,Godot.Collections.Dictionary wall,Vector3 seam)
    {
        static string Mesh(Godot.Collections.Dictionary hit)=>hit.Count==0?"":
            (hit["collider"].AsGodotObject() as Node)?.GetParent()?.Name.ToString()??"";
        string name=Mesh(wall);
        if(name.StartsWith("ShaTinWall",StringComparison.Ordinal) || name.StartsWith("DistrictWall_",StringComparison.Ordinal))return true;
        using var down=PhysicsRayQueryParameters3D.Create(seam+Vector3.Up*.5f,seam+Vector3.Down*.5f,1);
        return Mesh(space.IntersectRay(down)).StartsWith("DistrictRoad_",StringComparison.Ordinal);
    }

    private void CheckKowloonAreaInteriorView(string id,Vector3 inside,Vector3? open)
    {
        var bus=Bus.GlobalTransform;var camera=Camera.GlobalTransform;
        try
        {
            Bus.GlobalPosition=inside-Vector3.Up*2;Camera.GlobalPosition=inside;
            UpdateVehicleLighting();
            if(_vehicleMeshes.Any(mesh=>mesh.Layers!=2) || Camera.Environment is not {FogEnabled:false})
                throw new Exception($"App camera and bus must use indoor lighting and clear air under {id}");
            var daylight=open??new Vector3(inside.X,2,inside.Z);
            Bus.GlobalPosition=daylight-Vector3.Up*2;Camera.GlobalPosition=daylight;
            UpdateVehicleLighting();
            if(_vehicleMeshes.Any(mesh=>mesh.Layers!=1) || Camera.Environment!=null)
                throw new Exception($"App camera and bus must restore daylight and world fog outside {id}");
        }
        finally
        {
            Bus.GlobalTransform=bus;Camera.GlobalTransform=camera;
            UpdateVehicleLighting();
        }
    }
}
