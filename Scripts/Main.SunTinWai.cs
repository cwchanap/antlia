using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

public partial class Main
{
    private const int SunTinWaiIndex=ShaTinDriveIndex+1;
    private const string SunTinWaiName="Tai Wai Station → Che Kung Temple → Sun Tin Wai";
    private readonly HashSet<string> _sunTinWaiRoads=new(StringComparer.Ordinal);
    private string[] _sunTinWaiOut=Array.Empty<string>(),_sunTinWaiBack=Array.Empty<string>();
    public bool HasSunTinWaiDrive=>HasHarbourDrive(SunTinWaiIndex);

    private void LoadSunTinWai(JsonElement data)
    {
        var metadata=data.GetProperty("metadata");
        if(metadata.GetProperty("version").GetInt32()!=1 || metadata.GetProperty("speed_limit_kmh").GetInt32()!=50)
            throw new InvalidOperationException("Unsupported Sun Tin Wai survey");
        foreach(var road in data.GetProperty("roads").EnumerateArray())
        {
            string id=road.GetProperty("id").GetString()!;
            int direction=road.GetProperty("direction").GetInt32();
            if(direction is not (1 or 3) || road.GetProperty("source_level").GetInt32()!=0 || !_sunTinWaiRoads.Add(id))
                throw new InvalidOperationException("Invalid Tai Wai surface section "+id);
            // The local extract is in native CSDI order, including one-way streets.
            _travelDirections.Add(id,direction==3?1:0);
        }
        _sunTinWaiOut=data.GetProperty("outward").Deserialize<string[]>()!;
        _sunTinWaiBack=data.GetProperty("returning").Deserialize<string[]>()!;
        var drive=_sunTinWaiOut.Concat(_sunTinWaiBack).ToArray();
        if(_sunTinWaiRoads.Count!=34 || drive.Length!=44 ||
            !_sunTinWaiRoads.IsSubsetOf(drive.Select(id=>id.TrimStart('-'))))
            throw new InvalidOperationException("Incomplete Sun Tin Wai itinerary");
        foreach(string id in drive)
            if(!_travelDirections.TryGetValue(id.TrimStart('-'),out int direction) ||
                direction!=0 && direction!=(id.StartsWith('-')?-1:1))
                throw new InvalidOperationException("Wrong-way or missing Sun Tin Wai section "+id);
    }

    private void CheckShaTinTauJoins()
    {
        Vector3[] Faces(string id)=>GetNode<MeshInstance3D>("ShaTinRoads/Road_"+id).Mesh.GetFaces();
        // BuildShaTinStrip emits (left, next left, right), (right, next left, next right).
        Vector2[] Outline(string id)
        {
            var faces=Faces(id);
            var left=new List<Vector2>();
            var right=new List<Vector2>();
            for(int i=0;i<faces.Length;i+=6)
            {
                left.Add(new(faces[i].X,faces[i].Z));
                right.Add(new(faces[i+2].X,faces[i+2].Z));
            }
            left.Add(new(faces[^2].X,faces[^2].Z));
            right.Add(new(faces[^1].X,faces[^1].Z));
            right.Reverse();
            return left.Concat(right).ToArray();
        }
        if(Geometry2D.IntersectPolygons(Outline("TD_59043"),Outline("TD_58080")).Count!=0)
            throw new Exception("Opposing Sha Tin Tau Road carriageways overlap at Chun Shek");
        var upper=Faces("TD_58555");
        var lower=Faces("TD_56804");
        if(upper[^2]!=lower[0] || upper[^1]!=lower[2])
            throw new Exception("Sha Tin Tau Road has an open seam at the Sun Tin Wai fork");
        GD.Print("ANTILA_SHA_TIN_TAU_JOINS_OK: separate Chun Shek carriageways, welded upper fork");
    }

