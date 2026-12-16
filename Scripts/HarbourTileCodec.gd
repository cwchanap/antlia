extends RefCounted

# Keep raw RG8 buffers on the Godot side of the .NET boundary. Only the
# compressed bytes cross it. Returning raw bytes would allocate 130 KiB per tile.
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
