extends Control
## Top-down editor surface. Coordinates stored by the recipe are battlefield metres.

signal pressed_at(point: Vector2)
signal dragged_to(point: Vector2)
signal released(point: Vector2)
signal finish_path
signal hovered_at(point: Vector2)
const COLORS := {
    "hills": Color("#bf9561"), "forests": Color("#609481"),
    "rivers": Color("#5291ac"), "ponds": Color("#5291ac"), "roads": Color("#dcb384"),
    "crossings": Color("#efdcc0"), "buildings": Color("#ddb398"), "wheatFields": Color("#d0b767"),
    "hedgerows": Color("#789d58"), "defences": Color("#bc8266")
}
const LAYERS := ["hills", "forests", "wheatFields", "ponds", "rivers", "roads", "hedgerows", "crossings", "defences", "buildings"]
var terrain: Dictionary
var world_size := Vector2(1000, 600)
var zoom := 1.0
var pan := Vector2.ZERO
var selection := Vector2i(-1, -1)
var draft := PackedVector2Array()
var hover := Vector2.ZERO
var drawing_path := false
var brush_radius := 0.0
var height_preview: ImageTexture
var cursor_on_map := false
var rotate_selection: Callable

func _ready() -> void:
    clip_contents = true
    mouse_filter = Control.MOUSE_FILTER_STOP
    resized.connect(queue_redraw)
    mouse_exited.connect(func():cursor_on_map = false; queue_redraw())

func fit() -> void:
    zoom = 1.0
    pan = Vector2.ZERO
    queue_redraw()

func scale_to_pixels() -> float:
    return maxf(.01, minf((size.x - 26) / world_size.x, (size.y - 26) / world_size.y)) * zoom

func to_screen(p: Vector2) -> Vector2:
    return size * .5 + pan + (p - world_size * .5) * scale_to_pixels()

func to_map(p: Vector2) -> Vector2:
    return (p - size * .5 - pan) / scale_to_pixels() + world_size * .5

static func point(data: Dictionary) -> Vector2:
    return Vector2(data.x, data.y)

static func record(p: Vector2) -> Dictionary:
    return {"x": p.x, "y": p.y}

func features(key: String) -> Array:
    var env: Variant = terrain.get("environment")
    var rows: Variant = terrain.get(key) if key in ["hills", "forests"] else (env.get(key) if env is Dictionary else null)
    return rows if rows is Array else []

static func centre(feature: Dictionary) -> Vector2:
    if feature.has("position"):return point(feature.position)
    if feature.get("points") is Array:
        var sum := Vector2.ZERO
        for p in feature.points:sum += point(p)
        return sum / maxi(1, feature.points.size())
    return point(feature)

func _gui_input(event: InputEvent) -> void:
    if event is InputEventMouseMotion:
        var at := to_map(event.position)
        cursor_on_map = Rect2(Vector2.ZERO, world_size).has_point(at)
        hover = at.clamp(Vector2.ZERO, world_size)
        if cursor_on_map:hovered_at.emit(hover)
        if event.button_mask & MOUSE_BUTTON_MASK_MIDDLE:
            pan += event.relative
        elif event.button_mask & MOUSE_BUTTON_MASK_LEFT:
            dragged_to.emit(at)
        queue_redraw()
    elif event is InputEventMouseButton:
        if event.button_index in [MOUSE_BUTTON_WHEEL_UP, MOUSE_BUTTON_WHEEL_DOWN] and event.pressed:
            var direction := 1 if event.button_index == MOUSE_BUTTON_WHEEL_UP else -1
            if not event.ctrl_pressed and rotate_selection.is_valid() and rotate_selection.call(direction):
                accept_event()
                return
            var at := to_map(event.position)
            zoom = clampf(zoom * (1.2 if event.button_index == MOUSE_BUTTON_WHEEL_UP else 1.0 / 1.2), .75, 12)
            pan += event.position - to_screen(at)
            queue_redraw()
        elif event.button_index == MOUSE_BUTTON_LEFT:
            if event.pressed:
                var at := to_map(event.position)
                if Rect2(Vector2.ZERO, world_size).grow(2 / scale_to_pixels()).has_point(at):
                    pressed_at.emit(at.clamp(Vector2.ZERO, world_size))
            else:
                released.emit(to_map(event.position))
        elif event.button_index == MOUSE_BUTTON_RIGHT and event.pressed:
            finish_path.emit()
        accept_event()

