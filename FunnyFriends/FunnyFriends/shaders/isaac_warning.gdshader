shader_type canvas_item;

uniform sampler2D sheet : filter_linear, repeat_disable;
uniform float speed = 30.0;

void fragment() {
    // 18-frame loop at 30 FPS matching Warning.anm2
    float f = floor(mod(TIME * speed, 18.0));
    int fi = int(f);

    // Layer 1 (Telegraph): frame 0 (x = 0..0.2) flashes red <-> amber-orange every 3 frames
    vec2 bg_uv = vec2(UV.x * 0.2, UV.y);
    vec4 bg_tex = texture(sheet, bg_uv);
    bool alt = (fi / 3) % 2 == 1;
    vec4 bg_tint = alt ? vec4(1.0, 0.588, 0.0, 0.784) : vec4(1.0, 0.0, 0.0, 1.0);
    vec4 layer1 = vec4(bg_tex.rgb * bg_tint.rgb, bg_tex.a * bg_tint.a);

    // Layer 0 (DangerZone): frames 1..4 at 90% scale, X-flipped per Warning.anm2 to spin smoothly
    int crop_idx = 4;
    bool flip_x = false;
    float white_mix = 0.0;

    if (fi == 0) { crop_idx = 4; flip_x = false; white_mix = 0.0; }
    else if (fi == 1) { crop_idx = 3; flip_x = true;  white_mix = 0.0; }
    else if (fi == 2) { crop_idx = 2; flip_x = true;  white_mix = 0.25; }
    else if (fi == 3) { crop_idx = 1; flip_x = true;  white_mix = 0.50; }
    else if (fi == 4) { crop_idx = 2; flip_x = false; white_mix = 0.75; }
    else if (fi == 5) { crop_idx = 3; flip_x = false; white_mix = 1.00; }
    else if (fi == 6) { crop_idx = 4; flip_x = false; white_mix = 0.75; }
    else if (fi == 7) { crop_idx = 3; flip_x = true;  white_mix = 0.50; }
    else if (fi == 8) { crop_idx = 2; flip_x = true;  white_mix = 0.25; }
    else if (fi == 9) { crop_idx = 1; flip_x = false; white_mix = 0.0; }
    else if (fi == 10) { crop_idx = 2; flip_x = false; white_mix = 0.25; }
    else if (fi == 11) { crop_idx = 3; flip_x = false; white_mix = 0.50; }
    else if (fi == 12) { crop_idx = 4; flip_x = false; white_mix = 0.75; }
    else if (fi == 13) { crop_idx = 3; flip_x = true;  white_mix = 1.00; }
    else if (fi == 14) { crop_idx = 2; flip_x = true;  white_mix = 0.75; }
    else if (fi == 15) { crop_idx = 1; flip_x = true;  white_mix = 0.50; }
    else if (fi == 16) { crop_idx = 2; flip_x = false; white_mix = 0.25; }
    else { crop_idx = 3; flip_x = false; white_mix = 0.0; }

    // 90% scale centered around (0.5, 0.5)
    vec2 centered = (UV - vec2(0.5)) / 0.9 + vec2(0.5);
    if (flip_x) centered.x = 1.0 - centered.x;

    vec4 layer0 = vec4(0.0);
    if (centered.x >= 0.0 && centered.x <= 1.0 && centered.y >= 0.0 && centered.y <= 1.0) {
        vec2 ring_uv = vec2((float(crop_idx) + centered.x) * 0.2, centered.y);
        vec4 ring_tex = texture(sheet, ring_uv);
        vec3 ring_col = mix(vec3(1.0, 0.0, 0.0), vec3(1.0, 1.0, 1.0), white_mix);
        layer0 = vec4(ring_tex.rgb * ring_col, ring_tex.a * 0.75);
    }

    // Alpha-composite spinning dashed ring over flashing danger oval
    vec3 out_rgb = layer1.rgb * (1.0 - layer0.a) + layer0.rgb * layer0.a;
    float out_a = clamp(layer1.a + layer0.a * (1.0 - layer1.a), 0.0, 1.0);
    COLOR = vec4(out_rgb, out_a);
}
