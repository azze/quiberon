extends PanelContainer
## Edits a private draft and commits only after native terrain validation.

signal terrain_applied(terrain: Dictionary)
const Canvas = preload("res://scripts/map_designer/terrain_canvas.gd")
const HeightBrush = preload("res://scripts/map_designer/heightmap_brush.gd")
const TOOLS := [
    ["Select / Move", "", {}],
    ["Hill / Hollow", "hills", {"radius_x": 95, "radius_y": 80, "height": 14, "compact": true}],
    ["Dense forest", "forests", {"radius_x": 70, "radius_y": 55, "density": .9}],
    ["Main road", "roads", {"width": 9, "surface": "mainRoad", "name": "Main road"}],
    ["Track", "roads", {"width": 5, "surface": "track", "name": "Track"}],
    ["River", "rivers", {"width": 50, "depth": 2, "waterHeight": -.4, "bankHeight": 1.5, "bankWidth": 32, "smoothBanks": true, "flowSpeed": 1.2, "name": "River"}],
    ["Bridge", "crossings", {"width": 35, "kind": "bridge"}],
    ["Ford", "crossings", {"width": 65, "kind": "ford", "fordDepth": "shallow"}],
    ["Pond perimeter", "ponds", {"waterHeight": .1}],
    ["Farmhouse", "buildings", {"width": 9, "length": 15, "wallHeight": 3.4, "roofHeight": 2.4, "kind": "farmhouse"}],
    ["Barn", "buildings", {"width": 11, "length": 19, "wallHeight": 3.7, "roofHeight": 2.8, "kind": "barn"}],
    ["Cottage", "buildings", {"width": 7, "length": 10, "wallHeight": 3, "roofHeight": 2, "kind": "cottage"}],
    ["Windmill", "buildings", {"width": 9, "length": 9, "wallHeight": 8, "roofHeight": 3, "kind": "windmill"}],
    ["Wheat field", "wheatFields", {"width": 56, "length": 82, "musketExposure": .96}],
    ["Hedgerow", "hedgerows", {"width": 3.5, "height": 1.4, "musketExposure": .94}],
    ["Earthwork", "defences", {"width": 70, "depth": 3, "kind": "earthwork"}],
    ["Barricade", "defences", {"width": 46, "depth": 2, "kind": "barricade"}],
    ["Sparse forest", "forests", {"radius_x": 70, "radius_y": 55, "density": .35}],
    ["Church", "buildings", {"width": 11, "length": 21, "wallHeight": 6, "roofHeight": 9, "kind": "church"}],
    ["Tavern", "buildings", {"width": 11, "length": 17, "wallHeight": 5, "roofHeight": 3.2, "kind": "tavern"}],
    ["Timber house", "buildings", {"width": 7, "length": 12, "wallHeight": 3.6, "roofHeight": 3.1, "kind": "timberhouse"}],
    ["Brick house", "buildings", {"width": 9, "length": 11, "wallHeight": 5.2, "roofHeight": 2.4, "kind": "brickhouse"}],
    ["Orchard", "forests", {"radius_x": 70, "radius_y": 55, "density": .35, "orchard": true}]
]
const OUTLINES := ["ponds", "forests", "wheatFields"]
const PATHS := ["roads", "rivers", "hedgerows"] + OUTLINES
const PEN_PATHS := ["roads", "rivers"]
const MAX_FEATURES := 256
const MAX_PATH_POINTS := 256
const PARAMETERS := {
    "hills": [["radius_x", "Radius X (m)", 1, 2000, 1], ["radius_y", "Radius Y (m)", 1, 2000, 1], ["height", "Rise / depth (m)", -200, 200, .5]],
    "forests": [["radius_x", "Radius X (m)", 1, 2000, 1], ["radius_y", "Radius Y (m)", 1, 2000, 1], ["density", "Density", 0, 1, .05]],
    "roads": [["width", "Width (m)", 1, 300, .5]],
    "rivers": [["width", "Width (m)", 1, 300, 1], ["waterHeight", "Water level (m)", -200, 200, .25],
        ["bankHeight", "Bank rise (m)", 0, 12, .5], ["bankWidth", "Bank width (m)", 8, 100, 1], ["flowSpeed", "Flow speed", 0, 20, .25]],
    "ponds": [["waterHeight", "Water level (m)", -200, 200, .25]],
    "crossings": [["width", "Width (m)", 2, 200, 1], ["length", "Length (m)", 5, 600, 1], ["facing", "Angle (°)", -180, 180, 1]],
    "buildings": [["width", "Width (m)", 2, 75, 1], ["length", "Length (m)", 2, 75, 1], ["facing", "Angle (°)", -180, 180, 1]],
    "wheatFields": [["width", "Width (m)", 2, 300, 1], ["length", "Length (m)", 2, 300, 1], ["facing", "Angle (°)", -180, 180, 1]],
    "hedgerows": [["width", "Width (m)", 1, 12, .5], ["height", "Height (m)", .4, 1.65, .05]],
    "defences": [["width", "Frontage (m)", 2, 500, 1], ["depth", "Depth (m)", .5, 15, .5], ["facing", "Angle (°)", -180, 180, 1]]
}
var canvas: Canvas
const Palette = preload("res://scripts/map_designer/tool_palette.gd")
var palette: Palette
var selected_tool := 0
var properties: VBoxContainer
var notice: Label
var heading: Label
var finish_button: Button
var delete_button: Button
var undo_button: Button
var redo_button: Button
var backend: Object
var recipe: Dictionary
var terrain: Dictionary
var undo_stack: Array[Dictionary] = []
var redo_stack: Array[Dictionary] = []
var selected_layer := ""
var selected_index := -1
var drag_vertex := -1
var drag_start: Variant
var drag_original: Dictionary
var drag_changed := false
var next_id := 0
var steepness: SpinBox
var stroke_origin: Variant
var last_stamp := Vector2.ZERO
var stroke_changed := false
var hill_index := -1
var hill_start_height := 0.0
var height_toggle: CheckButton
var height_controls: VBoxContainer
var height_operation: OptionButton
var height_diameter: SpinBox
var height_strength: SpinBox
var height_readout: Label
var height_brush := HeightBrush.new()
var height_dirty := false
var height_undo_start: Dictionary
var map_files: FileDialog
var campaign_maps: OptionButton
var discard_map: ConfirmationDialog
var pending_map := ""
var pending_filename := ""
var saved_terrain: Dictionary


