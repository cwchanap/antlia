using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

public partial class Main
{
    private Rect2 _tseungKwanOBounds;
    private Vector2[][] _easternShore=Array.Empty<Vector2[]>();
    // The Sha Tin district's own heights, before the eastern tile is laid over them.
    private float[] _districtOnlySurvey=Array.Empty<float>();

    private readonly record struct Footbridge(int Id,Vector2 Start,Vector2 End,float Width);
    private Footbridge[] _footbridges=Array.Empty<Footbridge>();

    // The centreline survey reduces each junction to a point. Give the bus
    // space to swing through the reviewed forks, tapering back to the normal
    // kerb line. Applying this to every fork joins roads on different grades.
    private static float TurningApron(DistrictStrip strip,int point,int side)
    {
        float start=strip.Station[point],end=strip.Station[^1]-start;
        float distance=(strip.Id,side) switch
        {
            // Median crossings at Chiu Shun, Po Lam Road North and Po Lam Road.
            ("TD_100996" or "TD_100903" or "TD_260111",1)=>start,
            // Ngan O, Po Fung and Sau Mau Ping carriageway splits.
            ("TD_101880" or "TD_100878" or "TD_100358" or "TD_100361",1)=>start,
            ("TD_101870" or "TD_100295" or "TD_100359" or "TD_101359",1)=>end,
            // From Haven of Hope Road onto Ling Hong, and Po Fung onto Po Hong.
            ("TD_102043",1)=>end,
            ("TD_100914",-1)=>start,
            // The acute exit from Cross Bay Link needs both shoulders.
            ("TD_278124",_)=>start,
            // Carry the flare through the 13 m access road at LOHAS Park.
            ("TD_284585",-1)=>end+13,
            ("TD_284584" or "TD_100738" or "TD_266429" or "TD_102044" or "TD_100360",-1)=>end,
            ("TD_101771" or "TD_266430" or "TD_101913" or "TD_100248",-1)=>start,
            _=>float.PositiveInfinity
        };
        return 1.35f*Mathf.Clamp((24-distance)/7,0,1);
    }

    // The two LandsD tiles share the 32 m lattice. Keep one interpolator for
    // the terrain, collision, piers, trees and the feet of streamed buildings.
    private void ExtendDistrictSurvey(JsonElement tile)
    {
        var offset=(_tseungKwanOBounds.Position-_shaTinTerrainOrigin)/_shaTinTerrainStep;
        var origin=tile.GetProperty("origin");
        int width=tile.GetProperty("columns").GetInt32(),height=tile.GetProperty("rows").GetInt32();
        var samples=tile.GetProperty("heights");
        if(tile.GetProperty("step").GetSingle()!=_shaTinTerrainStep || offset!=offset.Floor() ||
            _tseungKwanOBounds.Position!=new Vector2(origin[0].GetSingle(),origin[1].GetSingle()) ||
            _tseungKwanOBounds.Size!=new Vector2(width-1,height-1)*_shaTinTerrainStep || samples.GetArrayLength()!=width*height)
            throw new InvalidOperationException("Misaligned Tseung Kwan O survey grid");
        int columns=(int)offset.X+width,rows=(int)offset.Y+height;
        var combined=new float[columns*rows];
        for(int row=0;row<_shaTinTerrainRows;row++)
            Array.Copy(_shaTinSurvey,row*_shaTinTerrainColumns,combined,row*columns,_shaTinTerrainColumns);
        _districtOnlySurvey=(float[])combined.Clone();
        int i=0;
        foreach(var sample in samples.EnumerateArray())
        {
            int z=(int)offset.Y+i/width,x=(int)offset.X+i%width;
            int at=z*columns+x;
            float blend=x>=_shaTinTerrainColumns?1:ShaTinFeather((z-offset.Y)/8);
            combined[at]=Mathf.Lerp(combined[at],sample.GetSingle(),blend);
            i++;
        }
        _shaTinTerrainColumns=columns;_shaTinTerrainRows=rows;
        _shaTinSurvey=combined;
    }

