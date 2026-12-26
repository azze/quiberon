extends CanvasLayer
## Existing replay controls/inspection pattern, separated from 3D world input.
signal action_requested(action: String)
signal recording_selected(path: String)
signal seek_requested(time: float)
const Setup=preload("res://scripts/three_d/battle_setup.gd")
const StatusIcons = preload("res://scripts/unit_status_icons.gd")
const Results=preload("res://scripts/three_d/battle_results.gd")
var setup_dialog: Setup
const UnitPicker=preload("res://scripts/three_d/unit_picker.gd")
var test_picker: UnitPicker
var test_button: Button
var results_dialog: Results
var deploy_button: Button
var deploy_reset: Button
var deploy_facing: Button
var setup_save: Button
var results_button: Button
var save_replay: Button
var replay_step: Button
var mark_button: Button
var mark_dialog: ConfirmationDialog
var mark_note: LineEdit
var bookmark_menu: MenuButton
var bookmark_ticks: Control
var scrubbing:=false
var replay_duration:=0.0
var bookmarks: Array=[]
var replay_hint: String
var menu_button: Button
var setup_button: Button
var native_dialog: FileDialog
var upgrades_box: VBoxContainer
var upgrade_options: Dictionary={}
var upgrade_apply: Button
var top_panel: PanelContainer
var status: Label
var inspector: Label
var notices: Label
var clock_label: Label
var camera_status: Label
var play_button: Button
var overhead_button: Button
var follow_button: Button
var view_button: Button
var projection_button: Button
var timeline: HSlider
var speeds: OptionButton
var dialog: FileDialog
var settings_dialog: AcceptDialog
var historical_option: OptionButton
var historical_apply: Button
var historical_details: Label
var army_commander_options: Array=[]
var crossing_choice: OptionButton
var ai_dialog: AcceptDialog
var ai_button: Button
var army_options: Array=[]
var personality_option: OptionButton
var specialty_option: OptionButton
var reroll_button: Button
var assign_button: Button
var autonomy_button: Button
var setup_label: Label
var ai_selected: int=-1
var ai_signature: String=""
var updating: bool = false
var live_mode: bool = false
var mode_selector: OptionButton
var live_orders: HBoxContainer
var open_button: Button
var scenario_selector: OptionButton
var combat_mode: bool=false
var dynamics_mode: bool=false
var cavalry_orders: HBoxContainer
var side_panel: PanelContainer
var bottom_panel: PanelContainer
var scenario_choices: Array=SCENARIOS.duplicate(true)
var order_buttons: Dictionary={}
const SCENARIOS := [["Infantry Duel","infantry-duel"],["Ridge Defence","ridge-defence"],["Forest Engagement","forest-engagement"],["Flank Attack","flank-attack"],["Firing Lanes","friendly-obstruction"],["Combined Arms","combined"],["Movement Sandbox","movement"],["Terrain March","terrain-march"]]
const LIVE_HINT := "LIVE C# SIMULATION\n\nLeft click: select a regiment\nRight click enemy: attack\nRight click ground: move\nHold right + drag: set facing\nV: advance and engage\nH: hold and fire\nZ: about-turn\nL/J/K: line/column/loose\n.: single tick while paused\nSpace: pause · R: reset\n1/2/3/4: 1×/2×/4×/10×\n\nUse the scenario selector for terrain, firing lanes and melee tests.\n\nMorale/routing, cavalry combat, artillery fire and tactical AI are not ported.\n\nCamera: WASD, Q/E, middle drag, Alt+middle, wheel, Home/F/C/T/P."
const DYNAMICS_HINT := "LIVE C# BATTLE\n\nLeft click: select a regiment\nRight click enemy: attack\nRight click ground: move\nHold right + drag: set facing\nB: infantry charge\nCavalry charges automatically on attack\n5/6/7: walk, trot, gallop\nU: pursue routing target\nX: disengage\nG: reform (hold/recover)\nF4: melee activity in 3D\nH: hold · V: advance\nZ: about-turn\nL/J/K: formations\nSpace: pause · .: single tick\nR: reset · 1/2/3/4: speeds\n\nRouting regiments flee danger. Orders unlock after rallying.\n\nThe scenario selector includes morale cascades, prepared/flank charges, pursuit and rallying.\n\nY: hold fire · I: resume fire · O: skirmish stance.\nAI scenarios add named officers and army objectives. Use the AI button for setup and autonomy. Other scenarios retain earlier milestone rules.\n\nRoute: choose a bridge/ford or Auto. F8: environment and combat debug. Narrow bridges require a column.\n\nCamera controls are unchanged."
const HINT := "REGIMENT INSPECTION\n\nClick a formation or its flag.\n\nWASD: pan\nQ/E: rotate\nShift: fast movement\nMiddle drag: grab ground\nAlt + middle: orbit/tilt\nWheel: zoom to cursor\n\nHome: overview\nF: focus selected\nC: follow selected\nT: tactical overhead\nP: projection\n\nSpace: pause replay\nR: restart replay\n1/2/4: replay speed"
func panel(root: Control,rect: Rect2,anchors: Vector4) -> PanelContainer:
    var result := PanelContainer.new();root.add_child(result)
    result.anchor_left=anchors.x;result.anchor_top=anchors.y;result.anchor_right=anchors.z;result.anchor_bottom=anchors.w
    result.offset_left=rect.position.x;result.offset_top=rect.position.y;result.offset_right=rect.end.x;result.offset_bottom=rect.end.y
    var style := StyleBoxFlat.new();style.bg_color=Color(.055,.08,.07,.97)
    style.content_margin_left=10;style.content_margin_right=10;style.content_margin_top=6;style.content_margin_bottom=6
    result.add_theme_stylebox_override("panel",style);return result
func button(label: String,key: String,row: Container) -> Button:
    var b:=Button.new();b.text=label;b.focus_mode=Control.FOCUS_NONE;b.pressed.connect(func():action_requested.emit(key));row.add_child(b);return b
