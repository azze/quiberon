extends Node3D
const Frame = preload("res://scripts/battle_frame.gd")
const World = preload("res://scripts/three_d/world_3d.gd")
const Kit = preload("res://scripts/three_d/mesh_kit.gd")
const FlatWorld = preload("res://scripts/world_coordinates.gd")
const MeleeFigures = preload("res://scripts/three_d/melee_figures.gd")
const Falls = preload("res://scripts/three_d/falling_figures.gd")
var melee := MeleeFigures.new()
var surface: Object
var settings: Resource
var current: Frame
var following: Frame
var alpha: float = 0.0
var selected: int = -1
var army_colors: Dictionary = {}
var visuals: Dictionary = {}
var mesh_cache: Dictionary = {}
var layout_cache: Dictionary = {}
var poses: Dictionary = {}
var profiles: Dictionary = JSON.parse_string(FileAccess.get_file_as_string("res://resources/unit_visuals.json"))
var material: StandardMaterial3D = Kit.material()
var outlines := MeshInstance3D.new()
var lines := ImmediateMesh.new()
var line_material: StandardMaterial3D = Kit.material(true,true)
var visible_figures: int = 0
var active_count: int = 0
var update_ms: float = 0
var last_time: float = -INF
var last_lod: bool = false
var last_selected: int = -2

func _ready() -> void:
    outlines.mesh=lines;outlines.material_override=line_material;outlines.cast_shadow=GeometryInstance3D.SHADOW_CASTING_SETTING_OFF;add_child(outlines)

func configure(value: Object, config: Resource, colors: Dictionary) -> void:
    surface=value;settings=config;army_colors=colors
    reset_falls()
    for visual in visuals.values():remove_child(visual.root);visual.root.queue_free()
    visuals.clear();poses.clear();layout_cache.clear();invalidate()

func uniform_key(u: Frame.UnitState) -> String:
    return "%s:%s" % [u.info.archetype if u.info.visual_profile.is_empty() else u.info.visual_profile,u.info.faction]

func create_visual(u: Frame.UnitState) -> Dictionary:
    var battery := not u.crew_positions.is_empty()
    var equipment: String=u.info.archetype if u.info.visual_profile.is_empty() else u.info.visual_profile
    var uniform: String=uniform_key(u)
    var key: String="transport" if u.transport else uniform
    if battery: key += ":gun"
    var profile := Kit.uniform_profile(profiles,equipment,u.info.category,u.info.faction)
    if not mesh_cache.has(key):mesh_cache[key]=Kit.wagon() if u.transport else Kit.figure(profile,u.info.category,not battery)
    var maximum: int = maxi(1,settings.figures_per_regiment)
    if u.info.category=="artillery":maximum=maxi(1,u.info.guns if u.info.guns>0 else 4)
    if not u.march_positions.is_empty():maximum=mini(maximum,u.march_positions.size()) if u.shared_march and settings.cap_shared_march else u.march_positions.size()
    if battery: maximum = maxi(1,u.info.guns)
    if uses_full_strength(u):maximum=maxi(1,u.info.maximum)
    var node := Node3D.new();add_child(node)
    var figures := Kit.batch(mesh_cache[key],maximum,material)
    figures.cast_shadow=GeometryInstance3D.SHADOW_CASTING_SETTING_ON if settings.shadows else GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
    node.add_child(figures)
    var result := {"root":node,"figures":figures,"capacity":maximum,"visible_count":maximum}
    if battery:
        var crew_key: String = uniform + ":crew"
        if not mesh_cache.has(crew_key): mesh_cache[crew_key] = Kit.artillery_crew(profile)
        var crew := Kit.batch(mesh_cache[crew_key],u.info.maximum,material)
        crew.cast_shadow = figures.cast_shadow
        node.add_child(crew)
        result["crew"] = crew
    visuals[u.info.id]=result;return result

