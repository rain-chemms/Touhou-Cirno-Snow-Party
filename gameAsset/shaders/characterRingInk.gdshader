shader_type spatial;
render_mode unshaded, blend_mix, cull_disabled, depth_draw_never, shadows_disabled;

// 脚下圈的墨线描边：深色细环，走 alpha 混合而不是加色，所以是"线"不是"光"
uniform vec4 ink_color : source_color = vec4(0.06, 0.17, 0.30, 1.0);
uniform float line_radius : hint_range(0.2, 0.5) = 0.455;
uniform float line_width : hint_range(0.002, 0.03) = 0.010;

void fragment() {
	vec2 p = UV - 0.5;
	float r = length(p) * 2.0;

	// 环外丢弃，避免方形面片被看到
	if (r > 0.52) {
		discard;
	}

	float aa = clamp(fwidth(r) * 1.1, 0.0008, 0.01);
	float line = smoothstep(line_radius - line_width + aa, line_radius - line_width - aa, r)
		* smoothstep(line_radius + line_width - aa, line_radius + line_width + aa, r);

	ALBEDO = ink_color.rgb;
	ALPHA = clamp(line * 0.62, 0.0, 1.0);
}
