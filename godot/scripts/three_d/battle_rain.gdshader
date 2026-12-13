shader_type spatial;
render_mode unshaded, cull_disabled, shadows_disabled, depth_draw_never, fog_disabled;

// Each instance draws one streak from a jittered world cell. The camera only
// picks which cells to draw. Existing drops keep their world trajectory as it pans.
uniform int cells_per_axis = 16;
varying float strength;

vec3 jitter(vec3 cell) {
	vec3 p = fract(cell * vec3(.1031, .1030, .0973));
	p += dot(p, p.yxz + 33.33);
	return fract((p.xxy + p.yzz) * p.zyx);
}

void vertex() {
	int plane = cells_per_axis * cells_per_axis;
	int count = plane * cells_per_axis;
	int level = INSTANCE_ID / count;
	int index = INSTANCE_ID % count;
	vec3 slot = vec3(float(index % cells_per_axis), float(index / cells_per_axis % cells_per_axis), float(index / plane));
	bool orthographic = abs(PROJECTION_MATRIX[3][3]) > .5;
	float cell_size = 3.5;
	float layer_alpha = 1.0 - float(level);
	float view_height = 2.0 / PROJECTION_MATRIX[1][1];
	if (orthographic) {
		// Two fixed grids crossfade as the view zooms. A coarse grid keeps
		// overhead rain readable even when the entire battlefield is visible.
		float view_width = 2.0 / PROJECTION_MATRIX[0][0];
		float scale = max(0.0, log2(max(view_width, view_height) * 2.2 / (cell_size * float(cells_per_axis))));
		layer_alpha = mix(1.0 - fract(scale), fract(scale), float(level));
		cell_size *= exp2(floor(scale) + float(level));
	}

	vec4 near_point = INV_PROJECTION_MATRIX * vec4(0.0, 0.0, 1.0, 1.0);
	float near_distance = -near_point.z / near_point.w;
	float extent = cell_size * float(cells_per_axis);
	vec3 forward = -INV_VIEW_MATRIX[2].xyz;
	vec3 center = CAMERA_POSITION_WORLD + forward * (near_distance + (orthographic ? .16 : .27) * extent);
	vec3 velocity = vec3(3.6, -27.0, 1.8);
	vec3 drift = velocity * TIME;
	vec3 cell = floor((center - drift) / cell_size) - float(cells_per_axis / 2) + slot;
	vec3 variation = jitter(cell);
	vec3 drop = (cell + variation) * cell_size + drift;
	vec3 edge = abs(drop - center) / extent;
	strength = layer_alpha * (1.0 - smoothstep(.36, .44, max(edge.x, max(edge.y, edge.z))));

	vec4 head_view = VIEW_MATRIX * vec4(drop, 1.0);
	float depth = -head_view.z;
	strength *= smoothstep(near_distance + .5, near_distance + 3.0, depth);
	float length_m = orthographic ? max(.65, view_height * .022) : clamp(depth * .038, .30, 1.1);
	vec3 tail_offset = -normalize(velocity) * length_m * mix(.65, 1.3, variation.x);
	vec4 head = PROJECTION_MATRIX * head_view;
	vec4 tail = PROJECTION_MATRIX * (head_view + VIEW_MATRIX * vec4(tail_offset, 0.0));
	vec2 delta = (tail.xy / max(tail.w, .01) - head.xy / max(head.w, .01)) * VIEWPORT_SIZE;
	if (orthographic && length(delta) < 10.0) {
		// Falling almost straight into the lens foreshortens the strokes.
		// Preserve a five-pixel trail in the overhead view.
		vec2 along = length(delta) > .001 ? normalize(delta) : vec2(0.0, 1.0);
		delta = along * 10.0;
		tail.xy = head.xy + delta * head.w / VIEWPORT_SIZE;
	}
	vec2 across = vec2(-delta.y, delta.x) / max(length(delta), .001);
	POSITION = mix(head, tail, UV.y);
	POSITION.xy += across * VERTEX.x * 1.7 * POSITION.w / VIEWPORT_SIZE;
	if (strength <= .001) {
		POSITION = vec4(2.0, 2.0, 0.0, 1.0);
	}
}

void fragment() {
	ALBEDO = vec3(.74, .82, .88);
	float taper = smoothstep(0.0, .15, UV.y) * (1.0 - smoothstep(.38, 1.0, UV.y));
	ALPHA = .40 * strength * taper;
}
