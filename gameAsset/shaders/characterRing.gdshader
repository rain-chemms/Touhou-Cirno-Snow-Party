shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never, shadows_disabled;

// 脚下圈（大玉式）：中心接近透明，向外不透明度逐渐提高，最外圈达到峰值后收边
uniform vec4 tint : source_color = vec4(0.55, 0.86, 1.0, 1.0);
uniform float intensity : hint_range(0.2, 4.0) = 1.25;
uniform float spin_speed : hint_range(0.0, 3.0) = 0.30;
uniform float edge_radius : hint_range(0.30, 0.52) = 0.46;

void fragment() {
	vec2 p = UV - 0.5;
	float r = length(p) * 2.0;      // 0 中心, 1 面片边缘
	float ang = atan(p.y, p.x);

	// 圆外丢弃，避免方形面片边缘
	if (r > 0.52) {
		discard;
	}

	float aa = clamp(fwidth(r) * 1.2, 0.001, 0.02);

	// —— 由内向外不透明度渐增（大玉的核感）——
	float body = smoothstep(0.02, edge_radius, r);
	float bodyPow = pow(body, 1.5);

	// —— 最外圈高光带 ——
	float rim = exp(-pow((r - edge_radius) / 0.028, 2.0));

	// —— 边缘快速收边 ——
	float edgeCut = 1.0 - smoothstep(edge_radius + 0.005, 0.50, r);

	// —— 分段刻线，平滑旋转 ——
	float phase = fract(ang / 6.2831853 * 6.0 + TIME * spin_speed);
	float segOn = smoothstep(0.0, 0.20, phase) * smoothstep(0.66, 0.46, phase);
	float dash = segOn * smoothstep(0.26, 0.34, r) * (1.0 - smoothstep(0.40, 0.46, r)) * 0.35;

	// —— 连续呼吸 ——
	float breathe = 0.88 + 0.12 * sin(TIME * 1.6);

	// 颜色由 tint 推导：中心是饱和的原色，外圈向白色提亮
	vec3 center_col = tint.rgb * tint.rgb;
	vec3 edge_col = mix(tint.rgb, vec3(1.0), 0.4);
	vec3 color = mix(center_col, edge_col, bodyPow);
	color += edge_col * rim * 0.9;
	color += edge_col * dash;

	float alpha = (bodyPow * 0.55 + rim * 0.9 + dash) * edgeCut;

	ALBEDO = color * intensity * breathe;
	ALPHA = clamp(alpha * breathe, 0.0, 1.0);
}
