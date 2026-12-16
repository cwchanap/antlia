using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

public partial class Main
{
    private const string SoUkTaiPoCheckFlag="--so-uk-tai-po-check";

    private async Task CheckSoUkTaiPoCrossings()
    {
        var connections=_kowloonAreas.SingleOrDefault(area=>area.Name=="So Uk and Tai Po crossings").Connections
            ??throw new InvalidOperationException("Import the reviewed So Uk and Tai Po crossings before running this check");
        CheckSignedCabPostings(new[]{
            ("TD_106855",29.3f,50),("-TD_107143",60f,70),
            ("-TD_107198",52.5f,50),("-TD_107141",215.4f,70),
            ("-TD_106679",60f,70),("-TD_106679",80f,50)
        },checkStreetNames:true);
        GD.Print("ANTILA_SO_UK_TAI_PO_POSTINGS_OK: 6 signed street and speed readings above and below both bridges and on the Tai Po feeder");

        var drives=new Dictionary<string,(string[] SourceIds,float LaneSide,List<Vector3>? Guide)>();
        void SelectDrive(string name,params string[] core)
        {
            var ids=connections.SingleOrDefault(path=>
            {
                int start=Array.IndexOf(path,core[0]);
                return start>=0 && path.Skip(start).Take(core.Length).SequenceEqual(core);
            })
                ??throw new InvalidOperationException(name+" needs its signed surveyed connection");
            var key=string.Join(' ',ids);
            if(!_kowloonAreaPhysicalPaths.Contains(key))
                throw new InvalidOperationException(name+" needs a reviewed physical drive path");
            _kowloonAreaDriveGuides.TryGetValue(key,out var guide);
            drives.Add(name,(ids,-1,guide));
        }
        SelectDrive("Nam Cheong Street bridge southbound","TD_107148","TD_106855","TD_107149");
        SelectDrive("Nam Cheong Street bridge northbound","-TD_107149","-TD_106855","-TD_107148");
        SelectDrive("Lung Ping Road to Yin Ping Road","TD_106656","TD_106682");
        SelectDrive("Tai Po Road bridge westbound","-TD_107135","-TD_107198","-TD_107134","-TD_106669");
        SelectDrive("Tai Po Road retained feeder","-TD_106679","-TD_106669");

        await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
        CheckSoUkTaiPoRails();
        using(var mask=HarbourSurveyImage())
        {
            await CheckSoUkTaiPoClearances(mask);
            foreach(var (name,drive) in drives)
            {
                var path=(Name:name,Points:SourcePath(drive.SourceIds));
                int lanes=CheckSourceDriveLanes(path,drive.SourceIds,mask,drive.LaneSide);
                int bodies=await CheckHarbourBusClearance(path,SourceLaneData(drive.SourceIds),drive.LaneSide,fitAreaProfile:true);
                GD.Print($"ANTILA_SO_UK_TAI_PO_APPROACH_OK: {name}; {lanes} lane and {bodies} chassis probes");
            }
        }
        var failures=new List<Exception>();
        foreach(var (name,drive) in drives)
        {
            try
            {
                await CheckHarbourDrives(signedDrives:new Dictionary<string,(string[] SourceIds,float LaneSide,List<Vector3>? Guide)>
                    {{name,drive}});
            }
            catch(Exception failure)
            {
                failures.Add(failure);
                GD.PrintErr($"ANTILA_SO_UK_TAI_PO_DRIVE_FAILED: {name}; {failure.Message}");
                Bus.TestThrottle=Bus.TestBrake=Bus.TestSteer=0;
                Bus.AutomaticTest=false;HarbourDrive=false;Engine.TimeScale=1;SetPhysicsProcess(true);
            }
        }
        if(failures.Count>0)throw new AggregateException($"{failures.Count} of {drives.Count} So Uk and Tai Po drives failed",failures);
        GD.Print($"ANTILA_SO_UK_TAI_PO_DRIVE_SUITE_OK: {drives.Count} physical drive paths");
    }

