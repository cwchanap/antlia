using Godot;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

public partial class Hud
{
    private static readonly Rect2 RouteMapArea=new(640,112,740,560),GuideMapArea=new(135,190,724,540);
    public static readonly Rect2 StartButton=new(640,744,740,108),ChaseButton=new(34,784,116,102),CabButton=new(166,784,100,102);
    public static readonly Rect2 PreviousBriefingStops=new(470,128,42,42),NextBriefingStops=new(538,128,42,42);
    private SubViewport _routeMap=null!;
    private Rect2 _routeArea=RouteMapArea; // the frame the route map is fitted to
    private Rect2 _routeBounds=new(-1000,-1200,2000,1500);
    private float RouteScale=>_routeArea.Size.X/_routeBounds.Size.X;
    public Vector2 Virtual(Vector2 p)=>p*new Vector2(1440,900)/GetViewportRect().Size;
    private static string TitleCase(string name)=>CultureInfo.InvariantCulture.TextInfo.ToTitleCase(name.ToLowerInvariant());
    internal static string Clock(float seconds)=>$"{(int)seconds/60:00}:{(int)seconds%60:00}";
    // Real stop names run long; shorten them to the space there is.
    private string Elide(string text,float width,int size,Font? font=null)
    {
        font??=_font;
        if(font.Width(text,size)<=width)return text;
        while(text.Length>1 && font.Width(text+"…",size)>width)text=text[..^1];
        return text.TrimEnd()+"…";
    }
    private float TextWidth(string text,int size)=>_font.Width(text,size);
    // The largest bold size, down to 14, at which the words fit.
    private int FitSize(string text,float width,int size)
    {
        while(size>14 && Kit.Bold.Width(text,size)>width)size--;
        return size;
    }
    // A long name shrinks a little before it loses its end.
    private void TextFit(string text,float x,float y,float width,int size)
    {
        size=FitSize(text,width,size);
        Bold(Elide(text,width,size,Kit.Bold),x,y,size);
    }
    // Long routes list only the stops around the one that matters.
    internal static (int First,int Count) StopWindow(int total,int focus,int size=9)=>
        (Math.Clamp(focus-size/2,0,Math.Max(0,total-size)),Math.Min(size,total));
    // Numbers every pin of a range of stops that has room; the next stop, terminus and first of the range take precedence.
    private static bool[] NumberedPins(IReadOnlyList<Vector2> pins,int next,int first=0,int count=int.MaxValue,float gap=22)
    {
        var numbered=new bool[pins.Count];
        var kept=new List<Vector2>();
        foreach(int i in new[]{next,pins.Count-1,first}.Concat(Enumerable.Range(0,pins.Count)))
            if(i>=first && i-first<count && i<pins.Count && kept.All(k=>k.DistanceTo(pins[i])>=gap)){numbered[i]=true;kept.Add(pins[i]);}
        return numbered;
    }
    private Vector2 MapPoint(Vector3 p)=>_routeArea.Position+(new Vector2(p.X,p.Z)-_routeBounds.Position)*RouteScale;

    // The widths of the coast, side streets, main streets and tunnels on the route maps.
    private static readonly float[] RouteRoadWidths={6f,2.4f,3.2f,3f};

    private void RefreshRouteMap()=>RenderMapOnce(_routeMap,canvas=>
        {
            var pixels=(Vector2)_routeMap.Size/_routeArea.Size;
            float scale=RouteScale*pixels.X;
            canvas.DrawSetTransform(-_routeBounds.Position*scale,0,Vector2.One*scale);
            var batches=BuildRouteMapGeometry(_routeBounds,_routeMap.Size);
            for(int i=0;i<batches.Length;i++)if(batches[i].Points.Length>1)
                canvas.DrawMultiline(batches[i].Points,MapInks[i],RouteRoadWidths[i]*pixels.X/scale,true);
        });

    private static Rect2 RouteMapBounds(ServiceRoute route,Rect2? frame=null)
    {
        var points=route.Path.Points;
        var low=new Vector2(points.Min(p=>p.X),points.Min(p=>p.Z));var high=new Vector2(points.Max(p=>p.X),points.Max(p=>p.Z));
        var area=(frame??RouteMapArea).Size;float aspect=area.X/area.Y;
        float width=Mathf.Max(1600,Mathf.Max(high.X-low.X,(high.Y-low.Y)*aspect)*1.3f);
        var size=new Vector2(width,width/aspect);
        return new((low+high)/2-size/2,size);
    }

