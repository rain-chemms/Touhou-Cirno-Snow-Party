shader_type canvas_item;

// 固定圆形头像：纹理已在加载时裁成正方形，这里按 UV 画圆并加环。
uniform vec4 ring_color : source_color = vec4(0.42, 0.55, 0.72, 1.0);
uniform float ring_width = 0.05;

void fragment() {
	vec2 uv = UV - 0.5;
	float dist = length(uv) * 2.0;

	if (dist > 1.0) {
		discard;
	}

	vec3 color = texture(TEXTURE, UV).rgb;

	float edge = smoothstep(1.0 - ring_width * 2.0, 1.0, dist);
	color = mix(color, ring_color.rgb, edge);

	COLOR = vec4(color, 1.0);
}
