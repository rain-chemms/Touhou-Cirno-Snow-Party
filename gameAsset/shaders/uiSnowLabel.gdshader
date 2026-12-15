shader_type canvas_item;

// 标题积雪：只保留字形顶部一条带噪声的雪，和主标题同样倾斜
uniform float skew = 0.055;
uniform float snow_depth = 10.0;
uniform float top_y = 52.0;
uniform vec4 snow_color : source_color = vec4(0.96, 0.98, 1.0, 1.0);

void vertex() {
	VERTEX.x += VERTEX.y * skew;
}

void fragment() {
	vec4 tex = texture(TEXTURE, UV);
	if (tex.a <= 0.01) {
		discard;
	}

	float screen_x = SCREEN_UV.x * 1920.0;
	float screen_y = SCREEN_UV.y * 1080.0;
	float local_y = screen_y - top_y;

	// 雪线：基础高度 + 两个频率的起伏，做出蓬松边缘
	float edge = snow_depth
		+ sin(screen_x * 0.27) * 1.8
		+ sin(screen_x * 0.09 + 1.7) * 2.8;

	float mask = 1.0 - smoothstep(edge - 3.0, edge + 1.0, local_y);
	if (mask <= 0.01) {
		discard;
	}

	// 雪的下缘带一点冷灰阴影
	float shade = smoothstep(edge - 5.0, edge, local_y);
	vec3 color = mix(snow_color.rgb, snow_color.rgb * vec3(0.82, 0.88, 0.97), shade * 0.6);

	COLOR = vec4(color, tex.a * COLOR.a * mask);
}