# One small batch per uniform. Staff replace ordinary figures, even in a
# sampled view. The soldier index still selects the live pose and identity.
func create_staff(visual: Dictionary, u: Frame.UnitState) -> void:
    var equipment := u.info.archetype if u.info.visual_profile.is_empty() else u.info.visual_profile
    var profile := Kit.uniform_profile(profiles,equipment,u.info.category,u.info.faction)
    var staff := {}
    var number := u.info.name.get_slice(" ",u.info.name.count(" "))
    if not number.is_valid_int():
        number = str(u.info.id+1)
    for rank in range(Frame.Post.CAPTAIN,Frame.Post.BUGLER+1):
        if Frame.uniform_post(rank) != rank:
            continue
        var key := "%s:post:%d" % [uniform_key(u),rank]
        if rank == Frame.Post.BATTALION_ENSIGN:
            key += ":" + number
        if not mesh_cache.has(key):
            mesh_cache[key]=Kit.company_figure(profile,rank,u.info.faction,number)
        var batch := Kit.batch(mesh_cache[key],12 if rank==Frame.Post.REAR_SERGEANT else 4,material)
        batch.cast_shadow=visual.figures.cast_shadow
        batch.multimesh.visible_instance_count=0
        visual.root.add_child(batch)
        staff[rank]={"figures":batch,"count":0}
    visual["staff"]=staff

func uses_full_strength(u: Frame.UnitState) -> bool:
    return u.full_strength_models and not settings.cap_shared_march and not u.transport and u.info.category!="artillery"

func layout(u: Frame.UnitState, capacity: int) -> Array:
    var key := "%s/%s/%s/%s" % [u.formation,u.width,u.depth,capacity]
    if layout_cache.has(key):return layout_cache[key]
    var columns := clampi(int(round(sqrt(capacity*u.width/maxf(1,u.depth)))),1,capacity)
    var rows := int(ceil(float(capacity)/columns))
    var points: Array=[]
    for row in range(rows):
        for col in range(columns):
            var x := (float(row)+.5)/rows-.5;var z := (float(col)+.5)/columns-.5
            var point:=Vector2(x*u.depth*.85,z*u.width*.88)
            if u.formation=="skirmish":point+=Vector2(sin(col*2.17+row)*.9,cos(row*2.41+col)*1.3)
            points.append(point)
    # Stable centre-out order: casualties hide outer slots without repacking.
    points.sort_custom(func(a,b):return a.length_squared()<b.length_squared())
    points.resize(capacity);layout_cache[key]=points;return points

func reset_falls() -> void:
    for visual in visuals.values():
        visual.erase("melee_poses")
        clear_falls(visual)
        for group in visual.get("staff",{}).values():
            clear_falls(group)
    current = null
    invalidate()

func clear_falls(group: Dictionary) -> void:
    if group.has("falls"):
        group.falls.hide()
        group.falls.queue_free()
        group.erase("falls")

func casualty_batch(visual: Dictionary, figures: MultiMeshInstance3D) -> Falls:
    if not visual.has("falls"):
        var batch := Falls.new()
        batch.configure(figures.multimesh.mesh, material)
        add_child(batch)
        visual["falls"] = batch
    return visual.falls

func record_losses(old: Frame.UnitState, u: Frame.UnitState, visual: Dictionary, time: float) -> void:
    if old == null or not old.observed or u.withdrawn or u.transport or old.strength <= u.strength: return
    var crew := visual.has("crew")
    if u.info.category == "artillery" and not crew: return
    var ids := old.crew_identities if crew else old.march_identities
    var figures: MultiMeshInstance3D = visual.crew if crew else visual.figures
    if not ids.is_empty():
        var survivors := u.crew_identities if crew else u.march_identities
        if survivors.is_empty() and u.strength > 0: return
        var points := old.crew_positions if crew else old.march_positions
        var headings := old.crew_facings if crew else old.march_facings
        var poses_by_id: Dictionary = visual.get("melee_poses", {})
        var cursor := 0
        var count := mini(ids.size(), figures.multimesh.instance_count)
        for slot in range(count):
            var i := floori(float(slot) * ids.size() / count)
            while cursor < survivors.size() and survivors[cursor] < ids[i]: cursor += 1
            if cursor < survivors.size() and survivors[cursor] == ids[i]: continue
            var point := points[i]
            var heading := headings[i]
            if not crew and poses_by_id.has(ids[i]):
                point = poses_by_id[ids[i]].position
                heading = poses_by_id[ids[i]].heading
            if i<old.march_posts.size() and old.march_posts[i]!=Frame.Post.PRIVATE:
                var group: Dictionary=visual.staff[Frame.uniform_post(old.march_posts[i])]
                casualty_batch(group,group.figures).add_loss(point,heading,ids[i],time,surface)
            else:
                casualty_batch(visual, figures).add_loss(point, heading, ids[i], time, surface)
        return
    # Representative figures in older recordings disappear from the outer slots.
    var capacity: int = visual.capacity
    var before := ceili(float(capacity) * old.strength / maxi(1, old.info.maximum))
    var after := ceili(float(capacity) * u.strength / maxi(1, u.info.maximum))
    if after >= before: return
    var slots := layout(old, capacity)
    for i in range(after, mini(before, capacity)):
        var point: Vector2 = old.position + slots[i].rotated(old.facing)
        casualty_batch(visual, figures).add_loss(point, old.facing, i, time, surface)

