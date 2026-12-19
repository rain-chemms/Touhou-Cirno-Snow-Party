shader_type canvas_item;

// 符卡卡面：保留原手绘卡框，在红色边线附近叠加缓慢流动的红色高光。
uniform vec4 flow_color : source_color = vec4(1.0, 0.20, 0.30, 1.0);
uniform vec4 hot_color : source_color = vec4(1.0, 0.78, 0.80, 1.0);
uniform float flow_strength = 0.9;
uniform float pulse_speed = 2.4;

varying vec4 vertex_modulate;

void vertex() {
	vertex_modulate = COLOR;
}

float sd_round_rect(vec2 p, vec2 half_size, float radius) {
	vec2 q = abs(p) - half_size + radius;
	return min(max(q.x, q.y), 0.0) + length(max(q, 0.0)) - radius;
}

void fragment() {
	vec4 base = texture(TEXTURE, UV);
	// 所有卡框共享 150:210 的视觉比例，卡槽即使被缩小也同样适用。
	vec2 p = (UV - 0.5) * vec2(150.0, 210.0);
	float radius = 14.0;
	float distance_to_edge = sd_round_rect(p, vec2(75.0, 105.0) - vec2(4.2), radius);

	// 红色描边由外向内约 3px，使用一圈柔和窄带定位流光。
	float edge = 1.0 - smoothstep(0.2, 3.4, abs(distance_to_edge));
	float pulse = 0.5 + 0.5 * sin(TIME * pulse_speed);
	float wave = 0.5 + 0.5 * sin((UV.x * 3.0 + UV.y * 2.0 - TIME * 0.38) * 6.2831853);
	float crest = pow(wave, 3.0);
	float strength = clamp(edge * (0.28 + 0.56 * crest + 0.14 * pulse) * flow_strength, 0.0, 1.0);

	vec3 flow_rgb = mix(flow_color.rgb, hot_color.rgb, 0.25 + 0.45 * pow(wave, 4.0));
	vec3 color = mix(base.rgb, flow_rgb, strength);
	color += flow_color.rgb * edge * strength * 0.16;

	COLOR = vec4(color, base.a) * vertex_modulate;
}
