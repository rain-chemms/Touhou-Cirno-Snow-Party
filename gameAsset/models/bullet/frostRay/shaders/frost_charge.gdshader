shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled;

uniform vec4 charge_color : source_color = vec4(0.55, 0.88, 1.0, 1.0);
uniform float pulse_speed = 8.0;

void fragment() {
	float pulse = 0.85 + 0.15 * sin(TIME * pulse_speed);
	float rim = pow(1.0 - abs(dot(NORMAL, VIEW)), 1.2);
	ALBEDO = charge_color.rgb * (0.8 + rim * 0.8);
	EMISSION = ALBEDO * (1.6 + rim * 1.2) * pulse;
	ALPHA = 0.35 + 0.45 * rim;
}
