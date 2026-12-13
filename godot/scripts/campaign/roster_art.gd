extends Control
## Presentation-only illustrations for campaign roster cards.

const MeshKit = preload("res://scripts/three_d/mesh_kit.gd")
const FACTIONS := {
    "Polish-Lithuanian Commonwealth": ["commonwealth", "#623638", "#bf716b"],
    "Revolutionary Britain": ["britain", "#324963", "#819fbc"],
    "Haudenosaunee Confederacy": ["haudenosaunee", "#4d3a61", "#a08db4"],
    "Prussia": ["prussia", "#373e4b", "#a0a9b6"],
    "Russia": ["russia", "#354d3e", "#86a68b"],
    "Bourbon France": ["france", "#46546a", "#a2b3cb"],
}
const NEUTRAL := ["generic", "#51493c", "#a59a82"]
const INK := Color("#292622")
static var profiles: Dictionary
static var meshes: Dictionary

var subject := ""
var banner := ""
var accent := Color.WHITE
var portrait_seed := 0
var bare_head := false

static func palette(faction: String) -> Array:
    return FACTIONS.get(faction, NEUTRAL)

func _draw() -> void:
    match subject:
        "flag":
            draw_set_transform(Vector2.ZERO, 0, size / Vector2(36, 24))
            _draw_flag()
        "regiment":
            draw_set_transform(Vector2.ZERO, 0, size / Vector2(160, 144))
            _draw_landscape()
        "commander":
            draw_set_transform(Vector2.ZERO, 0, size / Vector2(98, 92))
            _draw_portrait()

func _draw_flag() -> void:
    var cream := Color("#f1ead8")
    var red := Color("#a73143")
    var field := Rect2(0, 0, 36, 24)
    match banner:
        "commonwealth":
            draw_rect(field, red)
            draw_rect(Rect2(0, 0, 36, 7), cream)
            draw_rect(Rect2(0, 17, 36, 7), cream)
            _eagle(cream, 4, .66)
        "britain":
            draw_rect(field, Color("#284468"))
            draw_line(Vector2(2.5, 1.5), Vector2(33.5, 22.5), cream, 4, true)
            draw_line(Vector2(2.5, 22.5), Vector2(33.5, 1.5), cream, 4, true)
            draw_rect(Rect2(0, 8, 36, 8), cream)
            draw_rect(Rect2(14, 0, 8, 24), cream)
            draw_rect(Rect2(0, 10, 36, 4), red)
            draw_rect(Rect2(16, 0, 4, 24), red)
        "haudenosaunee":
            draw_rect(field, Color("#59437b"))
            draw_rect(Rect2(4, 11, 28, 2), cream)
            for x in [4, 10, 22, 28]:
                draw_rect(Rect2(x, 10, 4, 4), cream)
            _shape([13, 16, 18, 6, 23, 16], cream)
        "prussia":
            draw_rect(field, cream)
            draw_rect(Rect2(0, 0, 36, 3), INK)
            draw_rect(Rect2(0, 21, 36, 3), INK)
            _eagle(INK)
        "russia":
            draw_rect(field, cream)
            draw_rect(Rect2(0, 8, 36, 8), Color("#385d93"))
            draw_rect(Rect2(0, 16, 36, 8), red)
        "france":
            draw_rect(field, cream)
            for x in [10, 18, 26]:
                _shape([x-3, 11, x-1, 11, x, 7, x+1, 11, x+3, 11, x, 17], Color("#a48244"))
        _:
            draw_rect(field, accent)
            _shape([12, 12, 18, 6, 24, 12, 18, 18], cream)
    draw_rect(field.grow(-0.5), Color("#362a22"), false, 1)

func _eagle(color: Color, y := 0.0, height_scale := 1.0) -> void:
    var scale_factor := size / Vector2(36, 24)
    draw_set_transform(Vector2(0, y) * scale_factor, 0, scale_factor * Vector2(1, height_scale))
    _shape([18, 10, 19, 8, 22, 9, 20, 11, 21, 13, 30, 6, 28, 14, 23, 16,
        20, 15, 22, 19, 14, 19, 16, 15, 13, 16, 8, 14, 6, 6, 15, 13, 16, 11], color)
    draw_set_transform(Vector2.ZERO, 0, scale_factor)

func _draw_landscape() -> void:
    var sky := Color("#c7c5ad").lerp(accent, 0.20)
    draw_rect(Rect2(0, 0, 160, 144), sky)
    draw_circle(Vector2(116, 37), 20, Color("#eee3c6"), true, -1, true)
    _shape([0, 81, 35, 56, 57, 66, 94, 49, 133, 71, 160, 63, 160, 144, 0, 144], Color("#a5a98e"))
    _shape([0, 87, 19, 75, 44, 79, 73, 70, 105, 80, 160, 67, 160, 144, 0, 144], Color("#949879"))
    _shape([0, 106, 48, 95, 91, 103, 138, 90, 160, 95, 160, 144, 0, 144], Color("#7b8066"))
    draw_set_transform(Vector2(80, 119) * size / Vector2(160, 144),
        0, size / Vector2(160, 144) * Vector2(1, 0.20))
    draw_circle(Vector2.ZERO, 33, Color("#5e624e"), true, -1, true)
    draw_set_transform(Vector2.ZERO, 0, size / Vector2(160, 144))
    draw_rect(Rect2(0.5, 0.5, 159, 143), Color("#484437"), false, 1)

