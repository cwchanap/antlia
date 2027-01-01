using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class Main
{
    // Tsuen Wan District with Ma Wan, north-east Lantau and the hills of Tsing Yi, and the town's roads, which are
    // fitted into the flat city. The town comes last: its table holds the guided drives of both. See docs/TSUEN_WAN_DISTRICT.md.
    private const string TsuenWanHills="tsuen-wan-district",TsuenWanTown="tsuen-wan-town";

    private static readonly Color BridgeConcrete=new("a4a8a3"),BridgeGirder=new("919c9f"),BridgeCable=new("bcc5c7"),BridgeHanger=new("9ba7ab");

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

        // One box girder below both carriageways.
        public void Girder(float from,float to,float width,float depth)
        {
            int pieces=Mathf.CeilToInt((to-from)/18);
            var ends=Enumerable.Range(0,pieces+1).Select(i=>from+(to-from)*i/pieces).Select(station=>(station,Deck(station))).ToArray();
            foreach(var ((a,ya),(b,yb)) in ends.Zip(ends.Skip(1)))
            {
                Steel.Beam(At(a,0,ya-.9f-depth/2),At(b,0,yb-.9f-depth/2),width,depth,BridgeGirder);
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
                if(own.Length==0)continue;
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
}
