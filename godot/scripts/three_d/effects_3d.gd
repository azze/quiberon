extends Node3D
const World = preload("res://scripts/three_d/world_3d.gd")
const Kit = preload("res://scripts/three_d/mesh_kit.gd")
const Fan = preload("res://scripts/canister_fan.gd")
var debug_enabled: bool=false
var selected_id: int=-1
var debug_view:=MeshInstance3D.new()
var debug_mesh:=ImmediateMesh.new()
var surface: Object
var balls: MultiMeshInstance3D
var pellets: MultiMeshInstance3D
var smoke: MultiMeshInstance3D
var halos := MeshInstance3D.new()
var halo_mesh := ImmediateMesh.new()
var ball_count: int = 0
var pellet_count: int = 0
var smoke_count: int = 0
func _ready() -> void:
    var sphere := SphereMesh.new();sphere.radius=.25;sphere.height=.5;sphere.radial_segments=8;sphere.rings=4
    balls=Kit.batch(sphere,256,Kit.material(true),true);add_child(balls)
    pellets=Kit.batch(sphere,Fan.COUNT*12,Kit.material(true,true),true)
    pellets.cast_shadow=GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
    add_child(pellets)
    var puff := SphereMesh.new();puff.radius=1;puff.height=2;puff.radial_segments=8;puff.rings=4
    smoke=Kit.batch(puff,512,Kit.material(true,true),true);smoke.cast_shadow=GeometryInstance3D.SHADOW_CASTING_SETTING_OFF;add_child(smoke)
    debug_view.mesh=debug_mesh;debug_view.material_override=Kit.material(true,true);add_child(debug_view)
    halos.mesh=halo_mesh;halos.material_override=Kit.material(true,true);add_child(halos)

func draw_canister(shot: Object, front: float) -> void:
    if front<=0 or shot.canister_range<=0:return
    var progress: float=front/shot.canister_range
    var fade := 1.0-smoothstep(.72,1.0,progress)
    var glow := Color("#ffcf83").lerp(Color("#e1ded1"),smoothstep(.05,.48,progress))
    # Short burst of powder smoke along each barrel, behind the faster pellets.
    var expansion := minf(1.0,front/45.0)
    if expansion<1.0:
        for i in range(3):
            if smoke_count>=smoke.multimesh.instance_count/2:break
            var point: Vector2=shot.muzzle+shot.velocity.normalized()*(i+1)*expansion*3
            var at := World.ground(point,surface.height_at(point)+1.2+expansion)
            var size := Vector3(1,.75,1)*(.35+expansion*(1.9+i*.4))
            var color := Color(1,.76,.35,.85).lerp(Color(.88,.85,.77,.0),sqrt(expansion))
            smoke.multimesh.set_instance_transform(smoke_count,Transform3D(Basis.from_scale(size),at))
            smoke.multimesh.set_instance_color(smoke_count,color.srgb_to_linear())
            smoke_count+=1
    for i in range(Fan.COUNT):
        var pos := Fan.particle(shot,i,front)
        var point := World.horizontal(pos)
        var ray: Vector2=point-shot.muzzle
        if ray.is_zero_approx():continue
        var length := minf(ray.length(),1.1+.32*(i%4))
        var heading := Vector3(ray.x,0,ray.y).normalized()
        var basis := Basis.looking_at(heading)*Basis.from_scale(Vector3(.29,.29,length*2))
        pos.y+=surface.height_at(point)
        # End the streak at the particle. Nothing visibly leads the hit front.
        pellets.multimesh.set_instance_transform(pellet_count,Transform3D(basis,pos-heading*length*.5))
        glow.a=fade*(.55+.14*(i%4))
        pellets.multimesh.set_instance_color(pellet_count,glow.srgb_to_linear())
        pellet_count+=1

