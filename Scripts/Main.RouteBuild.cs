using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

// Turns one route's data into a drivable line, then into stops in the world.
public partial class Main
{
    private const float NathanLane=-7.3f;

    // Joins the signed road sections as Tools/import_bus_routes.py measured them (plan metres), and tells where the
    // separately modelled Nathan Road corridor lies on that line.
    private (List<(Vector3 Point,string Street,float At)> Line,float NathanStart,float NathanEnd,List<(float At,float Limit)> KerbTurns,float PoHongFork) JoinSections(ServiceRoute route,JsonElement data)
    {
        var line=new List<(Vector3 Point,string Street,float At)>();
        float at=0,nathanStart=float.MaxValue,nathanEnd=float.MinValue;
        var kerbTurns=new List<(float At,float Limit)>();
        float from=data.GetProperty("from").GetSingle();
        float poHongFork=float.NegativeInfinity;
        static Vector2 Flat(Vector3 p)=>new(p.X,p.Z);
        string last="";
        foreach(var section in data.GetProperty("sections").EnumerateArray())
        {
            string id=section.GetString()!,street="NATHAN ROAD";
            IEnumerable<Vector3> points=Map.Points;
            if(id!="NATHAN")
            {
                if(!WithTraffic(id))throw new InvalidOperationException($"{route.Number} runs against the traffic at {id}");
                var road=HarbourRoads[_harbourRoadIndex[id.TrimStart('-')]];
                points=id.StartsWith('-')?road.Points.AsEnumerable().Reverse():road.Points;
                street=StreetName(road.Name);
                if((last,id)==("TD_266571","TD_101979"))poHongFork=at-from;
                // The inside kerbs at Sai Yee Street and Fung Tak Road leave no
                // room to round off the turn beyond half the road width.
                if((last,id) is ("-TD_107952","-TD_107951") or ("TD_102949","-TD_102937"))
                    kerbTurns.Add((at-from,road.Width/2));
            }
            bool first=true;
            foreach(var p in points)
            {
                float step=line.Count==0?0:Flat(p).DistanceTo(Flat(line[^1].Point));
                // Sections must meet; only the corridor's join to the harbour roads has a short gap.
                if(first && line.Count>0 && step>(last=="NATHAN"?16:1.5f))throw new InvalidOperationException($"{route.Number} is open by {step:0.0} m at {id}");
                if(line.Count>0 && step<.01f){first=false;continue;}
                line.Add((p,street,at+=step));
                if(id=="NATHAN"){nathanStart=Mathf.Min(nathanStart,at);nathanEnd=at;}
                first=false;
            }
            last=id;
        }
        return (line,nathanStart,nathanEnd,kerbTurns,poHongFork);
    }

    // The signed road sections of a route, without the Nathan Road corridor.
    private static string[] RouteSections(ServiceRoute route)
    {
        using var doc=JsonDocument.Parse(FileAccess.GetFileAsString("res://Data/"+route.File));
        return doc.RootElement.GetProperty("sections").EnumerateArray().Select(section=>section.GetString()!).Where(id=>id!="NATHAN").ToArray();
    }

    // Where the Transport Department puts the stops of every route, on the line of the road.
    private IEnumerable<Vector3> StopPoints()
    {
        foreach(var route in Routes)
        {
            using var doc=JsonDocument.Parse(FileAccess.GetFileAsString("res://Data/"+route.File));
            var line=JoinSections(route,doc.RootElement).Line;
            float from=doc.RootElement.GetProperty("from").GetSingle();
            foreach(var stop in doc.RootElement.GetProperty("stops").EnumerateArray())
            {
                float at=from+stop.GetProperty("at").GetSingle();
                int i=line.FindIndex(p=>p.At>=at);
                yield return line[i-1].Point.Lerp(line[i].Point,(at-line[i-1].At)/(line[i].At-line[i-1].At));
            }
        }
    }