func _ready() -> void:
    var root:=Control.new();add_child(root);root.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT);root.mouse_filter=Control.MOUSE_FILTER_IGNORE
    var top:=panel(root,Rect2(10,8,-20,146),Vector4(0,0,1,0));top_panel=top;var box:=VBoxContainer.new();top.add_child(box)
    var row:=HBoxContainer.new();box.add_child(row)
    mode_selector=OptionButton.new();mode_selector.focus_mode=Control.FOCUS_NONE;mode_selector.add_item("Python replay");mode_selector.add_item("Live (C#)");mode_selector.add_item("Native replay");row.add_child(mode_selector)
    mode_selector.item_selected.connect(func(i):action_requested.emit(["mode:replay","mode:live","open-native"][i]))
    open_button=button("Open recording","open",row)
    scenario_selector=OptionButton.new();scenario_selector.focus_mode=Control.FOCUS_NONE;scenario_selector.visible=false;scenario_selector.fit_to_longest_item=false;scenario_selector.custom_minimum_size.x=145;row.add_child(scenario_selector)
    scenario_selector.clip_text=true;scenario_selector.text_overrun_behavior=TextServer.OVERRUN_TRIM_ELLIPSIS
    for spec in SCENARIOS:scenario_selector.add_item(spec[0])
    scenario_selector.item_selected.connect(func(i):action_requested.emit("scenario:"+scenario_choices[i][1]))
    play_button=button("Pause [Space]","pause",row);button("Restart [R]","restart",row)
    speeds=OptionButton.new();speeds.focus_mode=Control.FOCUS_NONE
    for speed in [.25,.5,1.0,2.0,4.0,10.0]:speeds.add_item(str(speed)+"×")
    speeds.select(2);speeds.item_selected.connect(func(i):action_requested.emit("speed:"+str([.25,.5,1.,2.,4.,10.][i])));row.add_child(speeds)
    button("Camera settings","settings",row).pressed.connect(func():settings_dialog.popup_centered(Vector2i(600,620)))
    ai_button=button("AI","ai_setup",row);ai_button.pressed.connect(func():ai_dialog.popup_centered(Vector2i(580,460)))
    var controls:=HBoxContainer.new();box.add_child(controls)
    button("Overview [Home]","fit",controls);button("Focus [F]","focus",controls)
    follow_button=button("Follow [C]","follow",controls);overhead_button=button("Overhead [T]","overhead",controls)
    projection_button=button("Perspective [P]","projection",controls);view_button=button("2D view","2d",controls)
    crossing_choice=OptionButton.new();crossing_choice.focus_mode=Control.FOCUS_NONE;crossing_choice.fit_to_longest_item=false;crossing_choice.clip_text=true;crossing_choice.custom_minimum_size.x=160;crossing_choice.visible=false;controls.add_child(crossing_choice)
    crossing_choice.tooltip_text="Choose the crossing used by the next right-click movement order. Auto selects a distance-based compatible route."
    crossing_choice.item_selected.connect(func(i):action_requested.emit("route:"+str(crossing_choice.get_item_metadata(i))))
    var flow:=HFlowContainer.new();box.add_child(flow)
    menu_button=button("Menu","menu",flow);setup_button=button("Custom battle","setup",flow)
    test_button=button("Unit test","unit-test",flow)
    results_button=button("Battle results [Tab]","results",flow)
    save_replay=button("Save replay","save-replay",flow);save_replay.visible=false
    mark_button=button("Mark moment [Ctrl+M]","mark",flow);mark_button.visible=false
    mark_button.tooltip_text="Bookmark this tick and the selected regiment. Add an optional note."
    mark_dialog=ConfirmationDialog.new();mark_dialog.get_ok_button().text="Add bookmark";root.add_child(mark_dialog)
    mark_note=LineEdit.new();mark_note.placeholder_text="Optional note";mark_note.max_length=160
    mark_note.custom_minimum_size=Vector2(420,40);mark_dialog.add_child(mark_note)
    mark_dialog.register_text_enter(mark_note)
    bookmark_menu=MenuButton.new();bookmark_menu.focus_mode=Control.FOCUS_NONE;bookmark_menu.visible=false
    bookmark_menu.tooltip_text="Watch the five seconds leading up to a bookmark"
    bookmark_menu.get_popup().index_pressed.connect(func(i):action_requested.emit("bookmark:"+str(i)))
    flow.add_child(bookmark_menu)
    save_replay.tooltip_text="Pause and save this custom battle through the last completed tick."
    replay_step=button("Step [.]","live:step",flow);replay_step.visible=false
    deploy_button=button("Start battle","deploy:start",flow)
    deploy_reset=button("Reset positions","deploy:reset",flow)
    deploy_facing=button("Rotate selected 15°","deploy:rotate",flow)
    setup_save=button("Save setup","deploy:save",flow)
    for b in [deploy_button,deploy_reset,deploy_facing,setup_save]:b.visible=false
    status=Label.new();status.add_theme_font_size_override("font_size",13);status.text_overrun_behavior=TextServer.OVERRUN_TRIM_ELLIPSIS;box.add_child(status)
    camera_status=Label.new();camera_status.text_overrun_behavior=TextServer.OVERRUN_TRIM_ELLIPSIS;camera_status.add_theme_font_size_override("font_size",12);box.add_child(camera_status)
    var side:=panel(root,Rect2(-298,162,288,-258),Vector4(1,0,1,1));side_panel=side;var scroll:=ScrollContainer.new();side.add_child(scroll)
    inspector=Label.new();inspector.custom_minimum_size.x=258;inspector.size_flags_horizontal=Control.SIZE_EXPAND_FILL;inspector.autowrap_mode=TextServer.AUTOWRAP_WORD_SMART;inspector.text=HINT;scroll.add_child(inspector)
    var bottom:=panel(root,Rect2(10,-86,-20,76),Vector4(0,1,1,1));bottom_panel=bottom;var column:=VBoxContainer.new();bottom.add_child(column)
    var strip:=HBoxContainer.new();column.add_child(strip)
    clock_label=Label.new();clock_label.custom_minimum_size.x=200;strip.add_child(clock_label)
    timeline=HSlider.new();timeline.focus_mode=Control.FOCUS_NONE;timeline.size_flags_horizontal=Control.SIZE_EXPAND_FILL;timeline.step=.001;strip.add_child(timeline)
    timeline.value_changed.connect(func(t):
        if not updating:seek_requested.emit(t))
    timeline.drag_started.connect(func():scrubbing=true)
    timeline.drag_ended.connect(func(_changed):scrubbing=false)
    bookmark_ticks=Control.new();timeline.add_child(bookmark_ticks)
    bookmark_ticks.mouse_filter=Control.MOUSE_FILTER_IGNORE
    bookmark_ticks.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
    bookmark_ticks.draw.connect(draw_bookmarks)
    live_orders=HBoxContainer.new();live_orders.visible=false;strip.add_child(live_orders)
    for spec in [
        ["Line", "line", "L"], ["Column", "column", "J"], ["Loose", "skirmish", "K"], ["Square", "square", "M"],
        ["Hold", "hold", "H"], ["Turn", "about_turn", "Z", "Reverse facing in place."],
        ["Advance", "advance", "V"], ["Keep ranks", "formed_advance", "N", "Move at 65% pace and keep formation where terrain permits."],
        ["Advance by fire", "fire_march", "8", "Right-click a destination. Move in line at 45% pace, reload at 65% while moving and halt by company to fire."],
        ["Step", "step", ".", "Advance the paused battle by one tick."]
    ]:
        add_order_button(live_orders, spec)
    order_buttons.formed_advance.toggle_mode=true
    order_buttons.fire_march.toggle_mode=true

    cavalry_orders=HBoxContainer.new();cavalry_orders.visible=false;column.add_child(cavalry_orders)
    for spec in [
        ["Charge", "charge", "B"], ["Pursue", "pursue", "U", "Pursue the current routing target."],
        ["Walk", "walk", "5", "Conserve stamina while moving."],
        ["Trot", "trot", "6", "Normal marching pace."],
        ["Gallop", "gallop", "7", "Move faster at a higher fatigue cost."],
        ["Withdraw", "disengage", "X", "Disengage from contact."],
        ["Reform", "reform", "G", "Hold and recover cohesion."],
        ["Cease fire", "cease", "Y"], ["Resume fire", "fire", "I"],
        ["Fire at will", "artillery_fire", "Y"],
        ["Auto ammo", "ammo_automatic", "F9", "Use the battery's automatic ammunition policy."],
        ["Round shot", "ammo_round_shot", "F10", "Fire solid round shot, including at close range."],
        ["Canister", "ammo_canister", "F11", "Use canister against targets within its firing range."],
        ["Skirmish", "skirmish_order", "O"]
    ]:
        add_order_button(cavalry_orders, spec)
    order_buttons.artillery_fire.glyph_override = "fire"
    order_buttons.artillery_fire.toggle_mode = true
    order_buttons.artillery_fire.custom_minimum_size.x = 78
    for gait in ["walk", "trot", "gallop"]:
        order_buttons[gait].toggle_mode = true
    notices=Label.new();notices.add_theme_font_size_override("font_size",13);notices.text_overrun_behavior=TextServer.OVERRUN_TRIM_ELLIPSIS;column.add_child(notices)
    dialog=FileDialog.new();dialog.title="Open battle metadata.json";dialog.access=FileDialog.ACCESS_FILESYSTEM;dialog.file_mode=FileDialog.FILE_MODE_OPEN_FILE;dialog.filters=PackedStringArray(["*.json ; Battle recording metadata"])
    dialog.current_dir=ProjectSettings.globalize_path("res://recordings");dialog.file_selected.connect(func(path):recording_selected.emit(path));root.add_child(dialog)
    native_dialog=FileDialog.new();native_dialog.access=FileDialog.ACCESS_FILESYSTEM
    native_dialog.filters=PackedStringArray(["*.qbr ; Quiberon battle replay"])
    root.add_child(native_dialog)
    settings_dialog=AcceptDialog.new();settings_dialog.title="Tactical camera — live settings";root.add_child(settings_dialog)
    ai_dialog=AcceptDialog.new();ai_dialog.title="Army objectives and selected commander";root.add_child(ai_dialog)
    var setup_scroll:=ScrollContainer.new();setup_scroll.custom_minimum_size=Vector2(570,500);ai_dialog.add_child(setup_scroll)
    var setup:=VBoxContainer.new();setup.size_flags_horizontal=Control.SIZE_EXPAND_FILL;setup_scroll.add_child(setup)
    setup_label=Label.new();setup_label.autowrap_mode=TextServer.AUTOWRAP_WORD_SMART;setup_label.custom_minimum_size.x=530;setup.add_child(setup_label)
    for army in [0,1]:
        var line:=HBoxContainer.new();setup.add_child(line);var label:=Label.new();label.text="Blue army" if army==0 else "Red army";label.custom_minimum_size.x=110;line.add_child(label)
        var option:=OptionButton.new();line.add_child(option);army_options.append(option)
        for value in ["manual","balanced","all_out_attack","hold_the_line","skirmish"]:option.add_item(value)
        option.item_selected.connect(func(i):action_requested.emit("army:%d:%s" % [army,option.get_item_text(i)]))
    for army in [0,1]:
        var leader_line:=HBoxContainer.new();setup.add_child(leader_line)
        var caption:=Label.new();caption.text=("Blue" if army==0 else "Red")+" army commander";leader_line.add_child(caption)
        var leaders:=OptionButton.new();leader_line.add_child(leaders);army_commander_options.append(leaders)
        leaders.item_selected.connect(func(i):action_requested.emit("army_commander:%d:%s" % [army,str(leaders.get_item_metadata(i))]))
    historical_option=OptionButton.new();setup.add_child(historical_option)
    historical_option.item_selected.connect(func(i):historical_details.text=historical_option.get_item_tooltip(i))
    historical_details=Label.new();historical_details.autowrap_mode=TextServer.AUTOWRAP_WORD_SMART;historical_details.custom_minimum_size.x=510;setup.add_child(historical_details)
    historical_apply=button("Assign historical officer to selected regiment","historical:apply",setup)
    historical_apply.pressed.connect(func():
        if historical_option.selected>=0:action_requested.emit("historical:"+str(historical_option.get_item_metadata(historical_option.selected))))
    personality_option=OptionButton.new();setup.add_child(personality_option)
    specialty_option=OptionButton.new();setup.add_child(specialty_option)
    reroll_button=button("Reroll selected commander (before first tick)","commander:reroll",setup)
    assign_button=button("Assign selected personality and specialization","commander:apply",setup)
    assign_button.pressed.connect(func():
        if personality_option.item_count>0 and specialty_option.item_count>0:action_requested.emit("commander:set:"+personality_option.get_item_text(personality_option.selected)+":"+specialty_option.get_item_text(specialty_option.selected)))
    var upgrade_label:=Label.new();upgrade_label.text="Acquired commander abilities (up to 3; sandbox setup only)";setup.add_child(upgrade_label)
    upgrades_box=VBoxContainer.new();setup.add_child(upgrades_box)
    upgrade_apply=button("Apply abilities","commander:upgrades",setup)
    upgrade_apply.pressed.connect(func():
        var keys: Array=[]
        for id in upgrade_options:
            if upgrade_options[id].button_pressed:keys.append(id)
        action_requested.emit("upgrades:"+JSON.stringify(keys)))
    test_picker=UnitPicker.new();root.add_child(test_picker)
    test_picker.test_scenario_selected.connect(func(id):action_requested.emit("scenario:"+id))
    setup_dialog=Setup.new();root.add_child(setup_dialog)
    setup_dialog.configuration_requested.connect(func(json):action_requested.emit("custom:"+json))
    results_dialog=Results.new();root.add_child(results_dialog);results_dialog.action_requested.connect(func(key):action_requested.emit(key))
    autonomy_button=button("Selected regiment: Autonomous","live:auto",setup)
    button("Selected regiment: Hold (player priority)","live:ordered",setup)
