shader_type canvas_item;

// 符卡轮盘外观：把手绘线稿重新着色为冰雪蓝白，叠加磨砂盘面、柔和轮廓光与缓慢扫过的冰晶高光。
uniform vec4 ink_color : source_color = vec4(0.06, 0.21, 0.35, 1.0);
uniform vec4 ice_color : source_color = vec4(0.64, 0.88, 1.0, 1.0);
uniform vec4 frost_color : source_color = vec4(0.94, 0.99, 1.0, 1.0);
uniform vec4 highlight_color : source_color = vec4(1.0, 1.0, 1.0, 1.0);
uniform float glow_strength = 1.0;
uniform float frost_strength = 1.0;
uniform float pulse_speed = 1.4;

// 在顶点阶段保存节点/父级的 Modulate，避免取样透明贴图时把程序化盘面一起乘没。
varying vec4 vertex_modulate;

void vertex() {
	vertex_modulate = COLOR;
}

vec4 blend_over(vec4 top, vec4 bottom) {
	float out_alpha = top.a + bottom.a * (1.0 - top.a);
	vec3 out_rgb = (top.rgb * top.a + bottom.rgb * bottom.a * (1.0 - top.a)) / max(out_alpha, 0.0001);
	return vec4(out_rgb, out_alpha);
}

void fragment() {
	vec4 base = texture(TEXTURE, UV);
	vec2 p = UV * 2.0 - 1.0;
	float r = length(p);
	float angle = atan(p.y, p.x);
	float pulse = 0.5 + 0.5 * sin(TIME * pulse_speed);

	// 盘面：轻微磨砂纹理 + 从中心向外变淡的冰光。
	float radial = clamp(1.0 - r, 0.0, 1.0);
	float grain = 0.55 * sin(p.x * 17.0 + sin(p.y * 13.0 + TIME * 0.12) * 1.6)
		+ 0.45 * sin(p.y * 21.0 - p.x * 5.0 + TIME * 0.09);
	float frost = smoothstep(-0.45, 0.7, grain);
	float inner_mask = 1.0 - smoothstep(0.90, 0.94, r);
	float disc_alpha = inner_mask * frost_strength * (0.22 + 0.09 * frost + 0.10 * radial);
	vec3 disc_rgb = mix(ice_color.rgb, frost_color.rgb, 0.35 + 0.50 * radial + 0.12 * frost);

	// 轮廓光：更宽、更低的柔和漫射，避免边缘出现一条生硬的光圈。
	float soft_outer = exp(-pow((r - 0.94) / 0.16, 2.0));
	float rim_band = exp(-pow((r - 0.955) / 0.085, 2.0));
	// We mask the halo to zero before the quad edge, otherwise the glow gets cut off by the texture rectangle.
	float edge_fade = 1.0 - smoothstep(0.92, 1.0, r);
	float halo_alpha = (soft_outer * (0.12 + 0.05 * pulse)
		+ rim_band * (0.10 + 0.05 * pulse)
		+ inner_mask * 0.05) * edge_fade * glow_strength;
	vec3 halo_rgb = mix(ice_color.rgb, highlight_color.rgb, 0.58);
	vec4 backdrop = blend_over(vec4(disc_rgb, disc_alpha), vec4(halo_rgb, halo_alpha));

	// 线稿重着色：深色线转墨蓝，浅色面转冰蓝，亮部保留霜白。
	float lum = dot(base.rgb, vec3(0.299, 0.587, 0.114));
	vec3 line_rgb = mix(ink_color.rgb, ice_color.rgb, smoothstep(0.26, 0.78, lum));
	line_rgb = mix(line_rgb, highlight_color.rgb, smoothstep(0.82, 1.0, lum) * 0.55);
	vec4 result = blend_over(vec4(line_rgb, base.a), backdrop);

	// 轮缘细亮边，让线稿更像被冰晶包住。
	float rim_line = exp(-pow((r - 0.925) / 0.012, 2.0));
	result.rgb += highlight_color.rgb * rim_line * (0.13 + 0.06 * pulse);
	result.a = max(result.a, rim_line * 0.34);

	// 轮缘上缓慢扫过的四点冰晶高光。
	float glint = pow(max(0.0, cos(angle * 6.0 - TIME * 0.85)), 18.0);
	glint *= smoothstep(0.84, 0.88, r) * (1.0 - smoothstep(0.94, 0.98, r));
	result.rgb += highlight_color.rgb * glint * (0.42 + 0.18 * pulse);
	result.a = max(result.a, glint * 0.30);

	// 中心图标周围的冰光。
	float center_glow = exp(-r * r * 7.0) * (0.12 + 0.05 * pulse);
	result.rgb += highlight_color.rgb * center_glow;
	result.a = max(result.a, center_glow);

	COLOR = result * vertex_modulate;
}


