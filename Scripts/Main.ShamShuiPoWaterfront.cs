using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;

public partial class Main
{
    private const int StonecuttersDriveIndex=17;
    private const int StonecuttersStartSample=2;
    private const string StonecuttersDriveName="Stonecutters Island return loop";
    public bool HasShamShuiPoWaterfront {get;private set;}
    public bool HasStonecuttersDrive=>HasHarbourDrive(StonecuttersDriveIndex);

    private void CheckShamShuiPoWaterfront()
    {
        void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        Check(HasShamShuiPoWaterfront,"The Sham Shui Po waterfront check requires the surveyed waterfront map");
        var space=GetWorld3D().DirectSpaceState;
        Godot.Collections.Dictionary Ray(Vector3 start,Vector3 end)
        {
            using var ray=PhysicsRayQueryParameters3D.Create(start,end,1);
            return space.IntersectRay(ray);
        }
        static StringName? MeshName(Godot.Collections.Dictionary hit)=>(hit["collider"].AsGodotObject() as Node)?.GetParent()?.Name;
        void CheckGround(Vector3 at)
        {
            using var hit=Ray(at+Vector3.Up,at+Vector3.Down);
            Check(hit.Count>0 && Mathf.Abs(hit["position"].AsVector3().Y)<.03f && MeshName(hit)=="HarbourGround",
                $"Sham Shui Po waterfront needs continuous ground at {at}");
        }
        foreach(var at in new[]{new Vector3(-3150,0,-2800),new Vector3(-3600,0,-3300),new Vector3(-2690,0,-3100)})
            CheckGround(at);
        CheckGround(new(-3579.600f,0,-3545f));
        CheckGround(new(-3294.716f,0,-3744.594f));
        CheckGround(new(-3473.409f,0,-3625.920f));
        foreach(float x in new[]{-3130f,-2905f})
        {
            CheckGround(new(x,0,-3910));CheckGround(new(x,0,-3890));
            using var seam=Ray(new(x,.5f,-3910),new(x,.5f,-3890));
            Check(seam.Count==0,$"The former Lai Chi Kok map cut still blocks the waterfront at x={x}");
        }
        var land=new Vector3(-3955.270f,0,-2369.276f);
        var water=new Vector3(-3945.436f,0,-2371.091f);
        CheckGround(land);
        using(var coast=Ray(land+Vector3.Up*.5f,water+Vector3.Up*.5f))
            Check(coast.Count>0 && MeshName(coast)=="KowloonSeawall" && coast["position"].AsVector3().DistanceTo((land+water)/2+Vector3.Up*.5f)<.6f,
                "The charted Stonecutters seawall must block the real shore");
        var seaProbes=new[]{water,new Vector3(-3041.056f,0,-3292.660f),new Vector3(-4514.346f,0,-4783.724f)};
        CheckVisualWaterCoverage(seaProbes);
        foreach(var at in seaProbes)
        {
            using var sea=Ray(at+Vector3.Up,at+Vector3.Down*3);
            Check(sea.Count==0,$"Surveyed water must have no ground or sea-surface collider at {at}");
        }
        int retainedFixtures=_eastRecreationProps.Count(fixture=>WongTaiSinFollowUpSites.All(site=>site.Id!=fixture.Site));
        Check(_hasShamShuiPoRecreation && retainedFixtures==4752,
            "The waterfront expansion must retain the 4,752 approved recreation fixtures");
        GD.Print("ANTILA_SHAM_SHUI_PO_WATERFRONT_GROUND_OK: three district land probes, public road apron, two repaired dry pockets, two open former wall crossings, charted seawall, three visible collision-free water probes and 4752 retained recreation fixtures");
    }

