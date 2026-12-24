using Godot;
using System;
using System.Threading.Tasks;

public partial class Main
{
    private const int DiamondHillDriveIndex=15;
    private const string DiamondHillDriveName="Diamond Hill → Wong Tai Sin";
    public bool HasDiamondHillDrive=>HasHarbourDrive(DiamondHillDriveIndex);
    public Vector3 DiamondHillDriveStart=>_harbourRoutes[DiamondHillDriveIndex].Points[0];

    private void PressDiamondHillShortcut()=>_UnhandledInput(new InputEventKey {Keycode=Key.G,PhysicalKeycode=Key.G,Pressed=true});

    private async Task CheckDiamondHill()
    {
        void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        Check(HasDiamondHillDrive && _harbourRouteSources.Count==_harbourRoutes.Count,"Diamond Hill drive and source itinerary are required");
        var (name,points)=_harbourRoutes[DiamondHillDriveIndex];
        var ids=_harbourRouteSources[DiamondHillDriveIndex];
        Check(points.Count>2 && ids.Length>1,"Diamond Hill drive needs a multi-section itinerary");
        Check(points[^1].DistanceTo(_harbourRoutes[13].Points[0])<.02f,"Diamond Hill must end at the existing Wong Tai Sin endpoint");
        Check(_harbourRoadIndex.TryGetValue(ids[0].TrimStart('-'),out int lastRoad) &&
            HarbourRoads[lastRoad].Name=="LUNG POON STREET","Diamond Hill drive must reach the Lung Poon Street frontage");
        CheckDiamondHillTerrain();
        int support=CheckSourceDriveLanes(DiamondHillDriveIndex);
        GD.Print($"ANTILA_DIAMOND_HILL_READY_OK: {ids.Length} directed sections, {points.Count} itinerary points and {support} lane-support probes");

        int selected=RouteIndex;
        ShowScreen(AppScreen.FreeDrive);
        Check(Screen==AppScreen.FreeDrive && !Bus.IsPhysicsProcessing(),"Diamond Hill shortcut check must start on the free drive screen");
        PressDiamondHillShortcut();
        Check(!Menu && HarbourDrive && CabView && Bus.IsPhysicsProcessing() &&
            Bus.Position.DistanceTo(points[0])<3 && _frontBlind!.Text=="NOT IN SERVICE" && !Hud.MapShowsService && Notice.Contains(name,StringComparison.Ordinal),
            "G from the free drive screen must start the unscored Diamond Hill drive");
        _UnhandledInput(new InputEventKey {Keycode=Key.Tab,PhysicalKeycode=Key.Tab,Pressed=true});
        Check(Menu && !HarbourDrive && RouteIndex==selected && !Bus.IsPhysicsProcessing() && Hud.MapShowsService,
            "Tab from Diamond Hill must return to the selected service");
        _harbourRoutes.RemoveAt(DiamondHillDriveIndex);
        try
        {
            ShowScreen(AppScreen.FreeDrive);PressDiamondHillShortcut();
            Check(Menu && !HarbourDrive && !Bus.IsPhysicsProcessing(),"G must leave the free drive screen open when the Diamond Hill itinerary is unavailable");
        }
        finally{_harbourRoutes.Insert(DiamondHillDriveIndex,(name,points));}
        BeginRoute(selected);
        GD.Print("ANTILA_DIAMOND_HILL_MENU_OK: G starts from the free drive screen, Tab restores the selected service, missing itinerary leaves the menu open");

        var initial=Bus.Position;float heading=Bus.Rotation.Y;
        foreach(int state in new[]{0,1,2})
        {
            MapOpen=state==0;Paused=state==1;Complete=state==2;
            PressDiamondHillShortcut();
            Check(!HarbourDrive && Bus.Position==initial,"G must respect map, pause and completed-service guards");
        }
        MapOpen=Paused=Complete=false;
        Bus.AutomaticTest=true;Bus.TestThrottle=1;
        for(int i=0;i<45;i++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
        Check(Bus.Kmh>.5f,"Diamond Hill moving-shortcut check must move the bus");
        var moving=Bus.Position;PressDiamondHillShortcut();
        Check(!HarbourDrive && Bus.Position==moving,"G must leave a moving bus on its current route");
        Bus.TestThrottle=0;Bus.AutomaticTest=false;Bus.ResetAt(initial,heading);
        PressDiamondHillShortcut();
        Check(HarbourDrive && CabView && Bus.Position.DistanceTo(points[0])<3 &&
            _frontBlind!.Text=="NOT IN SERVICE" && !Hud.MapShowsService,"G must launch Diamond Hill when stopped");
        BeginRoute(selected);
        GD.Print("ANTILA_DIAMOND_HILL_GUARDS_OK: G blocked by map, pause, completion and motion");
    }

    private void CheckDiamondHillTerrain()
    {
        void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        var space=GetWorld3D().DirectSpaceState;
        // These hills were outside the previous inland cut. The final two samples straddle its old north seam.
        foreach(var point in new[]{new Vector2(4300,-6600),new Vector2(5000,-5950),new Vector2(5100,-5150),
            new Vector2(3450,-6390),new Vector2(3450,-6410)})
            CheckDistrictGroundContinues(point);
        using(var seam=PhysicsRayQueryParameters3D.Create(new(3450,.5f,-6390),new(3450,.5f,-6410),1))
            Check(space.IntersectRay(seam).Count==0,"The former Wong Tai Sin north cut must be free of internal walls");

        // The former northern district edge crossed here.
        var inside=new Vector2(4953.160f,-7092.100f);
        var outside=new Vector2(4952.745f,-7098.086f);
        Check(!BoundaryWallAt((inside+outside)/2),"Diamond Hill's former northern district edge must not keep a wall");
        CheckDistrictGroundContinues(inside);CheckDistrictGroundContinues(outside);
        GD.Print("ANTILA_DIAMOND_HILL_TERRAIN_OK: five district ground probes, former north seam, and continuing ground without the northern wall");
    }

    private async void CaptureDiamondHill()
    {
        try
        {
            if(DisplayServer.GetName()=="headless" || !HasDiamondHillDrive)
                throw new InvalidOperationException("Diamond Hill review requires the native renderer and the Diamond Hill itinerary");
            SelfTest=true;SetProcess(false);SetPhysicsProcess(false);
            string folder=ProjectSettings.GlobalizePath("res://evidence/diamond-hill-2026-11-25");
            DirAccess.MakeDirRecursiveAbsolute(folder);
            async Task Save(string name)
            {
                Hud.QueueRedraw();
                for(int frame=0;frame<4;frame++)
                {
                    await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                    RenderingServer.ForceDraw(false);
                }
                using var image=GetViewport().GetTexture().GetImage();
                if(image.IsEmpty() || image.SavePng($"{folder}/{name}.png")!=Error.Ok)
                    throw new Exception($"Diamond Hill capture failed: {name}");
            }

            ShowScreen(AppScreen.FreeDrive);await Save("diamond-hill-menu");
            PressDiamondHillShortcut();
            if(Menu || !HarbourDrive)throw new Exception("Diamond Hill review must launch through the G key");
            var points=_harbourRoutes[DiamondHillDriveIndex].Points;
            int approach=Math.Max(0,points.Count-25);
            var at=points[approach];var forward=(points[approach+1]-at).Normalized();
            var (width,elevated)=RouteLaneData(DiamondHillDriveIndex)[at];
            Bus.ResetAt(at-forward.Cross(Vector3.Up)*BusLaneCenterOffset(width,elevated),Mathf.Atan2(-forward.X,-forward.Z));
            Bus.SetPaused(true);SetCab(true);UpdateCamera(1,true);
            await Save("diamond-hill-driving-cab");
            MapOpen=true;await Save("diamond-hill-map");MapOpen=false;

            SetCab(false);Hud.Visible=false;Bus.Model.Visible=false;Camera.Far=3400;
            // Frame the Lung Poon Street arrival with Nan Lian, Chi Lin and Hammer Hill to the east.
            var overview=DiamondHillDriveStart+new Vector3(415,12,125);
            PrepareWorldAt(overview);
            Camera.Position=overview+new Vector3(180,750,620);Camera.LookAt(overview);
            await Save("diamond-hill-overview");
            GD.Print("ANTILA_DIAMOND_HILL_REVIEW_OK: free drive screen, G launch, cab, map and overview captured");
            QuitGame();
        }
        catch(Exception error){GD.PushError("ANTILA_DIAMOND_HILL_REVIEW_FAILED: "+error);QuitGame(1);}
    }
}
