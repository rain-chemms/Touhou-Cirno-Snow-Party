shader_type spatial;
render_mode unshaded, blend_mix, cull_disabled, depth_draw_never, shadows_disabled;

// 卡通化粒子：硬边亮部 + 暗部 + 菲涅尔描边，模拟手绘雪团
uniform vec4 light_color : source_color = vec4(1.0, 1.0, 1.0, 1.0);
uniform vec4 shade_color : source_color = vec4(0.72, 0.85, 0.96, 1.0);
uniform vec4 outline_color : source_color = vec4(0.42, 0.62, 0.82, 1.0);
uniform float alpha_mul : hint_range(0.0, 1.0) = 1.0;
uniform float rim_width : hint_range(0.05, 0.9) = 0.35;

void fragment() {
	float ndotl = dot(NORMAL, vec3(0.35, 0.85, 0.4));
	// 两段式色阶，卡通硬边
	float lit = step(0.15, ndotl);
	vec3 color = mix(shade_color.rgb, light_color.rgb, lit);

	// 菲涅尔描边
	float fres = 1.0 - clamp(abs(dot(NORMAL, VIEW)), 0.0, 1.0);
	float outline = step(1.0 - rim_width, fres);
	color = mix(color, outline_color.rgb, outline);

	ALBEDO = color;
	ALPHA = mix(0.85, 1.0, outline) * alpha_mul;
}
