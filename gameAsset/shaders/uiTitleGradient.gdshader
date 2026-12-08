shader_type canvas_item;

// 标题：渐变填充 + 鼠标位置的局部提亮。
uniform vec4 top_color : source_color = vec4(0.392157, 0.694118, 0.905882, 1.0);
uniform vec4 bottom_color : source_color = vec4(0.945098, 0.976471, 1.0, 1.0);
uniform float gradient_height = 126.0;

// 局部高光（由 TitleGlowFx.cs 每帧更新鼠标本地坐标）
uniform vec2 mouse_local = vec2(-9999.0, -9999.0);
uniform float glow_radius = 150.0;
uniform float glow_strength = 1.0;

varying float local_y;
varying vec2 local_pos;

void vertex() {
	local_y = VERTEX.y;
	local_pos = VERTEX.xy;
}

void fragment() {
	float t = clamp(local_y / max(gradient_height, 1.0), 0.0, 1.0);
	COLOR.rgb = mix(top_color.rgb, bottom_color.rgb, t);

	// 鼠标附近明显提亮：先向白色靠拢，再额外叠加亮度
	float d = distance(local_pos, mouse_local);
	float falloff = smoothstep(glow_radius, 0.0, d);
	float glow = falloff * glow_strength;
	COLOR.rgb = mix(COLOR.rgb, vec3(1.0), clamp(glow, 0.0, 1.0));
	COLOR.rgb += vec3(0.18, 0.26, 0.34) * glow;
	COLOR.rgb = clamp(COLOR.rgb, vec3(0.0), vec3(1.0));
}
