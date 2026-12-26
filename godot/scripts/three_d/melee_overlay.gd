extends RefCounted
## F4 in live and native replay. Keep the simulation's stable identities through
## losses, interpolation and seeks. Fetch diagnostics once per selected frame.
const World = preload("res://scripts/three_d/world_3d.gd")
# Matches FighterActivity in FlexibleMarch.Inspection.cs.
const ACTIVITIES := ["Idle / other", "Fighting", "Closing", "Searching", "Blocked", "Reforming", "Pursuing", "Turning"]
const DOTS := [Color("#99a7ae"), Color("#50f777"), Color("#ffde53"), Color("#50baff"),
        Color("#ff5042"), Color("#ffffff"), Color("#d28aff"), Color("#ffab65")]
const INK := Color("#0e1920")
const TEXT := Color("#edf2ec")
const MUTED := Color("#a3b8c2")
const GOLD := Color("#ffd67e")
var font: Font = ThemeDB.fallback_font
var show_ids := true
var show_links := false
var pinned := -1
var highlighted := -1
var inspected_frame: Object
var regiment := -1
var details: Dictionary = {}
var activity := PackedByteArray()
var pixels: Dictionary = {}
var latest := -1

func inspect(renderer: Object, backend: Object) -> void:
    var id: int = renderer.selected if backend != null else -1
    if id < 0 and regiment < 0: return
    if inspected_frame == renderer.following and regiment == id: return
    if id != regiment: pinned = -1
    regiment = id
    inspected_frame = renderer.following if id >= 0 else null
    pixels.clear()
    activity.clear()
    details = {}
    latest = -1
    highlighted = -1
    if id < 0: return
    details = backend.GetFighterDetails(id)
    var recent_tick := -1
    var capacity := 0
    for model: int in details:
        capacity = maxi(capacity, model + 1)
        var row: Dictionary = details[model]
        if row.has("last") and row.last.tick > recent_tick:
            latest = model
            recent_tick = row.last.tick
    activity.resize(capacity)
    for model: int in details: activity[model] = details[model].activity
    if not details.has(pinned): pinned = -1

func nearest(pixel: Vector2) -> int:
    var best := 12.0 * 12.0
    var result := -1
    for id: int in pixels:
        var d := pixel.distance_squared_to(pixels[id])
        if d < best:
            best = d
            result = id
    return result

func pin_at(pixel: Vector2) -> bool:
    var id := nearest(pixel)
    if id < 0: return false
    pinned = id if pinned != id else -1
    return true

# Cache projected points for one draw only. The camera can move while paused.
func project_models(renderer: Object, camera: Camera3D, u: Object, visible: Rect2) -> Dictionary:
    var result := {}
    if u == null or not u.observed or not u.active or not renderer.poses.has(u.info.id): return result
    var next: Object = renderer.following.units.get(u.info.id)
    if next == null or not next.observed or not next.active: return result
    var crew: bool = not u.crew_positions.is_empty()
    var ids: PackedInt32Array = u.crew_identities if crew else u.march_identities
    var points: PackedVector2Array = u.crew_positions if crew else u.march_positions
    var new_ids: PackedInt32Array = next.crew_identities if crew else next.march_identities
    var new_points: PackedVector2Array = next.crew_positions if crew else next.march_positions
    var height := 3.4 if u.info.category == "cavalry" or (crew and u.info.weapon_id == "rocket") else 2.4
    var j := 0
    for i in ids.size():
        while j < new_ids.size() and new_ids[j] < ids[i]: j += 1
        if j >= new_ids.size() or new_ids[j] != ids[i]: continue
        var p := points[i].lerp(new_points[j], renderer.alpha)
        var head := World.ground(p, renderer.surface.height_at(p) + height)
        if camera.is_position_behind(head): continue
        var point := camera.unproject_position(head)
        if visible.has_point(point): result[ids[i]] = point
    return result