    // Covered links between the mall podiums on Po Yap Road and in Hang Hau.
    // Their footprints are surveyed. Deck levels, glazing and signs are authored.
    private void BuildTownFootbridges()
    {
        var frames=new List<Transform3D>();
        var colors=new List<Color>();
        var stone=new Color("e7e7dc");var shade=new Color("526878");
        foreach(var bridge in _footbridges)
        {
            var span=bridge.End-bridge.Start;
            var along=new Vector3(span.X,0,span.Y).Normalized();
            var centre=(bridge.Start+bridge.End)/2;
            var frame=new Transform3D(new Basis(along,Vector3.Up,along.Cross(Vector3.Up)),new(centre.X,7,centre.Y));
            // Extend the ends into the fitted, simplified building outlines.
            float length=span.Length()+4,width=bridge.Width;
            bool town=bridge.Id is 2132 or 2563;
            var band=new Color(town?"197a85":"b75535");
            var glass=new Color(town?"438396":"45667b");
            void Panel(float x,float y,float z,float w,float h,float d,Color color)
            {
                frames.Add(new(frame.Basis*Basis.FromScale(new(w,h,d)),frame*new Vector3(x,y,z)));
                colors.Add(color);
            }
            Panel(0,0,0,length,.72f,width,stone);
            Panel(0,1.95f,0,length,3.2f,width-.22f,glass);
            Panel(0,3.68f,0,length,.32f,width+.54f,stone);
            foreach(int side in new[]{-1,1})
            {
                float z=side*width/2;
                Panel(0,.56f,z,length,.51f,.22f,band);
                Panel(0,1.5f,z,length,.09f,.15f,stone);
                Panel(0,3.39f,z,length,.22f,.37f,shade);
                Panel(0,-.46f,z*.78f,length,.27f,.36f,shade);
                for(float x=-length/2;x<length/2;x+=2.8f)
                    Panel(x,2.05f,z,.13f,2.53f,.18f,stone);
                if(bridge.Id is not (2563 or 3928))continue;
                float sign=(town?-13:-11)*side;
                Panel(sign,1.95f,z+side*.23f,13.2f,2.26f,.34f,stone);
                Panel(sign,1.95f,z+side*.42f,13,2.08f,.1f,band);
                string title=town?"將軍澳   TSEUNG KWAN O":"坑口    HANG HAU";
                var label=Label(this,title,frame*new Vector3(sign,1.93f,z+side*.51f),.016f,56);
                label.Basis=frame.Basis.Rotated(Vector3.Up,side>0?0:Mathf.Pi);
                label.Modulate=Colors.White;
                label.VisibilityRangeEnd=380;
            }
        }
        var material=new StandardMaterial3D {VertexColorUseAsAlbedo=true,Roughness=.67f};
        RegisterBatch(new SceneryBatch(SharedBox(Vector3.One),frames.ToArray(),1500,60,
            Material:material,Colors:colors.ToArray(),Shadows:true));
    }

