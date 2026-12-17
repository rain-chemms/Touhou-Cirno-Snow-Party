shader_type canvas_item;

// 把实时头像的矩形视口裁成圆角矩形；feather 提供轻微抗锯齿
uniform float corner_radius : hint_range(0.0, 128.0) = 16.0;
uniform float feather : hint_range(0.0, 8.0) = 1.0;

void fragment() {
    vec2 size = 1.0 / TEXTURE_PIXEL_SIZE;
    vec2 p = UV * size;
    vec2 half_size = size * 0.5;
    float r = min(corner_radius, min(half_size.x, half_size.y));
    vec2 q = abs(p - half_size) - (half_size - vec2(r));
    float d = length(max(q, vec2(0.0))) + min(max(q.x, q.y), 0.0) - r;
    float mask = 1.0 - smoothstep(-feather, feather, d);
    vec4 portrait = texture(TEXTURE, UV);
    COLOR = vec4(portrait.rgb, portrait.a * mask);
}