    private void CheckSoUkTaiPoRails()
    {
        using var survey=new RoadSurvey(this);
        CheckHarbourDeckRailSides();
        CheckSoUkTaiPoApronRails();
    }

    private void CheckHarbourDeckRailSides()
    {
        var space=GetWorld3D().DirectSpaceState;
        using var ball=new SphereShape3D {Radius=.07f};
        using var sweep=new PhysicsShapeQueryParameters3D {Shape=ball,CollisionMask=1};
        int rails=0;
        foreach(var mesh in _harbour.FindChildren("DeckRail*","MeshInstance3D",true,false).Cast<MeshInstance3D>())
        {
            var body=mesh.GetNode<StaticBody3D>("Solid");
            var faces=mesh.Mesh.GetFaces();
            if(faces.Length<3)throw new InvalidOperationException($"{mesh.Name} needs a rail surface");
            int i=faces.Length/6*3;
            var at=body.ToGlobal((faces[i]+faces[i+1]+faces[i+2])/3);
            var normal=body.GlobalBasis*(faces[i+1]-faces[i]).Cross(faces[i+2]-faces[i]).Normalized();
            foreach(var side in new[]{normal,-normal})
            {
                var from=at+side*.32f;
                var to=at-side*.32f;
                using var ray=PhysicsRayQueryParameters3D.Create(from,to,1);
                using var hit=space.IntersectRay(ray);
                if(hit.Count==0 || (hit["collider"].AsGodotObject() as Node)!=body)
                    throw new InvalidOperationException($"{mesh.Name} needs a rail collider facing both ways at {at}");
                sweep.Transform=new Transform3D(Basis.Identity,from);
                sweep.Motion=to-from;
                if(space.CastMotion(sweep)[0]>=1f)
                    throw new InvalidOperationException($"{mesh.Name} cannot stop a body moving across the rail at {at}");
            }
            if(!mesh.IsVisibleInTree() || mesh.MaterialOverride is not StandardMaterial3D {CullMode:BaseMaterial3D.CullModeEnum.Disabled})
                throw new InvalidOperationException($"{mesh.Name} needs to be visible from both sides");
            rails++;
        }
        if(rails==0)throw new InvalidOperationException("The harbour model needs raised road guardrails");
        GD.Print($"ANTILA_HARBOUR_DECK_RAIL_SIDES_OK: {rails} rail meshes visible and solid on both sides");
    }

    private void CheckSoUkTaiPoApronRails()
    {
        var space=GetWorld3D().DirectSpaceState;
        foreach(string name in _chingCheungModelJunctions.Order(StringComparer.Ordinal))
        {
            var floor=new GradeMarkingFloor((MeshInstance3D)_harbour.FindChild("Road_"+name,true,false));
            var fascia=(MeshInstance3D)_harbour.FindChild("DeckFascia_"+name,true,false);
            var faces=fascia.Mesh.GetFaces();
            var height=_kowloonAreaJunctions[name].Height+.035f;
            int edges=0;
            for(int i=0;i<faces.Length;i+=3)
                for(int edge=0;edge<3;edge++)
                {
                    var a=faces[i+edge];var b=faces[i+(edge+1)%3];
                    if(Mathf.Abs(a.Y-height)>.01f || Mathf.Abs(b.Y-height)>.01f)continue;
                    var inward=(b-a).Cross(Vector3.Up).Normalized()*.25f;
                    if(!floor.TryPlace((a+b)/2+inward,out _))inward=-inward;
                    foreach(float along in new[]{.2f,.5f,.8f})
                    {
                        var at=a.Lerp(b,along)+Vector3.Up*.4f;
                        using var ray=PhysicsRayQueryParameters3D.Create(at+inward,at-inward,1);
                        ray.HitBackFaces=false;
                        using var hit=space.IntersectRay(ray);
                        if(hit.Count==0 || (hit["collider"].AsGodotObject() as Node)?.GetParent()?.Name!="DeckRail_"+name)
                            throw new InvalidOperationException($"{name} needs an inward-facing barrier at {at}");
                    }
                    edges++;
                }
            if(edges!=3)throw new InvalidOperationException($"{name} needs three guarded outer edges and open carriageway seams");
            GD.Print($"ANTILA_SO_UK_TAI_PO_APRON_RAILS_OK: {name}, {edges} outer edges and {edges*3} inside collision rays");
        }
    }