const Preview = preload("res://scripts/map_designer/map_preview.gd")
var preview: Preview
var preview_toggle: CheckButton
var preview_hash: Variant

func _ready() -> void:
    hide()
    set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
    var background := StyleBoxFlat.new()
    background.bg_color = Color("#172520")
    background.set_content_margin_all(16)
    add_theme_stylebox_override("panel", background)
    var layout := VBoxContainer.new()
    add_child(layout)
    var navigation := HBoxContainer.new()
    layout.add_child(navigation)
    button(navigation, "← Custom Battle", hide)
    var title_label := Label.new()
    title_label.text = "Battlefield Designer"
    title_label.add_theme_font_size_override("font_size", 28)
    navigation.add_child(title_label)
    var bar := HBoxContainer.new()
    layout.add_child(bar)
    finish_button = button(bar, "Finish path", commit_path)
    undo_button = button(bar, "Undo", undo)
    redo_button = button(bar, "Redo", redo)
    button(bar, "Fit map", func():canvas.fit())
    height_toggle = CheckButton.new()
    height_toggle.text = "Heightmap layer"
    height_toggle.toggled.connect(toggle_heightmap)
    bar.add_child(height_toggle)
    preview_toggle = CheckButton.new()
    preview_toggle.text = "3D preview"
    bar.add_child(preview_toggle)
    preview_toggle.toggled.connect(toggle_preview)
    var files_row := HBoxContainer.new()
    layout.add_child(files_row)
    button(files_row, "Load map…", func():show_map_files(false))
    button(files_row, "Save map…", func():show_map_files(true))
    campaign_maps = OptionButton.new()
    files_row.add_child(campaign_maps)
    campaign_maps.add_item("Open campaign map…")
    campaign_maps.item_selected.connect(open_campaign_map)
    map_files = FileDialog.new()
    map_files.access = FileDialog.ACCESS_FILESYSTEM
    map_files.filters = PackedStringArray(["*.json ; Quiberon map"])
    add_child(map_files)
    map_files.file_selected.connect(func(path):
        if map_files.file_mode == FileDialog.FILE_MODE_SAVE_FILE:save_map(path)
        else:load_map(path))
    discard_map = ConfirmationDialog.new()
    discard_map.title = "Replace current draft?"
    discard_map.dialog_text = "The current map has unsaved edits."
    discard_map.ok_button_text = "Discard edits and open map"
    discard_map.confirmed.connect(func():read_map(pending_map, pending_filename))
    add_child(discard_map)
    var content := HBoxContainer.new()
    content.size_flags_vertical = Control.SIZE_EXPAND_FILL
    content.custom_minimum_size = Vector2(525, 255)
    layout.add_child(content)
    palette = Palette.new()
    content.add_child(palette)
    palette.configure(TOOLS)
    palette.tool_selected.connect(select_tool)
    canvas = Canvas.new()
    canvas.size_flags_horizontal = Control.SIZE_EXPAND_FILL
    canvas.pressed_at.connect(place_or_select)
    canvas.dragged_to.connect(drag_tool)
    canvas.released.connect(end_tool)
    canvas.finish_path.connect(commit_path)
    canvas.hovered_at.connect(update_height_readout)
    canvas.rotate_selection = rotate_selection
    content.add_child(canvas)
    preview = Preview.new()
    preview.hide()
    content.add_child(preview)
    var refresh := Timer.new()
    refresh.wait_time = .4
    refresh.autostart = true
    refresh.timeout.connect(refresh_preview)
    add_child(refresh)
    var sidebar := ScrollContainer.new()
    sidebar.custom_minimum_size.x = 180
    sidebar.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
    content.add_child(sidebar)
    var side := VBoxContainer.new()
    side.size_flags_horizontal = Control.SIZE_EXPAND_FILL
    sidebar.add_child(side)
    steepness = tool_setting(side, "Steepness (×)", .5, 3, 1, .1)
    heading = Label.new()
    heading.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
    side.add_child(heading)
    height_controls = VBoxContainer.new()
    side.add_child(height_controls)
    height_operation = OptionButton.new()
    for operation in ["Raise", "Lower", "Smooth"]:height_operation.add_item(operation)
    height_controls.add_child(height_operation)
    height_diameter = tool_setting(height_controls, "Brush diameter (m)", 45, 900, 180, 5)
    height_diameter.value_changed.connect(func(diameter):canvas.brush_radius = diameter * .5; canvas.queue_redraw())
    height_strength = tool_setting(height_controls, "Strength", 1, 16, 5, 1)
    height_readout = Label.new()
    height_controls.add_child(height_readout)
    var height_legend := Label.new()
    height_legend.text = "Blue: low · Tan: high"
    height_controls.add_child(height_legend)
    height_controls.hide()
    properties = VBoxContainer.new()
    side.add_child(properties)
    delete_button = button(side, "Delete feature", delete_selection)
    var bottom := HBoxContainer.new()
    layout.add_child(bottom)
    notice = Label.new()
    notice.size_flags_horizontal = Control.SIZE_EXPAND_FILL
    notice.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
    bottom.add_child(notice)
    button(bottom, "Cancel", hide)
    button(bottom, "Use map", apply_map)
    set_process(false)

