using Godot;
using System.Linq;

// The route map's shapes, shared by the control screens and the drawn HUD. GL Compatibility has no 2D MSAA,
// so every edge is antialiased and lines are rounded with discs at their ends and bends.
public static class RouteArt
{
    public static void Disc(this CanvasItem canvas,Vector2 at,float radius,Color colour)=>canvas.DrawCircle(at,radius,colour,true,-1,true);

    // A transit line through a few points.
    public static void Line(this CanvasItem canvas,Color colour,float width,params Vector2[] points)
    {
        for(int i=1;i<points.Length;i++)canvas.DrawLine(points[i-1],points[i],colour,width,true);
        foreach(var p in points)canvas.Disc(p,width/2,colour);
    }

    // A surveyed line has far more points than the screen needs: keep one every two pixels and round the bends.
    public static void Trace(this CanvasItem canvas,Color colour,float width,Vector2[] points)
    {
        if(points.Length<2)return;
        var last=points[0];var heading=Vector2.Zero;
        for(int i=1;i<points.Length;i++)
        {
            if(i<points.Length-1 && points[i].DistanceSquaredTo(last)<4)continue;
            var next=(points[i]-last).Normalized();
            if(next.Dot(heading)<.995f)canvas.Disc(last,width/2,colour);
            canvas.DrawLine(last,points[i],colour,width,true);
            heading=next;last=points[i];
        }
        canvas.Disc(last,width/2,colour);
    }

    // A filled shape such as water or an arrowhead, with a soft edge.
    public static void Fill(this CanvasItem canvas,Color colour,params Vector2[] points)
    {
        canvas.DrawColoredPolygon(points,colour);
        canvas.DrawPolyline(points.Append(points[0]).ToArray(),colour,1,true);
    }

    // A white station. As in an SVG, the ring is centred on the radius.
    public static void Station(this CanvasItem canvas,Vector2 at,float radius,Color ring,float width,Color? fill=null)
    {
        canvas.Disc(at,radius+width/2,ring);
        canvas.Disc(at,radius-width/2,fill??Colors.White);
    }

    // A station that is a button: hover fills it pale and thickens the ring, the keyboard adds a blue ring around it.
    public static void StationButton(this CanvasItem canvas,Vector2 at,float radius,Color ring,float width,bool hot,bool focused=false,Color? fill=null)
    {
        if(focused)canvas.DrawArc(at,radius+width/2+8,0,Mathf.Tau,96,UiKit.Blue,4,true);
        canvas.Station(at,radius,ring,hot?width*1.4f:width,hot?fill?.Lightened(.45f)??UiKit.Pale:fill);
    }

    // A white plate floating over the world, with a soft shadow.
    public static void Plate(this CanvasItem canvas,Rect2 area,int radius=16,Color? fill=null)
    {
        var box=UiKit.Box(fill??Colors.White,radius);
        box.ShadowColor=new(0,0,0,.2f);box.ShadowSize=10;box.ShadowOffset=new(0,3);
        canvas.DrawStyleBox(box,area);
    }

    // Paints the outside of a card's rounded corners over a square picture, then its hairline edge.
    public static void Frame(this CanvasItem canvas,Rect2 area,int radius,Color outside)
    {
        foreach(var (corner,x,y) in new[]{(area.Position,1,1),(new Vector2(area.End.X,area.Position.Y),-1,1),
            (area.End,-1,-1),(new Vector2(area.Position.X,area.End.Y),1,-1)})
        {
            var centre=corner+new Vector2(x,y)*radius;
            canvas.DrawColoredPolygon(Enumerable.Range(0,9).Select(i=>i*Mathf.Pi/16)
                .Select(a=>centre-new Vector2(x*Mathf.Cos(a),y*Mathf.Sin(a))*radius).Prepend(corner).ToArray(),outside);
        }
        canvas.DrawStyleBox(UiKit.Box(Colors.Transparent,radius,UiKit.Hairline),area);
    }

    public static float Width(this Font font,string text,int size)=>font.GetStringSize(text,HorizontalAlignment.Left,-1,size).X;
    // The largest size, down to a least one, at which the words fit.
    public static int FitSize(this Font font,string text,float width,int size,int least=14)
    {
        while(size>least && font.Width(text,size)>width)size--;
        return size;
    }
    public static void Print(this CanvasItem canvas,Font font,string text,float x,float baseline,int size,Color colour)=>
        canvas.DrawString(font,new(x,baseline),text,HorizontalAlignment.Left,-1,size,colour);
    public static void PrintCentred(this CanvasItem canvas,Font font,string text,float middle,float baseline,int size,Color colour)=>
        canvas.Print(font,text,middle-font.Width(text,size)/2,baseline,size,colour);
    public static void PrintRight(this CanvasItem canvas,Font font,string text,float end,float baseline,int size,Color colour)=>
        canvas.Print(font,text,end-font.Width(text,size),baseline,size,colour);

    // A Lucide icon centred on a point and tinted.
    public static void Symbol(this CanvasItem canvas,UiKit kit,string icon,Vector2 at,int size,Color colour,float stroke=2.4f)=>
        canvas.DrawTextureRect(kit.Icon(icon,size,stroke),new(at-Vector2.One*size/2,Vector2.One*size),false,colour);

