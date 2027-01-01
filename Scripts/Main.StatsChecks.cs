using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

// The trip log and the stats board, through the real input path. Like the menus they need no world.
public partial class Main
{
    private static BusTrip SampleTrip(string route,float seconds,int missed=0,int speeding=0,float peak=0,int contacts=0,int red=0)=>
        new(DateTime.UtcNow,route,seconds,4000,missed,30,.5f,speeding,peak,contacts,red);
    private TaxiTrip SampleFare(int from,int to,decimal fare,int speeding=0,int contacts=0,int red=0)=>new(DateTime.UtcNow,
        new(FreeDrivePlaces[from],FreeDrivePlaces[to],600,5000,fare,speeding+contacts+red>0?0:TaxiTip(fare),speeding,speeding>0?12:0,contacts,red));

    private async Task CheckStats()
    {
        void Check(bool ok,string message){if(!ok)throw new Exception("Stats: "+message);}
        async Task Frame()=>await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        static bool Near(float? value,float expected)=>value is {} v && Mathf.Abs(v-expected)<.01f;

        // The figures, kept in a file of the check's own.
        const string file="user://trips-check.json";
        if(FileAccess.FileExists(file))DirAccess.RemoveAbsolute(file);
        TripLog.Load(file);
        Check(TripLog.Bus.Count==0 && TripLog.Taxi.Count==0,"a missing file must be an empty log");
        string busy=Routes[2].Number,missing=Routes[1].Number;
        TripLog.Add(SampleTrip(busy,600,speeding:2,peak:14,contacts:1));
        TripLog.Add(SampleTrip(busy,500));
        TripLog.Add(SampleTrip(busy,300,missed:1)); // the fastest, but it skipped a stop
        TripLog.Add(SampleTrip(missing,450,missed:2));
        TripLog.Add(SampleFare(0,3,80));TripLog.Add(SampleFare(1,3,60,speeding:1));TripLog.Add(SampleFare(3,0,75));
        var before=(Bus:TripLog.Bus.ToList(),Taxi:TripLog.Taxi.ToList());
        TripLog.Load(file);
        Check(TripLog.Bus.SequenceEqual(before.Bus) && TripLog.Taxi.SequenceEqual(before.Taxi),"trips must read back as they were saved");
        DirAccess.MakeDirAbsolute(file+".part"); // in the way of the next save
        TripLog.Add(SampleTrip(busy,400));TripLog.Load(file);
        Check(TripLog.Bus.SequenceEqual(before.Bus) && TripLog.Taxi.SequenceEqual(before.Taxi),"a failed save must keep the trips already on file");
        DirAccess.RemoveAbsolute(file+".part");
        var record=new RouteRecord(busy);
        Check(record.Trips.Count==3 && Near(record.Best,500) && Near(record.Average,550) && record.Clean==1,
            $"figures of {busy}: {record.Trips.Count} drives, best {record.Best}, average {record.Average}, clean {record.Clean}");
        record=new(missing);
        Check(record.Trips.Count==1 && record.Best==null && record.Average==null && record.Clean==0,"a drive with a missed stop must set no time");
        record=new(Routes[0].Number);
        Check(record.Trips.Count==0 && record.Best==null && record.Average==null,"a route never driven must have no figures");
        using(var broken=FileAccess.Open(file,FileAccess.ModeFlags.Write))broken.StoreString("{\"Bus\":[");
        TripLog.Load(file);Check(TripLog.Bus.Count==0,"an unreadable file must be an empty log");
        DirAccess.RemoveAbsolute(file);

        // The board, first with nothing on it.
        TripLog.Load(null);
        var stats=Ui<StatsScreen>();
        ShowScreen(AppScreen.Main);await Frame();
        // The labels stand above the lines, close under the button before.
        Vector2 OnCanvas(float x,float y)=>new Vector2(x,y)*Hud.GetViewportRect().Size/new Vector2(1440,900);
        Check(Ui<MainScreen>().GetNode<Button>("Exit").GetRect().HasPoint(new(202,700)),"Exit must take a click on its label");
        PushClick(OnCanvas(202,586));Check(Screen==AppScreen.Config,"Config must take a click on its label");
        PushKey(Key.Escape);await Frame();
        PushClick(OnCanvas(202,472));
        Check(Screen==AppScreen.Stats && stats.Visible && !stats.Taxi && stats.Route==Routes[0],"Stats must open on the bus tab");
        await Frame();
        PushKey(Key.Right);Check(stats.Taxi,"right must open the taxi tab");await Frame();
        PushKey(Key.Enter);Check(Screen==AppScreen.Stats,"a taxi destination has no briefing");
        PushKey(Key.Left);Check(!stats.Taxi,"left must open the bus tab");
        PushKey(Key.Escape);Check(Screen==AppScreen.Main && !stats.Visible,"Esc must leave the stats for the main page");

        // With trips, the most driven comes first.
        foreach(var trip in before.Bus)TripLog.Add(trip);
        foreach(var trip in before.Taxi)TripLog.Add(trip);
        OpenStats();await Frame();
        Check(stats.Route.Number==busy,"the most driven route must come first");
        PushKey(Key.Down);Check(stats.Route.Number==missing,"down must pick the next route");
        PushKey(Key.Up);PushKey(Key.Up);Check(stats.Route==Routes[^1],"up must wrap to the last route");
        PushKey(Key.Down);await Frame();
        PushClick(stats.GetNode<Button>("Route1"));Check(stats.Route.Number==missing,"a click must pick a route");
        PushClick(stats.GetNode<Button>("Taxi"));Check(stats.Taxi && stats.PlaceName==FreeDrivePlaces[3],"the most visited place must come first");
        await Frame();
        PushClick(stats.GetNode<Button>("Place1"));Check(stats.PlaceName==FreeDrivePlaces[0],"a click must pick a place");
        for(int i=0;i<9;i++)PushKey(Key.Down);
        await Frame();
        Check(stats.GetNode<Button>("Place0").Visible && stats.PlaceName==FreeDrivePlaces[10],"down must run on to the next page");
        // The taxi list always has a second page; the pager buttons turn it and stop at the ends.
        int last=(FreeDrivePlaces.Count-1)/10*10;
        for(int first=20;first<=last;first+=10)
        {
            PushClick(stats.GetNode<Button>("Next"));await Frame();
            Check(stats.PlaceName==FreeDrivePlaces[first],"the next button must page");
        }
        Check(!stats.GetNode<Button>($"Place{FreeDrivePlaces.Count-last}").Visible,"the last page must hide its empty rows");
        PushClick(stats.GetNode<Button>("Next"));Check(stats.PlaceName==FreeDrivePlaces[last],"the last page must not wrap");
        PushClick(stats.GetNode<Button>("Previous"));Check(stats.PlaceName==FreeDrivePlaces[last-10],"the previous button must page");
        PushKey(Key.Left);await Frame();PushClick(stats.GetNode<Button>("Taxi"));
        PushClick(stats.GetNode<Button>("Bus"));Check(!stats.Taxi && stats.Route.Number==missing,"the bus tab must keep its route");

        // With fares to every place, each count on the map can be read.
        for(int i=0;i<FreeDrivePlaces.Count;i++)TripLog.Add(SampleFare((i+1)%FreeDrivePlaces.Count,i,60));
        ShowScreen(AppScreen.Main);OpenStats(taxi:true);await Frame();
        var badges=stats.Badges();
        for(int i=0;i<badges.Length;i++)for(int j=i+1;j<badges.Length;j++)
            Check(badges[i].DistanceTo(badges[j])>24,$"counts {i} and {j} overlap on the taxi map: {badges[i]}, {badges[j]}");
        int named=0;
        foreach(var _ in badges)
        {
            if(stats.NameTag(badges) is {} tag)
            {
                named++;
                Check(!badges.Any(b=>tag.Grow(11).HasPoint(b) && b.DistanceTo(b.Clamp(tag.Position,tag.End))<11),$"the name {stats.PlaceName} covers a count");
            }
            PushKey(Key.Down);
        }
        Check(named>badges.Length/2,$"only {named} places have room for their name on the taxi map");

        // The briefing, also of a route that the list's filter hides.
        Filter.Area=Routes.First(r=>r.Area!=Routes[2].Area).Area;ApplyFilter();
        ShowScreen(AppScreen.Main);OpenStats();await Frame();
        PushKey(Key.Enter);Check(Screen==AppScreen.Briefing && Route.Number==busy && Filter.Area=="","Enter must open the route's briefing");
        PushKey(Key.Escape);Check(Screen==AppScreen.Routes && Listed.Count==Routes.Count,"the briefing must return to the whole route list");
        ShowScreen(AppScreen.Main);OpenStats();await Frame();
        PushClick(OnCanvas(Hud.ContinueButton.GetCenter().X,Hud.ContinueButton.GetCenter().Y));
        Check(Screen==AppScreen.Briefing && Route.Number==busy,"the Route button must open the briefing");

        // A finished trip: the first sets no best, a faster one does, and one with a missed stop never does.
        TripLog.Load(null);PreviewRoute(1);
        void Finish(float seconds,bool missed=false)
        {
            StopLog.Clear();StopLog.AddRange(Route.Stops.Select((stop,i)=>(stop.Name,0f,0f,0,missed && i==0)));
            Elapsed=seconds;BeatenTime=null;RecordTrip();ResultStop=0;
        }
        Finish(500.9f);Check(BeatenTime==null,"a first drive has no best to beat");
        Finish(500.1f);Check(BeatenTime==null,"a time that reads the same must not be a new best");
        Finish(400,true);Check(BeatenTime==null,"a drive that missed a stop must not be a best");
        Finish(550);Check(BeatenTime==null,"a slower drive must not be a best");
        Finish(480);Check(Near(BeatenTime,500.1f) && TripLog.Bus.Count==5,"a faster drive must beat the best");
        Complete=true;await Frame();
        using(var held=new InputEventKey {Keycode=Key.S,PhysicalKeycode=Key.S,Pressed=true,Echo=true})GetViewport().PushInput(held,true);
        Check(Complete,"a brake still held must not leave the results");
        PushKey(Key.S);Check(Screen==AppScreen.Stats && stats.Route==Routes[1],"S must open the stats of the route just driven");
        PreviewRoute(3);Complete=true;await Frame();
        PushClick(Ui<ResultsScreen>().GetNode<Button>("Stats"));
        Check(Screen==AppScreen.Stats && stats.Route==Routes[3],"the results' Stats must open that route, driven or not");
        StopLog.Clear();Elapsed=0;BeatenTime=null;TripLog.Load(null);
        ShowScreen(AppScreen.Main);
        GD.Print("ANTILA_STATS_OK: trip figures, save and load, both tabs, paging, keys and clicks, briefing, new best and results");
    }
}