func button(parent: Control, label: String, action: Callable) -> Button:
    var node := Button.new()
    node.text = label
    node.pressed.connect(action)
    parent.add_child(node)
    return node

func tool_setting(parent: Control, label: String, minimum: float, maximum: float, start_value: float, step: float) -> SpinBox:
    var row := VBoxContainer.new()
    parent.add_child(row)
    var caption := Label.new()
    caption.text = label
    row.add_child(caption)
    var number := SpinBox.new()
    number.min_value = minimum
    number.max_value = maximum
    number.step = step
    number.value = start_value
    row.add_child(number)
    return number

static func normalize_version(data: Variant) -> void:
    if data is Dictionary and data.get("environment") is Dictionary:
        data.environment.version = int(data.environment.get("version", 1))
    if data is Dictionary and data.get("heightLayer") is Dictionary:
        var values: Array = data.heightLayer.offsets
        for i in values.size():values[i] = int(values[i])

func start(native: Object, json: String) -> void:
    backend = native
    if campaign_maps.item_count == 1:
        for entry in backend.GetCampaignMapChoices():
            campaign_maps.add_item(entry.title)
            campaign_maps.set_item_metadata(campaign_maps.item_count - 1, entry.id)
    campaign_maps.select(0)
    read_map(json, "battlefield.json")
    show()
    canvas.fit.call_deferred()

