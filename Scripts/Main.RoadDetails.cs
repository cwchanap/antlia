using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class Main
{
    private readonly List<(Vector3 P,Vector3 F,float Width,float Length,bool Lane)> _roadPaintChecks = new();
    private readonly List<(Vector3 Center,Vector3 P,Vector3 F,int Road)> _laneArrows = new();
    private readonly List<(Vector3 Left,Vector3 Right,Vector3 F,int Road)> _doubleLineChecks = new();
    private int _junctionBoxes;

    private static bool MarkingOverlaps(Vector3 p,Vector3 f,float width,float length,
        Vector3 center,Vector3 axis,float halfWidth,float back,float front)
    {
        var right=axis.Cross(Vector3.Up);var r=f.Cross(Vector3.Up);var delta=p-center;
        float along=Mathf.Abs(f.Dot(axis))*length/2+Mathf.Abs(r.Dot(axis))*width/2;
        float across=Mathf.Abs(f.Dot(right))*length/2+Mathf.Abs(r.Dot(right))*width/2;
        return Mathf.Abs(delta.Dot(right))<halfWidth+across && delta.Dot(axis)+along>back && delta.Dot(axis)-along<front;
    }

    private bool ClearOfCrossingPaint(Vector3 p,Vector3 f,float width,float length)
    {
        foreach(var signal in _signals)
            if(MarkingOverlaps(p,f,width,length,signal.Stop,signal.Forward,signal.Width/2+.3f,-.7f,6.3f))return false;
        foreach(float distance in new[]{110f,740f})
            if(MarkingOverlaps(p,f,width,length,Map.At(distance),Map.Forward(distance),10,-7.6f,2.5f))return false;
        return true;
    }

    private bool PaintOnRoad(Vector3 p,Vector3 f,float width,float length)
    {
        // A merged carriageway can taper at a fork; keep the whole marking on its actual surface.
        for(int x=-1;x<=1;x++)for(int z=-1;z<=1;z++)
            if(Map.ClearOfRoads(p+f.Cross(Vector3.Up)*x*width/2+f*z*length/2,-.2f))return false;
        return true;
    }

    // 3 m each side of the bay centre, so the lane divider beside the kerb lane breaks too.
    private bool OverlapsNathanBay(Vector3 p,Vector3 f,float width,float length)=>
        _nathanBays.Any(bay=>MarkingOverlaps(p,f,width,length,bay.P,bay.F,3,-9,9));

    private bool LanePaintClear(Vector3 p,Vector3 f,float width,float length,int road)
    {
        if(PaintCrossesKowloonAreaOpening(p,f.Cross(Vector3.Up)*width/2,f*length/2) ||
            !ClearOfCrossingPaint(p,f,width,length) || !PaintOnRoad(p,f,width,length) || OverlapsNathanBay(p,f,width,length))return false;
        return Map.CanPaintLane(p,f,road) && Map.CanPaintLane(p-f*length/2,f,road) && Map.CanPaintLane(p+f*length/2,f,road);
    }

    private void LaneStripe(Vector3 p,Vector3 f,float width,float length,int road,string color="e3dfc9")
    {
        if(!LanePaintClear(p,f,width,length,road))return;
        Stripe(p,f,width,length,color);
        if(road<0 && length>=2)BatchFitting("RoadStud",Basis.LookingAt(f,Vector3.Up),p+f*(length*.4f));
        if(SelfTest)_roadPaintChecks.Add((p,f,width,length,true));
    }

    private static bool ArrowsOverlap(Vector3 p,Vector3 f,Vector3 q,Vector3 g)=>p.DistanceSquaredTo(q)<25 &&
        MarkingOverlaps(p,f,1.5f,4.5f,q,g,.75f,-2.25f,2.25f) && MarkingOverlaps(q,g,1.5f,4.5f,p,f,.75f,-2.25f,2.25f);

    private void RoadArrows(Vector3 center,Vector3 forward,float width,int[] ways,int road)
    {
        for(int lane=0;lane<ways.Length;lane++)
        {
            var f=forward*ways[lane];var right=f.Cross(Vector3.Up);
            var p=LaneEdge(center,forward,width,ways,lane+.5f);
            // Where two streets share their asphalt, the first one keeps its arrow.
            if(!LanePaintClear(p,f,1.5f,4.5f,road) || _laneArrows.Any(other=>ArrowsOverlap(p,f,other.P,other.F)))continue;
            Stripe(p-f*.7f,f,.25f,3.1f,"e3dfc9");
            p.Y=.072f;
            Triangle(_paint["e3dfc9"],p+f*.6f-right*.75f,p+f*2.25f,p+f*.6f+right*.75f);
            _laneArrows.Add((center,p,f,road));
            if(SelfTest)_roadPaintChecks.Add((p,f,1.5f,4.5f,true));
        }
    }

    // How many lanes have room for an arrow there.
    private int ArrowRoom(Vector3 center,Vector3 forward,float width,int[] ways,int road)=>Enumerable.Range(0,ways.Length)
        .Count(lane=>LanePaintClear(LaneEdge(center,forward,width,ways,lane+.5f),forward,1.5f,4.5f,road));

    // A one-way stretch has a set of arrows about every 60 m, where most of its lanes have room.
    private void OneWayStreetArrows()
    {
        var stretch=new List<(string Name,Vector3 Point,Vector3 Forward,int Road,float Width,int[] Ways)>();
        void Mark()
        {
            int sets=Mathf.Max(1,Mathf.RoundToInt(stretch.Count*.1f));
            float share=(float)stretch.Count/sets;
            for(int set=0;set<sets && stretch.Count>2;set++)
            {
                float middle=(set+.5f)*share-.5f;
                var (_,p,f,id,width,ways)=Enumerable.Range(0,stretch.Count).Where(i=>Mathf.Abs(i-middle)<share/2).OrderBy(i=>Mathf.Abs(i-middle))
                    .Select(i=>stretch[i]).MaxBy(s=>ArrowRoom(s.Point,s.Forward,s.Width,s.Ways,s.Road));
                RoadArrows(p,f,width,ways,id);
            }
            stretch.Clear();
        }
        foreach(var sample in Map.LaneSamples(6))
        {
            bool oneWay=sample.Ways.All(way=>way==sample.Ways[0]);
            if(stretch.Count>0 && (!oneWay || stretch[^1].Road!=sample.Road || stretch[^1].Ways[0]!=sample.Ways[0] || stretch[^1].Point.DistanceTo(sample.Point)>9))Mark();
            if(oneWay)stretch.Add(sample);
        }
        Mark();
    }

    private void BuildRoadDetails()
    {
        for(float distance=85;distance<Map.Length-30;distance+=95)
            RoadArrows(Map.At(distance),Map.Forward(distance),20,RoadMap.TwoWay(20),-1);
        foreach(var (name,p,f,id,width,ways) in Map.LaneSamples(95))
            if(width>=16 && ways.Any(way=>way!=ways[0]))RoadArrows(p,f,width,ways,id);
        OneWayStreetArrows();

        // ponytail: three authored box junctions; use surveyed polygons if exact junction layouts are needed.
        foreach(float distance in new[]{350f,600f,920f})
        {
            var center=Map.At(distance);var forward=Map.Forward(distance);var right=forward.Cross(Vector3.Up);
            const float halfWidth=9.1f,halfLength=5;
            void Line(Vector2 a,Vector2 b)
            {
                var start=center+right*a.X+forward*a.Y;var end=center+right*b.X+forward*b.Y;
                var p=(start+end)/2;var f=(end-start).Normalized();float length=start.DistanceTo(end);
                Stripe(p,f,.15f,length,"e5bd58");
                if(SelfTest)_roadPaintChecks.Add((p,f,.15f,length,false));
            }
            foreach(int side in new[]{-1,1})
            {
                Line(new(-halfWidth,side*halfLength),new(halfWidth,side*halfLength));
                Line(new(side*halfWidth,-halfLength),new(side*halfWidth,halfLength));
                for(float c=-12;c<=12;c+=3)
                {
                    float a=Mathf.Max(-halfWidth,Mathf.Min((-halfLength-c)*side,(halfLength-c)*side));
                    float b=Mathf.Min(halfWidth,Mathf.Max((-halfLength-c)*side,(halfLength-c)*side));
                    if(b-a>.1f)Line(new(a,side*a+c),new(b,side*b+c));
                }
            }
            _junctionBoxes++;
        }
        GD.Print($"ANTILA_ROAD_DETAILS: {_laneArrows.Count} lane arrows, {_junctionBoxes} yellow boxes");
    }

    private void CheckRoadMarkings()
    {
        if(_crossingStudChecks.Count<1000)throw new Exception("Missing crossing boundary studs");
        foreach(var (p,f) in _crossingStudChecks)
            foreach(int x in new[]{-1,1})foreach(int z in new[]{-1,1})
                if(Map.ClearOfRoads(p+f.Cross(Vector3.Up)*x*.15f+f*z*.15f,-.15f))
                    throw new Exception("Crossing stud extends onto pavement at "+p);
        foreach(var signal in _signals)
        {
            var r=signal.Forward.Cross(Vector3.Up);
            foreach(float x in new[]{.15f-signal.Width/2,signal.Reach-.15f})foreach(int z in new[]{-1,1})
                if(Map.ClearOfRoads(signal.Stop+r*x+signal.Forward*z*.175f,-.02f))
                    throw new Exception("Stop line extends onto pavement at "+signal.Name);
        }
        var chatham=Map.NearestStreet(new(390,0,-545),"CHATHAM ROAD SOUTH");
        var combined=Map.Carriageway(chatham.Point,chatham.Forward,chatham.Name);
        var reversed=Map.Carriageway(chatham.Point,-chatham.Forward,chatham.Name);
        if(combined.Width<26 || combined.Width>40 || combined.Center.DistanceTo(reversed.Center)>.01f ||
            Mathf.Abs(combined.Width-reversed.Width)>.01f || combined.Owner!=reversed.Owner)
            throw new Exception("Parallel Chatham segments must produce one direction-independent carriageway");
        GD.Print($"ANTILA_CARRIAGEWAY_OK: Chatham width {combined.Width:0.0} m, {RoadMap.LanesPerDirection(combined.Width)*2} lanes, consistent centre in both directions");
        if(_laneArrows.Count<30 || _junctionBoxes!=3 || _roadPaintChecks.Count<500 || _nathanBays.Count==0)
            throw new Exception("Missing road detail coverage");
        foreach(var (p,f,width,length,lane) in _roadPaintChecks)
        {
            if(!ClearOfCrossingPaint(p,f,width,length))throw new Exception("Road paint overlaps crossing/stop line at "+p);
            foreach(int x in new[]{-1,1})foreach(int z in new[]{-1,1})
                if(Map.ClearOfRoads(p+f.Cross(Vector3.Up)*x*width/2+f*z*length/2,-.15f))
                    throw new Exception("Road paint leaves asphalt at "+p);
            if(lane && OverlapsNathanBay(p,f,width,length))
                throw new Exception("Lane guides overlap bus bay at "+p);
        }
        foreach(var (center,p,f,road) in _laneArrows)
        {
            int way=road<0?0:SourceWay(Map.SideRoads[road].Name,p,f);
            if(way<0 || way==0 && (p-center).Dot(f.Cross(Vector3.Up))>=0)throw new Exception("Arrow faces against the traffic at "+p);
        }
        var bare=Map.LaneSamples(6).Where(s=>s.Ways.All(way=>way==s.Ways[0]) && ArrowRoom(s.Point,s.Forward,s.Width,s.Ways,s.Road)>0).GroupBy(s=>s.Road)
            .Where(street=>street.Count()>=5 && _laneArrows.All(arrow=>arrow.Road!=street.Key)).Select(street=>street.First().Name).ToArray();
        if(bare.Length>0)throw new Exception("One-way side streets have no arrow: "+string.Join(", ",bare));
        foreach(var (left,right,f,road) in _doubleLineChecks)
            if(SourceWay(Map.SideRoads[road].Name,left,f)*SourceWay(Map.SideRoads[road].Name,right,f)>0)
                throw new Exception("Double line inside one-way traffic at "+left);
        for(int i=0;i<_laneArrows.Count;i++)for(int j=0;j<i;j++)
        {
            var a=_laneArrows[i];var b=_laneArrows[j];
            if(ArrowsOverlap(a.P,a.F,b.P,b.F))throw new Exception("Duplicate arrow footprints at "+a.P);
        }
        foreach(var bay in _nathanBays)
            if(!ClearOfCrossingPaint(bay.P,bay.F,4.4f,16))
                throw new Exception("Bus bay obstructs pedestrian crossing: "+bay.Name);
        var approach=_signals.First();
        if(LanePaintClear(approach.Stop-approach.Forward.Cross(Vector3.Up)*5,approach.Forward,.14f,3,-1))
            throw new Exception("Stop line must interrupt lane guides");
        using var mask=DistrictSurveyImage();
        bool feathered=false;
        for(float lane=9.5f;lane<10.5f;lane+=.05f)
        {
            var p=Map.At(250,lane);var uv=(new Vector2(p.X,p.Z)-Map.Bounds.Position)/Map.Bounds.Size;
            float coverage=mask.GetPixel((int)(uv.X*mask.GetWidth()),(int)(uv.Y*mask.GetHeight())).R;
            feathered|=coverage>0 && coverage<1;
        }
        if(!feathered)throw new Exception("Road mask edge must retain fractional pixel coverage");
        GD.Print($"ANTILA_ROADS_OK: {_roadPaintChecks.Count} markings on asphalt; {_crossingStudChecks.Count} crossing studs inside kerbs; crossing/bay clearance; {_laneArrows.Count} lane arrows with the traffic; all bus bays clear");
    }
}
