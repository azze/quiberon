extends Control

const RegimentCard = preload("res://scripts/campaign/regiment_card.gd")

var scroll: ScrollContainer
var roster_grid: GridContainer
var bridge: Node
var box: VBoxContainer
var message: Label
var auto_player:=false
var briefing_open := false
func _ready() -> void:
    bridge=load("res://scripts/simulation_adapter/CampaignBridge.cs").new();add_child(bridge)
    set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
    var bg:=ColorRect.new();bg.color=Color("#172b27");bg.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT);add_child(bg)
    scroll=ScrollContainer.new();scroll.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT);scroll.offset_left=36;scroll.offset_top=20;scroll.offset_right=-36;scroll.offset_bottom=-20;add_child(scroll)
    box=VBoxContainer.new();box.size_flags_horizontal=Control.SIZE_EXPAND_FILL;box.add_theme_constant_override("separation",12);scroll.add_child(box)
    if get_tree().root.get_meta("campaign_load",false):
        get_tree().root.remove_meta("campaign_load");bridge.LoadCampaign()
    if not bridge.HasCampaign():bridge.NewCampaign("1796")
    scroll.resized.connect(layout_roster)
    refresh()
func label(value: String, font_size: int = 18, parent: Node = null) -> Label:
    var field := Label.new()
    field.text = value
    field.add_theme_font_size_override("font_size", font_size)
    field.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
    (box if parent == null else parent).add_child(field)
    return field
func button(text: String,callback: Callable,parent: Node=null) -> Button:
    if parent==null:parent=box
    var b:=Button.new();b.text=text;b.custom_minimum_size.y=38;parent.add_child(b);b.pressed.connect(callback);return b
func perform(callback: Callable) -> void:
    if not callback.call():
        show_error()
        return
    refresh()

func show_error() -> void:
    message.text = bridge.Error
    message.show()
