shader_type canvas_item;

// 符卡标题的透明渐变擦除：reveal 从 0 到 1 时从左向右（敌方为反向）显出，
// 从 1 到 0 时沿相反方向淡出；边缘使用 softness 做柔和透明过渡。
uniform float reveal : hint_range(0.0, 1.0) = 1.0;
uniform float span_left = 140.0;
uniform float span_right = 940.0;
uniform float flip = 0.0;
uniform float softness : hint_range(0.0, 1.0) = 0.30;

void fragment() {
	vec4 tex = texture(TEXTURE, UV);
	if (tex.a <= 0.001) {
		discard;
	}

	float screen_x = SCREEN_UV.x * 1920.0;
	float t = clamp((screen_x - span_left) / max(span_right - span_left, 1.0), 0.0, 1.0);
	if (flip > 0.5) {
		t = 1.0 - t;
	}

	float boundary = reveal * (1.0 + softness) - softness;
	float mask = 1.0 - smoothstep(boundary, boundary + softness, t);

	// 保留 Label 自身的填充色、描边色、阴影色与透明度，只叠加透明渐变遮罩。
	COLOR = vec4(COLOR.rgb, tex.a * COLOR.a * mask);
}
