extends RefCounted
## Static farm meshes. Plot and building bounds come from the simulation.

const Kit = preload("res://scripts/three_d/mesh_kit.gd")
const World = preload("res://scripts/three_d/world_3d.gd")

static func building(site: Dictionary) -> MeshInstance3D:
    var tool := SurfaceTool.new()
    tool.begin(Mesh.PRIMITIVE_TRIANGLES)
    var x: float = site.length * .5
    var z: float = site.width * .5
    var eave: float = site.wall_height
    var ridge: float = eave + site.roof_height
    var wall := Color("#c9b997")
    var roof := Color("#88513d")
    var timber := Color("#544331")
    var windmill: bool = site.kind == "windmill"
    match site.kind:
        "church":
            wall = Color("#d6c9ac")
            roof = Color("#554d49")
        "tavern":
            wall = Color("#dec390")
            roof = Color("#7d4435")
        "timberhouse":
            wall = Color("#cbb38e")
            roof = Color("#604a3b")
        "brickhouse":
            wall = Color("#a65b48")
            roof = Color("#645859")
        "barn":
            wall = Color("#826347")
            roof = Color("#5b5147")
        "storehouse":
            wall = Color("#aa9c81")
            roof = Color("#77624e")
        "cottage":
            var colors := [Color("#e0c9a2"), Color("#c5b99b"), Color("#bba077")]
            wall = colors[posmod(String(site.id).hash(), colors.size())]
            roof = Color("#917247")
        "manor":
            wall = Color("#d6c9b0")
            roof = Color("#695453")
        "windmill":
            wall = Color("#8b7258")
            roof = Color("#544a42")
    var plinth := eave * .22 if windmill else .8
    Kit.part(tool, Kit.box(Vector3(site.length, plinth, site.width)), Vector3(0, plinth * .5 - .5, 0), Color("#827768"))
    var wall_bottom := plinth - .5
    Kit.part(tool, Kit.box(Vector3(site.length, eave - wall_bottom, site.width)), Vector3(0, (eave + wall_bottom) * .5, 0), wall)
    var roof_courses := maxi(1, ceili(site.length / 1.7))
    for i in roof_courses:
        var a := lerpf(-x, x, float(i) / roof_courses)
        var b := lerpf(-x, x, float(i + 1) / roof_courses)
        var tint := roof.lightened(float(posmod(i * 5, 7)) * .016)
        quad(tool, Vector3(a,eave,-z), Vector3(b,eave,-z), Vector3(b,ridge,0), Vector3(a,ridge,0), tint)
        quad(tool, Vector3(a,ridge,0), Vector3(b,ridge,0), Vector3(b,eave,z), Vector3(a,eave,z), tint.darkened(.12))
    if ridge > eave:
        tri(tool, Vector3(x,eave,-z), Vector3(x,eave,z), Vector3(x,ridge,0), wall.darkened(.08))
        tri(tool, Vector3(-x,eave,z), Vector3(-x,eave,-z), Vector3(-x,ridge,0), wall.darkened(.08))

    if site.kind in ["cottage", "manor", "tavern", "brickhouse"]:
        var chimney := minf(site.length * .12, 1.8)
        var chimney_height := (ridge - eave) * .64
        Kit.part(tool, Kit.box(Vector3(chimney,chimney_height,chimney)), Vector3(-x*.58,ridge,z*.22), Color("#796457"))

    for side in [-1, 1]:
        var front: float = side * (z + .015)
        var door_width := minf(site.length * .48, 4.4 if site.kind == "barn" else 1.85)
        var door_height := minf(eave - .2, 3.6 if site.kind == "barn" else 2.55)
        Kit.part(tool, Kit.box(Vector3(door_width, door_height, .08)), Vector3(0, door_height * .5, front), timber)
        if site.kind == "barn":
            for batten in [-1, 1]:
                Kit.part(tool, Kit.box(Vector3(.12,door_height,.10)), Vector3(batten*door_width*.24,door_height*.5,front), timber.lightened(.20))
        elif site.length >= 7 and eave >= 2.6:
            var offsets := [-.76, -.35, .35, .76] if site.kind == "manor" else [-.58, .58]
            for offset in offsets:
                var pane_x: float = x * offset
                window(tool, Vector3(pane_x,minf(2.7,eave-.85),front), timber, wall)
                if site.kind == "manor" and eave >= 4.8:
                    window(tool, Vector3(pane_x,eave-1.05,front), timber, wall)
            if site.kind == "manor":
                Kit.part(tool, Kit.box(Vector3(site.length,.25,.17)), Vector3(0,eave*.57,front), wall.darkened(.15))
            if windmill:
                for beam in [-.8, -.4, .4, .8]:
                    Kit.part(tool, Kit.box(Vector3(.23,eave-wall_bottom,.13)), Vector3(x*beam,(eave+wall_bottom)*.5,front), timber)
    if site.kind in ["timberhouse", "tavern"]:
        for side in [-1, 1]:
            for beam in [-.88, -.34, .34, .88]:
                Kit.part(tool, Kit.box(Vector3(.18, eave - wall_bottom, .12)),
                    Vector3(x * beam, (eave + wall_bottom) * .5, side * z), timber)
        if site.kind == "tavern":
            Kit.part(tool, Kit.box(Vector3(.14,.14,.95)), Vector3(x*.25,eave*.72,z+.45), timber)
            Kit.part(tool, Kit.box(Vector3(.95,.60,.12)), Vector3(x*.25,eave*.72-.40,z+.87), Color("#90673a"))
    if site.kind == "church":
        var tower_width := minf(site.width * .55, site.length * .30)
        var tower_x := -x + tower_width * .5
        var tower_top: float = eave + site.roof_height * .54
        Kit.part(tool, Kit.box(Vector3(tower_width, tower_top, tower_width)),
            Vector3(tower_x, tower_top * .5, 0), wall.darkened(.06))
        var peak := Vector3(tower_x, ridge, 0)
        var half := tower_width * .5
        var base := Vector3(tower_x, tower_top, 0)
        var corners := [Vector3(-half,0,-half), Vector3(half,0,-half),
            Vector3(half,0,half), Vector3(-half,0,half)]
        for i in corners.size():
            tri(tool, base + corners[(i+1)%4], base + corners[i], peak, roof)
    var node := instance(tool)
    node.name = site.id
    node.position = World.ground(site.position, site.base_height)
    node.rotation.y = World.yaw(site.facing)
    if windmill:
        add_sails(node, x, eave)
    return node

