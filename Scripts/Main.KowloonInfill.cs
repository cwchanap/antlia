using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

public partial class Main
{
    internal const int WestKowloonInfillIndex=22,TszWanShanInfillIndex=23,EastKowloonInfillIndex=24,ChoiWanInfillIndex=25;
    private static readonly (int Index,Key Key,string Caption,string SourceTitle,string Start,string Finish,string? CabTitle)[] KowloonInfillShortcuts={
        (WestKowloonInfillIndex,Key.Key8,"8","West Kowloon Station approach","Jordan Road","Canton Road",null),
        (TszWanShanInfillIndex,Key.Key9,"9","Wong Tai Sin → Tsz Wan Shan North","Tsz Wan Shan Road","Wong Tai Sin Road",null),
        (EastKowloonInfillIndex,Key.Key0,"0","Kai Tak → Kowloon Bay","Lai Yip Street","Shing Kai Road",null),
        (ChoiWanInfillIndex,Key.Minus,"-","Choi Hung → Choi Wan via New Clear Water Bay Road","Prince Edward Road East","Choi Hung Interchange","Choi Wan → Choi Hung")};
    private int _kowloonInfillRouteCount;
    internal bool HasKowloonInfill=>_kowloonInfillRouteCount>0;
    internal bool HasKowloonInfillDrive(int route)=>route>=WestKowloonInfillIndex && route<WestKowloonInfillIndex+_kowloonInfillRouteCount;
    internal Vector3 KowloonInfillDriveStart(int route)=>_harbourRoutes[route].Points[0];
    private bool _showMapOverview;
    internal bool MapOverview=>MapOpen && _showMapOverview;

    private FreeDriveGuide? BuildKowloonInfillGuide(int index)
    {
        if(!HasKowloonInfillDrive(index))return null;
        var shortcut=KowloonInfillShortcuts[index-WestKowloonInfillIndex];
        var (name,points)=_harbourRoutes[index];
        return new(shortcut.Caption,name,points.ToArray(),Array.Empty<Vector3>(),shortcut.Start,shortcut.Finish,
            IsInfill:true,CabTitle:shortcut.CabTitle);
    }

    private void LoadKowloonInfill(JsonElement metadata)
    {
        if(!metadata.TryGetProperty("kowloon_infill",out var marker))return;
        if(!HasKwunTongTownCentreDrive || marker.ValueKind!=JsonValueKind.Object ||
            !marker.TryGetProperty("routes",out var routes) || routes.ValueKind!=JsonValueKind.Array ||
            routes.GetArrayLength()!=KowloonInfillShortcuts.Length ||
            _harbourRoutes.Count!=WestKowloonInfillIndex+routes.GetArrayLength() || _harbourRouteSources.Count!=_harbourRoutes.Count)
            throw new Exception("Kowloon infill must append its declared routes to the Kwun Tong Town Centre map");

        int index=WestKowloonInfillIndex;
        foreach(var route in routes.EnumerateArray())
        {
            var (name,points)=_harbourRoutes[index];
            if(route.ValueKind!=JsonValueKind.Object || !route.TryGetProperty("name",out var declaredName) ||
                declaredName.ValueKind!=JsonValueKind.String || declaredName.GetString()!=name ||
                name!=KowloonInfillShortcuts[index-WestKowloonInfillIndex].SourceTitle || _harbourRoutes.Count(r=>r.Name==name)!=1 ||
                !route.TryGetProperty("source_ids",out var ids) || ids.ValueKind!=JsonValueKind.Array ||
                ids.GetArrayLength()==0 || ids.EnumerateArray().Any(id=>id.ValueKind!=JsonValueKind.String) ||
                !ids.EnumerateArray().Select(id=>id.GetString()).SequenceEqual(_harbourRouteSources[index]) ||
                _harbourRouteSources[index].Any(id=>string.IsNullOrWhiteSpace(id) || !_harbourRoadIndex.ContainsKey(id.StartsWith('-')?id[1..]:id)) ||
                points.Count<2 || points.Any(p=>!p.IsFinite()) || (points[1]-points[0]).Slide(Vector3.Up).LengthSquared()<.0001f)
                throw new Exception($"Kowloon infill route slot {index} does not match its declared signed itinerary");
            var signed=SourcePath(_harbourRouteSources[index]);
            if(signed.Count!=points.Count || signed.Where((point,i)=>point.DistanceTo(points[i])>=.02f).Any())
                throw new Exception($"Kowloon infill route slot {index} does not follow its signed source points");
            index++;
        }
        _kowloonInfillRouteCount=index-WestKowloonInfillIndex;
    }