func draw(canvas: Control, renderer: Object, camera: Camera3D, u: Object) -> void:
    var visible := Rect2(Vector2.ZERO, canvas.size)
    pixels = project_models(renderer, camera, u, visible)
    highlighted = pinned if pinned >= 0 else nearest(canvas.get_local_mouse_position())
    if not details.has(highlighted): highlighted = latest
    var enemies := {}
    for id: int in pixels:
        if not details.has(id) or (not show_links and id != highlighted): continue
        var row: Dictionary = details[id]
        if not row.has("regiment"): continue
        if not enemies.has(row.regiment):
            enemies[row.regiment] = project_models(renderer, camera, renderer.current.units.get(row.regiment), visible)
        if not enemies[row.regiment].has(row.model): continue
        var target: Vector2 = enemies[row.regiment][row.model]
        var color := GOLD if id == highlighted else Color(DOTS[row.activity], .58)
        canvas.draw_line(pixels[id], target, color, 2 if id == highlighted else 1, true)
        if id == highlighted: canvas.draw_arc(target, 6, 0, TAU, 18, GOLD, 2, true)
    var labels: Array[Rect2] = []
    if pixels.has(highlighted): labels.append(label_rect(pixels[highlighted], highlighted))
    for id: int in pixels:
        if not details.has(id): continue
        var pixel: Vector2 = pixels[id]
        canvas.draw_circle(pixel, 4, INK)
        canvas.draw_circle(pixel, 3, DOTS[activity[id]])
        if not show_ids or id == highlighted: continue
        var box := label_rect(pixel, id)
        if overlaps(labels, box): continue
        labels.append(box)
        draw_label(canvas, box, id, TEXT)
    if pixels.has(highlighted):
        canvas.draw_arc(pixels[highlighted], 6, 0, TAU, 18, GOLD, 2, true)
        draw_label(canvas, labels[0], highlighted, GOLD)
    draw_panel(canvas, u)

func label_rect(point: Vector2, id: int) -> Rect2:
    var width := 6 + str(id).length() * 8
    return Rect2((point - Vector2(width * .5, 23)).round(), Vector2(width, 17))

func overlaps(labels: Array[Rect2], box: Rect2) -> bool:
    for label in labels:
        if label.intersects(box): return true
    return false

func draw_label(canvas: Control, box: Rect2, id: int, color: Color) -> void:
    canvas.draw_rect(box, Color(INK, .90))
    canvas.draw_string(font, box.position + Vector2(0, 13), str(id), HORIZONTAL_ALIGNMENT_CENTER, box.size.x, 12, color)

func line(canvas: Control, y: int, text: String, color: Color = TEXT, x: int = 22, size: int = 14) -> void:
    canvas.draw_string(font, Vector2(x, y), text, HORIZONTAL_ALIGNMENT_LEFT, 275 - x, size, color)