    // Fits the bus lane to the joined road sections.
    internal void LoadLine(ServiceRoute route)
    {
        if(route.Path.Points.Count>0)return;
        using var doc=JsonDocument.Parse(FileAccess.GetFileAsString("res://Data/"+route.File));
        var data=doc.RootElement;
        var (line,nathanStart,nathanEnd,kerbTurns,poHongFork)=JoinSections(route,data);
        float from=data.GetProperty("from").GetSingle(),to=from+data.GetProperty("length").GetSingle();
        void Add(Vector3 p,string street,float d)=>route.Path.Add(p,0,street,d-from);
        for(int i=1;i<line.Count;i++)
        {
            var (a,b)=(line[i-1],line[i]);
            if(b.At<=from || a.At>=to)continue;
            Vector3 Cut(float d)=>a.Point.Lerp(b.Point,(d-a.At)/(b.At-a.At));
            if(a.At<=from)Add(Cut(from),b.Street,from);
            if(b.At<to)Add(b.Point,b.Street,b.At);else Add(Cut(to),b.Street,to);
        }
        route.Path.Smooth(kerbTurns);
        // The services run on the retained streets: a new district's road beside one is no part of its kerb side.
        var shared=_kerbGrid;_kerbGrid=BuildKerbGrid(CellsAlong(route.Path),retainedOnly:true);
        FitKerbLanes(route.Path,poHongFork);
        _kerbGrid=shared;
        // Nathan Road keeps its modelled lane, easing into the fitted kerb lane beyond the corridor.
        for(int i=0;i<route.Path.Points.Count;i++)
        {
            float outside=Mathf.Max(0,Mathf.Max(nathanStart-from-route.Path.Along[i],route.Path.Along[i]-(nathanEnd-from)));
            route.Path.Lanes[i]=Mathf.Lerp(NathanLane,route.Path.Lanes[i],Mathf.SmoothStep(0,60,outside));
        }
        route.Path.FindTurns();
        var stops=data.GetProperty("stops").EnumerateArray().ToArray();
        if(stops.Length!=route.StopCount)throw new InvalidOperationException($"{route.Number} has {stops.Length} stops but the catalog names {route.StopCount}");
        for(int i=0;i<stops.Length;i++)
        {
            float d=stops[i].GetProperty("at").GetSingle();
            // Bays sit 0.4 m nearer the kerb than the running lane.
            route.Stops.Add((route.StopNames[i],route.StopNamesChinese[i],d,route.Path.BaseLane(d)-ServiceRoute.BayOffset,stops[i].GetProperty("passengers").GetInt32()));
        }
        route.Start=Mathf.Max(8,route.Stops[0].Distance-33);
    }

    // A segment overlaps at least nine cells. Store its geometry once, keeping the surveyed order in every cell.
    // EdgeA and EdgeB tell how far the edges lie from the line at both ends, as in DistrictEdges. An outer lane is missing
    // on a narrow one.
    private sealed class KerbGrid
    {
        internal readonly List<(Vector2 A,Vector2 B,float Ya,float Yb,Vector2 EdgeA,Vector2 EdgeB,float Width,bool Tube,bool Raised,bool Narrow)> Segments=new();
        internal readonly Dictionary<(int,int),List<int>> Cells=new();
    }
    private KerbGrid? _kerbGrid;

    private static (int,int) KerbCell(float x,float z)=>(Mathf.FloorToInt(x/32),Mathf.FloorToInt(z/32));

    // The 32 m cells within two of a line: enough for its kerbs, stops and pavements.
    private static HashSet<(int,int)> CellsAlong(RoutePath path)
    {
        var cells=new HashSet<(int,int)>();
        for(float d=0;d<path.Length+16;d+=16)
        {
            var p=path.At(d);var (x,z)=KerbCell(p.X,p.Z);
            for(int i=-2;i<=2;i++)
                for(int j=-2;j<=2;j++)cells.Add((x+i,z+j));
        }
        return cells;
    }

