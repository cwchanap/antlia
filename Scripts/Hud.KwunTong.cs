using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class Hud
{
    private static readonly Rect2 FreeDriveGuideArea=new(112,190,920,545);
    private static readonly Rect2 FreeDriveOverviewArea=new(1044,478,288,218);
    private static readonly Color FreeDriveReturnColor=new("a4caff");
    private SubViewport _freeDriveGuideMap=null!;
    private Main.FreeDriveGuide? _plottedFreeDriveGuide;
    private Rect2 _freeDriveGuideBounds;
    private GuideTrace _freeDriveOutward,_freeDriveReturn;

    private readonly record struct GuideTrace(Vector2[] Points,Vector2[] Arrows,Vector2[] Dashes);

    private SubViewport BuildFreeDriveGuideMap()
    {
        var colors=new[]{new Color("527371"),new Color("485e55"),new Color("8e7957"),new Color("527b85")};
        var widths=new[]{1.8f,2.2f,1.6f,2.6f};
        var map=new SubViewport {Size=(Vector2I)FreeDriveGuideArea.Size,TransparentBg=true,Disable3D=true,
            RenderTargetUpdateMode=SubViewport.UpdateMode.Disabled};
        AddChild(map);
        var canvas=new Control();map.AddChild(canvas);
        canvas.Draw+=()=>
        {
            if(_plottedFreeDriveGuide==null)return;
            var scale=(Vector2)map.Size/_freeDriveGuideBounds.Size;
            canvas.DrawSetTransform(-_freeDriveGuideBounds.Position*scale,0,scale);
            var batches=BuildRouteMapGeometry(_freeDriveGuideBounds,map.Size,FreeDriveGuideArea.Size);
            for(int i=0;i<batches.Length;i++)if(batches[i].Points.Length>1)
                canvas.DrawMultiline(batches[i].Points,colors[i],widths[i]*_freeDriveGuideBounds.Size.X/FreeDriveGuideArea.Size.X,true);
        };
        return map;
    }

    private void RefreshFreeDriveGuideMap()
    {
        _freeDriveGuideMap.GetChild<Control>(0).QueueRedraw();
        _freeDriveGuideMap.RenderTargetUpdateMode=SubViewport.UpdateMode.Once;
    }

    private Vector2 FreeDriveGuidePoint(Vector3 at)=>FreeDriveGuideArea.Position+(Flat(at)-_freeDriveGuideBounds.Position)*
        (FreeDriveGuideArea.Size.X/_freeDriveGuideBounds.Size.X);

    internal void PrepareFreeDriveGuide(Main.FreeDriveGuide guide)
    {
        var map=_freeDriveGuideMap??=BuildFreeDriveGuideMap();
        if(!ReferenceEquals(_plottedFreeDriveGuide,guide))
        {
            var extents=new Rect2(Flat(guide.Outward[0]),Vector2.Zero);
            foreach(var at in guide.Outward.Concat(guide.Return))extents=extents.Expand(Flat(at));
            float aspect=FreeDriveGuideArea.Size.X/FreeDriveGuideArea.Size.Y;
            float width=Mathf.Max(600,Mathf.Max(extents.Size.X,extents.Size.Y*aspect))*1.22f;
            var size=new Vector2(width,width/aspect);
            _freeDriveGuideBounds=new(extents.GetCenter()-size/2,size);
            _freeDriveOutward=BuildGuideTrace(guide.Outward.Select(FreeDriveGuidePoint).ToArray(),false);
            _freeDriveReturn=BuildGuideTrace(guide.Return.Select(FreeDriveGuidePoint).ToArray(),true);
            _plottedFreeDriveGuide=guide;
            RefreshFreeDriveGuideMap();
        }
        var pixels=(Vector2I)(FreeDriveGuideArea.Size*GetViewportRect().Size/new Vector2(1440,900)).Ceil();
        if(map.Size!=pixels)
        {
            map.Size=pixels;
            RefreshFreeDriveGuideMap();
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

    private void DrawFreeDriveGuide(Main.FreeDriveGuide guide)
    {
        PrepareFreeDriveGuide(guide);
        DrawRect(new(0,0,1440,900),new Color(.03f,.08f,.08f,.78f));
        Panel(ExpandedMapPanel.Position.X,ExpandedMapPanel.Position.Y,ExpandedMapPanel.Size.X,ExpandedMapPanel.Size.Y);
        Text($"{guide.Shortcut}   {guide.Title}",112,147,24);
        Text("M / ESC  Close map • Driving paused",995,146,15,_muted);
        if(guide.IsInfill)Text("Shift+M  Hong Kong overview",995,169,13,_mint);
        DrawRect(FreeDriveGuideArea,new Color("0b181a"));
        DrawTextureRect(_freeDriveGuideMap.GetTexture(),FreeDriveGuideArea,false);
        Text("N ↑",FreeDriveGuideArea.End.X-38,214,13,_mint);

        DrawPolyline(_freeDriveOutward.Points,_mint,3.8f,true);
        if(_freeDriveOutward.Arrows.Length>0)DrawMultiline(_freeDriveOutward.Arrows,_mint,2.1f,true);
        if(_freeDriveReturn.Dashes.Length>0)DrawMultiline(_freeDriveReturn.Dashes,FreeDriveReturnColor,2.7f,true);
        if(_freeDriveReturn.Arrows.Length>0)DrawMultiline(_freeDriveReturn.Arrows,FreeDriveReturnColor,2.1f,true);
        DrawGuidePin(_freeDriveOutward.Points[0],"1");
        DrawGuidePin(_freeDriveOutward.Points[^1],"2");
        if(guide.Return.Length>1)DrawGuidePin(_freeDriveReturn.Points[^1],"3");
        var vehicle=FreeDriveGuidePoint(Game.Bus.GlobalPosition);
        if(FreeDriveGuideArea.HasPoint(vehicle))DrawMapBus(vehicle);
        else Text("Bus is outside the route map",1053,421,13,_paper);

        Text("DIRECTIONS",1053,222,13,_muted);
        DrawLine(new(1053,251),new(1082,251),_mint,3.8f,true);
        Text(guide.IsInfill?"Route":"Outward",1094,256,15,_mint);
        if(guide.Return.Length>1)
        {
            DrawDashedLine(new(1053,277),new(1082,277),FreeDriveReturnColor,2.7f,6,true,true);
            Text("Return",1094,282,15,FreeDriveReturnColor);
        }
        Text($"1  {guide.StartLabel}",1053,324,15);
        Text($"2  {guide.FinishLabel}",1053,350,15);
        if(guide.Return.Length>1)Text($"3  {guide.ReturnLabel}",1053,376,15);

        Text("HONG KONG OVERVIEW",1053,466,12,_muted);
        DrawRect(FreeDriveOverviewArea,new Color("0b181a"));
        DrawTextureRect(_miniMap.GetTexture(),FreeDriveOverviewArea,false);
        var (origin,scale)=MapTransform(false);
        var locator=FreeDriveOverviewArea.Position-MapArea(false).Position+origin+Flat(Game.Bus.GlobalPosition)*scale;
        if(FreeDriveOverviewArea.HasPoint(locator))DrawCircle(locator,4,new Color("ffd084"));
    }

    private void DrawGuidePin(Vector2 at,string number)
    {
        DrawCircle(at,9,_panel);
        DrawArc(at,9,0,Mathf.Tau,24,_paper,1.5f,true);
        Text(number,at.X-3.6f,at.Y+4,11,_paper);
    }

    private static string FreeDriveCabLabel(Main.FreeDriveGuide guide)=>$"{guide.Shortcut}  /  {guide.CabTitle??guide.Title}";

    internal void CheckFreeDriveGuideMap(Main.FreeDriveGuide guide)
    {
        PrepareFreeDriveGuide(guide);
        if(_freeDriveOutward.Points.Any(at=>!FreeDriveGuideArea.HasPoint(at)) || _freeDriveReturn.Points.Any(at=>!FreeDriveGuideArea.HasPoint(at)) ||
            _freeDriveOutward.Arrows.Length<4 || (guide.Return.Length>1 && (_freeDriveReturn.Arrows.Length<4 || _freeDriveReturn.Dashes.Length<4)))
            throw new InvalidOperationException("The local map must fit the signed route and show its direction");
        void CheckFont(Font font)
        {
            float Width(string label,int size)=>font.GetStringSize(label,HorizontalAlignment.Left,-1,size).X;
            if(Width(FreeDriveCabLabel(guide),12)>346 || Width($"{guide.Shortcut}   {guide.Title}",24)>867 ||
                Width($"1  {guide.StartLabel}",15)>295 || Width($"2  {guide.FinishLabel}",15)>295 || Width($"3  {guide.ReturnLabel}",15)>295)
                throw new InvalidOperationException($"The free-drive itinerary labels must fit in {font.GetFontName()}");
        }
        CheckFont(_font);
        using var fallback=new SystemFont {FontNames=new[]{"DejaVu Sans","sans-serif"}};
        if(fallback.GetFontName()!=_font.GetFontName())CheckFont(fallback);
        if(guide.IsInfill)GD.Print($"ANTILA_KOWLOON_INFILL_GUIDE_OK: {guide.Shortcut}, signed route arrows, endpoint labels and normal/fallback fonts");
        else GD.Print($"ANTILA_KWUN_TONG_ROUTE_GUIDE_OK: {guide.Shortcut}, selected map with outward arrows, dashed return and distinct map landmarks");
    }
}
