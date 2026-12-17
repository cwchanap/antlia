@tool
extends RefCounted

# Run once during import. The texture owns the compressed page dictionary
# so unloading the resource releases both the fine tiles and the coarse image.
static func prepare_pages(source: Image, page_size: int) -> ImageTexture:
    var pages: Dictionary[Vector2i, Variant] = {}
    var rows := ceili(float(source.get_height())/page_size)
    var edge := page_size+2
    var total := 0
    for level in 2:
        for y in ceili(float(source.get_height())/page_size):
            for x in ceili(float(source.get_width())/page_size):
                var region := Rect2i(x*page_size-1,y*page_size-1,edge,edge)
                var packed := pack_tile(source,region)
                if packed.is_empty(): return null
                pages[Vector2i(x,y+level*rows)] = packed
                total += packed.size()
        # With mipmaps, shrink_x2 keeps the original lower levels.
        source.shrink_x2()
    var tail := ImageTexture.create_from_image(source)
    tail.set_meta("pages",pages)
    tail.set_meta("compressed_bytes",total)
    return tail

static func pack_tile(source: Image, region: Rect2i) -> PackedByteArray:
    # get_region() would also copy a full mip chain into every tile.
    var tile := Image.create_empty(region.size.x, region.size.y, false, Image.FORMAT_RG8)
    tile.blit_rect(source, region, Vector2i.ZERO)
    return tile.get_data().compress(FileAccess.COMPRESSION_ZSTD)

static func unpack_tile(data: PackedByteArray, edge: int) -> Image:
    var size := 2 * edge * edge
    var pixels := data.decompress(size, FileAccess.COMPRESSION_ZSTD)
    if pixels.size() != size:
        return null
    return Image.create_from_data(edge, edge, false, Image.FORMAT_RG8, pixels)