    // A stylised tied arch follows the paired, gently curving carriageways.
    // Keep all of the steelwork in the existing streamed scenery batches.
    private void BuildCrossBayLink()
    {
        var east=HarbourRoads[_harbourRoadIndex["TD_278115"]].Points;
        var west=HarbourRoads[_harbourRoadIndex["TD_278128"]].Points.AsEnumerable().Reverse().ToList();
        var poses=new List<Transform3D>();
        var colors=new List<Color>();
        var steel=new Color("e3ecec");var ties=new Color("9ab5c1");
        var concrete=new Color("b4bbb6");var girder=new Color("567984");
        void Beam(Vector3 from,Vector3 to,float width,float height,Color color)
        {
            var axis=to-from;
            var up=Mathf.Abs(axis.Normalized().Y)>.99f?Vector3.Right:Vector3.Up;
            var basis=Basis.LookingAt(axis,up)*Basis.FromScale(new(width,height,axis.Length()+.06f));
            poses.Add(new(basis,(from+to)/2));colors.Add(color);
        }
        var previous=new Vector3[2];
        var bases=new Vector3[2];
        for(int i=0;i<=40;i++)
        {
            var a=GradeReviewPoint(east,382+i*5);
            var b=GradeReviewPoint(west,406+i*5);
            var across=(b-a).Slide(Vector3.Up).Normalized();
            var centre=(a+b)*.5f;
            float t=i/40f,bow=4*t*(1-t);
            for(int j=0;j<2;j++)
            {
                var side=j==0?-across:across;
                var foot=centre+side*10.6f;
                var rib=foot+Vector3.Up*(.55f+31*bow)-side*(5*bow);
                if(i>0)
                {
                    Beam(previous[j],rib,1.15f,1.7f,steel);
                    Beam(bases[j],foot,.95f,1.25f,steel);
                    Beam(bases[j]-Vector3.Up,foot-Vector3.Up,1.1f,.9f,girder);
                }
                if(i%2==0 && i is >0 and <40)Beam(foot,rib,.14f,.14f,ties);
                previous[j]=rib;bases[j]=foot;
            }
            if(i is 10 or 15 or 20 or 25 or 30)Beam(previous[0],previous[1],.74f,.84f,steel);
            if(i%2==0)Beam(bases[0]-Vector3.Up,bases[1]-Vector3.Up,.85f,.85f,girder);
            if(i is not (0 or 40))continue;
            Beam(bases[0]-Vector3.Up*1.85f,bases[1]-Vector3.Up*1.85f,5.5f,2,concrete);
            foreach(var point in new[]{a,b})
            {
                var bed=new Vector3(point.X,ShaTinRiverBedHeight,point.Z);
                Beam(bed,point-Vector3.Up*2.2f,3.8f,4.6f,concrete);
            }
        }
        var paint=new StandardMaterial3D {VertexColorUseAsAlbedo=true,Roughness=.62f,Metallic=.16f};
        RegisterBatch(new SceneryBatch(SharedBox(Vector3.One),poses.ToArray(),3000,80,
            Material:paint,Colors:colors.ToArray(),Shadows:true));
    }

    // Cut the one obsolete part of the old perimeter before building the
    // collider from the same mesh. The rest of the east wall stays solid.
    private static void OpenSauMauPingRoad(MeshInstance3D boundary)
    {
        const float east=5910,north=-3241,south=-3206;
        using var arrays=boundary.Mesh.SurfaceGetArrays(0);
        var points=arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var indices=arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
        var kept=new List<int>();
        float start=north,end=south;
        for(int i=0;i<indices.Length;i+=3)
        {
            var a=points[indices[i]];var b=points[indices[i+1]];var c=points[indices[i+2]];
            var low=a.Min(b).Min(c);var high=a.Max(b).Max(c);
            if(low.X>east-.4f && high.X<east+.4f && low.Z<north && high.Z>south)
            {
                start=low.Z;end=high.Z;
                continue;
            }
            kept.Add(indices[i]);kept.Add(indices[i+1]);kept.Add(indices[i+2]);
        }
        if(indices.Length-kept.Count!=24)throw new InvalidOperationException("Review the Sau Mau Ping boundary opening");
        var wall=new ArrayMesh();
        arrays[(int)Mesh.ArrayType.Index]=kept.ToArray();
        wall.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles,arrays);
        foreach(var (a,b) in new[]{(start,north),(south,end)})
        {
            using var box=new BoxMesh {Size=new(.6f,3.2f,b-a)};
            using var part=box.GetMeshArrays();
            var centre=new Vector3(east,-.6f,(a+b)/2);
            part[(int)Mesh.ArrayType.Vertex]=part[(int)Mesh.ArrayType.Vertex].AsVector3Array().Select(p=>p+centre).ToArray();
            wall.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles,part);
        }
        boundary.Mesh=wall;
    }
}