func invalidate() -> void:last_time = -INF

func display(a: Frame,b: Frame,t: float,time: float,span: float) -> void:
    var lod: bool=span>settings.figure_lod_span
    if a==current and b==following and t==alpha and time==last_time and lod==last_lod and selected==last_selected:
        update_ms=0;return
    var motion_dt := clampf(time-last_time,0,.2) if is_finite(last_time) else 0.0
    last_time=time;last_lod=lod;last_selected=selected
    var prior := current
    if prior != null and (a.time < prior.time or a.time - prior.time > 1.0):
        reset_falls()
        prior = null
    var start := Time.get_ticks_usec();current=a;following=b;alpha=t;poses.clear();visible_figures=0;active_count=0
    melee.begin(motion_dt)
    var melee_groups: Array[Dictionary] = []
    for visual in visuals.values():
        visual.root.visible=false
        if visual.has("falls"): visual.falls.visible=false
        if visual.has("staff"):
            for group in visual.staff.values():
                if group.has("falls"): group.falls.visible=false
    for u in a.units.values():
        if not u.observed:continue
        var next: Variant=b.units.get(u.info.id)
        var pos := World.point_between(u,next,t);var facing := World.angle_between(u,next,t)
        var height: float=surface.height_at(pos)
        poses[u.info.id]={"position":pos,"facing":facing,"world":World.ground(pos,height)}
        var visual: Dictionary=visuals.get(u.info.id,{})
        if visual.is_empty():visual=create_visual(u)
        if not u.march_posts.is_empty() and not visual.has("staff"): create_staff(visual,u)
        var detailed: bool=span<=settings.figure_lod_span or u.info.id==selected
        if detailed and prior != null and a.time > prior.time:
            record_losses(prior.units.get(u.info.id),u,visual,a.time)
        if visual.has("falls"):
            visual.falls.visible=detailed
            visual.falls.advance(time,detailed)
        if visual.has("staff"):
            for group in visual.staff.values():
                group.count=0
                group.figures.multimesh.visible_instance_count=0
                if group.has("falls"):
                    group.falls.visible=detailed
                    group.falls.advance(time,detailed)
        visual.root.visible=u.active
        if not u.active or not u.observed:visual.visible_count=0;continue
        active_count+=1
        visual.root.position=World.ground(pos,height);visual.root.rotation.y=World.yaw(facing)
        var standard_capacity: int=mini(visual.capacity,maxi(1,settings.figures_per_regiment)) if u.info.category!="artillery" else visual.capacity
        if uses_full_strength(u):standard_capacity=visual.capacity
        var count := clampi(int(ceil(float(standard_capacity)*u.strength/maxi(1,u.info.maximum))),0,standard_capacity)
        if uses_full_strength(u):count=mini(visual.capacity,u.strength)
        if not u.march_positions.is_empty():count=mini(visual.capacity,u.march_positions.size())
        if visual.has("crew"): count = mini(u.guns, u.march_positions.size())
        visual.visible_count=count
        visual.figures.multimesh.visible_instance_count=count if detailed else 0
        if visual.has("crew"):
            visual.crew.multimesh.visible_instance_count = u.crew_positions.size() if detailed else 0
            if detailed:
                display_battery_crew(visual, u, next, t, pos, height, facing)
                visible_figures += u.crew_positions.size()
        if not detailed:continue
        visible_figures+=count
        var opponent: Frame.UnitState=a.units.get(u.target)
        var marching: bool = not u.march_positions.is_empty()
        var fighting: bool = (u.full_strength_models or marching) and u.info.category != "artillery" and not u.transport \
            and u.state != "routing" and u.combat_state == "melee" \
            and opponent != null and opponent.active and opponent.observed
        if fighting and marching and not opponent.march_positions.is_empty() and ( \
                (u.local_melee and opponent.local_melee) or \
                (u.info.category == "infantry" and opponent.info.category == "infantry")):
            visual.erase("melee_poses")
            display_march(visual,u,next,t,pos,height,facing)
            continue
        var previous: Dictionary=visual.get("melee_poses", {})
        if marching and (not u.march_posts.is_empty() or not fighting and previous.is_empty()):
            display_march(visual,u,next,t,pos,height,facing)
            continue

        var slots := layout(u,standard_capacity)
        var disorder: float=(1-u.cohesion/100.0)*settings.figure_disorder_metres+(1.2 if u.state=="routing" else 0.0)
        if u.info.category=="cavalry":disorder*=.35
        var next_indices := surviving_model_indices(u, next)
        var contact := Vector2.ZERO
        var tangent := Vector2.ZERO
        var enemy_front := 0.0
        var enemy_left := 0.0
        var enemy_right := 0.0
        if fighting:
            var enemy_next: Frame.UnitState=b.units.get(opponent.info.id)
            var enemy_pos := World.point_between(opponent,enemy_next,t)
            var enemy_facing := World.angle_between(opponent,enemy_next,t)
            contact = MeleeFigures.contact_direction(pos, enemy_pos, enemy_facing, opponent.depth, opponent.width)
            tangent = Vector2(-contact.y, contact.x)
            if opponent.march_positions.is_empty():
                var forward := Vector2.from_angle(enemy_facing)
                enemy_front = enemy_pos.dot(contact) - (absf(forward.dot(contact)) * opponent.depth \
                    + absf(forward.cross(contact)) * opponent.width) * .45
                var half_frontage := (absf(forward.dot(tangent)) * opponent.depth \
                    + absf(forward.cross(tangent)) * opponent.width) * .45
                enemy_left = enemy_pos.dot(tangent) - half_frontage
                enemy_right = enemy_pos.dot(tangent) + half_frontage
            else:
                enemy_front = INF
                enemy_left = INF
                enemy_right = -INF
                for point in opponent.march_positions:
                    enemy_front = minf(enemy_front, point.dot(contact))
                    enemy_left = minf(enemy_left, point.dot(tangent))
                    enemy_right = maxf(enemy_right, point.dot(tangent))
                var translation := enemy_pos - opponent.position
                enemy_front += translation.dot(contact)
                enemy_left += translation.dot(tangent)
                enemy_right += translation.dot(tangent)
        var use_melee := fighting or not previous.is_empty()
        var bases := PackedVector2Array()
        var headings := PackedFloat32Array()
        var identities := PackedInt32Array()
        var front := -INF
        for i in range(count):
            var point: Vector2
            var heading := facing
            var identity := i
            if marching:
                var index := floori(float(i)*u.march_positions.size()/count)
                point=u.march_positions[index]
                heading=u.march_facings[index]
                identity=u.march_identities[index] if u.march_identities.size() == u.march_positions.size() else index
                var next_index := matching_model(u, next, index, next_indices)
                if next_index >= 0:
                    point=point.lerp(next.march_positions[next_index],t)
                    heading=lerp_angle(heading,next.march_facings[next_index],t)
            else:
                var local: Vector2=slots[i]
                local+=Vector2(sin(i*13.7+u.info.id*2.1+time*.4),cos(i*8.3+u.info.id+time*.3))*disorder
                local=local.clamp(Vector2(-u.depth*.47,-u.width*.47),Vector2(u.depth*.47,u.width*.47))
                point=pos+local.rotated(facing)
            if use_melee:
                bases.append(point)
                headings.append(heading)
                identities.append(identity)
                front = maxf(front, point.dot(contact))
            else:
                draw_figure(visual.figures, i, point, heading, pos, height, facing)
        if use_melee:
            var group: Array[MeleeFigures.Pose] = []
            var cache: Dictionary = {}
            var spacing := 1.20 if u.info.category == "cavalry" else .85
            for i in range(count):
                var identity := identities[i]
                var across := bases[i].dot(tangent)
                var flank_gap := absf(across - clampf(across, enemy_left, enemy_right))
                var pose := melee.place(previous.get(identity), bases[i], headings[i], spacing, contact,
                    enemy_front - front, front - bases[i].dot(contact) + flank_gap, time, identity + u.info.id * 257)
                group.append(pose)
                if fighting or pose.offset.length_squared() > .0001 or absf(angle_difference(headings[i], pose.heading)) > .01:
                    cache[identity] = pose
            visual["melee_poses"] = cache
            melee_groups.append({"visual": visual, "poses": group, "position": pos, "height": height, "facing": facing})
    melee.separate()
    for group in melee_groups:
        for i in range(group.poses.size()):
            var pose: MeleeFigures.Pose = group.poses[i]
            draw_figure(group.visual.figures, i, pose.position, pose.heading, group.position, group.height, group.facing)
    draw_outlines(span)
    update_ms=(Time.get_ticks_usec()-start)/1000.0

