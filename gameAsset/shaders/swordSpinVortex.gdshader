shader_type spatial;
render_mode unshaded, blend_mix, cull_disabled, depth_draw_never, shadows_disabled;

// 剑状制雪机旋转阶段的环形旋风：UV.x=角度，UV.y=从内圈(0)到外圈(1)。
uniform sampler2D swirl_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform sampler2D screen_tex : hint_screen_texture, filter_linear_mipmap;
uniform vec4 mist_color : source_color = vec4(0.14, 0.38, 0.68, 1.0);
uniform vec4 frost_color : source_color = vec4(0.62, 0.88, 1.0, 1.0);
uniform vec4 ring_color : source_color = vec4(0.94, 0.99, 1.0, 1.0);
uniform float opacity : hint_range(0.0, 1.0) = 1.0;
uniform float glow : hint_range(0.2, 5.0) = 1.85;
uniform float spin_speed : hint_range(0.0, 2.0) = 0.85;
uniform float blur_radius : hint_range(0.0, 0.03) = 0.024;
uniform float refract_strength : hint_range(0.0, 0.06) = 0.042;
uniform float body_base : hint_range(0.0, 1.0) = 0.40;
uniform float swirl_alpha : hint_range(0.0, 1.0) = 0.42;
uniform float ring_alpha : hint_range(0.0, 1.0) = 0.70;

void fragment() {
	float angle = UV.x;
	float radial = clamp(UV.y, 0.0, 1.0);
	float time = TIME;

	// 两层同向旋转的旋风纹理，产生持续绕圈的流动感。
	vec4 swirlA = texture(swirl_tex, vec2(angle + time * spin_speed, radial));
	vec4 swirlB = texture(swirl_tex, vec2(angle + time * spin_speed * 0.58 + 0.37, radial * 1.10 + 0.02));
	float pattern = clamp(swirlA.a * 0.70 + swirlB.a * 0.45, 0.0, 1.0);

	float innerFade = smoothstep(0.0, 0.19, radial);
	float outerFade = 1.0 - smoothstep(0.965, 0.998, radial);
	float mask = innerFade * outerFade;
	float rimBand = smoothstep(0.84, 0.94, radial) * (1.0 - smoothstep(0.965, 0.998, radial));

	// 从中心向外扩散的轻微折射 + 九次屏幕采样模糊。
	float wobble = 0.55 + 0.45 * sin(TIME * 15.0 + angle * 6.2831853 * 2.0 + radial * 7.0);
	vec2 refr = vec2(cos(angle * 6.2831853), sin(angle * 6.2831853))
		* (radial - 0.45) * refract_strength * wobble;
	vec2 baseUv = SCREEN_UV + refr;
	float blur = blur_radius * (0.72 + 0.28 * radial);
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

	vec3 glass = max(blurred, vec3(0.18)) * 0.76 + mist_color.rgb * 0.24;
	vec3 swirlColor = mix(mist_color.rgb, frost_color.rgb, 0.35 + pattern * 0.55);
	vec3 bodyCol = mix(glass, swirlColor, 0.18 + pattern * 0.30);
	vec3 rimCol = mix(frost_color.rgb, ring_color.rgb, 0.72);

	float bodyA = (body_base + pattern * swirl_alpha) * mask;
	float rimA = ring_alpha * rimBand;
	float alpha = (bodyA + rimA) * opacity;
	vec3 color = (bodyCol * bodyA + rimCol * rimA) / max(bodyA + rimA, 0.0001);

	ALBEDO = color * glow;
	ALPHA = clamp(alpha, 0.0, 1.0);
}
