namespace BadVillages.Rendering;

internal static class Shaders
{
    public const string ObjectVertex = """
        layout(location=0) in vec3 aPosition; layout(location=1) in vec3 aNormal; layout(location=2) in vec2 aUv; layout(location=3) in vec4 aColor;
        layout(location=4) in mat4 aModel;
        uniform mat4 uViewProjection;
        out vec3 vWorld; out vec3 vNormal; out vec2 vUv; out vec3 vColor;
        void main() {
            vec4 world = aModel * vec4(aPosition, 1.0);
            vWorld = world.xyz; vNormal = mat3(aModel) * aNormal; vUv = aUv; vColor = aColor.rgb;
            gl_Position = uViewProjection * world;
        }
        """;

    public const string ObjectFragment = """
        in vec3 vWorld; in vec3 vNormal; in vec2 vUv; in vec3 vColor;
        uniform sampler2D uTexture; uniform highp sampler2DShadow uShadow;
        uniform mat4 uLight; uniform vec3 uSun; uniform vec3 uEye; uniform vec3 uTint; uniform float uFog; uniform int uFlat; uniform float uTexel; uniform float uTime;
        uniform sampler2D uNormal; uniform sampler2D uGrass; uniform sampler2D uEarth; uniform sampler2D uPaving; uniform int uPaved; uniform int uRelief; uniform float uTile;
        out vec4 oColor;
        float shadow(vec3 n) {
            vec4 p = uLight * vec4(vWorld + n * uTexel * 2.2, 1.0);
            vec3 s = p.xyz / p.w * 0.5 + 0.5;
            if (s.x < 0.0 || s.y < 0.0 || s.x > 1.0 || s.y > 1.0 || s.z > 1.0) return 1.0;
            vec2 step = 1.0 / vec2(textureSize(uShadow, 0));
            float sum = 0.0;
            for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++) sum += texture(uShadow, vec3(s.xy + vec2(x, y) * step * 1.2, s.z - 0.0004));
            return sum / 9.0;
        }
        vec3 finish(vec3 color) {
            float fog = uFog <= 0.0 ? 0.0 : 1.0 - exp(-pow(distance(vWorld, uEye) / uFog, 2.0));
            color = mix(color, vec3(0.42, 0.50, 0.56), fog * 0.55);
            color = color * (1.0 + color * 0.12) / (1.0 + color * 0.42);
            return pow(color * 1.2, vec3(1.0 / 2.2));
        }
        void water() {
            // In metres; in streams across and along, and the ripples run with the water.
            vec2 p = vUv * 4.0;
            if (vUv.x > 50.0) p = vec2(p.x - 400.0, p.y * 0.6 - uTime * 0.9);
            vec2 slope = vec2(cos(p.x * 2.1 + p.y * 0.8 + uTime * 0.9) + 0.6 * cos(p.x * 4.7 - p.y * 2.9 - uTime * 1.3), cos(p.y * 2.4 - p.x * 1.1 + uTime * 0.7) + 0.6 * cos(p.y * 5.1 + p.x * 3.3 + uTime * 1.6));
            vec3 toEye = normalize(uEye - vWorld);
            // Ripples melt together far away instead of glittering.
            vec3 n = normalize(vec3(slope.x, 1.0 / (0.022 * exp(-distance(vWorld, uEye) / 90.0) + 0.002), slope.y));
            float mirror = 0.03 + 0.97 * pow(1.0 - max(dot(n, toEye), 0.0), 5.0), lit = shadow(vec3(0.0, 1.0, 0.0));
            vec3 up = reflect(-toEye, n);
            vec3 sky = mix(vec3(0.62, 0.68, 0.70), vec3(0.30, 0.42, 0.55), clamp(up.y, 0.0, 1.0));
            vec3 color = mix(vec3(0.030, 0.075, 0.080) * (0.5 + 0.9 * lit), sky, clamp(mirror * 1.3 + 0.07, 0.0, 1.0));
            color += vec3(1.0, 0.9, 0.7) * pow(max(dot(up, uSun), 0.0), 260.0) * 2.0 * lit;
            oColor = vec4(finish(color), mix(0.80, 0.97, mirror));
        }
        // The normal map's directions come from how the picture lies on the triangle, so meshes need no tangents.
        vec3 carve(vec3 n) {
            vec3 across = dFdx(vWorld), up = dFdy(vWorld);
            vec2 uvAcross = dFdx(vUv), uvUp = dFdy(vUv);
            vec3 a = cross(up, n), b = cross(n, across);
            vec3 t = a * uvAcross.x + b * uvUp.x, d = a * uvAcross.y + b * uvUp.y;
            float size = max(dot(t, t), dot(d, d));
            if (size <= 0.0) return n;
            vec3 m = texture(uNormal, vUv).xyz * 2.0 - 1.0;
            return normalize((t * m.x - d * m.y) * inversesqrt(size) + n * max(m.z, 0.1));
        }
        // Blades and pebbles over the ground picture. docs/godot/ground.gdshader does the same.
        vec3 detail(vec3 albedo, float earth, inout vec3 n) {
            vec2 near = vWorld.xz / uTile, wide = mat2(0.8, 0.6, -0.6, 0.8) * near * 0.31;
            vec3 g = texture(uGrass, near).rgb, e = texture(uEarth, near).rgb;
            float paving = uPaved == 1 ? max(earth * 2.0 - 1.0, 0.0) : 0.0;
            if (uPaved == 1) earth = min(earth * 2.0, 1.0);
            float w = smoothstep(0.25, 0.75, earth + (e.r - g.r) * 0.9);
            vec3 tile = mix(g, e, w);
            float broad = mix(texture(uGrass, wide).r, texture(uEarth, wide).r, w);
            if (paving > 0.0) {
                vec3 p = texture(uPaving, near).rgb;
                float s = smoothstep(0.3, 0.7, paving + (p.r - tile.r) * 0.6);
                tile = mix(tile, p, s);
                broad = mix(broad, 0.5, s); // laid stones have no second size
            }
            vec2 slope = (tile.gb * 2.0 - 1.0);
            n = normalize(n + vec3(slope.x, 0.0, -slope.y));
            return albedo * mix(1.0, tile.r * 2.0, 0.9) * mix(1.0, broad * 2.0, 0.5);
        }
        void main() {
            if (uFlat == 1) { oColor = vec4(uTint, 1.0); return; }
            if (uFlat == 2) { water(); return; }
            vec3 n = normalize(vNormal);
            vec4 picture = texture(uTexture, vUv);
            vec3 albedo = picture.rgb * vColor * uTint, face = n;
            if (uRelief == 1) n = carve(n);
            else if (uRelief == 2) albedo = detail(albedo, picture.a, n);
            float sun = max(dot(n, uSun), 0.0);
            if (sun > 0.0) sun *= shadow(face);
            vec3 sky = mix(vec3(0.30, 0.27, 0.22), vec3(0.50, 0.60, 0.74), n.y * 0.5 + 0.5);
            vec3 color = albedo * (sky * 0.95 + vec3(1.0, 0.90, 0.74) * sun * 2.05);
            oColor = vec4(finish(color), 1.0);
        }
        """;

    public const string DepthFragment = "void main() {}";

    public const string FullscreenVertex = """
        out vec2 vUv;
        void main() { vUv = vec2(gl_VertexID == 1 ? 2.0 : 0.0, gl_VertexID == 2 ? 2.0 : 0.0); gl_Position = vec4(vUv * 2.0 - 1.0, 0.0, 1.0); }
        """;

    public const string SkyFragment = """
        in vec2 vUv; out vec4 oColor;
        void main() {
            float d = distance(vUv, vec2(0.5, 0.62));
            vec3 c = mix(vec3(0.60, 0.67, 0.70), vec3(0.30, 0.38, 0.43), smoothstep(0.1, 0.95, d));
            float grain = fract(sin(dot(gl_FragCoord.xy, vec2(12.9898, 78.233))) * 43758.5453) / 255.0;
            oColor = vec4(c + grain, 1.0);
        }
        """;
}