func _draw_portrait() -> void:
    var paper := Color("#dfcbaa").lerp(accent, 0.12)
    var coat := Color("#414952").lerp(accent.darkened(0.46), 0.52)
    var skin: Color = [Color("#ca9a79"), Color("#bc896b"), Color("#a27055"), Color("#d3a989")][posmod(portrait_seed, 4)]
    var hair: Color = [Color("#4a3329"), Color("#53473e"), Color("#8d7e72"), Color("#3d3530")][posmod(portrait_seed >> 4, 4)]
    var hairline := posmod(portrait_seed >> 2, 3)
    var nose := 70 + posmod(portrait_seed >> 6, 4)
    draw_rect(Rect2(0, 0, 98, 92), paper)
    for y in range(4, 92, 4):
        draw_line(Vector2(1, y), Vector2(97, y), Color(INK, 0.12), 0.6, true)
    draw_circle(Vector2(49, 43), 34, paper.lightened(0.20), true, -1, true)
    draw_arc(Vector2(49, 43), 34, 0, TAU, 48, Color(INK, .33), 1, true)
    _shape([7, 91, 11, 82, 22, 76, 33, 72, 62, 72, 76, 79, 84, 91], coat)
    _shape([35, 51, 57, 51, 57, 67, 61, 74, 49, 83, 35, 74], skin.darkened(.24))
    _shape([33, 28, 43, 21, 58, 21, 66, 29, 67, 40, nose, 47, 66, 49, 67, 57,
        63, 65, 55, 68, 46, 64, 40, 56, 35, 55, 31, 48, 32, 43], skin)
    _shape([33, 28, 44, 22, 43, 38, 46, 49, 43, 56, 47, 63, 40, 56, 35, 55, 31, 48, 32, 43], skin.darkened(.17))
    _shape([31, 49, 28, 37, 30, 26-hairline*2, 39, 19-hairline*2, 54, 18, 63, 22, 66, 29, 58, 27,
        49, 26, 43, 31, 39, 43, 36, 46, 35, 51], hair)
    if not bare_head and hairline == 0:
        _shape([22, 27, 28, 24, 35, 12, 57, 11, 63, 23, 72, 26, 66, 29, 31, 31], INK)
        draw_line(Vector2(27, 27), Vector2(66, 26), Color("#b4945b"), 1, true)
    draw_line(Vector2(54, 38), Vector2(62, 38), hair, 1.6, true)
    draw_line(Vector2(56, 41), Vector2(61, 41), INK, 1, true)
    draw_line(Vector2(59, 55), Vector2(65, 54), skin.darkened(.48), 1.2, true)
    _shape([33, 67, 48, 74, 47, 88, 34, 77, 29, 76], coat.darkened(.30))
    _shape([57, 68, 62, 71, 61, 83, 53, 91, 49, 82], Color("#ece0c6"))
    draw_line(Vector2(50, 80), Vector2(53, 91), Color("#b4945b"), 1.3, true)
    draw_circle(Vector2(33, 84), 1.7, Color("#bd9c68"), true, -1, true)
    draw_rect(Rect2(0.5, 0.5, 97, 91), Color("#4f4439"), false, 1)

func _shape(coordinates: Array, color: Color) -> void:
    var points := PackedVector2Array()
    for i in range(0, coordinates.size(), 2):
        points.append(Vector2(coordinates[i], coordinates[i+1]))
    draw_colored_polygon(points, color)

func add_figure(archetype: String, category: String, faction: String) -> void:
    if DisplayServer.get_name() == "headless":
        return
    if profiles.is_empty():
        profiles = JSON.parse_string(FileAccess.get_file_as_string("res://resources/unit_visuals.json"))
    var key := "%s:%s" % [archetype, faction]
    if not meshes.has(key):
        meshes[key] = MeshKit.figure(MeshKit.uniform_profile(profiles, archetype, category, faction), category)
    var viewport := SubViewport.new()
    viewport.size = Vector2i(240, 216)
    viewport.own_world_3d = true
    viewport.transparent_bg = true
    viewport.render_target_update_mode = SubViewport.UPDATE_ONCE
    viewport.msaa_3d = Viewport.MSAA_2X
    add_child(viewport)
    var texture := TextureRect.new()
    texture.texture = viewport.get_texture()
    texture.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
    texture.stretch_mode = TextureRect.STRETCH_KEEP_ASPECT_CENTERED
    texture.mouse_filter = Control.MOUSE_FILTER_IGNORE
    texture.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
    add_child(texture)
    var figure := MeshInstance3D.new()
    figure.mesh = meshes[key]
    figure.material_override = MeshKit.material()
    var bounds := figure.mesh.get_aabb()
    figure.position = -bounds.get_center()
    viewport.add_child(figure)
    var camera := Camera3D.new()
    camera.projection = Camera3D.PROJECTION_ORTHOGONAL
    camera.size = maxf(bounds.size.y * 1.25, bounds.size.length() * 0.83)
    viewport.add_child(camera)
    var angle := Vector3(0.91, 0.15, -0.64) if category == "infantry" else Vector3(0.54, 0.26, -0.88)
    var target := Vector3.UP * bounds.size.y * .05
    camera.look_at_from_position(angle.normalized() * 12 + target, target)
    _light(viewport, Vector3(4, 5, -3), 1.5, Color("#fff0da"))
    _light(viewport, Vector3(-4, 3, 1), .7, Color("#d6e1ee"))

func _light(parent: Node, origin: Vector3, energy: float, tint: Color) -> void:
    var light := DirectionalLight3D.new()
    light.light_color = tint
    light.light_energy = energy
    parent.add_child(light)
    light.look_at_from_position(origin, Vector3.ZERO)
