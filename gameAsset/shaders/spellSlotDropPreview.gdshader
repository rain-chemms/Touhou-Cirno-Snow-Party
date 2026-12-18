shader_type canvas_item;

// 拖动符卡时的落点预览：圆角卡槽 + 呼吸光边 + 缓慢扫过的高光。
uniform vec4 glow_color : source_color = vec4(0.58, 0.87, 1.0, 1.0);
uniform vec4 core_color : source_color = vec4(1.0, 1.0, 1.0, 1.0);
uniform float pulse_speed = 4.5;

float sd_round_rect(vec2 p, vec2 half_size, float radius) {
	vec2 q = abs(p) - half_size + radius;
	return min(max(q.x, q.y), 0.0) + length(max(q, 0.0)) - radius;
}

void fragment() {
	vec2 rect_size = vec2(45.333, 64.0);
	vec2 p = (UV - 0.5) * rect_size;
	float distance_to_edge = sd_round_rect(p, rect_size * 0.5 - vec2(3.0), 6.0);

	float border = 1.0 - smoothstep(0.25, 2.2, abs(distance_to_edge));
	float interior = 1.0 - smoothstep(-1.0, 0.6, distance_to_edge);
	float pulse = 0.5 + 0.5 * sin(TIME * pulse_speed);
	float sweep = 0.5 + 0.5 * sin((UV.y * 1.8 - TIME * 0.35) * 6.2831853);

	float alpha = border * (0.68 + 0.28 * pulse);
	alpha += interior * (0.08 + sweep * 0.12);
	vec3 color = mix(glow_color.rgb, core_color.rgb, border * 0.42 + interior * 0.08);
	COLOR = vec4(color, clamp(alpha, 0.0, 1.0) * COLOR.a);
}

