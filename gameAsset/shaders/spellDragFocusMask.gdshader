shader_type canvas_item;

// 拖拽符卡时的全屏聚焦遮罩：压暗背景，在符卡轮盘和待选列表处留出柔和的镂空。
uniform vec4 mask_color : source_color = vec4(0.015, 0.04, 0.085, 0.48);
uniform vec2 canvas_size = vec2(1920.0, 1080.0);
uniform vec2 wheel_center = vec2(1599.0, 310.0);
uniform float wheel_radius = 180.0;
uniform vec2 list_center = vec2(1599.0, 686.0);
uniform vec2 list_size = vec2(582.0, 436.0);
uniform float list_radius = 28.0;
uniform float feather = 22.0;

varying vec4 vertex_modulate;

void vertex() {
	vertex_modulate = COLOR;
}

float sd_round_rect(vec2 p, vec2 half_size, float radius) {
	vec2 q = abs(p) - half_size + radius;
	return min(max(q.x, q.y), 0.0) + length(max(q, 0.0)) - radius;
}

void fragment() {
	vec2 point = UV * canvas_size;
	float wheel_distance = length(point - wheel_center) - wheel_radius;
	float list_distance = sd_round_rect(point - list_center, list_size * 0.5, list_radius);
	float distance = min(wheel_distance, list_distance);
	float cutout = 1.0 - smoothstep(0.0, feather, distance);
	float alpha = mask_color.a * (1.0 - cutout);
	COLOR = vec4(mask_color.rgb, alpha) * vertex_modulate;
}