func read_map(json: String, filename: String) -> void:
    recipe = JSON.parse_string(json)
    terrain = recipe.terrain.duplicate(true)
    preview_hash = null
    saved_terrain = terrain.duplicate(true)
    map_files.current_file = filename
    canvas.terrain = terrain
    canvas.world_size = Vector2(recipe.width, recipe.height)
    canvas.fit()
    height_toggle.set_pressed_no_signal(false)
    palette.set_available(true)
    canvas.height_preview = null
    set_process(false)
    select_tool(0)
    undo_stack.clear()
    redo_stack.clear()
    next_id = 0
    cancel_draft()
    select_feature("", -1)

func replace_with(json: String, filename: String) -> void:
    if json.is_empty():
        notice.text = backend.SetupError
    elif terrain != saved_terrain or not canvas.draft.is_empty():
        pending_map = json
        pending_filename = filename
        discard_map.popup_centered()
    else:
        read_map(json, filename)

func show_map_files(saving: bool) -> void:
    map_files.file_mode = FileDialog.FILE_MODE_SAVE_FILE if saving else FileDialog.FILE_MODE_OPEN_FILE
    map_files.popup_centered_ratio(.8)

func open_campaign_map(index: int) -> void:
    if index == 0:return
    var id: String = campaign_maps.get_item_metadata(index)
    campaign_maps.select(0)
    replace_with(backend.GetCampaignMapDraft(id), id + ".json")

func load_map(path: String) -> void:
    var file := FileAccess.open(path, FileAccess.READ)
    if file == null:
        notice.text = "Cannot open map: " + error_string(FileAccess.get_open_error())
        return
    if file.get_length() > 1000000:
        notice.text = "Map file exceeds 1 MB."
        return
    replace_with(backend.ImportMapDocument(file.get_as_text()), path.get_file())

func save_map(path: String) -> void:
    var draft := validated_draft()
    if draft.is_empty():return
    var json: String = backend.ExportMapDocument(draft)
    if json.is_empty():
        notice.text = backend.SetupError
        return
    var file := FileAccess.open(path + ".tmp", FileAccess.WRITE)
    if file == null:
        notice.text = "Cannot write map: " + error_string(FileAccess.get_open_error())
        return
    file.store_string(json + "\n")
    file.close()
    var error := DirAccess.rename_absolute(path + ".tmp", path)
    if error != OK:
        DirAccess.remove_absolute(path + ".tmp")
        notice.text = "Map save failed: " + error_string(error)
        return
    saved_terrain = terrain.duplicate(true)
    notice.text = "Map saved to " + path

func rows(layer: String) -> Array:
    var owner := terrain
    if not layer in ["hills", "forests"]:
        if not terrain.get("environment") is Dictionary:terrain.environment = {"version": 1}
        owner = terrain.environment
    if not owner.get(layer) is Array:owner[layer] = []
    return owner[layer]

func allocate_id(layer: String) -> String:
    while true:
        next_id += 1
        var id := "editor-%s-%d" % [layer.to_lower(), next_id]
        if canvas.features(layer).all(func(feature):return feature.get("id") != id):return id
    return ""

func select_tool(index: int) -> void:
    selected_tool = index
    palette.select(index)
    cancel_draft()
    refresh_selection()

func place_or_select(point: Vector2) -> void:
    if height_toggle.button_pressed:
        stroke_origin = point
        stroke_changed = false
        last_stamp = point
        height_undo_start = terrain.duplicate(true)
        paint_height(point)
        return
    var layer: String = TOOLS[selected_tool][1]
    if layer == "":
        pick(point)
        return
    stroke_origin = point
    stroke_changed = false
    if layer in PATHS:
        append_path_point(point, .5)
        canvas.hover = point
        refresh_canvas()
        return
    if layer == "hills":
        begin_hill(point)
        return
    var feature: Dictionary = TOOLS[selected_tool][2].duplicate(true)
    if layer == "crossings":
        if not snap_crossing(feature, point):
            notice.text = "Click on a river to place a crossing."
            return
    else:
        feature.position = Canvas.record(point)
        feature.facing = 0.0
    add_feature(layer, feature)

func drag_tool(point: Vector2) -> void:
    if height_toggle.button_pressed:
        if stroke_origin != null:extend_height_stroke(point.clamp(Vector2.ZERO, canvas.world_size))
        return
    var layer: String = TOOLS[selected_tool][1]
    if layer.is_empty():
        move_selection(point.clamp(Vector2.ZERO, canvas.world_size))
        return
    if stroke_origin == null:return
    var bounded := point.clamp(Vector2.ZERO, canvas.world_size)
    if layer == "hills":
        sculpt_hill(point)
    elif layer in PEN_PATHS:
        var origin: Vector2 = stroke_origin
        if not stroke_changed and origin.distance_to(bounded) * canvas.scale_to_pixels() < 5:return
        stroke_changed = true
        append_path_point(bounded, maxf(2, 4 / canvas.scale_to_pixels()))
        refresh_canvas()

