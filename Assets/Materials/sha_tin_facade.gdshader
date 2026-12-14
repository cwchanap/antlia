shader_type spatial;
render_mode cull_back;

uniform sampler2D facade : source_color, filter_linear_mipmap_anisotropic;

// Each half-atlas tile contains two floors. Use continuous gradients at each
// repeat so the windows stay legible on the long estate frontages.
void fragment() {
    vec2 tile = UV2 + vec2(0.005) + fract(UV) * 0.49;
    vec2 dx = dFdx(UV) * 0.49;
    vec2 dy = dFdy(UV) * 0.49;
    ALBEDO = COLOR.rgb;
    if (COLOR.a > 0.5) {
        ALBEDO *= textureGrad(facade, tile, dx, dy).rgb;
    }
    ROUGHNESS = 0.91;
}
