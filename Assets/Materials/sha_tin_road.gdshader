shader_type spatial;
render_mode cull_back;

uniform sampler2D asphalt : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
varying vec2 plan;

void vertex() {
    plan = (MODEL_MATRIX * vec4(VERTEX,1.0)).xz;
}

// UV is metres across and along a section. UV2 holds the section half-width
// and distance to a junction. Keep markings in the same surface as the road.
void fragment() {
    vec3 base = texture(asphalt, plan/3.0).rgb;
    float filter_width = max(0.012, fwidth(UV.x)*0.6);
    float line = 1.0-smoothstep(0.065-filter_width, 0.065+filter_width, abs(UV.x));
    float dash = 1.0-smoothstep(1.15, 1.24, abs(mod(UV.y,6.0)-3.0));
    float margin = abs(abs(UV.x)-UV2.x+0.47);
    float edge = 1.0-smoothstep(0.072-filter_width, 0.072+filter_width, margin);
    float paint = max(edge,line*dash)*smoothstep(4.8,5.0,UV2.y);
    ALBEDO = mix(base, vec3(0.83,0.81,0.71), paint*(1.0-smoothstep(0.12,0.6,filter_width)));
    ROUGHNESS = 0.94;
}
