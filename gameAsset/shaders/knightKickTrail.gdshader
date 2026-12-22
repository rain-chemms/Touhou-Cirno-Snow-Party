shader_type spatial;
render_mode unshaded, blend_mix, cull_disabled, depth_draw_never, shadows_disabled;

// 骑士踢拖尾的雪雾粒子：相机billboard + 每颗粒子随机旋转/闪烁，
// 贴图使用独立的雪雾团，不再使用竖向拖尾贴图。
uniform sampler2D trail_tex : source_color, filter_linear_mipmap;
uniform vec4 tint : source_color = vec4(0.72, 0.93, 1.0, 0.7);
uniform float glow : hint_range(0.0, 8.0) = 1.8;
uniform float flow_speed : hint_range(0.0, 16.0) = 2.4;
uniform float flow_strength : hint_range(0.0, 1.0) = 0.14;
uniform float flow_frequency : hint_range(1.0, 32.0) = 8.0;
uniform float twinkle_speed : hint_range(0.0, 16.0) = 2.5;
uniform float twinkle_strength : hint_range(0.0, 1.0) = 0.12;

varying float v_rot;
varying float v_phase;

void vertex() {
	v_rot = INSTANCE_CUSTOM.x * 6.2831853;
	v_phase = INSTANCE_CUSTOM.y * 6.2831853;
	// 保留粒子缩放，仅把旋转基底替换为相机朝向。
	mat4 billboard = MODEL_MATRIX;
	vec3 particle_scale = vec3(length(MODEL_MATRIX[0].xyz), length(MODEL_MATRIX[1].xyz), 1.0);
	billboard[0].xyz = INV_VIEW_MATRIX[0].xyz * particle_scale.x;
	billboard[1].xyz = INV_VIEW_MATRIX[1].xyz * particle_scale.y;
	billboard[2].xyz = INV_VIEW_MATRIX[2].xyz;
	MODELVIEW_MATRIX = VIEW_MATRIX * billboard;
}

void fragment() {
	vec2 uv = UV - 0.5;
	float c = cos(v_rot);
	float s = sin(v_rot);
	uv = mat2(vec2(c, -s), vec2(s, c)) * uv + 0.5;

	vec4 tex = texture(trail_tex, uv);
	float wave = 0.5 + 0.5 * sin(UV.y * flow_frequency - TIME * flow_speed + v_phase);
	float twinkle = 1.0 + twinkle_strength * sin(TIME * twinkle_speed + v_phase * 2.0);
	float shimmer = 1.0 + flow_strength * (wave - 0.5);

	ALBEDO = tex.rgb * tint.rgb * COLOR.rgb * glow * shimmer * twinkle;
	ALPHA = clamp(tex.a * tint.a * COLOR.a, 0.0, 1.0);
}
