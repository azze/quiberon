shader_type spatial;

varying vec3 deck_position;

void vertex() {
    deck_position = VERTEX;
}

void fragment() {
    float across_planks = deck_position.x / 0.62;
    float board = floor(across_planks);
    float variation = fract(sin(board * 31.7) * 43758.54);
    float joint = smoothstep(0.012, 0.037, min(fract(across_planks), 1.0 - fract(across_planks)));
    float grain = sin(deck_position.x * 105.0 + sin(deck_position.z * 2.4 + board) * 1.7);
    vec3 wood = mix(vec3(0.18, 0.102, 0.052), vec3(0.29, 0.185, 0.10), variation);
    ALBEDO = wood * (0.97 + 0.06 * grain) * mix(0.43, 1.0, joint);
    ROUGHNESS = 0.88;
}
