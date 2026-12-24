// The ground of an exported village with grass and pebbles up close. For Godot 4.
// Put it in a ShaderMaterial on the "Ground" node. See docs/ground.md.
shader_type spatial;

uniform sampler2D picture : source_color, filter_linear_mipmap_anisotropic, repeat_disable; // the Ground texture from the GLB
uniform sampler2D earth_map : filter_linear_mipmap, repeat_disable;                          // <name>_ground_earth.png
uniform sampler2D grass_detail : filter_linear_mipmap_anisotropic, repeat_enable;            // ground_grass_detail.png
uniform sampler2D earth_detail : filter_linear_mipmap_anisotropic, repeat_enable;            // ground_earth_detail.png
uniform float tile_size = 3.0; // metres

varying vec3 at;
varying vec3 up;

void vertex() {
	at = VERTEX;
	up = NORMAL;
}

void fragment() {
	vec2 near = at.xz / tile_size;
	vec2 wide = mat2(vec2(0.8, 0.6), vec2(-0.6, 0.8)) * near * 0.31; // a second, larger copy hides the repeat
	vec3 grass = texture(grass_detail, near).rgb;
	vec3 earth = texture(earth_detail, near).rgb;
	// Whatever stands higher wins, so grass and earth interlock instead of fading.
	float bare = smoothstep(0.25, 0.75, texture(earth_map, UV).r + (earth.r - grass.r) * 0.9);
	vec3 tile = mix(grass, earth, bare);
	float broad = mix(texture(grass_detail, wide).r, texture(earth_detail, wide).r, bare);
	vec2 slope = tile.gb * 2.0 - 1.0;
	ALBEDO = texture(picture, UV).rgb * mix(1.0, tile.r * 2.0, 0.9) * mix(1.0, broad * 2.0, 0.5);
	NORMAL = normalize((VIEW_MATRIX * MODEL_MATRIX * vec4(normalize(up + vec3(slope.x, 0.0, -slope.y)), 0.0)).xyz);
	ROUGHNESS = 0.95;
}
