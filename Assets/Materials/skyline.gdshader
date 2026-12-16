shader_type spatial;

// The distant skyline consists of flat, untextured concrete faces.
uniform vec4 concrete : source_color;
uniform float roughness;

void fragment() {
    vec3 face = normalize(cross(dFdy(VERTEX), dFdx(VERTEX)));
    NORMAL = dot(face, VIEW) < 0.0 ? -face : face;
    ALBEDO = concrete.rgb;
    ROUGHNESS = roughness;
}