func _draw() -> void:
    draw_rect(Rect2(Vector2.ZERO, size), Color("#172125"))
    var board := Rect2(to_screen(Vector2.ZERO), world_size * scale_to_pixels())
    draw_rect(board, Color("#374a3e"))
    if height_preview != null:draw_texture_rect(height_preview, board, false)
    var spacing := 100.0
    while spacing * scale_to_pixels() < 23:spacing *= 2
    var line_color := Color("#506454")
    for x in range(0, ceili(world_size.x), int(spacing)):
        draw_line(to_screen(Vector2(x, 0)), to_screen(Vector2(x, world_size.y)), line_color)
    for y in range(0, ceili(world_size.y), int(spacing)):
        draw_line(to_screen(Vector2(0, y)), to_screen(Vector2(world_size.x, y)), line_color)
    for x in [.32, .68]:
        draw_dashed_line(to_screen(Vector2(world_size.x * x, 20)), to_screen(Vector2(world_size.x * x, world_size.y - 20)), Color("#9caaa0"), 1, 5)
    draw_rect(board, Color("#7d9183"), false, 1)
    for layer in LAYERS:
        if height_preview != null and layer == "hills":continue
        var rows := features(layer)
        for i in rows.size():
            draw_feature(layer, rows[i], selection == Vector2i(LAYERS.find(layer), i))
    if not draft.is_empty():
        var path := PackedVector2Array()
        for p in draft:
            path.append(to_screen(p))
            draw_circle(to_screen(p), 3, Color.WHITE)
        if drawing_path:path.append(to_screen(hover))
        if path.size() > 1:draw_polyline(path, Color.WHITE, 2, true)
    if brush_radius > 0 and cursor_on_map:
        var radius := brush_radius * scale_to_pixels()
        draw_circle(to_screen(hover), radius, Color(.72, .90, .77, .12))
        draw_arc(to_screen(hover), radius, 0, TAU, 48, Color("#bce0c7"), 1.5, true)

func draw_feature(layer: String, feature: Dictionary, selected: bool) -> void:
    var tint: Color = COLORS[layer]
    if layer == "forests":
        tint = Color("#84a576").lerp(tint.darkened(.22), float(feature.get("density", .8)))
        if feature.get("orchard", false): tint = Color("#8b9b52")
    if selected:tint = tint.lightened(.38)
    var at := to_screen(centre(feature))
    if feature.get("points") is Array:
        var path := PackedVector2Array()
        for p in feature.points:path.append(to_screen(point(p)))
        if layer in ["ponds", "forests", "wheatFields"] and path.size() >= 3:
            if not Geometry2D.triangulate_polygon(path).is_empty():draw_colored_polygon(path, tint)
            var shoreline := path.duplicate()
            shoreline.append(path[0])
            draw_polyline(shoreline, tint, 2, true)
        elif path.size() > 1:
            for i in range(1, path.size()):
                var widths: Variant = feature.get("widths")
                var metres: float = feature.get("width",4) if not widths is Array else (widths[i - 1] + widths[i]) * .5
                draw_line(path[i - 1], path[i], tint, maxf(2, metres * scale_to_pixels()), true)
        if selected:
            for p in path:draw_circle(p, 4, Color.WHITE)
        return
    if layer in ["hills", "forests"]:
        var shape := Vector2(feature.radius_x, feature.radius_y) * scale_to_pixels()
        var steps := 3 if layer == "hills" else 1
        if layer == "hills" and feature.height < 0:tint = Color("#82aeb0")
        for ring in range(steps, 0, -1):
            var outline := PackedVector2Array()
            for i in 41:
                outline.append(at + Vector2.from_angle(i * TAU / 40) * shape * (1.0 if steps == 1 else ring * .65))
            draw_colored_polygon(outline.slice(0,40), Color(tint, .18 if steps > 1 else .36))
            draw_polyline(outline, Color(tint, .68), 1.0, true)
    else:
        var half_width: float = feature.get("width", 8) * scale_to_pixels() * .5
        var half_length: float = feature.get("length", feature.get("depth", 2)) * scale_to_pixels() * .5
        var outline := PackedVector2Array()
        for p in [Vector2(-half_length,-half_width), Vector2(half_length,-half_width), Vector2(half_length,half_width), Vector2(-half_length,half_width)]:
            outline.append(at + p.rotated(feature.get("facing", 0)))
        draw_colored_polygon(outline, Color(tint, .70))
        outline.append(outline[0])
        draw_polyline(outline, tint, 1.2, true)
    draw_circle(at, 4.5 if selected else 2.8, Color.WHITE if selected else tint)