    private KerbGrid BuildKerbGrid(HashSet<(int,int)>? only=null,bool retainedOnly=false)
    {
        var grid=new KerbGrid();
        for(int road=0,roads=retainedOnly && _kowloonDistrictRoadStart>=0?_kowloonDistrictRoadStart:HarbourRoads.Count;road<roads;road++)
        {
            var r=HarbourRoads[road];
            var tapers=r.Tunnel?null:DistrictTapers().GetValueOrDefault(road)?.At;
            for(int j=1;j<r.Points.Count;j++)
            {
                var a=r.Points[j-1];var b=r.Points[j];
                int index=-1;
                for(int x=Mathf.FloorToInt(Mathf.Min(a.X,b.X)/32)-1;x<=Mathf.FloorToInt(Mathf.Max(a.X,b.X)/32)+1;x++)
                    for(int z=Mathf.FloorToInt(Mathf.Min(a.Z,b.Z)/32)-1;z<=Mathf.FloorToInt(Mathf.Max(a.Z,b.Z)/32)+1;z++)
                    {
                        if(only!=null && !only.Contains((x,z)))continue;
                        if(index<0)
                        {
                            // Tube ledges stand 3.95 m out; the carriageway between them is the drivable width.
                            index=grid.Segments.Count;
                            var edge=Vector2.One*(r.Tunnel?3.95f:r.Width/2);
                            Vector2 edgeA=tapers?[j-1]??edge,edgeB=tapers?[j]??edge;
                            bool narrow=Mathf.Min(Mathf.Min(edgeA.X,edgeA.Y),Mathf.Min(edgeB.X,edgeB.Y))<edge.X-PlainStep;
                            grid.Segments.Add((new(a.X,a.Z),new(b.X,b.Z),a.Y,b.Y,edgeA,edgeB,edge.X*2,r.Tunnel,r.Elevated,narrow));
                        }
                        if(!grid.Cells.TryGetValue((x,z),out var cell))grid.Cells[(x,z)]=cell=new();
                        cell.Add(index);
                    }
            }
        }
        return grid;
    }

    // How far a point lies from the line of a segment, how far the edge on that side, and where along the segment.
    private static (float Gap,float Edge,float Along) BesideKerb((Vector2 A,Vector2 B,float Ya,float Yb,Vector2 EdgeA,Vector2 EdgeB,float Width,bool Tube,bool Raised,bool Narrow) s,Vector2 p)
    {
        var closest=Geometry2D.GetClosestPointToSegment(p,s.A,s.B);
        float t=s.A.DistanceTo(s.B)<.01f?0:s.A.DistanceTo(closest)/s.A.DistanceTo(s.B);
        var edges=s.EdgeA.Lerp(s.EdgeB,t);
        return (p.DistanceTo(closest),(s.B-s.A).Cross(p-s.A)<0?edges.X:edges.Y,t);
    }

    // Same-level carriageway covering a point: its kind, or null where the ground is paving or a drop.
    private (bool Tube,bool Raised,bool Narrow,float Width)? Carriageway(Vector3 p)
    {
        _kerbGrid??=BuildKerbGrid();
        var flat=new Vector2(p.X,p.Z);(bool Tube,bool Raised,bool Narrow,float Width)? hit=null;float nearest=float.MaxValue;
        if(_kerbGrid.Cells.TryGetValue(KerbCell(p.X,p.Z),out var near))
            foreach(int index in near)
            {
                var s=_kerbGrid.Segments[index];
                var (gap,edge,t)=BesideKerb(s,flat);
                if(gap<edge && gap<nearest && Mathf.Abs(Mathf.Lerp(s.Ya,s.Yb,t)-p.Y)<1.5f){nearest=gap;hit=(s.Tube,s.Raised,s.Narrow,s.Width);}
            }
        if(hit==null && Mathf.Abs(p.Y)<1.5f && Map.Bounds.Grow(30).HasPoint(flat) && !Map.ClearOfRoads(p,0))hit=(false,false,false,12);
        return hit;
    }

