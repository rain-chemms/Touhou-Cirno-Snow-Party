shader_type spatial;
render_mode unshaded, blend_mix, cull_disabled, depth_draw_never, shadows_disabled;

// 雪粒子：billboard + 每颗粒子随机旋转，贴图决定形状，顶点色 alpha 负责淡出
uniform sampler2D albedo_tex : source_color, filter_linear_mipmap;
uniform vec4 tint : source_color = vec4(1.0, 1.0, 1.0, 1.0);
uniform float glow : hint_range(0.0, 8.0) = 3.0;

varying float v_rot;

void vertex() {
	// 用粒子自带的随机值作为初始朝向（0~1 → 0~2π）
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
