using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

// The board of finished drives. Bus routes or taxi destinations run down the left, busiest first, and the
// chosen one is worked out on the right. It only reads TripLog, and needs no world or vehicle.
public partial class StatsScreen : UiScreen
{
    private const int BusRows=6,TaxiRows=10,ChartTrips=10;
    private static readonly Rect2 Detail=new(640,254,740,470);
    private readonly List<Button> _busRows=new(),_taxiRows=new();
    private Control _art=null!;
    private Button _brief=null!,_previous=null!,_next=null!;
    private bool _taxi;
    private int _route,_place; // the chosen row on each tab
    private ServiceRoute? _asked;
    private List<(ServiceRoute Route,RouteRecord Record)> _routes=new();
    protected override bool Shown=>Game.Screen==AppScreen.Stats;

    internal bool Taxi=>_taxi;
    internal ServiceRoute Route=>_routes[_route].Route;
    internal string PlaceName=>_places[_place].Name;
    private int Rows=>_taxi?TaxiRows:BusRows;
    private int Count=>_taxi?_places.Count:_routes.Count;
    private int Picked {get=>_taxi?_place:_route; set{if(_taxi)_place=value;else _route=value;Update();}}
    private int Page=>Picked/Rows;

    // What the screen opens on: a tab, and a route or the busiest one.
    internal void Choose(ServiceRoute? route,bool taxi){_asked=route;_taxi=taxi;}

    protected override void Build()
    {
        _art=Canvas(Paint);
        Header("Stats");
        Tab("Bus",1104,"bus",false);
        Tab("Taxi",1244,"car-taxi-front",true);
        for(int i=0;i<BusRows;i++)_busRows.Add(Row("Route",i,new(52,120+i*104,532,96),BusRows,PaintRoute));
        for(int i=0;i<TaxiRows;i++)_taxiRows.Add(Row("Place",i,new(52,114+i*62,536,62),TaxiRows,PaintPlace));
        _previous=Arrow("Previous",Hud.PreviousCards,-1);
        _next=Arrow("Next",Hud.NextCards,1);
        _brief=Painted(this,"Brief",Hud.ContinueButton,Brief,(button,hot,_)=>
            button.Go(Kit,Hud.ContinueButton.Position.X,Hud.ContinueButton.End.X,806,Route.Color,"route","Route","Enter",hot));
        _brief.FocusMode=FocusModeEnum.None;
    }

    // The keys belong to the whole screen, so no button takes the keyboard.
    private void Tab(string name,float x,string icon,bool taxi)=>Painted(this,name,new(x,38,132,48),()=>Switch(taxi),(button,hot,_)=>
    {
        bool on=_taxi==taxi;var ink=on?Colors.White:UiKit.Ink;
        button.DrawStyleBox(UiKit.Box(on?UiKit.Ink:hot?UiKit.Pale:Colors.White,24,on?null:UiKit.Pending),new(x,38,132,48));
        button.Symbol(Kit,icon,new(x+34,62),24,ink);
        button.Print(Kit.Bold,name,x+56,69,21,ink);
    }).FocusMode=FocusModeEnum.None;

    private Button Row(string name,int slot,Rect2 area,int rows,Action<Button,int,Rect2,bool> paint)
    {
        var row=Painted(this,$"{name}{slot}",area,()=>Picked=Page*rows+slot,(button,hot,_)=>
        {
            int index=Page*rows+slot;
            if(index==Picked?_taxi:hot)button.DrawStyleBox(UiKit.Box(UiKit.Pale,14),area);
            paint(button,index,area,index==Picked);
        });
        row.FocusMode=FocusModeEnum.None;
        return row;
    }

    private Button Arrow(string name,Rect2 area,int turn)
    {
        var arrow=Painted(this,name,area,()=>Turn(turn),(button,hot,_)=>button.PagerArrow(Kit,area,turn>0,Page+turn>=0 && Page+turn<Main.Pages(Count,Rows),hot));
        arrow.FocusMode=FocusModeEnum.None;
        return arrow;
    }

    private void Switch(bool taxi){_taxi=taxi;Update();}
    private void Turn(int turn){int page=Math.Clamp(Page+turn,0,Main.Pages(Count,Rows)-1);if(page!=Page)Picked=page*Rows;}
    private void Brief()=>Game.BriefRoute(Route);

