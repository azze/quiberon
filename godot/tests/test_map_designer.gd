extends SceneTree
const Viewer = preload("res://scripts/three_d/viewer_3d.gd")
var checks := 0
var failures := 0

func _initialize() -> void:
    run.call_deferred()

func check(ok: bool, message: String) -> void:
    checks += 1
    if not ok:
        failures += 1
        push_error(message)

func choose(editor: PanelContainer, name: String) -> void:
    for i in editor.TOOLS.size():
        if editor.TOOLS[i][0] == name:
            editor.select_tool(i)
            return
    check(false, "Missing terrain tool: " + name)

func pointer(editor: PanelContainer, point: Vector2, down: bool) -> void:
    var input := InputEventMouseButton.new()
    input.button_index = MOUSE_BUTTON_LEFT
    input.pressed = down
    input.position = editor.canvas.to_screen(point)
    editor.canvas._gui_input(input)

func click(editor: PanelContainer, point: Vector2) -> void:
    pointer(editor, point, true)
    pointer(editor, point, false)

func stroke(editor: PanelContainer, points: Array[Vector2]) -> void:
    pointer(editor, points[0], true)
    for point in points.slice(1):
        var motion := InputEventMouseMotion.new()
        motion.button_mask = MOUSE_BUTTON_MASK_LEFT
        motion.position = editor.canvas.to_screen(point)
        editor.canvas._gui_input(motion)
    pointer(editor, points[-1], false)

