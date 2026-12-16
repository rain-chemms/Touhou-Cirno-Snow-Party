shader_type canvas_item;
render_mode unshaded;

// 角色头顶血条：圆角卡通面板 + 冰绿→冰蓝渐变填充 + 低血量暖色渐变
uniform float fill : hint_range(0.0, 1.0) = 1.0;
uniform float trail : hint_range(0.0, 1.0) = 1.0;
uniform float breath : hint_range(0.0, 1.0) = 1.0;
uniform vec2 bar_size = vec2(172.0, 46.0);
uniform float corner_radius = 12.0;
uniform float inner_inset = 2.2;

uniform vec4 outline_color : source_color = vec4(0.09, 0.15, 0.22, 1.0);
uniform vec4 panel_color : source_color = vec4(0.93, 0.97, 1.0, 1.0);
uniform vec4 fill_left : source_color = vec4(0.62, 0.94, 0.78, 1.0);
uniform vec4 fill_right : source_color = vec4(0.32, 0.72, 0.95, 1.0);
uniform vec4 low_fill_left : source_color = vec4(1.0, 0.82, 0.48, 1.0);
uniform vec4 low_fill_right : source_color = vec4(1.0, 0.42, 0.38, 1.0);
uniform vec4 trail_color : source_color = vec4(1.0, 0.95, 0.9, 1.0);

float rounded_box(vec2 p, vec2 b, float r) {
	vec2 q = abs(p) - b + r;
	return min(max(q.x, q.y), 0.0) + length(max(q, 0.0)) - r;
}

void fragment() {
	vec2 p = (UV - 0.5) * bar_size;
	vec2 half_size = bar_size * 0.5;

	float d_outer = rounded_box(p, half_size, corner_radius);
	float outer_mask = 1.0 - smoothstep(-1.0, 0.5, d_outer);

	float d_inner = rounded_box(p, half_size - vec2(inner_inset), max(corner_radius - inner_inset - 0.5, 1.0));
	float inner_mask = 1.0 - smoothstep(-1.0, 0.5, d_inner);
	float border_mask = outer_mask * (1.0 - inner_mask);

	// 浅色面板 + 顶部柔和高光
	vec3 color = mix(panel_color.rgb, panel_color.rgb * 0.86, smoothstep(-half_size.y, half_size.y, p.y));
	color += vec3(0.06) * (1.0 - smoothstep(0.0, 0.25, UV.y));

	// 内部血条：左侧起始，按血量裁切；两端均为圆角矩形，内部为渐变填充
	float inner_width = bar_size.x - inner_inset * 2.0;
	float inner_height = bar_size.y - inner_inset * 2.0;
	float inner_radius = max(corner_radius - inner_inset - 0.5, 1.0);
	float fill_width = inner_width * clamp(fill, 0.0, 1.0);
	float left_x = -inner_width * 0.5;

	float fill_mask = 0.0;
	if (fill_width > 0.05) {
		float fill_radius = min(inner_radius, fill_width * 0.5);
		vec2 fill_center = vec2(left_x + fill_width * 0.5, 0.0);
		float d_fill = rounded_box(p - fill_center, vec2(fill_width * 0.5, inner_height * 0.5), fill_radius);
		fill_mask = 1.0 - smoothstep(-1.0, 0.5, d_fill);
	}

	// 掉血拖尾：同样使用圆角矩形，显示刚刚损失掉的那一段，延迟后缓慢收回
	float trail_width = inner_width * clamp(trail, 0.0, 1.0);
	float trail_mask = 0.0;
	if (trail_width > 0.05) {
		float trail_radius = min(inner_radius, trail_width * 0.5);
		vec2 trail_center = vec2(left_x + trail_width * 0.5, 0.0);
		float d_trail = rounded_box(p - trail_center, vec2(trail_width * 0.5, inner_height * 0.5), trail_radius);
		trail_mask = 1.0 - smoothstep(-1.0, 0.5, d_trail);
	}
	color = mix(color, trail_color.rgb, trail_mask * 0.95);

	float gradient = clamp((p.x - left_x) / max(fill_width, 1.0), 0.0, 1.0);
	float low = 1.0 - smoothstep(0.18, 0.34, fill);
	vec3 fill_a = mix(fill_left.rgb, low_fill_left.rgb, low);
	vec3 fill_b = mix(fill_right.rgb, low_fill_right.rgb, low);
	vec3 fill_color = mix(fill_a, fill_b, gradient);
	fill_color += vec3(0.12) * (1.0 - smoothstep(0.0, 0.5, UV.y));

	// 低血量呼吸：柔和改变内部血条的亮度与内部填充透明度，不闪整块面板
	float breath_value = clamp(breath, 0.0, 1.0);
	fill_color *= mix(0.78, 1.0, breath_value);

	color = mix(color, fill_color, fill_mask * mix(0.72, 1.0, breath_value));
	color = mix(color, outline_color.rgb, border_mask);

	COLOR = vec4(color, outer_mask);
}