    internal void Keys(InputEvent e)
    {
        int tab=Main.Arrow(e);
        if(tab!=0)Switch(tab>0);
        else if(e.IsActionPressed("menu_up"))Picked=Mathf.PosMod(Picked-1,Count);
        else if(e.IsActionPressed("menu_down"))Picked=(Picked+1)%Count;
        else if(e.IsActionPressed("confirm") && !_taxi)Brief();
    }

    protected override void Refresh()
    {
        _routes=Game.Routes.Select(route=>(route,new RouteRecord(route.Number))).OrderByDescending(r=>r.Item2.Trips.Count).ToList();
        _places=ListPlaces();
        _route=Math.Max(0,_routes.FindIndex(r=>r.Route==_asked));_place=0;
        Update();
    }

    private void Update()
    {
        int shown=Count-Page*Rows;bool pages=Count>Rows;
        for(int i=0;i<BusRows;i++)_busRows[i].Visible=!_taxi && i<shown;
        for(int i=0;i<TaxiRows;i++)_taxiRows[i].Visible=_taxi && i<shown;
        _previous.Visible=_next.Visible=pages;
        _brief.Visible=!_taxi;
        foreach(var item in GetChildren().OfType<CanvasItem>())item.QueueRedraw();
    }

    private void Paint(Control art)
    {
        art.KeyCap(Kit,"←",new Rect2(1064,49,28,27));art.KeyCap(Kit,"→",new Rect2(1385,49,28,27));
        if(Count>Rows)art.PagerDots(Page,Main.Pages(Count,Rows),new((_previous.Position.X+_next.Position.X+42)/2,_previous.Position.Y+21),
            _next.Position.X-_previous.Position.X-42);
        if(_taxi)PaintTaxi(art);else PaintBus(art);
    }

    private static string Time(float? seconds)=>seconds is {} s?Hud.Clock(s):"—";

    // The line's length is the number of drives, against the most driven route.
    private void PaintRoute(Button row,int index,Rect2 area,bool chosen)
    {
        var (route,record)=_routes[index];
        float y=area.Position.Y+2,line=y+76;int drives=record.Trips.Count;
        row.Tag(Kit,new(60,y+6,92,46),drives>0?route.Color:UiKit.Pending,route.Number,32);
        string name=route.Destination+(route.Circular?" ↻":"");
        row.Print(Kit.Bold,name,170,y+29,Kit.Bold.FitSize(name,330,25),drives>0?UiKit.Ink:UiKit.Muted);
        row.Print(Kit.Font,route.Chinese,170,y+50,Kit.Font.FitSize(route.Chinese,330,15,10),UiKit.Muted);
        row.PrintRight(Kit.Bold,drives>0?$"{drives}×":"—",574,y+30,28,drives>0?UiKit.Ink:UiKit.Muted);
        if(drives>0)row.PrintRight(Kit.Font,Time(record.Best),574,y+51,15,UiKit.Muted);
        if(chosen)row.Line(drives>0?route.Color.Lerp(UiKit.Paper,.45f):UiKit.Pending,3,new(72,line),new(638,line));
        Bar(row,route.Color,line,drives,_routes[0].Record.Trips.Count,chosen?14:8,chosen?12:8);
    }

    // A row's line from its first station, as long as its share of the busiest row; a lone grey station for none.
    private static void Bar(Button row,Color colour,float y,int count,int most,float width,float radius)
    {
        if(count==0){row.Station(new(72,y),radius,UiKit.Pending,radius*.5f);return;}
        float end=132+440f*count/most;
        row.Line(colour,width,new(72,y),new(end,y));
        row.Station(new(72,y),radius,UiKit.Ink,radius*.5f);row.Station(new(end,y),radius,UiKit.Ink,radius*.5f);
    }

