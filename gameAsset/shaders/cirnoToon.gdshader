// Cirno toon shading - reproduces the flat MToon look from the Blender scene.
// lit   = albedo * base_color
// shade = albedo * shade_color  (switched by N dot L, softness 0 = hard cel edge)
// Not affected by scene lights (fixed light direction), so colours match the Blender preview.
shader_type spatial;
render_mode unshaded, depth_prepass_alpha, cull_disabled, shadows_disabled;

uniform sampler2D albedo_texture : source_color, filter_linear_mipmap, repeat_enable;
uniform vec4 base_color : source_color = vec4(1.0, 1.0, 1.0, 1.0);
uniform vec4 shade_color : source_color = vec4(0.85, 0.88, 1.0, 1.0);

// main light direction in world space (surface -> light)
uniform vec3 light_direction = vec3(0.36, 0.72, 0.60);
uniform float shade_threshold : hint_range(-1.0, 1.0) = 0.0;
uniform float shade_softness : hint_range(0.0, 0.5) = 0.06;
uniform float shade_strength : hint_range(0.0, 1.0) = 1.0;

uniform float alpha_scissor : hint_range(0.0, 1.0) = 0.5;

// rim light (hair / ribbon / ice wings)
uniform vec4 rim_color : source_color = vec4(0.80, 0.93, 1.0, 1.0);
uniform float rim_strength : hint_range(0.0, 1.0) = 0.0;
uniform float rim_power : hint_range(0.5, 8.0) = 3.0;

// inner edge line: darkens the silhouette with fresnel instead of a hull outline,
// so thin geometry (fingers) never breaks into spikes.
uniform vec4 edge_color : source_color = vec4(0.50, 0.47, 0.58, 1.0);
uniform float edge_darken : hint_range(0.0, 1.0) = 0.0;
uniform float edge_power : hint_range(1.0, 8.0) = 3.0;

void fragment() {
	vec4 tex = texture(albedo_texture, UV);
	vec3 albedo = tex.rgb;

	vec3 world_normal = normalize((INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).xyz);
	vec3 view_dir = normalize(-VERTEX);

	float ndl = dot(world_normal, normalize(light_direction));
	float lit = smoothstep(shade_threshold - shade_softness, shade_threshold + shade_softness, ndl);

	vec3 lit_color = albedo * base_color.rgb;
	vec3 shade = albedo * shade_color.rgb * shade_strength;
	vec3 color = mix(shade, lit_color, lit);

	float facing = 1.0 - clamp(dot(view_dir, world_normal), 0.0, 1.0);

	if (rim_strength > 0.0) {
		color += rim_color.rgb * rim_strength * pow(facing, rim_power);
	}

	if (edge_darken > 0.0) {
		color = mix(color, color * edge_color.rgb, pow(facing, edge_power) * edge_darken);
	}

	ALBEDO = color;
	ALPHA = tex.a * base_color.a;
	ALPHA_SCISSOR_THRESHOLD = alpha_scissor;
}
