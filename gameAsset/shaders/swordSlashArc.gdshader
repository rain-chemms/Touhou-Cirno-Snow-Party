shader_type spatial;
render_mode unshaded, blend_mix, cull_disabled, depth_draw_never, shadows_disabled;

// 新月刀光：折射扭曲 + 沿方向腐蚀消散 + 刃口高光
uniform sampler2D screen_tex : hint_screen_texture, filter_linear_mipmap;
uniform sampler2D slash_tex : source_color, filter_linear, repeat_disable;
uniform vec4 core_color : source_color = vec4(1.0, 1.0, 1.0, 1.0);
uniform vec4 edge_color : source_color = vec4(0.45, 0.80, 1.0, 1.0);
uniform float intensity : hint_range(0.2, 4.0) = 1.9;
uniform float fade : hint_range(0.0, 1.0) = 1.0;
uniform float erode : hint_range(0.0, 1.0) = 0.0;
uniform float progress : hint_range(0.0, 1.0) = 1.0;   // 剑刃已扫到的位置      // 0=完整 1=完全腐蚀
uniform float refract : hint_range(0.0, 0.06) = 0.012;
uniform float rim_power : hint_range(0.5, 6.0) = 2.4;

float hash(vec2 p) {
	return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

void fragment() {
	float along = clamp(UV.x, 0.0, 1.0);    // 0=尾 1=刃口扫过方向
	float across = clamp(UV.y, 0.0, 1.0);   // 0=内缘 1=外缘

	float tex = texture(slash_tex, vec2(along, across)).a;
	float crescent = pow(sin(along * 3.1415926), 0.55);
	float rim = pow(across, rim_power);

	// —— 沿扫过方向推进的腐蚀：一条烧蚀线从刀尾扫向刃口 ——
	float noise = hash(floor(vec2(along * 64.0, across * 20.0)));
	float ragged = (noise - 0.5) * 0.05;                  // 破碎边缘
	float wipe = erode * 1.15;                            // 腐蚀线位置
	// 径向腐蚀速度：内缘快、外缘慢（层内也是这个规律）
	float radialSpeed = mix(1.75, 1.0, across);
	float alongEff = along * radialSpeed;
	float dissolve = smoothstep(0.0, 0.06, alongEff - wipe + ragged);
	// 腐蚀线上的一圈余烬高亮
	float burning = 1.0 - smoothstep(0.0, 0.05, abs(alongEff - wipe + ragged * 0.5));

	// —— 折射：内缘偏移更大，透过背景产生扭曲 ——
	vec2 offset = vec2(0.0, (1.0 - across) * refract * (0.7 + 0.3 * sin(TIME * 26.0)));
	vec3 behind = texture(screen_tex, SCREEN_UV + offset).rgb;
	// 防止采样到画面外/无数据时出现纯黑斑块
	behind = max(behind, vec3(0.35));   // 抬亮下限，避免刀光里出现暗斑/黑点

	vec3 glowColor = mix(edge_color.rgb, core_color.rgb, rim);
	vec3 color = mix(behind * 0.55 + edge_color.rgb * 0.45, glowColor * intensity, clamp(rim * 0.9 + burning * 0.6, 0.0, 1.0));

	// 挥砍阶段：只显示半径线扫过的部分（线前方完全不出现）
	float sweepMask = smoothstep(progress + 0.05, progress - 0.05, along);
	// 腐蚀阶段：只显示尚未被烧掉的部分
	float erodeMask = smoothstep(0.0, 0.06, alongEff - wipe);
	float headMask = mix(sweepMask, erodeMask, step(0.001, erode));
	// 起手边的径向亮线：外侧亮度与 EdgeArc 一致，内侧略暗
	float headGlow = smoothstep(0.12, 0.0, abs(along - progress));
	float headOuter = mix(0.55, 2.8, pow(across, 1.5));

	// 半径线是"刀"本身：挥砍阶段领先于圆弧（圆弧跟在它后面长出来），
	// 腐蚀阶段则贴在腐蚀前沿上，随外径一起推进。
	// 半径线只在挥砍阶段存在：挥完后留在刃口位置，随腐蚀一起淡出，
	// 不再跟随腐蚀前沿（否则会出现第二条慢慢移动的线）
	float lead = progress;
	float headGlowLine = smoothstep(0.10, 0.0, abs(along - lead));
	float lineLife = 1.0 - smoothstep(0.0, 0.30, erode);

	float alpha = dissolve * crescent * (0.10 + rim * 0.75 + burning * 0.5) * fade * headMask;
	alpha += headGlowLine * (0.25 + across * 0.75) * fade * lineLife;
	alpha *= 0.75 + tex * 0.5;

	color += glowColor * headGlowLine * headOuter * lineLife;
	ALBEDO = color;
	ALPHA = clamp(alpha, 0.0, 1.0);
}