func end_tool(point: Vector2) -> void:
    if stroke_origin != null:
        drag_tool(point)
        var layer: String = TOOLS[selected_tool][1]
        if height_toggle.button_pressed:
            height_undo_start = {}
        elif layer in PEN_PATHS and stroke_changed:
            append_path_point(point.clamp(Vector2.ZERO, canvas.world_size), .5)
            commit_path()
        elif layer == "hills" and stroke_changed:
            select_feature("hills", hill_index)
    stroke_origin = null
    drag_start = null

func toggle_heightmap(enabled: bool) -> void:
    cancel_draft()
    palette.set_available(not enabled)
    select_feature("", -1)
    if enabled:
        refresh_heightmap()
    else:
        canvas.height_preview = null
        canvas.queue_redraw()
    set_process(enabled)

func refresh_heightmap() -> void:
    height_brush.load_map(terrain, canvas.world_size)
    height_dirty = true
    update_height_readout(canvas.hover)

func _process(_delta: float) -> void:
    if not height_dirty:return
    var preview := height_brush.image()
    if canvas.height_preview == null:
        canvas.height_preview = ImageTexture.create_from_image(preview)
    else:
        canvas.height_preview.update(preview)
    height_dirty = false
    canvas.queue_redraw()

func paint_height(point: Vector2) -> void:
    if not height_brush.paint(point, height_diameter.value * .5, height_strength.value, height_operation.selected):return
    if not stroke_changed:
        save_undo(height_undo_start)
        terrain.heightLayer = {"offsets": height_brush.offsets}
        stroke_changed = true
    height_dirty = true
    update_height_readout(point)

func extend_height_stroke(point: Vector2) -> void:
    var spacing := maxf(6, height_diameter.value * .16)
    var distance := last_stamp.distance_to(point)
    if distance < spacing:return
    var direction := last_stamp.direction_to(point)
    for _i in int(distance / spacing):
        last_stamp += direction * spacing
        paint_height(last_stamp)

func update_height_readout(point: Vector2) -> void:
    if height_toggle.button_pressed and height_brush.step.x > 0:
        height_readout.text = "Ground: %.1f m" % height_brush.sample(point)

func begin_hill(point: Vector2) -> void:
    hill_index = -1
    hill_start_height = 0.0
    var closest := 9.0 / canvas.scale_to_pixels()
    var hills := canvas.features("hills")
    for i in hills.size():
        var distance := point.distance_to(Canvas.centre(hills[i]))
        if distance >= closest:continue
        closest = distance
        hill_index = i
        hill_start_height = hills[i].height
    select_feature("hills" if hill_index >= 0 else "", hill_index)

func sculpt_hill(point: Vector2) -> void:
    var origin: Vector2 = stroke_origin
    var pixels := (origin.y - point.y) * canvas.scale_to_pixels()
    if not stroke_changed and absf(pixels) < 3:return
    if not stroke_changed:
        if hill_index < 0 and canvas.features("hills").size() >= MAX_FEATURES:
            notice.text = "This map has reached the 256 hill and hollow limit."
            return
        checkpoint()
        stroke_changed = true
        if hill_index < 0:
            var shape: Dictionary = TOOLS[selected_tool][2].duplicate(true)
            shape.merge(Canvas.record(origin))
            shape.radius_x /= steepness.value
            shape.radius_y /= steepness.value
            var hills := rows("hills")
            hill_index = hills.size()
            hills.append(shape)
    var height := clampf(snappedf(hill_start_height + pixels * .48, .5), -200, 200)
    rows("hills")[hill_index].height = height
    canvas.selection = Vector2i(Canvas.LAYERS.find("hills"), hill_index)
    notice.text = "Hill or hollow height: %.1f m" % height
    canvas.queue_redraw()

func append_path_point(point: Vector2, separation: float) -> void:
    if canvas.draft.is_empty() or canvas.draft[-1].distance_to(point) > separation:
        canvas.draft.append(point)
    if canvas.draft.size() > MAX_PATH_POINTS * 2:
        canvas.draft = simplify_path(canvas.draft, MAX_PATH_POINTS)