    private async Task CheckKowloonInfill(int? only=null)
    {
        if(!HasKowloonInfill || (only.HasValue && !HasKowloonInfillDrive(only.Value)))
            throw new Exception("Kowloon infill needs the selected reviewed drive in the current map");
        Hud.CheckExpandedMapFooter();
        foreach(var (index,key,caption,_,_,_,_) in KowloonInfillShortcuts.Where(shortcut=>HasKowloonInfillDrive(shortcut.Index) &&
            (!only.HasValue || shortcut.Index==only.Value)))
        {
            int support=CheckSourceDriveLanes(index);
            int clearance=await CheckKowloonInfillClearance(index);
            await CheckKowloonInfillShortcut(index,key);
            GD.Print($"ANTILA_KOWLOON_INFILL_READY_OK: {caption} {_harbourRoutes[index].Name}; {_harbourRouteSources[index].Length} signed sections; {support} lane probes; {clearance} full bus clearance probes");
        }
    }

    private async Task CheckKowloonInfillShortcut(int index,Key key)
    {
        var (name,points)=_harbourRoutes[index];
        void Check(bool ok,string message){if(!ok)throw new Exception($"{name}: {message}");}
        bool Started()=>!Menu && HarbourDrive && CabView && !Hud.MapShowsService &&
            Bus.Position.DistanceTo(points[0])<3 && _frontBlind!.Text=="NOT IN SERVICE";
        using var shortcut=new InputEventKey {Keycode=Key.Key1,PhysicalKeycode=key,Pressed=true};
        using var tab=new InputEventKey {Keycode=Key.Tab,PhysicalKeycode=Key.Tab,Pressed=true};
        using var map=new InputEventKey {Keycode=Key.M,PhysicalKeycode=Key.M,Pressed=true};
        using var overview=new InputEventKey {Keycode=Key.M,PhysicalKeycode=Key.M,ShiftPressed=true,Pressed=true};
        int selected=RouteIndex;

        ShowScreen(AppScreen.FreeDrive);
        int? serviceLimit=Hud.SpeedLimitBadge;
        _UnhandledInput(shortcut);
        Check(Started(),$"physical {key} must start the declared free drive from the free drive screen");
        var guide=ActiveFreeDriveGuide;
        Check(guide!=null && guide.Title==name && guide.Outward.SequenceEqual(points),"the guide must use the launched signed route");
        _UnhandledInput(map);
        Check(MapOpen && !MapOverview && !Bus.IsPhysicsProcessing(),"M must open the local guide and pause driving");
        Hud.CheckFreeDriveGuideMap(guide!);
        var atMap=Bus.Position;
        _UnhandledInput(overview);
        Check(MapOverview && !Bus.IsPhysicsProcessing() && Bus.Position==atMap,"Shift+M must show the full map without resuming the bus");
        _UnhandledInput(overview);
        Check(MapOpen && !MapOverview && !Bus.IsPhysicsProcessing(),"Shift+M must restore the local guide");
        _UnhandledInput(map);
        Check(!MapOpen && Bus.IsPhysicsProcessing() && ReferenceEquals(guide,ActiveFreeDriveGuide),"M must resume the same free drive");
        _UnhandledInput(overview);
        Check(MapOverview && !Bus.IsPhysicsProcessing(),"Shift+M must open the world map while driving");
        _UnhandledInput(map);
        _UnhandledInput(tab);
        Check(Menu && RouteIndex==selected && Hud.MapShowsService && ActiveFreeDriveGuide==null && !MapOverview && Hud.SpeedLimitBadge==serviceLimit,
            "Tab must restore the selected scheduled service and discard the guide");

        BeginRoute(selected);
        var stopped=Bus.Position;
        foreach(int state in new[]{0,1,2})
        {
            MapOpen=state==0;Paused=state==1;Complete=state==2;
            _UnhandledInput(shortcut);
            Check(!HarbourDrive && Bus.Position==stopped,"shortcut must respect map, pause and completed-service guards");
        }
        MapOpen=Paused=Complete=false;
        Bus.AutomaticTest=true;Bus.TestThrottle=1;
        for(int frame=0;frame<45;frame++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
        var moving=Bus.Position;_UnhandledInput(shortcut);
        Check(Bus.Kmh>.5f && !HarbourDrive && Bus.Position==moving,"shortcut must not teleport a moving bus");
        Bus.TestThrottle=0;Bus.AutomaticTest=false;
        BeginRoute(selected);_UnhandledInput(shortcut);
        Check(Started() && Passengers==0,$"physical {key} must start the declared free drive while stopped");
        BeginRoute(selected);
    }

    private Task<int> CheckKowloonInfillClearance(int index)
        =>CheckHarbourBusClearance(_harbourRoutes[index],RouteLaneData(index),fitAreaProfile:KowloonAreaReprofiledRoute(index));

    private async Task<int> CheckHarbourBusClearance((string Name,List<Vector3> Points) route,
        Dictionary<Vector3,(float Width,bool Elevated)> lanes,float laneSide=-1,bool fitAreaProfile=false)
    {
        var (name,points)=route;
        using var envelope=new BoxShape3D {Size=new(2.48f,4.2f,10.55f)};
        using var query=new PhysicsShapeQueryParameters3D {Shape=envelope,CollisionMask=1};
        var original=Bus.Position;
        bool previous=_buildingStreamingCheck;_buildingStreamingCheck=true;
        int sampled=0,deckFits=0;
        float largestFit=0;
        try
        {
            for(int i=0;i<points.Count-1;i+=Math.Max(2,(points.Count-1)/32))
            {
                var from=points[i];var to=points[i+1];var forward=(to-from).Normalized();
                if(forward.LengthSquared()<.001f)continue;
                var (width,elevated)=lanes[from];
                var lane=(from+to)/2+forward.Cross(Vector3.Up).Normalized()*(laneSide*BusLaneCenterOffset(width,elevated));
                if(PrepareBuildingProbe(lane))await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
                var basis=Basis.LookingAt(forward,Vector3.Up);
                var center=lane+basis.Y*2.12f+Vector3.Up*.04f;
                var space=GetWorld3D().DirectSpaceState;
                if(fitAreaProfile)
                {
                    float rise=MeasureAreaProfileBodyFit(space,center,basis,envelope.Size);
                    if(rise>.12f)throw new Exception($"{name} requires {rise:0.000} m of body lift above its floor at {lane}");
                    if(rise>0){center+=Vector3.Up*rise;deckFits++;largestFit=Mathf.Max(largestFit,rise);}
                }
                query.Transform=new(basis,center);
                var hits=space.IntersectShape(query,1);
                if(hits.Count>0)
                    throw new Exception($"{name} lacks clearance for the full bus at {lane}: {(hits[0]["collider"].AsGodotObject() as Node)?.GetPath()}");
                sampled++;
            }
        }
        finally{PrepareWorldAt(original);_buildingStreamingCheck=previous;}
        if(sampled==0)throw new Exception($"{name} provided no bus-clearance samples");
        if(fitAreaProfile)GD.Print($"ANTILA_KOWLOON_AREA_PROFILE_BODY_FIT: {name}; {deckFits} full-length poses aligned with the modeled floor; maximum lift {largestFit:0.000} m");
        return sampled;
    }

    private float MeasureAreaProfileBodyFit(PhysicsDirectSpaceState3D space,Vector3 center,Basis basis,Vector3 size,bool districtRoads=true)
    {
        // The front and rear of a long bus can sit above the tangent at the middle of a concave ramp.
        var underside=center-basis.Y*(size.Y/2);
        float rise=0;
        for(int step=0;step<=10;step++)
            foreach(float side in new[]{-.5f,0,.5f})
            {
                var at=underside+basis.Z*(size.Z*(step/10f-.5f))+basis.X*(size.X*side);
                using var ray=PhysicsRayQueryParameters3D.Create(at+Vector3.Up*.2f,at+Vector3.Down*.2f,1);
                var passed=new Godot.Collections.Array<Rid>();
                while(true)
                {
                    ray.Exclude=passed;
                    using var hit=space.IntersectRay(ray);
                    if(hit.Count==0)break;
                    string? floor=(hit["collider"].AsGodotObject() as Node)?.GetParent()?.Name.ToString();
                    // An older floor can lie under a district one that does not count.
                    if(!districtRoads && floor?.StartsWith("DistrictRoad_",StringComparison.Ordinal)==true)
                    { passed.Add(hit["rid"].AsRid());continue; }
                    if(IsKowloonAreaRoadFloor(floor) || IsShaTinRoadFloor(floor))
                        rise=Mathf.Max(rise,hit["position"].AsVector3().Y-at.Y+.01f);
                    break;
                }
            }
        return rise;
    }

    private async Task RunKowloonInfillCheck(string[] args)
    {
        const string option="--infill-drive=";
        var requested=args.FirstOrDefault(arg=>arg.StartsWith(option,StringComparison.Ordinal));
        int? selected=null;
        if(requested!=null)
        {
            string caption=requested[option.Length..];
            if(!KowloonInfillShortcuts.Any(s=>s.Caption==caption))throw new Exception("Choose --infill-drive=8, 9, 0 or -");
            selected=KowloonInfillShortcuts.Single(s=>s.Caption==caption).Index;
        }
        await CheckKowloonInfill(selected);
        foreach(var shortcut in KowloonInfillShortcuts.Where(s=>HasKowloonInfillDrive(s.Index) && (!selected.HasValue || s.Index==selected.Value)))
            await CheckHarbourDrives(shortcut.Index);
    }
}
