shader_type spatial;
render_mode unshaded, cull_front, depth_draw_never;

// 结界外壳描边：只渲染背面（cull_front），形成一圈深色轮廓

uniform vec4 line_color : source_color = vec4(0.36, 0.26, 0.72, 1.0);
uniform float dome_height = 340.0;
uniform float strength = 0.55;

varying vec3 v_world;

void vertex() {
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	float h = clamp(v_world.y / dome_height, 0.0, 1.0);
	float top_fade = pow(1.0 - h, 1.4);

	float fres = pow(1.0 - abs(dot(NORMAL, VIEW)), 1.5);
	float a = strength * (0.25 + 0.75 * fres) * top_fade;

	ALBEDO = line_color.rgb;
	ALPHA = clamp(a, 0.0, 0.8);
}
