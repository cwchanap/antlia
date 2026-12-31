using Godot;
using System.Collections.Generic;
using System.Linq;

// The taxi tab: fares by destination, on the regional road map.
public partial class StatsScreen
{
    private static readonly Rect2 MapCard=new(640,204,740,440);
    // A place fares are taken to, with the fares that ended there.
    private sealed record Destination(string Name,Vector3 Position,List<TaxiFare> Fares);
    private List<Destination> _places=new();

    private List<Destination> ListPlaces()=>Game.FreeDrivePlaces.Select((name,i)=>
        new Destination(name,Game.PlacePosition(i),TripLog.Taxi.Select(t=>t.Fare).Where(f=>f.To==name).ToList())).OrderByDescending(p=>p.Fares.Count).ToList();
    private static decimal Earned(IEnumerable<TaxiFare> fares)=>fares.Sum(f=>f.Fare+f.Tip);

    private void PaintPlace(Button row,int index,Rect2 area,bool chosen)
    {
        var place=_places[index];float y=area.Position.Y+6;int fares=place.Fares.Count;
        row.Print(Kit.Bold,place.Name,64,y+24,22,fares>0?UiKit.Ink:UiKit.Muted);
        if(fares>0)row.PrintRight(Kit.Font,$"HK$ {Earned(place.Fares):0}",500,y+23,16,UiKit.Muted);
        row.PrintRight(Kit.Bold,fares>0?$"{fares}×":"—",574,y+24,fares>0?24:22,fares>0?UiKit.Ink:UiKit.Muted);
        Bar(row,UiKit.Blue,y+42,fares,_places[0].Fares.Count,chosen?10:7,7);
    }

    // Where each place's badge goes on the map: on the place, moved off its neighbours just far enough to read
    // every count. The choice makes no difference, so badges stay put while it changes.
    internal Vector2[] Badges()
    {
        var at=_places.Select(p=>Game.Hud.RegionPoint(p.Position,MapCard)).ToArray();
        var room=MapCard.Grow(-18);
        float Reach(int i)=>_places[i].Fares.Count>0?13:7;
        for(int pass=0;pass<60;pass++)
            for(int i=0;i<at.Length;i++)for(int j=i+1;j<at.Length;j++)
            {
                var apart=at[j]-at[i];float overlap=Reach(i)+Reach(j)-apart.Length();
                if(overlap<=0)continue;
                var push=(apart.IsZeroApprox()?Vector2.Right:apart.Normalized())*overlap/2;
                at[i]=(at[i]-push).Clamp(room.Position,room.End);at[j]=(at[j]+push).Clamp(room.Position,room.End);
            }
        return at;
    }

    // The chosen place's name goes beside its badge, else above or below it, wherever it covers no count. With no
    // room at all it is left out: the name also stands below the map.
    internal Rect2? NameTag(Vector2[] badges)
    {
        var at=badges[_place];float gap=_places[_place].Fares.Count>0?26:20,width=Kit.Bold.Width(PlaceName,19)+26;
        foreach(var corner in new Vector2[]{new(-gap-width,-17),new(gap,-17),new(-width/2,-gap-34),new(-width/2,gap),
            new(-width,-gap-34),new(0,-gap-34),new(-width,gap),new(0,gap)})
        {
            var tag=new Rect2(at+corner,width,34);
            if(MapCard.Grow(-10).Encloses(tag) && !badges.Where((badge,i)=>i!=_place && _places[i].Fares.Count>0 &&
                badge.DistanceTo(badge.Clamp(tag.Position,tag.End))<14).Any())return tag;
        }
        return null;
    }

    private void PaintTaxi(Control art)
    {
        art.Stat(Kit,"repeat",$"{_places.Sum(p=>p.Fares.Count)}","Fares",new(666,152),26,36,16,UiKit.Ink);
        art.Stat(Kit,"map-pin",$"{_places.Count(p=>p.Fares.Count>0)}/{_places.Count}","Places",new(846,152),26,36,16,UiKit.Ink);
        art.Stat(Kit,"wallet",$"HK$ {Earned(_places.SelectMany(p=>p.Fares)):#,0}","Earned, with tips",new(1070,152),26,36,16,UiKit.Ink);

        art.DrawRect(MapCard,Colors.White);
        Game.Hud.PaintRegion(art,MapCard);
        art.Frame(MapCard,20,UiKit.Paper);
        art.Print(Kit.Bold,"N",1352,234,17,UiKit.Ink);
        var chosen=_places[_place];var badges=Badges();
        for(int i=0;i<badges.Length;i++)if(i!=_place)Marker(badges[i],_places[i].Fares.Count,false);
        Marker(badges[_place],chosen.Fares.Count,true);
        void Marker(Vector2 at,int fares,bool on)
        {
            float radius=on?fares>0?14:8:fares>0?11:4.5f;
            art.Station(at,radius,on?UiKit.Ink:fares>0?Colors.White:UiKit.Muted,on?5:2.5f,fares>0?UiKit.Blue:null);
            if(fares>0)art.PrintCentred(Kit.Bold,$"{fares}",at.X,at.Y+5,on?15:13,Colors.White);
        }
        if(NameTag(badges) is {} tag)
        {
            art.DrawStyleBox(UiKit.Box(Colors.White,10,UiKit.Ink),tag);
            art.PrintCentred(Kit.Bold,chosen.Name,tag.GetCenter().X,tag.GetCenter().Y+7,19,UiKit.Ink);
        }

        var fares=chosen.Fares;
        art.Print(Kit.Bold,chosen.Name,640,700,30,UiKit.Ink);
        if(fares.Count==0){art.Print(Kit.Bold,"No fares yet",640,752,22,UiKit.Muted);return;}
        art.PrintRight(Kit.Bold,$"HK$ {Earned(fares)/fares.Count:0.0} a fare",1380,698,19,UiKit.Muted);
        float x=666;
        foreach(var (icon,sum,text) in new[]{("gauge",fares.Sum(f=>f.Speeding),"Speeding"),("zap",fares.Sum(f=>f.Contacts),"Contacts"),
            ("octagon-alert",fares.Sum(f=>f.RedLights),"Red lights")})
        {
            art.Stat(Kit,icon,$"{sum}",text,new(x,770),26,36,16,sum>0?UiKit.Red:UiKit.Ink);
            x+=200;
        }
    }
}