func surviving_model_indices(u: Frame.UnitState, next: Frame.UnitState) -> Dictionary:
    var indices: Dictionary = {}
    if next != null and u.march_positions.size() != next.march_positions.size():
        for i in range(next.march_identities.size()):
            indices[next.march_identities[i]] = i
    return indices

func matching_model(u: Frame.UnitState, next: Frame.UnitState, index: int, indices: Dictionary) -> int:
    if next == null: return -1
    if next.march_positions.size() == u.march_positions.size(): return index
    if index < u.march_identities.size(): return indices.get(u.march_identities[index], -1)
    return -1

func draw_figure(figures: MultiMeshInstance3D, slot: int, point: Vector2, heading: float,
        pos: Vector2, height: float, facing: float) -> void:
    var local := (point-pos).rotated(-facing)
    var ground: float=surface.height_at(point)-height
    figures.multimesh.set_instance_transform(slot,
        Transform3D(World.facing_basis(heading-facing),Vector3(local.x,ground,local.y)))

func display_march(visual: Dictionary,u: Frame.UnitState,next: Frame.UnitState,t: float,pos: Vector2,height: float,facing: float) -> void:
    var next_indices := surviving_model_indices(u, next)
    var regulars := 0
    for slot in range(visual.visible_count):
        var i := floori(float(slot)*u.march_positions.size()/visual.visible_count)
        var point: Vector2=u.march_positions[i]
        var heading: float=u.march_facings[i]
        var next_index := matching_model(u, next, i, next_indices)
        if next_index >= 0:
            point=point.lerp(next.march_positions[next_index],t)
            heading=lerp_angle(heading,next.march_facings[next_index],t)
        if i<u.march_posts.size() and u.march_posts[i]!=Frame.Post.PRIVATE:
            var group: Dictionary=visual.staff[Frame.uniform_post(u.march_posts[i])]
            draw_figure(group.figures,group.count,point,heading,pos,height,facing)
            group.count+=1
        else:
            draw_figure(visual.figures,regulars,point,heading,pos,height,facing)
            regulars+=1
    if visual.has("staff"):
        visual.figures.multimesh.visible_instance_count=regulars
        for group in visual.staff.values():
            group.figures.multimesh.visible_instance_count=group.count

