extends Node3D
const Surface = preload("res://scripts/three_d/terrain_surface.gd")
const Kit = preload("res://scripts/three_d/mesh_kit.gd")
var surface: Surface
var mesh_instance: MeshInstance3D
var backdrop: MeshInstance3D
var builds: int = 0
var build_ms: float = 0
func configure(value: Surface) -> void:
    var start := Time.get_ticks_usec();surface = value
    if mesh_instance != null:
        remove_child(mesh_instance)
        mesh_instance.queue_free()
    var vertices := PackedVector3Array();var normals := PackedVector3Array();var colors := PackedColorArray();var indices := PackedInt32Array()
    if backdrop != null:
        remove_child(backdrop)
        backdrop.queue_free()
    var meadow := FastNoiseLite.new()
    meadow.seed = 1796
    meadow.frequency = .011
    meadow.fractal_octaves = 3
    for z in range(surface.nz + 1):
        for x in range(surface.nx + 1):
            var p := Vector2(x,z)*surface.step;var h := surface.vertex_height(x,z);var n := surface.normal_at(p)
            vertices.append(Vector3(p.x,h,p.y));normals.append(n)
            var color := Color("#66864f").lerp(Color("#b5a77b"), clampf(h/55.0,0,0.8))
            var patch := meadow.get_noise_2d(p.x, p.y)
            color = color.lerp(Color("#a99d63") if patch > 0 else Color("#456339"), absf(patch) * .22)
            color = color.lerp(Color("#797465"),clampf((1-n.y)*2,0,.6))
            color = color.lerp(Color("#466b40"),surface.forest_densities[z*(surface.nx+1)+x]*.45)
            colors.append(color.srgb_to_linear())
    for z in range(surface.nz):
        for x in range(surface.nx):
            var a := z*(surface.nx+1)+x;var b := a+1;var c := a+surface.nx+1;var d := c+1
            indices.append_array(PackedInt32Array([a,b,c,b,d,c]))
    var arrays := [];arrays.resize(Mesh.ARRAY_MAX)
    arrays[Mesh.ARRAY_VERTEX]=vertices;arrays[Mesh.ARRAY_NORMAL]=normals;arrays[Mesh.ARRAY_COLOR]=colors;arrays[Mesh.ARRAY_INDEX]=indices
    var mesh := ArrayMesh.new();mesh.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES,arrays)
    mesh_instance = MeshInstance3D.new();mesh_instance.mesh = mesh;mesh_instance.material_override = Kit.material()
    # Godot uses clockwise front faces; explicit normals point up.
    mesh_instance.material_override.cull_mode = BaseMaterial3D.CULL_BACK
    add_child(mesh_instance)
    build_backdrop(vertices, normals, colors)
    builds += 1
    build_ms = (Time.get_ticks_usec()-start)/1000.0

func build_backdrop(ground: PackedVector3Array, ground_normals: PackedVector3Array, ground_colors: PackedColorArray) -> void:
    # Concentric rings share the playable mesh's exact boundary samples.
    var edge := PackedInt32Array()
    var stride := surface.nx + 1
    for x in surface.nx:
        edge.append(x)
    for z in surface.nz:
        edge.append(z * stride + surface.nx)
    for x in range(surface.nx, 0, -1):
        edge.append(surface.nz * stride + x)
    for z in range(surface.nz, 0, -1):
        edge.append(z * stride)

    var vertices := PackedVector3Array()
    var normals := PackedVector3Array()
    var colors := PackedColorArray()
    var indices := PackedInt32Array()
    var center := surface.size * .5
    var count := edge.size()
    var extent := maxf(6800, surface.size.length() * 8)
    var hills := FastNoiseLite.new()
    hills.seed = 1797
    hills.frequency = .0014
    hills.fractal_octaves = 2
    var palette := Color("#667f53").srgb_to_linear()
    var distance_color := Color("#a7b7a0").srgb_to_linear()
    for ring in range(19):
        var distance := extent * pow(float(ring) / 18, 2.7)
        var blend := smoothstep(0.0, 380.0, distance)
        for index in edge:
            var origin := ground[index]
            var radial := Vector2(origin.x, origin.z) - center
            # Scaling every edge point by the same factor keeps the rings rectangular.
            var p := Vector2(origin.x, origin.z) + radial * (distance / maxf(center.x, center.y))
            var relief := hills.get_noise_2d(p.x, p.y) * 115.0
            var height := lerpf(origin.y, relief, blend)
            var tint := palette.lerp(distance_color, smoothstep(440.0, extent * .65, distance) * .82)
            vertices.append(Vector3(p.x, height, p.y))
            normals.append(ground_normals[index].lerp(Vector3.UP, blend).normalized())
            colors.append(ground_colors[index].lerp(tint, blend))
    for ring in range(18):
        for i in count:
            var inner := ring * count
            var a := inner + i
            var b := inner + (i + 1) % count
            indices.append_array(PackedInt32Array([a, a + count, b, b, a + count, b + count]))
    var arrays := []
    arrays.resize(Mesh.ARRAY_MAX)
    arrays[Mesh.ARRAY_VERTEX] = vertices
    arrays[Mesh.ARRAY_NORMAL] = normals
    arrays[Mesh.ARRAY_COLOR] = colors
    arrays[Mesh.ARRAY_INDEX] = indices
    var mesh := ArrayMesh.new()
    mesh.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES, arrays)
    backdrop = MeshInstance3D.new()
    backdrop.mesh = mesh
    backdrop.material_override = mesh_instance.material_override
    backdrop.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
    add_child(backdrop)
