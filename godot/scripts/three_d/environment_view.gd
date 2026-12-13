extends Node3D
## Static geometry from the authoritative environment export. No gameplay or RNG.
const Kit=preload("res://scripts/three_d/mesh_kit.gd")
const World=preload("res://scripts/three_d/world_3d.gd")
const RiverCurrent = preload("res://scripts/three_d/river_current.gdshader")
const WeatherSky = preload("res://scripts/three_d/battle_sky.gdshader")
const BattleRain = preload("res://scripts/three_d/battle_rain.gdshader")
const BridgePlanks = preload("res://scripts/three_d/bridge_planks.gdshader")
const DECK_CLEARANCE := .12
const RAIN_CELLS_PER_AXIS := 16
const Farm=preload("res://scripts/three_d/farm_view.gd")
var surface: Object
var data: Dictionary={}
var atmosphere: Environment
var sunlight: DirectionalLight3D
var rain: MultiMeshInstance3D
var debug_mesh:=ImmediateMesh.new()
var debug_node:=MeshInstance3D.new()
var debug_enabled:=false
var builds:=0
var feature_count:=0
var line_count:=0
var crossing_labels: Dictionary={}
var crossing_occupants: Dictionary={}
func _ready() -> void:
    debug_node.mesh=debug_mesh;debug_node.material_override=Kit.material(true);add_child(debug_node)
func configure(ground: Object,definition: Dictionary,sky: Environment,light: DirectionalLight3D,painted_roads: bool=false) -> void:
    surface=ground;data=definition;atmosphere=sky;sunlight=light
    for child in get_children():
        if child!=debug_node:remove_child(child);child.queue_free()
    crossing_labels.clear()
    rain=null;builds+=1;feature_count=0
    var tool:=SurfaceTool.new();tool.begin(Mesh.PRIMITIVE_TRIANGLES);var vertices:=0
    for water in data.get("water",[]):
        var points:=PackedVector2Array(water.points);var triangles:=Geometry2D.triangulate_polygon(points)
        for index in triangles:
            tool.set_color(Color("#4d8b9d").srgb_to_linear());tool.set_normal(Vector3.UP);tool.add_vertex(World.ground(points[index],water.height));vertices+=1
        feature_count+=1
    if vertices>0:
        tool.index();var node:=MeshInstance3D.new();node.mesh=tool.commit();node.material_override=Kit.material();add_child(node)
    for river in data.get("river_flows", []):
        add_river_current(river)
    var roads:=SurfaceTool.new();roads.begin(Mesh.PRIMITIVE_TRIANGLES);vertices=0
    for road in data.get("roads",[]):
        if not painted_roads:vertices += add_road(roads,road)
        feature_count+=1
    if vertices>0:
        roads.index();var node:=MeshInstance3D.new();node.mesh=roads.commit();node.material_override=Kit.material();add_child(node)
    for c in data.get("crossings",[]):
        feature_count+=1
        var label:=Label3D.new();label.billboard=BaseMaterial3D.BILLBOARD_ENABLED;label.font_size=40;label.pixel_size=.1;label.no_depth_test=true;label.visible=false
        label.position=World.ground(c.position,c.height+8);add_child(label);crossing_labels[c.id]=label
        if c.kind=="bridge":
            add_bridge_deck(c)
            for side in [-1,1]:
                var local:=Vector2(0,side*(c.width/2-.3)).rotated(c.facing)
                box(Vector3(c.length,.55,.5),World.ground(c.position+local,c.height+.28),c.facing,Color("#b09b78"))
        else:
            add_ford_shallows(c)
            var axis:=Vector2.RIGHT.rotated(c.facing)
            for bank in [-1,1]:
                for edge in [-1,1]:
                    var p: Vector2=c.position+axis*c.length/2*bank+axis.orthogonal()*c.width*.46*edge
                    box(Vector3(1,2,1),World.ground(p,surface.height_at(p)+1),0,Color("#b6b5a0"))
    for f in data.get("defences",[]):
        feature_count+=1
        box(Vector3(f.depth,.95 if f.kind=="earthwork" else 1.2,f.width),World.ground(f.position,surface.height_at(f.position)+.45),f.facing,Color("#847554") if f.kind=="earthwork" else Color("#675843"))
    for plot in data.get("wheat_fields", []):
        add_child(Farm.field(plot, surface))
        feature_count += 1
    for site in data.get("buildings", []):
        add_child(Farm.building(site))
        feature_count += 1
    for hedge in data.get("hedgerows", []):
        add_child(Farm.hedgerow(hedge, surface))
        feature_count += 1
    var weather: String=data.get("weather","clear")
    atmosphere.fog_enabled=weather=="fog"
    configure_sky(weather)
    atmosphere.ambient_light_energy=.55 if weather=="rain" else .65
    atmosphere.fog_light_color=Color("#bcc8c6");sunlight.light_energy=.85 if weather=="rain" else 1.1
    if weather=="rain":create_rain()

