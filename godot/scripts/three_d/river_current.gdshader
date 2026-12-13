shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never;

uniform float flow_speed = 2.4;
uniform vec2 field_size;
varying vec2 ground_position;

void vertex() {
    ground_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz;
}

void fragment() {
    if (any(lessThan(ground_position, vec2(0.0))) || any(greaterThan(ground_position, field_size))) {
        discard;
    }

    // UV.x is distance downstream and UV.y runs across the water.
    float lane = UV.y * 16.0;
    float lane_id = floor(lane);
    float phase = fract(sin(lane_id * 37.17) * 43758.54);
    float distance = UV.x - TIME * flow_speed;
    float dash = fract(distance / (19.0 + phase * 17.0) + phase);
    float taper = smoothstep(0.02, 0.45, dash) * (1.0 - smoothstep(0.54, 0.69, dash));
    float thread = (1.0 - smoothstep(0.05, 0.20, abs(fract(lane) - 0.5))) * taper;
    float edge = smoothstep(0.0, 0.13, UV.y) * (1.0 - smoothstep(0.87, 1.0, UV.y));
    ALBEDO = vec3(0.45, 0.72, 0.79);
    ALPHA = thread * edge * 0.34;
}