static func window(tool: SurfaceTool, center: Vector3, timber: Color, wall: Color) -> void:
    Kit.part(tool, Kit.box(Vector3(1.62,1.33,.08)), center, timber)
    Kit.part(tool, Kit.box(Vector3(1.30,1.03,.10)), center, Color("#384443"))
    Kit.part(tool, Kit.box(Vector3(.08,1.03,.14)), center, wall.darkened(.25))

static func add_sails(building_node: MeshInstance3D, gable: float, eave: float) -> void:
    var tool := SurfaceTool.new()
    tool.begin(Mesh.PRIMITIVE_TRIANGLES)
    var wood := Color("#584535")
    var radius := eave * .75
    Kit.part(tool, Kit.box(Vector3(1.4,1.1,1.1)), Vector3(-.35,0,0), wood)
    for blade in 4:
        var angle := blade * PI * .5
        var radial := Vector3.UP.rotated(Vector3.RIGHT, angle)
        var across := Vector3.BACK.rotated(Vector3.RIGHT, angle)
        var rotation := Vector3(angle,0,0)
        Kit.part(tool, Kit.box(Vector3(.27,radius,.30)), radial * radius * .5, wood, rotation)
        Kit.part(tool, Kit.box(Vector3(.12,radius*.61,radius*.22)),
            radial*radius*.645 + across*radius*.11, Color("#cdb990"), rotation)
        for rung in [.35, .55, .75, .94]:
            Kit.part(tool, Kit.box(Vector3(.24,.23,radius*.24)),
                radial*radius*rung + across*radius*.11, wood, rotation)
    var sails := instance(tool)
    sails.name = "Sails"
    sails.position = Vector3(gable + .74, eave * .86, 0)
    sails.rotation.x = .43
    sails.ready.connect(func():
        sails.create_tween().set_loops().tween_property(sails, "rotation:x", TAU + .43, 26.0).from(.43))
    building_node.add_child(sails)

