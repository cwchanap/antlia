using Godot;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

public partial class Hud
{
    private static readonly Rect2 RouteMapArea=new(640,116,724,540);
    private SubViewport _routeMap=null!;
    private Rect2 _routeBounds=new(-1000,-1200,2000,1500);
    private float RouteScale=>RouteMapArea.Size.X/_routeBounds.Size.X;
    public Rect2 StartButton=>new(60,764,520,52);
    public Rect2 RouteCard(int i)=>new(60,190+i*124,520,108);
    internal Rect2 PlaceButton(int i)=>new(640+i%4*182,582+i/4*56,174,47);
    public Vector2 Virtual(Vector2 p)=>p*new Vector2(1440,900)/GetViewportRect().Size;
    private static string TitleCase(string name)=>CultureInfo.InvariantCulture.TextInfo.ToTitleCase(name.ToLowerInvariant());
    private static string Clock(float seconds)=>$"{(int)seconds/60:00}:{(int)seconds%60:00}";
    private Vector2 MapPoint(Vector3 p)=>RouteMapArea.Position+(new Vector2(p.X,p.Z)-_routeBounds.Position)*RouteScale;

    private void RefreshRouteMap()=>RenderMapOnce(_routeMap,canvas=>
        {
            var colors=new[]{new Color("72a9aa"),new Color("526e67"),new Color("d4b26e"),new Color("7ed8dc")};
            var widths=new[]{1.8f,2.2f,1.6f,2.6f};
            var pixels=(Vector2)_routeMap.Size/RouteMapArea.Size;
            float scale=RouteScale*pixels.X;
            canvas.DrawSetTransform(-_routeBounds.Position*scale,0,Vector2.One*scale);
            var batches=BuildRouteMapGeometry(_routeBounds,_routeMap.Size);
            for(int i=0;i<batches.Length;i++)if(batches[i].Points.Length>1)
                canvas.DrawMultiline(batches[i].Points,colors[i],widths[i]*pixels.X/scale,true);
        });

    private static Rect2 RouteMapBounds(ServiceRoute route)
    {
        var points=route.Path.Points;
        var low=new Vector2(points.Min(p=>p.X),points.Min(p=>p.Z));var high=new Vector2(points.Max(p=>p.X),points.Max(p=>p.Z));
        float aspect=RouteMapArea.Size.X/RouteMapArea.Size.Y;
        float width=Mathf.Max(1600,Mathf.Max(high.X-low.X,(high.Y-low.Y)*aspect)*1.3f);
        var size=new Vector2(width,width/aspect);
        return new((low+high)/2-size/2,size);
    }

    private MapGeometryBatch[] BuildRouteMapGeometry(Rect2 bounds,Vector2I size,Vector2? mapSize=null)
    {
        EnsureRawMapLines();
        var scale=mapSize.HasValue?(Vector2)size/bounds.Size:Vector2.One*(size.X/bounds.Size.X);
        float pixelsPerUnit=size.X/(mapSize??RouteMapArea.Size).X;
        var presentation=MapPresentationScale;
        var widths=new[]{1.8f,2.2f,1.6f,2.6f};
        return _rawMapLines.Select((lines,i)=>BuildMapGeometry(lines,scale,bounds.Position*scale,(Vector2)size,widths[i]*pixelsPerUnit,presentation)).ToArray();
    }

    public void ShowRouteMap(ServiceRoute route)
    {
        var bounds=RouteMapBounds(route);
        if(_routeBounds==bounds)return;
        _routeBounds=bounds;
        RefreshRouteMap();
    }

