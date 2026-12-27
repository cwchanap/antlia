using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

// One bus service driven to its terminus. Distance, passengers and bay accuracy are kept for later screens.
public sealed record BusTrip(DateTime Finished,string Route,float Seconds,float Metres,int MissedStops,int Passengers,float BayOffset,
    int Speeding,float PeakOver,int Contacts,int RedLights)
{
    public bool Clean=>MissedStops+Speeding+Contacts+RedLights==0;
}

// One taxi fare taken to its destination.
public sealed record TaxiTrip(DateTime Finished,TaxiFare Fare);

// What a route's trips add up to, oldest first. Best and average time leave out trips that missed a stop.
public sealed class RouteRecord
{
    public readonly List<BusTrip> Trips;
    public RouteRecord(string route)=>Trips=TripLog.Bus.Where(t=>t.Route==route).ToList();
    private IEnumerable<float?> FullTimes=>Trips.Where(t=>t.MissedStops==0).Select(t=>(float?)t.Seconds);
    public float? Best=>FullTimes.Min();
    public float? Average=>FullTimes.Average();
    public int Clean=>Trips.Count(t=>t.Clean);
}

// Every finished trip, in one JSON file. Nothing is stored but the trips: screens work their figures out from
// them. Main names the file, or none for checks and captures, which then start empty and save nothing.
internal static class TripLog
{
    public const string PlayerFile="user://trips.json";
    private sealed record Saved(List<BusTrip>? Bus,List<TaxiTrip>? Taxi);
    private static readonly JsonSerializerOptions Format=new() {IgnoreReadOnlyProperties=true}; // Clean is worked out
    private static string? _file;
    public static List<BusTrip> Bus {get;private set;}=new();
    public static List<TaxiTrip> Taxi {get;private set;}=new();

    // A missing or unreadable file is an empty log.
    public static void Load(string? file)
    {
        _file=file;
        Saved? saved=null;
        if(file!=null && FileAccess.FileExists(file))
            try{saved=JsonSerializer.Deserialize<Saved>(FileAccess.GetFileAsString(file));}
            catch(JsonException error){GD.PushWarning($"Trips were not read: {error.Message}");}
        Bus=saved?.Bus??new();Taxi=saved?.Taxi??new();
    }

    public static void Add(BusTrip trip){Bus.Add(trip);Save();}
    public static void Add(TaxiTrip trip){Taxi.Add(trip);Save();}

    // Written beside the old file and then moved over it, so a save that fails part way loses no earlier trips.
    private static void Save()
    {
        if(_file==null)return;
        string path=ProjectSettings.GlobalizePath(_file),part=path+".part";
        try
        {
            System.IO.File.WriteAllText(part,JsonSerializer.Serialize(new Saved(Bus,Taxi),Format));
            System.IO.File.Move(part,path,true);
        }
        catch(Exception error) when(error is System.IO.IOException or UnauthorizedAccessException)
            {GD.PushWarning($"Trips were not saved: {error.Message}");}
    }
}