    private MapGeometryBatch[] BuildRouteMapGeometry(Rect2 bounds,Vector2I size,Vector2? mapSize=null)
    {
        EnsureRawMapLines();
        var scale=mapSize.HasValue?(Vector2)size/bounds.Size:Vector2.One*(size.X/bounds.Size.X);
        float pixelsPerUnit=size.X/(mapSize??_routeArea.Size).X;
        var presentation=MapPresentationScale;
        return _rawMapLines.Select((lines,i)=>BuildMapGeometry(lines,scale,bounds.Position*scale,(Vector2)size,
            RouteRoadWidths[i]*pixelsPerUnit,presentation)).ToArray();
    }

    public void ShowRouteMap(ServiceRoute route)=>FitRouteMap(route,RouteMapArea);

    // The preview, briefing and M map share one texture, redrawn when the route or the frame changes.
    private void FitRouteMap(ServiceRoute route,Rect2 area)
    {
        _routeArea=area;
        var bounds=RouteMapBounds(route,area);
        var pixels=(Vector2I)(area.Size*GetViewportRect().Size/new Vector2(1440,900)).Ceil();
        if(_routeBounds==bounds && _routeMap.Size==pixels)return;
        _routeBounds=bounds;_routeMap.Size=pixels;
        RefreshRouteMap();
    }

    // The loading line, with the vehicle riding it at the real progress.
    private void DrawLoading()
    {
        DrawPaper();
        this.Fill(UiKit.Sea,new(0,700),new(120,580),new(520,580),new(640,700),new(1440,700),new(1440,900),new(0,900));
        // A service rides its route's colour with the bus; anything else is blue with the chosen vehicle.
        bool service=Game.Screen==AppScreen.Briefing || Game.Screen==AppScreen.Driving && !Game.HarbourDrive; // the drive has begun by the last step
        var vehicle=service?VehicleProfile.Bus:Main.Vehicle;
        var (percent,stage)=Game.LoadingStep;
        TextFit(Game.LoadingTitle,160,182,1120,72);
        float x=160+11.2f*percent;
        this.Line(UiKit.Pending,22,new(160,450),new(1280,450));
        if(percent>0)this.Line(service?Game.Route.Color:UiKit.Blue,22,new(160,450),new(x,450));
        for(int i=0;i<=5;i++)
        {
            bool reached=percent>=20*i;
            this.Station(new(160+i*224,450),reached?22:18,reached?UiKit.Ink:UiKit.Pending,9);
        }
        this.VehicleArt(Kit,vehicle,vehicle==VehicleProfile.Bus?new(x-64,206,128,196):new(x-80,300,160,102),service?Game.Route.Number:"");
        Bold(stage,160,532,26,UiKit.Muted);
        this.PrintRight(Kit.Bold,$"{percent}%",1280,534,40,UiKit.Ink);
        this.PrintRight(_font,DataCredit,1412,890,13,UiKit.Muted);
    }

    // The route on a white card of roads, with numbered stations for the listed stops.
    private void DrawRouteMapBox(ServiceRoute route,Rect2 area,int first,int count)
    {
        FitRouteMap(route,area);
        DrawStyleBox(UiKit.Box(Colors.White,20),area);
        DrawTextureRect(_routeMap.GetTexture(),area,false);
        DrawRouteOverlay(route,first,count);
        this.Frame(area,20,UiKit.Paper);
        BoldCentered("N",area.End.X-28,area.Position.Y+32,18);
    }

