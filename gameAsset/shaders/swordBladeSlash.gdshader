shader_type spatial;
render_mode unshaded, blend_mix, cull_disabled, depth_draw_never, shadows_disabled;

// 尖头刃月牙：UV.x 沿刀光长度方向，UV.y 从内缘(0)到刃口(1)。
uniform sampler2D blade_tex : source_color, filter_linear_mipmap, repeat_disable;
uniform sampler2D screen_tex : hint_screen_texture, filter_linear_mipmap;
uniform vec4 mist_color : source_color = vec4(0.12, 0.35, 0.65, 1.0);
uniform vec4 frost_color : source_color = vec4(0.62, 0.88, 1.0, 1.0);
uniform vec4 edge_color : source_color = vec4(0.95, 0.995, 1.0, 1.0);
uniform float glow : hint_range(0.2, 5.0) = 2.0;
uniform float opacity : hint_range(0.0, 1.0) = 1.0;
uniform float sweep : hint_range(0.0, 1.0) = 1.0;
uniform float erode : hint_range(0.0, 1.0) = 0.0;
uniform float refract_strength : hint_range(0.0, 0.06) = 0.032;
uniform float blur_radius : hint_range(0.0, 0.03) = 0.018;
uniform float edge_power : hint_range(0.5, 6.0) = 2.0;
uniform float body_alpha : hint_range(0.0, 1.0) = 0.62;
uniform float edge_alpha : hint_range(0.0, 1.0) = 0.72;
uniform float lead_alpha : hint_range(0.0, 1.0) = 0.58;

void fragment() {
	float along = clamp(UV.x, 0.0, 1.0);
	float across = clamp(UV.y, 0.0, 1.0);

	float fiber = clamp(texture(blade_tex, vec2(along, across)).a * 1.35, 0.0, 1.0);
	float shimmer = 0.90 + 0.10 * sin(TIME * 14.0 + along * 17.0 + across * 8.0);

	// 柔化的刃形：亮线略向内收，刃身边界用透明度羽化，避免硬切边。
	float outerBand = smoothstep(0.77, 0.90, across);
	float outerFade = 1.0 - smoothstep(0.93, 0.998, across);
	float rim = pow(outerBand, edge_power) * outerFade;
	float innerRim = smoothstep(0.0, 0.025, across)
		* (1.0 - smoothstep(0.04, 0.12, across)) * 0.35;
	float edge = max(rim, innerRim);
	float bodyVisible = smoothstep(0.03, 0.17, across)
		* (1.0 - smoothstep(0.82, 0.98, across));

	// 沿刃身推进的扫光，以及扫光前沿的柔化亮弧。
	float reveal = smoothstep(sweep + 0.035, sweep - 0.035, along);
	float lead = (1.0 - smoothstep(0.0, 0.045, abs(along - sweep)))
		* (1.0 - smoothstep(0.93, 1.0, sweep));
	// 消散阶段从起点向刃尖烧蚀，保留尖头形状到最后。
	float dissolve = smoothstep(
		0.0, 0.06,
		along * 1.10 + 0.055 - erode * 1.20 + (fiber - 0.5) * 0.09);

	// 不规则折射 + 多次采样的屏幕模糊，让刃身像透过冰晶玻璃一样模糊背后的画面。
	float wobble = 0.55 + 0.45 * sin(TIME * 16.0 + along * 12.0);
	vec2 baseUv = SCREEN_UV + vec2(0.0, (across - 0.5) * refract_strength * wobble);
	float blur = blur_radius * (0.55 + 0.45 * bodyVisible);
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
	vec3 glass = mix(max(blurred, vec3(0.22)), mist_color.rgb, 0.11 + fiber * 0.20);

	float bodyA = body_alpha * bodyVisible * (0.62 + fiber * 0.58) * shimmer;
	float edgeA = edge_alpha * edge * (0.56 + fiber * 0.78) * shimmer;
	float leadA = lead_alpha * lead * (0.30 + across * 0.70);

	vec3 bodyCol = mix(glass, frost_color.rgb, 0.11 + fiber * 0.25);
	vec3 edgeCol = mix(frost_color.rgb, edge_color.rgb, clamp(outerBand * 0.80 + lead * 0.25, 0.0, 1.0));

	float alpha = (bodyA + edgeA + leadA) * reveal * dissolve * opacity;
	vec3 color = (bodyCol * bodyA + edgeCol * edgeA + edge_color.rgb * leadA)
		/ max(bodyA + edgeA + leadA, 0.0001);

	ALBEDO = color * glow;
	ALPHA = clamp(alpha, 0.0, 1.0);
}
