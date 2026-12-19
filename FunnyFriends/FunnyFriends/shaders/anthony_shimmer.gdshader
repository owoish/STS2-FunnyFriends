shader_type canvas_item;
render_mode unshaded;

uniform vec4 tint : source_color = vec4(0.65, 0.28, 1.0, 1.0);
uniform bool mask_to_icon = false;
uniform float phase = 0.0;
varying vec4 modulation;

float hash(vec2 point) {
    return fract(sin(dot(point, vec2(127.1, 311.7))) * 43758.5453);
}

void vertex() {
    modulation = COLOR;
}

void fragment() {
    float time = TIME + phase;
    vec2 uv = UV;
    float ripple = 0.5 + 0.5 * sin(time * 1.6 + uv.y * 8.0 - uv.x * 5.0);
    float sweep = pow(0.5 + 0.5 * sin(time * 2.1 - uv.x * 8.0 - uv.y * 4.0), 8.0);
    vec2 grid = uv * 10.0;
    vec2 cell = floor(grid);
    vec2 center = 0.23 + 0.54 * vec2(hash(cell + phase), hash(cell.yx - phase));
    vec2 distance_to_star = abs(fract(grid) - center);
    float twinkle = pow(max(0.0, sin(time * 2.5 + hash(cell) * 6.283)), 5.0);
    float star = exp(-55.0 * min(distance_to_star.x, distance_to_star.y)
                         -14.0 * max(distance_to_star.x, distance_to_star.y)) * twinkle;
    vec4 source = texture(TEXTURE, UV);
    float edges = smoothstep(0.0, 0.09, min(min(uv.x, 1.0 - uv.x), min(uv.y, 1.0 - uv.y)));
    float mask = mask_to_icon ? source.a : edges;
    float strength = mask_to_icon ? 0.32 : 0.17;
    vec3 glow = mix(tint.rgb, vec3(1.0), min(0.8, sweep * 0.25 + star));
    COLOR = vec4(glow * modulation.rgb,
        mask * modulation.a * min(0.9, strength * (0.6 + 0.4 * ripple) + 0.24 * sweep + 0.8 * star));
}