func choose_native_file(save: bool) -> void:
    # Keep the file picker inside the exclusive results window when exporting there.
    var parent: Node=results_dialog if results_dialog.visible else dialog.get_parent()
    if native_dialog.get_parent()!=parent:native_dialog.reparent(parent,false)
    native_dialog.title="Save battle replay" if save else "Open native battle replay"
    native_dialog.file_mode=FileDialog.FILE_MODE_SAVE_FILE if save else FileDialog.FILE_MODE_OPEN_FILE
    var folder:=ProjectSettings.globalize_path("user://replays")
    DirAccess.make_dir_recursive_absolute(folder)
    native_dialog.current_dir=folder
    native_dialog.current_file="battle-"+Time.get_datetime_string_from_system().replace(":","-")+".qbr" if save else ""
    native_dialog.popup_centered_ratio(.8)

func blocked() -> bool:
    if native_dialog.visible or mark_dialog.visible or bookmark_menu.get_popup().visible:return true
    var focus:=get_viewport().gui_get_focus_owner()
    return setup_dialog.visible or test_picker.visible or results_dialog.visible or ai_dialog.visible or dialog.visible or settings_dialog.visible or speeds.get_popup().visible or mode_selector.get_popup().visible or scenario_selector.get_popup().visible or crossing_choice.get_popup().visible or focus is LineEdit or focus is TextEdit
