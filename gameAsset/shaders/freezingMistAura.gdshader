shader_type spatial;
render_mode unshaded, blend_mix, cull_disabled, depth_draw_never, shadows_disabled;

// 冷冻冰雾的球形冰雾气场：3D 程序化霜雾 + 扭转冰晶 + 菲涅尔冰缘。
// 不使用任何 glTF/3D 模型；球体只是承载 shader 的原始 SphereMesh。
uniform vec4 mist_color : source_color = vec4(0.34, 0.70, 0.98, 1.0);
uniform vec4 frost_color : source_color = vec4(0.82, 0.97, 1.0, 1.0);
uniform vec4 core_color : source_color = vec4(0.97, 1.0, 1.0, 1.0);
uniform float opacity : hint_range(0.0, 2.0) = 1.0;
uniform float fade : hint_range(0.0, 1.0) = 1.0;
uniform float swirl_speed : hint_range(0.0, 4.0) = 0.75;
uniform float pattern_scale : hint_range(0.5, 4.0) = 1.0;
uniform float flash : hint_range(0.0, 1.0) = 0.0;

varying vec3 local_normal;
varying vec3 view_normal;

float hash13(vec3 p3) {
	p3 = fract(p3 * 0.1031);
	p3 += dot(p3, p3.zyx + 31.32);
	return fract((p3.x + p3.y) * p3.z);
}

float noise3(vec3 p) {
	vec3 i = floor(p);
	vec3 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	float n000 = hash13(i);
	float n100 = hash13(i + vec3(1.0, 0.0, 0.0));
	float n010 = hash13(i + vec3(0.0, 1.0, 0.0));
	float n110 = hash13(i + vec3(1.0, 1.0, 0.0));
	float n001 = hash13(i + vec3(0.0, 0.0, 1.0));
	float n101 = hash13(i + vec3(1.0, 0.0, 1.0));
	float n011 = hash13(i + vec3(0.0, 1.0, 1.0));
	float n111 = hash13(i + vec3(1.0, 1.0, 1.0));
	return mix(
		mix(mix(n000, n100, f.x), mix(n010, n110, f.x), f.y),
		mix(mix(n001, n101, f.x), mix(n011, n111, f.x), f.y),
		f.z);
}

float fbm3(vec3 p) {
	float value = 0.0;
	float amplitude = 0.5;
	for (int i = 0; i < 4; i++) {
		value += amplitude * noise3(p);
		p = p * 2.03 + vec3(11.3, 7.1, 5.7);
		amplitude *= 0.5;
	}
	return value;
}

void vertex() {
	// SphereMesh 的 UV 接缝处顶点法线可能有细微差异；这里直接用球面顶点位置构造法线，
	// 保证球面各处的霜雾图案和菲涅尔边缘都连续，不出现竖直接缝。
	vec3 sphere_normal = normalize(VERTEX);
	local_normal = sphere_normal;
	view_normal = normalize((MODELVIEW_MATRIX * vec4(sphere_normal, 0.0)).xyz);
}

void fragment() {
	vec3 n = normalize(local_normal);
	float t = TIME * swirl_speed;

	// 按高度扭转坐标，形成绕角色旋转的冰雾漩涡；3D 噪声完全消除经纬接缝。
	float twist = n.y * 2.6 + t * 1.1;
	float ct = cos(twist);
	float st = sin(twist);
	vec2 xz = mat2(vec2(ct, -st), vec2(st, ct)) * n.xz;
	vec3 q = vec3(xz.x, n.y, xz.y) * pattern_scale;
	vec3 drift = vec3(0.0, t * 0.18, 0.0);

	float cloud = fbm3(q * 1.8 + drift);
	float fine = fbm3(q * 5.2 - drift * 1.4);
	float ridge = 1.0 - abs(2.0 * fbm3(q * 3.4 + drift * 0.7) - 1.0);
	ridge = pow(clamp(ridge, 0.0, 1.0), 3.0);

	// 六重冰晶纹，周期性三角函数避免 atan 接缝。
	float angle = atan(n.x, n.z);
	float crystal = pow(abs(cos(angle * 3.0 + n.y * 2.2 + t * 0.8)), 18.0);
	float streak = pow(abs(sin(angle * 6.0 - n.y * 3.0 + t * 1.2)), 14.0);

	float ndotv = clamp(abs(dot(normalize(view_normal), VIEW)), 0.0, 1.0);
	float rim = pow(1.0 - ndotv, 2.4);
	float wisps = smoothstep(0.34, 0.74, cloud * 0.7 + fine * 0.3);

	vec3 color = mix(mist_color.rgb, frost_color.rgb, clamp(ridge * 0.55 + crystal * 0.45 + rim * 0.9, 0.0, 1.0));
	color = mix(color, core_color.rgb, rim * 0.4 + flash * 0.55);

	float alpha = (0.025 + wisps * 0.20 + ridge * 0.24 + streak * 0.10 + rim * 0.50 + flash * 0.28) * opacity * fade;
	ALBEDO = color;
	ALPHA = clamp(alpha, 0.0, 1.0);
}