    private async Task CheckSunTinWai()
    {
        CheckShaTinTauJoins();
        ShowScreen(AppScreen.FreeDrive);
        using var key=new InputEventKey {Keycode=Key.Comma,PhysicalKeycode=Key.Comma,Pressed=true};
        _UnhandledInput(key);
        if(Menu || !HarbourDrive || ActiveFreeDriveGuide is not {Shortcut:","} guide ||
            guide.Outward[^1].DistanceTo(guide.Return[0])>.01f || guide.Return[^1].DistanceTo(guide.Outward[0])>.01f ||
            Hud.SpeedLimitBadge!=50)
            throw new Exception("The comma shortcut needs a connected Tai Wai loop and speed badge");
        Hud.CheckFreeDriveGuideMap(guide);
        CheckSignedCabPostings(new[]{
            ("TD_164494",44f,50),("TD_260532",180f,50),("TD_59043",132f,50),("-TD_56804",105f,50),
            ("TD_164234",47f,50),("TD_58098",94f,50),("TD_56804",150f,50),("TD_59920",160f,50)
        },true);
        var space=GetWorld3D().DirectSpaceState;
        var station=SourcePath("TD_164494");
        float minHeight=float.PositiveInfinity;
        bool podium=false;
        for(int d=24;d<=64;d++)
        {
            var at=GradeReviewPoint(station,d);
            using var up=PhysicsRayQueryParameters3D.Create(at+Vector3.Up*4.2f,at+Vector3.Up*12,1);
            using var ceiling=space.IntersectRay(up);
            if(ceiling.Count==0 || ceiling["position"].AsVector3().Y-at.Y<5.6f)
                throw new Exception($"Tai Wai Station needs covered bus clearance at {d} m");
            podium|=(ceiling["collider"].AsGodotObject() as Node)?.GetParent()?.Name=="EstateBuildings";
            minHeight=Mathf.Min(minHeight,ceiling["position"].AsVector3().Y-at.Y);
        }
        if(!podium)throw new Exception("Missing podium above Tai Wai Station");
        GD.Print($"ANTILA_TAI_WAI_STATION_OK: 41 headroom probes, minimum {minHeight:0.00} m, eight cab readings");
        var path=_sunTinWaiOut.Concat(_sunTinWaiBack).ToArray();
        var points=SourcePath(path);
        float length=points.Zip(points.Skip(1),(a,b)=>a.DistanceTo(b)).Sum();
        if(length is <3970 or >4000)throw new Exception("Unexpected Tai Wai loop length "+length);
        int probes=await CheckHarbourBusClearance((SunTinWaiName,points),SourceLaneData(path),fitAreaProfile:true);
        var drives=new Dictionary<string,(string[] SourceIds,float LaneSide,List<Vector3>? Guide)> {
            // Continue onto the opening section to test the roundabout join in motion.
            [SunTinWaiName]=(path.Append(_sunTinWaiOut[0]).ToArray(),-1,null)
        };
        // Sample all three axles independently of the controller's pitch calculation.
        var wheels=Bus.Model.FindChildren("Wheel_*","Node3D",true,false).Cast<Node3D>()
            .Select(w=>Bus.ToLocal(w.GlobalPosition)).Select(p=>new Vector3(p.X,0,p.Z)).ToArray();
        if(wheels.Length!=6)throw new Exception("Sun Tin Wai needs all six wheel positions");
        using var ray=new PhysicsRayQueryParameters3D {CollisionMask=1};
        int ticks=0;
        float lastY=0,lastPitch=0,maxStep=0,maxPitch=0,maxGap=0;
        void CheckRide(int index)
        {
            var pose=Bus.GlobalTransform;
            float y=pose.Origin.Y,pitch=Bus.Rotation.X;
            if(ticks++>0)
            {
                maxStep=Mathf.Max(maxStep,Mathf.Abs(y-lastY));
                maxPitch=Mathf.Max(maxPitch,Mathf.RadToDeg(Mathf.Abs(pitch-lastPitch)));
            }
            lastY=y;lastPitch=pitch;
            if(!Bus.IsOnFloor() || maxStep>.03f || maxPitch>.25f)
                throw new Exception($"Sun Tin Wai ride at point {index}, tick {ticks}: grounded={Bus.IsOnFloor()}, step={maxStep:F3} m, pitch change={maxPitch:F3}°");
            foreach(var wheel in wheels)
            {
                var at=pose*wheel;
                ray.From=at+Vector3.Up*.5f;ray.To=at-Vector3.Up;
                using var floor=space.IntersectRay(ray);
                if(floor.Count==0 || !IsShaTinRoadFloor((floor["collider"].AsGodotObject() as Node)?.GetParent()?.Name.ToString()))
                    throw new Exception($"No road under Sun Tin Wai wheel at {at}, point {index}, tick {ticks}");
                float gap=at.Y-floor["position"].AsVector3().Y;
                if(Mathf.Abs(gap)>.05f)
                    throw new Exception($"Sun Tin Wai wheel gap {gap:F3} m at {at}, point {index}, tick {ticks}");
                maxGap=Mathf.Max(maxGap,gap);
            }
        }
        await CheckHarbourDrives(signedDrives:drives,checkShaTinChassis:true,checkRide:CheckRide);
        GD.Print($"ANTILA_SUN_TIN_WAI_RIDE_OK: {ticks} grounded ticks, {ticks*wheels.Length} wheel probes, maximum gap {maxGap:F3} m, step {maxStep:F3} m, pitch change {maxPitch:F3}°");
        GD.Print($"ANTILA_SUN_TIN_WAI_OK: {_sunTinWaiRoads.Count} new sections, {length:0} m including the Tai Wai roundabout, {probes} body probes");
    }
}
