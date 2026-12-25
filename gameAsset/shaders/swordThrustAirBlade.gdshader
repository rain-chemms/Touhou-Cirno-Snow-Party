shader_type spatial;
render_mode unshaded, blend_mix, cull_disabled, depth_draw_never, shadows_disabled;

// 最后一刺的扁气刃：形状由 airBlade.png 的透明通道定义，UV.x 指向刺出方向。
uniform sampler2D blade_tex : source_color, filter_linear_mipmap, repeat_disable;
uniform sampler2D screen_tex : hint_screen_texture, filter_linear_mipmap;
uniform vec4 tint : source_color = vec4(0.86, 0.96, 1.0, 1.0);
uniform float glow : hint_range(0.2, 5.0) = 2.2;
uniform float opacity : hint_range(0.0, 1.0) = 1.0;
uniform float sweep : hint_range(0.0, 1.0) = 1.0;
uniform float erode : hint_range(0.0, 1.0) = 0.0;
uniform float blur_radius : hint_range(0.0, 0.03) = 0.016;
uniform float refract_strength : hint_range(0.0, 0.06) = 0.028;

void fragment() {
	vec2 uv = UV;
	vec4 blade = texture(blade_tex, uv);
	float along = clamp(uv.x, 0.0, 1.0);
	float across = clamp(uv.y, 0.0, 1.0);
	float shimmer = 0.90 + 0.10 * sin(TIME * 13.0 + along * 16.0 + across * 7.0);

	// 沿气刃长度依次展开、再从尾端向尖端消散；亮边比刃身更晚消散，形成余辉。
	float reveal = smoothstep(sweep + 0.035, sweep - 0.035, along);
	float lead = (1.0 - smoothstep(0.0, 0.04, abs(along - sweep)))
		* (1.0 - smoothstep(0.93, 1.0, sweep));
	float edgeMask = smoothstep(0.72, 0.95, blade.r) * smoothstep(0.08, 0.35, blade.a);
	float dissolve = smoothstep(
		0.0, 0.10,
		along * 1.10 + 0.055 - erode * 1.20 + (blade.a - 0.5) * 0.06 + edgeMask * 0.15);

	// 刃身内部采用多次采样的屏幕模糊，叠加轻微不规则折射。
	float wobble = 0.55 + 0.45 * sin(TIME * 15.0 + along * 10.0 + across * 6.0);
	vec2 baseUv = SCREEN_UV + vec2(0.0, (across - 0.5) * refract_strength * wobble);
	float blur = blur_radius * (0.65 + 0.35 * blade.a);
	vec2 bx = vec2(blur, 0.0);
	vec2 by = vec2(0.0, blur);
	vec2 bd = vec2(blur * 0.7071, blur * 0.7071);
	vec3 blurred =
		texture(screen_tex, clamp(baseUv, vec2(0.001), vec2(0.999))).rgb * 0.20
		+ texture(screen_tex, clamp(baseUv + bx, vec2(0.001), vec2(0.999))).rgb * 0.12
		+ texture(screen_tex, clamp(baseUv - bx, vec2(0.001), vec2(0.999))).rgb * 0.12
		+ texture(screen_tex, clamp(baseUv + by, vec2(0.001), vec2(0.999))).rgb * 0.12
		+ texture(screen_tex, clamp(baseUv - by, vec2(0.001), vec2(0.999))).rgb * 0.12
		+ texture(screen_tex, clamp(baseUv + bd, vec2(0.001), vec2(0.999))).rgb * 0.08
		+ texture(screen_tex, clamp(baseUv - bd, vec2(0.001), vec2(0.999))).rgb * 0.08
		+ texture(screen_tex, clamp(baseUv + vec2(bd.x, -bd.y), vec2(0.001), vec2(0.999))).rgb * 0.08
		+ texture(screen_tex, clamp(baseUv + vec2(-bd.x, bd.y), vec2(0.001), vec2(0.999))).rgb * 0.08;

	vec3 glass = mix(max(blurred, vec3(0.22)), blade.rgb * tint.rgb, 0.38);
	vec3 color = glass + vec3(0.55, 0.80, 1.0) * lead * blade.a * 0.55;
	color += vec3(0.35, 0.62, 0.95) * edgeMask * 0.16;

	float alpha = (blade.a + lead * blade.a * 0.25) * reveal * dissolve * opacity * shimmer;
	ALBEDO = color * glow;
	ALPHA = clamp(alpha, 0.0, 1.0);
}
