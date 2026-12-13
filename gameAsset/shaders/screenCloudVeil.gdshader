shader_type canvas_item;
render_mode unshaded;

// 卡通三渲二云层：蓝色描边圈向外扩散，圈内用纯白填满
// 每层独立 ShaderMaterial，通过 scale / speed / uv_offset / layer_alpha 做视差

uniform float density = 0.0;
uniform vec4 bright_color : source_color = vec4(1.0, 1.0, 1.0, 1.0);
uniform vec4 mid_color : source_color = vec4(0.80, 0.87, 0.96, 1.0);
uniform vec4 line_color : source_color = vec4(0.30, 0.44, 0.66, 1.0);
uniform float speed = 0.05;
uniform float scale = 2.0;
uniform float layer_alpha = 1.0;
uniform vec2 uv_offset = vec2(0.0, 0.0);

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
	float amp = 0.5;
	for (int i = 0; i < 4; i++) {
		v += amp * noise(p);
		p = p * 2.02 + vec2(13.7, 9.1);
		amp *= 0.5;
	}
	return v;
}

void fragment() {
	vec2 uv = (SCREEN_UV + uv_offset) * scale;
	float t = TIME * speed;

	float mass = fbm(uv * 0.38 + vec2(t * 0.20, -t * 0.10));
	vec2 warp = vec2(fbm(uv * 0.75 + vec2(t * 0.35, 0.0)),
	                 fbm(uv * 0.75 + vec2(0.0, -t * 0.28)));
	float detail = fbm(uv * 1.35 + warp * 1.1);

	float field = clamp(detail * 0.66 + mass * 0.34, 0.0, 1.0);

	// 密度降低阈值 => 云团（蓝色圈）整体向外扩散
	float threshold = mix(0.62, 0.08, clamp(density, 0.0, 1.0));
	float t01 = clamp((field - threshold) / 0.30, 0.0, 1.0);

	// 0 ~ 0.08：蓝色描边圈；> 0.08：纯白填充
	// 只有真正处于云内的区域才有描边；t01 == 0 表示完全没云，必须透明
	float ring = step(0.0001, t01) * (1.0 - step(0.08, t01));
	float fill = step(0.08, t01);

	vec3 color = bright_color.rgb;
	color = mix(color, line_color.rgb, ring);

	// 白团完全不透明，蓝圈略透
	float a = (fill + ring * 0.9) * layer_alpha;

	// 切场景瞬间补满，完全遮盖
	float solid = smoothstep(0.95, 1.1, density);
	a = clamp(a + solid, 0.0, 1.0);
	color = mix(color, vec3(1.0), solid * 0.95);

	COLOR = vec4(color, a);
}
