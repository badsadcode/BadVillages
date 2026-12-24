# The ground up close

The ground of a village is one picture, about 10 cm per pixel on 200 m of land. That is fine from a roof and blurry at your feet. The app and the command line's pictures lay two small repeating tiles over it. GLB has no standard way to say that, so with the rich look an export brings the pieces and your engine puts them together:

| File | What it is |
|---|---|
| `Ground` texture inside the GLB | Colours of the whole land |
| `<name>_ground_earth.png` | Same square as the picture: black is grass, white is bare earth |
| `ground_grass_detail.png`, `ground_earth_detail.png` | Tiles of 3 x 3 m. Red is light (half means unchanged), green and blue are the slope |

Load all but the first as plain numbers, not as sRGB colours.

For each pixel: pick the grass or the earth tile by the map, multiply the picture by twice the tile's red, and tilt the normal by its green and blue. Without any of this the GLB still looks right, only soft up close.

## In Godot 4

[godot/ground.gdshader](godot/ground.gdshader) does exactly that. Copy it into your project and run this on the imported village once:

```gdscript
func dress_ground(village: Node, folder: String, name: String) -> void:
	var ground: MeshInstance3D = village.find_child("Ground")
	var look := ShaderMaterial.new()
	look.shader = load(folder + "/ground.gdshader")
	look.set_shader_parameter("picture", ground.mesh.surface_get_material(0).albedo_texture)
	look.set_shader_parameter("earth_map", load(folder + "/" + name + "_ground_earth.png"))
	look.set_shader_parameter("grass_detail", load(folder + "/ground_grass_detail.png"))
	look.set_shader_parameter("earth_detail", load(folder + "/ground_earth_detail.png"))
	ground.material_override = look
```

Turn on **Mipmaps > Generate** in the import settings of the three PNG files, or the ground shimmers in the distance.
