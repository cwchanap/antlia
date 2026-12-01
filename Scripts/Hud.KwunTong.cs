using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class Hud
{
    private static readonly Rect2 KwunTongGuideArea=new(112,190,920,545);
    private static readonly Rect2 KwunTongOverviewArea=new(1044,478,288,218);
    private static readonly Color KwunTongReturnColor=new("a4caff");
    private SubViewport _kwunTongGuideMap=null!;
    private Main.KwunTongDriveGuide? _plottedKwunTongGuide;
    private Rect2 _kwunTongGuideBounds;
    private GuideTrace _kwunTongOutward,_kwunTongReturn;

    private readonly record struct GuideTrace(Vector2[] Points,Vector2[] Arrows,Vector2[] Dashes);

    private SubViewport BuildKwunTongGuideMap()
    {
        var colors=new[]{new Color("527371"),new Color("485e55"),new Color("8e7957"),new Color("527b85")};
        var widths=new[]{1.8f,2.2f,1.6f,2.6f};
        var map=new SubViewport {Size=(Vector2I)KwunTongGuideArea.Size,TransparentBg=true,Disable3D=true,
            RenderTargetUpdateMode=SubViewport.UpdateMode.Disabled};
        AddChild(map);
        var canvas=new Control();map.AddChild(canvas);
        canvas.Draw+=()=>
        {
            if(_plottedKwunTongGuide==null)return;
            var scale=(Vector2)map.Size/_kwunTongGuideBounds.Size;
            canvas.DrawSetTransform(-_kwunTongGuideBounds.Position*scale,0,scale);
            var batches=BuildRouteMapGeometry(_kwunTongGuideBounds,map.Size,KwunTongGuideArea.Size);
            for(int i=0;i<batches.Length;i++)if(batches[i].Points.Length>1)
                canvas.DrawMultiline(batches[i].Points,colors[i],widths[i]*_kwunTongGuideBounds.Size.X/KwunTongGuideArea.Size.X,true);
        };
        return map;
    }

    private void RefreshKwunTongGuideMap()
    {
        _kwunTongGuideMap.GetChild<Control>(0).QueueRedraw();
        _kwunTongGuideMap.RenderTargetUpdateMode=SubViewport.UpdateMode.Once;
    }

    private Vector2 KwunTongGuidePoint(Vector3 at)=>KwunTongGuideArea.Position+(Flat(at)-_kwunTongGuideBounds.Position)*
        (KwunTongGuideArea.Size.X/_kwunTongGuideBounds.Size.X);

    internal void PrepareKwunTongGuide(Main.KwunTongDriveGuide guide)
    {
        var map=_kwunTongGuideMap??=BuildKwunTongGuideMap();
        if(!ReferenceEquals(_plottedKwunTongGuide,guide))
        {
            var extents=new Rect2(Flat(guide.Outward[0]),Vector2.Zero);
            foreach(var at in guide.Outward.Concat(guide.Return))extents=extents.Expand(Flat(at));
            float aspect=KwunTongGuideArea.Size.X/KwunTongGuideArea.Size.Y;
            float width=Mathf.Max(600,Mathf.Max(extents.Size.X,extents.Size.Y*aspect))*1.22f;
            var size=new Vector2(width,width/aspect);
            _kwunTongGuideBounds=new(extents.GetCenter()-size/2,size);
            _kwunTongOutward=BuildGuideTrace(guide.Outward.Select(KwunTongGuidePoint).ToArray(),false);
            _kwunTongReturn=BuildGuideTrace(guide.Return.Select(KwunTongGuidePoint).ToArray(),true);
            _plottedKwunTongGuide=guide;
            RefreshKwunTongGuideMap();
        }
        var pixels=(Vector2I)(KwunTongGuideArea.Size*GetViewportRect().Size/new Vector2(1440,900)).Ceil();
        if(map.Size!=pixels)
        {
            map.Size=pixels;
            RefreshKwunTongGuideMap();
        }
    }

    private static GuideTrace BuildGuideTrace(Vector2[] points,bool dashed)
    {
        if(points.Length<2)return new(points,Array.Empty<Vector2>(),Array.Empty<Vector2>());
        var along=new float[points.Length];
        for(int i=1;i<points.Length;i++)along[i]=along[i-1]+points[i-1].DistanceTo(points[i]);
        Vector2 Sample(float distance)
        {
            int i=Array.BinarySearch(along,distance);
            if(i>=0)return points[i];
            i=~i;
            return points[i-1].Lerp(points[i],(distance-along[i-1])/(along[i]-along[i-1]));
        }
        var arrowPairs=new List<Vector2>();
        for(float distance=dashed?56:35;distance<along[^1]-12;distance+=78)
        {
            var tip=Sample(distance);var tail=Sample(distance-9);
            var side=(tip-tail).Orthogonal().Normalized()*4;
            arrowPairs.AddRange(new[]{tail+side,tip,tip,tail-side});
        }
        var dashes=new List<Vector2>();
        if(dashed)
            for(int i=1;i<points.Length;i++)
            {
                float from=along[i-1],to=along[i];
                for(float run=Mathf.Floor(from/12)*12;run<to;run+=12)
                {
                    float start=Mathf.Max(run,from),end=Mathf.Min(run+7,to);
                    if(start>=end)continue;
                    dashes.Add(points[i-1].Lerp(points[i],(start-from)/(to-from)));
                    dashes.Add(points[i-1].Lerp(points[i],(end-from)/(to-from)));
                }
            }
        return new(points,arrowPairs.ToArray(),dashes.ToArray());
    }

    private void DrawKwunTongGuide(Main.KwunTongDriveGuide guide)
    {
        PrepareKwunTongGuide(guide);
        DrawRect(new(0,0,1440,900),new Color(.03f,.08f,.08f,.78f));
        Panel(ExpandedMapPanel.Position.X,ExpandedMapPanel.Position.Y,ExpandedMapPanel.Size.X,ExpandedMapPanel.Size.Y);
        Text($"{guide.Shortcut}   {guide.Title}",112,147,24);
        Text("M / ESC  Close map • Driving paused",995,146,15,_muted);
        DrawRect(KwunTongGuideArea,new Color("0b181a"));
        DrawTextureRect(_kwunTongGuideMap.GetTexture(),KwunTongGuideArea,false);
        Text("N ↑",KwunTongGuideArea.End.X-38,214,13,_mint);

        DrawPolyline(_kwunTongOutward.Points,_mint,3.8f,true);
        if(_kwunTongOutward.Arrows.Length>0)DrawMultiline(_kwunTongOutward.Arrows,_mint,2.1f,true);
        if(_kwunTongReturn.Dashes.Length>0)DrawMultiline(_kwunTongReturn.Dashes,KwunTongReturnColor,2.7f,true);
        if(_kwunTongReturn.Arrows.Length>0)DrawMultiline(_kwunTongReturn.Arrows,KwunTongReturnColor,2.1f,true);
        DrawGuidePin(_kwunTongOutward.Points[0],"1");
        DrawGuidePin(_kwunTongOutward.Points[^1],"2");
        if(guide.Return.Length>1)DrawGuidePin(_kwunTongReturn.Points[^1],"3");
        var vehicle=KwunTongGuidePoint(Game.Bus.GlobalPosition);
        if(KwunTongGuideArea.HasPoint(vehicle))DrawMapBus(vehicle);
        else Text("Bus is outside the route map",1053,421,13,_paper);

        bool town=guide.Shortcut==7;
        Text("DIRECTIONS",1053,222,13,_muted);
        DrawLine(new(1053,251),new(1082,251),_mint,3.8f,true);
        Text("Outward",1094,256,15,_mint);
        if(guide.Return.Length>1)
        {
            DrawDashedLine(new(1053,277),new(1082,277),KwunTongReturnColor,2.7f,6,true,true);
            Text("Return",1094,282,15,KwunTongReturnColor);
        }
        Text(town?"1  Ngau Tau Kok":"1  Choi Hung",1053,324,15);
        Text(town?"2  Hoi Yuen Road roundabout":"2  Ngau Tau Kok",1053,350,15);
        if(guide.Return.Length>1)Text(town?"3  Kwun Tong Road westbound":"3  Choi Hung via Lai Yip Street",1053,376,15);

        Text("HONG KONG OVERVIEW",1053,466,12,_muted);
        DrawRect(KwunTongOverviewArea,new Color("0b181a"));
        DrawTextureRect(_miniMap.GetTexture(),KwunTongOverviewArea,false);
        var (origin,scale)=MapTransform(false);
        var locator=KwunTongOverviewArea.Position-MapArea(false).Position+origin+Flat(Game.Bus.GlobalPosition)*scale;
        if(KwunTongOverviewArea.HasPoint(locator))DrawCircle(locator,4,new Color("ffd084"));
    }

    private void DrawGuidePin(Vector2 at,string number)
    {
        DrawCircle(at,9,_panel);
        DrawArc(at,9,0,Mathf.Tau,24,_paper,1.5f,true);
        Text(number,at.X-3.6f,at.Y+4,11,_paper);
    }

    internal void CheckKwunTongGuideMap(Main.KwunTongDriveGuide guide)
    {
        PrepareKwunTongGuide(guide);
        if(_kwunTongOutward.Points.Any(at=>!KwunTongGuideArea.HasPoint(at)) || _kwunTongReturn.Points.Any(at=>!KwunTongGuideArea.HasPoint(at)) ||
            _kwunTongOutward.Arrows.Length<4 || _kwunTongReturn.Arrows.Length<4 || _kwunTongReturn.Dashes.Length<4)
            throw new InvalidOperationException("The local map must fit both signed carriageways and show their direction");
        const string startCard="6  /  Choi Hung → Kowloon Bay → Ngau Tau Kok";
        if(_font.GetStringSize(startCard,HorizontalAlignment.Left,-1,12).X>346)
            throw new InvalidOperationException("The free-drive itinerary name must fit the in-cab HUD");
        GD.Print($"ANTILA_KWUN_TONG_ROUTE_GUIDE_OK: {guide.Shortcut}, selected map with outward arrows, dashed return and distinct map landmarks");
    }
}