func configure_camera(settings: Resource) -> void:
    var scroll:=ScrollContainer.new();scroll.custom_minimum_size=Vector2(560,520);settings_dialog.add_child(scroll)
    var box:=VBoxContainer.new();box.size_flags_horizontal=Control.SIZE_EXPAND_FILL;scroll.add_child(box)
    var help:=Label.new();help.text="Drag ground with middle mouse; Alt+middle orbits the focus.\nZoom anchors the terrain under the cursor. P switches projection.\nManual pan/orbit cancels follow; zoom keeps following.\nRemap camera_* actions in Project Settings → Input Map.\nDefaults: resources/tactical_camera.tres";help.autowrap_mode=TextServer.AUTOWRAP_WORD_SMART;box.add_child(help)
    for spec in [["minimum_pitch","Minimum tilt above horizon (degrees)",0,30,1],["move_speed","Movement speed (m/s)",5,250,.5],["fast_multiplier","Shift multiplier",1,6,.1],["mouse_pan_sensitivity","Ground drag sensitivity",.2,2,.05],["mouse_rotation_sensitivity","Mouse orbit (rad/pixel)",.001,.015,.001],["zoom_sensitivity","Wheel zoom sensitivity",.04,.4,.01],["movement_smoothing","Movement responsiveness",2,25,.5],["rotation_smoothing","Rotation responsiveness",2,25,.5],["zoom_smoothing","Zoom responsiveness",2,25,.5],["focus_smoothing","Focus/follow responsiveness",2,25,.5]]:
        var row:=HBoxContainer.new();box.add_child(row)
        var label:=Label.new();label.text=spec[1];label.size_flags_horizontal=Control.SIZE_EXPAND_FILL;row.add_child(label)
        var input:=SpinBox.new();input.min_value=spec[2];input.max_value=spec[3];input.step=spec[4];input.value=settings.get(spec[0]);row.add_child(input)
        var key: String=spec[0];input.value_changed.connect(func(v):settings.set(key,v))
func bind_range(start: float,end: float) -> void:
    updating=true;timeline.min_value=start;timeline.max_value=end;timeline.value=start;updating=false