func display_battery_crew(visual: Dictionary, u: Frame.UnitState, next: Frame.UnitState, t: float,
        pos: Vector2, height: float, facing: float) -> void:
    var next_slot := 0
    for i in range(u.crew_positions.size()):
        var point: Vector2 = u.crew_positions[i]
        var heading: float = u.crew_facings[i]
        if next != null:
            # Crew identities remain sorted as casualties leave the list.
            var identity: int = u.crew_identities[i]
            while next_slot < next.crew_identities.size() and next.crew_identities[next_slot] < identity:
                next_slot += 1
            if next_slot < next.crew_identities.size() and next.crew_identities[next_slot] == identity:
                point = point.lerp(next.crew_positions[next_slot], t)
                heading = lerp_angle(heading, next.crew_facings[next_slot], t)
        draw_figure(visual.crew, i, point, heading, pos, height, facing)

func ground_position(uid: int) -> Variant:
    if current==null or not current.units.has(uid) or not current.units[uid].active or not poses.has(uid):return null
    return poses[uid].world

func pick(point: Vector3) -> int:
    if current==null:return -1
    var ground := World.horizontal(point)
    var keys := current.units.keys();keys.reverse()
    for uid in keys:
        var u: Frame.UnitState=current.units[uid]
        if not u.active or not u.observed or not poses.has(uid):continue
        for crew_position in u.crew_positions:
            if ground.distance_squared_to(crew_position) < 2.25: return uid
        if not u.march_positions.is_empty():
            var next: Frame.UnitState=following.units.get(uid)
            var count: int = u.march_positions.size() if u.crew_positions.is_empty() else u.guns
            for i in range(count):
                var soldier: Vector2=u.march_positions[i]
                if next!=null and next.march_positions.size()==u.march_positions.size():
                    soldier=soldier.lerp(next.march_positions[i],alpha)
                if ground.distance_squared_to(soldier)<6.25:return uid
        elif FlatWorld.contains(ground,poses[uid].position,poses[uid].facing,u.width,u.depth):return uid
    return -1

