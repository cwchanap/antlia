using Godot;
using System;

public partial class Main
{
    // All fine pixels and filtering borders must match, even when many
    // locations share a single tile or the tile is entirely transparent.
    private static void CheckTerrainTilePixels(Image source,Texture2D tail,Texture2D tiles,TerrainTileLayout layout)
    {
        using var coarse=tail.GetImage();
        using var atlas=tiles.GetImage();
        var data=source.GetData();
        var packed=atlas.GetData();
        var mips=coarse.GetData();
        int edge=layout.Edge,side=layout.Side,width=atlas.GetWidth();
        if(atlas.GetFormat()!=Image.Format.Rgb8 || atlas.HasMipmaps() || coarse.GetFormat()!=Image.Format.Rgb8 ||
           !data.AsSpan((int)source.GetMipmapOffset(layout.Levels)).SequenceEqual(mips))
            throw new Exception($"{layout.Name} texture format or coarse mip chain changed");
        if(packed.Length+mips.Length>layout.BudgetMiB*1024*1024)
            throw new Exception($"{layout.Name} terrain exceeds its {layout.BudgetMiB} MiB image budget");
        int key=0;
        for(int level=0;level<layout.Levels;level++)
        {
            int w=source.GetWidth()>>level,h=source.GetHeight()>>level,offset=(int)source.GetMipmapOffset(level);
            for(int y=0;y<h;y+=side)
            for(int x=0;x<w;x+=side)
            {
                int k=key++*3,id=packed[k]+256*packed[k+1]+65536*packed[k+2];
                int left=id%layout.Columns*edge,top=id/layout.Columns*edge;
                for(int j=0;j<edge;j++)
                {
                    int from=offset+Math.Clamp(y+j-1,0,h-1)*w*3;
                    int to=((top+j)*width+left)*3;
                    for(int i=0;i<edge;i++)
                    {
                        var pixel=data.AsSpan(from+Math.Clamp(x+i-1,0,w-1)*3,3);
                        if(id==0?pixel.ContainsAnyExcept((byte)0):!pixel.SequenceEqual(packed.AsSpan(to+i*3,3)))
                            throw new Exception($"{layout.Name} tile ({x},{y}) mip {level} differs at {i},{j}");
                    }
                }
            }
        }
        GD.Print($"ANTILA_{layout.Name.ToUpperInvariant()}_PIXELS_OK: {key} tiles and borders, {coarse.GetMipmapCount()+1} original coarse levels, {packed.Length+mips.Length} image bytes");
    }
}
