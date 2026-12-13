extends RefCounted

const EXTENSION := "res://addons/terrain_3d/terrain.gdextension"
const TEXTURES := "res://resources/terrain_trial/"
const SPACING := 2.0

static func create(surface: TerrainSurface3D, parent: Node3D, camera: Camera3D) -> Node3D:
    if not ClassDB.class_exists("Terrain3D") and FileAccess.file_exists(EXTENSION):
        GDExtensionManager.load_extension(EXTENSION)
    if not ClassDB.class_exists("Terrain3D"):
        push_warning("Terrain3D trial unavailable. Using Quiberon's terrain renderer.")
        return null

    var textures: Array[Resource] = []
    for base in ["grass", "dirt"]:
        var texture: Resource = ClassDB.instantiate("Terrain3DTextureAsset")
        var albedo := Image.load_from_file(TEXTURES + base + "_alb_ht.png")
        var normal := Image.load_from_file(TEXTURES + base + "_nrm_rgh.png")
        if albedo == null or normal == null:
            push_warning("Terrain3D trial textures are missing. Using Quiberon's terrain renderer.")
            return null
        # Both maps use the same size, format, and mip layout in the texture array.
        for image in [albedo, normal]:
            image.resize(512, 512, Image.INTERPOLATE_LANCZOS)
            image.convert(Image.FORMAT_RGBA8)
            image.generate_mipmaps()
        texture.set("uv_scale", .12)
        texture.set("detiling_rotation", .35)
        texture.set("albedo_texture", ImageTexture.create_from_image(albedo))
        texture.set("normal_texture", ImageTexture.create_from_image(normal))
        textures.append(texture)
    var terrain: Node3D = ClassDB.instantiate("Terrain3D")
    terrain.set("vertex_spacing", SPACING)
    terrain.set("collision_mode", 0)
    terrain.set("free_editor_textures", false)
    parent.add_child(terrain)
    terrain.call("set_camera", camera)
    var assets: Resource = terrain.get("assets")
    for i in textures.size():assets.call("set_texture_asset", i, textures[i])
    var material: Resource = terrain.get("material")
    material.set("world_background", 0)
    material.set("auto_shader_enabled", false)
    material.set("macro_variation_enabled", true)
    material.set("dual_scaling_enabled", true)
    material.call("set_shader_param", "blend_sharpness", .2)
    var width := ceili(surface.size.x / SPACING) + 1
    var height := ceili(surface.size.y / SPACING) + 1
    var region: int = terrain.get("region_size")
    var padded_width := ceili(float(width) / region) * region
    var padded_height := ceili(float(height) / region) * region
    var image := Image.create_empty(padded_width, padded_height, false, Image.FORMAT_RF)
    var colors := Image.create_empty(padded_width, padded_height, false, Image.FORMAT_RGBA8)
    var mask := PackedByteArray()
    mask.resize(padded_width * padded_height * 4)
    var weights := road_weights(surface.model.environment.get("roads", []), width, height)
    var under_bridge := bridge_samples(surface.model.environment.get("crossings", []), width, height)
    for index in under_bridge:weights[index] = 0
    for y in padded_height:
        for x in padded_width:
            var offset := (y * padded_width + x) * 4
            if x < width and y < height:
                # Terrain3D control encoding: grass base 0, dirt overlay 1, blend at bits 14–21.
                mask.encode_u32(offset, (1 << 22) | (int(weights[y * width + x]) << 14))
            else:
                mask.encode_u32(offset, 1 << 2) # Hide region padding.
    var variation := FastNoiseLite.new()
    variation.seed = 1796
    variation.frequency = .022
    for y in height:
        for x in width:
            var point := Vector2(x, y) * SPACING
            var index := y * width + x
            var elevation: float = surface.model.elevation(point)
            if under_bridge.has(index):
                elevation = minf(elevation, under_bridge[index])
            image.set_pixel(x, y, Color(elevation, 0, 0))
            var shade := .5 + .5 * variation.get_noise_2d(point.x, point.y)
            var tint := Color("#a3a786").lerp(Color("#d3d5bb"), shade).lerp(Color("#ab947c"), weights[y * width + x] / 255.0)
            colors.set_pixel(x, y, Color(tint, .5))
    var control := Image.create_from_data(padded_width, padded_height, false, Image.FORMAT_RF, mask)
    var maps: Array[Image] = [image, control, colors]
    terrain.get("data").call("import_images", maps, Vector3.ZERO, 0.0, 1.0)
    assets.call("update_texture_list")
    material.set("show_checkered", false)
    var centre_cell := Vector2i((surface.size * (.5 / SPACING)).round())
    var centre := Vector2(centre_cell) * SPACING
    var expected := image.get_pixel(centre_cell.x, centre_cell.y).r
    var sampled: float = terrain.get("data").call("get_height", Vector3(centre.x, 0, centre.y))
    if not is_finite(sampled) or absf(sampled - expected) > 1:
        push_warning("Terrain3D height import failed its centre check. Using Quiberon's terrain renderer.")
        terrain.queue_free()
        return null
    print("Terrain3D trial active (%.0f m samples)" % SPACING)
    return terrain


static func road_weights(roads: Array, width: int, height: int) -> PackedByteArray:
    var weights := PackedByteArray()
    weights.resize(width * height)
    for road in roads:
        var radius: float = road.width * .5
        var shoulder := radius + 3.0
        for i in range(1, road.points.size()):
            var a: Vector2 = road.points[i - 1]
            var b: Vector2 = road.points[i]
            var low := Vector2i(((a.min(b) - Vector2.ONE * shoulder) / SPACING).floor()).max(Vector2i.ZERO)
            var high := Vector2i(((a.max(b) + Vector2.ONE * shoulder) / SPACING).ceil()).min(Vector2i(width - 1, height - 1))
            for y in range(low.y, high.y + 1):
                for x in range(low.x, high.x + 1):
                    var point := Vector2(x, y) * SPACING
                    var distance := point.distance_to(Geometry2D.get_closest_point_to_segment(point, a, b))
                    var weight := roundi(255 * (1.0 - smoothstep(radius * .65, shoulder, distance)))
                    var index := y * width + x
                    weights[index] = maxi(weights[index], weight)
    return weights


static func bridge_samples(crossings: Array, width: int, height: int) -> Dictionary:
    var samples := {}
    for crossing in crossings:
        if crossing.kind != "bridge":continue
        var half_size := Vector2(crossing.length, crossing.width) * .5
        var radius := Vector2.ONE * half_size.length()
        var centre: Vector2 = crossing.position
        var low := Vector2i(((centre - radius) / SPACING).floor()).max(Vector2i.ZERO)
        var high := Vector2i(((centre + radius) / SPACING).ceil()).min(Vector2i(width - 1, height - 1))
        for y in range(low.y, high.y + 1):
            for x in range(low.x, high.x + 1):
                var local := (Vector2(x, y) * SPACING - centre).rotated(-crossing.facing).abs()
                if local.x <= half_size.x and local.y <= half_size.y:
                    samples[y * width + x] = crossing.height - .4
    return samples
