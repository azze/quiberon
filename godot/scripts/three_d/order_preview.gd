extends Node3D
## Read-only destination footprint, figures and heading. No simulation authority.
const World=preload("res://scripts/three_d/world_3d.gd")
var active: bool=false
var destination:=Vector2.ZERO
var facing: float=0
var valid: bool=true
var reason: String=""
var slots := PackedVector2Array()
var committed: bool=false
var company_boxes: Array=[]
var company_angles: Array[float]=[]
var company_half_sizes: Array[Vector2]=[]
var fill:=MeshInstance3D.new()
var outline:=MeshInstance3D.new()
var figure:=MultiMeshInstance3D.new()
var last_key: Array=[]
func _ready() -> void:
    for node in [fill,outline,figure]:add_child(node);node.cast_shadow=GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
    var m:=StandardMaterial3D.new();m.shading_mode=BaseMaterial3D.SHADING_MODE_UNSHADED;m.transparency=BaseMaterial3D.TRANSPARENCY_ALPHA;m.cull_mode=BaseMaterial3D.CULL_DISABLED
    m.albedo_color=Color(.2,.85,1,.15);fill.material_override=m
    var line:=m.duplicate();line.albedo_color=Color(.3,.95,1,.95);line.no_depth_test=true;outline.material_override=line
    var ghost:=m.duplicate();ghost.albedo_color=Color(.3,.85,1,.45);figure.material_override=ghost
    hide_preview()
func hide_preview() -> void:active=false;visible=false;last_key=[];slots=PackedVector2Array()
func display(u: Object,point: Vector2,angle: float,allowed: bool,why: String,renderer: Object,exact_slots: PackedVector2Array=PackedVector2Array()) -> void:
    active=true;visible=true;destination=point;facing=angle;valid=allowed;reason=why
    var key: Array=[u.info.id,point,angle,allowed,u.formation,u.width,u.depth,exact_slots]
    if key==last_key:return
    last_key=key;slots=exact_slots
    company_boxes.clear()
    company_angles.clear()
    company_half_sizes.clear()
    var mounted: bool=u.info.category=="cavalry"
    var start:=0
    for company_index in u.companies.size():
        var c: Dictionary=u.companies[company_index]
        var count:int=c.strength
        if count<=0:continue
        if start+count>slots.size():
            company_boxes.clear()
            break
        var center:=Vector2.ZERO
        for j in range(start,start+count):center+=slots[j]
        company_boxes.append(center/count)
        # Slots follow file order in the first rank, including angled wings.
        if u.formation=="square":
            company_angles.append(angle+company_index*PI/2)
        else:
            company_angles.append((slots[start+1]-slots[start]).angle()-PI/2 if count>2 else angle)
        var axis:=Vector2.from_angle(company_angles.back())
        var half_size:=Vector2.ZERO
        for j in range(start,start+count):
            var offset: Vector2=slots[j]-center/count
            half_size.x=maxf(half_size.x,absf(offset.dot(axis)))
            half_size.y=maxf(half_size.y,absf(offset.cross(axis)))
        half_size+=Vector2(1.4,.725) if mounted else Vector2(.38,.38)
        half_size.x=maxf(half_size.x,1.5)
        company_half_sizes.append(half_size)
        start+=count
    var color:=Color(.25,.9,1) if valid else Color(1,.25,.2)
    fill.material_override.albedo_color=Color(color,.15);outline.material_override.albedo_color=Color(color,.95);figure.material_override.albedo_color=Color(color,.45)
    fill.visible=not committed and company_boxes.is_empty()
    var surface: Object=renderer.surface;var front:=Vector2.from_angle(angle);var side:=front.rotated(PI/2)
    var corners: Array=[]
    for offsets in [Vector2(-1,-1),Vector2(1,-1),Vector2(1,1),Vector2(-1,1)]:corners.append(point+front*offsets.x*u.depth*.5+side*offsets.y*u.width*.5)
    var mesh:=ImmediateMesh.new();mesh.surface_begin(Mesh.PRIMITIVE_TRIANGLES)
    for index in [0,1,2,0,2,3]:mesh.surface_add_vertex(World.ground(corners[index],surface.height_at(corners[index])+.3))
    mesh.surface_end();fill.mesh=mesh
    var lines:=ImmediateMesh.new();lines.surface_begin(Mesh.PRIMITIVE_LINES)
    if company_boxes.is_empty():
        for i in 4:segment(lines,corners[i],corners[(i+1)%4],surface)
    else:
        for index in company_boxes.size():
            var center: Vector2=company_boxes[index]
            var axis:=Vector2.from_angle(company_angles[index])
            var box:=PackedVector2Array()
            for sign in [Vector2(-1,-1),Vector2(1,-1),Vector2(1,1),Vector2(-1,1)]:
                box.append(center+axis*sign.x*company_half_sizes[index].x+axis.rotated(PI/2)*sign.y*company_half_sizes[index].y)
            for i in 4:segment(lines,box[i],box[(i+1)%4],surface)
    var tip: Vector2=point+front*(u.depth*.5+12)
    segment(lines,point,tip,surface);segment(lines,tip,tip-front*5+side*4,surface);segment(lines,tip,tip-front*5-side*4,surface)
    if not slots.is_empty():
        for p in slots:
            var height: float=surface.height_at(p)+.4
            lines.surface_add_vertex(World.ground(p-side*.32,height))
            lines.surface_add_vertex(World.ground(p+side*.32,height))
            lines.surface_add_vertex(World.ground(p-front*.32,height))
            lines.surface_add_vertex(World.ground(p+front*.32,height))
    lines.surface_end();outline.mesh=lines
    figure.visible=u.march_positions.is_empty() and renderer.mesh_cache.has(u.info.archetype)
    if figure.visible:
        var capacity: int=mini(16,u.info.guns) if u.info.category=="artillery" and u.info.guns>0 else 16
        if figure.multimesh==null or figure.multimesh.mesh!=renderer.mesh_cache[u.info.archetype]:
            figure.multimesh=MultiMesh.new();figure.multimesh.transform_format=MultiMesh.TRANSFORM_3D;figure.multimesh.mesh=renderer.mesh_cache[u.info.archetype];figure.multimesh.instance_count=capacity
        var representative_slots: Array=renderer.layout(u,capacity);var basis:=World.facing_basis(angle)
        for i in representative_slots.size():
            var p: Vector2=point+representative_slots[i].rotated(angle)
            figure.multimesh.set_instance_transform(i,Transform3D(basis,World.ground(p,surface.height_at(p)+.2)))
func segment(lines: ImmediateMesh,a: Vector2,b: Vector2,surface: Object) -> void:
    var count:=maxi(1,ceili(a.distance_to(b)/5))
    for i in count:
        for t in [float(i)/count,float(i+1)/count]:
            var p:=a.lerp(b,t);lines.surface_add_vertex(World.ground(p,surface.height_at(p)+.4))