# Retain the endpoints and bends while removing samples on near-straight pen strokes.
func simplify_path(points: PackedVector2Array, limit: int) -> PackedVector2Array:
    var tolerance := clampf(2 / canvas.scale_to_pixels(), 1, 8)
    while true:
        var kept := PackedByteArray()
        kept.resize(points.size())
        kept[0] = 1
        kept[-1] = 1
        var spans: Array[Vector2i] = [Vector2i(0, points.size() - 1)]
        while not spans.is_empty():
            var span: Vector2i = spans.pop_back()
            var worst := tolerance
            var bend := -1
            for i in range(span.x + 1, span.y):
                var nearest := Geometry2D.get_closest_point_to_segment(points[i], points[span.x], points[span.y])
                var error := nearest.distance_to(points[i])
                if error > worst:
                    worst = error
                    bend = i
            if bend < 0:continue
            kept[bend] = 1
            spans.append(Vector2i(span.x, bend))
            spans.append(Vector2i(bend, span.y))
        var result := PackedVector2Array()
        for i in points.size():
            if kept[i]:result.append(points[i])
        if result.size() <= limit:return result
        tolerance *= 1.5
    return points

func snap_crossing(feature: Dictionary, point: Vector2) -> bool:
    var best := INF
    for river in canvas.features("rivers"):
        for i in range(1, river.points.size()):
            var a := Canvas.point(river.points[i - 1])
            var b := Canvas.point(river.points[i])
            var on := Geometry2D.get_closest_point_to_segment(point, a, b)
            var distance := on.distance_to(point)
            var widths: Variant = river.get("widths")
            var width: float = river.width if not widths is Array else lerpf(widths[i - 1], widths[i], a.distance_to(on) / a.distance_to(b))
            if distance >= best or distance > width / 2 + 18:continue
            best = distance
            feature.riverId = river.id
            feature.position = Canvas.record(on)
            feature.facing = wrapf((b - a).angle() + PI / 2, -PI, PI)
            feature.length = width + 40
    return best < INF

func commit_path() -> void:
    if canvas.draft.is_empty():return
    var layer: String = TOOLS[selected_tool][1]
    var minimum := 3 if layer in OUTLINES else 2
    if canvas.draft.size() < minimum:
        notice.text = "Place at least %d points." % minimum
        return
    var feature: Dictionary = TOOLS[selected_tool][2].duplicate(true)
    feature.points = []
    var points := canvas.draft
    if layer in PEN_PATHS and (stroke_changed or points.size() > MAX_PATH_POINTS):
        points = simplify_path(points, MAX_PATH_POINTS)
    for p in points:feature.points.append(Canvas.record(p))
    if layer in OUTLINES:
        if points.size() > 64 or (layer == "ponds" and Geometry2D.convex_hull(points).size() != points.size() + 1) or Geometry2D.triangulate_polygon(points).is_empty():
            notice.text = "Draw 3–64 corners with no crossing edges. Pond outlines must be convex."
            return
        var bounds := Rect2(points[0], Vector2.ZERO)
        for p in points:bounds = bounds.expand(p)
        if layer == "forests":
            feature.merge(Canvas.record(bounds.get_center()))
            feature.radius_x = bounds.size.x * .5
            feature.radius_y = bounds.size.y * .5
        elif layer == "wheatFields":
            feature.position = Canvas.record(bounds.get_center())
            feature.facing = 0.0
    cancel_draft()
    add_feature(layer, feature)

func cancel_draft() -> void:
    canvas.draft.clear()
    stroke_origin = null
    stroke_changed = false
    height_undo_start = {}
    drag_start = null
    refresh_canvas()

func add_feature(layer: String, feature: Dictionary) -> void:
    checkpoint()
    if not layer in ["hills", "forests"]:feature.id = allocate_id(layer)
    var items := rows(layer)
    items.append(feature)
    select_feature(layer, items.size() - 1)

