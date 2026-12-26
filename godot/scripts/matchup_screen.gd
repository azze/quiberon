extends Control

signal return_to_designer
var draft := ""
var opponent := "infantry"
var previous := ""
var settings := {}
const Bridge = preload("res://scripts/simulation_adapter/MatchupBridge.cs")
const Catalogue = preload("res://scripts/simulation_adapter/LiveSimulationBridge.cs")
const BEHAVIOURS := ["Melee", "Stand ground", "Skirmish"]
var backend: Node
var units: Array[OptionButton] = []
var behaviours: Array[OptionButton] = []
var terrain: OptionButton
var melee_mode: OptionButton
var distance: SpinBox
var trials: SpinBox
var status: Label
var report: TextEdit
var run_button: Button
var back_button: Button
var configuration: VBoxContainer
var total := 0
var started := 0

func _ready() -> void:
    backend = Bridge.new()
    add_child(backend)
    var catalogue = Catalogue.new()
    var archetypes: Array = catalogue.GetArchetypes()
    var presets: Array = catalogue.GetTerrainPresets()

    if not draft.is_empty():
        archetypes.append(catalogue.DraftEntry(draft))
    var margin := MarginContainer.new()
    margin.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT, Control.PRESET_MODE_MINSIZE, 24)
    add_child(margin)
    var content := VBoxContainer.new()
    content.add_theme_constant_override("separation", 12)
    margin.add_child(content)
    var header := HBoxContainer.new()
    content.add_child(header)
    back_button = button(header, "← Main menu" if draft.is_empty() else "← Unit Designer", func():
        if not draft.is_empty():
            return_to_designer.emit()
            return
        get_tree().change_scene_to_file("res://scenes/main_menu.tscn"))
    var title := label(header, "1v1 Matchup Lab")
    title.add_theme_font_size_override("font_size", 26)

    configuration = VBoxContainer.new()
    content.add_child(configuration)
    for side in ["Blue", "Red"]:
        var row := HBoxContainer.new()
        configuration.add_child(row)
        label(row, side).custom_minimum_size.x = 52
        var unit := OptionButton.new()
        unit.size_flags_horizontal = Control.SIZE_EXPAND_FILL
        row.add_child(unit)
        for archetype in archetypes:
            if side=="Red" and draft!="" and archetype==archetypes.back(): continue
            unit.add_item("%s · %s" % [archetype.name, archetype.faction])
            unit.set_item_metadata(unit.item_count - 1, archetype)
            if archetype.id == (opponent if side=="Red" else "infantry"): unit.select(unit.item_count - 1)
        if draft!="" and side=="Blue":
            unit.select(unit.item_count-1)
            unit.disabled=true
        units.append(unit)
        var behaviour := OptionButton.new()
        row.add_child(behaviour)
        for name in BEHAVIOURS: behaviour.add_item(name)
        behaviour.select(settings.get(side,1))
        behaviours.append(behaviour)
        var side_index := units.size() - 1
        unit.item_selected.connect(func(_index): update_behaviours(side_index))
        update_behaviours(side_index)

    var options := HFlowContainer.new()
    configuration.add_child(options)
    label(options, "Terrain")
    terrain = OptionButton.new()
    options.add_child(terrain)
    for preset in presets: terrain.add_item(preset)
    distance = number(options, "Starting distance (m)", 20, 1200, 100)
    trials = number(options, "Runs", 1, 100, 10)
    label(options, "Melee timing")
    melee_mode = OptionButton.new()
    options.add_child(melee_mode)
    melee_mode.add_item("Individual")
    melee_mode.add_item("Grouped")
    var actions := HBoxContainer.new()
    content.add_child(actions)
    run_button = button(actions, "Run matchup", run_matchup)
    status = label(actions, "Each run stops after 240 simulated seconds if neither side wins.")
    report = TextEdit.new()
    report.editable = false
    report.size_flags_vertical = Control.SIZE_EXPAND_FILL
    content.add_child(report)
    if not previous.is_empty(): report.text="Previous run\n"+previous
    if not settings.is_empty():
        terrain.select(settings.terrain)
        distance.value=settings.distance
        trials.value=settings.trials
        melee_mode.select(settings.mode)
    set_process(false)

func update_behaviours(side: int) -> void:
    var unit: Dictionary = units[side].get_selected_metadata()
    var choice := behaviours[side]
    choice.set_item_disabled(0, unit.category == "artillery")
    choice.set_item_disabled(2, unit.category != "infantry" or unit.range <= 0)
    if choice.is_item_disabled(choice.selected): choice.select(1)