func line(a: Vector2,b: Vector2,color: Color) -> void:
    # Subdivide long formation edges so their line follows the same mesh surface.
    var pieces := maxi(1,int(ceil(a.distance_to(b)/8)))
    for i in range(pieces):
        for p in [a.lerp(b,float(i)/pieces),a.lerp(b,float(i+1)/pieces)]:
            lines.surface_set_color(color.srgb_to_linear());lines.surface_add_vertex(World.ground(p,surface.height_at(p)+.12))

func draw_outlines(span: float) -> void:
    lines.clear_surfaces()
    if current==null or poses.is_empty() or active_count==0:return
    var drawing:=false
    for u in current.units.values():
        if not u.active or not u.observed:continue
        var next: Frame.UnitState=following.units.get(u.info.id)
        if u.dispersed_riders() or (next!=null and next.dispersed_riders()):continue
        if u.companies.is_empty():
            if not u.march_footprint_clear or (next!=null and (next.march_target!=null or not next.march_footprint_clear)):continue
        elif not u.companies.any(func(c):return c.formed):continue
        if not drawing:
            lines.surface_begin(Mesh.PRIMITIVE_LINES)
            drawing=true
        var pose: Dictionary=poses[u.info.id]
        var color: Color=Color("#ffe286") if selected==u.info.id else army_colors.get(u.info.army,Color.WHITE)
        color.a=1 if selected==u.info.id else .65
        if not u.companies.is_empty():
            for c in u.companies:
                if not c.formed:continue
                var box:=FlatWorld.footprint(c.centre,c.facing,c.width,c.depth)
                for i in 4:line(box[i],box[i+1],color)
                line(c.position,c.position+Vector2.from_angle(c.facing)*6,color)
            continue
        var corners := FlatWorld.footprint(pose.position,pose.facing,u.width,u.depth)
        for i in range(4):line(corners[i],corners[i+1],color)
        var forward := Vector2.from_angle(pose.facing)
        var tip: Vector2=pose.position+forward*(u.depth/2+8)
        line(pose.position,tip,color);line(tip,tip-forward.rotated(.65)*5,color);line(tip,tip-forward.rotated(-.65)*5,color)
    if drawing:lines.surface_end()
