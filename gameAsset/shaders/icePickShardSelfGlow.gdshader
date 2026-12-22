shader_type spatial;
render_mode unshaded, blend_add, cull_back, depth_draw_never, shadows_disabled;

// 寒冰破片主弹的浅蓝色自发光叠加层：保留原模型材质与细节，只增加一层加色发光。
uniform vec4 glow_color : source_color = vec4(0.62, 0.88, 1.0, 1.0);
uniform float glow_strength : hint_range(0.0, 4.0) = 1.0;
uniform float fill_strength : hint_range(0.0, 1.0) = 0.12;
uniform float rim_power : hint_range(0.5, 8.0) = 3.2;
uniform float rim_strength : hint_range(0.0, 3.0) = 1.0;

void fragment() {
	vec3 view_dir = normalize(-VERTEX);
	float rim = pow(1.0 - clamp(dot(normalize(NORMAL), view_dir), 0.0, 1.0), rim_power);
	ALBEDO = glow_color.rgb * glow_strength * (fill_strength + rim * rim_strength);
	ALPHA = 1.0;
}
