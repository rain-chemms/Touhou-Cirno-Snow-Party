shader_type spatial;
render_mode unshaded, blend_mix, cull_disabled, depth_draw_never, shadows_disabled;

// 刀光粒子：贴图 × 色调 × 顶点色 alpha，带白色自发光
uniform sampler2D albedo_tex : source_color, filter_linear_mipmap;
uniform vec4 tint : source_color = vec4(1.0, 1.0, 1.0, 1.0);
uniform float glow : hint_range(0.0, 6.0) = 2.2;

void fragment() {
	vec4 tex = texture(albedo_tex, UV);
	float alpha = tex.a * tint.a * COLOR.a;
	ALBEDO = tex.rgb * tint.rgb * (1.0 + glow);
	ALPHA = clamp(alpha, 0.0, 1.0);
}
