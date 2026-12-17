using Godot;
using System;
using System.Collections.Generic;

public partial class Main
{
    // Only the two finest levels need paging. Keep the original smaller mips for
    // distant views and as a safe fallback while a new row is being uploaded.
    internal const string HarbourPagesPath=TerrainMaskAssetPath+"harbour-rg8.antmask";
    private const string HarbourCodecPath="res://Scripts/HarbourTileCodec.gd";
    internal const int PageSize=256;
    private const int PageEdge=PageSize+2, PageBytes=PageEdge*PageEdge*2;
    private const int FineGrid=7, MediumGrid=5, PageSlots=FineGrid*FineGrid+MediumGrid*MediumGrid;
    private Godot.Collections.Dictionary<Vector2I,Variant> _harbourTiles=null!;
    private readonly Vector2I?[] _residentTiles=new Vector2I?[PageSlots];
    private readonly Queue<(Vector2I Tile,int Slot)> _tileUploads=new();
    private GDScript _tileCodec=null!;
    private static readonly StringName UnpackTile="unpack_tile";
    private Vector2I _harbourPixels;
    private Vector2I _pageFocus=new(int.MinValue,int.MinValue);
    private ImageTexture? _harbourTail,_pageLookup;
    private Texture2DArray _harbourPages=null!;
    private Image _pageTable=null!;

    private static int PageCount(int pixels)=>(pixels+PageSize-1)/PageSize;

    private static ImageTexture LoadHarbourPages(HarbourRg8AssetInfo asset,out Godot.Collections.Dictionary<Vector2I,Variant> tiles)
    {
        var tail=GD.Load<ImageTexture>(HarbourPagesPath)??throw new Exception("Missing imported harbour pages");
        using var pages=tail.GetMeta("pages");
        using var hash=tail.GetMeta("source_sha256");
        int count=PageCount(asset.Width)*PageCount(asset.Height)+PageCount(asset.Width/2)*PageCount(asset.Height/2);
        tiles=pages.AsGodotDictionary<Vector2I,Variant>();
        if(hash.AsString()!=asset.ResourceSha256 || tail.GetFormat()!=Image.Format.Rg8 ||
           tail.GetWidth()!=asset.Width/4 || tail.GetHeight()!=asset.Height/4 || tiles.Count!=count)
            throw new Exception("Harbour pages differ from the validated RG8 source. Reimport harbour-rg8.antmask.");
        return tail;
    }

    private void PrepareHarbourPages()
    {
        SelectTerrainMaskMode();
        if(_terrainMaskMode!=TerrainMaskMode.Runtime)return;
        // Keep the original DVC and road checks, but never upload or read back
        // the full-size source in a drive. The importer has already split it.
        var asset=VerifyHarbourRg8(HarbourBounds);
        _harbourPixels=new(asset.Width,asset.Height);
        _harbourTail=LoadHarbourPages(asset,out _harbourTiles);
        int rows=PageCount(_harbourPixels.Y);
        _pageTable=Image.CreateEmpty(PageCount(_harbourPixels.X),rows+PageCount(_harbourPixels.Y/2),false,Image.Format.R8);
        _pageTable.Fill(Colors.Black);
        _pageLookup=ImageTexture.CreateFromImage(_pageTable);
        _tileCodec=GD.Load<GDScript>(HarbourCodecPath);
        using var blank=Image.CreateEmpty(PageEdge,PageEdge,false,Image.Format.Rg8);
        var layers=new Godot.Collections.Array<Image>();
        for(int i=0;i<PageSlots;i++)layers.Add(blank);
        _harbourPages=new Texture2DArray();
        if(_harbourPages.CreateFromImages(layers)!=Error.Ok)throw new Exception("Cannot allocate harbour tile cache");
        GD.Print($"ANTILA_HARBOUR_PAGES: {PageSlots}/{_harbourTiles.Count} slots, {_harbourTail.GetMeta("compressed_bytes").AsInt64()} compressed bytes");
    }

    private void BindHarbourPages()
    {
        if(_harbourTail==null)return;
        _terrain.SetShaderParameter("harbour_pixels",(Vector2)_harbourPixels);
        _terrain.SetShaderParameter("harbour_lookup",_pageLookup!);
        _terrain.SetShaderParameter("harbour_pages",_harbourPages);
    }

    private Image DecodeHarbourTile(Vector2I key)=>UnpackHarbourTile(_tileCodec,_harbourTiles,key);

    private static Image UnpackHarbourTile(GDScript codec,Godot.Collections.Dictionary<Vector2I,Variant> tiles,Vector2I key)
    {
        // Neither compressed nor decoded buffers cross into managed memory.
        using var packed=tiles[key];
        using var page=codec.Call(UnpackTile,packed,PageEdge);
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
