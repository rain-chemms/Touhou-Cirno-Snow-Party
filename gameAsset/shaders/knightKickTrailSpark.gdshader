shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never, shadows_disabled;

// 骑士踢拖尾/撞击用的冰屑与闪光粒子：相机billboard，保留粒子缩放，
// 随机朝向由 INSTANCE_CUSTOM.x 提供。
uniform sampler2D albedo_tex : source_color, filter_linear_mipmap;
uniform vec4 tint : source_color = vec4(0.82, 0.96, 1.0, 1.0);
uniform float glow : hint_range(0.0, 10.0) = 3.0;
uniform float twinkle_speed : hint_range(0.0, 16.0) = 4.5;
uniform float twinkle_strength : hint_range(0.0, 1.0) = 0.22;

varying float v_rot;
varying float v_phase;

void vertex() {
	v_rot = INSTANCE_CUSTOM.x * 6.2831853;
	v_phase = INSTANCE_CUSTOM.y * 6.2831853;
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

	vec4 tex = texture(albedo_tex, uv);
	float twinkle = 1.0 + twinkle_strength * sin(TIME * twinkle_speed + v_phase * 2.0);
	ALBEDO = tex.rgb * tint.rgb * COLOR.rgb * glow * twinkle;
	ALPHA = clamp(tex.a * tint.a * COLOR.a, 0.0, 1.0);
}
