shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never, shadows_disabled;

// 骑士踢的主拖尾：世界空间路径丝带。UV.x 横跨宽度，UV.y 从头部(0)流向尾部(1)，
// 顶点 alpha 由脚本按存活时间写入；着色器负责冰晶流纹与边缘柔化。
uniform sampler2D ribbon_tex : source_color, filter_linear_mipmap;
uniform vec4 tint : source_color = vec4(0.78, 0.94, 1.0, 1.0);
uniform float glow : hint_range(0.0, 8.0) = 2.2;
uniform float flow_speed : hint_range(0.0, 16.0) = 3.0;
uniform float flow_strength : hint_range(0.0, 1.0) = 0.18;
uniform float flow_frequency : hint_range(1.0, 32.0) = 9.0;
uniform float edge_softness : hint_range(0.0, 1.0) = 0.18;

void fragment() {
	vec4 tex = texture(ribbon_tex, UV);
	float edge = smoothstep(0.0, edge_softness, UV.x) * smoothstep(1.0, 1.0 - edge_softness, UV.x);
	float wave = 0.5 + 0.5 * sin(UV.y * flow_frequency - TIME * flow_speed);
	float shimmer = 1.0 + flow_strength * (wave - 0.5);

	ALBEDO = tex.rgb * tint.rgb * COLOR.rgb * glow * shimmer;
	ALPHA = clamp(tex.a * tint.a * COLOR.a * edge, 0.0, 1.0);
}