func add_road(mesh_tool: SurfaceTool, road: Dictionary) -> int:
    var points := PackedVector2Array(road.points)
    var edges := PackedVector2Array()
    for i in points.size():
        var before := (points[i] - points[maxi(0, i - 1)]).normalized()
        var after := (points[mini(points.size() - 1, i + 1)] - points[i]).normalized()
        var direction := after if i < points.size() - 1 else before
        var joint := (before + after).normalized().orthogonal()
        edges.append(joint * (float(road.width) * .5 / maxf(.72, joint.dot(direction.orthogonal()))))
    var main: bool = road.surface == "mainroad"
    var base := Color("#a18c6b") if main else Color("#9f956f")
    var bands := [1.0, .70, .29, -.29, -.70, -1.0]
    var tones := [base.lerp(Color("#697855"), .38), base, base.darkened(.13), base.darkened(.13), base, base.lerp(Color("#697855"), .38)]
    var count := 0
    for i in range(1, points.size()):
        var a := points[i-1]
        var b := points[i]
        var samples := maxi(1, ceili(a.distance_to(b) / 4))
        for j in samples:
            var t := float(j) / samples
            var s := float(j + 1) / samples
            var p := a.lerp(b, t)
            var q := a.lerp(b, s)
            var mid := (p + q) * .5
            var crossing: Dictionary = surface.model.crossing_at(mid)
            if crossing.get("kind") == "bridge" or (crossing.is_empty() and surface.model.is_water(mid)):
                continue
            var side_p := edges[i-1].lerp(edges[i],t)
            var side_q := edges[i-1].lerp(edges[i],s)
            var normal: Vector3 = surface.normal_at(mid)
            var variation := cos(mid.x * .16 + mid.y * .071) * .024
            for k in range(bands.size()-1):
                var top := p + side_p * float(bands[k])
                var bottom := p + side_p * float(bands[k+1])
                var next_top := q + side_q * float(bands[k])
                var next_bottom := q + side_q * float(bands[k+1])
                var band_points := [top,next_top,bottom,bottom,next_top,next_bottom]
                for n in band_points.size():
                    var point: Vector2 = band_points[n]
                    var tone: Color = tones[k+1] if n in [2,3,5] else tones[k]
                    mesh_tool.set_color(tone.lightened(variation).srgb_to_linear())
                    mesh_tool.set_normal(normal)
                    mesh_tool.add_vertex(World.ground(point,surface.height_at(point)+.10))
                    count += 1
    return count

func add_ford_shallows(crossing: Dictionary) -> void:
    var tool := SurfaceTool.new()
    tool.begin(Mesh.PRIMITIVE_TRIANGLES)
    var count := 0
    for patch in crossing.get("shallows", []):
        var points := PackedVector2Array(patch.points)
        for index in Geometry2D.triangulate_polygon(points):
            tool.set_uv(points[index])
            tool.set_normal(Vector3.UP)
            tool.add_vertex(World.ground(points[index], patch.height + .035))
            count += 1
    if count == 0:
        return
    var material := ShaderMaterial.new()
    material.shader = preload("res://scripts/three_d/ford_shallows.gdshader")
    var node := MeshInstance3D.new()
    node.name = "FordShallows-" + str(crossing.id)
    node.mesh = tool.commit()
    node.material_override = material
    node.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
    add_child(node)