    private void Card(Rect2 r,bool selected,Color? fill=null)
    {
        var style=new StyleBoxFlat {BgColor=fill??(selected?new Color(.07f,.15f,.15f,.97f):_panel),CornerRadiusTopLeft=5,CornerRadiusTopRight=5,
            CornerRadiusBottomLeft=5,CornerRadiusBottomRight=5,BorderColor=_mint,BorderWidthLeft=selected?2:0,BorderWidthTop=selected?2:0,
            BorderWidthRight=selected?2:0,BorderWidthBottom=selected?2:0};
        DrawStyleBox(style,r);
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

    private void DrawRouteSelect()
    {
        var route=Game.Route;
        if(Game.Bus==null)DrawMapBackdrop();
        else DrawRect(new(0,0,1440,900),new Color(.03f,.08f,.08f,.5f));
        Text("ANTILA  /  BUS DRIVING",60,62,14,_mint);
        Text(Game.Briefing?"Route briefing":"Choose a drive",60,110,36);
        Text(Game.Briefing?"Check the stops, pick a camera, then start.":"Run a scheduled service or explore Hong Kong at your own pace.",60,144,16,_muted);
        if(Game.Briefing)DrawBriefing(route);
        else
        {
            for(int i=0;i<Game.Routes.Count;i++)
            {
                var r=RouteCard(i);var card=Game.Routes[i];
                Card(r,!Game.ChoosingFreeDrive && i==Game.RouteIndex);
                DrawRect(new(r.Position,new(76,r.Size.Y)),card.Color);
                Text(card.Number,r.Position.X+12,r.Position.Y+67,34);
                Text(card.Name,r.Position.X+96,r.Position.Y+34,20);
                Text($"{i+1}",r.End.X-26,r.Position.Y+32,14,_muted);
                Text(card.Chinese,r.Position.X+96,r.Position.Y+57,14,_muted);
                Text($"{card.Path.Length/1000:0.00} km   •   {card.Stops.Count} stops   •   {card.Difficulty}",r.Position.X+96,r.Position.Y+80,13,_mint);
                Text(card.Summary,r.Position.X+96,r.Position.Y+99,12,_muted);
            }
            var free=RouteCard(Game.Routes.Count);
            Card(free,Game.ChoosingFreeDrive);
            DrawRect(new(free.Position,new(76,free.Size.Y)),new Color("29695e"));
            DrawCompass(free.Position+new Vector2(38,54),-.53f,22);
            Text("Free drive",156,free.Position.Y+35,21);
            Text("SPACE",518,free.Position.Y+32,12,_mint);
            Text("Choose a starting point and drive anywhere.",156,free.Position.Y+62,15);
            Text("Any vehicle  •  no timetable or scoring",156,free.Position.Y+86,13,_mint);
            if(Game.ChoosingFreeDrive)
            {
                DrawRect(StartButton,_mint);
                Text($"ENTER    Start free drive in a {Game.Vehicle.Name.ToLowerInvariant()}",80,798,19,new Color("12201f"));
            }
            else
            {
                Text("GUIDED DRIVES",60,712,13,_mint);
                Text("T  Cross-Harbour     F  Kai Tak     ,  Sun Tin Wai",60,740,15);
                Text("Shift+1–4   Tseung Kwan O & Hang Hau     Shift+5–9   Sha Tin",60,768,15);
                Text("Shift+M   Regional overview while driving",60,796,14,_muted);
            }
        }
        Panel(620,64,760,756);
        if(Game.ChoosingFreeDrive)DrawPlacePicker();
        else DrawServicePreview(route);
        Panel(60,836,1320,40);
        Text(Game.Briefing?"ENTER  Start driving        C  Camera        ESC  Back to routes        V  Sound":
            Game.ChoosingFreeDrive?"← / →  Starting point        [ / ]  Vehicle        ENTER  Start free drive        ↑ / ↓  Change mode        ESC  Back":
            $"↑ / ↓  Choose        1–{Game.Routes.Count}  Service        SPACE  Free drive        ENTER  Briefing        V  "+(AudioServer.IsBusMute(0)?"Unmute":"Sound"),80,862,13,_paper);
        Text(DataCredit,31,889,9,_muted);
    }

    private void DrawPlacePicker()
    {
        var (position,heading)=Game.FreeDrivePose;
        Text("STARTING POINT",640,102,14,_mint);
        Text(Game.FreeDrivePlaces[Game.FreeDrivePlace],640,145,29);
        if(Game.FreeDriveCircuitKey is {} key)
            Text($"{key} or Shift+{1+(key-Key.F1)}   Guided circuit",1120,141,15,_mint);
        var area=new Rect2(640,160,720,300);
        DrawGpsSurface(new(area,Flat(position),.72f,0,area.GetCenter()),position,heading,true);
        DrawVehiclePicker();
        for(int i=0;i<Game.FreeDrivePlaces.Count;i++)
        {
            var r=PlaceButton(i);
            bool selected=i==Game.FreeDrivePlace;
            Card(r,selected);
            DrawCircle(r.Position+new Vector2(15,23),5,selected?_mint:new Color("516c67"));
            Text(Game.FreeDrivePlaces[i],r.Position.X+29,r.Position.Y+29,15,selected?_mint:_paper);
        }
    }

    private void DrawServicePreview(ServiceRoute route)
    {
        Text($"{route.Number}   {route.Name}",640,98,18);
        SizeRouteMap();
        DrawRect(RouteMapArea,new Color(.03f,.07f,.07f,.9f));
        DrawTextureRect(_routeMap.GetTexture(),RouteMapArea,false);
        DrawRouteOverlay(route);
        Text("N ↑",RouteMapArea.End.X-34,RouteMapArea.Position.Y+22,13,_mint);
        Text($"STOPS   •   {route.Path.Length/1000:0.00} km   •   {route.TotalPassengers} passengers waiting",640,690,12,_mint);
        for(int i=0;i<route.Stops.Count;i++)
            Text($"{i+1}   {route.Stops[i].Name}",640+(i%2)*362,718+(i/2)*24,14,i==route.Stops.Count-1?_paper:_muted);
    }

    private void DrawBriefing(ServiceRoute route)
    {
        Card(new(60,190,520,560),false);
        DrawRect(new(60,190,76,84),route.Color);
        Text(route.Number,72,249,34);
        Text(route.Name,156,226,20);
        Text(route.Chinese,156,252,14,_muted);
        Text($"{route.Path.Length/1000:0.00} km   •   {route.Stops.Count} stops   •   {route.Difficulty}",80,304,14,_mint);
        Text("STOPS IN ORDER",80,340,12,_mint);
        for(int i=0;i<route.Stops.Count;i++)
        {
            var stop=route.Stops[i];float y=368+i*26;
            Text($"{i+1}",84,y,14,_mint);
            Text(stop.Name+"   "+stop.Chinese,110,y,15,i==route.Stops.Count-1?_paper:_muted);
            Text($"{stop.Distance-route.Start:0} m",490,y,13,_muted);
        }
        Text("CAMERA",80,600,12,_mint);
        Text(Game.BriefingCab?"C   Right-hand cab":"C   Chase camera",80,626,16);
        Text("Stop in the green bay, align with the kerb and press E.",80,666,13,_muted);
        Text("Close the doors before you pull away. The last stop ends the trip.",80,688,13,_muted);
        Text("ESC   Back to routes",80,726,13,_muted);
        DrawRect(StartButton,_mint);
        Text("ENTER   Start driving",StartButton.Position.X+20,StartButton.Position.Y+34,19,new Color("12201f"));
    }

    private void SizeRouteMap()
    {
        var pixels=(Vector2I)(RouteMapArea.Size*GetViewportRect().Size/new Vector2(1440,900)).Ceil();
        if(_routeMap.Size==pixels)return;
        _routeMap.Size=pixels;RefreshRouteMap();
    }

    // Reuse the route selector's fitted map. Keep the bus at its true position and
    // move a covered stop number to a short leader while a bus is in the bay.
    private void DrawServiceGuide(float distance)
    {
        var route=Game.Route;
        var area=new Rect2(135,190,RouteMapArea.Size.X,RouteMapArea.Size.Y);
        Vector2 Project(Vector3 p)=>MapPoint(p)-RouteMapArea.Position+area.Position;
        SizeRouteMap();
        DrawRect(new(0,0,1440,900),new Color(.03f,.08f,.08f,.78f));
        Panel(ExpandedMapPanel.Position.X,ExpandedMapPanel.Position.Y,ExpandedMapPanel.Size.X,ExpandedMapPanel.Size.Y);
        Text($"{route.Number}   {route.Name}",135,147,24);
        Text("M / ESC  Close map • Driving paused",995,146,15,_muted);
        Text("Enter  Local map     Shift+M  Overview",995,169,13,_mint);
        DrawRect(area,new Color("0b181a"));
        DrawTextureRect(_routeMap.GetTexture(),area,false,new Color(.58f,.65f,.66f));
        Text("N ↑",area.End.X-34,area.Position.Y+23,13,_mint);
        var line=route.Path.Points.Select(Project).ToArray();
        DrawPolyline(line,_panel,9,true);DrawPolyline(line,route.Color,5,true);
        int reached=route.Path.Along.FindLastIndex(a=>a<distance);
        if(reached>0)DrawPolyline(line[..(reached+1)],_mint,3,true);
        var vehicle=Project(Game.Bus.GlobalPosition);
        Text("STOPS   /   "+route.Number,903,219,14,_mint);
        var pins=route.Stops.Select(stop=>Project(route.Path.At(stop.Distance))).ToArray();
        for(int i=0;i<pins.Length;i++)
        {
            var p=pins[i];
            if(area.HasPoint(vehicle) && p.DistanceTo(vehicle)<21)
            {
                var spot=new[]{Vector2.Right,Vector2.Left,Vector2.Up,Vector2.Down}.Select(v=>p+v*38)
                    .Where(q=>area.Grow(-14).HasPoint(q)).MaxBy(q=>Mathf.Min(q.DistanceTo(vehicle),pins.Min(other=>other.DistanceTo(q))));
                DrawLine(p,spot,_paper,1.5f,true);p=spot;
            }
            string number=(i+1).ToString();
            Color color=IsNextStop(i)?new Color("ffd084"):i<Game.StopIndex?_mint:_paper;
            DrawCircle(p,11,_panel);DrawCircle(p,9,color);
            DrawString(_font,p+new Vector2(-3.5f,4),number,HorizontalAlignment.Left,-1,12,_panel);
            Text($"{number}     {route.Stops[i].Name}",903,262+i*44,17,color);
            if(IsNextStop(i))Text("NEXT",1244,262+i*44,12,color);
        }
        if(area.HasPoint(vehicle))DrawMapBus(vehicle);
        else Text("Outside route view • Enter for local map",903,675,14,_muted);
        Text($"{route.Path.Length/1000:0.00} km    •    {route.Stops.Count} stops",903,711,14,_muted);
    }

    internal void CheckServiceMarkerSpacing(ServiceRoute route)
    {
        var bounds=RouteMapBounds(route);float scale=RouteMapArea.Size.X/bounds.Size.X;
        var pins=route.Stops.Select(s=>Flat(route.Path.At(s.Distance))).ToArray();
        float minimum=float.MaxValue;
        for(int i=0;i<pins.Length;i++)
        for(int j=0;j<i;j++)minimum=Mathf.Min(minimum,pins[i].DistanceTo(pins[j])*scale);
        if(minimum<22 || minimum/scale*MapTransform(true).Scale<4)
            throw new Exception($"{route.Number} stop markers overlap on a driving map");
        GD.Print($"ANTILA_SERVICE_PINS_OK: {route.Number} minimum separation {minimum:0.0} px");
    }

    private void DrawRouteOverlay(ServiceRoute route)
    {
        var line=route.Path.Points.Select(MapPoint).ToArray();
        DrawPolyline(line,new Color(0,0,0,.5f),9,true);
        DrawPolyline(line,route.Color,5,true);
        DrawCircle(line[0],6,_paper);
        for(int i=0;i<route.Stops.Count;i++)
        {
            var p=MapPoint(route.Path.At(route.Stops[i].Distance));
            DrawCircle(p,10,_panel);DrawCircle(p,8,i==route.Stops.Count-1?_mint:_paper);
            string label=$"{i+1}";
            DrawString(_font,p+new Vector2(-_font.GetStringSize(label,HorizontalAlignment.Left,-1,11).X/2,4),label,HorizontalAlignment.Left,-1,11,new Color("12201f"));
        }
        var end=MapPoint(route.Path.At(route.Stops[^1].Distance));
        Text(route.Stops[^1].Name.ToUpper(),end.X+14,end.Y-10,12,_paper);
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
        Text(Game.Abandoned?$"{route.Number} stopped short of the terminus.":$"Welcome to {route.Stops[^1].Name}.",405,182,30);
        Text($"{route.Number}   {route.Name}",405,214,16,_muted);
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
        foreach(var (label,x) in new[]{("STOP",405f),("ARRIVED",720f),("BAY",830f),("BOARDED",930f)})Text(label,x,576,12,_mint);
        for(int j=0;j<Game.StopLog.Count && j<9;j++)
        {
            var stop=Game.StopLog[j];float y=604+j*25;
            Text($"{j+1}   {stop.Name}",405,y,14,stop.Missed?_muted:_paper);
            if(stop.Missed){Text("missed",720,y,14,new Color("f2b16c"));continue;}
            Text(Clock(stop.Time),720,y,14,_paper);
            Text($"{stop.Offset:0.0} m",830,y,14,_paper);
            Text($"{stop.Boarded}",930,y,14,_paper);
        }
        Text("R   Drive again",405,842,18,_mint);
        Text("ENTER   Choose another route",620,842,18,_mint);
    }
}
