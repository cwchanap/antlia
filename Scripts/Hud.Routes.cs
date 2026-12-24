using Godot;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

public partial class Hud
{
    private static readonly Rect2 RouteMapArea=new(640,116,724,500),BriefingMapArea=new(640,116,724,680),GuideMapArea=new(135,190,724,540);
    public static readonly Rect2 StartButton=new(60,764,520,52),CameraButton=new(80,648,240,24),BackButton=new(80,720,200,24);
    public static readonly Rect2 PreviousStops=new(1160,634,30,24),NextStops=new(1334,634,30,24);
    public static readonly Rect2 PreviousBriefingStops=new(80,606,110,28),NextBriefingStops=new(450,606,110,28);
    public static readonly Rect2 PreviousResults=new(405,798,110,26),NextResults=new(925,798,110,26);
    private readonly Color _edge=new("2c4644");
    private SubViewport _routeMap=null!;
    private Rect2 _routeArea=RouteMapArea; // the frame the route map is fitted to
    private Rect2 _routeBounds=new(-1000,-1200,2000,1500);
    private float RouteScale=>_routeArea.Size.X/_routeBounds.Size.X;
    public Vector2 Virtual(Vector2 p)=>p*new Vector2(1440,900)/GetViewportRect().Size;
    internal static string TitleCase(string name)=>CultureInfo.InvariantCulture.TextInfo.ToTitleCase(name.ToLowerInvariant());
    private static string Clock(float seconds)=>$"{(int)seconds/60:00}:{(int)seconds%60:00}";
    // Real stop names run long; shorten them to the space there is.
    private string Elide(string text,float width,int size)
    {
        if(TextWidth(text,size)<=width)return text;
        while(text.Length>1 && TextWidth(text+"…",size)>width)text=text[..^1];
        return text.TrimEnd()+"…";
    }
    private float TextWidth(string text,int size)=>_font.GetStringSize(text,HorizontalAlignment.Left,-1,size).X;
    private void TextRight(string text,float end,float y,int size,Color? color=null)=>Text(text,end-TextWidth(text,size),y,size,color);
    private void TextCentered(string text,float middle,float y,int size,Color? color=null)=>Text(text,middle-TextWidth(text,size)/2,y,size,color);
    // A long route name shrinks a little before it loses its end.
    private void TextFit(string text,float x,float y,float width,int size)
    {
        while(size>14 && TextWidth(text,size)>width)size--;
        Text(Elide(text,width,size),x,y,size);
    }
    // Long routes list only the stops around the one that matters.
    internal static (int First,int Count) StopWindow(int total,int focus,int size=9)=>
        (Math.Clamp(focus-size/2,0,Math.Max(0,total-size)),Math.Min(size,total));
    // Numbers every pin of a range of stops that has room; the next stop, terminus and first of the range take precedence.
    private static bool[] NumberedPins(IReadOnlyList<Vector2> pins,int next,int first=0,int count=int.MaxValue)
    {
        var numbered=new bool[pins.Count];
        var kept=new List<Vector2>();
        foreach(int i in new[]{next,pins.Count-1,first}.Concat(Enumerable.Range(0,pins.Count)))
            if(i>=first && i-first<count && i<pins.Count && kept.All(k=>k.DistanceTo(pins[i])>=22)){numbered[i]=true;kept.Add(pins[i]);}
        return numbered;
    }
    private Vector2 MapPoint(Vector3 p)=>_routeArea.Position+(new Vector2(p.X,p.Z)-_routeBounds.Position)*RouteScale;