    private void PaintBus(Control art)
    {
        var (route,record)=_routes[_route];
        string name=$"{route.Origin} {(route.Circular?"↻":"→")} {route.Destination}";
        art.Print(Kit.Bold,name,640,146,Kit.Bold.FitSize(name,740,30),UiKit.Ink);
        art.DrawStyleBox(UiKit.Box(Colors.White,20,UiKit.Hairline),Detail);
        var trips=record.Trips;
        if(trips.Count==0)
        {
            art.Symbol(Kit,"bus",new(1010,440),84,UiKit.Pending,1.8f);
            art.PrintCentred(Kit.Bold,"Not driven yet",1010,530,30,UiKit.Muted);
            return;
        }
        void Figure(float x,string icon,string value,string caption,Color colour)=>
            art.Stat(Kit,icon,value,caption,new(x,204),26,36,16,colour);
        Figure(666,"repeat",$"{trips.Count}","Drives",UiKit.Ink);
        Figure(846,"trophy",Time(record.Best),"Best time",record.Best==null?UiKit.Ink:UiKit.Green);
        Figure(1046,"clock",Time(record.Average),"Average",UiKit.Ink);
        Figure(1234,"sparkles",$"{record.Clean}/{trips.Count}","Clean drives",UiKit.Ink);
        PaintChart(art,route.Color,trips,record.Best);
    }

    // The last drives side by side, newest on the right: their time as a line, then a row for each kind of fault.
    private void PaintChart(Control art,Color colour,List<BusTrip> trips,float? best)
    {
        var last=trips.TakeLast(ChartTrips).ToList();
        float fast=last.Min(t=>t.Seconds),slow=last.Max(t=>t.Seconds);
        float X(int i)=>838+(ChartTrips-last.Count+i)*48;
        float Y(BusTrip trip)=>slow-fast<1?370:422-(trip.Seconds-fast)/(slow-fast)*116;
        art.Print(Kit.Bold,$"Last {ChartTrips}",664,290,17,UiKit.Muted);
        art.PrintCentred(Kit.Bold,"All",1340,290,17,UiKit.Muted);
        for(int i=0;i<last.Count;i++)art.DrawLine(new(X(i),300),new(X(i),700),UiKit.Pale,2);
        art.Symbol(Kit,"clock",new(676,366),22,UiKit.Ink);
        art.Print(Kit.Bold,"Time",698,372,19,UiKit.Ink);
        art.Line(colour,10,last.Select((trip,i)=>new Vector2(X(i),Y(trip))).ToArray());
        int peak=last.FindIndex(t=>t.Seconds==slow),record=last.FindIndex(t=>t.MissedStops==0 && t.Seconds==best);
        for(int i=0;i<last.Count;i++)
        {
            // Grey for a drive that missed a stop, whose time does not count.
            var at=new Vector2(X(i),Y(last[i]));
            art.Station(at,i==record?13:9,i==record?UiKit.Green:last[i].MissedStops>0?UiKit.Pending:UiKit.Ink,i==record?6:5);
            if(i==record)art.PrintCentred(Kit.Bold,Hud.Clock(last[i].Seconds),at.X,at.Y+36,17,UiKit.Green);
            else if(i==peak)art.PrintCentred(Kit.Bold,Hud.Clock(slow),at.X,at.Y-20,17,UiKit.Muted);
        }
        float y=510;
        foreach(var (icon,text,faults,note) in new (string,string,Func<BusTrip,int>,string?)[]{
            ("gauge","Speeding",t=>t.Speeding,$"peak +{trips.Max(t=>t.PeakOver):0}"),("zap","Contacts",t=>t.Contacts,null),
            ("octagon-alert","Red lights",t=>t.RedLights,null),("signpost","Missed stops",t=>t.MissedStops,null)})
        {
            art.DrawLine(new(664,y-28),new(1356,y-28),UiKit.Hairline,2);
            art.Symbol(Kit,icon,new(676,y),22,UiKit.Ink);
            art.Print(Kit.Bold,text,698,y+6,19,UiKit.Ink);
            for(int i=0;i<last.Count;i++)
            {
                int count=faults(last[i]);
                art.Disc(new(X(i),y),count>0?16:4,count>0?UiKit.Red:UiKit.Pending);
                if(count>0)art.PrintCentred(Kit.Bold,$"{count}",X(i),y+6,Kit.Bold.FitSize($"{count}",26,18,10),Colors.White);
            }
            int sum=trips.Sum(faults);bool noted=note!=null && sum>0;
            art.PrintCentred(Kit.Bold,$"{sum}",1340,noted?y+3:y+9,26,sum>0?UiKit.Red:UiKit.Ink);
            if(noted)art.PrintCentred(Kit.Font,note!,1340,y+19,13,UiKit.Muted);
            y+=56;
        }
    }
}
