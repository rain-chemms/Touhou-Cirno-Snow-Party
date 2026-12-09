shader_type spatial;
render_mode blend_mix, cull_disabled, depth_draw_never, shadows_disabled, diffuse_lambert, specular_disabled;

// 翻滚雪雾专用：柔软体积感 + 边缘渐隐（避免"纸片"观感）
uniform vec4 core_color : source_color = vec4(0.97, 0.99, 1.0, 1.0);
uniform vec4 edge_color : source_color = vec4(0.78, 0.90, 1.0, 1.0);
uniform float softness : hint_range(0.5, 6.0) = 3.2;   // 边缘衰减强度
uniform float alpha_mul : hint_range(0.0, 1.0) = 0.55;
uniform float glow : hint_range(0.0, 2.0) = 0.25;

void fragment() {
	// 边缘越斜越透明，中心保持实体感 → 看起来是一团有体积的雪雾
	// VIEW 只能在 fragment 里用，写到 vertex 会编译失败并退回白色默认材质
	float rim = 1.0 - clamp(abs(dot(NORMAL, VIEW)), 0.0, 1.0);
	float edge = pow(rim, softness);
	// COLOR 是粒子顶点色（来自 ColorRamp），必须乘进去，否则渐变透明不生效
	float ramp_alpha = COLOR.a;
	ALBEDO = mix(core_color.rgb, edge_color.rgb, edge) * COLOR.rgb;
	EMISSION = core_color.rgb * glow * (1.0 - edge);
	ALPHA = clamp((1.0 - edge * 0.85) * alpha_mul * ramp_alpha, 0.0, 1.0);
	ROUGHNESS = 1.0;
	SPECULAR = 0.0;
}
