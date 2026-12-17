// Snowball toon outline - inverted hull rendered with back faces only.
// The shell expands in screen space so the line stays consistent at any distance.
shader_type spatial;
render_mode unshaded, cull_front, depth_draw_never, shadows_disabled;

uniform vec4 outline_color : source_color = vec4(0.10, 0.16, 0.26, 1.0);
uniform float outline_pixels : hint_range(0.0, 8.0) = 2.0;
uniform float max_pixels : hint_range(0.0, 16.0) = 4.0;

void vertex() {
	vec4 clip = PROJECTION_MATRIX * (MODELVIEW_MATRIX * vec4(VERTEX, 1.0));
	vec3 normal_view = normalize((MODELVIEW_MATRIX * vec4(NORMAL, 0.0)).xyz);
	vec4 clip_normal = PROJECTION_MATRIX * vec4(normal_view, 0.0);

	vec2 dir = clip_normal.xy;
	float len = length(dir);
	if (len < 1e-6) {
		dir = vec2(0.0, 1.0);
	} else {
		dir /= len;
	}

	float pixels = min(outline_pixels, max_pixels);
	clip.xy += dir * (pixels * 2.0 / VIEWPORT_SIZE) * clip.w;
	POSITION = clip;
}

void fragment() {
	ALBEDO = outline_color.rgb;
}
