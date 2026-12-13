shader_type spatial;
render_mode cull_disabled;

varying vec2 field_position;

void vertex() {
    field_position = VERTEX.xz;
}

void fragment() {
    float row = sin(field_position.y * 8.0 + sin(field_position.x * 0.41) * 0.45);
    float grain = sin(field_position.x * 13.7 + field_position.y * 19.3);
    ALBEDO = COLOR.rgb * (0.94 + 0.05 * row + 0.025 * grain);
    ROUGHNESS = 0.92;
}
