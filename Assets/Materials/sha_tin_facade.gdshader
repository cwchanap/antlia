shader_type spatial;
render_mode cull_back;

uniform sampler2D facade : source_color, filter_linear_mipmap_anisotropic;

// The two heights are measured above and below the podium. UV.y is
// distance below the roof on these walls, in metres.
varying flat vec2 wall;

void vertex() {
    wall = CUSTOM0.xy;
}

float rows(float depth, float height) {
    return depth * max(1.0, round(height / 6.4)) / max(height, 0.01);
}

// Each half-atlas tile contains two floors. Use continuous gradients at each
// repeat so the windows stay legible on the long estate frontages.
void fragment() {
    vec2 repeat_uv = UV;
    float finish = COLOR.a;
    ALBEDO = COLOR.rgb;
    if (wall.x > 0.0 && finish > 0.5) {
        repeat_uv.y = rows(UV.y - 0.36, wall.x - 0.36);
        if (UV.y < 0.36) {
            finish = 0.0;
            ALBEDO = vec3(136.0, 139.0, 133.0) / 255.0;
        } else if (UV.y > wall.x) {
            float depth = UV.y - wall.x;
            finish = 0.0;
            if (wall.y <= 2.0) {
                ALBEDO = vec3(135.0, 133.0, 128.0) / 255.0;
            } else if (depth < 0.29) {
                ALBEDO = vec3(119.0, 124.0, 115.0) / 255.0;
            } else {
                finish = 0.25;
                ALBEDO = vec3(169.0, 172.0, 157.0) / 255.0;
                repeat_uv.y = rows(depth - 0.29, wall.y - 0.29);
            }
        }
    }
    vec2 tile = UV2 + vec2(0.005) + fract(repeat_uv) * 0.49;
    vec2 dx = dFdx(repeat_uv) * 0.49;
    vec2 dy = dFdy(repeat_uv) * 0.49;
    if (finish > 0.5) {
        ALBEDO *= textureGrad(facade, tile, dx, dy).rgb;
    } else if (finish > 0.1) {
        // Glazed lower storeys with inset metal uprights and concrete piers.
        vec2 bay = fract(repeat_uv);
        vec2 distance_to_edge = min(bay, 1.0 - bay);
        float glass = smoothstep(0.043, 0.052, distance_to_edge.x) * smoothstep(0.08, 0.1, distance_to_edge.y);
        vec3 glazing = mix(vec3(0.085, 0.16, 0.16), vec3(0.018, 0.042, 0.05), bay.y);
        float mullion = abs(fract(bay.x * 4.0 + 0.5) - 0.5);
        if (mullion < 0.03 || abs(bay.y - 0.28) < 0.012) glazing = vec3(0.18, 0.20, 0.19);
        float fade = 1.0 - smoothstep(0.01, 0.14, length(dx) + length(dy));
        ALBEDO = mix(ALBEDO, glazing, glass * fade);
    }
    ROUGHNESS = 0.91;
}
