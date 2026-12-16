using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class Main
{
    // Only the two finest levels need paging. Keep the original smaller mips for
    // distant views and as a safe fallback while a new row is being uploaded.
    private const int PageSize=256, PageEdge=PageSize+2, PageBytes=PageEdge*PageEdge*2;
    private const int FineGrid=7, MediumGrid=5, PageSlots=FineGrid*FineGrid+MediumGrid*MediumGrid;
    private readonly Dictionary<Vector2I,byte[]> _harbourTiles=new();
    private readonly Vector2I?[] _residentTiles=new Vector2I?[PageSlots];
    private readonly Queue<(Vector2I Tile,int Slot)> _tileUploads=new();
    private GDScript _tileCodec=null!;
    private static readonly StringName PackTile="pack_tile",UnpackTile="unpack_tile";
    private Vector2I _harbourPixels;
    private Vector2I _pageFocus=new(int.MinValue,int.MinValue);
    private ImageTexture? _harbourTail,_pageLookup;
    private Texture2DArray _harbourPages=null!;
    private Image _pageTable=null!;

    private static int PageCount(int pixels)=>(pixels+PageSize-1)/PageSize;

    private void PrepareHarbourPages()
    {
        SelectTerrainMaskMode();
        if(_terrainMaskMode!=TerrainMaskMode.Runtime)return;
        // Decode the validated DVC resource once, before building the rest of the
        // world. The CPU backing store is independently compressed per tile.
        using var source=LoadHarbourRg8(HarbourBounds);
        using var image=source.GetImage();
        _harbourPixels=image.GetSize();
        int rows=PageCount(_harbourPixels.Y);
        _pageTable=Image.CreateEmpty(PageCount(_harbourPixels.X),rows+PageCount(_harbourPixels.Y/2),false,Image.Format.R8);
        _pageTable.Fill(Colors.Black);
        _pageLookup=ImageTexture.CreateFromImage(_pageTable);
        _tileCodec=GD.Load<GDScript>("res://Scripts/HarbourTileCodec.gd");
        using var pixels=Variant.From(image);
        for(int level=0;level<2;level++)
        {
            int w=image.GetWidth(),h=image.GetHeight();
            for(int y=0;y<PageCount(h);y++)
            for(int x=0;x<PageCount(w);x++)
            {
                // One texel of neighbours preserves bilinear filtering. The
                // shader clamps outer edges to the last valid texel centre.
                var region=new Rect2I(x*PageSize-1,y*PageSize-1,PageEdge,PageEdge);
                using var packed=_tileCodec.Call(PackTile,pixels,region);
                var bytes=packed.AsByteArray();
                if(bytes.Length==0)throw new Exception($"Cannot pack harbour tile {x},{y} at level {level}");
                _harbourTiles.Add(new(x,y+level*rows),bytes);
            }
            // With mipmaps, ShrinkX2 discards the top level and keeps the
            // original lower levels. No full-size managed copy is needed.
            image.ShrinkX2();
        }
        _harbourTail=ImageTexture.CreateFromImage(image);
        using var blank=Image.CreateEmpty(PageEdge,PageEdge,false,Image.Format.Rg8);
        var layers=new Godot.Collections.Array<Image>();
        for(int i=0;i<PageSlots;i++)layers.Add(blank);
        _harbourPages=new Texture2DArray();
        if(_harbourPages.CreateFromImages(layers)!=Error.Ok)throw new Exception("Cannot allocate harbour tile cache");
        GD.Print($"ANTILA_HARBOUR_PAGES: {PageSlots}/{_harbourTiles.Count} slots, {_harbourTiles.Values.Sum(b=>b.Length)} compressed bytes");
    }

    private void BindHarbourPages()
    {
        if(_harbourTail==null)return;
        _terrain.SetShaderParameter("harbour_pixels",(Vector2)_harbourPixels);
        _terrain.SetShaderParameter("harbour_lookup",_pageLookup!);
        _terrain.SetShaderParameter("harbour_pages",_harbourPages);
    }

    private Image DecodeHarbourTile(Vector2I key)
    {
        // Release the native argument as soon as the image owns the pixels.
        using var packed=Variant.From(_harbourTiles[key]);
        using var page=_tileCodec.Call(UnpackTile,packed,PageEdge);
        return page.As<Image>()??throw new Exception($"Cannot unpack harbour tile {key}");
    }

    private void UpdateHarbourPages(Vector3 position,bool immediate)
    {
        if(_harbourTail==null)return;
        var uv=(new Vector2(position.X,position.Z)-HarbourBounds.Position)/HarbourBounds.Size;
        var focus=(Vector2I)(uv*(Vector2)_harbourPixels/PageSize).Floor();
        if(focus!=_pageFocus)
        {
            _pageFocus=focus;
            _tileUploads.Clear();
            // Each square maps one-to-one to a ring of slots. Moving one tile
            // reuses all overlapping rows and invalidates only the outgoing edge.
            for(int level=0;level<2;level++)
            {
                int grid=level==0?FineGrid:MediumGrid;
                int first=level==0?0:FineGrid*FineGrid;
                int offset=level*PageCount(_harbourPixels.Y);
                for(int r=0;r<=grid/2;r++)
                for(int j=-r;j<=r;j++)
                for(int i=-r;i<=r;i++)
                {
                    if(Math.Max(Math.Abs(i),Math.Abs(j))!=r)continue;
                    int x=(focus.X>>level)+i,y=(focus.Y>>level)+j;
                    if(x<0 || y<0 || x>=PageCount(_harbourPixels.X>>level) || y>=PageCount(_harbourPixels.Y>>level))continue;
                    var key=new Vector2I(x,y+offset);
                    int slot=first+x%grid+(y%grid)*grid;
                    if(_residentTiles[slot]!=key)_tileUploads.Enqueue((key,slot));
                }
            }
        }
        if(_tileUploads.Count==0)return;
        int budget=immediate?PageSlots:2;
        while(budget-->0 && _tileUploads.TryDequeue(out var upload))
        {
            var (key,slot)=upload;
            using var page=DecodeHarbourTile(key);
            _harbourPages.UpdateLayer(page,slot);
            if(_residentTiles[slot] is Vector2I previous)_pageTable.SetPixelv(previous,Colors.Black);
            _residentTiles[slot]=key;
            _pageTable.SetPixelv(key,new Color((slot+1)/255f,0,0));
        }
        _pageLookup!.Update(_pageTable);
    }

    // Whole-map validation tools read the original resolution, including sites
    // outside the driving window. No dense copy survives the survey.
    private Image HarbourSurveyImage()
    {
        if(_harbourTail==null)return _terrain.GetShaderParameter("harbour_mask").As<Texture2D>().GetImage();
        using var texture=LoadHarbourRg8(HarbourBounds);
        return texture.GetImage();
    }
}
