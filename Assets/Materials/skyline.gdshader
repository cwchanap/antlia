shader_type spatial;

// The welded skyline has no UVs or normals. Keep the city legible from the island hills
// with cooler walls and a hint of storeys that fades out below screen resolution.
uniform vec4 concrete : source_color;
uniform float roughness;
varying float elevation;

void vertex() {
    elevation = (MODEL_MATRIX * vec4(VERTEX, 1.0)).y;
}

void fragment() {
    vec3 face = normalize(cross(dFdy(VERTEX), dFdx(VERTEX)));
    NORMAL = dot(face, VIEW) < 0.0 ? -face : face;
    vec3 normal = mat3(INV_VIEW_MATRIX) * NORMAL;
    float floor_level = elevation / 3.2;
    float detail = 1.0 - smoothstep(0.2, 0.55, fwidth(floor_level));
    float lintel = smoothstep(0.6, 0.95, fract(floor_level));
    vec3 wall = mix(vec3(0.53, 0.55, 0.54), vec3(0.38, 0.49, 0.54), abs(normal.x));
    wall += (lintel - 0.23) * detail * 0.16;
    ALBEDO = concrete.rgb * mix(wall, vec3(0.75), abs(normal.y));
    ROUGHNESS = roughness;
}
