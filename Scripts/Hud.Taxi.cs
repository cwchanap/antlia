using Godot;
using System;
using System.Collections.Generic;

// The taxi's screens: the shift's starting point, the fare card and meter while driving and the pin on the maps.
public partial class Hud
{
    private static readonly Rect2 MeterPlate=new(575,24,290,112);

    private void DrawTaxiRank()
    {
        DrawPaper();
        DrawHeader("Taxi");
        this.VehicleArt(Kit,VehicleProfile.Taxi,new(66,132,190,81));
        float x=290;
        foreach(var (icon,big,small) in new[]{("users",$"{Main.ShiftFares} fares","one shift"),
            ("banknote",$"HK${Main.TaxiMeter(0):0}","first 2 km"),("hand-coins","10% tip","clean ride")})
        {
            this.Station(new(x,172),27,UiKit.Ink,7);
            this.Symbol(Kit,icon,new(x,172),28,UiKit.Ink);
            Bold(big,x+40,170,24);
            Text(small,x+40,192,16,UiKit.Muted);
            x+=170;
        }
        DrawPlaces(Game.ShiftStart);
        DrawPlaceMap(Game.FarePose(Game.ShiftStart));
        const string hint="first fare waits here";
        this.PrintRight(_font,hint,1380,718,18,UiKit.Muted);
        TextFit(Game.FreeDrivePlaces[Game.ShiftStart],850,720,514-_font.Width(hint,18),30);
        this.Go(Kit,FreeStartButton.Position.X,FreeStartButton.End.X,806,UiKit.Blue,"play","Start shift","Enter",Hot(FreeStartButton));
    }

    private static string Away(float metres)=>metres<1000?$"{metres:0} m":$"{metres/1000:0.0} km";

    // Yellow on the way to a passenger, green with one aboard. The arrow points straight at the place,
    // not along the roads.
    private void DrawFareCard(TaxiShift shift)
    {
        bool aboard=shift.Phase is TaxiPhase.Driving or TaxiPhase.Alighting;
        var ink=aboard?Colors.White:UiKit.Ink;
        this.Plate(TripCard);
        CardBlock(aboard?UiKit.Green:UiKit.Yellow,122);
        var bus=Game.Bus;
        var away=Game.FareTarget-bus.GlobalPosition;
        // Close by, the direction says nothing, so a pin stands in for the arrow.
        if(Game.AtFarePlace)this.Symbol(Kit,"map-pin",new(87,66),54,ink,2.4f);
        else DrawCompass(new(87,66),Mathf.Atan2(away.Dot(bus.GlobalBasis.X),away.Dot(-bus.GlobalBasis.Z)),30,ink);
        BoldCentered(Away(new Vector2(away.X,away.Z).Length()),87,120,24,ink);
        int number=Math.Min(Main.ShiftFares,shift.Fares.Count+(shift.Phase==TaxiPhase.Alighting?0:1));
        Bold($"{(aboard?"DROP OFF":"PICK UP")}  ·  {number} of {Main.ShiftFares}",172,54,16,UiKit.Muted);
        TextFit(Game.FreeDrivePlaces[shift.Target],172,92,320,34);
        Text(Elide(TitleCase(shift.Street),320,17),172,118,17,UiKit.Muted);
    }

    private void DrawMeter(TaxiFare meter)
    {
        this.Plate(MeterPlate);
        float left=MeterPlate.Position.X+28,right=MeterPlate.End.X-26;
        Bold("HK$",left,84,24,UiKit.Muted);
        Bold($"{meter.Fare:0.0}",left+54,84,56);
        Text($"{meter.Metres/1000:0.0} km",left,117,18,UiKit.Muted);
        // The tip the ride is still worth.
        string tip=meter.Clean?$"tip {Main.TaxiTip(meter.Fare):0.0}":"no tip";
        var colour=meter.Clean?UiKit.Green:UiKit.Red;
        float width=Kit.Bold.Width(tip,18);
        Bold(tip,right-width,117,18,colour);
        this.Symbol(Kit,meter.Clean?"hand-coins":"x",new(right-width-18,111),20,colour,2.8f);
    }

    // Stands off the taxi's marker, with a leader back to the place, where it would sit under it.
    private Vector2 DrawPin(Vector2 at,float radius,Vector2 vehicle,float gap)
    {
        var pin=at;
        if(at.DistanceTo(vehicle)<gap)
        {
            pin=vehicle+(at.DistanceTo(vehicle)<1?Vector2.Up:(at-vehicle).Normalized())*gap;
            DrawLine(at,pin,UiKit.Ink,4,true);DrawLine(at,pin,UiKit.Red,2,true);
        }
        this.Station(pin,radius,UiKit.Red,radius*.36f);
        this.Symbol(Kit,"map-pin",pin,(int)(radius*1.3f),UiKit.Red,2.6f);
        return pin;
    }

    // The pick up or drop off on a map, held at its edge while it is out of view.
    private void DrawFarePin(GpsView view,Vector2 vehicle,List<Rect2> occupied)
    {
        const float inset=20;
        var at=view.Project(Flat(Game.FareTarget));
        if(!Inside(view,at,inset))
        {
            var centre=view.Area.GetCenter();
            float inside=0,outside=1;
            for(int i=0;i<20;i++)
            {
                float mid=(inside+outside)/2;
                if(Inside(view,centre.Lerp(at,mid),inset))inside=mid;else outside=mid;
            }
            at=centre.Lerp(at,inside);
        }
        var pin=DrawPin(at,14,vehicle,42);
        occupied.Add(new Rect2(at,Vector2.Zero).Expand(pin).Grow(22));
    }
}
