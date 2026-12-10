shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never, shadows_disabled;

// 近战范围指示：所有外侧边高亮，外缘向内逐渐透明（类似大玉）
uniform vec4 fill_color : source_color = vec4(0.45, 0.80, 1.0, 1.0);
uniform vec4 edge_color : source_color = vec4(0.95, 1.0, 1.0, 1.0);
uniform float intensity : hint_range(0.2, 4.0) = 1.1;
uniform float fade : hint_range(0.0, 1.0) = 1.0;

void fragment() {
	float along = clamp(UV.x, 0.0, 1.0);    // 0 内缘 → 1 外缘
	float across = clamp(UV.y, 0.0, 1.0);   // 沿扇形角度

	// 外缘亮线
	float rimOuter = smoothstep(0.90, 0.985, along) * (1.0 - smoothstep(0.99, 1.0, along));
	// 两侧半径边亮线
	float sideEdge = (1.0 - smoothstep(0.0, 0.035, across))
		+ (1.0 - smoothstep(0.0, 0.035, 1.0 - across));
	sideEdge = clamp(sideEdge, 0.0, 1.0) * smoothstep(0.05, 0.35, along);

	float edge = clamp(rimOuter + sideEdge, 0.0, 1.0);

	// 从外缘向内逐渐透明
	float body = pow(along, 2.2) * 0.42;

	ALBEDO = mix(fill_color.rgb, edge_color.rgb, edge) * intensity * 1.7;
	ALPHA = clamp((body + edge * 1.0) * fade, 0.0, 1.0);
}
