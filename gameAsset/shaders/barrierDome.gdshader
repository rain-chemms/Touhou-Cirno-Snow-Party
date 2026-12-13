shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never;

// 博丽大结界：半球罩，越高越透明，叠加网格与边缘光

uniform vec4 tint : source_color = vec4(0.62, 0.52, 1.0, 1.0);
uniform float dome_height = 340.0;
uniform float base_alpha = 0.22;
uniform float grid_amount = 0.10;
uniform vec2 grid_scale = vec2(64.0, 32.0);

varying vec3 v_world;

void vertex() {
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	float h = clamp(v_world.y / dome_height, 0.0, 1.0);
	float top_fade = pow(1.0 - h, 1.6);

	float fres = pow(1.0 - abs(dot(NORMAL, VIEW)), 2.2);

	vec2 uv = UV * grid_scale;
	vec2 g = abs(fract(uv) - 0.5);
	float line = smoothstep(0.46, 0.5, max(g.x, g.y));

	float a = (base_alpha + 0.35 * fres + grid_amount * line) * (0.15 + 0.85 * top_fade);
	a = clamp(a, 0.0, 0.75);

	ALBEDO = tint.rgb * (0.9 + 0.4 * fres);
	ALPHA = a;
}
