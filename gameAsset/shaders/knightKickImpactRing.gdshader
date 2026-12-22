shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never, shadows_disabled;

// 骑士踢落地的独立冰爆环：水平地面Quad，脚本控制扩散与fade。
uniform sampler2D burst_tex : source_color, filter_linear_mipmap;
uniform vec4 tint : source_color = vec4(0.82, 0.96, 1.0, 1.0);
uniform float glow : hint_range(0.0, 10.0) = 2.6;
uniform float fade : hint_range(0.0, 1.0) = 1.0;

void fragment() {
	vec4 tex = texture(burst_tex, UV);
	float pulse = 0.94 + 0.06 * sin(TIME * 26.0 + UV.x * 8.0);
	ALBEDO = tex.rgb * tint.rgb * glow * pulse;
	ALPHA = clamp(tex.a * tint.a * fade, 0.0, 1.0);
}