func pick(point: Vector2) -> void:
    var radius := 12.0 / canvas.scale_to_pixels()
    drag_vertex = -1
    if selected_index >= 0:
        var feature: Dictionary = rows(selected_layer)[selected_index]
        if feature.get("points") is Array:
            for i in feature.points.size():
                if point.distance_to(Canvas.point(feature.points[i])) < radius * .65:
                    drag_vertex = i
                    begin_move(point)
                    return
    var closest := radius
    var layer := ""
    var index := -1
    for key in Canvas.LAYERS:
        var items := canvas.features(key)
        for i in items.size():
            var feature: Dictionary = items[i]
            var distance := point.distance_to(Canvas.centre(feature))
            if feature.get("points") is Array:
                if key in OUTLINES:
                    var polygon := PackedVector2Array()
                    for point_data in feature.points:polygon.append(Canvas.point(point_data))
                    if Geometry2D.is_point_in_polygon(point, polygon):distance = minf(distance, radius * .9)
                for j in range(1, feature.points.size()):
                    var a := Canvas.point(feature.points[j - 1])
                    var b := Canvas.point(feature.points[j])
                    distance = minf(distance, point.distance_to(Geometry2D.get_closest_point_to_segment(point, a, b)))
            if distance <= closest:
                closest = distance
                layer = key
                index = i
    select_feature(layer, index)
    if index >= 0:begin_move(point)

func begin_move(point: Vector2) -> void:
    drag_start = point
    drag_changed = false
    drag_original = rows(selected_layer)[selected_index].duplicate(true)

func move_selection(point: Vector2) -> void:
    if drag_start == null or selected_index < 0:return
    var delta: Vector2 = point - drag_start
    if not drag_changed and delta.length() * canvas.scale_to_pixels() < 3:return
    var moved := drag_original.duplicate(true)
    if moved.get("points") is Array:
        for i in moved.points.size():
            if drag_vertex >= 0 and i != drag_vertex:continue
            var next := Canvas.point(moved.points[i]) + delta
            if next != next.clamp(Vector2.ZERO, canvas.world_size):return
            moved.points[i] = Canvas.record(next)
    elif moved.has("position"):
        moved.position = Canvas.record((Canvas.point(moved.position) + delta).clamp(Vector2.ZERO, canvas.world_size))
    else:
        moved.merge(Canvas.record((Canvas.centre(moved) + delta).clamp(Vector2.ZERO, canvas.world_size)), true)
    if not drag_changed:
        checkpoint()
        drag_changed = true
    rows(selected_layer)[selected_index] = moved
    canvas.queue_redraw()

func select_feature(layer: String, index: int) -> void:
    selected_layer = layer
    selected_index = index
    refresh_selection()

func refresh_selection() -> void:
    for old in properties.get_children():
        properties.remove_child(old)
        old.queue_free()
    delete_button.disabled = selected_index < 0
    heading.text = "Elevation brushes" if height_toggle.button_pressed else "No feature selected"
    if selected_index >= 0:
        var feature: Dictionary = rows(selected_layer)[selected_index]
        heading.text = feature.get("name", str(feature.get("kind", selected_layer)).capitalize())
        for spec in PARAMETERS[selected_layer]:
            var line := VBoxContainer.new()
            properties.add_child(line)
            var label := Label.new()
            label.text = spec[1]
            line.add_child(label)
            var value := SpinBox.new()
            value.min_value = spec[2]
            var field: String = spec[0]
            value.max_value = spec[3]
            if field == "radius_x":value.max_value = canvas.world_size.x * 2
            if field == "radius_y":value.max_value = canvas.world_size.y * 2
            value.step = spec[4]
            var initial: float = feature.get(field, 32 if field == "bankWidth" else 0)
            value.value = rad_to_deg(wrapf(initial,-PI,PI)) if field == "facing" else initial
            value.value_changed.connect(func(number):set_parameter(field, number))
            line.add_child(value)
        if selected_layer == "crossings" and feature.get("kind") == "ford":
            var depth_label := Label.new()
            depth_label.text = "Ford depth"
            properties.add_child(depth_label)
            var depth := OptionButton.new()
            depth.add_item("Shallow")
            depth.add_item("Moderate")
            depth.select(0 if feature.get("fordDepth") == "shallow" else 1)
            depth.item_selected.connect(func(index):
                checkpoint()
                rows(selected_layer)[selected_index].fordDepth = "shallow" if index == 0 else "moderate")
            properties.add_child(depth)
    var placing: String = "heightmap" if height_toggle.button_pressed else TOOLS[selected_tool][1]
    height_controls.visible = placing == "heightmap"
    steepness.get_parent().visible = placing == "hills"
    canvas.brush_radius = height_diameter.value * .5 if placing == "heightmap" else 0.0
    match placing:
        "heightmap":notice.text = "Drag to sculpt the ground. Raise and Lower add relief; Smooth softens it."
        "":notice.text = "Drag features or path points. Wheel rotates selected objects. Ctrl + wheel zooms. Middle-drag pans."
        "forests", "wheatFields":notice.text = "Click the corners of an outline, then right-click or Finish path."
        "ponds":notice.text = "Click the corners of a convex outline, then right-click or Finish path."
        "hills":notice.text = "Drag up to raise ground or down to lower it. Steepness sets how wide a new hill or hollow spreads."
        "roads", "rivers":notice.text = "Drag like a pen, or click waypoints and right-click to finish."
        "hedgerows":notice.text = "Click to add points, then right-click or Finish path."
        _:notice.text = "Click the map to place " + str(TOOLS[selected_tool][0]).to_lower() + "."
    canvas.drawing_path = placing in PATHS
    canvas.mouse_default_cursor_shape = Control.CURSOR_ARROW if placing == "" else Control.CURSOR_CROSS
    refresh_canvas()

