shader_type canvas_item;

// 符卡播报立绘后的斜向流光：宽幅柔光 + 缓慢扫过的高光 + 四边渐隐。
// reveal 用于整块背景板的透明渐变擦入/擦出（敌方红色版本复用同一 shader）。
uniform vec4 base_color : source_color = vec4(0.64, 0.88, 1.0, 0.18);
uniform vec4 highlight_color : source_color = vec4(0.97, 1.0, 1.0, 0.30);
uniform float sweep_speed = 0.52;
uniform float reveal : hint_range(0.0, 1.0) = 1.0;
uniform float wipe_softness : hint_range(0.0, 1.0) = 0.45;
uniform float flip = 0.0;
uniform float mirror_x = 0.0;
uniform float wipe_left = 0.0;
uniform float wipe_right = 960.0;

varying vec4 vertex_modulate;

void vertex() {
	vertex_modulate = COLOR;
}

void fragment() {
	vec2 p = UV;
	if (mirror_x > 0.5) {
		p.x = 1.0 - p.x;
	}

	// 从左下到右上的斜向坐标，避免像一块规整的矩形底板。
	float diagonal = p.x * 0.68 + p.y * 0.32;
	float band = exp(-pow((diagonal - 0.46) / 0.23, 2.0));

	// 背景板覆盖整侧主要范围，只在边缘保留较窄的透明渐变。
	float edge = smoothstep(0.0, 0.08, p.x)
		* (1.0 - smoothstep(0.90, 1.0, p.x))
		* smoothstep(0.0, 0.04, p.y)
		* (1.0 - smoothstep(0.96, 1.0, p.y));

	float sweep = 0.5 + 0.5 * sin((diagonal * 2.6 - TIME * sweep_speed) * 6.2831853);
	float glint = pow(max(0.0, sweep), 8.0);
	float shard = exp(-pow((diagonal - 0.55) / 0.035, 2.0));

	// 在斜向流光之外加一层覆盖整块背景板的薄雾，顶部和底部不再空掉。
	float panel = 0.65 + 0.35 * band;
	vec3 color = mix(base_color.rgb, highlight_color.rgb, 0.30 + glint * 0.50 + shard * 0.25);
	float alpha = edge * panel * (base_color.a + glint * highlight_color.a * 0.55 + shard * 0.22);

	// 背景板自身的透明渐变擦除：己方从左到右，敌方从右到左。
	float screen_x = SCREEN_UV.x * 1920.0;
	float t = clamp((screen_x - wipe_left) / max(wipe_right - wipe_left, 1.0), 0.0, 1.0);
	if (flip > 0.5) {
		t = 1.0 - t;
	}
	float boundary = reveal * (1.0 + wipe_softness) - wipe_softness;
	float wipe = 1.0 - smoothstep(boundary, boundary + wipe_softness, t);

	COLOR = vec4(color * vertex_modulate.rgb, clamp(alpha, 0.0, 0.75) * wipe * vertex_modulate.a);
}