    private void RefreshRouteMap()=>RenderMapOnce(_routeMap,canvas=>
        {
            var colors=new[]{new Color("72a9aa"),new Color("526e67"),new Color("d4b26e"),new Color("7ed8dc")};
            var widths=new[]{1.8f,2.2f,1.6f,2.6f};
            var pixels=(Vector2)_routeMap.Size/_routeArea.Size;
            float scale=RouteScale*pixels.X;
            canvas.DrawSetTransform(-_routeBounds.Position*scale,0,Vector2.One*scale);
            var batches=BuildRouteMapGeometry(_routeBounds,_routeMap.Size);
            for(int i=0;i<batches.Length;i++)if(batches[i].Points.Length>1)
                canvas.DrawMultiline(batches[i].Points,colors[i],widths[i]*pixels.X/scale,true);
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
        var widths=new[]{1.8f,2.2f,1.6f,2.6f};
        return _rawMapLines.Select((lines,i)=>BuildMapGeometry(lines,scale,bounds.Position*scale,(Vector2)size,widths[i]*pixelsPerUnit,presentation)).ToArray();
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

    private void RoundBox(Rect2 r,Color fill,Color? border=null,int width=1,int radius=5)
    {
        var style=new StyleBoxFlat {BgColor=fill,CornerRadiusTopLeft=radius,CornerRadiusTopRight=radius,
            CornerRadiusBottomLeft=radius,CornerRadiusBottomRight=radius};
        if(border is {} color)
        {
            style.BorderColor=color;
            style.BorderWidthLeft=style.BorderWidthTop=style.BorderWidthRight=style.BorderWidthBottom=width;
        }
        DrawStyleBox(style,r);
    }

    private void Card(Rect2 r,bool selected,Color? fill=null)=>RoundBox(r,fill??(selected?new Color(.07f,.15f,.15f,.97f):_panel),selected?_mint:null,2);

    private void FilterChip(Rect2 r,string label,bool selected)
    {
        RoundBox(r,selected?_mint:_panel,selected?null:_edge,radius:14);
        TextCentered(label,r.GetCenter().X,r.Position.Y+19,13,selected?new Color("12201f"):_paper);
    }

    private void Pager(Rect2 previous,Rect2 next,int page,int pages,string label,string back="‹  Prev",string forward="Next  ›")
    {
        foreach(var (r,caption,enabled) in new[]{(previous,back,page>0),(next,forward,page<pages-1)})
        {
            RoundBox(r,_panel,_edge);
            TextCentered(caption,r.GetCenter().X,r.GetCenter().Y+5,13,enabled?_paper:new Color(_muted,.4f));
        }
        TextCentered(label,(previous.End.X+next.Position.X)/2,previous.GetCenter().Y+5,13,_muted);
    }

    private void DrawMapBackdrop()
    {
        DrawRect(new(0,0,1440,900),new Color("122e30"));
        DrawTextureRect(_routeMap.GetTexture(),new(0,-87,1440,1074),false,new Color(1,1,1,.14f));
    }

    private void DrawLoading()
    {
        DrawMapBackdrop();
        Panel(184,308,1072,284);
        var (percent,stage)=Game.LoadingStep;
        Text("ANTILA   /   HONG KONG",240,366,15,_mint);
        DrawString(_font,new(240,424),Game.LoadingTitle,HorizontalAlignment.Left,960,32,_paper);
        // A route line with a bus at the latest completed milestone.
        float x=240+9.6f*percent;
        DrawLine(new(240,492),new(1200,492),new Color("385351"),5,true);
        DrawLine(new(240,492),new(x,492),_mint,5,true);
        for(int i=0;i<=5;i++)
            DrawCircle(new(240+i*192,492),7,percent>=20*i?_mint:new Color("54716e"),true,-1,true);
        DrawRect(new(x-24,464,48,23),new Color("edaa47"));
        for(int i=0;i<4;i++)DrawRect(new(x-20+i*11,468,8,10),new Color("142626"));
        foreach(int offset in new[]{-14,14})
        {
            DrawCircle(new(x+offset,487),6,_panel,true,-1,true);
            DrawCircle(new(x+offset,487),3,_paper,true,-1,true);
        }
        Text(stage,240,544,18,_muted);
        DrawString(_font,new(1100,544),$"{percent}%",HorizontalAlignment.Right,100,18,_mint);
        Text(DataCredit,31,889,9,_muted);
    }

    private void DrawServicePreview(ServiceRoute route)
    {
        Text(Elide($"{route.Number}   {route.Title}",720,18),640,98,18);
        var area=Game.Briefing?BriefingMapArea:RouteMapArea;
        int first=Game.StopPage*Main.StopsPerPage,count=Math.Min(Main.StopsPerPage,route.Stops.Count-first);
        FitRouteMap(route,area);
        DrawRect(area,new Color(.03f,.07f,.07f,.9f));
        DrawTextureRect(_routeMap.GetTexture(),area,false);
        DrawRouteOverlay(route,first,count);
        Text("N ↑",area.End.X-34,area.Position.Y+22,13,_mint);
        if(Game.Briefing)return; // the briefing lists the stops itself
        Text($"STOPS   •   {route.Length/1000:0.0} km   •   {route.Stops.Count} stops",640,650,12,_mint);
        int pages=Main.Pages(route.Stops.Count,Main.StopsPerPage);
        if(pages>1)Pager(PreviousStops,NextStops,Game.StopPage,pages,$"{first+1}–{first+count} of {route.Stops.Count}","‹","›");
        for(int k=0;k<count;k++)
        {
            float x=640+k/5*362,y=684+k%5*27;
            Text($"{first+k+1}",x,y,13,_mint);
            Text(Elide(route.Stops[first+k].Name,322,14),x+28,y,14,first+k==route.Stops.Count-1?_paper:_muted);
        }
    }

    private void DrawBriefing(ServiceRoute route)
    {
        Card(new(60,170,520,580),false);
        DrawRect(new(60,170,76,84),route.Color);
        TextCentered(route.Number,98,226,route.Number.Length>3?26:34);
        TextFit(route.Title,156,206,412,20);
        Text(Elide(route.Chinese,412,14),156,232,14,_muted);
        Text($"{route.Length/1000:0.0} km   •   {route.Stops.Count} stops   •   {route.OperatorName}",80,284,14,_mint);
        Text("STOPS IN ORDER",80,320,12,_mint);
        int first=Game.StopPage*Main.StopsPerPage,pages=Main.Pages(route.Stops.Count,Main.StopsPerPage);
        for(int i=first;i<Math.Min(first+Main.StopsPerPage,route.Stops.Count);i++)
        {
            var stop=route.Stops[i];float y=348+(i-first)*26;
            Text($"{i+1}",84,y,14,_mint);
            Text(Elide(stop.Name+"   "+stop.Chinese,384,14),116,y,14,i==route.Stops.Count-1?_paper:_muted);
            TextRight($"{(stop.Distance-route.Start)/1000:0.0} km",560,y,13,_muted);
        }
        if(pages>1)Pager(PreviousBriefingStops,NextBriefingStops,Game.StopPage,pages,$"Page {Game.StopPage+1} of {pages}");
        Text("CAMERA",80,664,13,_mint);
        Text(Game.BriefingCab?"C   Right-hand cab":"C   Chase camera",158,664,13,_mint);
        Text("Stop in the green bay, align with the kerb and press E.",80,690,13,_muted);
        Text("Close the doors before you pull away. The last stop ends the trip.",80,712,13,_muted);
        Text("ESC   Back to routes",80,736,13,_muted);
        DrawRect(StartButton,_mint);
        Text("ENTER   Start driving",StartButton.Position.X+20,StartButton.Position.Y+34,19,new Color("12201f"));
    }

    // Reuse the route selector's fitted map. Keep the bus at its true position and
    // move a covered stop number to a short leader while a bus is in the bay.
    private void DrawServiceGuide(float distance)
    {
        var route=Game.Route;
        var area=GuideMapArea;
        FitRouteMap(route,area);
        DrawRect(new(0,0,1440,900),new Color(.03f,.08f,.08f,.78f));
        Panel(ExpandedMapPanel.Position.X,ExpandedMapPanel.Position.Y,ExpandedMapPanel.Size.X,ExpandedMapPanel.Size.Y);
        Text(Elide($"{route.Number}   {route.Name}",840,24),135,147,24);
        Text("M / ESC  Close map • Driving paused",995,146,15,_muted);
        Text("Enter  Local map     Shift+M  Overview",995,169,13,_mint);
        DrawRect(area,new Color("0b181a"));
        DrawTextureRect(_routeMap.GetTexture(),area,false,new Color(.58f,.65f,.66f));
        Text("N ↑",area.End.X-34,area.Position.Y+23,13,_mint);
        var line=route.Path.Points.Select(MapPoint).ToArray();
        DrawPolyline(line,_panel,9,true);DrawPolyline(line,route.Color,5,true);
        int reached=route.Path.Along.FindLastIndex(a=>a<distance);
        if(reached>0)DrawPolyline(line[..(reached+1)],_mint,3,true);
        var vehicle=MapPoint(Game.Bus.GlobalPosition);
        Text("STOPS   /   "+route.Number,903,219,14,_mint);
        var pins=route.Stops.Select(stop=>MapPoint(route.Path.At(stop.Distance))).ToArray();
        var numbered=NumberedPins(pins,Game.StopIndex);
        var (first,count)=StopWindow(pins.Length,Game.StopIndex);
        for(int i=0;i<pins.Length;i++)
        {
            var p=pins[i];
            Color color=IsNextStop(i)?new Color("ffd084"):i<Game.StopIndex?_mint:_paper;
            if(i>=first && i<first+count)
            {
                int row=i-first;
                Text(Elide($"{i+1}     {route.Stops[i].Name}",330,17),903,262+row*44,17,color);
                if(IsNextStop(i))Text("NEXT",1244,262+row*44,12,color);
            }
            if(!numbered[i]){DrawCircle(p,3,color);continue;}
            if(area.HasPoint(vehicle) && p.DistanceTo(vehicle)<21)
            {
                var spot=new[]{Vector2.Right,Vector2.Left,Vector2.Up,Vector2.Down}.Select(v=>p+v*38)
                    .Where(q=>area.Grow(-14).HasPoint(q)).MaxBy(q=>Mathf.Min(q.DistanceTo(vehicle),pins.Min(other=>other.DistanceTo(q))));
                DrawLine(p,spot,_paper,1.5f,true);p=spot;
            }
            string number=(i+1).ToString();
            DrawCircle(p,11,_panel);DrawCircle(p,9,color);
            DrawString(_font,p+new Vector2(-_font.GetStringSize(number,HorizontalAlignment.Left,-1,12).X/2,4),number,HorizontalAlignment.Left,-1,12,_panel);
        }
        if(area.HasPoint(vehicle))DrawMapBus(vehicle);
        else Text("Outside route view • Enter for local map",903,675,14,_muted);
        Text($"{route.Path.Length/1000:0.00} km    •    {route.Stops.Count} stops",903,711,14,_muted);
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

    // Numbers the listed page of stops; the others are dots.
    private void DrawRouteOverlay(ServiceRoute route,int first,int count)
    {
        var line=route.Path.Points.Select(MapPoint).ToArray();
        DrawPolyline(line,new Color(0,0,0,.5f),9,true);
        DrawPolyline(line,route.Color,5,true);
        DrawCircle(line[0],6,_paper);
        var pins=route.Stops.Select(s=>MapPoint(route.Path.At(s.Distance))).ToArray();
        // The page's first stop keeps its number, also where a circular route ends on it.
        var numbered=NumberedPins(pins,first,first,count);
        // The terminus name goes right of its stop, or left where a numbered stop is in the way, under the pins.
        var end=pins[^1];
        string terminus=route.Stops[^1].Name.ToUpper();
        float width=TextWidth(terminus,12),left=Mathf.Min(end.X+14,_routeArea.End.X-width-8);
        if(pins.Where((_,i)=>numbered[i]).Any(new Rect2(left-4,end.Y-23,width+8,18).Grow(8).HasPoint))
            left=Mathf.Max(end.X-14-width,_routeArea.Position.X+8);
        RoundBox(new(left-4,end.Y-23,width+8,18),new Color(_panel,.8f),radius:3);
        Text(terminus,left,end.Y-10,12,_paper);
        for(int i=0;i<pins.Length;i++)
            if(!numbered[i])DrawCircle(pins[i],3,i==pins.Length-1?_mint:_paper);
        for(int i=0;i<pins.Length;i++)
        {
            if(!numbered[i])continue;
            var p=pins[i];
            DrawCircle(p,10,_panel);DrawCircle(p,8,i==pins.Length-1?_mint:_paper);
            TextCentered($"{i+1}",p.X,p.Y+4,11,new Color("12201f"));
        }
    }

    private void DrawTurnBanner(float distance)
    {
        if(!Game.NearRoute(distance,20) || Game.Route.Path.NextTurn(distance,220) is not { } turn)return;
        float metres=Mathf.Max(0,turn.Distance-distance);float side=turn.Direction>0?-1:1;
        Panel(540,28,360,64);
        var c=new Vector2(580,60);
        DrawRect(new(c.X-(side<0?2:10),c.Y-3,12,6),_mint);
        DrawColoredPolygon(new[]{c+new Vector2(16*side,0),c+new Vector2(2*side,-12),c+new Vector2(2*side,12)},_mint);
        Text($"TURN {(turn.Direction>0?"LEFT":"RIGHT")}   {(metres<10?"NOW":$"{metres:0} m")}",612,55,15);
        Text(turn.Street==""?"Follow the route line":TitleCase(turn.Street),612,79,13,_muted);
    }

    private void DrawResults()
    {
        var route=Game.Route;
        DrawRect(new(0,0,1440,900),new Color(.03f,.08f,.08f,.7f));
        Panel(370,92,700,780);
        Text(Game.Abandoned?"ROUTE ENDED EARLY":"END OF THE LINE",405,136,14,_mint);
        TextFit(Game.Abandoned?$"Route {route.Number} stopped short of the terminus.":$"Welcome to {route.Stops[^1].Name}.",405,182,640,30);
        Text(Elide($"{route.Number}   {route.Name}",630,16),405,214,16,_muted);
        var served=Game.StopLog.Where(s=>!s.Missed).ToList();
        double speed=Game.Elapsed>1?Game.TripDistance/Game.Elapsed*3.6:0;
        var stats=new (string Label,string Value)[]{
            ("JOURNEY TIME",Clock(Game.Elapsed)),("DISTANCE",$"{Game.TripDistance/1000:0.00} km"),
            ("AVERAGE SPEED",$"{speed:0} km/h"),("STOPS SERVED",$"{served.Count} / {route.Stops.Count}"+(Game.StopsMissed>0?$"   ({Game.StopsMissed} missed)":"")),
            ("PASSENGERS CARRIED",$"{Game.Passengers}"),("BAY ACCURACY",served.Count>0?$"{served.Average(s=>s.Offset):0.0} m from the mark":"—"),
            ("CONTACTS",$"{Game.TripContacts}"),("RED LIGHTS CROSSED",$"{Game.TripRedLights}"),
            ("SPEEDING",Game.TripSpeedingEvents==0?"0":$"{Game.TripSpeedingEvents}   (peak +{Game.TripSpeedingPeak:0} km/h)")};
        for(int k=0;k<stats.Length;k++)
        {
            float x=405+k%2*330,y=262+k/2*58;
            Text(stats[k].Label,x,y,12,_muted);
            Text(stats[k].Value,x,y+27,21,k>=6 && stats[k].Value!="0"?new Color("f2b16c"):_paper);
        }
        DrawRect(new(405,552,630,1),new Color(.84f,.90f,.83f,.18f));
        foreach(var (label,x) in new[]{("STOP",405f),("ARRIVED",720f),("BAY",830f),("BOARDED",930f)})Text(label,x,572,12,_mint);
        int count=Game.StopLog.Count,pages=Main.Pages(count,Main.StopsPerPage),first=Game.ResultPage*Main.StopsPerPage;
        for(int j=first;j<Math.Min(first+Main.StopsPerPage,count);j++)
        {
            var stop=Game.StopLog[j];float y=595+(j-first)*21;
            Text(Elide($"{j+1}   {stop.Name}",300,14),405,y,14,stop.Missed?_muted:_paper);
            if(stop.Missed){Text("missed",720,y,14,new Color("f2b16c"));continue;}
            Text(Clock(stop.Time),720,y,14,_paper);
            Text($"{stop.Offset:0.0} m",830,y,14,_paper);
            Text($"{stop.Boarded}",930,y,14,_paper);
        }
        if(pages>1)Pager(PreviousResults,NextResults,Game.ResultPage,pages,$"← / →   Stops {first+1}–{Math.Min(first+Main.StopsPerPage,count)} of {count}");
        Text("R   Drive again",405,854,18,_mint);
        Text("ENTER   Choose another route",620,854,18,_mint);
    }
}
