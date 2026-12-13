extends SubViewportContainer
## Terrain-only preview. Uses the same surface and scenery as a live battle.
const Frame = preload("res://scripts/battle_frame.gd")
const Settings = preload("res://resources/presentation_3d.tres")
var viewport := SubViewport.new()
var ground := preload("res://scripts/three_d/terrain_mesh.gd").new()
var woods := preload("res://scripts/three_d/forest_view.gd").new()
var scenery := preload("res://scripts/three_d/environment_view.gd").new()
var camera := Camera3D.new()
var sun := DirectionalLight3D.new()
var sky := Environment.new()
var surface: TerrainSurface3D
var yaw := -.4
var pitch := .95
var distance := 1000.0
var focus := Vector3.ZERO

func _ready() -> void:
    stretch = true
    size_flags_horizontal = Control.SIZE_EXPAND_FILL
    tooltip_text = "Left-drag to orbit · Middle-drag to pan · Wheel to zoom"
    viewport.world_3d = World3D.new()
    add_child(viewport)
    var environment := WorldEnvironment.new()
    environment.environment = sky
    sky.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
    sky.ambient_light_color = Color("#d6e0ec")
    sky.ambient_light_energy = .55
    viewport.add_child(environment)
    sun.rotation_degrees = Vector3(-55, -35, 0)
    viewport.add_child(sun)
    viewport.add_child(ground)
    viewport.add_child(woods)
    viewport.add_child(scenery)
    viewport.add_child(camera)
    camera.current = true
    camera.far = 25000

func show_terrain(data: Dictionary) -> void:
    var model := Frame.TerrainData.new()
    model.size = data.size
    model.hills = data.hills
    model.forests = data.forests
    model.environment = data.environment
    model.canonical_grid = data.canonical_grid
    var fit := surface == null or surface.size != model.size
    surface = TerrainSurface3D.new()
    surface.configure(model, Settings.terrain_spacing, Settings.terrain_vertex_budget)
    ground.configure(surface)
    woods.configure(surface, Settings)
    scenery.configure(surface, model.environment, sky, sun)
    if fit:
        focus = Vector3(surface.size.x * .5, (surface.minimum + surface.maximum) * .5, surface.size.y * .5)
        distance = surface.size.length() * 1.15
    aim_camera()

func aim_camera() -> void:
    var direction := Vector3(sin(yaw) * cos(pitch), sin(pitch), cos(yaw) * cos(pitch))
    camera.position = focus + direction * distance
    camera.look_at(focus)

func _gui_input(event: InputEvent) -> void:
    if surface == null:return
    if event is InputEventMouseMotion:
        if event.button_mask & MOUSE_BUTTON_MASK_LEFT:
            yaw -= event.relative.x * .008
            pitch = clampf(pitch + event.relative.y * .008, .1, 1.54)
        elif event.button_mask & MOUSE_BUTTON_MASK_MIDDLE:
            var right := Vector3(cos(yaw), 0, -sin(yaw))
            var forward := Vector3(sin(yaw), 0, cos(yaw))
            focus -= (right * event.relative.x + forward * event.relative.y) * distance / maxf(size.y, 1)
        else:return
    elif event is InputEventMouseButton and event.pressed and event.button_index in [MOUSE_BUTTON_WHEEL_UP, MOUSE_BUTTON_WHEEL_DOWN]:
        distance = clampf(distance * (.84 if event.button_index == MOUSE_BUTTON_WHEEL_UP else 1.19), 30, surface.size.length() * 3)
    else:return
    aim_camera()
    accept_event()
