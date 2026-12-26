class_name RegimentView
extends Node2D
## One batched visual node. Decorative dots are not independent entities.
const Frame = preload("res://scripts/battle_frame.gd")
const World = preload("res://scripts/world_coordinates.gd")
const StatusIcons = preload("res://scripts/unit_status_icons.gd")
const Fan = preload("res://scripts/canister_fan.gd")
var current: Frame
var following: Frame
var fraction: float = 0.0
var events: Array = []
var time: float = 0.0
var selected: int = -1
var shared_march_figure_limit := 0
var zoom: float = 1.0
var army_colors: Dictionary = {}
var last_draw_us: int = 0
var font: Font = ThemeDB.fallback_font

func display(a: Frame, b: Frame, alpha: float, at: float, visible_events: Array) -> void:
    current = a;following = b;fraction = alpha;time = at;events = visible_events
    queue_redraw()

func unit_pose(u: Frame.UnitState) -> Dictionary:
    var next: Variant = following.units.get(u.info.id) if following != null else null
    return {"position": World.position_between(u, next, fraction), "facing": World.facing_between(u, next, fraction)}

func pick(point: Vector2) -> int:
    if current == null:return -1
    # Reverse draw order selects the topmost formation; no input writes to DTOs.
    var units := current.units.values();units.reverse()
    for u in units:
        if not u.observed or not u.active and u.info.id != selected:continue
        var pose := unit_pose(u)
        for crew_position in u.crew_positions:
            if point.distance_squared_to(crew_position) < 2.25: return u.info.id
        if not u.march_positions.is_empty():
            var next: Frame.UnitState=following.units.get(u.info.id) if following!=null else null
            var count: int = u.march_positions.size() if u.crew_positions.is_empty() else u.guns
            for i in range(count):
                var soldier: Vector2=u.march_positions[i]
                if next!=null and next.march_positions.size()==u.march_positions.size():
                    soldier=soldier.lerp(next.march_positions[i],fraction)
                if point.distance_squared_to(soldier)<6.25:return u.info.id
        elif World.contains(point, pose.position, pose.facing, u.width, u.depth):return u.info.id
    return -1

func _draw() -> void:
    var start := Time.get_ticks_usec()
    if current == null:return
    var width := 1.0 / maxf(zoom, 0.05)
    var bounds := get_viewport_rect().grow(120)
    var transform := get_global_transform_with_canvas()
    for u in current.units.values():
        if not u.observed or not u.active and u.info.id != selected:continue
        var pose := unit_pose(u)
        if not bounds.has_point(transform * pose.position):continue
        draw_regiment(u, pose.position, pose.facing, width)
    for p in Fan.visible_shots(current,following,fraction):
        var next: Variant = following.shots.get(p.id) if following != null else null
        if p.type=="canister":
            var front := Fan.distance(p,current,next,fraction)
            var fade := 1.0-smoothstep(.72,1.0,front/p.canister_range)
            for i in range(Fan.COUNT):
                var pos := Fan.particle(p,i,front)
                var tip := Vector2(pos.x,pos.z)
                draw_line(tip.move_toward(p.muzzle,1.5),tip,Color(1,.88,.63,.72*fade),width)
            continue
        var ground := World.position_between(p, next, fraction)
        var point := World.ball_position(p, next, fraction)
        draw_circle(ground, 2.0 * width, Color(0.04, 0.06, 0.04, 0.7))
        draw_line(ground, point, Color(0.95, 0.77, 0.45, 0.5), width)
        if p.type == "rocket":
            var heading: Vector2 = p.velocity.normalized()
            for i in range(1, 10):
                var trail := point - heading * i * 1.5 + heading.orthogonal() * sin(time * 23 - i * .75) * 2
                draw_circle(trail, width, Color(.9,.68,.39,(1-i/10.0)*.7))
            draw_line(point - heading * 4 * width, point, Color("#ff8840"), 2.5 * width)
        else:
            draw_circle(point, 2.5 * width, Color(1.0, 0.86, 0.46))
    for event in events:
        if not event.has_position:continue
        var age: float = time - event.time
        if age < 0 or age > event.duration:continue
        var fade := 1.0 - age / maxf(0.1, event.duration)
        if event.kind in ["volley", "artillery_fire"]:
            var side := Vector2.from_angle(event.facing + PI / 2.0)
            var forward := Vector2.from_angle(event.facing)
            for i in range(7):
                var point: Vector2 = event.position + side * (float(i) / 6.0 - 0.5) * event.width + forward * age * 5
                draw_circle(point, 3.0 + age * 4.0, Color(0.85, 0.86, 0.79, fade * 0.5))
                if age < 0.16:draw_circle(point, 3.0, Color(1.0, 0.86, 0.35, 0.9))
        elif event.kind == "air_rifle_volley":
            var forward := Vector2.from_angle(event.facing)
            var side := forward.orthogonal()
            for i in range(-1,2):
                draw_circle(event.position + side * float(i) * event.width * .35 + forward * age * 3, 1.5, Color(.82,.85,.77,fade*.5))
        elif event.kind in ["impact", "charge_impact", "charge_start", "rout", "rally", "rocket_burst", "shell_burst"]:
            var color := Color(1.0, 0.73, 0.28, fade)
            if event.kind == "rout":color = Color(0.9, 0.4, 0.85, fade)
            if event.kind == "rally":color = Color(0.35, 1.0, 0.65, fade)
            draw_arc(event.position, 7.0 + age * 12.0, 0, TAU, 24, color, 2.0 * width, true)
    var chosen: Variant = current.units.get(selected)
    if chosen != null and current.units.has(chosen.target):
        var target: Variant = current.units[chosen.target]
        var a: Dictionary = unit_pose(chosen);var b: Dictionary = unit_pose(target)
        draw_dashed_line(a.position, b.position, Color(1.0, 0.9, 0.45), width, 8.0 * width)
        draw_arc(b.position, maxf(target.width, target.depth) * 0.6, 0, TAU, 32, Color(1.0, 0.9, 0.45), 2.0 * width)
    last_draw_us = Time.get_ticks_usec() - start

