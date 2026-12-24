using Godot;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

public partial class Hud
{
    private static readonly Rect2 RouteMapArea=new(640,170,720,580),BriefingMapArea=new(640,130,720,692),GuideMapArea=new(135,190,724,540);
    public static readonly Rect2 StartButton=new(330,782,250,58),ChaseButton=new(60,786,116,50),CabButton=new(188,786,100,50);
    public static readonly Rect2 PreviousBriefingStops=new(226,588,42,42),NextBriefingStops=new(371,588,42,42);
    private SubViewport _routeMap=null!;
    private Rect2 _routeArea=RouteMapArea; // the frame the route map is fitted to
    private Rect2 _routeBounds=new(-1000,-1200,2000,1500);
    private float RouteScale=>_routeArea.Size.X/_routeBounds.Size.X;
    public Vector2 Virtual(Vector2 p)=>p*new Vector2(1440,900)/GetViewportRect().Size;
    private static string TitleCase(string name)=>CultureInfo.InvariantCulture.TextInfo.ToTitleCase(name.ToLowerInvariant());
    internal static string Clock(float seconds)=>$"{(int)seconds/60:00}:{(int)seconds%60:00}";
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

    private void Card(Rect2 r,bool selected)=>RoundBox(r,selected?UiKit.Selected:_panel,selected?_mint:null,2,12);

    private void FilterChip(Rect2 r,string label,bool selected,string icon="")
    {
        RoundBox(r,selected?_mint:_panel,selected?null:_edge,radius:15);
        var ink=selected?UiKit.Ink:_paper;
        if(icon!="")Symbol(icon,r.Position.X+14,r.Position.Y+8,14,ink);
        TextCentered(label,r.GetCenter().X+(icon!=""?10:0),r.Position.Y+20,13,ink);
    }

    // Round arrows with a dot per page between them.
    private void Pager(Rect2 previous,Rect2 next,int page,int pages)
    {
        foreach(var (r,icon,enabled) in new[]{(previous,"chevron-left",page>0),(next,"chevron-right",page<pages-1)})
        {
            var centre=r.GetCenter();
            DrawCircle(centre,r.Size.X/2,_panel,true,-1,true);
            DrawArc(centre,r.Size.X/2,0,Mathf.Tau,40,enabled?_edge:new Color(_edge,.4f),1,true);
            Symbol(icon,centre.X-10,centre.Y-10,20,enabled?_paper:new Color(_muted,.3f));
        }
        float x=(previous.End.X+next.Position.X-(pages*17+13))/2,y=previous.GetCenter().Y-4.5f;
        for(int i=0;i<pages;i++)
        {
            float width=i==page?22:9;
            DrawStyleBox(UiKit.Box(i==page?_mint:Pending,4),new(x,y,width,9));
            x+=width+8;
        }
    }

    // The route map texture as a whole, centred and scaled to the screen's width.
    private Rect2 BackdropArea()
    {
        float height=1440*_routeArea.Size.Y/_routeArea.Size.X;
        return new(0,(900-height)/2,1440,height);
    }

    private void DrawMapBackdrop(float strength=.14f)
    {
        DrawRect(new(0,0,1440,900),new Color("122e30"));
        DrawTextureRect(_routeMap.GetTexture(),BackdropArea(),false,new Color(1,1,1,strength));
    }

    // Behind the menus: the road map until the world exists, then the world itself, dimmed.
    private void DrawBackdrop()
    {
        if(Game.Bus==null){DrawMapBackdrop();DrawRect(new(0,0,1440,900),new Color(UiKit.Dim,.5f));}
        else DrawRect(new(0,0,1440,900),UiKit.Dim);
    }

    // The main page shades only its left side. Before the world exists the chosen route stands in for key art.
    private void DrawMainBackdrop()
    {
        if(Game.Bus==null){DrawMapBackdrop(0);DrawRouteArt(this,BackdropArea(),.45f);}
        var shade=new Color(UiKit.Dim,.96f);var clear=new Color(UiKit.Dim,0);
        DrawPolygon(new[]{Vector2.Zero,new(1000,0),new(1000,900),new(0,900)},new[]{shade,clear,clear,shade});
    }

