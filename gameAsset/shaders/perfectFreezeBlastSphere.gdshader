// 完美冻结冲击波专用：只绘制外表面。头像相机位于爆开球内部时不会看到内壁的整屏白色雾层。
shader_type spatial;
render_mode unshaded, blend_mix, cull_back, depth_draw_never, shadows_disabled;

// 卡通爆炸范围球：硬边描边 + 三段式色阶 + 大颗气泡
uniform vec4 outline_color : source_color = vec4(0.58, 0.82, 0.98, 1.0);
uniform vec4 band_color : source_color = vec4(0.78, 0.93, 1.0, 1.0);
uniform vec4 core_color : source_color = vec4(1.0, 1.0, 1.0, 1.0);
uniform float fade : hint_range(0.0, 1.0) = 1.0;
uniform float bubble_scale : hint_range(2.0, 20.0) = 7.0;

float hash(vec2 p) {
	return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

void fragment() {
	float ndotv = clamp(abs(dot(NORMAL, VIEW)), 0.0, 1.0);

	// 卡通化：把连续的菲涅尔量化成三档硬边色阶
	float fresnel = 1.0 - ndotv;
	float band = step(0.40, fresnel) + step(0.66, fresnel);   // 0.66 以上为加厚描边层

	// 球面大颗气泡（稀疏圆点，卡通质感）
	vec3 n = normalize(NORMAL);
	float lon = atan(n.z, n.x) / 6.2831853 + 0.5;
	float lat = acos(clamp(n.y, -1.0, 1.0)) / 3.1415926;
	vec2 cell = vec2(lon, lat) * bubble_scale;
	vec2 center = fract(cell) - 0.5;
	float bubble = step(length(center), 0.28) * step(0.55, hash(floor(cell)));

	vec3 color = core_color.rgb;
	if (band >= 1.0) {
		color = band_color.rgb;
	}
	if (band >= 2.0) {
		color = outline_color.rgb;
	}

	color = mix(color, core_color.rgb, bubble * 0.6);

	// 卡通描边：轮廓处不透明，内部半透明
	float alpha = band >= 2.0 ? 0.95 : (band >= 1.0 ? 0.50 : 0.22);

	ALBEDO = color;
	ALPHA = alpha * fade;
}
