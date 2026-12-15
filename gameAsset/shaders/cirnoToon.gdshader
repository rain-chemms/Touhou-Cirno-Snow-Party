// Cirno toon shading (MToon-like, fixed stylised light).
// Improvements over the previous 2-tone version:
//  - deep shade band + mid shade band (three-tone cel shading)
//  - procedural matcap highlight (hair / skin / cloth soft sheen)
//  - rim light, emission, optional normal map
//  - GI equalisation so shaded areas keep their hue
shader_type spatial;
render_mode unshaded, depth_prepass_alpha, cull_disabled, shadows_disabled;

uniform sampler2D albedo_texture : source_color, filter_linear_mipmap, repeat_enable;
uniform sampler2D normal_texture : hint_normal, filter_linear_mipmap, repeat_enable;
uniform float normal_strength : hint_range(0.0, 2.0) = 0.0;

uniform vec4 base_color : source_color = vec4(1.0, 1.0, 1.0, 1.0);
uniform vec4 shade_color : source_color = vec4(0.85, 0.88, 1.0, 1.0);
uniform vec4 shade_color_deep : source_color = vec4(0.65, 0.70, 0.88, 1.0);
uniform float gi_equalization : hint_range(0.0, 1.0) = 0.35;

// main light direction in world space (surface -> light)
uniform vec3 light_direction = vec3(0.36, 0.72, 0.60);
uniform float shade_threshold : hint_range(-1.0, 1.0) = 0.0;
uniform float shade_softness : hint_range(0.0, 0.5) = 0.06;
uniform float shade_strength : hint_range(0.0, 1.0) = 1.0;
uniform float deep_threshold : hint_range(-1.0, 0.5) = -0.55;
uniform float deep_softness : hint_range(0.0, 0.5) = 0.25;

uniform float alpha_scissor : hint_range(0.0, 1.0) = 0.5;

// rim light (hair / ribbon / ice wings)
uniform vec4 rim_color : source_color = vec4(0.80, 0.93, 1.0, 1.0);
uniform float rim_strength : hint_range(0.0, 1.0) = 0.0;
uniform float rim_power : hint_range(0.5, 8.0) = 3.0;

// matcap-ish soft highlight
uniform vec4 matcap_color : source_color = vec4(1.0, 1.0, 1.0, 1.0);
uniform float matcap_strength : hint_range(0.0, 1.0) = 0.0;

// emission (ice wings etc.)
uniform vec4 emission_color : source_color = vec4(0.4, 0.7, 1.0, 1.0);
uniform float emission_strength : hint_range(0.0, 2.0) = 0.0;

// inner edge line: darkens the silhouette with fresnel instead of a hull outline
uniform vec4 edge_color : source_color = vec4(0.50, 0.47, 0.58, 1.0);
uniform float edge_darken : hint_range(0.0, 1.0) = 0.0;
uniform float edge_power : hint_range(1.0, 8.0) = 3.0;

void fragment() {
	vec4 tex = texture(albedo_texture, UV);
	vec3 albedo = tex.rgb;

	vec3 n = normalize(NORMAL);
	if (normal_strength > 0.0) {
		vec3 map = texture(normal_texture, UV).rgb * 2.0 - 1.0;
		map.xy *= normal_strength;
		n = normalize(n + vec3(map.xy, 0.0));
	}

	vec3 world_normal = normalize((INV_VIEW_MATRIX * vec4(n, 0.0)).xyz);
	vec3 view_dir = normalize(-VERTEX);

	float ndl = dot(world_normal, normalize(light_direction));

	float lit = smoothstep(shade_threshold - shade_softness, shade_threshold + shade_softness, ndl);
	float deep = smoothstep(deep_threshold - deep_softness, deep_threshold + deep_softness, ndl);

	vec3 lit_color = albedo * base_color.rgb;
	vec3 shade = albedo * shade_color.rgb * shade_strength;
	vec3 deep_color = albedo * shade_color_deep.rgb * shade_strength;

	// GI equalisation: lift shade towards albedo hue so it does not turn grey
	shade = mix(shade, albedo, gi_equalization * 0.5);
	deep_color = mix(deep_color, albedo, gi_equalization * 0.35);

	vec3 color = mix(deep_color, shade, deep);
	color = mix(color, lit_color, lit);

	// soft matcap sheen: upper-left highlight plus vertical falloff
	vec3 view_normal = normalize(n);
	float sheen = pow(max(dot(view_normal, normalize(vec3(-0.35, 0.55, 0.75))), 0.0), 5.0);
	sheen += 0.35 * smoothstep(-0.2, 0.9, view_normal.y);
	color += matcap_color.rgb * matcap_strength * sheen * 0.35;

	float facing = 1.0 - clamp(dot(view_dir, world_normal), 0.0, 1.0);

	if (rim_strength > 0.0) {
		color += rim_color.rgb * rim_strength * pow(facing, rim_power);
	}

	if (emission_strength > 0.0) {
		color += emission_color.rgb * emission_strength * (0.35 + 0.65 * max(albedo.b, 0.0));
	}

	if (edge_darken > 0.0) {
		color = mix(color, color * edge_color.rgb, pow(facing, edge_power) * edge_darken);
	}

	ALBEDO = color;
	ALPHA = tex.a * base_color.a;
	ALPHA_SCISSOR_THRESHOLD = alpha_scissor;
}