    // The chosen route on the road map, cropped to fill the area. It stands in for key art.
    internal void DrawRouteArt(CanvasItem canvas,Rect2 area,float strength=1)
    {
        var size=_routeArea.Size; // the frame the texture was fitted to
        float scale=Mathf.Max(area.Size.X/size.X,area.Size.Y/size.Y);
        var shown=new Rect2(area.GetCenter()-size*scale/2,size*scale);
        canvas.DrawTextureRect(_routeMap.GetTexture(),shown,false,new Color(1,1,1,strength));
        var route=Game.Route;
        var line=route.Path.Points.Select(p=>shown.Position+(Flat(p)-_routeBounds.Position)*(shown.Size.X/_routeBounds.Size.X)).ToArray();
        canvas.DrawPolyline(line,new Color(route.Color,strength),6,true);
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

    // The route's map with numbered pins for the listed stops.
    private void DrawRouteMapBox(ServiceRoute route,Rect2 area,int first,int count)
    {
        FitRouteMap(route,area);
        DrawRect(area,new Color("0b181a"));
        DrawTextureRect(_routeMap.GetTexture(),area,false);
        DrawRouteOverlay(route,first,count);
        RoundBox(new(area.End.X-40,area.Position.Y+7,32,21),new Color("0b181a"),radius:4); // roads run under the mark
        Text("N ↑",area.End.X-34,area.Position.Y+22,13,_mint);
    }

    // The route's card with its stops as a line diagram, the stop routine, camera and Drive, beside the map.
    private void DrawBriefing(ServiceRoute route)
    {
        DrawBackdrop();
        DrawHeader("Briefing");
        DrawStyleBox(UiKit.Box(_panel),new(60,112,520,560));
        NumberBlock(new(60,112,88,86),route.Color,route.Number,36,roundBottom:false);
        TextFit(route.Circular?route.Destination+" ↻":route.Destination,166,151,400,22);
        float x=166;
        foreach(var (icon,text) in new[]{("ruler",$"{route.Length/1000:0.0} km"),("signpost",$"{route.StopCount} stops")})
        {
            Symbol(icon,x,168,18,_mint);
            Text(text,x+25,182,15);
            x+=49+TextWidth(text,15);
        }
        int first=Game.StopPage*Main.StopsPerPage,pages=Main.Pages(route.Stops.Count,Main.StopsPerPage);
        int last=Math.Min(first+Main.StopsPerPage,route.Stops.Count)-1;
        if(last>first)DrawLine(new(104,232),new(104,232+(last-first)*36),route.Color,4);
        for(int i=first;i<=last;i++)
        {
            var stop=route.Stops[i];float y=232+(i-first)*36;
            DrawCircle(new(104,y),14,UiKit.Ink,true,-1,true);
            DrawCircle(new(104,y),12,i==0?_mint:_paper,true,-1,true);
            BoldCentered($"{i+1}",104,y+4,12,UiKit.Ink);
            string name=Elide(stop.Name,420,16);
            Text(name,134,y+6,16);
            float after=146+TextWidth(name,16);
            if(after<520)Text(Elide(stop.Chinese,564-after,12),after,y+6,12,new Color("8fa29b"));
        }
        if(pages>1)Pager(PreviousBriefingStops,NextBriefingStops,Game.StopPage,pages);
        DrawSteps();
        foreach(var (rect,icon,label,chosen) in new[]{(ChaseButton,"video","Chase",!Game.StartInCab),(CabButton,"armchair","Cab",Game.StartInCab)})
        {
            RoundBox(rect,_panel,chosen?_mint:_edge,2,12);
            float left=rect.GetCenter().X-(26+TextWidth(label,15))/2;
            Symbol(icon,left,rect.GetCenter().Y-9,18,chosen?_mint:_paper);
            Text(label,left+26,rect.GetCenter().Y+5,15,chosen?_mint:_paper);
        }
        DrawStyleBox(UiKit.Box(_mint,14),StartButton);
        ActionLabel(StartButton,"play","Drive");
        DrawStyleBox(UiKit.Box(_panel),new(620,112,760,728));
        DrawRouteMapBox(route,BriefingMapArea,first,last-first+1);
    }

    // Stop in the bay, open, close and go, as three pictures.
    private void DrawSteps()
    {
        DrawStyleBox(UiKit.Box(_panel),new(60,688,520,82));
        foreach(var (icon,key,text,middle) in new[]{("circle-parking","","Stop in bay",121f),("door-open","E","open",311f),("door-closed","E","close, go",510f)})
        {
            Symbol(icon,middle-14,698,28,_mint);
            float width=TextWidth(text,13),left=middle-(width+(key==""?0:30))/2;
            if(key!=""){KeyCap(key,new(left,736,24,22));left+=30;}
            Text(text,left,752,13,key==""?_muted:_paper);
        }
        foreach(float chevron in new[]{216f,406f})Symbol("chevron-right",chevron-9,720,18,new Color(_muted,.6f));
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
}