    // The route's stops as a line, the stop routine and camera under it, and the map with Drive beside them.
    private void DrawBriefing(ServiceRoute route)
    {
        DrawPaper();
        DrawHeader(route.Circular?route.Destination+" ↻":route.Destination,480);
        this.Tag(Kit,new(60,120,110,58),route.Color,route.Number,42,12);
        float x=206;
        foreach(var (icon,text) in new[]{("ruler",$"{route.Length/1000:0.0} km"),("signpost",$"{route.StopCount} stops")})
        {
            this.Symbol(Kit,icon,new(x,150),24,UiKit.Ink);
            Bold(text,x+20,158,22);
            x+=Kit.Bold.Width(text,22)+54;
        }

        int count=route.Stops.Count,first=Game.StopPage*Main.StopsPerPage,pages=Main.Pages(count,Main.StopsPerPage);
        int last=Math.Min(first+Main.StopsPerPage,count)-1;
        // Long lists sit closer together, so the last stop stays clear of the stop routine.
        const float top=236;float pitch=Mathf.Min(52,396f/Math.Max(1,Math.Min(count,Main.StopsPerPage)-1));
        // The line runs on past the listed page when there are more stops before or after it.
        float end=top+(last-first)*pitch;
        this.Line(route.Color,16,new(92,first>0?top-32:top),new(92,last<count-1?end+32:end));
        for(int i=first;i<=last;i++)
        {
            var stop=route.Stops[i];float y=top+(i-first)*pitch;
            this.Station(new(92,y),16,UiKit.Ink,6);
            BoldCentered($"{i+1}",92,y+5.5f,16);
            TextFit(stop.Name,130,y+8,440,22);
            float after=144+Kit.Bold.Width(stop.Name,22);
            if(after<520)Text(Elide(stop.Chinese,590-after,15),after,y+7,15,UiKit.Muted);
        }
        if(pages>1)Pager(PreviousBriefingStops,NextBriefingStops,Game.StopPage,pages,new(525,188),80);
        DrawSteps();

        this.Line(UiKit.Pending,9,new(92,822),new(210,822));
        foreach(var (rect,at,icon,label,chosen) in new[]{(ChaseButton,92f,"video","Chase",!Game.StartInCab),
            (CabButton,210f,"armchair","Cab",Game.StartInCab)})
        {
            this.StationButton(new(at,822),30,chosen?UiKit.Ink:UiKit.Pending,chosen?9:7,Hot(rect));
            this.Symbol(Kit,icon,new(at,822),30,chosen?UiKit.Ink:UiKit.Muted);
            BoldCentered(label,at,879,17,chosen?UiKit.Ink:UiKit.Muted);
        }
        DrawRouteMapBox(route,RouteMapArea,first,last-first+1);
        this.Go(Kit,StartButton.Position.X,StartButton.End.X,806,route.Color,"play","Drive","Enter",Hot(StartButton));
    }

    // Stop in the bay, open the doors, then close them and go, as three stations.
    private void DrawSteps()
    {
        this.Line(UiKit.Pending,9,new(92,716),new(470,716));
        foreach(var (icon,x,key) in new[]{("circle-parking",92f,""),("door-open",280f,"E"),("door-closed",470f,"E")})
        {
            this.Station(new(x,716),28,UiKit.Ink,7);
            this.Symbol(Kit,icon,new(x,716),30,UiKit.Ink);
            if(key!="")this.KeyCap(Kit,key,new Rect2(x+38,686,26,26));
        }
    }

    // Reuse the route selector's fitted map. Keep the bus at its true position and
    // move a covered stop number to a short leader while a bus is in the bay.
    private void DrawServiceGuide(float distance)
    {
        var route=Game.Route;
        var area=GuideMapArea;
        FitRouteMap(route,area);
        DrawSheet(ExpandedMapPanel);
        Bold(Elide($"{route.Number}   {route.Name}",840,24,Kit.Bold),135,147,24);
        Text("M / ESC  Close map • Driving paused",995,146,15,UiKit.Muted);
        Text("Enter  Local map     Shift+M  Overview",995,169,13,UiKit.Blue);
        DrawTextureRect(_routeMap.GetTexture(),area,false);
        var line=route.Path.Points.Select(MapPoint).ToArray();
        this.Trace(Colors.White,10,line);this.Trace(route.Color,6,line);
        int reached=route.Path.Along.FindLastIndex(a=>a<distance);
        if(reached>0)DrawPolyline(line[..(reached+1)],Colors.White,2,true); // the stretch already driven
        DrawStyleBox(UiKit.Box(Colors.Transparent,4,UiKit.Hairline),area);
        Bold("N ↑",area.End.X-36,area.Position.Y+23,13);
        var vehicle=MapPoint(Game.Bus.GlobalPosition);
        Bold("STOPS   /   "+route.Number,903,219,15);
        var pins=route.Stops.Select(stop=>MapPoint(route.Path.At(stop.Distance))).ToArray();
        var numbered=NumberedPins(pins,Game.StopIndex);
        var (first,count)=StopWindow(pins.Length,Game.StopIndex);
        for(int i=0;i<pins.Length;i++)
        {
            var p=pins[i];
            bool next=IsNextStop(i),passed=i<Game.StopIndex;
            if(i>=first && i<first+count)
            {
                float y=262+(i-first)*44;
                string label=$"{i+1}     {route.Stops[i].Name}";
                if(next)
                {
                    Bold(Elide(label,320,17,Kit.Bold),903,y,17);
                    var tag=new Rect2(1238,y-17,66,22);
                    DrawStyleBox(UiKit.Box(UiKit.Yellow,11),tag);
                    BoldCentered("NEXT",tag.GetCenter().X,y-1,13);
                }
                else Text(Elide(label,330,17),903,y,17,passed?UiKit.Muted:UiKit.Ink);
            }
            var fill=next?UiKit.Yellow:passed?UiKit.Pending:Colors.White;
            if(!numbered[i]){this.Station(p,3.5f,UiKit.Ink,2,fill);continue;}
            if(area.HasPoint(vehicle) && p.DistanceTo(vehicle)<21)
            {
                var spot=new[]{Vector2.Right,Vector2.Left,Vector2.Up,Vector2.Down}.Select(v=>p+v*38)
                    .Where(q=>area.Grow(-14).HasPoint(q)).MaxBy(q=>Mathf.Min(q.DistanceTo(vehicle),pins.Min(other=>other.DistanceTo(q))));
                DrawLine(p,spot,UiKit.Ink,1.5f,true);p=spot;
            }
            this.Station(p,10,UiKit.Ink,2.5f,fill);
            BoldCentered($"{i+1}",p.X,p.Y+4.5f,13);
        }
        if(area.HasPoint(vehicle))DrawMapBus(vehicle);
        else Text("Outside route view • Enter for local map",903,675,14,UiKit.Muted);
        Text($"{route.Path.Length/1000:0.00} km    •    {route.Stops.Count} stops",903,711,14,UiKit.Muted);
    }