    // Even a narrow gap between parallel roads can be an unpaved median.
    // Measure to the first edge of the carriageway under the guide.
    private void FitKerbLanes(RoutePath path,float poHongFork)
    {
        var samples=new List<(float Lane,float Floor,bool Hard)>();
        for(float d=0;d<=path.Length+2.5f;d+=2.5f)
        {
            var centre=Carriageway(path.At(d));
            bool hard=centre is {Tube:true} or {Raised:true} or {Narrow:true};
            float edge=float.NaN;
            for(float lateral=-.5f;lateral>-30;lateral-=.5f)
                if(Carriageway(path.At(d,lateral))==null){edge=lateral;break;}
            float lane=edge+(centre is {Tube:true}?2.15f:2.4f);
            float floor=centre==null || float.IsNaN(edge)?float.NegativeInfinity:hard && centre is not {Narrow:true}?edge+1.55f:lane;
            samples.Add((lane,floor,hard));
        }
        int n=samples.Count;float[] target=new float[n],lanes=new float[n];
        for(int i=0;i<n;i++)
        {
            // The median rejects junction mouths. Respect nearby kerbs for half a bus
            // length either side, and deck edges and tube portals for a full length.
            var window=samples.Skip(Math.Max(0,i-10)).Take(21).Select(s=>s.Lane).Where(l=>!float.IsNaN(l)).OrderBy(l=>l).ToList();
            target[i]=window.Count==0?-3.6f:window[window.Count/2];
            for(int j=Math.Max(0,i-5);j<Math.Min(n,i+6);j++)
                if(samples[j].Hard || Math.Abs(i-j)<=2)target[i]=Mathf.Max(target[i],samples[j].Floor);
            // Inside a left turn the lane radius is the line's radius less the offset; keep 11 m for the bus to steer round.
            float d=i*2.5f,left=Mathf.AngleDifference(path.Heading(d-6),path.Heading(d+6));
            if(left>.05f)target[i]=Mathf.Max(target[i],Mathf.Min(-1,11-12/left));
            // At Po Hong Road the slip road shares the asphalt. Keep the usual
            // offset on the 6.8 m through road across the kerb sampling window.
            if(Mathf.Abs(d-poHongFork)<25)target[i]=Mathf.Max(target[i],-1.1f);
        }
        // Lane changes are capped at 0.12 m per metre, always resolved toward the line: the bus never runs further out than the kerb allows.
        for(int i=0;i<n;i++)
        {
            lanes[i]=float.NegativeInfinity;
            for(int j=Math.Max(0,i-60);j<Math.Min(n,i+61);j++)lanes[i]=Mathf.Max(lanes[i],target[j]-.12f*2.5f*Math.Abs(i-j));
        }
        for(int i=0;i<path.Points.Count;i++)
        {
            float at=path.Along[i]/2.5f;int k=Math.Min((int)at,lanes.Length-2);
            path.Lanes[i]=Mathf.Lerp(lanes[k],lanes[k+1],Mathf.Clamp(at-k,0,1));
        }
    }

    // Obstacles standing before any stop was built, so a route's stops do not depend on which routes came first.
    private (Vector3 Center,float Radius)[]? _stopSiteObstacles;

    // Bays of the services that run on Nathan Road. Its lane paint is laid once, so it breaks at these
    // whichever service is selected.
    private readonly List<(string Name,Vector3 P,Vector3 F)> _nathanBays=new();
    // The evidence views aim at the default service's second bay: KMB 1, Kimberley Road, beside Kowloon Park.
    private float ParkBay=>Map.Project(Route.Path.At(Route.Stops[1].Distance)).Distance;

    // The world build step: those bays, the selected route's stops and the marker over the next bay.
    private void BuildStops()
    {
        foreach(var route in Routes.Where(r=>FileAccess.GetFileAsString("res://Data/"+r.File).Contains("\"NATHAN\"")))
        {
            FitStops(route);
            _nathanBays.AddRange(route.Stops.Select(s=>(s.Name,route.Path.At(s.Distance,s.Lane),route.Path.Forward(s.Distance))));
        }
        BuildStops(Route);ShowStops(queues:true);
        _stopMarker=new Node3D();AddChild(_stopMarker);
        var targetMat=new StandardMaterial3D {AlbedoColor=new Color(.39f,.85f,.7f,.32f),Transparency=BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode=BaseMaterial3D.ShadingModeEnum.Unshaded,CullMode=BaseMaterial3D.CullModeEnum.Disabled};
        _stopMarker.AddChild(new MeshInstance3D {Mesh=new CylinderMesh {TopRadius=2,BottomRadius=2,Height=.03f,RadialSegments=48},MaterialOverride=targetMat});
        GD.Print($"ANTILA_ROUTES: {Routes.Count} routes; built {Route.Number}, {Route.Stops.Count} stops, {Route.Path.Length/1000:0.00} km");
    }

    // Moves each stop to where its bay and street furniture have room.
    private void FitStops(ServiceRoute route)
    {
        if(route.Sites.Count>0)return;
        LoadLine(route);
        var shared=_kerbGrid;_kerbGrid=BuildKerbGrid(CellsAlong(route.Path));
        _stopSiteObstacles??=_footpathObstacles.ToArray();
        var path=route.Path;
        for(int i=0;i<route.Stops.Count;i++)
        {
            var stop=route.Stops[i];
            var (d,pole,clear)=FitStop(path,stop.Distance,i==0?41:route.Stops[i-1].Distance+40,
                i==route.Stops.Count-1?path.Length-19:route.Stops[i+1].Distance-40);
            route.Stops[i]=(stop.Name,stop.Chinese,d,path.BaseLane(d)-ServiceRoute.BayOffset,stop.Passengers);
            route.Sites.Add((pole,clear));
        }
        route.Start=Mathf.Max(8,route.Stops[0].Distance-33);
        _kerbGrid=shared;
    }

