using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;

public partial class Main
{
    private const int KwunTongTownCentreDriveIndex=21;
    private const string KwunTongTownCentreDriveName="Kwun Tong Town Centre loop";
    private const string KwunTongTownCentreRejoin="-TD_101192";
    public bool HasKwunTongTownCentre {get;private set;}
    public bool HasKwunTongTownCentreDrive=>HasHarbourDrive(KwunTongTownCentreDriveIndex);

    private async Task CheckKwunTongTownCentre()
    {
        if(!HasKwunTongDrive || !HasKwunTongTownCentreDrive)
            throw new Exception("Kwun Tong Town Centre requires the Ngau Tau Kok drive and its new town-centre continuation");
        var ids=_harbourRouteSources[KwunTongTownCentreDriveIndex];
        var points=_harbourRoutes[KwunTongTownCentreDriveIndex].Points;
        if(ids.Length!=30 || ids[0]!="-TD_101742" || ids[^1]!="-TD_101433" ||
            points.Any(p=>Mathf.Abs(p.Y)>.05f) || points.Max(p=>p.X)<5600)
            throw new Exception("Kwun Tong Town Centre needs the 30 reviewed at-grade sections from Ngau Tau Kok through Hoi Yuen Road");
        if(points[0].DistanceTo(SourcePath(KwunTongTownCentreRejoin)[^1])>=.12f)
            throw new Exception("The town-centre loop must rejoin the retained Kwun Tong Road carriageway");
        int support=CheckKwunTongTownCentreSurfaces();
        await CheckKwunTongStationClearance();
        Hud.CheckExpandedMapFooter();
        await CheckKwunTongShortcut(KwunTongTownCentreDriveIndex,Key.Key7);
        GD.Print($"ANTILA_KWUN_TONG_TOWN_CENTRE_READY_OK: physical 7 from menu and stopped driving; {ids.Length} signed sections; {support} lane-support probes; retained road rejoin; map, pause, completed-service and motion guards");
    }

    private int CheckKwunTongTownCentreSurfaces()
    {
        using var survey=new RoadSurvey(this);
        int support=CheckSourceDriveLanes(KwunTongTownCentreDriveIndex);
        CheckKwunTongTownCentreTerrain();
        CheckKwunTongTownStreetScenery();
        return support;
    }

    private void CheckKwunTongTownCentreTerrain()
    {
        var space=GetWorld3D().DirectSpaceState;
        Godot.Collections.Dictionary Ray(Vector3 start,Vector3 end)
        {
            using var query=PhysicsRayQueryParameters3D.Create(start,end,1);
            return space.IntersectRay(query);
        }
        static StringName? MeshName(Godot.Collections.Dictionary hit)=>(hit["collider"].AsGodotObject() as Node)?.GetParent()?.Name;
        foreach(var at in new[]{new Vector3(4896,0,-2198.64f),new Vector3(4904,0,-2198.64f),new Vector3(5247.8f,0,-2063.3f)})
        {
            using var hit=Ray(at+Vector3.Up*.6f,at+Vector3.Down*.6f);
            if(hit.Count==0 || MeshName(hit)!="HarbourGround" || Mathf.Abs(hit["position"].AsVector3().Y)>.05f)
                throw new Exception($"Kwun Tong Town Centre needs continuous grade-level ground at {at}");
        }
        using(var seam=Ray(new(4896,.6f,-2198.64f),new(4904,.6f,-2198.64f)))
            if(seam.Count!=0)throw new Exception("The old X4900 boundary still blocks Kwun Tong Road");
        using(var wall=Ray(new(4894,.6f,-2450),new(4906,.6f,-2450)))
            if(wall.Count==0 || MeshName(wall)!="KowloonBoundary" || Mathf.Abs(wall["position"].AsVector3().X-4900)>1.5f)
                throw new Exception("Kwun Tong needs its outer boundary at (4900, -2450)");
        // District ground lies beyond the former east wall, so the town's ground runs onto it.
        using(var east=Ray(new(5664,.6f,-2100),new(5676,.6f,-2100)))
        using(var town=Ray(new(5668,.6f,-2100),new(5668,-.6f,-2100)))
            if(east.Count!=0 || BoundaryWallAt(new(5670,-2100)) || town.Count==0 || MeshName(town)!="HarbourGround" ||
                Mathf.Abs(town["position"].AsVector3().Y)>.05f)
                throw new Exception("Kwun Tong's ground must run open to the district ground at (5670, -2100)");
        CheckDistrictGroundContinues(new(5672,-2100));
        CheckKwunTongTownCentreBackdrop();
        GD.Print("ANTILA_KWUN_TONG_TOWN_CENTRE_TERRAIN_OK: continuous land, former seam open, retained west wall, open east edge, surveyed water");
    }

