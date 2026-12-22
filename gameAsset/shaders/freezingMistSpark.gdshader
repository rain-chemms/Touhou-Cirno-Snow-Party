shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never, shadows_disabled;

// 冷冻冰雾的冰晶粒子：billboard + 每颗粒子随机旋转。
// 该效果与骑士踢分开维护，骑士踢使用新的 knightKickFootSpark.gdshader。
uniform sampler2D albedo_tex : source_color, filter_linear_mipmap;
uniform vec4 tint : source_color = vec4(0.62, 0.88, 1.0, 1.0);
uniform float glow : hint_range(0.0, 8.0) = 4.0;

varying float v_rot;

void vertex() {
	v_rot = INSTANCE_CUSTOM.x * 6.2831853;

	MODELVIEW_MATRIX = VIEW_MATRIX * mat4(
		INV_VIEW_MATRIX[0],
		INV_VIEW_MATRIX[1],
		INV_VIEW_MATRIX[2],
		MODEL_MATRIX[3]);
}

void fragment() {
	vec2 uv = UV - 0.5;
	float c = cos(v_rot);
	float s = sin(v_rot);
	uv = mat2(vec2(c, -s), vec2(s, c)) * uv + 0.5;

	vec4 tex = texture(albedo_tex, uv);

	ALBEDO = tex.rgb * tint.rgb * glow;
	ALPHA = clamp(tex.a * tint.a * COLOR.a, 0.0, 1.0);
}
