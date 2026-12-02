using System.Collections.Generic;

public partial class Main
{
    internal IEnumerable<(int RoadIndex,bool[] Covered)> KowloonAreaMapCoverage()
    {
        foreach(var id in _kowloonAreaUnderpassIds)
        {
            int index=_harbourRoadIndex[id];
            var covered=new bool[HarbourRoads[index].Points.Count-1];
            for(int i=0;i<covered.Length;i++)covered[i]=_kowloonAreaCoveredSegments.Contains((id,i));
            yield return (index,covered);
        }
    }
}
