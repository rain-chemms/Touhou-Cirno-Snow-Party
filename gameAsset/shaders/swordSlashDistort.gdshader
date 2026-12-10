shader_type spatial;
render_mode unshaded, blend_mix, cull_disabled, depth_draw_never, shadows_disabled;

// 刀光折射层：只采样屏幕并把背景沿刀光方向推移，产生"空气被劈开"的扭曲
uniform sampler2D screen_tex : hint_screen_texture, filter_linear_mipmap;
uniform float strength : hint_range(0.0, 0.08) = 0.028;
uniform float fade : hint_range(0.0, 1.0) = 1.0;
uniform float erode : hint_range(0.0, 1.0) = 0.0;

void fragment() {
	float along = clamp(UV.x, 0.0, 1.0);
	float across = clamp(UV.y, 0.0, 1.0);

	// 月牙外形
	float crescent = pow(sin(along * 3.1415926), 0.55);

	// 只作用在中段厚度（内缘太薄、刃口留白）
	float band = smoothstep(0.05, 0.45, across) * (1.0 - smoothstep(0.72, 0.95, across));

	// 沿弧线切线方向推移，并带轻微时间抖动
	float tangent = along * 6.2831853;
	vec2 dir = vec2(cos(tangent), sin(tangent)) * strength * (0.6 + 0.4 * sin(TIME * 22.0));
	vec2 uv = clamp(SCREEN_UV + dir, vec2(0.002), vec2(0.998));

	vec3 sampled = texture(screen_tex, uv).rgb;

	ALBEDO = sampled;
	ALPHA = clamp(band * crescent * fade * (1.0 - erode) * 0.9, 0.0, 1.0);
}