    // Pins too close to number become dots; the next stop always keeps its number.
    internal void CheckServiceMarkerSpacing(ServiceRoute route)
    {
        float scale=GuideMapArea.Size.X/RouteMapBounds(route,GuideMapArea).Size.X;
        var pins=route.Stops.Select(s=>Flat(route.Path.At(s.Distance))*scale).ToArray();
        int most=0;
        for(int next=0;next<pins.Length;next++)
        {
            var numbered=NumberedPins(pins,next);
            var shown=pins.Where((_,i)=>numbered[i]).ToArray();
            if(!numbered[next] || shown.Any(a=>shown.Count(b=>a.DistanceTo(b)<22)>1))
                throw new Exception($"{route.Number} stop markers overlap on the route map");
            most=Math.Max(most,shown.Length);
        }
        GD.Print($"ANTILA_SERVICE_PINS_OK: {route.Number} {most}/{pins.Length} stops numbered on the route map");
    }

    // The route's line with numbered stations for the listed page of stops; the others are dots.
    private void DrawRouteOverlay(ServiceRoute route,int first,int count)
    {
        var line=route.Path.Points.Select(MapPoint).ToArray();
        this.Trace(Colors.White,19,line);
        this.Trace(route.Color,12,line);
        var pins=route.Stops.Select(s=>MapPoint(route.Path.At(s.Distance))).ToArray();
        // The page's first stop keeps its number, also where a circular route ends on it.
        var numbered=NumberedPins(pins,first,first,count,28);
        for(int i=0;i<pins.Length;i++)if(!numbered[i])this.Station(pins[i],3.5f,UiKit.Ink,2);
        // The terminus name goes right of its stop, or left where a numbered stop is in the way, under the pins.
        var end=pins[^1];
        string terminus=route.Stops[^1].Name;
        float width=Kit.Bold.Width(terminus,14),left=Mathf.Min(end.X+22,_routeArea.End.X-width-14);
        if(pins.Where((_,i)=>numbered[i]).Any(new Rect2(left-6,end.Y-12,width+12,24).Grow(8).HasPoint))
            left=Mathf.Max(end.X-22-width,_routeArea.Position.X+14);
        DrawStyleBox(UiKit.Box(Colors.White,7,UiKit.Hairline,1),new(left-6,end.Y-12,width+12,24));
        Bold(terminus,left,end.Y+5,14);
        for(int i=0;i<pins.Length;i++)
        {
            if(!numbered[i])continue;
            this.Station(pins[i],12,UiKit.Ink,4);
            BoldCentered($"{i+1}",pins[i].X,pins[i].Y+5,13);
        }
    }
}
