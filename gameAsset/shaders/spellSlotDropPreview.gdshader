shader_type canvas_item;

// 拖动符卡时的落点预览：圆角冰蓝卡槽 + 呼吸光边 + 内圈红色流光。
uniform vec4 glow_color : source_color = vec4(0.58, 0.87, 1.0, 1.0);
uniform vec4 core_color : source_color = vec4(1.0, 1.0, 1.0, 1.0);
uniform vec4 flow_color : source_color = vec4(1.0, 0.20, 0.30, 1.0);
uniform float pulse_speed = 4.5;
uniform float flow_strength = 0.85;
uniform vec2 rect_size = vec2(45.333, 64.0);
uniform float corner_radius = 6.0;

float sd_round_rect(vec2 p, vec2 half_size, float radius) {
	vec2 q = abs(p) - half_size + radius;
	return min(max(q.x, q.y), 0.0) + length(max(q, 0.0)) - radius;
}

void fragment() {
	vec2 p = (UV - 0.5) * rect_size;
	float radius = min(corner_radius, min(rect_size.x, rect_size.y) * 0.5);
	float distance_to_edge = sd_round_rect(p, rect_size * 0.5 - vec2(3.0), radius);

	float border = 1.0 - smoothstep(0.25, 2.2, abs(distance_to_edge));
	float interior = 1.0 - smoothstep(-1.0, 0.6, distance_to_edge);
	float inner_rim = 1.0 - smoothstep(0.2, 2.6, abs(distance_to_edge + 4.5));
	float pulse = 0.5 + 0.5 * sin(TIME * pulse_speed);
	float sweep = 0.5 + 0.5 * sin((UV.y * 1.8 - TIME * 0.35) * 6.2831853);
	float flow = 0.5 + 0.5 * sin((UV.x * 1.6 + UV.y * 1.2 - TIME * 0.30) * 6.2831853);
	float flow_crest = pow(flow, 3.0);

	float alpha = border * (0.68 + 0.28 * pulse);
	alpha += interior * (0.08 + sweep * 0.12);
	alpha += inner_rim * (0.12 + 0.28 * flow_crest) * flow_strength;

	vec3 color = mix(glow_color.rgb, core_color.rgb, border * 0.42 + interior * 0.08);
	color = mix(color, flow_color.rgb, inner_rim * (0.24 + 0.58 * flow_crest));
	COLOR = vec4(color, clamp(alpha, 0.0, 1.0) * COLOR.a);
}