func draw_panel(canvas: Control, u: Object) -> void:
    var selected := details.has(highlighted)
    var row: Dictionary = details.get(highlighted, {})
    var last: Dictionary = row.get("last", {})
    var duel: Dictionary = row.get("duel", last.get("duel", {}))
    var height := 354 if selected else 163
    var compact := canvas.size.y < 620
    if not duel.is_empty(): height = 464 if compact else 608
    canvas.draw_rect(Rect2(10, 10, 276, height), Color(INK, .94))
    line(canvas, 33, "F4    Melee    ·    Regiment #%d" % regiment if regiment >= 0 else "F4    Select a regiment", GOLD)
    var counts := PackedInt32Array()
    counts.resize(ACTIVITIES.size())
    for state in activity: counts[state] += 1
    # Sparse model IDs leave holes in the activity array after casualties.
    counts[0] -= activity.size() - details.size()
    for i in counts.size():
        var x := 22 + (i / 4) * 132
        var y := 55 + (i % 4) * 19
        canvas.draw_circle(Vector2(x + 4, y - 5), 3, DOTS[i])
        line(canvas, y, ACTIVITIES[i], TEXT, x + 13, 13)
        canvas.draw_string(font, Vector2(x + 93, y), str(counts[i]), HORIZONTAL_ALIGNMENT_RIGHT, 25, 13, DOTS[i])
    line(canvas, 138, "F2  IDs %s       F3  All links %s" % ["on" if show_ids else "off", "on" if show_links else "off"], MUTED)
    line(canvas, 158, "Hover a dot  ·  Click to pin / unpin", MUTED, 22, 13)
    if not selected or u == null: return
    var mounted: bool = u.info.category == "cavalry"
    var role := "Crew" if not u.crew_positions.is_empty() else "Rider" if mounted else "Soldier"
    var tag := "Pinned" if pinned >= 0 else "Latest" if highlighted == latest else "Hover"
    var group := ""
    if row.company >= 0: group = "  ·  %s %d" % ["Sq" if mounted else "Co", row.company + 1]
    line(canvas, 187, "%s #%d%s  ·  %s" % [role, highlighted, group, tag], GOLD, 22, 15)
    line(canvas, 209, "%.2f m/s  ·  %s" % [row.speed, row.motion], DOTS[row.activity])
    var target := "No current opponent"
    if row.has("regiment"):
        target = "%s  #%d / %d" % ["Duel" if row.rank else "Approach", row.regiment, row.model]
        if row.rank: target += "  ·  Attacker %d" % row.rank
    line(canvas, 231, target)
    canvas.draw_line(Vector2(22, 245), Vector2(274, 245), Color("#41535a"))
    if not duel.is_empty():
        draw_duel(canvas, duel, row, compact)
    if not row.has("last"):
        line(canvas, 270, "No resolved attack yet", MUTED)
        if row.activity == 1: line(canvas, 294, "Exchange pending", DOTS[1])
        return
    var a: Dictionary = row.last
    line(canvas, 268, "LAST ATTACK    ·    Tick %d" % a.tick, MUTED, 22, 13)
    line(canvas, 289, "%s  →  #%d / %d" % [a.kind, a.regiment, a.model])
    var rank := "  ·  Attacker %d" % a.rank if a.rank else ""
    line(canvas, 312, "Kill chance  %.2f%%%s" % [100 * a.chance, rank], GOLD)
    line(canvas, 333, "%s  %.2f%%" % ["Group roll" if a.grouped else "Roll", 100 * a.roll])
    var result: String = a.outcome
    if a.start > 0.0:
        result += "  ·  Hit on %.2f–%.2f%%" % [100 * a.start, 100 * (a.start + a.chance)]
    line(canvas, 354, result, DOTS[1] if a.outcome == "Kill" else TEXT)

const SKILL_LABELS := ["Base skill", "Cohesion", "Fatigue", "Morale", "Facing", "Outnumbered",
        "Terrain", "Commander", "Pursuit", "Effective skill"]

func draw_duel(canvas: Control, duel: Dictionary, row: Dictionary, compact: bool) -> void:
    canvas.draw_line(Vector2(22, 366), Vector2(274, 366), Color("#41535a"))
    var current := row.has("duel")
    line(canvas, 385, "CURRENT" if current else "LAST DUEL", MUTED, 22, 13)
    line(canvas, 385, "Self", MUTED, 169, 13)
    line(canvas, 385, "Enemy", MUTED, 222, 13)
    var own: PackedFloat64Array = duel["self"]
    var foe: PackedFloat64Array = duel.enemy
    var y := 404
    for i in SKILL_LABELS.size():
        if compact and i > 0 and i < 9: continue
        var color := GOLD if i == 9 else TEXT
        line(canvas, y, SKILL_LABELS[i], color, 22, 13)
        line(canvas, y, "%.1f" % (own[i]+0.0), color, 169, 13)
        line(canvas, y, "%.1f" % (foe[i]+0.0), color, 222, 13)
        y += 18
    line(canvas, y+2, "Kill chance", GOLD, 22, 13)
    line(canvas, y+2, "%.2f%%" % (100 * duel.chance), GOLD, 169, 13)
    line(canvas, y+2, "%.2f%%" % (100 * duel.counter) if duel.mutual else "—", GOLD, 222, 13)
    var kind := "Shared duel" if duel.mutual else "One-sided attack"
    if current: kind += "  ·  Next in %.1f s" % row.seconds
    line(canvas, y+23, kind, MUTED, 22, 13)