    private async Task CheckKwunTongStationClearance()
    {
        const string stationMesh="Collision_43_-15";
        var at=new Vector3(5604.51f,0,-1895.183f);
        bool previous=_buildingStreamingCheck;_buildingStreamingCheck=true;
        try
        {
            if(PrepareBuildingProbe(at))await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
            var space=GetWorld3D().DirectSpaceState;
            bool MeetsHeight(float start,float end,float height,string mesh)
            {
                using var ray=PhysicsRayQueryParameters3D.Create(at+Vector3.Up*start,at+Vector3.Up*end,1);
                using var hit=space.IntersectRay(ray);
                return hit.Count>0 && Mathf.Abs(hit["position"].AsVector3().Y-height)<.1f &&
                    (hit["collider"].AsGodotObject() as Node)?.GetParent()?.Name==mesh;
            }
            if(!MeetsHeight(1,-1,0,"HarbourGround") || !MeetsHeight(4.25f,8,5.8f,stationMesh) ||
                !MeetsHeight(20,8,13.6f,stationMesh))
                throw new Exception("Kwun Tong Station needs supported ground, 5.8 m headroom and its retained 13.6 m roof");

            // Cast from the open lane into a known lower support below the soffit.
            var supportWall=new Vector3(5613.1016f,2.1f,-1889.2413f);
            using var supportRay=PhysicsRayQueryParameters3D.Create(at+Vector3.Up*2.1f,new(5614.3353f,2.1f,-1888.3881f),1);
            using var supportHit=space.IntersectRay(supportRay);
            if(supportHit.Count==0 || supportHit["position"].AsVector3().DistanceTo(supportWall)>.12f ||
                (supportHit["collider"].AsGodotObject() as Node)?.GetParent()?.Name!=stationMesh)
                throw new Exception("Kwun Tong Station needs a physical lower support wall beside the carriageway");

            var road=HarbourRoads[_harbourRoadIndex["TD_100340"]].Points;
            int nearest=Enumerable.Range(1,road.Count-1).MinBy(i=>
                at.DistanceSquaredTo(Geometry3D.GetClosestPointToSegment(at,road[i-1],road[i])));
            var forward=(road[nearest]-road[nearest-1]).Normalized();
            using var shape=new BoxShape3D {Size=new(2.48f,4.2f,10.55f)};
            using var envelope=new PhysicsShapeQueryParameters3D {Shape=shape,CollisionMask=1,
                Transform=new Transform3D(new Basis(Vector3.Up,Mathf.Atan2(-forward.X,-forward.Z)),at+Vector3.Up*2.12f)};
            if(space.IntersectShape(envelope,1).Count!=0)
                throw new Exception("The full bus must fit beneath Kwun Tong Station on the surveyed carriageway");
        }
        finally{PrepareWorldAt(Bus.Position);_buildingStreamingCheck=previous;}
        GD.Print("ANTILA_KWUN_TONG_STATION_CLEARANCE_OK: supported ground, lower support wall, full bus envelope, 5.8 m underside and 13.6 m roof");
    }
}