func display(a: Object,b: Object,alpha: float,time: float,events: Array) -> void:
    if surface==null:return
    ball_count=0;smoke_count=0;pellet_count=0
    if a.shots.size()>balls.multimesh.instance_count:balls.multimesh.instance_count=a.shots.size()
    var shots := Fan.visible_shots(a,b,alpha)
    var needed := 0
    for p in shots:
        if p.type=="canister":needed+=Fan.COUNT
    if needed>pellets.multimesh.instance_count:pellets.multimesh.instance_count=needed
    for p in shots:
        if p.type=="canister":
            draw_canister(p,Fan.distance(p,a,b.shots.get(p.id),alpha))
            continue
        var at := World.projectile(p,b.shots.get(p.id),alpha)
        var basis := Basis.IDENTITY
        var color := Color("#ffb87a") if p.type=="shell" else Color("#e4b85f")
        if p.type=="rocket" and p.velocity.length_squared()>0:
            var heading := Vector3(p.velocity.x,0,p.velocity.y).normalized()
            var side := Vector3(-heading.z,0,heading.x)
            basis=Basis.looking_at(heading)*Basis.from_scale(Vector3(.85,.85,4))
            color=Color("#ff8840")
            for i in range(1,11):
                if smoke_count>=smoke.multimesh.instance_count/2:break
                var phase := time*23-i*.75
                var trail := at-heading*i*1.35+(side*cos(phase)+Vector3.UP*sin(phase))*.65
                var fade := 1-i/11.0
                smoke.multimesh.set_instance_transform(smoke_count,Transform3D(Basis.IDENTITY.scaled(Vector3.ONE*(.2+i*.05)),trail))
                smoke.multimesh.set_instance_color(smoke_count,Color(.9,.68,.39,fade*.55).srgb_to_linear())
                smoke_count+=1
        balls.multimesh.set_instance_transform(ball_count,Transform3D(basis,at))
        balls.multimesh.set_instance_color(ball_count,color.srgb_to_linear());ball_count+=1
    balls.multimesh.visible_instance_count=ball_count
    pellets.multimesh.visible_instance_count=pellet_count
    halo_mesh.clear_surfaces();var rings: Array=[]
    for event in events:
        var age: float=time-event.time
        if not event.has_position or age<0 or age>event.duration:continue
        var fade := 1-age/maxf(.01,event.duration)
        if event.kind in ["air_rifle_volley","volley","artillery_fire","impact","charge_impact","projectile_bounce","projectile_hit","rocket_burst","shell_burst","projectile_building","projectile_tree","friendly_fire"]:
            var count := 7 if event.kind in ["volley","artillery_fire"] else 1
            var air_rifle: bool=event.kind=="air_rifle_volley"
            if air_rifle:count=3
            for i in range(count):
                if smoke_count>=smoke.multimesh.instance_count:break
                var pos: Vector2=event.position+Vector2.from_angle(event.facing+PI/2)*(float(i)/maxi(1,count-1)-.5)*event.width
                pos+=Vector2.from_angle(event.facing)*age*2
                var at := World.ground(pos,surface.height_at(pos)+1.3+age*.8)
                var radius := .45+age if air_rifle else 1.2+age*1.5
                smoke.multimesh.set_instance_transform(smoke_count,Transform3D(Basis.IDENTITY.scaled(Vector3.ONE*radius),at))
                var color := Color(.85,.85,.77,fade*.35)
                if air_rifle:color.a*=.65
                elif age<.12:color=Color(1,.79,.32,.8)
                smoke.multimesh.set_instance_color(smoke_count,color.srgb_to_linear());smoke_count+=1
        if event.kind in ["charge_start","charge_impact","rout","rally","impact","melee_enter","destroyed","charge_repulsed","breakthrough","line_pierced","pursuit_start","projectile_bounce","projectile_hit","rocket_burst","shell_burst","friendly_fire"]:rings.append({"event":event,"age":age,"fade":fade})
    smoke.multimesh.visible_instance_count=smoke_count
    if not rings.is_empty():
        halo_mesh.surface_begin(Mesh.PRIMITIVE_LINES)
        for item in rings:
            var color := Color(1,.73,.3,item.fade)
            if item.event.kind=="rout":color=Color(.95,.35,.8,item.fade)
            if item.event.kind=="rally":color=Color(.3,1,.6,item.fade)
            var radius: float=6+item.age*8
            if item.event.kind=="rocket_burst":radius=lerpf(3,33,1-item.fade)
            if item.event.kind=="shell_burst":radius=lerpf(3,18,1-item.fade)
            for i in range(32):
                for j in [i,i+1]:
                    var p: Vector2=item.event.position+Vector2.from_angle(j*TAU/32)*radius
                    halo_mesh.surface_set_color(color.srgb_to_linear());halo_mesh.surface_add_vertex(World.ground(p,surface.height_at(p)+.4))
        halo_mesh.surface_end()

    debug_mesh.clear_surfaces()
    if debug_enabled and (not a.shots.is_empty() or a.units.has(selected_id)):
        debug_mesh.surface_begin(Mesh.PRIMITIVE_LINES)
        for shot in a.shots.values():
            var previous:=World.ground(shot.position,shot.height)
            for i in range(1,11):
                var t:=i*.05
                # Local trajectory tangent, not an authoritative future collision.
                var point: Vector2=shot.position+shot.velocity*t
                var next:=World.ground(point,shot.height)
                debug_mesh.surface_set_color(Color(1,.3,.1));debug_mesh.surface_add_vertex(previous);debug_mesh.surface_add_vertex(next);previous=next
        var u: Object=a.units.get(selected_id)
        if u!=null:
            var radius: float=125 if u.info.archetype=="royal_grenadiers" else u.weapon_range
            for i in range(64):
                for j in [i,i+1]:
                    var point: Vector2=u.position+Vector2.from_angle(j*TAU/64)*radius
                    debug_mesh.surface_set_color(Color(.3,1,.6));debug_mesh.surface_add_vertex(World.ground(point,surface.height_at(point)+.5))
            if a.units.has(u.target):
                for point in [u.position,a.units[u.target].position]:
                    debug_mesh.surface_set_color(Color(1,.8,.2));debug_mesh.surface_add_vertex(World.ground(point,surface.height_at(point)+2))
            for angle in [-.65,.65]:
                for point in [u.position,u.position+Vector2.from_angle(u.facing+angle)*u.weapon_range]:
                    debug_mesh.surface_set_color(Color(1,.6,.4));debug_mesh.surface_add_vertex(World.ground(point,surface.height_at(point)+.6))
        debug_mesh.surface_end()
