// Each RGB8 atlas begins with a linear table of tile addresses followed
// by the distinct tiles. Adjacent texels supply a one-pixel filtering border.
uniform vec2 district_pixels = vec2(0.0);

vec3 tile_level(sampler2D atlas, vec2 uv, vec2 size, int start, int edge) {
    vec2 pixel = clamp(uv*size,vec2(0.5),size-0.5);
    // Preserve 8-bit subtexel weights when translating to a distant tile.
    pixel = roundEven(pixel*256.0)/256.0;
    int side = edge-2;
    ivec2 tile = ivec2(floor(pixel/float(side)));
    int key = start + tile.y*int(ceil(size.x/float(side)))+tile.x;
    ivec3 b = ivec3(round(texelFetch(atlas,ivec2(key%4096,key/4096),0).rgb*255.0));
    int id = b.x + (b.y << 8) + (b.z << 16);
    if (id==0) return vec3(0.0);
    int columns = 4096/edge;
    ivec2 page = ivec2(id%columns,id/columns);
    vec2 coords = vec2(page*edge-tile*side)+pixel+1.0;
    return textureLod(atlas,coords/vec2(textureSize(atlas,0)),0.0).rgb;
}

vec3 district_level(sampler2D atlas, vec2 uv, int level) {
    vec2 size = district_pixels / float(1 << level);
    int start = level==0 ? 0 : int(ceil(district_pixels.x/6.0)*ceil(district_pixels.y/6.0));
    return tile_level(atlas,uv,size,start,8);
}
