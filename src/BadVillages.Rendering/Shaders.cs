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
        uniform mat4 uLight; uniform vec3 uSun; uniform vec3 uEye; uniform vec3 uTint; uniform float uFog; uniform int uFlat; uniform float uTexel;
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
        void main() {
            if (uFlat == 1) { oColor = vec4(uTint, 1.0); return; }
            vec3 n = normalize(vNormal);
            vec3 albedo = texture(uTexture, vUv).rgb * vColor * uTint;
            float sun = max(dot(n, uSun), 0.0);
            if (sun > 0.0) sun *= shadow(n);
            vec3 sky = mix(vec3(0.30, 0.27, 0.22), vec3(0.50, 0.60, 0.74), n.y * 0.5 + 0.5);
            vec3 color = albedo * (sky * 0.95 + vec3(1.0, 0.90, 0.74) * sun * 2.05);
            float fog = uFog <= 0.0 ? 0.0 : 1.0 - exp(-pow(distance(vWorld, uEye) / uFog, 2.0));
            color = mix(color, vec3(0.42, 0.50, 0.56), fog * 0.55);
            color = color * (1.0 + color * 0.12) / (1.0 + color * 0.42);
            oColor = vec4(pow(color * 1.2, vec3(1.0 / 2.2)), 1.0);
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