    // A route number on its line's colour. Long numbers such as "296M" shrink to fit.
    public static void Tag(this CanvasItem canvas,UiKit kit,Rect2 area,Color colour,string number,int size,int radius=10)
    {
        canvas.DrawStyleBox(UiKit.Box(colour,radius),area);
        while(size>14 && kit.Bold.Width(number,size)>area.Size.X-12)size--;
        canvas.PrintCentred(kit.Bold,number,area.GetCenter().X,area.GetCenter().Y+size*.34f,size,Colors.White);
    }

    public static float KeyWidth(UiKit kit,string key,int size=15)=>Mathf.Max(size+11,kit.Bold.Width(key,size)+size-1);
    public static void KeyCap(this CanvasItem canvas,UiKit kit,string key,Rect2 area,int size=15)
    {
        canvas.DrawStyleBox(UiKit.Box(Colors.White,7,UiKit.Ink),area);
        canvas.PrintCentred(kit.Bold,key,area.GetCenter().X,area.GetCenter().Y+size*.34f,size,UiKit.Ink);
    }
    public static void KeyCap(this CanvasItem canvas,UiKit kit,string key,Vector2 centre,int size=15)
    {
        var area=new Vector2(KeyWidth(kit,key,size),size+11);
        canvas.KeyCap(kit,key,new Rect2(centre-area/2,area),size);
    }

    public static void Back(this CanvasItem canvas,UiKit kit,bool hot)
    {
        var at=UiKit.BackButton.GetCenter()-Vector2.One*2;
        canvas.StationButton(at,26.5f,UiKit.Ink,7,hot);
        canvas.Symbol(kit,"arrow-left",at,30,UiKit.Ink,3);
    }

    // The Continue and Drive buttons: a line out of a station, with the words and their key above it.
    public static void Go(this CanvasItem canvas,UiKit kit,float x0,float x1,float y,Color line,string icon,string words,string key,bool hot)
    {
        var at=new Vector2(x0+50,y);
        canvas.Line(line,18,new(x0,y),new(x1,y));
        canvas.StationButton(at,36,UiKit.Ink,11,hot);
        canvas.Symbol(kit,icon,at+new Vector2(icon=="play"?3:0,0),38,UiKit.Ink,3);
        canvas.Print(kit.Bold,words,at.X+54,y-20,46,UiKit.Ink);
        canvas.KeyCap(kit,key,new Rect2(at.X+76+kit.Bold.Width(words,46),y-47,KeyWidth(kit,key),27));
    }

    // A figure beside its station, with a caption under it. A caption worth noticing takes the figure's colour.
    public static void Stat(this CanvasItem canvas,UiKit kit,string icon,string value,string caption,Vector2 at,float radius,int size,int small,Color colour,bool noted=false)
    {
        canvas.Station(at,radius,colour,radius*.27f);
        canvas.Symbol(kit,icon,at,(int)radius,colour);
        canvas.Print(kit.Bold,value,at.X+radius+20,at.Y+4,size,colour);
        canvas.Print(noted?kit.Bold:kit.Font,caption,at.X+radius+21,at.Y+small+12,small,noted?colour:UiKit.Muted);
    }

    // The two halves of a pager: a chevron either side and a station per page.
    public static void PagerArrow(this CanvasItem canvas,UiKit kit,Rect2 area,bool next,bool enabled,bool hot)
    {
        if(enabled && hot)canvas.Disc(area.GetCenter(),area.Size.X/2,UiKit.Pale);
        canvas.Symbol(kit,next?"chevron-right":"chevron-left",area.GetCenter(),30,enabled?UiKit.Ink:UiKit.Pending,3);
    }
    public static void PagerDots(this CanvasItem canvas,int page,int pages,Vector2 centre,float room)
    {
        float step=Mathf.Min(30,room/pages),x=centre.X-step*(pages-1)/2;
        for(int i=0;i<pages;i++,x+=step)
            if(i==page)canvas.Station(new(x,centre.Y),Mathf.Min(9,step*.3f),UiKit.Ink,Mathf.Min(5,step*.2f));
            else canvas.Station(new(x,centre.Y),Mathf.Min(6,step*.22f),UiKit.Pending,Mathf.Min(4,step*.16f));
    }

    // A vehicle drawing as large as fits the box. The bus also shows the route on its blind, where that reads.
    public static void VehicleArt(this CanvasItem canvas,UiKit kit,VehicleProfile vehicle,Rect2 box,string blind="")
    {
        // The drawings' own proportions, including the mirrors outside the bus body.
        var shape=vehicle==VehicleProfile.Bus?new Vector2(520,800):vehicle==VehicleProfile.Minibus?new(320,150):
            vehicle==VehicleProfile.Taxi?new(320,136):new(320,130);
        var size=shape*Mathf.Min(box.Size.X/shape.X,box.Size.Y/shape.Y);
        var area=new Rect2(box.GetCenter()-size/2,size);
        canvas.DrawTextureRect(kit.Art(vehicle,Mathf.RoundToInt(size.Y)),area,false);
        int number=Mathf.RoundToInt(62*size.Y/800);
        if(blind!="" && vehicle==VehicleProfile.Bus && number>=13)
            canvas.PrintCentred(kit.Bold,blind,area.GetCenter().X,area.Position.Y+359*size.Y/800,number,new("ffb52b"));
    }
}
