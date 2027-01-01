using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

public partial class Main
{
    private const string GloucesterRamp="ID_024648",GloucesterLower="ID_015818";

    // Shift each cross-section as a unit before creating collision. Both
    // joints stay fixed and the deck, sides and paint retain their shared seams.
    private void OffsetHarbourRamp(string id,float offset)
    {
        if(!_harbourRoadIndex.TryGetValue(id,out int index))return;
        var points=HarbourRoads[index].Points;
        var along=(points[^1]-points[0]).Slide(Vector3.Up).Normalized();
        var right=along.Cross(Vector3.Up);
        var start=points[0];float length=along.Dot(points[^1]-start);
        Vector3 Fit(Vector3 p)
        {
            float s=along.Dot(p-start);
            float blend=Mathf.SmoothStep(4,34,s)*Mathf.SmoothStep(4,30,length-s);
            return p+right*(offset*blend);
        }
        FitHarbourRamp(id,Fit);
    }

    private static void FitHarbourStrip(MeshInstance3D node,Func<Vector3,Vector3> fit)
    {
        var source=(ArrayMesh)node.Mesh;
        if(source.GetSurfaceCount()!=1 || source.SurfaceGetPrimitiveType(0)!=Mesh.PrimitiveType.Triangles)
            throw new InvalidOperationException("Unexpected harbour strip: "+node.Name);
        using var arrays=source.SurfaceGetArrays(0);
        var vertices=arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        for(int i=0;i<vertices.Length;i++)vertices[i]=fit(vertices[i]);
        arrays[(int)Mesh.ArrayType.Vertex]=vertices;
        // Never edit a cached scene resource: every instance of the scene shares it.
        var mesh=new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles,arrays);
        mesh.SurfaceSetMaterial(0,source.SurfaceGetMaterial(0));
        node.Mesh=mesh;
    }

    // The surface atlas covers the original ground footprint. A deck eased
    // to meet that ground still has its own road, paint and collision mesh.
    private readonly Dictionary<int,(float Width,List<Vector3> Points)> _rampGroundAlignments=new();

    private void FitHarbourRamp(string id,Func<Vector3,Vector3> fit)
    {
        _rampFits.Add((id,fit));
        FitHarbourPath(id,HarbourRoads[_harbourRoadIndex[id]].Points.ToDictionary(p=>p,fit));
    }

    private void FitHarbourPath(string id,Dictionary<Vector3,Vector3> fitted)
    {
        int index=_harbourRoadIndex[id];
        var points=HarbourRoads[index].Points;
        _rampGroundAlignments.Add(index,(HarbourRoads[index].Width,new(points)));
        for(int i=0;i<points.Count;i++)points[i]=fitted[points[i]];
        for(int route=0;route<_harbourRouteSources.Count;route++)
        {
            if(!_harbourRouteSources[route].Any(member=>member.TrimStart('-')==id))continue;
            var path=_harbourRoutes[route].Points;
            for(int j=0;j<path.Count;j++)if(fitted.TryGetValue(path[j],out var at))path[j]=at;
        }
    }

    // Harbour Drive and Marsh Road meet existing deck strips. Move each cross-section by
    // the change in centreline height, including its paint, fascia and collision.
    private void FitHarbourProfile(string id,float[] heights)
    {
        var line=HarbourRoads[_harbourRoadIndex[id]].Points;
        if(heights.Length!=line.Count)throw new InvalidOperationException("Stale Harbour Road profile "+id);
        var plan=line.Select(p=>new Vector2(p.X,p.Z)).ToArray();
        for(int i=1;i<plan.Length;i++)
            if(plan[i]==plan[i-1])throw new InvalidOperationException($"Zero-length plan segment in Harbour Road profile {id} at point {i}");
        var change=line.Select((p,i)=>heights[i]-p.Y).ToArray();
        FitHarbourRamp(id,p=>
        {
            var at=new Vector2(p.X,p.Z);
            float best=float.PositiveInfinity,shift=0;
            for(int i=1;i<plan.Length;i++)
            {
                var span=plan[i]-plan[i-1];
                float t=Mathf.Clamp(span.Dot(at-plan[i-1])/span.LengthSquared(),0,1);
                float distance=at.DistanceSquaredTo(plan[i-1]+span*t);
                if(distance>=best)continue;
                best=distance;
                shift=Mathf.Lerp(change[i-1],change[i],t);
            }
            return p+Vector3.Up*shift;
        });
    }

    // Fit the route geometry for previews now. Apply the same transforms to the GLB at first drive.
    private readonly List<(string Id,Func<Vector3,Vector3> Fit)> _rampFits=new();

    private void FitHarbourAlignments()
    {
        // Clear the Gloucester lower carriageway and keep a turning bus on
        // the 3 m Fung Mo approach clear of the neighbouring TD_103731 deck.
        OffsetHarbourRamp(GloucesterRamp,.85f);
        OffsetHarbourRamp("TD_103954",.75f);

        // Keep the full merge flat until the ramp edge is outside the adjacent swept bus body.
        // Use the same adjustment at each cross-section, including the flared lower fascia.
        void EaseMerge(string id,bool fromEnd,float flat,float transition)
        {
            if(!_harbourRoadIndex.TryGetValue(id,out int index))return;
            var road=HarbourRoads[index].Points.ToList();
            var origin=fromEnd?road[^1]:road[0];
            var axis=((fromEnd?road[^2]:road[1])-origin).Slide(Vector3.Up).Normalized();
            var stations=road.Select(p=>(p-origin).Dot(axis)).ToArray();
            Vector3 Ease(Vector3 p)
            {
                float d=(p-origin).Dot(axis);
                if(d>=transition || d< -1 || p.DistanceTo(origin)>transition+8)return p;
                int step=fromEnd?-1:1,i=fromEnd?road.Count-1:0;
                while(i+step>=0 && i+step<road.Count && stations[i+step]<d)i+=step;
                float height=Mathf.Lerp(road[i].Y,road[i+step].Y,
                    Mathf.Clamp(Mathf.InverseLerp(stations[i],stations[i+step],d),0,1));
                float drop=height*(1-Mathf.SmoothStep(flat,transition,d));
                return p-Vector3.Up*(p.Y>=0?Mathf.Min(p.Y,drop):drop);
            }
            FitHarbourRamp(id,Ease);
        }
        EaseMerge("TD_103022",true,12,37);
        EaseMerge("TD_103877",false,26,53);
    }

    // The imported flyovers have separate surfaces, soffits and sides. Extend all
    // four together before collision is built. The running lanes and paint stay put.
    private void FitBusShoulders()
    {
        void Shoulder(string id,Func<Vector3,Vector3> fit)
        {
            foreach(string part in new[]{"Road","DeckSoffit","DeckLeft","DeckRight"})
                FitHarbourStrip(_harbour.GetNode<MeshInstance3D>(part+"_"+id),fit);
        }

        // Route 1 crosses the narrow west seam at the Fung Mo Street fork.
        Shoulder("TD_102579",p=>p.X<1752?p+Vector3.Left*.85f:p);
        // Route 211 uses different exits from the Ma Chai Hang roundabout on each leg.
        foreach(string id in new[]{"TD_102668","TD_102658","TD_102663","TD_102601","TD_103804","TD_102667"})
        {
            var line=HarbourRoads[_harbourRoadIndex[id]].Points.Select(p=>new Vector2(p.X,p.Z)).ToArray();
            Shoulder(id,p=>
            {
                var at=new Vector2(p.X,p.Z);
                float extra=1.15f*(1-Mathf.SmoothStep(19,34,at.DistanceTo(new(1744.5f,-5375.5f))));
                if(extra==0)return p;
                var nearest=line[0];
                for(int i=1;i<line.Length;i++)
                {
                    var q=Geometry2D.GetClosestPointToSegment(at,line[i-1],line[i]);
                    if(q.DistanceSquaredTo(at)<nearest.DistanceSquaredTo(at))nearest=q;
                }
                var offset=(at-nearest).Normalized()*extra;
                return p+new Vector3(offset.X,0,offset.Y);
            });
        }
    }

    private void FitHarbourJunctions()
    {
        foreach(string id in _districtApproaches)
            if(_harbour.GetNodeOrNull<MeshInstance3D>("Paint_"+id) is { } paint)paint.Visible=false;
        foreach(var (id,fit) in _rampFits)
        foreach(string strip in new[]{"Road","DeckSoffit","DeckLeft","DeckRight","DeckRailLeft","DeckRailRight","Paint"})
        {
            if(strip=="Paint" && HarbourRoads[_harbourRoadIndex[id]].Width<5)continue; // Single lane, no divider.
            var node=_harbour.GetNodeOrNull<MeshInstance3D>(strip+"_"+id);
            if(node!=null)FitHarbourStrip(node,fit);
            else if(!strip.StartsWith("DeckRail",StringComparison.Ordinal))
                throw new InvalidOperationException("Missing ramp strip: "+strip+"_"+id);
        }
        _rampFits.Clear();
        FitBusShoulders();
        if(!_kowloonAreaUnderpassIds.Contains("TD_260964"))return;
        // Set back the inside corner of the depressed junction along the eastern arm.
        // Move both ends of the vertical wall and the adjoining floor seams together.
        Vector3 Corner(Vector3 p)=>Mathf.Abs(p.X+869.9049f)<.02f && Mathf.Abs(p.Z+857.978f)<.02f
            ?p+new Vector3(1.8f,0,-.049f):p;
        foreach(string strip in new[]{"Road_AustinWestDepressedJunction","TrenchWall_AustinWestDepressedJunction",
                                     "Road_TD_260963","TrenchWallLeft_TD_260963"})
            FitHarbourStrip(_harbour.GetNode<MeshInstance3D>(strip),Corner);
    }

    private async Task CheckApproachLanes()
    {
        await DriveStraight("GLOUCESTER",GloucesterLower,12,16,378,33);
        if(_harbourRoadIndex.ContainsKey("TD_266684"))
            await DriveStraight("KAI_TAK","TD_266684",86,88,480,54);
    }

    private async Task DriveStraight(string name,string id,int first,int last,int frames,float minimum)
    {
        var road=HarbourRoads[_harbourRoadIndex[id]];
        var start=road.Points[first];var forward=(road.Points[last]-start).Slide(Vector3.Up).Normalized();
        bool processing=IsPhysicsProcessing(),wasAutomatic=Bus.AutomaticTest;
        var original=Bus.GlobalTransform;
        SetPhysicsProcess(false);Bus.AutomaticTest=true;
        try
        {
            PrepareWorldAt(start);
            await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
            foreach(float offset in BusEnvelopeOffsets(road.Width,road.Elevated))
            {
                Bus.ResetAt(start+Vector3.Up*.1f+forward.Cross(Vector3.Up)*offset,Mathf.Atan2(-forward.X,-forward.Z));
                Bus.TestSteer=Bus.TestThrottle=Bus.TestBrake=0;
                for(int i=0;i<20;i++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
                var from=Bus.Position;int contacts=Bus.Collisions;
                if(!Bus.IsOnFloor())throw new Exception("Missing "+name+" floor at "+from);
                Bus.TestThrottle=1;
                for(int i=0;i<frames && contacts==Bus.Collisions;i++)
                    await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
                float distance=forward.Dot(Bus.Position-from);
                if(contacts!=Bus.Collisions || distance<minimum || !Bus.IsOnFloor())
                    throw new Exception($"{name} lane {offset} blocked at {distance:0.00} m, position {Bus.Position}");
                GD.Print($"ANTILA_{name}_LANE_OK: offset {offset} m, {distance:0.00} m without contact");
            }
        }
        finally
        {
            Bus.TestThrottle=0;Bus.AutomaticTest=wasAutomatic;
            Bus.ResetAt(original.Origin,original.Basis.GetEuler().Y);
            SetPhysicsProcess(processing);
        }
    }

    // At a short junction segment the front and back can be on different roads.
    // Use the chord under the body, extending the samples across signed joins.
    private (Basis Heading,float Floor) ClearanceChord(string id,List<Vector3> points,int index,float halfLength)
    {
        if(IsKowloonAreaModeledRoad(id) && (points[index].DistanceTo(points[0])<halfLength ||
                                           points[index].DistanceTo(points[^1])<halfLength))
        {
            var connection=_kowloonAreas.SelectMany(a=>a.Connections)
                .FirstOrDefault(path=>path.Any(member=>member.TrimStart('-')==id));
            if(connection!=null)
            {
                var through=SourcePath(connection);
                if(connection.Contains("-"+id))through.Reverse();
                index=through.IndexOf(points[index]);
                points=through;
            }
        }
        Vector3 End(int step)
        {
            float remaining=halfLength;
            var p=points[index];
            for(int j=index+step;j>=0 && j<points.Count;j+=step)
            {
                var next=points[j];float length=p.DistanceTo(next);
                if(length>=remaining)return p.MoveToward(next,remaining);
                p=next;remaining-=length;
            }
            return p;
        }
        var front=End(1);var rear=End(-1);
        var heading=Basis.LookingAt((front-rear).Normalized(),Vector3.Up);
        // A rigid floor bridges a dip. Do not sink the body through the deck at a crest.
        float floor=Mathf.Max(points[index].Y,(front.Y+rear.Y)*.5f);
        return (heading,floor);
    }

    // When two driving surfaces meet, a box at the nominal centreline height can
    // touch the pavement under one end. Only classify low, named support surfaces
    // this way. A wall, building or overpass must still fail the scan.
    private static bool IsClearanceSupport(string name)
        =>name=="HarbourGround" || name.StartsWith("Road_",StringComparison.Ordinal) ||
          name.StartsWith("CoveredRoad_",StringComparison.Ordinal) ||
          name.StartsWith("DistrictRoad_",StringComparison.Ordinal);

    // A new district ramp may stand in one lane of a street, where a bus following the street can still get past:
    // at one offset across it, with nothing higher than a lip anywhere along the bus's length. A street that bends
    // beside a ramp is followed round, which one rigid box the length of the bus would not.
    private bool RoomBeside(PhysicsDirectSpaceState3D space,List<Vector3> path,int index,float width,Vector3 bus)
    {
        const float lip=.35f,length=2;
        var stations=new List<Transform3D>();
        float end=(bus.Z-length)/2;
        // The last station closes on the far end of the bus, overlapping the one before.
        for(int station=0;station<=Mathf.CeilToInt(2*end/length);station++)
        {
            float along=Mathf.Min(end,station*length-end);
            var at=path[index];var heading=Vector3.Zero;float left=Mathf.Abs(along);int step=along<0?-1:1;
            for(int j=index+step;j>=0 && j<path.Count && left>=0;j+=step)
            {
                var next=path[j];float run=at.DistanceTo(next);
                heading=(next-at)*step;
                at=at.MoveToward(next,left);left-=run;
            }
            if(heading==Vector3.Zero)heading=(path[index]-path[index-step])*step;
            stations.Add(new(Basis.LookingAt(heading.Normalized(),Vector3.Up),at+Vector3.Up*(.04f+lip+(bus.Y-lip)/2)));
        }
        using var slice=new BoxShape3D {Size=new(bus.X,bus.Y-lip,length)};
        using var past=new PhysicsShapeQueryParameters3D {Shape=slice,CollisionMask=Bus.CollisionMask};
        for(float offset=(bus.X-width)/2;offset<=(width-bus.X)/2;offset+=.25f)
            if(stations.All(station=>
            {
                past.Transform=station.Translated(station.Basis.X*offset);
                return space.IntersectShape(past,1).Count==0;
            }))return true;
        return false;
    }

    // A 28 m turn between the carriageways of Argyle Street, where the ramps of its flyovers now stand.
    private const string ClosedTurn="TD_108032";

    // The maps and the lane arrows leave it out, so that no driver is sent into the ramps.
    internal bool ClosedToDrivers(int road)=>_harbourRoadIndex.TryGetValue(ClosedTurn,out int closed) && road==closed;

    private async Task CheckHarbourClearance()
    {
        // Each tile corner and the entire bus footprint fit inside BuildingLoadRadius.
        // Keep neighbouring chunks resident instead of reloading them in source ID order.
        const float tile=BuildingLoadRadius*1.1f;
        var ids=_harbourRoadIndex.ToDictionary(pair=>pair.Value,pair=>pair.Key);
        var signed=_kowloonAreas.SelectMany(area=>area.Connections).SelectMany(path=>path)
            .GroupBy(id=>id.TrimStart('-')).ToDictionary(g=>g.Key,g=>g.Select(id=>id.StartsWith('-')?1:-1).Distinct().ToArray());
        var samples=new Dictionary<Vector2I,List<(int Road,int Point)>>();
        for(int j=0;j<RetainedHarbourRoadCount;j++)
        {
            if(ids[j]==ClosedTurn)continue;
            var path=HarbourRoads[j].Points;
            for(int i=1;i<path.Count-1;i++)
            {
                var cell=new Vector2I(Mathf.RoundToInt(path[i].X/tile),Mathf.RoundToInt(path[i].Z/tile));
                if(!samples.TryGetValue(cell,out var group))samples[cell]=group=new();
                group.Add((j,i));
            }
        }
        var stock=Bus.GetChildren().OfType<CollisionShape3D>().Single();
        var size=((BoxShape3D)stock.Shape).Size;
        using var query=new PhysicsShapeQueryParameters3D {Shape=stock.Shape,CollisionMask=Bus.CollisionMask};
        // Preserve the old 4.65 m headroom screen, but include low obstacles down to
        // the actual underside instead of translating the entire body upwards.
        const float extra=.39f;
        using var envelope=new BoxShape3D {Size=size+Vector3.Up*extra};
        using var screen=new PhysicsShapeQueryParameters3D {Shape=envelope,CollisionMask=Bus.CollisionMask};
        int count=0,margin=0,support=0,beside=0;
        var obstructions=new List<string>();
        bool prior=_buildingStreamingCheck;_buildingStreamingCheck=true;
        try
        {
            foreach(var (cell,group) in samples.OrderBy(k=>k.Key.X).ThenBy(k=>(k.Key.X%2==0?1:-1)*k.Key.Y))
            {
                PrepareWorldAt(new Vector3(cell.X*tile,0,cell.Y*tile));
                await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
                var space=GetWorld3D().DirectSpaceState;
                foreach(var (j,i) in group)
                {
                    var road=HarbourRoads[j];var id=ids[j];var points=road.Points;
                    var p=points[i];
                    var (tangent,floor)=ClearanceChord(id,points,i,size.Z/2);
                    var offsets=BusEnvelopeOffsets(road.Width,road.Elevated);
                    // A tapered one-way deck has only the signed through lane. At the
                    // single-lane K51 fork its centre is the actual travel line.
                    if(_kowloonAreaDeckIds.Contains(id) && signed.TryGetValue(id,out var directions))
                        offsets=road.Width<5?new[]{0f}:directions.Select(sign=>sign*BusLaneCenterOffset(road.Width,true)).ToArray();
                    // What a bus at this offset runs into: nothing where it passes.
                    (string[] Contacts,bool Margin,bool Support) Sweep(float offset)
                    {
                        var pose=new Transform3D(tangent,p+tangent.X*offset+Vector3.Up*(floor-p.Y+.04f))*stock.Transform;
                        screen.Transform=new(tangent,pose.Origin+tangent.Y*(extra/2));
                        if(space.IntersectShape(screen,1).Count==0)return (Array.Empty<string>(),false,false);
                        if(road.Elevated || road.Tunnel)
                        {
                            float rise=MeasureAreaProfileBodyFit(space,pose.Origin,tangent,size);
                            // A new district road may lap an older one with a lip, up to what a vehicle rides over.
                            if(rise>.12f && (rise>.35f || MeasureAreaProfileBodyFit(space,pose.Origin,tangent,size,districtRoads:false)>.12f))
                                throw new Exception($"{id} requires {rise:0.000} m of floor lift at {p}");
                            pose.Origin+=Vector3.Up*rise;
                        }
                        query.Transform=pose;
                        var body=space.IntersectShape(query);
                        if(body.Count==0)return (Array.Empty<string>(),true,false);
                        string[] contacts=body.Select(hit=>(hit["collider"].AsGodotObject() as Node)?.GetParent()?.Name.ToString()??"unknown").ToArray();
                        // Verify that the contact is confined to the bottom 12 cm of
                        // the body, the same support allowance as the area profile test.
                        query.Transform=new(tangent,pose.Origin+Vector3.Up*.12f);
                        bool Pavement(string name)=>IsClearanceSupport(name) ||
                            ((name.StartsWith("DeckLeft_",StringComparison.Ordinal) || name.StartsWith("DeckRight_",StringComparison.Ordinal)) &&
                             contacts.Contains("Road_"+name[(name.IndexOf('_')+1)..]));
                        if(contacts.All(Pavement) && space.IntersectShape(query,1).Count==0)
                            return (Array.Empty<string>(),false,true);
                        // A new district road may lap an older one with a lip, up to what a vehicle rides over.
                        static bool NewRoad(string name)=>name.StartsWith("DistrictRoad_",StringComparison.Ordinal);
                        query.Transform=new(tangent,pose.Origin+Vector3.Up*.35f);
                        if(contacts.Any(NewRoad) && contacts.All(name=>NewRoad(name) || Pavement(name)) && space.IntersectShape(query,1).Count==0)
                            return (Array.Empty<string>(),false,true);
                        return (contacts,false,false);
                    }
                    bool? room=null;
                    foreach(float offset in offsets)
                    {
                        count++;
                        var (contacts,onMargin,onPavement)=Sweep(offset);
                        if(onMargin)margin++;
                        if(onPavement)support++;
                        if(contacts.Length==0)continue;
                        if(!road.Elevated && !road.Tunnel && contacts.All(name=>name.StartsWith("District",StringComparison.Ordinal)) && (room??=RoomBeside(space,points,i,road.Width,size)))
                        {beside++;continue;}
                        obstructions.Add($"{id} point {i}, offset {offset:0.00} m at {p}: {string.Join(",",contacts)}");
                    }
                }
            }
        }
        finally
        {
            try {PrepareWorldAt(Bus.Position);await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);}
            finally {_buildingStreamingCheck=prior;}
        }
        GD.Print($"ANTILA_HARBOUR_CLEARANCE: {count} poses, {margin} margin only, {support} pavement contacts, {beside} beside a new ramp, {obstructions.Count} obstructions");
        if(obstructions.Count>0)throw new Exception("Harbour obstructions: "+string.Join("; ",obstructions));
        GD.Print($"ANTILA_HARBOUR_CLEARANCE_OK: {count} bus envelope queries");
    }

    private async void RunHarbourClearanceCheck()
    {
        try
        {
            SelfTest=true;BeginRoute(0);
            await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
            await CheckApproachLanes();
            // Exercise both the northbound Lin Cheung bend and the one-lane K51 grade change
            // with the same signed drives and steering guides as the area suite.
            var drives=new Dictionary<string,(string[] SourceIds,float LaneSide,List<Vector3>? Guide)>();
            foreach(var connection in _kowloonAreaPhysicalPaths)
            {
                var ids=connection.Split(' ');
                bool fork=ids.Contains("-TD_101954");
                if(!fork && !ids.Contains("-TD_260969"))continue;
                _kowloonAreaDriveGuides.TryGetValue(connection,out var guide);
                drives.Add(fork?"Shun Lee K51 fork":"Lin Cheung northbound turn",(ids,fork?0:-1,guide));
            }
            if(HasWongTaiSinConnections)
            {
                var merge=new[]{"-TD_103026","-TD_103027","-TD_103020","-TD_103024"};
                drives.Add("Hammer Hill roundabout merge",(merge,-1,null));
                drives.Add("Hammer Hill centre",(merge,0,null));
                drives.Add("Hammer Hill right lane",(merge,1,null));
                drives.Add("Lung Cheung flyover split",(new[]{"-TD_103948","-TD_103949","-TD_103447"},-1,null));
            }
            if(_harbourRoadIndex.ContainsKey("TD_107050"))
                drives.Add("Sham Mong ramp",(new[]{"-TD_107050"},-1,null));
            if(HasWongTaiSinConnections)
                drives.Add("Fung Mo elevated approach",(new[]{"-TD_102669","-TD_103486","-TD_103731"},-1,null));
            if(drives.Count>0)await CheckHarbourDrives(signedDrives:drives);
            await CheckHarbourClearance();
            QuitGame();
        }
        catch(Exception error){GD.PushError(error.ToString());QuitGame(1);}
    }
}
