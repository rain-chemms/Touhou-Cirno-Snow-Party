shader_type spatial;
render_mode unshaded, cull_back, depth_draw_opaque;

// 雪面：不受场景光照影响，避免蓝调环境光把雪染灰；用固定太阳方向做卡通分层

uniform sampler2D snow_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform vec4 snow_color : source_color = vec4(0.99, 0.995, 1.0, 1.0);
uniform vec4 rock_color : source_color = vec4(0.56, 0.60, 0.68, 1.0);
uniform vec4 shade_color : source_color = vec4(0.78, 0.86, 0.96, 1.0);
uniform vec3 sun_dir = vec3(0.35, 0.78, 0.35);
uniform float tex_scale = 0.055;
uniform float rock_threshold = 0.55;
uniform float rock_softness = 0.16;

varying vec3 v_world_normal;
varying vec3 v_world_pos;

void vertex() {
	v_world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
	v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec3 n = normalize(v_world_normal);
	float slope = clamp(n.y, 0.0, 1.0);
	float snow_mask = smoothstep(rock_threshold, rock_threshold + rock_softness, slope);

	// 三平面投影雪贴图
	vec3 w = pow(abs(n), vec3(4.0));
	w /= (w.x + w.y + w.z);
	float s_top = texture(snow_tex, v_world_pos.xz * tex_scale).r;
	float s_side = texture(snow_tex, v_world_pos.xy * tex_scale).r;
	float s_side2 = texture(snow_tex, v_world_pos.zy * tex_scale).r;
	float snow_n = s_top * w.y + s_side * w.x + s_side2 * w.z;

	vec3 snow = snow_color.rgb * (0.84 + 0.26 * snow_n);
	vec3 rock = rock_color.rgb * (0.82 + 0.30 * snow_n);
	vec3 base = mix(rock, snow, snow_mask);

	// 固定方向卡通光照
	float ndl = clamp(dot(n, normalize(sun_dir)), 0.0, 1.0);
	float bands = 0.70 + 0.30 * smoothstep(0.10, 0.55, ndl);

	vec3 col = mix(shade_color.rgb, base, bands);
	ALBEDO = col;
	EMISSION = col * 0.10;
}
