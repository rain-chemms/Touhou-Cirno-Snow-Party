shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled;

uniform vec4 shell_color : source_color = vec4(0.42, 0.78, 0.94, 1.0);
uniform sampler2D noise_tex : repeat_enable, filter_linear_mipmap;
uniform float flow_speed = 1.2;
uniform float beam_length = 1.0;

void fragment() {
	float n = texture(noise_tex, vec2(UV.x * 1.4, UV.y * 2.2 - TIME * flow_speed)).r;
	float fresnel = pow(1.0 - abs(dot(NORMAL, VIEW)), 1.4);
	float a = (0.10 + 0.28 * fresnel) * (0.45 + 0.55 * n);
	ALBEDO = shell_color.rgb * (0.7 + 0.8 * n);
	EMISSION = ALBEDO * 1.8;
	ALPHA = a;
}