# Clip each patch to the triangles of the rendered height grid. Within a
# ground triangle, the crop surface has exactly the same slope as the ground.
static func crop_patch(tool: SurfaceTool, surface: Object, patch: PackedVector2Array, tint: Color) -> void:
    var bounds := Rect2(patch[0], Vector2.ZERO)
    for point in patch:
        bounds = bounds.expand(point)
    var first := Vector2i((bounds.position / surface.step).floor()).max(Vector2i.ZERO)
    var last := Vector2i((bounds.end / surface.step).ceil()).min(Vector2i(surface.nx, surface.nz))
    for z in range(first.y, last.y):
        for x in range(first.x, last.x):
            var a: Vector2 = Vector2(x, z) * surface.step
            var b: Vector2 = a + Vector2(surface.step.x, 0)
            var c: Vector2 = a + Vector2(0, surface.step.y)
            var d: Vector2 = a + surface.step
            for triangle in [PackedVector2Array([a,b,c]), PackedVector2Array([b,d,c])]:
                for clipped in Geometry2D.intersect_polygons(patch, triangle):
                    if Geometry2D.is_polygon_clockwise(clipped):
                        clipped.reverse()
                    var origin := crop_vertex(surface, clipped[0])
                    for i in range(1, clipped.size() - 1):
                        tri(tool, origin, crop_vertex(surface, clipped[i]), crop_vertex(surface, clipped[i+1]), tint)

static func crop_vertex(surface: Object, p: Vector2) -> Vector3:
    return World.ground(p, surface.ground_height_at(p) + .12)

static func field(plot: Dictionary, surface: Object) -> MeshInstance3D:
    var tool := SurfaceTool.new()
    tool.begin(Mesh.PRIMITIVE_TRIANGLES)
    if plot.get("outline", false):
        var points := PackedVector2Array(plot.points)
        var triangles := Geometry2D.triangulate_polygon(points)
        for i in range(0,triangles.size(),3):
            var patch := PackedVector2Array([points[triangles[i]], points[triangles[i+1]], points[triangles[i+2]]])
            crop_patch(tool, surface, patch, Color("#b39954"))
        return field_instance(tool, plot.id)
    var axis := Vector2.RIGHT.rotated(plot.facing)
    var side := Vector2(-axis.y, axis.x)
    var origin: Vector2 = plot.position - axis * plot.length * .5 - side * plot.width * .5
    var rows := maxi(1, ceili(plot.width / 4.0))
    var segments := maxi(1, ceili(plot.length / 4.0))
    var row_width: float = plot.width / rows
    var stride: float = plot.length / segments
    var palette := posmod(String(plot.id).hash(), 4)
    var soil := Color("#886840").lerp(Color("#715839"), palette * .18)
    var wheat := Color("#ad8a49").lerp(Color("#aea15c"), palette * .22)
    for row in rows:
        var row_start := origin + side * row * row_width
        var furrow := soil.lightened(.017 * posmod(row, 3))
        var crop := wheat.lightened(.026 * posmod(row * 5, 7))
        var row_end := row_start + axis * float(plot.length)
        var strip := side * row_width * .18
        ribbon(tool, surface, row_start, row_end, strip, furrow)
        ribbon(tool, surface, row_start + strip, row_end + strip, side * row_width - strip, crop)
        for col in segments:
            var p := row_start + axis * col * stride
            var root := p + axis * stride * (.38 + float(posmod(col * 11 + row, 5)) * .08) + side * row_width * .55
            var at := World.ground(root, surface.height_at(root) + .10)
            var along := Vector3(axis.x, 0, axis.y)
            var across := Vector3(side.x, 0, side.y)
            var stalks := crop.lightened(.24 + .06 * posmod(row + col, 3))
            tri(tool, at - across*.48, at + across*.40, at + Vector3.UP*.82 + across*.19, stalks)
            tri(tool, at - along*.38, at + along*.46, at + Vector3.UP*.72 - along*.17, stalks.darkened(.10))
    return field_instance(tool, plot.id)