    private async Task CheckSoUkTaiPoClearances(Image mask)
    {
        var stock=Bus.GetChildren().OfType<CollisionShape3D>().Single();
        var envelope=(BoxShape3D)stock.Shape;
        using var query=new PhysicsShapeQueryParameters3D {Shape=envelope,CollisionMask=Bus.CollisionMask};
        var original=Bus.Position;
        bool previous=_buildingStreamingCheck;
        _buildingStreamingCheck=true;
        string? ColliderName(Godot.Collections.Dictionary hit)
            =>hit.Count==0?null:(hit["collider"].AsGodotObject() as Node)?.GetParent()?.Name.ToString();
        void CheckPose(Vector3 at,Vector3 forward,string roadId,string? expectedFloor)
        {
            var space=GetWorld3D().DirectSpaceState;
            using var floorRay=PhysicsRayQueryParameters3D.Create(at+Vector3.Up*.3f,at+Vector3.Down*.3f,Bus.CollisionMask);
            using var floor=space.IntersectRay(floorRay);
            if(floor.Count==0 || Mathf.Abs(floor["position"].AsVector3().Y-at.Y)>.12f ||
                expectedFloor!=null && ColliderName(floor)!=expectedFloor)
                throw new InvalidOperationException($"{roadId} has no reviewed pavement support at {at}");

            var pose=new Transform3D(Basis.LookingAt(forward,Vector3.Up),at+Vector3.Up*.04f)*stock.Transform;
            if(expectedFloor!=null)
            {
                float rise=MeasureAreaProfileBodyFit(space,pose.Origin,pose.Basis,envelope.Size);
                if(rise>.12f)throw new InvalidOperationException($"{roadId} lifts a bus {rise:0.000} m above its floor at {at}");
                pose.Origin+=Vector3.Up*rise;
            }
            query.Transform=pose;
            var hits=space.IntersectShape(query,1);
            if(hits.Count>0)
                throw new InvalidOperationException($"{roadId} lacks full-bus clearance at {at}: {ColliderName(hits[0])}");
        }
        try
        {
            foreach(var (id,lowerId) in new[]
            {
                ("TD_106855","TD_107130"),("TD_106855","TD_107143"),("TD_106855","TD_107127"),
                ("TD_107198","TD_107141"),("TD_107198","TD_107128")
            })
            {
                var upper=HarbourRoads[_harbourRoadIndex[id]];
                var lower=HarbourRoads[_harbourRoadIndex[lowerId]];
                var (deck,topForward,ground,lowerForward)=FindSoUkTaiPoCrossing(id,upper.Points,lower.Points);
                if(PrepareBuildingProbe(ground))await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
                var space=GetWorld3D().DirectSpaceState;
                string deckFloor="Road_"+id,soffit="DeckSoffit_"+id;
                using var roofRay=PhysicsRayQueryParameters3D.Create(ground+Vector3.Up*4.25f,deck+Vector3.Up*.2f,Bus.CollisionMask);
                using var underside=space.IntersectRay(roofRay);
                if(ColliderName(underside)!=soffit || underside["position"].AsVector3().Y-ground.Y<4.55f)
                    throw new InvalidOperationException($"{id} has no verified 4.55 m soffit clearance above {lowerId} at {ground}");

                var upperRight=topForward.Cross(Vector3.Up).Normalized();
                foreach(float offset in BusEnvelopeOffsets(upper.Width,upper.Elevated))
                    CheckPose(deck+upperRight*offset,topForward,id,deckFloor);

                var lowerRight=lowerForward.Cross(Vector3.Up).Normalized();
                float edge=MaxBusLaneOffset(lower.Width);
                foreach(float distance in new[]{-3f,0,3})
                    foreach(float offset in new[]{-edge,0,edge})
                    {
                        var at=ground+lowerForward*distance+lowerRight*offset;
                        if(!IsKowloonAreaModeledRoad(lowerId) && SampleHarbourSurface(mask,HarbourBounds,at).R<=.5f)
                            throw new InvalidOperationException($"{lowerId} has no asphalt beneath {id} at {at}");
                        CheckPose(at,lowerForward,lowerId,null);
                    }
                GD.Print($"ANTILA_SO_UK_TAI_PO_CLEARANCE_OK: {id} over {lowerId}; 3 deck and 9 underbridge stock-bus poses; "+
                    $"{underside["position"].AsVector3().Y-ground.Y:0.00} m at the soffit");
            }

            // These lower carriageways continue alongside a ramp beyond the bridge crossing.
            foreach(var (lowerId,side,stations) in new[]
            {
                ("TD_107141",1,new[]{218f,224f,229.8f}),
                ("TD_107128",1,new[]{209f,216.2f,224f}),
                ("TD_106671",-1,new[]{89f,95.8f,102f})
            })
            {
                var road=HarbourRoads[_harbourRoadIndex[lowerId]];
                var path=new RoutePath();
                foreach(var point in road.Points)path.Add(point,0,road.Name);
                foreach(float station in stations)
                {
                    var forward=(path.At(station+.4f)-path.At(station-.4f)).Normalized();
                    var at=path.At(station)+forward.Cross(Vector3.Up)*(side*MaxBusLaneOffset(road.Width));
                    if(PrepareBuildingProbe(at))await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
                    if(SampleHarbourSurface(mask,HarbourBounds,at).R<=.5f)
                        throw new InvalidOperationException($"{lowerId} has no pavement beside the ramp at {at}");
                    CheckPose(at,forward,lowerId,null);
                }
                GD.Print($"ANTILA_SO_UK_TAI_PO_PARALLEL_CLEARANCE_OK: {lowerId}, {stations.Length} stock-bus poses at the lower pavement edge");
            }
        }
        finally{PrepareWorldAt(original);_buildingStreamingCheck=previous;}
    }