func set_live(value: bool,scenario: String="",combat: bool=false,dynamics: bool=false,choices: Array=[]) -> void:
    live_mode=value;mode_selector.select(1 if value else 0);timeline.visible=not value;live_orders.visible=value;open_button.visible=not value
    results_button.disabled=not value
    scenario_selector.visible=value;combat_mode=combat
    setup_button.visible=true;replay_step.visible=false;save_replay.visible=false
    mark_button.visible=false;bookmark_menu.visible=false;bookmarks=[];scrubbing=false
    bookmark_ticks.visible=false;timeline.step=.001;timeline.tooltip_text=""
    timeline.editable=true;mode_selector.disabled=false;scenario_selector.disabled=false
    dynamics_mode=value and dynamics;cavalry_orders.visible=false
    bottom_panel.offset_top=-120 if dynamics_mode else -86
    side_panel.offset_bottom=-130 if dynamics_mode else -96
    if not choices.is_empty():
        scenario_choices.clear()
        for entry in choices:scenario_choices.append([entry.name,entry.id])
        scenario_choices.append(["Movement Sandbox","movement"]);scenario_choices.append(["Terrain March","terrain-march"])
        scenario_selector.clear()
        for spec in scenario_choices:scenario_selector.add_item(spec[0])
    if scenario=="custom" and not scenario_choices.any(func(entry):return entry[1]=="custom"):
        scenario_choices.append(["Custom Battle","custom"]);scenario_selector.add_item("Custom Battle")
    if UnitPicker.is_test_scenario(scenario) and not scenario_choices.any(func(entry):return entry[1]==scenario):
        scenario_choices.append(["Unit Testing Ground",scenario]);scenario_selector.add_item("Unit Testing Ground")
    for i in scenario_choices.size():
        if scenario_choices[i][1]==scenario:scenario_selector.select(i)

static func tick_label(tick: int) -> String:
    return "%02d:%02d.%d" % [floori(tick/600.0),floori(tick/10.0)%60,tick%10]

func draw_bookmarks() -> void:
    if replay_duration<=0:return
    for mark in bookmarks:
        var x: float=lerpf(8,bookmark_ticks.size.x-8,mark.tick*.1/replay_duration)
        bookmark_ticks.draw_line(Vector2(x,2),Vector2(x,bookmark_ticks.size.y-2),Color("#ffc96c"),2)

func set_native_replay(duration: float,marks: Array,infos: Dictionary,description: String) -> void:
    replay_hint="Native replay\n%s\n\nSelect a regiment to inspect it.\nF to focus · C to follow\nF4 for melee activity in 3D\n\nDrag the timeline to seek.\nEsc stops a long seek.\nPeriod steps one tick." % description
    mode_selector.select(2)
    scenario_selector.visible=false;setup_button.visible=false;test_button.visible=false
    crossing_choice.visible=false;live_orders.visible=false;open_button.visible=true
    bottom_panel.offset_top=-86;side_panel.offset_bottom=-96
    timeline.visible=true;timeline.editable=duration>0;timeline.step=.1;replay_step.visible=true
    timeline.tooltip_text="Drag to seek. Esc stops a long seek."
    replay_duration=duration;bookmarks=marks
    bookmark_menu.visible=not marks.is_empty()
    bookmark_menu.text="Bookmarks (%d)" % marks.size()
    var popup:=bookmark_menu.get_popup()
    popup.clear()
    for mark in marks:
        var label:=tick_label(mark.tick)
        if infos.has(mark.regiment):label+=" · "+infos[mark.regiment].name
        if mark.note!="":label+=" · "+mark.note
        popup.add_item(label.left(74)+("…" if label.length()>74 else ""))
        popup.set_item_tooltip(popup.item_count-1,label)
    bookmark_ticks.visible=true;bookmark_ticks.queue_redraw()
    bind_range(0.,maxf(.1,duration))
func add_order_button(row: HBoxContainer, spec: Array) -> void:
    var control := preload("res://scripts/three_d/order_button.gd").new()
    var key: String = spec[1]
    control.order = key
    control.hotkey = spec[2]
    control.text = spec[0]
    control.tooltip_text = "%s [%s]" % [spec[0], spec[2]]
    if spec.size() > 3: control.tooltip_text += "\n" + spec[3]
    control.pressed.connect(func():action_requested.emit("live:" + key))
    row.add_child(control)
    order_buttons[key] = control

func update_live_commands(unit: Object, allowed: Array, target: Object, playing: bool,
        deployment: bool, finished: bool, cavalry_enabled: bool, player_army: int) -> void:
    var commanded: bool = unit != null and unit.info.army == player_army and unit.effective and not finished
    var battle: bool = commanded and not deployment
    var transition: bool = commanded and (unit.transition_left > 0 or unit.movement_state == "about turn")
    var foot: bool = commanded and unit.info.category == "infantry" and not unit.transport
    var mounted: bool = commanded and unit.info.category == "cavalry"
    for formation in ["line", "column", "skirmish", "square"]:
        show_order(formation, commanded and (foot or mounted) and formation in allowed, not transition)
        order_buttons[formation].current_formation = commanded and unit.formation == formation
    show_order("hold", battle)
    show_order("about_turn", battle and not unit.transport, battle and not transition and unit.combat_state != "melee")
    show_order("advance", battle and combat_mode and unit.combat_capable)
    show_order("formed_advance", battle and (foot or mounted))
    order_buttons.formed_advance.set_pressed_no_signal(commanded and unit.advance_in_formation)
    show_order("fire_march", battle and combat_mode and foot and unit.combat_capable and unit.formation=="line" and not unit.companies.is_empty(), not transition)
    order_buttons.fire_march.set_pressed_no_signal(commanded and unit.advance_by_fire)
    show_order("step", not deployment and not finished and not playing)
    var gaits: bool = mounted and unit.cavalry_gait != ""
    show_order("charge", battle and combat_mode and (foot or mounted and cavalry_enabled and not gaits))
    for gait in ["walk", "trot", "gallop"]:
        show_order(gait, battle and gaits)
        order_buttons[gait].set_pressed_no_signal(gaits and unit.cavalry_gait == gait)
    show_order("pursue", battle and mounted and cavalry_enabled and target != null and target.active and target.state == "routing")
    show_order("disengage", battle and dynamics_mode and (foot or mounted))
    show_order("reform", battle and dynamics_mode and not unit.transport)
    var ranged: bool = battle and combat_mode and unit.ranged_capable
    var artillery: bool = ranged and unit.info.category == "artillery"
    show_order("cease", ranged and not artillery and not unit.hold_fire)
    show_order("fire", ranged and not artillery and unit.hold_fire)
    show_order("artillery_fire", artillery)
    var can_select_ammo: bool = artillery and unit.info.canister_range > 0
    for ammunition in ["automatic", "round_shot", "canister"]:
        var key: String = "ammo_" + ammunition
        show_order(key,can_select_ammo)
        order_buttons[key].current_formation=can_select_ammo and unit.ammunition==ammunition
    if artillery:
        var fire_policy = order_buttons.artillery_fire
        var holding: bool = unit.hold_fire
        fire_policy.set_pressed_no_signal(holding)
        fire_policy.text = "Hold fire" if holding else "Fire at will"
        fire_policy.glyph_override = "cease" if holding else "fire"
        fire_policy.tooltip_text = "Switch to %s [Y]" % ("fire at will" if holding else "hold fire")
        fire_policy.queue_redraw()
    show_order("skirmish_order", battle and combat_mode and "skirmish" in allowed, not transition)
    cavalry_orders.visible = cavalry_orders.get_children().any(func(button):return button.visible)
    bottom_panel.offset_top = -142 if cavalry_orders.visible else -86