    // Bay paint, shelters or poles and waiting queues, under one node so only the selected service is out.
    private void BuildStops(ServiceRoute route)
    {
        if(route.Furniture!=null)return;
        FitStops(route);
        var furniture=new Node3D {Name="Service_"+route.Number};AddChild(furniture);route.Furniture=furniture;
        var shared=_kerbGrid;_kerbGrid=BuildKerbGrid(CellsAlong(route.Path));
        using var paint=new SurfaceTool();paint.Begin(Mesh.PrimitiveType.Triangles);
        var path=route.Path;
        void Bay(float d,float lane,float width,float length)
        {
            var p=path.At(d,lane);var forward=path.Forward(d);
            var r=forward.Cross(Vector3.Up)*width/2;var f=forward*length/2;
            if(PaintCrossesKowloonAreaOpening(p,r,f))return;
            p.Y+=.072f;
            Triangle(paint,p-r-f,p-r+f,p+r-f);Triangle(paint,p+r-f,p-r+f,p+r+f);
        }
        for(int i=0;i<route.Stops.Count;i++)
        {
            var stop=route.Stops[i];
            var (pole,clear)=route.Sites[i];
            float d=stop.Distance,lane=stop.Lane;
            if(pole)
            {
                // Narrow pavements take a flag pole beside the bay door instead of a shelter.
                var flag=new Node3D {Name="StopPole",Position=path.At(d+4,lane-(clear?2.6f:2.5f)),Rotation=new(0,path.Heading(d)+Mathf.Pi/2,0)};furniture.AddChild(flag);
                Box(flag,new(0,1.45f,0),new(.09f,2.9f,.09f),"7b817a",true);
                Box(flag,new(0,2.62f,.07f),new(.72f,.62f,.05f),"efe6c8");
                Label(flag,"BUS STOP\n巴士站",new(0,2.74f,.1f),.006f,40).Modulate=new("203631");
                var name=Label(flag,stop.Name.ToUpper()+"\n"+stop.Chinese,new(0,2.45f,.1f),.0026f,30);
                name.Modulate=new("203631");name.Width=270;name.AutowrapMode=TextServer.AutowrapMode.WordSmart;
            }
            else
            {
                var shelter=Asset("shelter",path.At(d,lane-4.9f),path.Heading(d)+Mathf.Pi/2,parent:furniture);
                Fit(shelter,"Shelter");
                Label(shelter,route.Number+"   路線  /  ROUTE",new(-2.226f,2.023f,-.55f),.0027f,33);
                var poster=new MeshInstance3D {Mesh=new QuadMesh {Size=new(1.19f,1.83f)},Position=new(2,1.4f,-.622f),
                    MaterialOverride=new StandardMaterial3D {AlbedoTexture=GD.Load<Texture2D>("res://Assets/Textures/kowloon-poster.png"),Roughness=.9f}};
                shelter.AddChild(poster);
                string title=stop.Name.ToUpper()+"  /  "+stop.Chinese;
                Label(shelter,title,new(0,2.48f,1.32f),.009f*Mathf.Min(1,28f/title.Length),30); // long names shrink to the fascia
            }
            foreach(var (name,along,offset,heading) in new[]{("bench",12f,-5.2f,path.Heading(d)+Mathf.Pi/2),("bin",-7f,-5.4f,0f),("planter",15f,-5.2f,path.Heading(d))})
                if(StopSiteClear(path.At(d+along,lane+offset),1))Asset(name,path.At(d+along,lane+offset),heading,parent:furniture);
            for(float s=d-7;s<d+8;s+=3)Bay(s,lane+2.2f,.15f,1.5f);
            Bay(d-8,lane,4.4f,.15f);Bay(d+8,lane,4.4f,.15f);
            var lettering=Label(furniture,"BUS\nSTOP",path.At(d,lane)+Vector3.Up*.078f,.022f,64);
            lettering.Rotation=new(-Mathf.Pi/2,path.Heading(d),0);
            lettering.Scale=new(1,1.55f,1);lettering.Modulate=new("e5bd58");
            var people=new Node3D();furniture.AddChild(people);route.Waiting.Add(people);
            var queue=new List<Passenger>();
            _queues.Add(people,queue);
            for(int p=0;p<Mathf.Min(4,stop.Passengers);p++)
            {
                var person=Fit(people,"Resident"+_nextResident%8,path.At(d+3.05f-p*.85f,lane-route.QueueOffset(i)));
                person.Rotation=new(0,path.Heading(d)+Mathf.Pi/2+(p%2==0?-.12f:.10f),0);
                person.Scale=Vector3.One*(.89f+.067f*_peopleRandom.NextSingle());
                person.VisibilityRangeEnd=160;
                // Split the headcount between up to four representative parties.
                int count=stop.Passengers/4+(p<stop.Passengers%4?1:0);
                queue.Add(new(person,person.Transform,_nextResident++%8,count));
            }
        }
        var mesh=new MeshInstance3D {Mesh=paint.Commit(),CastShadow=GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride=new StandardMaterial3D {AlbedoColor=new("e1b954"),Roughness=.95f}};
        furniture.AddChild(mesh);
        _kerbGrid=shared;
        // Walkers give way to the bays and queues.
        foreach(var walker in _walkers.Where(w=>new[]{-1,0,1}.Any(end=>!ClearOfStops(route,w.Center+w.Direction*w.HalfLength*end,.64f))).ToArray())
        {
            walker.Figure?.QueueFree();
            _walkers.Remove(walker);
        }
    }