    private static (Vector3 Deck,Vector3 DeckForward,Vector3 Ground,Vector3 GroundForward) FindSoUkTaiPoCrossing(
        string id,List<Vector3> deckPath,List<Vector3> lowerPath)
    {
        static Vector2 Flat(Vector3 point)=>new(point.X,point.Z);
        static Vector3 AtCrossing(Vector3 from,Vector3 to,Vector2 at)
        {
            var axis=Flat(to)-Flat(from);
            float fraction=(at-Flat(from)).Dot(axis)/axis.LengthSquared();
            return new(at.X,Mathf.Lerp(from.Y,to.Y,fraction),at.Y);
        }
        for(int i=1;i<deckPath.Count;i++)
            for(int j=1;j<lowerPath.Count;j++)
            {
                var a=deckPath[i-1];var b=deckPath[i];var c=lowerPath[j-1];var d=lowerPath[j];
                var intersection=Geometry2D.SegmentIntersectsSegment(Flat(a),Flat(b),Flat(c),Flat(d));
                if(intersection.VariantType==Variant.Type.Nil)continue;
                var at=intersection.AsVector2();
                return (AtCrossing(a,b,at),(b-a).Normalized(),AtCrossing(c,d,at),(d-c).Normalized());
            }
        throw new InvalidOperationException($"{id} does not cross its reviewed lower road");
    }
}