func run() -> void:
    root.size = Vector2i(1280, 800)
    var viewer := Viewer.new()
    root.add_child(viewer)
    await process_frame
    await process_frame
    viewer.set_process(false)
    viewer.action("setup")
    var setup = viewer.hud.setup_dialog
    setup.open_designer()
    await process_frame
    var editor: PanelContainer = setup.designer
    check(editor.visible and not setup.setup_page.visible, "Map designer replaces Custom Battle")
    editor.palette.tabs[3].pressed.emit()
    check(editor.palette.options.get_child_count() == 2 and editor.palette.options.get_child(0).icon != null,
        "Roads tab displays illustrated road and track options")
    editor.palette.options.get_child(0).pressed.emit()
    check(editor.TOOLS[editor.selected_tool][0] == "Main road", "Clicking a palette option selects its tool")
    choose(editor, "Hill / Hollow")
    check(editor.steepness.get_parent().visible, "Sculpt tool shows steepness")
    var rise: float = 65.0 / editor.canvas.scale_to_pixels()
    stroke(editor, [Vector2(365, 250), Vector2(365, 250 - rise)])
    check(editor.canvas.features("hills")[0].height >= 24, "Dragging up raises terrain")
    editor.steepness.value = 2
    stroke(editor, [Vector2(630, 400), Vector2(630, 455)])
    var hills: Array = editor.canvas.features("hills")
    check(hills[1].height < 0 and is_equal_approx(hills[1].radius_x * 2, hills[0].radius_x), "Dragging down makes a hollow, with a tighter footprint at higher steepness")
    stroke(editor, [Vector2(365, 250), Vector2(365, 250 - rise / 2)])
    check(hills.size() == 2 and hills[0].height > 40, "Dragging the existing centre edits the hill in place")
    editor.undo()
    check(editor.canvas.features("hills")[0].height < 40, "Undo reverts the entire elevation drag")
    choose(editor, "Dense forest")
    click(editor, Vector2(700, 395))
    click(editor, Vector2(875, 395))
    click(editor, Vector2(875, 500))
    click(editor, Vector2(810, 435))
    click(editor, Vector2(700, 500))
    editor.commit_path()
    check(editor.canvas.features("forests")[0].points.size() == 5, "Woodland accepts a concave outline")
    editor.undo()
    check(editor.canvas.features("forests").is_empty(), "Undo reverts the entire woodland outline")
    editor.redo()
    choose(editor, "River")
    stroke(editor, [Vector2(500, 0), Vector2(505, 100), Vector2(515, 200), Vector2(520, 300), Vector2(510, 460), Vector2(500, 600)])
    check(editor.canvas.features("rivers").size() == 1 and editor.canvas.features("rivers")[0].points.size() >= 3, "Freehand river keeps its bend and commits on release")
    choose(editor, "Bridge")
    click(editor, Vector2(520, 300))
    check(editor.canvas.features("crossings").size() == 1, "Bridge snaps to the river")
    editor.set_parameter("length", 12)
    editor.apply_map()
    check(editor.visible and editor.notice.text.contains("dry banks"), "Invalid crossing is rejected by C# and leaves the draft open")
    editor.undo()
    choose(editor, "Main road")
    stroke(editor, [Vector2(210, 230), Vector2(446, 300), Vector2(520, 300), Vector2(790, 320)])
    check(editor.canvas.features("roads").size() == 1, "Freehand road commits on release")
    choose(editor, "Track")
    click(editor, Vector2(430, 298))
    click(editor, Vector2(390, 350))
    check(editor.canvas.features("roads").size() == 1, "Clicked waypoints wait for Finish path")
    editor.commit_path()
    check(editor.canvas.features("roads").size() == 2, "Track preserves click-to-place")
    choose(editor, "Farmhouse")
    click(editor, Vector2(390, 350))
    choose(editor, "Wheat field")
    click(editor, Vector2(380, 400))
    click(editor, Vector2(455, 410))
    click(editor, Vector2(430, 470))
    editor.commit_path()
    editor.undo()
    check(editor.canvas.features("wheatFields").is_empty(), "Undo removes last placement")
    editor.redo()
    check(editor.canvas.features("wheatFields").size() == 1, "Redo restores placement")
    choose(editor, "Select / Move")
    stroke(editor, [Vector2(390, 350), Vector2(408, 358)])
    var house: Vector2 = editor.canvas.centre(editor.canvas.features("buildings")[0])
    check(house.distance_to(Vector2(408, 358)) < .1, "Selection can move a placed building")
    editor.height_toggle.button_pressed = true
    check(editor.height_controls.visible and editor.palette.tabs[0].disabled, "Heightmap layer has its own brush controls")
    var raised := Vector2(820, 420)
    var lowered := Vector2(820, 100)
    var original_rise: float = editor.height_brush.sample(raised)
    var original_low: float = editor.height_brush.sample(lowered)
    editor.height_diameter.value = 140
    editor.height_strength.value = 8
    click(editor, raised)
    check(absf(editor.height_brush.sample(raised) - original_rise - 8) < .1, "Heightmap raises a grid point without placing another hill")
    editor.height_operation.select(1)
    stroke(editor, [lowered, Vector2(850, 100), Vector2(900, 100)])
    check(editor.height_brush.sample(lowered) < original_low - 5, "Lowering brush follows the dragged path")
    editor.undo()
    check(absf(editor.height_brush.sample(lowered) - original_low) < .1, "One undo removes the lowered stroke without removing the rise")
    editor.redo()
    editor.height_operation.select(2)
    var before_smoothing: float = editor.height_brush.sample(raised)
    click(editor, raised)
    check(editor.height_brush.sample(raised) < before_smoothing, "Smooth softens a raised peak")
    editor.undo()
    await process_frame
    check(editor.canvas.height_preview != null, "Editor renders the height layer preview")
    editor.preview_toggle.button_pressed = true
    check(editor.preview.surface.exact_forest_density(Vector2(850, 420)) > 0 and
        editor.preview.surface.exact_forest_density(Vector2(810, 480)) == 0,
        "Woodland preview follows the drawn boundary")
    check(editor.preview.surface != null and editor.preview.scenery.feature_count > 0, "Live preview builds the current terrain and scenery")
    var builds: int = editor.preview.ground.builds
    editor.height_operation.select(0)
    click(editor, raised)
    editor.refresh_preview()
    check(editor.preview.ground.builds == builds + 1 and editor.preview.surface.height_at(raised) > original_rise + 12, "Live preview updates after sculpting")
    editor.undo()
    editor.refresh_preview()
    editor.preview_toggle.button_pressed = false
    editor.apply_map()
    check(not editor.visible and setup.setup_page.visible and setup.data.terrain.hills.size() == 2, "Using the map returns to Custom Battle with terrain applied")

    if DisplayServer.get_name() != "headless" and "--test-capture" in OS.get_cmdline_user_args():
        setup.open_designer()
        editor.height_toggle.button_pressed = true
        await process_frame
        await RenderingServer.frame_post_draw
        editor.get_viewport().get_texture().get_image().save_png("/tmp/rtt-map-designer.png")
        editor.hide()

    setup.open_designer()
    var map_path := ProjectSettings.globalize_path("user://portable-map-test.json")
    editor.save_map(map_path)
    var map_data: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(map_path))
    check(map_data.format == "quiberon-map" and not map_data.has("blue") and not map_data.has("placements"), "Standalone save contains terrain without a roster")
    editor.load_map(map_path)
    check(editor.canvas.features("rivers").size() == 1, "Standalone load restores terrain")
    check(editor.campaign_maps.item_count == 8, "All seven campaign battlefields are available")
    editor.open_campaign_map(1)
    check(editor.canvas.world_size == Vector2(1200, 1000), "Opening the Frontier loads its terrain and dimensions")
    var roster: int = setup.roster_total(0)
    editor.apply_map()
    check(setup.width_input.value == 1200 and setup.roster_total(0) == roster, "Using a campaign map changes dimensions and keeps the selected army")
    setup.open_designer()
    editor.load_map(map_path)
    editor.apply_map()
    var path := ProjectSettings.globalize_path("user://designed-map-test.json")
    setup.loading = false
    setup.file_selected(path)
    check(FileAccess.file_exists(path), "Designer map saves with Custom Battle: " + setup.message.text)
    setup.loading = true
    setup.file_selected(path)
    check(setup.data.terrain.environment.crossings.size() == 1, "Loading preserves the designed crossing")
    check(setup.data.terrain.heightLayer.offsets.any(func(offset):return offset != 0), "Saving and loading preserves the painted layer")
    setup.open_designer()
    choose(editor, "Barn")
    click(editor, Vector2(435, 355))
    for name in ["Church", "Tavern", "Timber house", "Brick house"]:
        choose(editor, name)
        click(editor, Vector2(500 + 50 * ["Church", "Tavern", "Timber house", "Brick house"].find(name), 360))
    var wheel := InputEventMouseButton.new()
    wheel.button_index = MOUSE_BUTTON_WHEEL_UP
    wheel.pressed = true
    var old_zoom: float = editor.canvas.zoom
    editor.canvas._gui_input(wheel)
    check(is_equal_approx(editor.terrain.environment.buildings.back().facing, PI / 12)
        and editor.canvas.zoom == old_zoom, "Wheel rotates the selected building")
    wheel.ctrl_pressed = true
    editor.canvas._gui_input(wheel)
    check(editor.canvas.zoom > old_zoom, "Ctrl-wheel zooms with a selection")
    choose(editor, "Sparse forest")
    for p in [Vector2(350, 420), Vector2(410, 420), Vector2(410, 470), Vector2(350, 470)]:
        click(editor, p)
    editor.commit_path()
    check(is_equal_approx(editor.terrain.forests.back().density, .35), "Sparse forest uses its own density")
    editor.preview_toggle.button_pressed = true
    editor.refresh_preview()
    check(editor.preview.surface != null and editor.preview.scenery.get_node_or_null(
        NodePath(editor.terrain.environment.buildings.back().id)) != null, "Preview builds the new buildings")
    choose(editor, "Orchard")
    for p in [Vector2(470,420), Vector2(620,420), Vector2(620,530), Vector2(470,530)]:
        click(editor, p)
    editor.commit_path()
    var orchard: Dictionary = editor.terrain.forests.back()
    check(orchard.get("orchard", false) and is_equal_approx(orchard.density, .35),
        "Orchard outline uses sparse woodland density")
    editor.refresh_preview()
    check(editor.preview.surface.model.forests.back().get("orchard", false) and
        is_equal_approx(editor.preview.surface.exact_forest_density(Vector2(545,475)), .35),
        "Native preview preserves the orchard style and woodland density")
    check(editor.preview.woods.groups.any(func(group):
        return group.canopy.multimesh.mesh.get_aabb().end.y < 5),
        "Preview draws the orchard's shorter rounded crowns")
    editor.preview_toggle.button_pressed = false
    editor.hide()
    check(setup.data.terrain.environment.buildings.size() == 1, "Cancelling leaves the applied map untouched")

    var json: String = setup.recipe()
    check(not json.is_empty(), "Designed recipe validates: " + setup.message.text)
    setup.hide()
    viewer.action("custom:" + json)
    check(viewer.is_live and viewer.playback.backend.IsDeployment(), "Designed map opens in deployment")
    check(viewer.environmental_view.feature_count >= 5 and viewer.surface.maximum >= 24, "Godot builds designed scenery and elevation")
    check(absf(viewer.surface.height_at(raised) - original_rise - 8) < .12, "Live Godot mesh samples the authoritative C# height layer")
    viewer.action("deploy:start")
    if viewer.is_live:
        viewer.playback.single_step()
        check(viewer.playback.tick == 1, "Designed map runs in the live C# battle")
    var surface := TerrainSurface3D.new()
    var terrain := preload("res://scripts/battle_frame.gd").TerrainData.new()
    terrain.size = Vector2(30, 30)
    terrain.canonical_grid = {"nx": 2, "nz": 2, "heights": [0, 0, 0, 0, 18, 0, 0, 0, 0]}
    surface.configure(terrain)
    var farm = preload("res://scripts/three_d/farm_view.gd")
    var wheat: MeshInstance3D = farm.field({"id": "test-field", "outline": true,
        "points": [Vector2(2, 3), Vector2(25, 4), Vector2(27, 24), Vector2(5, 28)]}, surface)
    var arrays := wheat.mesh.surface_get_arrays(0)
    var vertices: PackedVector3Array = arrays[Mesh.ARRAY_VERTEX]
    var indices: PackedInt32Array = arrays[Mesh.ARRAY_INDEX]
    var follows_ground := not indices.is_empty()
    for i in range(0, indices.size(), 3):
        var centre := (vertices[indices[i]] + vertices[indices[i+1]] + vertices[indices[i+2]]) / 3.0
        follows_ground = follows_ground and absf(centre.y - surface.ground_height_at(Vector2(centre.x, centre.z)) - .12) < .001
    check(follows_ground, "Wheat surface follows steep terrain triangles")
    wheat.free()
    print("Map designer checks: %d, failures: %d" % [checks, failures])
    viewer.queue_free()
    await process_frame
    quit(1 if failures else 0)