    // A stop stays where the Transport Department puts it unless there is no room; then it moves along a straight kerb.
    private (float Distance,bool Pole,bool Clear) FitStop(RoutePath path,float at,float low,float high)
    {
        var offsets=new[]{0f,-4,4,-8,8,-12,12,-16,16,-20,20}
            .Where(o=>o==0 || at+o>=low && at+o<=high && Mathf.Abs(Mathf.AngleDifference(path.Heading(at+o-12),path.Heading(at+o+12)))<Mathf.DegToRad(8))
            // A bay never lies across a pedestrian crossing, a signal's stop line or a lane arrow.
            .Where(o=>ClearOfCrossingPaint(path.At(at+o,path.BaseLane(at+o)-ServiceRoute.BayOffset),path.Forward(at+o),4.4f,16) &&
                !ArrowInBay(path.At(at+o,path.BaseLane(at+o)-ServiceRoute.BayOffset),path.Forward(at+o))).ToArray();
        foreach(float offset in offsets)
        {
            float d=at+offset,lane=path.BaseLane(d)-ServiceRoute.BayOffset;
            if(ShelterFits(path,d,lane))return (d,false,true);
            if(PoleFits(path,d,lane))return (d,true,true);
        }
        // Nowhere has room for street furniture and a full queue: a pole on the kerb edge, clear of buildings.
        foreach(float offset in offsets)
        {
            float d=at+offset,lane=path.BaseLane(d)-ServiceRoute.BayOffset;
            if(new[]{.5f,1.4f,2.3f,3.1f}.All(k=>{var p=path.At(d+k,lane-2.8f);return LotClear(new(p.X,p.Z),.4f);}))return (d,true,false);
        }
        return (at,true,false);
    }

    private bool ShelterFits(RoutePath path,float d,float lane)=>StopSiteClear(path.At(d,lane-4.9f),1.2f) && QueueClear(path,d,lane-3.8f);
    private bool PoleFits(RoutePath path,float d,float lane)=>StopSiteClear(path.At(d+4,lane-2.6f),.3f) && QueueClear(path,d,lane-3.3f);
    private bool QueueClear(RoutePath path,float d,float lane)=>new[]{-4f,-2.5f,-1,.5f,1.4f,2.2f,3.1f}.All(k=>StopSiteClear(path.At(d+k,lane),.4f));

    private static bool ClearOfStopCorridor(Vector2 p,float radius,Vector2 a,Vector2 b)=>
        p.DistanceTo(Geometry2D.GetClosestPointToSegment(p,a,b))>=radius+2.2f;

