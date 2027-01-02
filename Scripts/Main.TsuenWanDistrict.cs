using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class Main
{
    // Tsuen Wan District with Ma Wan, north-east Lantau and the hills of Tsing Yi, and the town's roads, which are
    // fitted into the flat city. The town comes last: its table holds the guided drives of both. See docs/TSUEN_WAN_DISTRICT.md.
    private const string TsuenWanHills="tsuen-wan-district",TsuenWanTown="tsuen-wan-town";
    // Where their roads start among the harbour roads. They come last.
    private int _tsuenWanRoadStart;

    // The road data names these tubes after their highway.
    private static readonly Dictionary<string,(string Chinese,string English)> TunnelNames=new(StringComparer.Ordinal)
    {
        ["TD_93492"]=("大欖隧道","Tai Lam Tunnel"),["TD_108997"]=("大欖隧道","Tai Lam Tunnel"),
        ["TD_267200"]=("屯門至赤鱲角隧道","Tuen Mun–Chek Lap Kok Tunnel"),["TD_267008"]=("屯門至赤鱲角隧道","Tuen Mun–Chek Lap Kok Tunnel")
    };

    private static readonly Color BridgeConcrete=new("a4a8a3"),BridgeGirder=new("5c676a"),BridgeBox=new("2e3436"),BridgeCable=new("bcc5c7"),BridgeHanger=new("9ba7ab");

    // A straight bridge between the middles of two of its towers, with the roads that it carries.
    private sealed class TowerBridge
    {
        public readonly string Name;
        public readonly float Span;
        public readonly List<Vector3>[] Roads;
        public readonly Steelwork Steel=new();
        private readonly Vector2 _from,_along,_across;

        public TowerBridge(string name,Vector2 from,Vector2 to,IEnumerable<List<Vector3>> roads)
        {
            Name=name;Span=from.DistanceTo(to);Roads=roads.ToArray();
            _from=from;_along=(to-from)/Span;_across=_along.Orthogonal();
        }

        public Vector3 Along=>new(_along.X,0,_along.Y);

        public Vector3 At(float station,float across,float height)
        {
            var at=_from+_along*station+_across*across;
            return new(at.X,height,at.Y);
        }

        // The carriageways that cross this station, as their distance to the side and height.
        public (float Across,float Height)[] Lanes(float station)
        {
            var at=_from+_along*station;
            var found=new List<(float Across,float Height)>();
            foreach(var road in Roads)
            for(int i=1;i<road.Count;i++)
            {
                var a=new Vector2(road[i-1].X,road[i-1].Z)-at;var b=new Vector2(road[i].X,road[i].Z)-at;
                float before=a.Dot(_along),after=b.Dot(_along);
                if(before==after || before*after>0)continue;
                float part=before/(before-after),across=Mathf.Lerp(a.Dot(_across),b.Dot(_across),part);
                if(Mathf.Abs(across)<30)found.Add((across,Mathf.Lerp(road[i-1].Y,road[i].Y,part)));
            }
            if(found.Count==0)throw new InvalidOperationException($"{Name} carries no road at {station:0} m");
            return found.OrderBy(lane=>lane.Across).ToArray();
        }

        public float Deck(float station)=>Lanes(station).Min(lane=>lane.Height);

        // One box girder below both carriageways, dark where it shows between them, with a wider and lighter edge.
        public void Girder(float from,float to,float width,float depth)
        {
            int pieces=Mathf.CeilToInt((to-from)/18);
            var ends=Enumerable.Range(0,pieces+1).Select(i=>from+(to-from)*i/pieces).Select(station=>(station,Deck(station))).ToArray();
            foreach(var ((a,ya),(b,yb)) in ends.Zip(ends.Skip(1)))
            {
                Steel.Beam(At(a,0,ya-.9f-depth/2),At(b,0,yb-.9f-depth/2),width,depth,BridgeBox);
                Steel.Beam(At(a,0,ya-2.6f),At(b,0,yb-2.6f),width+9,2.2f,BridgeGirder);
            }
        }

        // The wall that a girder ends on.
        public void Pier(float station,float width)
        {
            float top=Deck(station)-1;
            Steel.Beam(At(station-2,0,top/2-2),At(station+2,0,top/2-2),width,top+4,BridgeConcrete);
        }

        // A tower of two legs, joined by beams at these heights.
        public void Portal(float station,float foot,float top,float footAcross,float topAcross,Vector2 leg,params float[] beams)
        {
            float Across(float height)=>Mathf.Lerp(footAcross,topAcross,(height-foot)/(top-foot));
            foreach(int side in new[]{-1,1})
                Steel.Beam(At(station,side*footAcross,foot),At(station,side*topAcross,top),leg.X,leg.Y,BridgeConcrete,Along);
            foreach(float height in beams)
                Steel.Beam(At(station,-Across(height),height),At(station,Across(height),height),leg.Y*.6f,leg.X,BridgeConcrete);
        }
    }

    // The Tsing Ma, Kap Shui Mun and Ting Kau bridges. Their spans, tower places and tower tops are surveyed or published,
    // the cables and girders authored. The roads on them bring their own decks and walls.
    private void BuildBigBridges()
    {
        List<Vector3>[] Roads(params int[] ids)=>ids.Select(id=>HarbourRoads[_harbourRoadIndex["TD_"+id]].Points).ToArray();
        _bigBridges=new[]{
            BuildTsingMaBridge(new("Tsing Ma Bridge",new(-10781.2f,-6048.3f),new(-9461.9f,-6445.75f),Roads(8466,9475,97214))),
            BuildKapShuiMunBridge(new("Kap Shui Mun Bridge",new(-12205.7f,-5347.8f),new(-11853.8f,-5596.2f),Roads(8475,7513))),
            BuildTingKauBridge(new("Ting Kau Bridge",new(-9319.5f,-7254.4f),new(-9727,-8084.6f),
                Roads(96604,96605,96607,96608,96609,109129)))};
        foreach(var bridge in _bigBridges)RegisterBatch(bridge.Steel.Batch(SharedBox(Vector3.One),4200));
    }

    private TowerBridge[] _bigBridges=Array.Empty<TowerBridge>();

    // A suspension bridge: the deck hangs in the main span and in the one towards Ma Wan.
    private static TowerBridge BuildTsingMaBridge(TowerBridge bridge)
    {
        const float top=207,plane=18,side=355,anchorage=300;
        float span=bridge.Span;
        bridge.Girder(-side,span+120,30,6.6f);
        bridge.Pier(span+120,30);
        foreach(float tower in new[]{0,span})
            bridge.Portal(tower,-3,top,20.1f,plane,new(6,16),bridge.Deck(tower)-11,98,152,top-4);
        float low=bridge.Deck(span/2)+4,sag=top-low;
        float Middle(float station){float t=2*station/span-1;return low+sag*t*t;}
        float hold=bridge.Deck(-side)+1;
        float West(float station){float t=1+station/side;return Mathf.Lerp(hold,top,t)-4*sag*side*side/(span*span)*t*(1-t);}
        void Cable(float from,float to,int pieces,Func<float,float> height)
        {
            for(int i=1;i<=pieces;i++)
            {
                float a=Mathf.Lerp(from,to,(i-1f)/pieces),b=Mathf.Lerp(from,to,i/(float)pieces);
                foreach(float across in new[]{-plane,plane})
                {
                    bridge.Steel.Beam(bridge.At(a,across,height(a)),bridge.At(b,across,height(b)),1.1f,1.1f,BridgeCable);
                    float deck=bridge.Deck(b)-1.6f;
                    if(i<pieces && height(b)>deck+2)
                        bridge.Steel.Beam(bridge.At(b,across,deck),bridge.At(b,across,height(b)),.18f,.18f,BridgeHanger,bridge.Along);
                }
            }
        }
        Cable(-side,0,20,West);
        Cable(0,span,76,Middle);
        foreach(float across in new[]{-plane,plane})
            bridge.Steel.Beam(bridge.At(span,across,top),bridge.At(span+anchorage,across,38),1.1f,1.1f,BridgeCable);
        bridge.Steel.Beam(bridge.At(-side-16,0,20),bridge.At(-side+8,0,20),44,44,BridgeConcrete);
        bridge.Steel.Beam(bridge.At(span+anchorage-12,0,32),bridge.At(span+anchorage+22,0,32),44,18,BridgeConcrete);
        return bridge;
    }

    // A cable-stayed bridge with a pair of fans at each tower.
    private static TowerBridge BuildKapShuiMunBridge(TowerBridge bridge)
    {
        const float top=150;
        // Ma Wan Road passes below the eastern side span.
        bridge.Girder(-160,bridge.Span+160,26,4.4f);
        foreach(float end in new[]{-160,bridge.Span+160})bridge.Pier(end,26);
        foreach(float tower in new[]{0,bridge.Span})
        {
            bridge.Portal(tower,-3,top,21.4f,20.4f,new(4.6f,9.5f),bridge.Deck(tower)-8,86,top-3);
            foreach(int way in new[]{-1,1})
            for(int i=0;i<11;i++)
            {
                float reach=tower==0==way>0?28+i*18:24+i*13.2f,foot=tower+way*reach;
                foreach(int side in new[]{-1,1})
                    bridge.Steel.Beam(bridge.At(foot,side*17,bridge.Deck(foot)-1.6f),bridge.At(tower,side*20.4f,top-36+i*3),.3f,.3f,BridgeCable);
            }
        }
        return bridge;
    }

    // Three towers between the two decks, each with four planes of stays, and long cables that hold the middle one.
    private static TowerBridge BuildTingKauBridge(TowerBridge bridge)
    {
        // The places beside the carriageways where a plane of stays meets the decks.
        IEnumerable<(float Across,float Height)> Edges(float station)
        {
            var lanes=bridge.Lanes(station);
            foreach(int side in new[]{-1,1})
            {
                var own=lanes.Where(lane=>lane.Across*side>0).OrderBy(lane=>lane.Across*side).ToArray();
                if(own.Length==0)throw new InvalidOperationException($"{bridge.Name} carries no road on side {side} at {station:0} m");
                yield return (own[0].Across-side*5.5f,own[0].Height);
                yield return (own[^1].Across+side*5.5f,own[^1].Height);
            }
        }
        float middle=477.5f,north=bridge.Span;
        for(float station=-120;station<north+30;station+=15)
        {
            var from=Edges(station).ToArray();var to=Edges(station+15).ToArray();
            for(int i=0;i<4;i++)
                bridge.Steel.Beam(bridge.At(station,from[i].Across,from[i].Height-1.35f),bridge.At(station+15,to[i].Across,to[i].Height-1.35f),.8f,1.7f,BridgeGirder);
            foreach(int pair in new[]{0,2})
                bridge.Steel.Beam(bridge.At(station,from[pair].Across,from[pair].Height-1.5f),bridge.At(station,from[pair+1].Across,from[pair+1].Height-1.5f),.6f,1.2f,BridgeGirder);
            bridge.Steel.Beam(bridge.At(station,from[0].Across,from[0].Height-1.5f),bridge.At(station,from[2].Across,from[2].Height-1.5f),.6f,1.2f,BridgeGirder);
        }
        foreach(var (tower,top,before,after) in new[]{(0f,152.5f,118f,225f),(middle,188.5f,225f,210f),(north,165.3f,210f,118f)})
        {
            float deck=bridge.Deck(tower);
            bridge.Steel.Beam(bridge.At(tower,0,-3),bridge.At(tower,0,deck-1),7.5f,12,BridgeConcrete,bridge.Along);
            // The older scenery already holds the northern tower, which disappears inside this one.
            bridge.Steel.Beam(bridge.At(tower,0,deck-1.5f),bridge.At(tower,0,top),6.3f,8.8f,BridgeConcrete,bridge.Along);
            bridge.Steel.Beam(bridge.At(tower,-16,deck-3.4f),bridge.At(tower,16,deck-3.4f),4.5f,2.4f,BridgeConcrete);
            foreach(var (way,reach) in new[]{(-1,before),(1,after)})
            for(int i=0;i<12;i++)
            {
                float foot=tower+way*Mathf.Lerp(22,reach,i/11f);
                foreach(var (across,height) in Edges(foot))
                    if(Mathf.Abs(across)>1.5f)
                        bridge.Steel.Beam(bridge.At(foot,across,height-.9f),bridge.At(tower+way*3.5f,Mathf.Sign(across)*2.2f,top-36+i*3),.26f,.26f,BridgeCable);
            }
        }
        foreach(float tower in new[]{0,north})
        foreach(int side in new[]{-1,1})
            bridge.Steel.Beam(bridge.At(tower,side*2.4f,bridge.Deck(tower)+2),bridge.At(middle,side*2.4f,186),.34f,.34f,BridgeCable);
        return bridge;
    }

    // Nothing of the three bridges stands in the way of the traffic on them or below them.
    private void CheckBigBridges()
    {
        int samples=0;
        // The published main spans, the two of Ting Kau together.
        var spans=new Dictionary<string,float> {["Tsing Ma Bridge"]=1377,["Kap Shui Mun Bridge"]=430,["Ting Kau Bridge"]=923};
        if(_bigBridges.Length!=spans.Count)throw new Exception("Missing one of the three bridges");
        foreach(var bridge in _bigBridges)
        {
            if(Mathf.Abs(bridge.Span-spans[bridge.Name])>3)throw new Exception($"{bridge.Name} spans {bridge.Span:0} m instead of {spans[bridge.Name]} m");
            var boxes=bridge.Steel.Poses.Select(pose=>pose.AffineInverse()).ToArray();
            Vector3 first=bridge.At(-450,0,0),last=bridge.At(bridge.Span+450,0,0);
            foreach(var road in HarbourRoads)
            for(int i=1;i<road.Points.Count;i++)
            {
                var a=road.Points[i-1];var b=road.Points[i];
                if(OnSpan(first,last,new(a.X,a.Z)).Distance>45)continue;
                var side=(b-a).Cross(Vector3.Up).Normalized();
                int steps=Mathf.CeilToInt(a.DistanceTo(b)/3);
                for(int k=0;k<steps;k++)
                foreach(float across in new[]{-.5f,-.25f,0,.25f,.5f})
                foreach(float height in new[]{.25f,1.5f,3,4.6f})
                {
                    var at=a.Lerp(b,(k+.5f)/steps)+side*(across*road.Width)+Vector3.Up*height;
                    samples++;
                    foreach(var box in boxes)
                    {
                        var inside=box*at;
                        if(Mathf.Abs(inside.X)<.5f && Mathf.Abs(inside.Y)<.5f && Mathf.Abs(inside.Z)<.5f)
                            throw new Exception($"{bridge.Name} stands in {road.Name} at {at}");
                    }
                }
            }
        }
        if(samples<20000)throw new Exception($"Too few places tested on the three bridges, {samples}");
        GD.Print($"ANTILA_BIG_BRIDGES_OK: {_bigBridges.Length} bridges, {_bigBridges.Sum(bridge=>bridge.Steel.Poses.Count)} parts, {samples} places on the roads clear");
    }

    private void CheckTsuenWanDistrict()
    {
        CheckDistrictSize(TsuenWanHills,715,109);
        CheckDistrictSize(TsuenWanTown,329,118);
        // The hills run on over the former western edge of the drawn terrain.
        CheckFormerEdge(new(32,0),new(-8000,-13184),new(-8000,-11904),new(-8000,-10624),new(-8000,-9344));
        // Off Ma Wan, in Rambler Channel where the older flat ground is open, and the three reservoirs of the Tai Lam hills.
        CheckWaterAt("WesternWater",new(-11300,-7000),new(-16000,-6500),new(-14500,-5500),new(-5000,-4700),new(-4750,-4600));
        CheckWaterAt("Reservoir1104454153",new(-14800,-10200),new(-14646,-9949));
        CheckWaterAt("Reservoir1104401630",new(-17500,700),new(-17600,600));
        CheckWaterAt("Reservoir1105977642",new Vector2(-10000,-12350));
        CheckBigBridges();
        using(var survey=new RoadSurvey(this))
        {
            CheckDistrictRoads(TsuenWanHills,new[]{(DistrictEnds("tai-po"),1)},147495);
            CheckDistrictRoads(TsuenWanTown,new[]{(Ends(HarbourRoads.Take(RetainedHarbourRoadCount).Select(road=>road.Points)),175),
                (DistrictEnds("sha-tin-district"),8),(DistrictEnds(TsuenWanHills),24)},34605,true);
        }
        // Route Twisk crosses the shoulder of Tai Mo Shan, and both tubes below it are lined from end to end.
        if(HarbourRoads[_harbourRoadIndex["TD_92945"]].Points.Max(p=>p.Y)<340)throw new Exception("Route Twisk lacks its summit");
        foreach(string id in new[]{"TD_93492","TD_108997"})
            if(!_districtBores.TryGetValue(_harbourRoadIndex[id],out var bore) || bore.Last-bore.First<890)
                throw new Exception($"Incomplete lining of the Tai Lam Tunnel on {id}");
        CheckSignedCabPostings(new (string,float,int)[]{
            ("TD_57708",200,50),("-TD_57708",150,50),("TD_92930",2000,50),("-TD_92930",2000,50),
            ("TD_93492",1800,80),("TD_108997",1800,80),("TD_93566",700,80),("TD_93698",60,80),("TD_93698",400,70),
            ("TD_8466",1000,80),("TD_9475",900,80),("TD_8475",700,80),("TD_96604",500,80),("TD_96605",500,80),
            ("TD_9259",400,110),("TD_8197",300,80),("TD_8197",900,110),("TD_9549",300,50),("TD_8564",1500,50),
            ("TD_96880",400,70),("TD_96879",500,80),("TD_165437",500,70),("TD_165437",1000,50),
            ("TD_110679",300,70),("TD_110679",800,50),("TD_9144",60,50),("TD_9144",300,80),
            ("TD_110708",300,70),("TD_96577",300,70),("TD_96592",300,70),("TD_96592",700,50),
            ("TD_111732",300,80),("TD_56773",300,50),("-TD_56773",300,50),("TD_58199",250,50)},true);
        Hud.CheckExpandedMapFooter();
        GD.Print("ANTILA_TSUEN_WAN_DISTRICT_OK: joins, road support, Route Twisk, Tai Lam Tunnel, three bridges, sea and reservoirs, street names and 50/70/80/110 km/h postings");
    }

    // Scripted drives over the flyovers, underpasses and hill streets that the guided drives miss.
    private static readonly (string Circuit,string Name,int[] Roads)[] TsuenWanDrives={
        ("tsing-yi","Tsing Tsuen Bridge and back along the north coast of Tsing Yi",new[]{97213,93472,93244,96830,93464,96602,97302,97296,
            96600,96428,97299,93474,93024,96818,96590,96592,93469,97219,60008,57720,58631,59551,60010,59646,58714,59557,58162,296966,
            296965,93430,96591,126634,96589,93462,93475,97297,96427,97298,96599,97295,97301,96601,93473,92943}),
        ("cheung-pei-shan","Cheung Pei Shan Road westbound",new[]{57724,279668,279683,111746,111732,270843,96582,96583,96584,93426}),
        ("cheung-pei-shan","Cheung Pei Shan Road eastbound",new[]{111733,279665,111748,57723,279667,279666}),
        ("tsuen-wan-road","Tsuen Wan Road westbound",new[]{59906,58279,58278,57632,96597,96588,96576}),
        ("tsuen-wan-road","Tsuen Wan Road eastbound",new[]{96577,96587,96596}),
        ("town","Texaco Road",new[]{58076,60374}),
        ("town","Texaco Road Flyover",new[]{59205,58546,58283,58545,56947}),
        ("town","Tai Ho Road North",new[]{97746,56948,-96567,96569}),
        ("town","Sha Tsui Road to Tsuen King Circuit",new[]{96570,96571}),
        ("town","Tsuen King Circuit to Sha Tsui Road",new[]{96572,96573}),
        ("town","Castle Peak Road to Kwai Chung",new[]{57631,56773,57179}),
        ("wo-yi-hop","Wo Yi Hop Interchange to Kwai Chung Road",new[]{58733,57182,60110,58663,272263,57371,57335,-58982,-57149,60020,
            58044,-58046,-58728,57770,59558,60112,58074}),
        ("wo-yi-hop","Wo Yi Hop Road to the interchange",new[]{58493,56935,272264,58664,58177,59113,56878}),
        ("wo-yi-hop","Sam Tung Uk Road to Shek Wai Kok Road",new[]{57779,-57722,64972,-57765,-271926,-57317,-58273,-56781,-59915}),
        ("hillside","Fu Yung Shan Road",new[]{57708,57769,58226,58148,58261,164309,164305,58262,-60051}),
        ("hillside","Lo Wai Road",new[]{64971,-57790,-58156,-57249,-57336,-272306,-164613,-57274,-59120,269163}),
        ("hillside","Lei Shu Road",new[]{57335,-58982,-64384,64385,272269,64386,56936,57373,-58606,-164317,-59600,-59595}),
        ("ma-wan","Ma Wan to Lantau Link",new[]{-131438,-7457,9471,7498,9142,296252,9428,9786,7836,8462,8151,110947,65239,129837,
            129838,9476,129840,129839,9144}),
        ("sunny-bay","Fantasy Road to Magic Road",new[]{9150,8467,8145,8454,7780,9145,7841,9146,8140,8464,9474,9784,8460,7505,65226,8148,
            9470,9468,7779,-9926,-8279,9293,8953,8211,7895,9214,9485,8487,9831,7900}),
        ("tuen-mun-road","Tuen Mun Road westbound",new[]{93722,93638,96921,96618,96888,96622,165371,279263,279262,279261,279260,
            97332,96627,97333,165372,96624,95299,94704,94712})
    };
}
