shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_opaque;

uniform vec4 core_color : source_color = vec4(0.78, 0.96, 1.0, 1.0);
uniform sampler2D noise_tex : repeat_enable, filter_linear_mipmap;
uniform float flow_speed = 1.8;
uniform float beam_length = 1.0;

void fragment() {
	float n = texture(noise_tex, vec2(UV.x * 2.0, UV.y * 3.0 - TIME * flow_speed)).r;
	float stripe = 0.72 + 0.28 * sin(UV.y * 70.0 - TIME * 10.0 + n * 8.0);
	ALBEDO = mix(core_color.rgb, vec3(1.0), n * 0.45);
	EMISSION = ALBEDO * (1.5 + stripe * 1.8);
	ALPHA = 1.0;
}