    private void CheckVisualWaterCoverage(Vector3[] probes)
    {
        var water=_harbour.FindChild("HarbourWater",true,false) as MeshInstance3D;
        if(water?.Mesh==null || !water.IsVisibleInTree() || (water.Layers&Camera.CullMask)==0 ||
            water.MaterialOverride is not ShaderMaterial {Shader:not null})
            throw new Exception("Sham Shui Po waterfront requires a visible HarbourWater mesh with its sea shader");

        // Probe the imported render triangles at sea level without adding a water collider.
        var transform=water.GlobalTransform;
        var faces=water.Mesh.GetFaces();
        for(int i=0;i<faces.Length;i++)faces[i]=transform*faces[i];
        bool Covered(Vector3 at)
        {
            var start=at+Vector3.Down*1.9f;var end=at+Vector3.Down*2.1f;
            for(int i=0;i<faces.Length;i+=3)
            {
                var a=faces[i];var b=faces[i+1];var c=faces[i+2];
                // The sea shader uses Godot's clockwise, back-face-culled front faces.
                if((b-a).Cross(c-a).Y<0 && Geometry3D.SegmentIntersectsTriangle(start,end,a,b,c).VariantType!=Variant.Type.Nil)
                    return true;
            }
            return false;
        }
        foreach(var at in probes)
            if(!Covered(at))throw new Exception($"Sham Shui Po waterfront has no visible HarbourWater coverage at {at}");
    }

    private async Task CheckStonecuttersDrive()
    {
        void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        Check(HasStonecuttersDrive,"The Sham Shui Po waterfront requires the Stonecutters Island return loop");
        var drive=_harbourRoutes[StonecuttersDriveIndex];
        var sections=_harbourRouteSources[StonecuttersDriveIndex];
        Check(sections.Length==31 && sections[0]=="TD_8667" && sections[^1]=="TD_8627" &&
            drive.Points[0].DistanceTo(new(-3303.8830f,0,-4149.3852f))<.05f &&
            drive.Points[^1].DistanceTo(new(-2402.7942f,0,-3776.3562f))<.05f && drive.Points.All(p=>Mathf.Abs(p.Y)<.05f),
            "The Stonecutters route must use the 31 directed at-grade sections from Lai Po Road to Lin Cheung Road");
        var start=drive.Points[StonecuttersStartSample];
        int selected=RouteIndex,pending=_pendingRoute;
        using var shortcut=new InputEventKey {Keycode=Key.I,PhysicalKeycode=Key.Z,Pressed=true};
        using var tab=new InputEventKey {Keycode=Key.Tab,PhysicalKeycode=Key.Tab,Pressed=true};

        ShowRouteSelect();_UnhandledInput(shortcut);
        Check(!Menu && HarbourDrive && CabView && Bus.Position.DistanceTo(start)<3 && !Hud.MapShowsService,
            "Physical Z must start Stonecutters from route select");
        Check(CurrentStreet()=="LAI PO ROAD","The Stonecutters cab must start beyond the overlapping Lin Cheung Road junction");
        _UnhandledInput(tab);
        Check(Menu && RouteIndex==selected && Hud.MapShowsService,"Tab must return to the selected service");
        _harbourRoutes.RemoveAt(StonecuttersDriveIndex);
        try
        {
            var preview=Bus.Position;_UnhandledInput(shortcut);
            Check(!HasStonecuttersDrive && Menu && !HarbourDrive && Bus.Position==preview,
                "Z must leave route select open when the Stonecutters itinerary is missing");
        }
        finally{_harbourRoutes.Insert(StonecuttersDriveIndex,drive);}

        BeginRoute(selected);
        var stopped=Bus.Position;
        foreach(int state in new[]{0,1,2})
        {
            MapOpen=state==0;Paused=state==1;Complete=state==2;
            _UnhandledInput(shortcut);
            Check(!HarbourDrive && Bus.Position==stopped,"Z must respect map, pause and completed service");
        }
        MapOpen=Paused=Complete=false;
        Bus.AutomaticTest=true;Bus.TestThrottle=1;
        for(int frame=0;frame<45;frame++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
        Check(Bus.Kmh>.5f,"The Stonecutters moving-shortcut check must move the bus");
        var moving=Bus.Position;_UnhandledInput(shortcut);
        Check(!HarbourDrive && Bus.Position==moving,"Z must not teleport a moving bus");
        Bus.TestThrottle=0;Bus.AutomaticTest=false;
        BeginRoute(selected);_UnhandledInput(shortcut);
        Check(HarbourDrive && CabView && Bus.Position.DistanceTo(start)<3,"Physical Z must start Stonecutters while stopped");
        BeginRoute(selected);_pendingRoute=pending;

        int support=CheckSourceDriveLanes(StonecuttersDriveIndex);
        GD.Print($"ANTILA_STONECUTTERS_READY_OK: physical Z from route select and stopped driving, Lai Po Road cab label, four guards, {sections.Length} signed sections and {support} lane-support probes");
    }
}
