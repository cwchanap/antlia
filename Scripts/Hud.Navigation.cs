using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class Hud
{
    private const float LocalScale=.72f;
    private static readonly Rect2 LocalArea=new(108,183,1224,526);
    // The corner map is a white square with round corners.
    private static readonly Rect2 CornerArea=new(1160,652,254,222);
    private const float MiniCorner=20;
    private static readonly Rect2 ZoomOutButton=new(927,121,45,42),ZoomInButton=new(979,121,45,42),
        LocateButton=new(1036,121,135,42),CloseButton=new(1183,121,149,42);
    private static readonly Color BridgeColor=new("9aa3af");
    private bool _showGuide,_dragMap;
    private Vector2? _panCentre;
    private float _localScale=LocalScale;

    private readonly record struct GpsView(Rect2 Area,Vector2 Centre,float Scale,float Turn,Vector2 Anchor,bool Mini=false)
    {
        public Vector2 Project(Vector2 p)=>Anchor+(p-Centre).Rotated(Turn)*Scale;
        public Vector2 World(Vector2 p)=>Centre+((p-Anchor)/Scale).Rotated(-Turn);
    }

    private GpsView NavigationView(bool expanded)
    {
        var at=Flat(Game.Bus.GlobalPosition);
        if(expanded)return new(LocalArea,_panCentre??at,_localScale,0,LocalArea.GetCenter());
        // Keep the arrow facing up and reserve more of the display for the road ahead.
        return new(CornerArea,at,.88f,Game.Bus.Rotation.Y,CornerArea.GetCenter()+new Vector2(0,22),true);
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
        _panCentre=(view.Centre+pixels/view.Scale).Clamp(Game.NavigationBounds.Position,Game.NavigationBounds.End);
    }

    private void Zoom(int direction,Vector2 focus)
    {
        var view=NavigationView(true);
        float next=Mathf.Clamp(_localScale*Mathf.Pow(1.35f,direction),.24f,2.8f);
        if(next==_localScale)return;
        // Keep the same road under the pointer while zooming.
        _localScale=next;
        _panCentre=(view.World(focus)-(focus-view.Anchor)/next).Clamp(Game.NavigationBounds.Position,Game.NavigationBounds.End);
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
            DrawSheet(new(80,94,1280,710));
            Bold("LOCAL MAP    /    DRIVING PAUSED",108,129,13,UiKit.Muted);
            TextFit(TitleCase(street),108,162,785,25);
            void Button(Rect2 area,string label)
            {
                DrawStyleBox(UiKit.Box(Hot(area)?UiKit.Pale:Colors.White,10,UiKit.Ink),area);
                BoldCentered(label,area.GetCenter().X,area.Position.Y+27,16);
            }
            Button(ZoomOutButton,"−");Button(ZoomInButton,"+");Button(LocateButton,"Recenter");Button(CloseButton,"M    Close");
            Text("Drag or arrows   Pan       Wheel or + / −   Zoom       Home   Recenter       Shift+M   Overview",108,779,15,UiKit.Muted);
            if(!Game.Roaming)Text("ENTER    Route guide",1158,779,15,UiKit.Blue);
            if(Game.ActiveFreeDriveGuide is {} guide)
            {
                Bold(guide.Title,108,742,16);
                DrawGpsLegend(guide);
            }
            else if(MapShowsService)
            {
                string status=Game.Complete?(Game.Abandoned?"Service ended":"Service complete"):
                    "Next stop    "+Game.Route.Stops[Game.StopIndex].Name;
                Bold(Elide($"{Game.Route.Number}   /   {status}",620,16,Kit.Bold),108,742,16);
            }
            else if(Game.Shift is {} shift)
                Bold($"Taxi shift    /    {(shift.Phase is TaxiPhase.Pickup or TaxiPhase.Boarding?"Pick up at":"Drop off at")} {Game.FreeDrivePlaces[shift.Target]}",108,742,16);
            else Bold("Free drive    /    No assigned route",108,742,16);
        }
        DrawGpsSurface(view,bus.GlobalPosition,bus.Rotation.Y,false);
        if(expanded)
        {
            DrawStyleBox(UiKit.Box(Colors.Transparent,4,UiKit.Hairline),view.Area);
            return;
        }
        if(street=="")return;
        // The street's name sits on the corner map's upper edge.
        string name=Elide(TitleCase(street),200,13,Kit.Bold);
        float width=Kit.Bold.Width(name,13)+28;
        var pill=new Rect2(view.Area.GetCenter().X-width/2,view.Area.Position.Y-13,width,26);
        this.Plate(pill,13);
        BoldCentered(name,pill.GetCenter().X,pill.Position.Y+17.5f,13);
    }

    private void DrawGpsLegend(Main.FreeDriveGuide guide)
    {
        float right=LocalArea.End.X;
        void KeyItem(string label,Color color,bool dashed)
        {
            float left=right-TextWidth(label,14);
            Text(label,left,742,14,color);
            var a=new Vector2(left-38,737);var b=new Vector2(left-9,737);
            if(dashed)DrawDashedLine(a,b,color,3,6,true,true);
            else DrawLine(a,b,color,4,true);
            right=a.X-24;
        }
        if(guide.Branch is {} branch)KeyItem(branch.Legend,FreeDriveBranchColor,true);
        if(guide.Return.Length>1)KeyItem(guide.SecondaryLegend,FreeDriveReturnColor,true);
        KeyItem(guide.IsInfill?"Route":"Outward",UiKit.Blue,false);
    }

    // The overview can be drawn once. The GPS changes every frame, so retain
    // nearby roads until the view moves out of a padded neighbourhood.
    private sealed record GpsRoad(Vector2[] Points,Rect2 Bounds,string Name,int Layer);
    private readonly List<GpsRoad> _gpsRoads=new(),_nearbyRoads=new();
    private Rect2 _nearbyBounds;
    private readonly List<Vector2>[] _gpsStrokes={new(),new(),new(),new(),new()};
    private static Rect2 GpsBounds(Vector2[] line)
    {
        var bounds=new Rect2(line[0],Vector2.Zero);
        foreach(var p in line)bounds=bounds.Expand(p);
        return bounds.Grow(1);
    }

    private void IndexGpsLine(Vector2[] line,string name,int layer)
    {
        if(line.Length<2)return;
        if(name is "-99" or "<Null>" or "&lt;Null&gt;")name="";
        _gpsRoads.Add(new(line,GpsBounds(line),name,layer));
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

    // The corner map's outline as half-planes: its sides, then three tangents round each corner.
    private static readonly (Vector2 Normal,float Reach)[] MiniEdges=BuildMiniEdges();
    private static (Vector2,float)[] BuildMiniEdges()
    {
        var half=CornerArea.Size/2;var centre=half-Vector2.One*MiniCorner;
        var edges=new List<(Vector2,float)> {(Vector2.Right,half.X),(Vector2.Left,half.X),(Vector2.Down,half.Y),(Vector2.Up,half.Y)};
        foreach(var side in new[]{new Vector2(1,1),new(-1,1),new(1,-1),new(-1,-1)})
        foreach(float angle in new[]{Mathf.Pi/8,Mathf.Pi/4,Mathf.Pi*3/8})
        {
            var normal=Vector2.FromAngle(angle)*side;
            edges.Add((normal,(centre*side).Dot(normal)+MiniCorner));
        }
        return edges.ToArray();
    }

    // A stroke's flat end reaches sideways; stop it just short enough that the corner stays inside the card.
    private static bool Clip(GpsView view,float half,ref Vector2 a,ref Vector2 b)
    {
        if(!view.Mini)return ClipGps(view.Area.Grow(-half),ref a,ref b);
        if(!SegmentBoundsIntersect(a,b,view.Area))return false;
        var centre=view.Area.GetCenter();var along=(b-a).Normalized();
        foreach(var (normal,reach) in MiniEdges)
        {
            float limit=reach-half*Mathf.Abs(along.Cross(normal));
            float from=(a-centre).Dot(normal)-limit,to=(b-centre).Dot(normal)-limit;
            if(from>0 && to>0)return false;
            if(from>0)a=a.Lerp(b,from/(from-to));
            else if(to>0)b=b.Lerp(a,to/(to-from));
        }
        return true;
    }

    private static bool Inside(GpsView view,Vector2 point,float inset)
    {
        if(!view.Mini)return view.Area.Grow(-inset).HasPoint(point);
        foreach(var (normal,reach) in MiniEdges)if((point-view.Area.GetCenter()).Dot(normal)>reach-inset)return false;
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
        bool mini=view.Mini;
        var vehicle=view.Project(Flat(position));
        var middle=area.GetCenter();
        if(mini)this.Plate(area,(int)MiniCorner);
        else DrawRect(area,Colors.White);
        SelectGpsRoads(view);
        foreach(var list in _gpsStrokes)list.Clear();
        float weight=Mathf.Clamp(view.Scale,.5f,1.5f);
        // Coast, side streets, main streets, tunnels and trunk roads.
        var widths=mini?new[]{6f,5f,8f,4f,11f}:new[]{3f,3*weight,4.5f*weight,3.5f*weight,6*weight};
        var colors=new[]{UiKit.Sea,UiKit.Road,UiKit.Pending,new("b4bbc6"),new("bac1cc")};
        var joints=new List<(Vector2 At,int Layer)>();
        var names=new List<(Vector2 Point,string Name)>();
        foreach(var road in _nearbyRoads)
        {
            var line=road.Points;
            var previous=view.Project(line[0]);
            var stroke=_gpsStrokes[road.Layer];
            float length=0,phase=0;
            Vector2 label=default,heading=default,reached=default;
            for(int i=1;i<line.Length;i++)
            {
                var point=view.Project(line[i]);
                var a=previous;var b=point;previous=point;
                if(!Clip(view,widths[road.Layer]/2,ref a,ref b))continue;
                if(road.Layer==3)AddGpsDash(stroke,a,b,ref phase);
                else
                {
                    stroke.Add(a);stroke.Add(b);
                    // Thick segments leave a notch at a sharp bend.
                    var next=(b-a).Normalized();
                    if(mini && a==reached && next.Dot(heading)<.98f)joints.Add((a,road.Layer));
                    heading=next;reached=b;
                }
                if(mini || road.Name.Length==0 || road.Name=="ACCESS ROAD")continue;
                float step=a.DistanceTo(b);
                if(length<50 && length+step>=50)label=a.Lerp(b,(50-length)/step);
                length+=step;
            }
            if(length>=65)names.Add((label,road.Name));
        }
        for(int layer=0;layer<_gpsStrokes.Length;layer++)
        {
            if(_gpsStrokes[layer].Count==0)continue;
            DrawMultiline(_gpsStrokes[layer].ToArray(),colors[layer],widths[layer],true);
            foreach(var (at,of) in joints)if(of==layer)this.Disc(at,widths[layer]/2,colors[layer]);
        }
        var occupied=new List<Rect2>{new(vehicle-new Vector2(32,32),new Vector2(64,64)),
            new(area.End-new Vector2(165,50),new Vector2(165,50)),new(area.Position+new Vector2(area.Size.X-70,0),new Vector2(70,70))};
        DrawGpsBridges(view,occupied,weight);
        if(!preview)
        {
            DrawOneWayArrows(view);
            DrawGpsRoute(view,vehicle,occupied);
        }
        if(!mini)DrawStreetLabels(area,names,occupied);
        if(Inside(view,vehicle,16))
        {
            this.Disc(vehicle,21,Colors.White);
            this.Disc(vehicle,18,UiKit.Ink);
            DrawCompass(vehicle,view.Turn-yaw,12);
        }
        var tip=Vector2.Up.Rotated(view.Turn);
        if(mini)
        {
            // North rides round the edge of the square.
            var reach=area.Size/2-new Vector2(20,24);
            var at=middle+tip*Mathf.Min(reach.X/Mathf.Max(.001f,Mathf.Abs(tip.X)),reach.Y/Mathf.Max(.001f,Mathf.Abs(tip.Y)));
            this.Station(at,10,UiKit.Hairline,2);
            BoldCentered("N",at.X,at.Y+4.5f,13);
            return;
        }
        var north=new Vector2(area.End.X-25,area.Position.Y+25);
        this.Station(north,18,UiKit.Hairline,2);
        DrawLine(north+tip*9,north+tip*16,UiKit.Ink,3,true);
        BoldCentered("N",north.X,north.Y+4.5f,13);
        int metres=view.Scale<.4f?200:view.Scale<.8f?100:view.Scale<1.8f?50:25;
        var end=area.End-new Vector2(15,13);
        var start=end-Vector2.Right*metres*view.Scale;
        DrawStyleBox(UiKit.Box(new Color(1,1,1,.94f),6),new(start-new Vector2(7,25),end-start+new Vector2(14,31)));
        DrawPolyline(new[]{start+Vector2.Up*5,start,end,end+Vector2.Up*5},UiKit.Ink,1.5f,true);
        Text(metres+" m",start.X,start.Y-9,13);
    }

    // Paint the deck over the lower roads, with a white gap and a crossbar at each end.
    private void DrawGpsBridges(GpsView view,List<Rect2> occupied,float weight)
    {
        float width=view.Mini?8:Mathf.Max(3.5f,5*weight);
        var strokes=new List<Vector2>();
        foreach(var (deck,extent) in _gpsDecks)
        {
            // A curved ramp can enter the view with both ends off screen.
            if(!extent.Intersects(_nearbyBounds))continue;
            var start=view.Project(deck[0]);var end=view.Project(deck[^1]);
            var bounds=new Rect2(start,Vector2.Zero);
            int first=strokes.Count;
            void Segment(Vector2 from,Vector2 to)
            {
                if(!Clip(view,width/2+3,ref from,ref to))return;
                strokes.Add(from);strokes.Add(to);
            }
            void Cap(Vector2 at,Vector2 neighbour)
            {
                var wing=(neighbour-at).Normalized().Orthogonal()*(width/2+4);
                Segment(at-wing,at+wing);
            }
            var previous=start;
            for(int i=1;i<deck.Length;i++)
            {
                var at=view.Project(deck[i]);
                bounds=bounds.Expand(at);
                Segment(previous,at);previous=at;
            }
            // At a dense interchange the end caps can obscure the deck itself.
            if(start.DistanceTo(end)>width*7)
            {
                Cap(start,view.Project(deck[1]));Cap(end,view.Project(deck[^2]));
            }
            if(strokes.Count>first)occupied.Add(bounds.Grow(14));
        }
        if(strokes.Count==0)return;
        // Lay every white gap first so a parallel span never erases its neighbour.
        var pairs=strokes.ToArray();
        DrawMultiline(pairs,Colors.White,width+5,true);
        DrawMultiline(pairs,BridgeColor,width,true);
    }

    private void DrawCompass(Vector2 point,float rotation,float size,Color? color=null)
    {
        var direction=Vector2.Up.Rotated(rotation)*size;
        var wing=direction.Orthogonal()*.73f;
        this.Fill(color??Colors.White,point+direction,point-direction*.77f+wing,point-direction*.4f,point-direction*.77f-wing);
    }

    private ServiceRoute? _gpsService;
    private Vector3[] _gpsLane=Array.Empty<Vector3>();

    // The lines of the active drive. A free drive has none.
    private IEnumerable<(Vector3[] Line,Color Color,bool Dashed)> GpsTraces()
    {
        if(Game.ActiveFreeDriveGuide is {} guide)
        {
            yield return (guide.Outward,UiKit.Blue,false);
            yield return (guide.Return,FreeDriveReturnColor,true);
            if(guide.Branch!=null)yield return (guide.Branch.Points,FreeDriveBranchColor,true);
        }
        if(!MapShowsService)yield break;
        // Trace the actual running lane, including the approach to each stop bay.
        var route=Game.Route;
        if(_gpsService!=route)
        {
            _gpsService=route;
            _gpsLane=route.Path.Along.Select(d=>route.Path.At(d,route.LaneAt(d))).ToArray();
        }
        yield return (_gpsLane,route.Color,false);
    }

    private void DrawGpsRoute(GpsView view,Vector2 vehicle,List<Rect2> occupied)
    {
        void Trace(Vector3[] line,Color color,bool dashed)
        {
            if(line.Length<2)return;
            var stroke=new List<Vector2>();var joints=new List<Vector2>();
            float phase=0,width=dashed?view.Mini?6:3.5f:view.Mini?11:6,casing=width+(view.Mini?5:3);
            Vector2 heading=default,reached=default;
            var from=Flat(line[0]);
            Vector2 previous=default;
            bool connected=false;
            for(int i=1;i<line.Length;i++)
            {
                // Skip distant parts of the 23 km district loop. Test both
                // ends so a span crossing the view is kept even on tight zoom.
                var to=Flat(line[i]);
                if(!SegmentBoundsIntersect(from,to,_nearbyBounds))
                {
                    connected=false;from=to;continue;
                }
                var a=connected?previous:view.Project(from);
                var b=view.Project(to);
                from=to;previous=b;connected=true;
                if(!Clip(view,casing/2,ref a,ref b))continue;
                occupied.Add(new Rect2(a,Vector2.Zero).Expand(b).Grow(4));
                if(dashed)AddGpsDash(stroke,a,b,ref phase);
                else
                {
                    stroke.Add(a);stroke.Add(b);
                    var next=(b-a).Normalized();
                    if(a==reached && next.Dot(heading)<.98f)joints.Add(a);
                    heading=next;reached=b;
                }
            }
            if(stroke.Count==0)return;
            var pairs=stroke.ToArray();
            DrawMultiline(pairs,Colors.White,casing,true);
            foreach(var at in joints)this.Disc(at,casing/2,Colors.White);
            DrawMultiline(pairs,color,width,true);
            foreach(var at in joints)this.Disc(at,width/2,color);
        }
        foreach(var (line,color,dashed) in GpsTraces())Trace(line,color,dashed);
        if(Game.Shift!=null)DrawFarePin(view,vehicle,occupied);
        if(!MapShowsService)return;
        var route=Game.Route;
        for(int i=0;i<route.Stops.Count;i++)
        {
            var stop=route.Stops[i];
            var at=view.Project(Flat(route.Path.At(stop.Distance,stop.Lane)));
            bool mini=view.Mini;
            float radius=mini?7:10;
            if(!Inside(view,at,radius+2))continue;
            var pin=at;
            var color=IsNextStop(i)?UiKit.Yellow:i<Game.StopIndex?UiKit.Pending:Colors.White;
            // Offset the badge across the lane, keeping the actual bay at the end of the leader.
            float gap=radius+28;
            if(at.DistanceTo(vehicle)<gap && Inside(view,vehicle,16))
            {
                var side=Flat(route.Path.Forward(stop.Distance)).Normalized().Rotated(view.Turn).Orthogonal();
                foreach(var dir in new[]{side,-side,side.Orthogonal(),-side.Orthogonal()})
                {
                    var candidate=at+dir*gap;
                    if(!Inside(view,candidate,radius+2) || candidate.DistanceTo(vehicle)<gap-2)continue;
                    pin=candidate;break;
                }
                DrawLine(at,pin,UiKit.Ink,4,true);
                DrawLine(at,pin,color,2,true);
                this.Station(at,3,UiKit.Ink,2,color);
            }
            this.Station(pin,radius,UiKit.Ink,3,color);
            if(!mini)BoldCentered((i+1).ToString(),pin.X,pin.Y+4.5f,13);
            occupied.Add(new Rect2(at,Vector2.Zero).Expand(pin).Grow(radius+6));
        }
    }

    private readonly List<Rect2> _streetLabels=new(); // where the last frame put them

    private void DrawStreetLabels(Rect2 area,List<(Vector2 Point,string Name)> names,List<Rect2> occupied)
    {
        const int size=13;
        _streetLabels.Clear();
        var used=new HashSet<string>();
        foreach(var (point,name) in names.OrderBy(n=>n.Point.DistanceSquaredTo(area.GetCenter())))
        {
            if(used.Contains(name))continue;
            string text=TitleCase(name);
            float width=TextWidth(text,size);
            var box=new Rect2(point-new Vector2(width/2+6,11),new Vector2(width+12,22));
            bool Fits(Rect2 bounds)
            {
                if(!area.Grow(-6).Encloses(bounds))return false;
                var padded=bounds.Grow(7);
                foreach(var r in occupied)if(r.Intersects(padded))return false;
                return true;
            }
            if(!Fits(box))
            {
                box.Position+=Vector2.Up*26;
                if(!Fits(box))
                {
                    box.Position+=Vector2.Down*52;
                    if(!Fits(box))continue;
                }
            }
            occupied.Add(box.Grow(10));used.Add(name);_streetLabels.Add(box);
            DrawStyleBox(UiKit.Box(new Color(1,1,1,.94f),6,UiKit.Hairline,1),box);
            Text(text,box.Position.X+6,box.GetCenter().Y+5,size);
            if(used.Count>=18)break;
        }
    }

    internal bool GuideOpen=>_showGuide;

    // Count drawn ink in virtual HUD units. At 1280x800, small glyphs blend with the panel even at their centres.
    private static float InkArea(Image image,Rect2 region,Color ink,Vector2? excludeBus=null,bool text=false)
    {
        float tolerance=text?.35f:.09f;
        var scale=new Vector2(image.GetWidth()/1440f,image.GetHeight()/900f);
        var low=(Vector2I)(region.Position*scale).Ceil();
        var high=(Vector2I)(region.End*scale).Floor();
        int count=0;
        for(int y=low.Y;y<high.Y;y++)
        for(int x=low.X;x<high.X;x++)
        {
            if(excludeBus is {} bus && (new Vector2(x,y)/scale).DistanceSquaredTo(bus)<24*24)continue;
            var pixel=image.GetPixel(x,y);
            if(Mathf.Abs(pixel.R-ink.R)<tolerance && Mathf.Abs(pixel.G-ink.G)<tolerance && Mathf.Abs(pixel.B-ink.B)<tolerance)count++;
        }
        return count/(scale.X*scale.Y);
    }

    internal void CheckGpsStopPixels(Image image)
    {
        var bus=NavigationView(Game.MapOpen).Anchor;
        // The bus is a white arrow on an ink disc; the next stop's pin is yellow.
        if(InkArea(image,new Rect2(bus,Vector2.Zero).Grow(14),UiKit.Ink)<40 ||
            InkArea(image,new Rect2(bus,Vector2.Zero).Grow(9),Colors.White)<20 ||
            InkArea(image,new Rect2(bus,Vector2.Zero).Grow(65),UiKit.Yellow,bus)<(Game.MapOpen?90:40))
            throw new Exception("Missing bus arrow or separate next-stop pin on the GPS");
    }

    internal void CheckGpsBridgePixels(Image image,Vector3[] crossings)
    {
        var view=NavigationView(Game.MapOpen);
        foreach(var crossing in crossings)
        {
            var box=new Rect2(view.Project(Flat(crossing)),Vector2.Zero).Grow(3);
            if(!view.Area.Encloses(box) || InkArea(image,box,BridgeColor)<6)
                throw new Exception($"Missing GPS bridge over {crossing} at scale {view.Scale}");
        }
    }

    internal void CheckGpsLegendPixels(Image image)
    {
        var guide=Game.ActiveFreeDriveGuide??throw new Exception("Missing guided drive");
        float right=LocalArea.End.X;
        void Check(string label,Color ink)
        {
            float width=_font.GetStringSize(label,HorizontalAlignment.Left,-1,14).X;
            if(InkArea(image,new(right-width,724,width,22),ink,text:true)<10 ||
                InkArea(image,new(right-width-38,733,29,8),ink)<15)
                throw new Exception("Missing GPS legend swatch or label for "+label);
            right-=width+62;
        }
        if(guide.Branch is {} branch)Check(branch.Legend,FreeDriveBranchColor);
        Check(guide.SecondaryLegend,FreeDriveReturnColor);
    }

    internal void CheckNextStopPixels(Image image,bool active)
    {
        var label=new Rect2(1238,245+(Game.StopIndex-StopWindow(Game.Route.Stops.Count,Game.StopIndex).First)*44,66,22);
        if((InkArea(image,label,UiKit.Yellow)>3)!=active)
            throw new Exception("Itinerary NEXT tag disagrees with service state");
    }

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
