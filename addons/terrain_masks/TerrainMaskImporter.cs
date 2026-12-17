#if TOOLS
using Godot;
using System;
using System.Collections.Generic;
using System.Security.Cryptography;

[Tool]
public partial class TerrainMaskImporter : EditorImportPlugin
{
    public override int _GetFormatVersion()=>2;
    public override string _GetImporterName()=>"antila.terrain_mask";
    public override string _GetVisibleName()=>"Antila Terrain Mask";
    public override string[] _GetRecognizedExtensions()=>["antmask"];
    public override string _GetSaveExtension()=>"res";
    public override string _GetResourceType()=>"ImageTexture";
    public override int _GetPresetCount()=>1;
    public override string _GetPresetName(int index)=>"Default";
    public override Godot.Collections.Array<Godot.Collections.Dictionary> _GetImportOptions(string path,int index)=>[];
    public override bool _GetOptionVisibility(string path,StringName name,Godot.Collections.Dictionary options)=>true;

    private sealed class TileComparer : IEqualityComparer<byte[]>
    {
        public bool Equals(byte[]? x,byte[]? y)=>x.AsSpan().SequenceEqual(y);
        public int GetHashCode(byte[] tile)
        {
            var hash=new HashCode();
            hash.AddBytes(tile);
            return hash.ToHashCode();
        }
    }

    // One RGB8 texture holds the linear tile index followed by a bank of
    // bordered tiles. Index zero lets the shader skip empty areas.
    private static Image Pack(Image image,byte[] source,TerrainTileLayout layout)
    {
        const int width=TerrainTileLayout.Width;
        int edge=layout.Edge,side=layout.Side,columns=layout.Columns;
        var ids=new Dictionary<byte[],int>(new TileComparer());
        var lookup=new List<int>();
        var tile=new byte[edge*edge*3];
        for(int level=0;level<layout.Levels;level++)
        {
            int w=image.GetWidth()>>level,h=image.GetHeight()>>level,offset=checked((int)image.GetMipmapOffset(level));
            for(int y=0;y<h;y+=side)
            for(int x=0;x<w;x+=side)
            {
                for(int j=0;j<edge;j++)
                {
                    int row=offset+Math.Clamp(y+j-1,0,h-1)*w*3;
                    if(x>0 && x+side<w)
                        source.AsSpan(row+(x-1)*3,edge*3).CopyTo(tile.AsSpan(j*edge*3));
                    else for(int i=0;i<edge;i++)
                        source.AsSpan(row+Math.Clamp(x+i-1,0,w-1)*3,3).CopyTo(tile.AsSpan((j*edge+i)*3));
                }
                if(!ids.TryGetValue(tile,out int id))
                {
                    id=ids.Count;
                    ids.Add(tile,id);
                    tile=new byte[edge*edge*3];
                }
                lookup.Add(id);
            }
        }
        int firstRow=(lookup.Count+width*edge-1)/(width*edge);
        int height=(firstRow+(ids.Count+columns-1)/columns)*edge;
        int tailBytes=source.Length-checked((int)image.GetMipmapOffset(layout.Levels));
        if(height>8192 || (long)width*height*3+tailBytes>layout.BudgetMiB*1024*1024)
            throw new InvalidOperationException($"{layout.Name} mask exceeds the {layout.BudgetMiB} MiB image budget");
        if(!ids.TryGetValue(new byte[edge*edge*3],out int empty))empty=-1;
        var data=new byte[width*height*3];
        for(int i=0;i<lookup.Count;i++)
        {
            if(lookup[i]==empty)continue;
            int id=lookup[i]+firstRow*columns;
            data[3*i]=(byte)id;data[3*i+1]=(byte)(id>>8);data[3*i+2]=(byte)(id>>16);
        }
        foreach(var (block,id) in ids)
        {
            int x=id%columns*edge,y=(firstRow+id/columns)*edge;
            for(int j=0;j<edge;j++)
                block.AsSpan(j*edge*3,edge*3).CopyTo(data.AsSpan(((y+j)*width+x)*3));
        }
        GD.Print($"ANTILA_{layout.Name.ToUpperInvariant()}_PACKED: {ids.Count}/{lookup.Count} distinct tiles, {width}x{height} RGB8");
        return Image.CreateFromData(width,height,false,Image.Format.Rgb8,data);
    }

