shader_type spatial;
render_mode unshaded, blend_mix, cull_disabled, depth_test_disabled, depth_draw_never;

// 地点指示环：永远浮在模型之上，避免与建筑穿模
// 使用加色混合 + 关闭深度测试，读起来像一层发光光晕而不是实体圆环

uniform vec4 ring_color : source_color = vec4(1.0, 0.6, 0.5, 1.0);
uniform float pulse_speed = 2.0;
uniform float base_alpha = 0.8;
uniform float ring_inner = 6.5;
uniform float ring_outer = 10.0;
uniform float fade = 1.0;

varying vec3 v_local;

void vertex() {
	v_local = VERTEX;
}

void fragment() {
	// 圆环内外缘柔化：利用环面局部坐标到中心轴的距离做渐隐
	float radial = length(v_local.xz);
	float t = clamp((radial - ring_inner) / max(ring_outer - ring_inner, 0.001), 0.0, 1.0);
	float ring_fade = smoothstep(0.0, 0.3, t) * (1.0 - smoothstep(0.7, 1.0, t));

	float pulse = 0.85 + 0.15 * sin(TIME * pulse_speed);

	ALBEDO = ring_color.rgb;
	ALPHA = base_alpha * pulse * (0.35 + 0.65 * ring_fade) * fade;
}
