shader_type canvas_item;

// 标题渐变：上蓝下白；描边为渐变的浅蓝；轻微倾斜
uniform vec4 top_color : source_color = vec4(0.2, 0.5, 0.96, 1.0);
uniform vec4 bottom_color : source_color = vec4(0.98, 0.99, 1.0, 1.0);
uniform vec4 outline_top_color : source_color = vec4(0.80, 0.93, 1.0, 1.0);
uniform vec4 outline_bottom_color : source_color = vec4(0.40, 0.66, 0.98, 1.0);
uniform vec4 text_color : source_color = vec4(0.94, 0.97, 1.0, 1.0);
uniform vec4 outline_color : source_color = vec4(0.62, 0.82, 1.0, 0.95);
uniform float height = 72.0;
uniform float top_y = 52.0;
uniform float skew = 0.055;

void vertex() {
	VERTEX.x += VERTEX.y * skew;
}

void fragment() {
	vec4 tex = texture(TEXTURE, UV);

	// 使用屏幕坐标计算渐变，避免字体批处理的顶点坐标不是标签本地坐标
	float screen_y = SCREEN_UV.y * 1080.0;
	float k = clamp((screen_y - top_y) / max(height, 1.0), 0.0, 1.0);
	vec3 gradient = mix(top_color.rgb, bottom_color.rgb, smoothstep(0.0, 1.0, k));
	vec3 outline_gradient = mix(outline_top_color.rgb, outline_bottom_color.rgb, smoothstep(0.0, 1.0, k));

	// 区分文字填充与描边顶点色
	float d_text = distance(COLOR.rgb, text_color.rgb);
	float d_outline = distance(COLOR.rgb, outline_color.rgb);
	float is_outline = 1.0 - step(d_outline, d_text);

	COLOR = vec4(mix(gradient, outline_gradient, is_outline), tex.a * COLOR.a);
}
