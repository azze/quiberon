shader_type spatial;
render_mode unshaded, cull_disabled;

// UVs are battlefield metres, so gravel keeps its scale across river segments.
const vec3 gravel = vec3(0.55, 0.60, 0.45);
const vec3 water = vec3(0.34, 0.56, 0.56);

void fragment() {
    vec2 bed = UV * vec2(0.64, 1.1);
    float bars = sin(bed.y + 1.4 * sin(bed.x * 0.45)) * 0.5 + 0.5;
    float pebble = sin(bed.x * 7.0 + cos(bed.y * 5.0)) * sin(bed.y * 6.0);
    float detail = 1.0 - smoothstep(0.05, 0.4, length(fwidth(bed)));
    vec3 tint = mix(gravel, water, 0.43 + 0.23 * bars + 0.09 * pebble * detail);
    ALBEDO = OUTPUT_IS_SRGB ? tint : pow(tint, vec3(2.2));
}
