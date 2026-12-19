shader_type canvas_item;

// 待放入符卡的卡槽 / 返回区域：蓝色透明玻璃卡槽，无流光动画。
uniform vec4 fill_color : source_color = vec4(0.34, 0.70, 0.98, 0.28);
uniform vec4 border_color : source_color = vec4(0.66, 0.91, 1.0, 0.92);
uniform vec4 highlight_color : source_color = vec4(0.92, 0.99, 1.0, 0.70);
uniform vec2 rect_size = vec2(45.333, 64.0);
uniform float corner_radius = 6.0;
uniform float border_width = 2.0;

varying vec4 vertex_modulate;

void vertex() {
	vertex_modulate = COLOR;
}

float sd_round_rect(vec2 p, vec2 half_size, float radius) {
	vec2 q = abs(p) - half_size + radius;
	return min(max(q.x, q.y), 0.0) + length(max(q, 0.0)) - radius;
}

void fragment() {
	vec2 p = (UV - 0.5) * rect_size;
	float radius = min(corner_radius, min(rect_size.x, rect_size.y) * 0.5 - border_width);
	float distance_to_edge = sd_round_rect(p, rect_size * 0.5 - vec2(1.5), radius);

	float border = 1.0 - smoothstep(border_width - 0.6, border_width + 0.8, abs(distance_to_edge));
	float inside = 1.0 - smoothstep(-1.0, 0.5, distance_to_edge);
	float inner_line = 1.0 - smoothstep(0.0, 1.4, abs(distance_to_edge + 3.2));

	// 静态的上下渐变透明蓝，不依赖 TIME，避免产生流光。
	float vertical = UV.y;
	vec3 fill_rgb = mix(fill_color.rgb, border_color.rgb, 0.16 + 0.18 * vertical);
	float fill_alpha = inside * fill_color.a * (0.85 + 0.25 * (1.0 - vertical));

	vec3 color = mix(fill_rgb, border_color.rgb, border);
	color = mix(color, highlight_color.rgb, inner_line * 0.30);
	float alpha = max(fill_alpha, border * border_color.a);
	alpha = max(alpha, inner_line * 0.35 * inside);

	COLOR = vec4(color, clamp(alpha, 0.0, 1.0)) * vertex_modulate;
}
