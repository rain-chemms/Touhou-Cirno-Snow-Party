// Cirno outline - inverted hull (expand along normal, render back faces only).
// Width is measured in screen pixels so it stays constant with distance.
// The base texture's alpha is tested here too: transparent texels (the chest strap,
// the thin edges at the glove tips) must not produce a solid outline.
shader_type spatial;
render_mode unshaded, cull_front, depth_prepass_alpha, shadows_disabled;

uniform sampler2D albedo_texture : source_color, filter_linear_mipmap, repeat_enable;
uniform float alpha_cutoff : hint_range(0.0, 1.0) = 0.5;
uniform vec4 outline_color : source_color = vec4(0.40, 0.37, 0.44, 1.0);
uniform float outline_pixels : hint_range(0.0, 8.0) = 1.5;
uniform float max_pixels : hint_range(0.0, 16.0) = 3.0;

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
	ALPHA = texture(albedo_texture, UV).a;
	ALPHA_SCISSOR_THRESHOLD = alpha_cutoff;
	ALBEDO = outline_color.rgb;
}
