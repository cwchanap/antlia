using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class Hud
{
    private const float LocalScale=.72f;
    private static readonly Rect2 LocalArea=new(108,183,1224,526);
    private static readonly Rect2 CornerArea=new(1102,602,296,220);
    private static readonly Rect2 ZoomOutButton=new(927,121,45,42),ZoomInButton=new(979,121,45,42),
        LocateButton=new(1036,121,135,42),CloseButton=new(1183,121,149,42);
    private static readonly Color GpsInk=new("102223"),GpsGold=new("ffca6c");
    private static readonly string[] Bearings={"N","NE","E","SE","S","SW","W","NW"};
    private bool _showGuide,_dragMap;
    private Vector2? _panCentre;
    private float _localScale=LocalScale;

    private readonly record struct GpsView(Rect2 Area,Vector2 Centre,float Scale,float Turn,Vector2 Anchor)
    {
        public Vector2 Project(Vector2 p)=>Anchor+(p-Centre).Rotated(Turn)*Scale;
        public Vector2 World(Vector2 p)=>Centre+((p-Anchor)/Scale).Rotated(-Turn);
    }

    private GpsView NavigationView(bool expanded)
    {
        var at=Flat(Game.Bus.GlobalPosition);
        if(expanded)return new(LocalArea,_panCentre??at,_localScale,0,LocalArea.GetCenter());
        // Keep the arrow facing up and reserve more of the display for the road ahead.
        return new(CornerArea,at,.88f,Game.Bus.Rotation.Y,CornerArea.GetCenter()+new Vector2(0,32));
    }

    internal void ResetLocalMap()
    {
        _showGuide=_dragMap=false;
        _localScale=LocalScale;
        _panCentre=null;
    }

    private void Pan(Vector2 pixels)
    {
        var view=NavigationView(true);
        _panCentre=(view.Centre+pixels/view.Scale).Clamp(Game.HarbourBounds.Position,Game.HarbourBounds.End);
    }

    private void Zoom(int direction,Vector2 focus)
    {
        var view=NavigationView(true);
        float next=Mathf.Clamp(_localScale*Mathf.Pow(1.35f,direction),.24f,2.8f);
        if(next==_localScale)return;
        // Keep the same road under the pointer while zooming.
        _localScale=next;
        _panCentre=(view.World(focus)-(focus-view.Anchor)/next).Clamp(Game.HarbourBounds.Position,Game.HarbourBounds.End);
    }

    internal bool HandleMapInput(InputEvent e)
    {
        if(e.IsActionPressed("confirm") && !Game.Roaming)
        {
            _dragMap=false;_showGuide=!_showGuide;
            if(_showGuide && Game.ActiveFreeDriveGuide is {} guide)PrepareFreeDriveGuide(guide);
            return true;
        }
        if(_showGuide)return false;
        if(e is InputEventKey {Pressed:true} key)
        {
            switch(key.Keycode)
            {
                case Key.Left:Pan(Vector2.Left*96);break;
                case Key.Right:Pan(Vector2.Right*96);break;
                case Key.Up:Pan(Vector2.Up*96);break;
                case Key.Down:Pan(Vector2.Down*96);break;
                case Key.Equal:case Key.Plus:case Key.KpAdd:Zoom(1,LocalArea.GetCenter());break;
                case Key.Minus:case Key.KpSubtract:Zoom(-1,LocalArea.GetCenter());break;
                case Key.Home:_panCentre=null;break;
                default:return false;
            }
            return true;
        }
        if(e is InputEventMouseMotion motion && _dragMap)
        {
            if((motion.ButtonMask&MouseButtonMask.Left)==0)_dragMap=false;
            else Pan(-Virtual(motion.Relative));
            return true;
        }
        if(e is not InputEventMouseButton mouse)return false;
        var at=Virtual(mouse.Position);
        if(mouse.ButtonIndex==MouseButton.Left)
        {
            _dragMap=mouse.Pressed && LocalArea.HasPoint(at);
            if(!mouse.Pressed)return true;
            if(LocateButton.HasPoint(at))_panCentre=null;
            if(ZoomInButton.HasPoint(at))Zoom(1,LocalArea.GetCenter());
            if(ZoomOutButton.HasPoint(at))Zoom(-1,LocalArea.GetCenter());
            if(CloseButton.HasPoint(at))Game.CloseMap();
            return true;
        }
        if(mouse.Pressed && LocalArea.HasPoint(at) && mouse.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
        {
            Zoom(mouse.ButtonIndex==MouseButton.WheelUp?1:-1,at);
            return true;
        }
        return false;
    }

    private void DrawNavigation(string street,bool expanded)
    {
        var view=NavigationView(expanded);
        var bus=Game.Bus;
        if(expanded)
        {
            DrawRect(new(0,0,1440,900),new Color(.03f,.08f,.08f,.78f));
            Panel(80,94,1280,710);
            Text("LOCAL MAP    /    DRIVING PAUSED",108,129,13,_mint);
            DrawString(_font,new(108,162),TitleCase(street),HorizontalAlignment.Left,785,25,_paper);
            void Button(Rect2 area,string label)
            {
                DrawRect(area,new Color("254443"));
                DrawString(_font,area.Position+new Vector2(0,27),label,HorizontalAlignment.Center,area.Size.X,16,_paper);
            }
            Button(ZoomOutButton,"−");Button(ZoomInButton,"+");Button(LocateButton,"Recenter");Button(CloseButton,"M    Close");
            Text("Drag or arrows   Pan       Wheel or + / −   Zoom       Home   Recenter       Shift+M   Overview",108,779,15,_muted);
            if(!Game.Roaming)Text("ENTER    Route guide",1158,779,15,_mint);
            if(Game.ActiveFreeDriveGuide is {} guide)
            {
                Text(guide.Title,108,742,16,_paper);
                Text(guide.Return.Length>1?"Outward  /  dashed return":"Guided drive",1090,742,14,_mint);
            }
            else if(MapShowsService)
            {
                string status=Game.Complete?(Game.Abandoned?"Service ended":"Service complete"):
                    "Next stop    "+Game.Route.Stops[Game.StopIndex].Name;
                Text($"{Game.Route.Number}   /   {status}",108,742,16,_mint);
            }
            else Text("Free drive    /    No assigned route",108,742,16,_mint);
        }
        else
        {
            Panel(1090,553,320,314);
            DrawString(_font,new(1106,585),TitleCase(street),HorizontalAlignment.Left,288,17,_paper);
            Text("M   Local map",1106,850,14,_mint);
            string bearing=Bearings[Mathf.PosMod(Mathf.RoundToInt(-bus.Rotation.Y*4/Mathf.Pi),8)];
            Text("HEADING   "+bearing,1286,850,12,_muted);
        }
        DrawGpsSurface(view,bus.GlobalPosition,bus.Rotation.Y,false);
    }

    // The overview can be drawn once. The GPS changes every frame, so retain
    // nearby roads until the view moves out of a padded neighbourhood.
    private sealed record GpsRoad(Vector2[] Points,Rect2 Bounds,string Name,int Layer);
    private readonly List<GpsRoad> _gpsRoads=new(),_nearbyRoads=new();
    private Rect2 _nearbyBounds;
    private readonly List<Vector2>[] _gpsStrokes={new(),new(),new(),new(),new()};
    private void IndexGpsLine(Vector2[] line,string name,int layer)
    {
        if(line.Length<2)return;
        var bounds=new Rect2(line[0],Vector2.Zero);
        foreach(var p in line)bounds=bounds.Expand(p);
        if(name is "-99" or "<Null>" or "&lt;Null&gt;")name="";
        _gpsRoads.Add(new(line,bounds.Grow(1),name,layer));
    }

    private void SelectGpsRoads(GpsView view)
    {
        var area=view.Area;
        var rect=new Rect2(view.World(area.Position),Vector2.Zero)
            .Expand(view.World(area.End)).Expand(view.World(new(area.End.X,area.Position.Y)))
            .Expand(view.World(new(area.Position.X,area.End.Y))).Grow(8/view.Scale);
        if(_nearbyBounds.Encloses(rect) && _nearbyBounds.Size.X<rect.Size.X*4)return;
        _nearbyBounds=rect.Grow(140);
        _nearbyRoads.Clear();
        foreach(var road in _gpsRoads)if(road.Bounds.Intersects(_nearbyBounds))_nearbyRoads.Add(road);
    }

    // Clip the actual crossing, including lines with both endpoints off screen.
    private static bool ClipGps(Rect2 area,ref Vector2 a,ref Vector2 b)
    {
        if(!SegmentBoundsIntersect(a,b,area))return false;
        if(area.HasPoint(a) && area.HasPoint(b))return true;
        var delta=b-a;
        float lo=0,hi=1;
        for(int axis=0;axis<2;axis++)
        {
            if(delta[axis]==0)continue;
            float t0=(area.Position[axis]-a[axis])/delta[axis],t1=(area.End[axis]-a[axis])/delta[axis];
            lo=Mathf.Max(lo,Mathf.Min(t0,t1));hi=Mathf.Min(hi,Mathf.Max(t0,t1));
        }
        if(hi<=lo)return false;
        b=a+hi*delta;a+=lo*delta;
        return true;
    }

    // Dash lengths stay legible through zoom changes and across short source segments.
    private static void AddGpsDash(List<Vector2> stroke,Vector2 a,Vector2 b,ref float phase)
    {
        float length=a.DistanceTo(b);
        if(length==0)return;
        for(float t=-phase;t<length;t+=16)
        {
            if(t+9<=0)continue;
            stroke.Add(a.Lerp(b,Mathf.Max(0,t)/length));
            stroke.Add(a.Lerp(b,Mathf.Min(t+9,length)/length));
        }
        phase=(phase+length)%16;
    }

    private void DrawGpsSurface(GpsView view,Vector3 position,float yaw,bool preview)
    {
        var area=view.Area;
        bool mini=area==CornerArea;
        var vehicle=view.Project(Flat(position));
        DrawRect(area,new Color("132b2c"));
        SelectGpsRoads(view);
        foreach(var list in _gpsStrokes)list.Clear();
        var names=new List<(Vector2 Point,string Name)>();
        var clip=area.Grow(-3);
        foreach(var road in _nearbyRoads)
        {
            var line=road.Points;
            var previous=view.Project(line[0]);
            var stroke=_gpsStrokes[road.Layer];
            float length=0,phase=0;
            Vector2 label=default;
            for(int i=1;i<line.Length;i++)
            {
                var point=view.Project(line[i]);
                var a=previous;var b=point;previous=point;
                if(!ClipGps(clip,ref a,ref b))continue;
                if(road.Layer==3)AddGpsDash(stroke,a,b,ref phase);
                else {stroke.Add(a);stroke.Add(b);}
                if(road.Name.Length==0)continue;
                // Only label cross streets in the small heading-up view.
                if(mini && Mathf.Abs(b.X-a.X)<Mathf.Abs(b.Y-a.Y)*1.5f)continue;
                float step=a.DistanceTo(b);
                if(length<50 && length+step>=50)label=a.Lerp(b,(50-length)/step);
                length+=step;
            }
            if(length>=65)names.Add((label,road.Name));
        }
        void Stroke(int layer,Color color,float width)
        {
            if(_gpsStrokes[layer].Count>0)DrawMultiline(_gpsStrokes[layer].ToArray(),color,width,true);
        }
        float weight=Mathf.Clamp(view.Scale,.5f,1.5f);
        Stroke(0,new("4c9eb2"),2.5f);
        Stroke(1,new("476665"),3*weight);
        Stroke(2,new("75908b"),4.5f*weight);
        Stroke(3,new("6ad3df"),3.5f*weight);
        Stroke(4,new("bea67a"),6*weight);
        var occupied=new List<Rect2>{new(vehicle-new Vector2(32,32),new Vector2(64,64)),
            new(area.End-new Vector2(165,50),new Vector2(165,50)),new(area.Position+new Vector2(area.Size.X-70,0),new Vector2(70,70))};
        if(!preview)DrawGpsRoute(view,vehicle,occupied);
        DrawStreetLabels(area,names,occupied);
        if(area.Grow(-16).HasPoint(vehicle))
        {
            DrawCircle(vehicle,23,new Color(1,.78f,.38f,.18f));
            DrawCircle(vehicle,17,GpsInk);
            DrawArc(vehicle,16,0,Mathf.Tau,48,_paper,1.6f,true);
            DrawCompass(vehicle,view.Turn-yaw,13);
        }
        var north=new Vector2(area.End.X-25,area.Position.Y+25);
        DrawCircle(north,19,GpsInk);
        var tip=Vector2.Up.Rotated(view.Turn);
        DrawLine(north+tip*9,north+tip*16,_mint,3,true);
        Text("N",north.X-5,north.Y+5,13,_paper);
        int metres=view.Scale<.4f?200:view.Scale<.8f?100:view.Scale<1.8f?50:25;
        var end=area.End-new Vector2(15,13);
        var start=end-Vector2.Right*metres*view.Scale;
        DrawRect(new(start-new Vector2(7,25),end-start+new Vector2(14,31)),new Color(GpsInk,.9f));
        DrawPolyline(new[]{start+Vector2.Up*5,start,end,end+Vector2.Up*5},_paper,1.5f,true);
        Text(metres+" m",start.X,start.Y-9,11,_paper);
        DrawRect(area,new Color("476461"),false,1);
    }

    private void DrawCompass(Vector2 point,float rotation,float size)
    {
        var direction=Vector2.Up.Rotated(rotation)*size;
        var wing=direction.Orthogonal()*.73f;
        DrawColoredPolygon(new[]{point+direction,point-direction*.77f+wing,point-direction*.4f,point-direction*.77f-wing},GpsGold);
    }

    private ServiceRoute? _gpsService;
    private Vector3[] _gpsLane=Array.Empty<Vector3>();

    private void DrawGpsRoute(GpsView view,Vector2 vehicle,List<Rect2> occupied)
    {
        var clip=view.Area.Grow(-4);
        void Trace(IReadOnlyList<Vector3> line,Color color,bool dashed=false)
        {
            if(line.Count<2)return;
            var stroke=new List<Vector2>();
            var previous=view.Project(Flat(line[0]));
            float phase=0;
            for(int i=1;i<line.Count;i++)
            {
                var next=view.Project(Flat(line[i]));
                var a=previous;var b=next;previous=next;
                if(!ClipGps(clip,ref a,ref b))continue;
                occupied.Add(new Rect2(a,Vector2.Zero).Expand(b).Grow(4));
                if(dashed)AddGpsDash(stroke,a,b,ref phase);
                else {stroke.Add(a);stroke.Add(b);}
            }
            if(stroke.Count==0)return;
            var pairs=stroke.ToArray();
            DrawMultiline(pairs,GpsInk,dashed?5:8,true);
            DrawMultiline(pairs,color,dashed?3:5,true);
        }
        if(Game.ActiveFreeDriveGuide is {} guide)
        {
            Trace(guide.Outward,_mint);
            Trace(guide.Return,FreeDriveReturnColor,true);
            if(guide.Branch!=null)Trace(guide.Branch.Points,FreeDriveBranchColor,true);
        }
        if(!MapShowsService)return;
        var route=Game.Route;
        // Trace the actual running lane, including the approach to each stop bay.
        if(_gpsService!=route)
        {
            _gpsService=route;
            _gpsLane=route.Path.Along.Select(d=>route.Path.At(d,route.LaneAt(d))).ToArray();
        }
        Trace(_gpsLane,_mint);
        for(int i=0;i<route.Stops.Count;i++)
        {
            var stop=route.Stops[i];
            var at=view.Project(Flat(route.Path.At(stop.Distance,stop.Lane)));
            if(!view.Area.Grow(-13).HasPoint(at) || at.DistanceTo(vehicle)<22)continue;
            bool mini=view.Area==CornerArea;
            float radius=mini?6:11;
            DrawCircle(at,radius+2,GpsInk);
            DrawCircle(at,radius,i==Game.StopIndex && !Game.Complete?GpsGold:i<Game.StopIndex?_muted:_paper);
            if(!mini)Text((i+1).ToString(),at.X-4,at.Y+5,13,GpsInk);
            occupied.Add(new(at-new Vector2(18,18),new Vector2(36,36)));
        }
    }

    private void DrawStreetLabels(Rect2 area,List<(Vector2 Point,string Name)> names,List<Rect2> occupied)
    {
        bool mini=area==CornerArea;
        int size=mini?11:13;
        var used=new HashSet<string>();
        foreach(var (point,name) in names.OrderBy(n=>n.Point.DistanceSquaredTo(area.GetCenter())))
        {
            if(used.Contains(name))continue;
            string text=TitleCase(name);
            float width=_font.GetStringSize(text,HorizontalAlignment.Left,-1,size).X;
            var box=new Rect2(point-new Vector2(width/2+6,11),new Vector2(width+12,22));
            bool Fits(Rect2 bounds)
            {
                if(!area.Grow(-6).Encloses(bounds))return false;
                var padded=bounds.Grow(mini?4:7);
                foreach(var r in occupied)if(r.Intersects(padded))return false;
                return true;
            }
            if(!Fits(box))
            {
                if(mini)continue;
                box.Position+=Vector2.Up*26;
                if(!Fits(box))
                {
                    box.Position+=Vector2.Down*52;
                    if(!Fits(box))continue;
                }
            }
            occupied.Add(box.Grow(10));used.Add(name);
            DrawRect(box,new Color(GpsInk,.92f));
            Text(text,box.Position.X+6,box.GetCenter().Y+(mini?4:5),size,new Color("e2ebe1"));
            if(used.Count>=(mini?2:18))break;
        }
    }

    internal bool GuideOpen=>_showGuide;

    internal void CheckNavigationInput()
    {
        void Check(bool ok,string message){if(!ok)throw new InvalidOperationException("GPS: "+message);}
        void KeyPress(Key key)
        {
            using var e=new InputEventKey {Keycode=key,PhysicalKeycode=key,Pressed=true};
            Game._UnhandledInput(e);
        }
        Vector2 Screen(Vector2 p)=>p*GetViewportRect().Size/new Vector2(1440,900);
        void Mouse(MouseButton button,Vector2 p,bool pressed=true)
        {
            using var e=new InputEventMouseButton {ButtonIndex=button,Position=Screen(p),Pressed=pressed};
            Game._UnhandledInput(e);
        }
        var bus=Game.Bus;
        var mini=NavigationView(false);
        var here=Flat(bus.GlobalPosition);
        var ahead=mini.Project(here+Flat(-bus.GlobalBasis.Z)*40)-mini.Anchor;
        Check(mini.Project(here).DistanceTo(mini.Anchor)<.01f && ahead.Y< -30 && Mathf.Abs(ahead.X)<.01f,
            "mini map must track the bus and face forward");
        SelectGpsRoads(mini);
        Check(_nearbyRoads.Count>0 && _nearbyRoads.Count<_gpsRoads.Count/2,"GPS needs nearby streets only");
        var local=NavigationView(true);
        Check(local.Centre==here && local.Area.Size.X/local.Scale<2000,"nearby map must start centered");
        var left=local.Anchor-Vector2.Right*2000;var right=local.Anchor+Vector2.Right*2000;
        Check(ClipGps(local.Area,ref left,ref right) && Mathf.IsEqualApprox(left.X,local.Area.Position.X) &&
            Mathf.IsEqualApprox(right.X,local.Area.End.X),"a street across the view must survive clipping");
        KeyPress(Key.Enter);KeyPress(Key.T);
        Check(!_showGuide && Game.Roaming && Game.MapOpen,"map keys must keep free drive active");
        var at=local.Anchor+new Vector2(126,75);
        var point=local.World(at);
        Mouse(MouseButton.WheelUp,at);
        var zoom=NavigationView(true);
        Check(zoom.Scale>local.Scale && zoom.Project(point).DistanceTo(at)<.01f,"wheel lost pointer location");
        Mouse(MouseButton.Left,at);
        using var motion=new InputEventMouseMotion {ButtonMask=MouseButtonMask.Left,Relative=Screen(new(44,-54))};
        Game._UnhandledInput(motion);
        Mouse(MouseButton.Left,at,false);
        Check(NavigationView(true).Project(point).DistanceTo(at+new Vector2(44,-54))<.01f,"drag did not follow mouse");
        KeyPress(Key.Home);
        Check(NavigationView(true).Centre==here,"Home did not recenter");
        KeyPress(Key.Right);KeyPress(Key.Minus);
        Check(NavigationView(true).Centre.X>here.X && Mathf.Abs(_localScale-LocalScale)<.001f,"keyboard pan or zoom");
        Mouse(MouseButton.Left,LocateButton.GetCenter());
        Check(NavigationView(true).Centre==here && Game.MapOpen,"recenter button");
        Mouse(MouseButton.Left,CloseButton.GetCenter());
        Check(NavigationView(true)==local,"close must reset zoom");
    }
}