func refresh() -> void:
    var previous_scroll := scroll.scroll_vertical
    roster_grid = null
    for child in box.get_children():box.remove_child(child);child.queue_free()
    var v=JSON.parse_string(bridge.GetView());var s: Dictionary=v.state
    label("THE DEFENCE OF THE COMMONWEALTH",30);label("Spring–Summer 1796 · Kościuszko’s army · Stage %d / 6" % s.stage)
    message=label("")
    message.hide()
    var row:=HBoxContainer.new();box.add_child(row)
    var seed_input:=LineEdit.new();seed_input.text=v.seedText;seed_input.placeholder_text="Campaign seed";seed_input.tooltip_text="Campaign seed";seed_input.custom_minimum_size.x=160;row.add_child(seed_input)
    button("New run with seed",func():perform(func():return bridge.NewCampaign(seed_input.text)),row)
    button("Save campaign",func():perform(func():return bridge.SaveCampaign()),row)
    button("Main menu",func():get_tree().change_scene_to_file("res://scenes/main_menu.tscn"),row)
    if s.phase=="ended":
        label({"decisive":"Decisive Victory — The invasion collapses. The Commonwealth preserves its independence and territory.","negotiated":"Negotiated Victory — The Commonwealth survives. Heavy losses lead to a negotiated peace.","defeat":"Defeat — The invasion prevails. Surviving officers may escape into exile."}.get(s.ending,"Campaign ended"),26)
        label("Victories: %d · Recorded casualties: %d · Decisive victory requires final victory and at least %.0f%% of the fielded force’s maximum strength." % [s.history.filter(func(h):return h.winner==0).size(),s.history.reduce(func(n,h):return n+h.lost,0),s.rules.decisiveSurvival*100])
        button("New campaign",func():perform(func():return bridge.NewCampaign("1796")));return
    if s.phase=="rewards":
        label("Victory — choose one reward",25)
        for r in s.rewards:
            if r.kind=="upgrade":
                label(r.label)
                for key in r.upgrades:
                    var d: Dictionary=v.upgrades.filter(func(d):return d.id==key)[0]
                    label(d.description)
                    button("Acquire "+d.name,func():perform(func():return bridge.Claim(r.id,key)))
            else:button(r.label,func():perform(func():return bridge.Claim(r.id,"")))
        return
    if s.phase=="event":
        var e: Dictionary=v.events.filter(func(e):return e.id==s.pendingEvent)[0];label(e.title,25);label(e.text)
        for choice in e.choices:
            label(choice.description)
            button(choice.label,func():perform(func():return bridge.ChooseEvent(choice.id)))
        return
    label(v.title + " · " + v.date, 24)
    label("Objective · " + v.objective, 16)
    var deployment := HBoxContainer.new()
    deployment.add_theme_constant_override("separation", 16)
    box.add_child(deployment)
    button("Deploy for battle",func():
        if not bridge.Prepare(auto_player):
            show_error()
            return
        get_tree().root.set_meta("menu_mode","campaign");get_tree().change_scene_to_file("res://scenes/battlefield_3d.tscn"),deployment)
    var briefing_toggle := Button.new()
    briefing_toggle.name = "BriefingToggle"
    briefing_toggle.text = "Battle briefing"
    briefing_toggle.toggle_mode = true
    briefing_toggle.button_pressed = briefing_open
    deployment.add_child(briefing_toggle)
    var ai := CheckBox.new()
    ai.text = "Spectator mode · Both armies autonomous"
    ai.button_pressed = auto_player
    ai.toggled.connect(func(value): auto_player = value)
    deployment.add_child(ai)

    var briefing := HBoxContainer.new()
    briefing.name = "BattleBriefing"
    briefing.add_theme_constant_override("separation", 24)
    briefing.visible = briefing_open
    box.add_child(briefing)
    briefing_toggle.toggled.connect(func(value):
        briefing_open = value
        briefing.visible = value)
    var mission := VBoxContainer.new()
    mission.size_flags_horizontal = Control.SIZE_EXPAND_FILL
    mission.size_flags_stretch_ratio = 1.5
    briefing.add_child(mission)
    label(v.briefing, 16, mission)
    var conditions := VBoxContainer.new()
    conditions.size_flags_horizontal = Control.SIZE_EXPAND_FILL
    briefing.add_child(conditions)
    label("Known enemy · " + v.knownEnemy, 15, conditions)
    label("Weather · %s   |   Elevation features %d · Forests %d · Rivers %d · Crossings %d · Roads %d" %
        [v.weather, v.terrain.hills, v.terrain.forests, v.terrain.rivers, v.terrain.crossings, v.terrain.roads], 15, conditions)
    label("Failure · Objective lost, your army collapses, or the deadline expires.", 15, conditions)
    label("Army roster · %d / %d regiments" % [s.roster.size(),s.rules.capacity], 24)
    var resting: Array = s.get("restingRegiments", [])
    var readiness := label("%d deploying · %d resting" % [s.roster.size()-resting.size(),resting.size()], 17)
    var bonus: float = float(s.rules.get("reserveRecoveryBonus", .25))
    label("After a victory, deployed regiments replace %.0f%% of missing soldiers. Resting regiments replace %.0f%%." %
        [s.rules.autoReplenish * 100, minf(1, s.rules.autoReplenish + bonus) * 100], 15)
    roster_grid = GridContainer.new()
    roster_grid.name = "RosterCards"
    roster_grid.add_theme_constant_override("h_separation", 14)
    roster_grid.add_theme_constant_override("v_separation", 14)
    box.add_child(roster_grid)
    layout_roster()

    var officers := index_by_id(s.commanders)
    var units := index_by_id(v.units)
    var historical := index_by_id(v.historical)
    var upgrades := index_by_id(v.upgrades)
    var assigned := {}
    for regiment in s.roster:
        assigned[regiment.commanderId] = regiment.name
    for regiment in s.roster:
        var officer: Dictionary = officers[regiment.commanderId]
        var choices: Array = JSON.parse_string(bridge.CompatibleCommanders(regiment.id))
        var card := RegimentCard.new()
        card.name = "Regiment%d" % regiment.id
        card.configure(regiment, units[regiment.archetype], officer, historical.get(officer.definitionId, {}), upgrades, choices, assigned, not resting.has(regiment.id))
        card.deployment_requested.connect(func(fielded: bool):
            if not bridge.SetResting(regiment.id, not fielded):
                card.set_fielded(not fielded)
                card.show_assignment_error(bridge.Error)
                return
            if fielded:
                resting.erase(regiment.id)
            else:
                resting.append(regiment.id)
            card.set_fielded(fielded)
            card.assignment_error.hide()
            readiness.text = "%d deploying · %d resting" % [s.roster.size()-resting.size(),resting.size()])
        card.commander_requested.connect(func(id: String):
            if bridge.Assign(regiment.id, id):
                refresh()
            else:
                card.show_assignment_error(bridge.Error))
        roster_grid.add_child(card)

    label("Surviving regiments keep their officers. Officers from destroyed regiments return to reserve.", 15)
    var reserves: Array = s.commanders.filter(func(c): return not assigned.has(c.id)).map(func(c): return c.name)
    label("Reserve officers: " + (", ".join(reserves) if not reserves.is_empty() else "None"), 15)
    scroll.set_deferred("scroll_vertical", previous_scroll)

func layout_roster() -> void:
    if roster_grid == null:
        return
    var scrollbar_width := scroll.get_v_scroll_bar().get_minimum_size().x
    var gap := roster_grid.get_theme_constant("h_separation")
    roster_grid.columns = clampi(floori((scroll.size.x - scrollbar_width + gap) / (RegimentCard.MINIMUM_WIDTH + gap)), 1, 3)

static func index_by_id(items: Array) -> Dictionary:
    var indexed := {}
    for item in items:
        indexed[item.id] = item
    return indexed
