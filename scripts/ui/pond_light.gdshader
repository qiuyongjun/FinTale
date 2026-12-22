shader_type canvas_item;
render_mode unshaded;

uniform float morning;
uniform float sunset;
uniform float night;
uniform float rain;
uniform vec2 lantern;

// 把水面反光打散成横向像素短线，保留原图的像素颗粒。
float glints(vec2 p, float axis) {
    float row = floor(p.y / 2.0);
    float phase = row * 47.7;
    float wave = sin(phase + TIME * 1.6) * 9.0 + sin(phase * 2.1) * 13.0;
    float width = 3.0 + 0.038 * p.y;
    float band = 1.0 - smoothstep(width, width + 5.0, abs(p.x - axis - wave));
    return band * smoothstep(0.1, 0.96, sin(phase * 1.7 + TIME * 1.3)) * mod(p.y, 2.0);
}

// 只给河岸底图调色，浮标、鱼讯和界面不经过此材质。
void fragment() {
    vec2 p = floor(UV / TEXTURE_PIXEL_SIZE);
    vec3 base = COLOR.rgb;
    float light = dot(base, vec3(0.30, 0.56, 0.14));
    float warmth = (morning + sunset) * (1.0 - rain * 0.85);
    float side = mix(1.0 - UV.x, UV.x, morning);
    float sun = max(0.0, 1.0 - 0.55 * side - 0.58 * UV.y);
    vec3 dawn = base * vec3(0.99, 0.99, 0.87) + vec3(0.08, 0.045, 0.015);
    dawn += vec3(0.20, 0.16, 0.085) * sun;
    vec3 warm = base * vec3(1.03, 0.57, 0.65) + vec3(0.17, 0.015, 0.105);
    warm += vec3(0.24, 0.13, 0.045) * sun * (light + 0.3);
    vec3 col = mix(base, mix(warm, dawn, step(0.001, morning)), warmth);
    vec3 cloud = mix(col, vec3(light), 0.28) * vec3(0.64, 0.74, 0.84) + vec3(0.02, 0.04, 0.07);
    col = mix(col, cloud, rain);
    vec3 moon = base * vec3(0.32, 0.38, 0.60) + vec3(0.025, 0.025, 0.105);
    moon += light * vec3(0.04, 0.075, 0.085);
    col = mix(col, moon * (1.0 - rain * 0.17), night);

    if (base.b > base.r + 0.24 && base.b > base.g + 0.08 && base.b > 0.55) {
        float axis = mix(65.0 + morning * 66.0, 101.0, night);
        float glow = 1.0 - smoothstep(0.0, 58.0, abs(p.x - axis));
        vec3 reflection = vec3(1.0, 0.48 + 0.33 * morning, 0.19 + 0.25 * morning) * warmth * (1.0 - night)
            + vec3(0.45, 0.77, 1.0) * night;
        col += reflection * (0.13 * glow + 0.55 * glints(p, axis)) * (1.0 - rain);
    }

    float lamp = 1.0 - smoothstep(0.0, 59.0, length((p - lantern) * vec2(0.90, 1.13)));
    float flicker = 0.98 + 0.02 * sin(TIME * 4.3);
    col += (base * vec3(0.73, 0.45, 0.13) + vec3(0.30, 0.12, 0.015)) * lamp * night * flicker;
    COLOR.rgb = col;
}