func draw_regiment(u: Frame.UnitState, point: Vector2, facing: float, pixel: float) -> void:
    var color: Color = army_colors.get(u.info.army, Color.WHITE)
    if u.state == "routing":color = color.darkened(0.35)
    if not u.active:color.a = 0.3
    var corners := World.footprint(point, facing, u.width, u.depth)
    var next: Frame.UnitState=following.units.get(u.info.id) if following!=null else null
    if u.march_positions.is_empty():
        draw_colored_polygon(PackedVector2Array([corners[0], corners[1], corners[2], corners[3]]), Color(color, 0.75))
    else:
        var count: int=u.march_positions.size() if u.crew_positions.is_empty() else u.guns
        if u.shared_march and shared_march_figure_limit>0:count=mini(count,shared_march_figure_limit)
        for slot in range(count):
            var i:=floori(float(slot)*u.march_positions.size()/count)
            var soldier: Vector2=u.march_positions[i]
            if next!=null and next.march_positions.size()==u.march_positions.size():
                soldier=soldier.lerp(next.march_positions[i],fraction)
            if i<u.march_posts.size() and u.march_posts[i]!=Frame.Post.PRIVATE:
                draw_circle(soldier,2.4*pixel,Color("#302c29"))
                draw_circle(soldier,1.9*pixel,Frame.SASHES[u.march_posts[i]])
            else:
                draw_circle(soldier,1.8*pixel,color.lightened(.25))
        var next_crew := 0
        for i in range(u.crew_positions.size()):
            var position := u.crew_positions[i]
            if next != null:
                var identity: int = u.crew_identities[i]
                while next_crew < next.crew_identities.size() and next.crew_identities[next_crew] < identity:
                    next_crew += 1
                if next_crew < next.crew_identities.size() and next.crew_identities[next_crew] == identity:
                    position = position.lerp(next.crew_positions[next_crew], fraction)
            draw_circle(position, .8 * pixel, color.lightened(.25))
    for c in u.companies:
        if c.formed:
            draw_polyline(World.footprint(c.centre,c.facing,c.width,c.depth),Color("#ffe286") if u.info.id==selected else color,pixel,true)
    var show_footprint: bool=u.companies.is_empty() and u.march_footprint_clear and (next==null or (next.march_target==null and next.march_footprint_clear))
    if show_footprint:
        draw_polyline(corners, Color(0.05, 0.08, 0.07), 3.0 * pixel, true)
        draw_polyline(corners, Color(1.0, 0.93, 0.55) if u.info.id == selected else color.lightened(0.35), (2.5 if u.info.id == selected else 1.0) * pixel, true)
    var forward := Vector2.from_angle(facing)
    var side := Vector2.from_angle(facing + PI / 2.0)
    var tip := point + forward * (u.depth / 2.0 + 10.0)
    if show_footprint:
        draw_line(point, tip, u.info.accent, 2.0 * pixel, true)
        draw_polyline(PackedVector2Array([tip - forward * 5 + side * 4, tip, tip - forward * 5 - side * 4]), u.info.accent, 1.5 * pixel, true)
    if u.formation == "skirmish" and u.march_positions.is_empty():
        for row in range(2):
            for col in range(7):
                var dot := point + side * (float(col) / 6.0 - 0.5) * u.width * 0.85 + forward * (float(row) - 0.5) * u.depth * 0.65
                draw_circle(dot, 1.7 * pixel, u.info.accent)
    if u.info.category == "cavalry":
        draw_polyline(PackedVector2Array([point - side * 8 - forward * 4, point + forward * 5, point + side * 8 - forward * 4]), u.info.accent, 2.0 * pixel)
    if u.info.category == "artillery":
        draw_line(point - forward * 5, point + forward * 10, u.info.accent, 4.0 * pixel)
        draw_circle(point + side * 5, 2.5 * pixel, u.info.accent)
        draw_circle(point - side * 5, 2.5 * pixel, u.info.accent)
    var label := str(u.info.id) + ":" + u.info.symbol
    var label_at := point - Vector2(0, u.width / 2.0 + 9.0 * pixel)
    # Constant font raster size; compensate in the draw transform rather than
    # creating a new oversized glyph atlas at every camera zoom.
    draw_set_transform(label_at, 0.0, Vector2.ONE * pixel)
    draw_string_outline(font, Vector2.ZERO, label, HORIZONTAL_ALIGNMENT_LEFT, -1, 13, 3, Color(0.06, 0.08, 0.07))
    draw_string(font, Vector2.ZERO, label, HORIZONTAL_ALIGNMENT_LEFT, -1, 13, Color(0.97, 0.95, 0.81))
    draw_set_transform(Vector2.ZERO, 0.0, Vector2.ONE)
    StatusIcons.draw(self, font, label_at - Vector2(0, 23 * pixel), u.status_flags, pixel)
    var bar := point + Vector2(-14 * pixel, u.width / 2.0 + 5 * pixel)
    draw_rect(Rect2(bar, Vector2(28 * pixel, 3 * pixel)), Color(0.08, 0.10, 0.08))
    draw_rect(Rect2(bar, Vector2(28 * pixel * u.morale / 100.0, 3 * pixel)), Color(0.4, 0.85, 0.4))
    if u.charge_state in ["charging", "pursuit"]:
        draw_line(tip, tip + forward * 14, Color(1.0, 0.7, 0.2), 3 * pixel, true)