    // Shelters, queues and their bench/bin space along one route.
    private static bool ClearOfStops(ServiceRoute route,Vector3 position,float radius)
    {
        var p=new Vector2(position.X,position.Z);
        foreach(var stop in route.Stops)
        {
            var a=route.Path.At(stop.Distance-9,stop.Lane-4.7f);var b=route.Path.At(stop.Distance+17,stop.Lane-4.7f);
            if(!ClearOfStopCorridor(p,radius,new(a.X,a.Z),new(b.X,b.Z)))return false;
        }
        return true;
    }

    private bool ClearOfServiceStops(Vector3 position,float radius)=>Routes.All(route=>ClearOfStops(route,position,radius));

    // Seeded scenery and the baked terrain masks are pinned to these sites, so changing routes never moves scenery.
    private static readonly (Vector2 A,Vector2 B)[] SceneryStopReservations={
        (new(-11.756571f,-45.17158f),new(-13.769575f,-70.528f)),
        (new(-43.604034f,-525.20496f),new(-45.331432f,-551.20496f)),
        (new(-78.86155f,-1090.2312f),new(-80.53375f,-1116.2312f)),
        (new(-98.61371f,-1307.1307f),new(-101.21193f,-1333.05f)),
        (new(-169.21118f,-1907.0542f),new(-173.73933f,-1932.657f)),
        (new(-258.8692f,-2390.2551f),new(-263.70642f,-2415.8013f)),
        (new(-383.755f,-3042.8762f),new(-388.6217f,-3069.03f)),
        (new(-709.18085f,-3686.3213f),new(-724.1933f,-3698.6875f)),
        (new(-993.22296f,-3926.3748f),new(-1013.16736f,-3943.0435f)),
        (new(-1184.9053f,-3957.8696f),new(-1165.1824f,-3940.929f)),
        (new(-1145.9939f,-3735.1682f),new(-1163.5801f,-3716.0178f)),
        (new(896.8576f,-1026.6708f),new(886.3206f,-1002.9017f)),
        (new(813.9769f,-800.0919f),new(812.37427f,-774.9252f)),
        (new(954.58954f,1378.7749f),new(930.7572f,1390.2137f)),
        (new(656.8842f,1384.7255f),new(632.8162f,1391.5728f))};

    private static bool ClearOfSceneryReservations(Vector3 position,float radius)
    {
        var p=new Vector2(position.X,position.Z);
        foreach(var (a,b) in SceneryStopReservations)
            if(!ClearOfStopCorridor(p,radius,a,b))return false;
        return true;
    }

    // Footprints, not their bounding boxes: Mong Kok blocks sit at an angle to the axes.
    private static bool InsideLot(Vector2 p,Vector2[] polygon,float margin)
    {
        if(Geometry2D.IsPointInPolygon(p,polygon))return true;
        for(int i=0;i<polygon.Length;i++)
            if(Geometry2D.GetClosestPointToSegment(p,polygon[i],polygon[(i+1)%polygon.Length]).DistanceTo(p)<margin)return true;
        return false;
    }

    private bool LotClear(Vector2 p,float margin)=>!_lots.Any(l=>l.Bounds.Grow(margin).HasPoint(p) && InsideLot(p,l.Polygon,margin));

    // Street furniture and queues need pavement: no building, scenery, carriageway or tunnel mouth underfoot.
    // The Kowloon Park entrances stay open too, by more than a shelter's 3.4 m obstacle radius.
    private bool StopSiteClear(Vector3 p,float margin)
    {
        var flat=new Vector2(p.X,p.Z);
        _kerbGrid??=BuildKerbGrid();
        bool Road(int i)
        {
            var s=_kerbGrid.Segments[i];
            var (gap,edge,_)=BesideKerb(s,flat);
            return s.Yb>-6 && gap<edge+margin;
        }
        return LotClear(flat,margin) && !NearParkEntrance(p,margin+3.4f) && !_islandDetails.Any(d=>p.DistanceTo(d.Position)<d.Radius+margin) &&
            !(_stopSiteObstacles??_footpathObstacles.ToArray()).Any(o=>o.Center.DistanceTo(p)<o.Radius+margin) && Map.ClearOfRoads(p,margin) &&
            !(_kerbGrid.Cells.TryGetValue(KerbCell(p.X,p.Z),out var near) && near.Any(Road));
    }
}
