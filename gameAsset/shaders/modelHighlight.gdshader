shader_type spatial;

// 可交互模型悬停高亮：叠加一层黄色菲涅尔边缘光（轮廓发光而不填满模型）
render_mode unshaded, blend_add, cull_back, depth_draw_never, shadows_disabled;

uniform vec4 highlight_color : source_color = vec4(1.0, 0.84, 0.25, 1.0);
uniform float rim_power : hint_range(0.5, 8.0) = 5.2;
uniform float rim_strength : hint_range(0.0, 2.0) = 0.75;

void fragment() {
	vec3 view_dir = normalize(-VERTEX);
	float rim = pow(1.0 - clamp(dot(normalize(NORMAL), view_dir), 0.0, 1.0), rim_power);
	ALBEDO = highlight_color.rgb * rim * rim_strength;
	ALPHA = 1.0;
}