    public override Error _Import(string sourceFile,string savePath,Godot.Collections.Dictionary options,
        Godot.Collections.Array<string> platformVariants,Godot.Collections.Array<string> genFiles)
    {
        if(sourceFile.GetFile()=="harbour-rg8.antmask")return ImportHarbour(sourceFile,savePath);
        var layout=sourceFile.GetFile() switch
        {
            "surface_mask.antmask"=>TerrainTileLayout.District,
            "recreation_mask.antmask"=>TerrainTileLayout.Parks,
            _=>throw new InvalidOperationException($"Unknown terrain file {sourceFile}")
        };
        using var image=new Image();
        if(image.LoadPngFromBuffer(FileAccess.GetFileAsBytes(sourceFile.GetBaseName()+".png"))!=Error.Ok ||
            image.GetFormat()!=Image.Format.Rgb8 || image.GenerateMipmaps()!=Error.Ok)return Error.InvalidData;
        if(layout==TerrainTileLayout.District && (image.GetWidth()%4!=0 || image.GetHeight()%4!=0))
        {
            GD.PushError("The district mask needs whole quarter-size dimensions for native mip filtering.");
            return Error.InvalidData;
        }
        var bytes=image.GetData();
        string digest=Convert.ToHexString(SHA256.HashData(bytes));
        if(digest!=FileAccess.GetFileAsString(sourceFile).Trim())
        {
            string label=layout==TerrainTileLayout.District?"District":"Recreation";
            GD.PushError($"{label} mask differs from its bake. Check {sourceFile.GetBaseName()}.png and the DVC checkout.");
            return Error.InvalidData;
        }
        using var packed=Pack(image,bytes,layout);
        using var atlas=ImageTexture.CreateFromImage(packed);
        for(int i=0;i<layout.Levels;i++)image.ShrinkX2();
        using var tail=ImageTexture.CreateFromImage(image);
        tail.SetMeta(layout.Key,atlas);
        tail.SetMeta("source_sha256",digest);
        return ResourceSaver.Save(tail,savePath+".res",ResourceSaver.SaverFlags.Compress);
    }

    private static Error ImportHarbour(string sourceFile,string savePath)
    {
        string path=sourceFile.GetBaseName()+".res",digest=FileAccess.GetSha256(path).ToUpperInvariant();
        if(digest.Length!=64 || digest!=FileAccess.GetFileAsString(sourceFile).Trim())
        {
            GD.PushError("Harbour texture differs from its bake. Check harbour-rg8.res and the DVC checkout.");
            return Error.InvalidData;
        }
        // A rebake can replace a resource that is still open in the inspector.
        using var source=ResourceLoader.Load<ImageTexture>(path,cacheMode:ResourceLoader.CacheMode.IgnoreDeep);
        if(source==null || source.GetFormat()!=Image.Format.Rg8)return Error.InvalidData;
        using var image=source.GetImage();
        using var codec=GD.Load<GDScript>("res://Scripts/HarbourTileCodec.gd");
        using var value=codec.Call("prepare_pages",image,Main.PageSize);
        using var tail=value.As<ImageTexture>();
        if(tail==null)return Error.InvalidData;
        tail.SetMeta("source_sha256",digest);
        GD.Print($"ANTILA_HARBOUR_PACKED: {tail.GetWidth()}x{tail.GetHeight()} mip tail and compressed tiles");
        return ResourceSaver.Save(tail,savePath+".res",ResourceSaver.SaverFlags.Compress);
    }
}
#endif
