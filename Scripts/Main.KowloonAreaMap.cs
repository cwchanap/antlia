using Godot;
using System.Collections.Generic;
using System.Linq;

public partial class Main
{
    internal bool HasSoUkTaiPoMapBridges=>_soUkTaiPoDeckIds.Count>0;

    internal IEnumerable<(Vector2[] Crossings,Vector2[] Deck)> HarbourMapBridgeSpans()
    {
        foreach(var (id,lowers) in _kowloonAreaLandDeckCrossings)
        {
            if(!_soUkTaiPoDeckIds.Contains(id))continue;
            var upper=HarbourRoads[_harbourRoadIndex[id]].Points;
            var chord=upper[^1]-upper[0];
            var direction=new Vector2(chord.X,chord.Z).Normalized();
            var crossings=lowers.Select(lower=>
            {
                var (deck,_,_,_)=FindSoUkTaiPoCrossing(id,upper,HarbourRoads[_harbourRoadIndex[lower]].Points);
                return new Vector2(deck.X,deck.Z);
            }).OrderBy(at=>at.Dot(direction)).ToArray();
            yield return (crossings,upper.Select(p=>new Vector2(p.X,p.Z)).ToArray());
        }
    }

    internal IEnumerable<(int RoadIndex,bool[] Covered)> HarbourMapCoverage()
    {
        foreach(var id in _kowloonAreaUnderpassIds)
        {
            int index=_harbourRoadIndex[id];
            var covered=new bool[HarbourRoads[index].Points.Count-1];
            for(int i=0;i<covered.Length;i++)covered[i]=_kowloonAreaCoveredSegments.Contains((id,i));
            yield return (index,covered);
        }
        foreach(var road in _shaTinRoads)
        {
            if(!road.Tunnel)continue;
            int index=_harbourRoadIndex[road.Id];
            var covered=new bool[HarbourRoads[index].Points.Count-1];
            System.Array.Fill(covered,true);
            yield return (index,covered);
        }
        // A district tunnel road is dashed only along its lining.
        foreach(var (index,lining) in _districtBores)
        {
            var covered=new bool[HarbourRoads[index].Points.Count-1];
            for(int i=0;i<covered.Length;i++)covered[i]=lining.Lines(i);
            yield return (index,covered);
        }
    }
}