func label(parent: Control, caption: String) -> Label:
    var node := Label.new()
    node.text = caption
    parent.add_child(node)
    return node

func button(parent: Control, caption: String, action: Callable) -> Button:
    var node := Button.new()
    node.text = caption
    node.pressed.connect(action)
    parent.add_child(node)
    return node

func number(parent: Control, caption: String, low: int, high: int, initial: int) -> SpinBox:
    label(parent, caption)
    var input := SpinBox.new()
    input.min_value = low
    input.max_value = high
    input.value = initial
    parent.add_child(input)
    return input

func run_matchup() -> void:
    total = int(trials.value)
    started = Time.get_ticks_msec()
    report.clear()
    configuration.hide()
    run_button.disabled = true
    back_button.disabled = true
    settings={"Blue":behaviours[0].selected,"Red":behaviours[1].selected,"terrain":terrain.selected,
        "distance":distance.value,"trials":trials.value,"mode":melee_mode.selected}
    backend.Start(units[0].get_selected_metadata().id, behaviours[0].selected,
        units[1].get_selected_metadata().id, behaviours[1].selected,
        distance.value, terrain.get_item_text(terrain.selected), total, melee_mode.selected == 1,draft)
    set_process(true)

func _process(_delta: float) -> void:
    var response: String = backend.Poll()
    if response.is_empty():
        status.text = "Running %d / %d" % [backend.GetCompleted(), total]
        return
    set_process(false)
    configuration.show()
    run_button.disabled = false
    back_button.disabled = false
    var data: Dictionary = JSON.parse_string(response)
    if data.has("error"):
        status.text = data.error
        return
    status.text = "%d runs completed in %.2f seconds" % [total, (Time.get_ticks_msec() - started) / 1000.0]
    show_report(data.results)

func show_report(results: Array) -> void:
    var outcomes := {"Blue": 0, "Red": 0, "Draw": 0, "Timeout": 0}
    var seconds := 0.0
    var blue_losses := Vector2.ZERO
    var red_losses := Vector2.ZERO
    var lines := PackedStringArray()
    for i in results.size():
        var result: Dictionary = results[i]
        outcomes[result.outcome] += 1
        seconds += result.seconds
        blue_losses += Vector2(result.blue.ranged, result.blue.melee)
        red_losses += Vector2(result.red.ranged, result.red.melee)
        lines.append("%3d  %4d  %-7s  %6.1f     %4d  %4d  %8s     %4d  %4d  %8s" % [
            i + 1, result.seed, result.outcome, result.seconds,
            result.blue.ranged, result.blue.melee, rout_time(result.blue.firstRout),
            result.red.ranged, result.red.melee, rout_time(result.red.firstRout)])
    report.text = "Blue · %s · %s\nRed  · %s · %s\n%s · %.0f m starting distance\n\n" % [
        units[0].get_selected_metadata().name, BEHAVIOURS[behaviours[0].selected],
        units[1].get_selected_metadata().name, BEHAVIOURS[behaviours[1].selected],
        terrain.get_item_text(terrain.selected), distance.value]
    report.text += "Model movement · %s exchanges\n" % melee_mode.get_item_text(melee_mode.selected)
    report.text += "Blue wins %d · Red wins %d · Draws %d · Timeouts %d\nAverage simulated duration %.1f s\n" % [
        outcomes.Blue, outcomes.Red, outcomes.Draw, outcomes.Timeout, seconds / results.size()]
    report.text += "Average losses (ranged / melee) · Blue %.1f / %.1f · Red %.1f / %.1f\n\n" % [
        blue_losses.x / results.size(), blue_losses.y / results.size(),
        red_losses.x / results.size(), red_losses.y / results.size()]
    if not draft.is_empty():
        var unit = JSON.parse_string(draft).unit
        report.text += "Draft · %d troops · %s · skill %d · morale %.1f · %.2f m/s\n" % [
            unit.strength,unit.defaultFormation,unit.meleeSkill,unit.initialMorale,unit.speed]
        if unit.weapon:
            report.text += "%s · %.1f m · %.2f s reload · %.2f accuracy\n" % [
                unit.weapon.id,unit.weapon.range,unit.weapon.reloadSeconds,unit.weapon.accuracy]
        report.text += "\n"
        var current:=report.text
        if not previous.is_empty():report.text+="Previous run\n"+previous
        previous=current
    report.text += "                           BLUE LOSSES / ROUT            RED LOSSES / ROUT\n"
    report.text += "Run  Seed  Result    Time    Rngd Melee  First rout      Rngd Melee  First rout\n"
    report.text += "\n".join(lines)

func rout_time(time: Variant) -> String:
    return "—" if time == null else "%.1f s" % time
