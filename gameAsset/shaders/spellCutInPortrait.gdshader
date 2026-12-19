shader_type canvas_item;

// 符卡播报立绘：整体半透明，四周使用柔和渐隐，避免贴图边界生硬。
uniform float opacity : hint_range(0.0, 1.0) = 0.65;
uniform float fade_top : hint_range(0.0, 0.4) = 0.035;
uniform float fade_bottom : hint_range(0.0, 0.4) = 0.10;
uniform float fade_left : hint_range(0.0, 0.2) = 0.018;
uniform float fade_right : hint_range(0.0, 0.2) = 0.018;

varying vec4 vertex_modulate;

void vertex() {
	vertex_modulate = COLOR;
}

void fragment() {
	vec4 base = texture(TEXTURE, UV);
	float alpha = base.a * opacity;
	alpha *= smoothstep(0.0, max(fade_top, 0.0001), UV.y);
	alpha *= 1.0 - smoothstep(1.0 - max(fade_bottom, 0.0001), 1.0, UV.y);
	alpha *= smoothstep(0.0, max(fade_left, 0.0001), UV.x);
	alpha *= 1.0 - smoothstep(1.0 - max(fade_right, 0.0001), 1.0, UV.x);
	COLOR = vec4(base.rgb * vertex_modulate.rgb, alpha * vertex_modulate.a);
}
