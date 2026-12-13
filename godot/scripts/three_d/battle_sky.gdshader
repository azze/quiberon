shader_type sky;

uniform vec4 zenith : source_color = vec4(0.40, 0.63, 0.82, 1.0);
uniform vec4 horizon : source_color = vec4(0.78, 0.85, 0.87, 1.0);
uniform vec4 cloud_color : source_color = vec4(0.96, 0.96, 0.93, 1.0);
uniform float cloud_cover = 0.36;
uniform float sun_strength = 0.33;

float hash(vec2 p) {
    return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

float noise(vec2 p) {
    vec2 corner = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash(corner), hash(corner + vec2(1.0, 0.0)), f.x),
               mix(hash(corner + vec2(0.0, 1.0)), hash(corner + vec2(1.0)), f.x), f.y);
}

void sky() {
    float lift = max(EYEDIR.y, 0.0);
    vec3 color = mix(horizon.rgb, zenith.rgb, pow(lift, 0.55));
    vec2 cloud_point = EYEDIR.xz * 6.0 / (0.20 + lift);
    float texture_value = noise(cloud_point) * 0.65
                        + noise(cloud_point * 2.03) * 0.24
                        + noise(cloud_point * 4.12) * 0.11;
    float cloud = smoothstep(1.0 - cloud_cover, 1.20 - cloud_cover, texture_value);
    cloud *= smoothstep(0.018, 0.24, lift);
    color = mix(color, cloud_color.rgb, cloud);
    float towards_sun = max(0.0, dot(EYEDIR, normalize(vec3(-0.34, 0.68, 0.5))));
    color += vec3(1.0, 0.83, 0.60) * (pow(towards_sun, 12.0) * 0.22
           + smoothstep(0.9993, 0.9998, towards_sun)) * sun_strength * (1.0 - cloud);
    COLOR = color;
}
