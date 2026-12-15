// 琪露诺卡通着色 · 半透明版本（冰翼、眼睛高光贴片）
// 与不透明版本共享 matcap / rim / emission 参数，保持冰晶的透亮感。
shader_type spatial;
render_mode unshaded, blend_mix, cull_disabled, depth_draw_never, shadows_disabled;

uniform sampler2D albedo_texture : source_color, filter_linear_mipmap, repeat_enable;
uniform vec4 base_color : source_color = vec4(1.0, 1.0, 1.0, 1.0);
uniform vec4 shade_color : source_color = vec4(0.85, 0.88, 1.0, 1.0);
uniform vec4 shade_color_deep : source_color = vec4(0.65, 0.70, 0.88, 1.0);
uniform float gi_equalization : hint_range(0.0, 1.0) = 0.35;

uniform vec3 light_direction = vec3(0.36, 0.72, 0.60);
uniform float shade_threshold : hint_range(-1.0, 1.0) = 0.0;
uniform float shade_softness : hint_range(0.0, 0.5) = 0.06;
uniform float shade_strength : hint_range(0.0, 1.0) = 1.0;
uniform float deep_threshold : hint_range(-1.0, 0.5) = -0.55;
uniform float deep_softness : hint_range(0.0, 0.5) = 0.25;

uniform vec4 rim_color : source_color = vec4(0.80, 0.93, 1.0, 1.0);
uniform float rim_strength : hint_range(0.0, 1.0) = 0.0;
uniform float rim_power : hint_range(0.5, 8.0) = 3.0;

uniform vec4 matcap_color : source_color = vec4(1.0, 1.0, 1.0, 1.0);
uniform float matcap_strength : hint_range(0.0, 1.0) = 0.0;

uniform vec4 emission_color : source_color = vec4(0.4, 0.7, 1.0, 1.0);
uniform float emission_strength : hint_range(0.0, 2.0) = 0.0;

void fragment() {
	vec4 tex = texture(albedo_texture, UV);
	vec3 albedo = tex.rgb;

	vec3 n = normalize(NORMAL);
	vec3 world_normal = normalize((INV_VIEW_MATRIX * vec4(n, 0.0)).xyz);
	vec3 view_dir = normalize(-VERTEX);

	float ndl = dot(world_normal, normalize(light_direction));
	float lit = smoothstep(shade_threshold - shade_softness, shade_threshold + shade_softness, ndl);
	float deep = smoothstep(deep_threshold - deep_softness, deep_threshold + deep_softness, ndl);

	vec3 lit_color = albedo * base_color.rgb;
	vec3 shade = albedo * shade_color.rgb * shade_strength;
	vec3 deep_color = albedo * shade_color_deep.rgb * shade_strength;
	shade = mix(shade, albedo, gi_equalization * 0.5);
	deep_color = mix(deep_color, albedo, gi_equalization * 0.35);

	vec3 color = mix(deep_color, shade, deep);
	color = mix(color, lit_color, lit);

	vec3 view_normal = normalize(n);
	float sheen = pow(max(dot(view_normal, normalize(vec3(-0.35, 0.55, 0.75))), 0.0), 5.0);
	color += matcap_color.rgb * matcap_strength * sheen * 0.35;

	if (rim_strength > 0.0) {
		float fresnel = pow(1.0 - clamp(dot(view_dir, world_normal), 0.0, 1.0), rim_power);
		color += rim_color.rgb * rim_strength * fresnel;
	}

	if (emission_strength > 0.0) {
		color += emission_color.rgb * emission_strength * (0.35 + 0.65 * max(albedo.b, 0.0));
	}

	ALBEDO = color;
	ALPHA = tex.a * base_color.a;
}