func show_order(key: String, available: bool, enabled: bool = true) -> void:
    order_buttons[key].visible = available
    order_buttons[key].disabled = not available or not enabled

func movement_details(u: Object) -> String:
    var details := "%s\nSpeed: %.2f m/s" % [u.movement_state,u.speed]
    if u.base_speed > 0:
        details += "\nBase cap: %.2f m/s · adjusted: %.2f m/s" % [u.base_speed,u.adjusted_cap]
        details += "\nTerrain: %+.1f%%" % ((u.terrain_speed-1)*100)
        if u.woodland_factor < 1:
            details += " (incl. woodland %.1f%%)" % ((u.woodland_factor-1)*100)
        if u.formation_factor < 1:
            details += "\nFormation pace: %.0f%%" % ((u.formation_factor-1)*100)
        details += "\nFatigue: %.1f (%.1f%% speed penalty)" % [u.fatigue,(1-u.fatigue_factor)*100]
    else:
        details += "\nFatigue: %.1f" % u.fatigue
    if u.friendly_contact >= 0:
        details += "\nIn friendly traffic: %.1f%%" % (u.friendly_contact*100)
    else:
        details += "\nCongestion: %.0f%% (speed ×%.2f)" % [u.congestion*100,u.congestion_speed]
        details += "\nTerrain speed: ×%.2f" % u.terrain_speed
    return details