func add_river_current(river: Dictionary) -> void:
    var points := PackedVector2Array(river.points)
    var left := PackedVector3Array()
    var right := PackedVector3Array()
    var distances := PackedFloat32Array()
    var distance := 0.0
    for i in points.size():
        var before := points[maxi(0, i-1)]
        var after := points[mini(i+1, points.size()-1)]
        var side := (after-before).normalized().orthogonal()*float(river.widths[i])*.40
        left.append(World.ground(points[i]-side, river.height+.06))
        right.append(World.ground(points[i]+side, river.height+.06))
        if i > 0:
            distance += points[i].distance_to(points[i-1])
        distances.append(distance)
    var tool := SurfaceTool.new()
    tool.begin(Mesh.PRIMITIVE_TRIANGLES)
    for i in range(1, points.size()):
        for corner in [Vector2i(i-1,0),Vector2i(i,0),Vector2i(i-1,1),Vector2i(i-1,1),Vector2i(i,0),Vector2i(i,1)]:
            tool.set_uv(Vector2(distances[corner.x],corner.y))
            tool.add_vertex(left[corner.x] if corner.y==0 else right[corner.x])
    var material := ShaderMaterial.new()
    material.shader = RiverCurrent
    material.set_shader_parameter("flow_speed",river.speed)
    material.set_shader_parameter("field_size",surface.size)
    var node := MeshInstance3D.new()
    node.name = "RiverCurrent"
    node.mesh = tool.commit()
    node.material_override = material
    node.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
    add_child(node)

func configure_sky(weather: String) -> void:
    if atmosphere.sky == null:
        var sky := Sky.new()
        var shader_material := ShaderMaterial.new()
        shader_material.shader = WeatherSky
        sky.sky_material = shader_material
        atmosphere.sky = sky
    var material: ShaderMaterial = atmosphere.sky.sky_material
    match weather:
        "rain":
            material.set_shader_parameter("zenith", Color("#586673"))
            material.set_shader_parameter("horizon", Color("#a6b0b3"))
            material.set_shader_parameter("cloud_color", Color("#78838c"))
            material.set_shader_parameter("cloud_cover", .78)
            material.set_shader_parameter("sun_strength", 0.0)
        "fog":
            material.set_shader_parameter("zenith", Color("#bac5c9"))
            material.set_shader_parameter("horizon", Color("#bcc8c6"))
            material.set_shader_parameter("cloud_color", Color("#bcc8c6"))
            material.set_shader_parameter("cloud_cover", 0.0)
            material.set_shader_parameter("sun_strength", 0.0)
        _:
            material.set_shader_parameter("zenith", Color("#729fc1"))
            material.set_shader_parameter("horizon", Color("#c3d5df"))
            material.set_shader_parameter("cloud_color", Color("#e7edf0"))
            material.set_shader_parameter("cloud_cover", .48)
            material.set_shader_parameter("sun_strength", .33)
    atmosphere.background_mode = Environment.BG_SKY

func add_bridge_deck(crossing: Dictionary) -> void:
    var deck := MeshInstance3D.new()
    var shape := BoxMesh.new()
    shape.size = Vector3(crossing.length, .35, crossing.width)
    deck.mesh = shape
    var planks := ShaderMaterial.new()
    planks.shader = BridgePlanks
    deck.material_override = planks
    deck.position = World.ground(crossing.position, crossing.height - shape.size.y * .5 + DECK_CLEARANCE)
    deck.rotation.y = World.yaw(crossing.facing)
    add_child(deck)

