extends SubViewportContainer
## Draw the simulation's initial positions with the same meshes as the live viewer.
const Kit = preload("res://scripts/three_d/mesh_kit.gd")
var profiles: Dictionary = JSON.parse_string(FileAccess.get_file_as_string("res://resources/unit_visuals.json"))
var view := SubViewport.new()
var camera := Camera3D.new()
var figures := Node3D.new()
var yaw := .58
var tilt := .22
var zoom := 1.0
var extent := 3.0
var focus := Vector3.ZERO

func _ready() -> void:
    stretch = true
    view.own_world_3d = true
    view.msaa_3d = Viewport.MSAA_4X
    add_child(view)
    view.add_child(figures)
    view.add_child(camera)
    camera.fov = 34
    var env := Environment.new()
    env.background_mode = Environment.BG_COLOR
    env.background_color = Color("#506c69")
    env.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
    env.ambient_light_color = Color("#e0eaff")
    env.ambient_light_energy = .83
    camera.environment = env
    var light := DirectionalLight3D.new()
    light.rotation_degrees = Vector3(-48, 64, 0)
    light.light_energy = .95
    light.shadow_enabled = true
    view.add_child(light)
    var ground := MeshInstance3D.new()
    ground.mesh = Kit.box(Vector3(1200,.1,1200))
    ground.position.y = -.055
    var mat := StandardMaterial3D.new()
    mat.albedo_color = Color("#414938")
    ground.material_override = mat
    view.add_child(ground)
    resized.connect(aim)
    tooltip_text = "Drag to rotate  ·  Scroll to zoom  ·  Double click to reset"

func draw_models(mesh: Mesh, points: PackedVector3Array, center: Vector3) -> void:
    if points.is_empty(): return
    var group := Kit.batch(mesh, points.size(), Kit.material())
    figures.add_child(group)
    for i in points.size():
        var p := points[i]
        group.multimesh.set_instance_transform(i, Transform3D(Basis(Vector3.UP,-p.y),Vector3(p.x,0,p.z)-center))

func display(unit: Dictionary, data: Dictionary, mode: int) -> void:
    for old in figures.get_children(): old.queue_free()
    var profile := Kit.uniform_profile(profiles,unit.visualProfile,unit.category,unit.faction)
    var gun: bool = unit.category == "artillery"
    var points: PackedVector3Array = data.models
    var crew: PackedVector3Array = data.crew
    if mode == 0:
        points = PackedVector3Array([Vector3.ZERO])
        crew.clear()
    elif mode == 1 and not points.is_empty():
        if gun:
            # Crew identities rotate through the gun stations at full strength.
            var gunners := PackedVector3Array()
            for i in range(0,crew.size(),points.size()): gunners.append(crew[i])
            points.resize(1)
            crew = gunners
        elif data.companies.size() == points.size():
            var company := PackedVector3Array()
            for i in points.size():
                if data.companies[i] == data.companies[0]: company.append(points[i])
            points = company
    var bounds := AABB(Vector3.ZERO,Vector3.ZERO)
    if not points.is_empty(): bounds.position = Vector3(points[0].x,0,points[0].z)
    for p in points + crew: bounds = bounds.expand(Vector3(p.x,0,p.z))
    var center := bounds.get_center()
    draw_models(Kit.figure(profile,unit.category,mode == 0),points,center)
    if gun: draw_models(Kit.artillery_crew(profile),crew,center)
    focus.y = 1.55 if unit.category == "cavalry" else 1.18
    extent = ({"infantry":3.05,"cavalry":5.2,"artillery":7.8}[unit.category] + bounds.size.length())
    aim()

func reset_view(mode: int) -> void:
    yaw = .58 if mode == 0 else -.10
    tilt = .22 if mode == 0 else .88
    zoom = 1.0
    aim()

func aim() -> void:
    var aspect := maxf(size.x/maxf(1,size.y),.1)
    var distance := extent * zoom / (2*tan(deg_to_rad(camera.fov*.5)))
    if extent > 7: distance /= maxf(.5,minf(1.35,aspect))
    camera.position = focus + distance * Vector3(cos(yaw)*cos(tilt),sin(tilt),sin(yaw)*cos(tilt))
    camera.look_at(focus)
    view.render_target_update_mode = SubViewport.UPDATE_ONCE

func _gui_input(event: InputEvent) -> void:
    if event is InputEventMouseMotion and event.button_mask & MOUSE_BUTTON_MASK_LEFT:
        yaw += event.relative.x*.012
        tilt = clampf(tilt+event.relative.y*.008,.06,1.56)
        aim()
    if event is InputEventMouseButton and event.pressed:
        if event.double_click: reset_view(0 if extent < 7 else 2)
        elif event.button_index in [MOUSE_BUTTON_WHEEL_UP,MOUSE_BUTTON_WHEEL_DOWN]:
            zoom = clampf(zoom*(.86 if event.button_index==MOUSE_BUTTON_WHEEL_UP else 1/.86),.25,3)
            aim()
        accept_event()