func inspect_unit(u: Object,units: Dictionary,rules: Dictionary={}) -> void:
    if u==null and replay_step.visible:
        inspector.text=replay_hint
        return
    if u==null:inspector.text=DYNAMICS_HINT if dynamics_mode else LIVE_HINT if live_mode else HINT;return
    var officer: String=u.info.commander
    if live_mode and u.personality!="":officer+="\nPersonality: "+u.personality.capitalize()+"\nSpecialization: "+(u.specialization_name if u.specialization_name!="" else u.specialization.replace("_"," ").capitalize())+"\nAutonomy: "+u.autonomy+"\n"+u.intention
    var target:=str(u.target) if u.target>=0 else "None"
    if units.has(u.target):target+=" — "+units[u.target].info.name
    inspector.text="%s\n\n%s\nArmy %d · #%d\n\nCommander\n%s\n\nStrength: %d / %d\nMorale: %.1f\nCohesion: %.1f\n\nFormation: %s\nState: %s\nCombat: %s\nOrder: %s\nTarget: %s\n\nCharge: %s\nMomentum: %.0f%%\nSpeed: %.1f m/s\n\n%s" % [u.info.name,u.info.category+" / "+u.info.archetype,u.info.army,u.info.id,officer,u.strength,u.info.maximum,u.morale,u.cohesion,u.formation,u.state,u.combat_state,u.order,target,u.charge_state,u.momentum*100,u.speed,"Withdrawn/destroyed" if not u.active else ""]
    if live_mode:
        inspector.text="%s\n%s · Army %d · #%d\n\nCommander\n%s\n\nStrength: %d / %d\nCohesion: %.1f\nMorale: not simulated\n\nFormation: %s\nMovement: %s\nCombat: %s\nOrder: %s\nTarget: %s" % [u.info.name,u.info.faction if u.info.faction!="" else u.info.archetype,u.info.army,u.info.id,officer,u.strength,u.info.maximum,u.cohesion,u.formation,movement_details(u),u.combat_state,u.order,target]
        if u.status_flags != 0:
            inspector.text = inspector.text.replace("\n\nCommander", "\nStatus · " + StatusIcons.describe(u.status_flags) + "\n\nCommander")
        if u.morale_simulated:
            inspector.text=inspector.text.replace("Morale: not simulated","Morale: %.1f · %s" % [u.morale,u.state])
            if u.state=="routing":inspector.text+="\nSafe to rally: %.1f / %.1f s" % [u.safe_time,rules.get("rally_safe_seconds",22.)]
            if u.state=="rallying":inspector.text+="\nRallying: needs morale 48 / cohesion 45"
            if not u.effective:inspector.text+="\nOrders unavailable until returned to duty."
            if u.withdrawn:inspector.text+="\nEscaped; survivors retained."
            if u.state_reason!="":inspector.text+="\n"+u.state_reason
        if u.combat_enabled and u.ranged_capable and u.info.category=="artillery":
            var ammunition := "physical round shot"
            if u.info.weapon_id=="rocket":ammunition="explosive rockets"
            elif u.info.weapon_id=="shell":ammunition="explosive shells"
            if u.info.canister_range>0:
                match u.ammunition:
                    "round_shot":ammunition="round shot"
                    "canister":ammunition="canister"
                    _:ammunition="automatic (%s by default)" % ammunition
            inspector.text+="\nAmmunition: %s\nRange: %.0f m (nominal)\nReload: %.1f s" % [ammunition,u.weapon_range,u.reload_left]
            if u.info.canister_range>0 and u.ammunition!="canister":
                inspector.text+="\nCanister range: %.0f m" % u.info.canister_range
        elif u.combat_enabled and u.ranged_capable:
            inspector.text+="\nRange: %.0f m (nominal)" % u.weapon_range
            if u.info.magazine_capacity>0:
                inspector.text+="\nWeapon: Girardoni air rifle\nRounds loaded: %d / %d" % [u.magazine_rounds,u.strength*u.info.magazine_capacity]
                inspector.text+="\nRifles reloading: %d / %d" % [u.reloading_rifles,u.strength]
                if u.reloading_rifles==u.strength and u.strength>0:
                    inspector.text+=" · first ready in %.1f s" % u.reload_left
            else:
                inspector.text+="\nReload: %.1f s" % u.reload_left
            var fire_label := "Last shots" if u.info.magazine_capacity>0 else "Last volley"
            if u.last_volley_rank!="":
                fire_label+=" (%s rank)" % u.last_volley_rank
            inspector.text+="\nVisibility: %s (%.0f%%)\nLast volley lane: %.0f%%\n%s: %d shots · %.1f%% hit chance" % [u.sight_state,u.sight_transmission*100,u.fire_lane*100,fire_label,u.last_volley_shots,u.last_volley_probability*100]
        elif u.combat_enabled and u.cavalry_simulated and u.info.category=="cavalry":
            inspector.text+="\n\nCavalry: %s\nCharge cap: %.1f m/s\nMomentum: %.0f%% · last %.0f%%\nCharge run: %.1f m\nCharge target: %s\nPursuit target: %s\nCharge ready: %s · cooldown %.1f s\nLast impact: %s" % [u.charge_state,u.info.charge_max_speed,u.momentum*100,u.last_momentum*100,u.charge_distance,str(u.cavalry_target) if u.cavalry_target>=0 else "None",str(u.pursuit) if u.pursuit>=0 else "None",str(u.charge_ready),u.charge_cooldown,u.charge_result]
            if u.cavalry_gait != "":
                inspector.text += "\nMarch gait: %s\nCharge reach: %s" % [u.cavalry_gait.capitalize(),
                    "%.0f m" % u.charge_reach if u.charge_reach > 0 else "Too fatigued"]
        if not u.companies.is_empty():
            if u.formation=="square":
                inspector.text+="\nSquare perimeter · "+("Closed" if u.square_intact else "Open")
            var squadrons: bool = u.info.category=="cavalry"
            inspector.text+="\n\nSquadrons · riders · cohesion · state" if squadrons else "\n\nCompanies · men · cohesion · state · shots"
            for i in u.companies.size():
                var c: Dictionary=u.companies[i]
                var state: String="Ready" if c.reload_left<=0 else "%.1f s" % c.reload_left
                if u.formation=="square" and not c.closed_face:state+=" · Gap"
                if c.get("march_line_ready",false):
                    state="Aiming" if c.get("aiming",false) else ("Advancing" if c.reload_left<=0 else "Reload · %.1f s" % c.reload_left)
                elif not c.formed:state="Forming"
                if not c.formed and c.get("crossing","")!="":
                    state="%s · %d crossing" % [c.crossing,c.on_crossing] if c.on_crossing>0 else "To %s" % c.crossing
                if c.get("melee_target",-1)>=0:state="Melee #%d" % c.melee_target
                if c.strength==0:state="Lost"
                var cohesion_text: String="%.0f%%" % c.cohesion if c.strength>0 else "—"
                inspector.text+="\n%s   %d   %s   %s" % ["ABCD"[i],c.strength,cohesion_text,state]
                if not squadrons:inspector.text+="   %d%s" % [c.shots," → #%d" % c.target if c.target>=0 else ""]
        if u.personality!="":inspector.text+="\n\nPersonality: %s\nSpecialization: %s\nAutonomy: %s\nOrder owner: %s\nLast decision: %s\nNext decision: %.1f s\nLast threat ratio: %s · target score %s\n%s" % [u.personality,u.specialization_name if u.specialization_name!="" else u.specialization,u.autonomy,u.order_owner,u.intention,maxf(0,u.next_decision-rules.get("simulation_time",0)),("%.2f" % u.threat_ratio) if u.threat_ratio>0 else "n/a",("%.1f" % u.target_score) if u.info.category=="cavalry" or u.personality=="opportunistic" else "distance priority",u.commander_effects]
        if u.ai_enabled:inspector.text+="\nAssignment: %s\nNearby support: friendly %.0f / enemy %.0f\n%s" % [u.tactical_assignment if u.tactical_assignment!="" else "Army doctrine",u.friendly_support,u.enemy_support,u.position_reason]
        if u.army_plan!="":inspector.text+="\nArmy plan: %s\nRole: %s %s" % [u.army_plan,u.army_role,u.mounted_intent]
        if not u.upgrades.is_empty():inspector.text+="\n\nAcquired abilities\n"+u.upgrade_effects
        if u.infantry_charging or u.charge_result=="bayonet impact" or (u.info.category=="infantry" and u.charge_result=="line pierced"):inspector.text+="\nBayonet charge: %s\nMomentum %.0f%% · last %.0f%%\nRun %.1f m · ready %s · cooldown %.1f s" % ["charging" if u.infantry_charging else u.charge_result,u.momentum*100,u.last_momentum*100,u.charge_distance,str(u.charge_ready),u.charge_cooldown]
        if u.ability!="":inspector.text+="\n\n"+u.ability+"\nDrill: %.0f%% · Aimed fire: ×%.2f" % [u.drill*100,u.aimed]
        if u.info.category=="artillery" and u.battery_state!="not ported":inspector.text+="\nGuns: %d / %d\nBattery: %s\nLimber/setup: %.1f / %.1f s\nReload cycle: %.1f s\nHold fire: %s" % [u.guns,u.info.guns,u.battery_state,u.limber_left,u.setup_left,u.reload_seconds,str(u.hold_fire)]
        elif u.combat_enabled and not u.ranged_capable and not (u.cavalry_simulated and u.info.category=="cavalry"):inspector.text+=("\nCrew melee only; artillery fire not ported." if u.info.category=="artillery" else "\nMelee-only shock infantry: no ranged weapon.") if u.melee_capable else "\nOutgoing combat: disabled (not ported)"
        inspector.text+="\n\nForest cover: %.0f%%\nSlope: %.3f" % [u.forest_cover*100,u.slope]
        if u.environment_state!="":inspector.text+="\n\n"+("Crossing: " if u.march_positions.is_empty() else "March: ")+u.environment_state
        if u.road!="":inspector.text+="\nRoad: "+u.road
        if u.destination!=null:inspector.text+="\nDestination: (%.1f, %.1f) m" % [u.destination.x,u.destination.y]
        if u.settling_goal!=null:inspector.text+="\nAdjusted stop: (%.1f, %.1f) m" % [u.settling_goal.x,u.settling_goal.y]
        if u.transition_left>0:inspector.text+="\nChanging to %s: %.1f s" % [u.next_formation,u.transition_left]
        inspector.text+="\n\nF4: melee · F8: range/target debug. AI button: army objectives and officer setup." if u.ai_enabled else "\n\nAI/commander effects disabled in this legacy scenario." if u.morale_simulated else "\n\nMorale/routing, cavalry combat, artillery fire and commander effects are not simulated." if u.combat_enabled else "\n\nMovement sandbox: combat and commander effects are inactive."

