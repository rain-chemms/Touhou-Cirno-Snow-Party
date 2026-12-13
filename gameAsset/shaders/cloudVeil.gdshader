shader_type canvas_item;

// 航拍转场云雾：低频噪声 + 缓慢流动，density 控制浓淡

uniform float density : hint_range(0.0, 1.0) = 1.0;
uniform vec4 cloud_color : source_color = vec4(0.93, 0.97, 1.0, 1.0);
uniform float speed = 0.02;

float hash(vec2 p) {
	return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

float noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	float a = hash(i);
	float b = hash(i + vec2(1.0, 0.0));
	float c = hash(i + vec2(0.0, 1.0));
	float d = hash(i + vec2(1.0, 1.0));
	return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}

float fbm(vec2 p) {
	float v = 0.0;
	float a = 0.5;
	for (int i = 0; i < 5; i++) {
		v += a * noise(p);
		p *= 2.0;
		a *= 0.5;
	}
	return v;
}

void fragment() {
	vec2 uv = UV * 3.0;
	uv += vec2(TIME * speed, TIME * speed * 0.6);
	float n = fbm(uv);
	n += 0.25 * fbm(uv * 2.7 + vec2(11.0, 4.0));

	// 中心更厚、边缘略薄，模拟穿过云层
	vec2 d = UV - vec2(0.5);
	float radial = 1.0 - clamp(length(d) * 1.1, 0.0, 1.0);

	float a = clamp(n * 1.35 + 0.15, 0.0, 1.0) * radial;
	a = smoothstep(0.25, 0.95, a);

	COLOR = vec4(cloud_color.rgb, a * density);
}