static func field_instance(tool: SurfaceTool, id: String) -> MeshInstance3D:
    var node := instance(tool)
    node.name = id
    var material := ShaderMaterial.new()
    material.shader = preload("res://scripts/three_d/wheat_field.gdshader")
    node.material_override = material
    node.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
    return node

static func hedgerow(hedge: Dictionary, surface: Object) -> MeshInstance3D:
    var tool := SurfaceTool.new()
    tool.begin(Mesh.PRIMITIVE_TRIANGLES)
    var leaf := Color("#526535")
    var points: Array = hedge.points
    for i in range(1, points.size()):
        var a: Vector2 = points[i - 1]
        var b: Vector2 = points[i]
        var axis := (b - a).normalized()
        var side := Vector2(-axis.y, axis.x) * float(hedge.width)
        var segments := clampi(ceili(a.distance_to(b) / 1.8), 1, 128)
        var previous := hedge_section(a, side, hedge.height, surface)
        for k in range(1, 4):
            tri(tool, previous[0], previous[k], previous[k + 1], leaf.darkened(.16))
        for j in range(1, segments + 1):
            var position := a.lerp(b, float(j) / segments)
            var current := hedge_section(position, side, hedge.height, surface)
            var shade := .06 * sin(position.x * .56 + position.y * .73)
            for k in range(4):
                var tint := leaf.lightened(maxf(0.0, 0.14 - absf(k - 1.5) * .065 + shade))
                quad(tool, previous[k], current[k], current[k + 1], previous[k + 1], tint)
            previous = current
        for k in range(1, 4):
            tri(tool, previous[0], previous[k + 1], previous[k], leaf.darkened(.16))
    var node := instance(tool)
    node.name = hedge.id
    node.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
    return node

static func hedge_section(center: Vector2, side: Vector2, height: float, surface: Object) -> PackedVector3Array:
    var scale := .88 + .12 * sin(center.x * .35 - center.y * .47)
    var profile := PackedVector3Array()
    for offset in [Vector2(-.5, .05), Vector2(-.32, .74), Vector2(.02, 1), Vector2(.31, .68), Vector2(.5, .06)]:
        var p: Vector2 = center + side * offset.x
        profile.append(World.ground(p, surface.height_at(p) + offset.y * scale * height))
    return profile

static func ribbon(tool: SurfaceTool, surface: Object, p: Vector2, q: Vector2, width: Vector2, color: Color) -> void:
    crop_patch(tool, surface, PackedVector2Array([p, q, q + width, p + width]), color)

static func quad(tool: SurfaceTool, a: Vector3, b: Vector3, c: Vector3, d: Vector3, color: Color) -> void:
    tri(tool, a, b, c, color)
    tri(tool, a, c, d, color)

static func tri(tool: SurfaceTool, a: Vector3, b: Vector3, c: Vector3, color: Color) -> void:
    tool.set_color(color.srgb_to_linear())
    tool.set_normal((c - a).cross(b - a).normalized())
    for vertex in [a, b, c]:
        tool.add_vertex(vertex)

static func instance(tool: SurfaceTool) -> MeshInstance3D:
    tool.index()
    var node := MeshInstance3D.new()
    node.mesh = tool.commit()
    node.material_override = Kit.material()
    return node