func rotate_selection(direction: int) -> bool:
    if selected_index < 0 or height_toggle.button_pressed or not canvas.draft.is_empty():
        return false
    var feature: Dictionary = rows(selected_layer)[selected_index]
    if not feature.has("facing") or feature.get("points") is Array:
        return false
    var angle := wrapf(float(feature.facing) + deg_to_rad(15 * direction), -PI, PI)
    set_parameter("facing", rad_to_deg(angle))
    select_feature(selected_layer, selected_index)
    return true

func set_parameter(field: String, number: float) -> void:
    if selected_index < 0:return
    checkpoint()
    var feature: Dictionary = rows(selected_layer)[selected_index]
    feature[field] = deg_to_rad(number) if field == "facing" else number
    if selected_layer == "rivers" and field == "width":feature.widths = null
    canvas.queue_redraw()

func delete_selection() -> void:
    if selected_index < 0:return
    checkpoint()
    var items := rows(selected_layer)
    if selected_layer == "rivers":
        var id: String = items[selected_index].id
        terrain.environment.crossings = canvas.features("crossings").filter(func(c):return c.riverId != id)
    items.remove_at(selected_index)
    select_feature("", -1)

func checkpoint() -> void:
    save_undo(terrain.duplicate(true))

func save_undo(before: Dictionary) -> void:
    undo_stack.append(before)
    if undo_stack.size() > 40:undo_stack.pop_front()
    redo_stack.clear()
    refresh_canvas()

func undo() -> void:
    if undo_stack.is_empty():return
    redo_stack.append(terrain)
    terrain = undo_stack.pop_back()
    restore()

func redo() -> void:
    if redo_stack.is_empty():return
    undo_stack.append(terrain)
    terrain = redo_stack.pop_back()
    restore()

func restore() -> void:
    canvas.terrain = terrain
    cancel_draft()
    select_feature("", -1)
    if height_toggle.button_pressed:refresh_heightmap()

func refresh_canvas() -> void:
    finish_button.disabled = canvas.draft.is_empty()
    undo_button.disabled = undo_stack.is_empty()
    redo_button.disabled = redo_stack.is_empty()
    canvas.selection = Vector2i(Canvas.LAYERS.find(selected_layer), selected_index)
    canvas.queue_redraw()

func toggle_preview(enabled: bool) -> void:
    preview.visible = enabled
    if enabled:
        preview_hash = null
        refresh_preview()

func refresh_preview() -> void:
    if not visible or not preview.visible or stroke_origin != null or drag_start != null:return
    var revision := terrain.hash()
    if revision == preview_hash:return
    normalize_version(terrain)
    preview_hash = terrain.hash()
    recipe.terrain = terrain
    var model: Dictionary = backend.GetMapPreview(JSON.stringify(recipe))
    if model.is_empty():
        notice.text = "3D preview: " + backend.SetupError
        return
    if notice.text.begins_with("3D preview:"):refresh_selection()
    preview.show_terrain(model)

func validated_draft() -> String:
    if not canvas.draft.is_empty():
        notice.text = "Finish the current path or switch tools before applying."
        return ""
    recipe.terrain = terrain
    normalize_version(terrain)
    var json: String = backend.NormalizeMapConfiguration(JSON.stringify(recipe))
    if json.is_empty():notice.text = backend.SetupError
    return json

func apply_map() -> void:
    var json := validated_draft()
    if json.is_empty():return
    var validated: Dictionary = JSON.parse_string(json)
    terrain_applied.emit(validated.terrain)
    hide()