func configure_ai(enabled: bool,before: bool,u: Object,backend: Object) -> void:
    ai_button.visible=live_mode and enabled
    if not enabled:
        ai_dialog.hide();return
    if not ai_dialog.visible:return
    setup_label.text="Select a regiment to inspect its officer. Army objectives preserve explicit unit orders. Reroll/assignment unlock only before the first tick."
    var strategies: Array=["manual","balanced","all_out_attack","hold_the_line","skirmish"]
    for army in [0,1]:army_options[army].select(strategies.find(backend.GetArmyStrategy(army)))
    reroll_button.disabled=not before or u==null;assign_button.disabled=not before or u==null;personality_option.disabled=not before or u==null;specialty_option.disabled=not before or u==null
    autonomy_button.disabled=u==null or u.info.army!=backend.GetPlayerArmy() or not u.effective
    for option in upgrade_options.values():option.disabled=not before
    upgrade_apply.disabled=not before or u==null
    for army in [0,1]:
        var choices: OptionButton=army_commander_options[army]
        if choices.item_count==0:
            choices.add_item("No army commander");choices.set_item_metadata(0,"")
            for leader in backend.GetArmyCommanders():
                choices.add_item(leader.name);choices.set_item_metadata(choices.item_count-1,leader.id);choices.set_item_tooltip(choices.item_count-1,leader.description)
        choices.disabled=not before
        var assigned: String=backend.GetArmyCommander(army)
        for i in choices.item_count:
            var id: String=choices.get_item_metadata(i)
            choices.set_item_disabled(i,id!="" and backend.GetArmyCommander(1-army)==id)
            if id==assigned:choices.select(i)
    historical_option.disabled=not before or u==null
    historical_apply.disabled=not before or u==null
    var authored: bool=u!=null and backend.GetHistoricalDefinition(u.info.id)!=""
    personality_option.visible=not authored;specialty_option.visible=not authored;assign_button.visible=not authored
    if u!=null and backend.GetHistoricalDefinition(u.info.id)!="":
        assign_button.disabled=true;personality_option.disabled=true;specialty_option.disabled=true
    var signature: String=(str(u.info.id)+u.personality+u.specialization+str(u.upgrades) if u!=null else "none")+backend.GetCommanderRosterKey()
    if signature==ai_signature:
        if personality_option.item_count>0 and specialty_option.item_count>0:setup_label.text=backend.GetCommanderDescription(personality_option.get_item_text(personality_option.selected),specialty_option.get_item_text(specialty_option.selected))+"\nArmy objectives retain pinned player orders. Officer edits lock after tick 0."
        return
    ai_signature=signature;personality_option.clear();specialty_option.clear()
    historical_option.clear();historical_details.text="Historical identities are unique across both armies. Compatible cross-faction assignments are allowed."
    if u!=null:
        for officer in backend.GetHistoricalCommanders(u.info.id):
            historical_option.add_item(officer.name);var i:=historical_option.item_count-1
            historical_option.set_item_metadata(i,officer.id);historical_option.set_item_disabled(i,officer.assigned)
            historical_option.set_item_tooltip(i,"%s · %s\n%s · %s\n%s" % [officer.faction,officer.role,officer.personality.capitalize(),officer.specialization,officer.description])
            if officer.id==backend.GetHistoricalDefinition(u.info.id):historical_option.select(i)
        if historical_option.selected>=0:historical_details.text=historical_option.get_item_tooltip(historical_option.selected)
    for child in upgrades_box.get_children():child.queue_free()
    upgrade_options.clear()
    if u!=null:
        for upgrade in backend.GetUpgrades(u.info.id):
            var check:=CheckBox.new();check.text=upgrade.name;check.tooltip_text=upgrade.description;check.button_pressed=upgrade.selected;check.disabled=not before;upgrades_box.add_child(check);upgrade_options[upgrade.id]=check
            var description:=Label.new();description.text=upgrade.description;description.autowrap_mode=TextServer.AUTOWRAP_WORD_SMART;description.custom_minimum_size.x=500;description.add_theme_font_size_override("font_size",12);upgrades_box.add_child(description)
        for value in backend.GetPersonalities():personality_option.add_item(value)
        for value in backend.GetSpecializations(u.info.id):specialty_option.add_item(value)
        for i in personality_option.item_count:
            if personality_option.get_item_text(i)==u.personality:personality_option.select(i)
        for i in specialty_option.item_count:
            if specialty_option.get_item_text(i)==u.specialization:specialty_option.select(i)

func deployment_controls(active: bool) -> void:
    for b in [deploy_button,deploy_reset,deploy_facing,setup_save]:b.visible=active
