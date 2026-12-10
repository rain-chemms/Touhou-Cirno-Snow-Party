shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never, shadows_disabled;

// 雪剑剑气：贴图驱动的弯月，带沿飞行方向的腐蚀消散
uniform sampler2D slash_tex : source_color, filter_linear_mipmap;
uniform vec4 core_color : source_color = vec4(1.0, 1.0, 1.0, 1.0);
uniform vec4 edge_color : source_color = vec4(0.45, 0.80, 1.0, 1.0);
uniform float intensity : hint_range(0.2, 5.0) = 2.0;
uniform float fade : hint_range(0.0, 1.0) = 1.0;
uniform float erode : hint_range(0.0, 1.0) = 0.0;

float hash(vec2 p) {
	return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

void fragment() {
	float along = clamp(UV.x, 0.0, 1.0);      // 0 左端, 1 右端
	float across = clamp(UV.y, 0.0, 1.0);     // 0 内缘, 1 刃口

	float tex = texture(slash_tex, vec2(along, across)).a;

	// 香蕉形：两端收尖
	float crescent = pow(sin(along * 3.1415926), 0.5);
	// 刃口高光
	float rim = pow(across, 1.8);

	// 腐蚀沿飞行方向：内缘（尾部）先消失，外缘（前端）最后
	float cut = erode * 1.2;
	float dissolve = smoothstep(cut, cut + 0.22, across);

	// 腐蚀边界的一条细亮边
	float burn = (1.0 - smoothstep(0.0, 0.05, abs(across - cut))) * step(0.01, erode);

	vec3 color = mix(edge_color.rgb, core_color.rgb, rim);
	color += edge_color.rgb * 0.35 + core_color.rgb * burn * 0.9;

	float alpha = crescent * (0.34 + rim * 0.72) * dissolve * fade;   // 内缘也可见，月牙弧度更明显
	alpha *= 0.8 + tex * 0.5;

	ALBEDO = color * intensity;
	ALPHA = clamp(alpha, 0.0, 1.0);
}