func box(size: Vector3,point: Vector3,facing: float,color: Color) -> void:
    var tool:=SurfaceTool.new();tool.begin(Mesh.PRIMITIVE_TRIANGLES);Kit.part(tool,Kit.box(size),Vector3.ZERO,color);tool.index()
    var node:=MeshInstance3D.new();node.mesh=tool.commit();node.material_override=Kit.material();node.position=point;node.rotation.y=World.yaw(facing);add_child(node)
func create_rain() -> void:
    var material := ShaderMaterial.new()
    material.shader = BattleRain
    material.set_shader_parameter("cells_per_axis", RAIN_CELLS_PER_AXIS)
    var mesh := QuadMesh.new()
    var cells := RAIN_CELLS_PER_AXIS
    rain = Kit.batch(mesh, 2 * cells * cells * cells, material)
    rain.name = "BattleRain"
    rain.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
    # The shader computes instance positions. Keep this draw visible to the scene culler.
    rain.custom_aabb = AABB(Vector3.ONE * -100_000, Vector3.ONE * 200_000)
    for index in rain.multimesh.instance_count:
        rain.multimesh.set_instance_transform(index, Transform3D.IDENTITY)
    add_child(rain)
func display(frame: Object,rig: Object,debug: bool) -> void:
    debug_enabled=debug;debug_node.visible=debug
    if rain != null:
        var visible_drops := rain.multimesh.instance_count
        if rig.perspective:
            visible_drops = visible_drops >> 1
        if rain.multimesh.visible_instance_count != visible_drops:
            rain.multimesh.visible_instance_count = visible_drops
    if atmosphere.fog_enabled:
        # Terrain fog is atmospheric; enemy visibility comes from unit LOS, not
        # 3D camera distance. High tactical cameras must not obscure nearby troops.
        atmosphere.fog_density=.54/(data.get("visibility_limit",180.)+maxf(0,rig.camera.global_position.y)*3)
    for label in crossing_labels.values():label.visible=debug
    if not debug:return
    for id in crossing_labels:
        var travelling: Array=[];var waiting: Array=[]
        for u in frame.units.values():
            if not u.observed or u.crossing!=id:continue
            if u.environment_state.begins_with("Waiting"):waiting.append("%s (%s)" % [u.info.id, u.environment_state])
            else:travelling.append(str(u.info.id))
        crossing_labels[id].text=id+"\noccupants: "+str(crossing_occupants.get(id,"none"))+" | approaching: "+", ".join(travelling)+" | wait: "+", ".join(waiting)
    debug_mesh.clear_surfaces();line_count=0
    for piece in data.get("water",[]):
        for i in piece.points.size():line(piece.points[i],piece.points[(i+1)%piece.points.size()],Color.CYAN)
    for feature in data.get("wheat_fields", []) + data.get("buildings", []):
        for i in feature.points.size():
            line(feature.points[i], feature.points[(i + 1) % feature.points.size()], Color("#ecd98e"))
    for hedge in data.get("hedgerows", []):
        for i in range(1, hedge.points.size()):
            line(hedge.points[i - 1], hedge.points[i], Color("#a9df89"))
    for c in data.get("crossings",[]):
        line(c.entry,c.exit,Color.YELLOW)
        var side: Vector2=Vector2.UP.rotated(c.facing)*c.width/2
        line(c.entry+side,c.exit+side,Color.ORANGE);line(c.entry-side,c.exit-side,Color.ORANGE)
    for u in frame.units.values():
        if not u.observed:continue
        var p: Vector2=u.position
        for next in u.route_points:line(p,next,Color("#f7e591"));p=next
    if line_count>0:debug_mesh.surface_end()
func line(a: Vector2,b: Vector2,color: Color) -> void:
    if line_count==0:debug_mesh.surface_begin(Mesh.PRIMITIVE_LINES)
    line_count+=1
    for p in [a,b]:debug_mesh.surface_set_color(color);debug_mesh.surface_add_vertex(World.ground(p,maxf(surface.height_at(p),.2)+1))
