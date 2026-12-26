extends Control
signal closed

const Data = preload("template_data.gd")
const Preview = preload("preview.gd")
const GOLD = Color("#eed59a")
const MUTED = Color("#aac4bb")
const EXPAND = Control.SIZE_EXPAND_FILL
const SECTIONS = ["Identity & appearance","Organisation","Weapons","Melee","Mobility","Morale & cohesion","Terrain","Special ability"]
var bridge = preload("res://scripts/simulation_adapter/UnitDesignerBridge.cs").new()
var library := {}
var draft := {}
var baseline := {}
var selected_id := ""
var dirty := false
var undo_stack := []
var redo_stack := []
var page := PanelContainer.new()
var search := LineEdit.new()
var filter := OptionButton.new()
var list := ItemList.new()
var section := OptionButton.new()
var form := VBoxContainer.new()
var title := Label.new()
var status := Label.new()
var source := Label.new()
var preview := Preview.new()
var scale_choice := OptionButton.new()
var formation := OptionButton.new()
var dimensions := Label.new()
var against := OptionButton.new()
var stats := GridContainer.new()
var odds := Label.new()
var conditions := AcceptDialog.new()
var fighters := []
var refresh := Timer.new()
var save: Button
var remove: Button
var undo: Button
var redo: Button
var test: Button
var lab: Button
var export_button: Button
var last_report := ""
var last_settings := {}
var valid_json := ""
var preview_key := []

func panel(parent: Control, color: String, padding: int) -> VBoxContainer:
    var node := PanelContainer.new()
    parent.add_child(node)
    var style := StyleBoxFlat.new()
    style.bg_color = Color(color)
    style.set_content_margin_all(padding)
    style.set_corner_radius_all(6)
    node.add_theme_stylebox_override("panel",style)
    var box := VBoxContainer.new()
    box.add_theme_constant_override("separation",8)
    node.add_child(box)
    return box

func row(parent: Control) -> HBoxContainer:
    var box := HBoxContainer.new()
    box.add_theme_constant_override("separation",8)
    parent.add_child(box)
    return box

func label(parent: Control, text: String, color := MUTED, size_px := 15) -> Label:
    var node := Label.new()
    node.text = text
    node.add_theme_color_override("font_color",color)
    node.add_theme_font_size_override("font_size",size_px)
    parent.add_child(node)
    return node

func note(text: String) -> void:
    label(form,text).autowrap_mode = TextServer.AUTOWRAP_WORD_SMART

func button(parent: Control, text: String, callback: Callable) -> Button:
    var node := Button.new()
    node.text = text
    node.custom_minimum_size.y = 34
    parent.add_child(node)
    node.pressed.connect(callback)
    return node

func choice(parent: Control, node: OptionButton, options: Array) -> void:
    node.fit_to_longest_item = false
    node.clip_text = true
    node.size_flags_horizontal = EXPAND
    node.custom_minimum_size.y = 34
    parent.add_child(node)
    for option in options: node.add_item(option)

func _ready() -> void:
    set_anchors_and_offsets_preset(PRESET_FULL_RECT)
    mouse_filter = MOUSE_FILTER_STOP
    add_child(page)
    page.set_anchors_and_offsets_preset(PRESET_FULL_RECT)
    page.add_theme_stylebox_override("panel",StyleBoxEmpty.new())
    var outer := ScrollContainer.new()
    page.add_child(outer)
    var content := panel(outer,"#11231f",16)
    content.get_parent().size_flags_horizontal = EXPAND
    content.get_parent().size_flags_vertical = EXPAND
    var header := row(content)
    button(header,"← Back",func(): confirm_discard(func(): closed.emit()))
    label(header,"Unit Designer",GOLD,26).size_flags_horizontal = EXPAND
    var create := MenuButton.new()
    create.text = "+ New unit"
    create.flat = false
    header.add_child(create)
    for preset in Data.PRESETS: create.get_popup().add_item(preset)
    create.get_popup().index_pressed.connect(func(i): confirm_discard(func(): new_unit(Data.PRESETS.values()[i])))
    button(header,"Duplicate",copy_draft)
    undo = button(header,"Undo",func(): restore(undo_stack,redo_stack))
    redo = button(header,"Redo",func(): restore(redo_stack,undo_stack))
    button(header,"Import",func(): confirm_discard(func(): files(true)))
    export_button = button(header,"Export",func(): files(false))
    remove = button(header,"Delete",delete_unit)
    save = button(header,"Save unit",save_unit)
    save.add_theme_color_override("font_color",GOLD)
    save.custom_minimum_size.x = 112

    var body := row(content)
    body.size_flags_vertical = EXPAND
    var left := panel(body,"#1b342e",12)
    left.get_parent().custom_minimum_size.x = 242
    label(left,"UNIT LIBRARY",GOLD)
    search.placeholder_text = "Search unit or faction"
    search.clear_button_enabled = true
    left.add_child(search)
    search.text_changed.connect(func(_value): fill_list())
    choice(left,filter,["All units","My units","Infantry","Cavalry","Artillery"])
    filter.item_selected.connect(func(_i): fill_list())
    list.size_flags_vertical = EXPAND
    list.add_theme_constant_override("v_separation",7)
    list.add_theme_font_size_override("font_size",14)
    left.add_child(list)
    list.item_selected.connect(func(i):
        var id = list.get_item_metadata(i)
        if id == selected_id: return
        confirm_discard(func(): select_unit(id)))
    label(left,"◆  Saved custom unit",MUTED,14)
    var middle := panel(body,"#1b342e",16)
    middle.get_parent().size_flags_horizontal = EXPAND
    middle.get_parent().custom_minimum_size.x = 360
    middle.add_child(title)
    title.add_theme_font_size_override("font_size",22)
    title.clip_text = true
    middle.add_child(source)
    source.add_theme_color_override("font_color",MUTED)
    source.add_theme_font_size_override("font_size",14)
    source.clip_text = true
    choice(middle,section,SECTIONS)
    section.item_selected.connect(func(_i): build_form())
    var scroll := ScrollContainer.new()
    scroll.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
    scroll.size_flags_vertical = EXPAND
    middle.add_child(scroll)
    form.size_flags_horizontal = EXPAND
    form.add_theme_constant_override("separation",9)
    scroll.add_child(form)
    var right := panel(body,"#1b342e",14)
    right.get_parent().size_flags_horizontal = EXPAND
    right.get_parent().custom_minimum_size.x = 390
    var toolbar := row(right)
    label(toolbar,"PREVIEW",GOLD)
    choice(toolbar,scale_choice,["Model","Company","Full unit"])
    scale_choice.item_selected.connect(func(i): preview.reset_view(i); render_preview())
    choice(toolbar,formation,[])
    formation.item_selected.connect(func(_i): render_preview())
    right.add_child(preview)
    preview.size_flags_vertical = EXPAND
    preview.custom_minimum_size.y = 145
    right.add_child(dimensions)
    dimensions.add_theme_color_override("font_color",MUTED)
    dimensions.add_theme_font_size_override("font_size",14)
    dimensions.clip_text = true
    var versus := row(right)
    label(versus,"COMPARE",GOLD)
    choice(versus,against,[])
    against.item_selected.connect(func(_i): compare())
    button(versus,"Differences",show_differences)
    right.add_child(stats)
    stats.columns = 3
    for i in 6:
        var cell := label(stats,"",Color.WHITE,14)
        cell.size_flags_horizontal = EXPAND
        cell.clip_text = true
    var duel := row(right)
    duel.add_child(odds)
    odds.size_flags_horizontal = EXPAND
    odds.add_theme_color_override("font_color",GOLD)
    odds.add_theme_font_size_override("font_size",15)
    button(duel,"Duel settings",func(): conditions.popup_centered())
    var actions := row(right)
    test = button(actions,"Testing Ground",open_test)
    lab = button(actions,"1v1 Matchup Lab",open_lab)
    for b in [test,lab]: b.size_flags_horizontal = EXPAND
    content.add_child(status)
    status.clip_text = true
    status.add_theme_font_size_override("font_size",15)
    build_conditions()
    add_child(refresh)
    refresh.one_shot = true
    refresh.timeout.connect(validate)
    reload_library()
    var warning: String = bridge.ErrorText
    if not library.has("infantry"):
        message(warning,true)
        return
    select_unit("infantry")
    if not warning.is_empty(): message("Skipped unreadable templates · "+warning,true)

func message(text: String, error := false) -> void:
    status.text = text.get_slice("\n",0)
    status.tooltip_text = text
    status.add_theme_color_override("font_color",Color("#ffb099") if error else MUTED)

func reload_library() -> void:
    var opponent = against.get_selected_metadata() if against.item_count else "infantry"
    library.clear()
    against.clear()
    for a in JSON.parse_string(bridge.ListUnits()):
        library[a.id] = Data.normalize(a)
        against.add_item(a.name)
        against.set_item_metadata(against.item_count-1,a.id)
        if a.id == opponent: against.select(against.item_count-1)
    if bridge.ErrorText != "": message(bridge.ErrorText,true)
    fill_list()

func fill_list() -> void:
    list.clear()
    for custom in [true,false]:
        for a in library.values():
            if a.id.begins_with("custom_") != custom: continue
            if filter.selected == 1 and not custom: continue
            if filter.selected >= 2 and a.category != filter.text.to_lower(): continue
            if not search.text.is_empty() and not (a.name+" "+a.faction).to_lower().contains(search.text.to_lower()): continue
            var i = list.add_item(("◆  " if custom else "") + a.name)
            list.set_item_metadata(i,a.id)
            list.set_item_tooltip(i,a.name+" · "+a.faction)
            if custom: list.set_item_custom_fg_color(i,GOLD)
            if a.id == selected_id: list.select(i)
    list.ensure_current_is_visible()

func select_unit(id: String) -> void:
    var unit: Dictionary = library[id].duplicate(true)
    if not id.begins_with("custom_"):
        unit.id = bridge.NewId()
        unit.name = unit.name.left(57)+" · Copy"
    begin(unit,id,false)

func new_unit(id: String) -> void:
    var unit: Dictionary = library[id].duplicate(true)
    unit.id = bridge.NewId()
    unit.name = "New "+unit.category
    begin(unit,"",true)

func begin(unit: Dictionary, id: String, changed: bool) -> void:
    selected_id = id
    draft = unit
    baseline = draft.duplicate(true)
    dirty = changed
    undo_stack.clear()
    redo_stack.clear()
    section.select(0)
    formation.clear()
    fill_list()
    build_form()
    validate()

func copy_draft() -> void:
    var unit := draft.duplicate(true)
    unit.id = bridge.NewId()
    unit.name = unit.name.left(57)+" · Copy"
    begin(unit,"",true)

func confirm(text: String, action: Callable) -> void:
    var dialog := ConfirmationDialog.new()
    dialog.dialog_text = text
    add_child(dialog)
    dialog.confirmed.connect(action)
    dialog.canceled.connect(fill_list)
    dialog.visibility_changed.connect(func():
        if not dialog.visible: dialog.queue_free())
    dialog.popup_centered()

func confirm_discard(action: Callable) -> void:
    if dirty: confirm("Discard unsaved changes to "+draft.name+"?",action)
    else: action.call()

func save_unit() -> void:
    refresh.stop()
    if not bridge.Store(Data.encode(draft)):
        message(bridge.ErrorText,true)
        return
    search.clear()
    filter.select(0)
    reload_library()
    selected_id = draft.id
    baseline = draft.duplicate(true)
    dirty = false
    fill_list()
    build_form()
    validate()
    message("Saved "+draft.name+"  ·  Available in Custom Battle, Testing Ground and Matchup Lab.")

func delete_unit() -> void:
    confirm("Delete "+draft.name+" from your library? Saved battles keep their own copies.",func():
        if not bridge.Remove(draft.id): message(bridge.ErrorText,true); return
        reload_library()
        select_unit("infantry"))

func files(importing: bool) -> void:
    var dialog := FileDialog.new()
    add_child(dialog)
    dialog.access = FileDialog.ACCESS_FILESYSTEM
    dialog.file_mode = FileDialog.FILE_MODE_OPEN_FILE if importing else FileDialog.FILE_MODE_SAVE_FILE
    dialog.filters = PackedStringArray(["*.json ; Unit template"])
    if not importing: dialog.current_file = draft.name.validate_filename()+".json"
    dialog.file_selected.connect(func(path):
        if importing: import_unit(path)
        else: export_unit(path))
    dialog.visibility_changed.connect(func():
        if not dialog.visible: dialog.queue_free())
    dialog.popup_centered_ratio(.75)

func import_unit(path: String) -> void:
    var file := FileAccess.open(path,FileAccess.READ)
    if file == null or file.get_length() > 65536: message("Choose a readable template of at most 64 KB.",true); return
    var json: String = bridge.Check(file.get_as_text())
    if json.is_empty(): message(bridge.ErrorText,true); return
    var unit: Dictionary = Data.normalize(JSON.parse_string(json).unit)
    unit.id = bridge.NewId()
    begin(unit,"",true)
    message("Imported as a new draft. Save to add it to your library.")

func export_unit(path: String) -> void:
    var json: String = bridge.Check(Data.encode(draft))
    if json.is_empty(): message(bridge.ErrorText,true); return
    var file := FileAccess.open(path,FileAccess.WRITE)
    if file == null or not file.store_string(json): message("Could not write "+path,true); return
    message("Exported to "+path)

func field(caption: String) -> HBoxContainer:
    var box := row(form)
    var tag := label(box,caption,Color.WHITE)
    tag.custom_minimum_size.x = 143
    return box

func pick(caption: String, key: String, options: Array, current: String, names: Array = []) -> void:
    var menu := OptionButton.new()
    choice(field(caption),menu,[])
    for i in options.size():
        var text: String = names[i] if names.size() else options[i].capitalize()
        menu.add_item(text if text else "None")
    menu.select(options.find(current))
    menu.disabled = options.size() == 1
    menu.tooltip_text = menu.text
    menu.item_selected.connect(func(i): edit(key,options[i],true))

func text_field(caption: String, key: String, limit: int) -> void:
    var input := LineEdit.new()
    input.max_length = limit
    input.text = draft[key]
    input.size_flags_horizontal = EXPAND
    field(caption).add_child(input)
    input.text_changed.connect(func(value): edit(key,value))

func numeric(spec: Array) -> void:
    var key: String = spec[0]
    var box := field(spec[1])
    var input := SpinBox.new()
    input.min_value = spec[2] if spec.size()>2 else 0
    input.max_value = spec[3] if spec.size()>3 else 10
    input.step = spec[4] if spec.size()>4 else .01
    var w := key.begins_with("weapon.")
    var name_key := key.get_slice(".",1) if w else key
    var original = (baseline.weapon if w else baseline).get(name_key) if not w or baseline.weapon else null
    var value = (draft.weapon if w else draft)[name_key]
    input.value = value
    input.size_flags_horizontal = EXPAND
    input.tooltip_text = "%s  ·  %s – %s" % [key,input.min_value,input.max_value]
    box.add_child(input)
    var reset := button(box,"↶",func(): input.value = original)
    reset.tooltip_text = "Reset to "+str(original)
    reset.disabled = original == null or original == value
    input.value_changed.connect(func(v):
        reset.disabled = original == null or original == v
        edit(key,v))

func build_form() -> void:
    for old in form.get_children():
        form.remove_child(old)
        old.queue_free()
    form.get_parent().scroll_vertical = 0
    var cat: String = draft.category
    match section.selected:
        0:
            text_field("Unit name","name",64)
            text_field("Map symbol","symbol",4)
            var factions = ["Generic"] + preview.profiles.factions.keys()
            if draft.faction not in factions: factions.append(draft.faction)
            pick("Faction","faction",factions,draft.faction,factions)
            var equipment := []
            var names := []
            for unit in library.values():
                if unit.category == cat and not unit.id.begins_with("custom_"):
                    if cat=="artillery" and (unit.weapon.id=="rocket") != (draft.weapon.id=="rocket"): continue
                    equipment.append(unit.id)
                    names.append(unit.name)
            pick("Equipment","visualProfile",equipment,draft.visualProfile,names)
            note("Faction sets the coat and facings. Equipment changes the model. Select Weapons for combat stats.")
            label(form,"DESCRIPTION",GOLD)
            var description := TextEdit.new()
            description.wrap_mode = TextEdit.LINE_WRAPPING_BOUNDARY
            description.custom_minimum_size.y = 90
            description.text = draft.ability
            form.add_child(description)
            description.text_changed.connect(func(): edit("ability",description.text))
        1:
            numeric(["strength","Crew" if cat=="artillery" else "Strength",4,400,1])
            if cat == "artillery": numeric(["guns","Guns",1,24,1])
            var roles: Array = Data.ROLES[cat] if cat!="infantry" or draft.weapon else ["assault"]
            if draft.weapon and draft.weapon.id == "girardoni": roles = ["skirmisher","rifles"]
            pick("Tactical role","role",roles,draft.role)
            if cat == "infantry" and not Data.loose(draft):
                for tag in ["grenadier","citizen"]:
                    var check := CheckBox.new()
                    check.text = "Grenadier companies" if tag == "grenadier" else "Citizen troops"
                    check.button_pressed = tag in draft.tags
                    form.add_child(check)
                    check.toggled.connect(func(on): edit("tag."+tag,on,true))
            if Data.companies(draft) or cat == "cavalry":
                var toggle := CheckBox.new()
                var optional := "square" if cat=="infantry" else "column"
                toggle.text = "Allow "+optional+" formation"
                toggle.button_pressed = optional in draft.formations
                form.add_child(toggle)
                toggle.toggled.connect(func(on): edit("allow."+optional,on,true))
            pick("Start formation","defaultFormation",draft.formations,draft.defaultFormation)
            note("Available formations  ·  "+", ".join(draft.formations))
            note("Preview any formation on the right. Only the starting formation changes deployment.")
        2:
            if cat == "cavalry":
                note("Mounted troops use melee weapons. Edit their charge and pursuit under Melee.")
                return
            var weapon: Dictionary = draft.weapon if draft.weapon else {}
            var choices := ["round_shot","shell","rocket"] if cat=="artillery" else ["musket","rifle","girardoni",""]
            pick("Weapon","loadout",choices,weapon.get("id",""))
            if not weapon:
                note("Melee only. Selecting a firearm enables ranged combat.")
                return
            numeric(["weapon.range","Range · m",1,1500,1])
            numeric(["weapon.reloadSeconds","Reload · s",.1,300,.1])
            if weapon.id != "round_shot": numeric(["weapon.accuracy","Accuracy ×",.01,10,.01])
            if cat=="artillery":
                numeric(["projectilePower","Projectile power ×"])
                if weapon.id!="rocket": numeric(["canisterRange","Canister · m",0,1500,1])
            else:
                numeric(["weapon.volleyFraction","Volley shock ×" if weapon.id=="girardoni" else "Volley fraction",.01,1,.01])
                if weapon.id == "girardoni":
                    numeric(["weapon.magazineCapacity","Magazine",1,100,1])
                    numeric(["weapon.cycleSeconds","Shot interval · s",.1,60,.1])
                    note("Repeating rifles use individual magazines in every formation.")
                elif Data.loose(draft):
                    var custom := CheckBox.new()
                    custom.text = "Set loose volley participation"
                    custom.button_pressed = draft.looseVolleyParticipation != null
                    form.add_child(custom)
                    custom.toggled.connect(func(on): edit("looseVolleyParticipation",.5 if on else null,true))
                    if custom.button_pressed: numeric(["looseVolleyParticipation","Participation",.01,1,.01])
            note("Changing weapon loads its standard values.")
        3:
            for spec in Data.MELEE: numeric(spec)
            if cat=="cavalry":
                numeric(["chargeSpeed","Charge speed ×",.1,5,.01])
                numeric(["impact","Impact ×"])
            note("Melee skill is compared with the opponent in each exchange. Open Duel settings to vary fatigue, morale and cohesion.")
        4:
            for spec in Data.MOVEMENT: numeric(spec)
            if cat=="artillery":
                numeric(["setupSeconds","Deployment · s",0,180,.1])
                numeric(["limberSeconds","Limbering · s",0,180,.1])
            note("Lower time and loss factors improve manoeuvres.")
        5:
            for spec in Data.MORALE: numeric(spec)
            note("Higher discipline reduces morale loss. Lower defensive resolve factors reduce shock while prepared in line.")
        6:
            for spec in Data.TERRAIN: numeric(spec)
            note("Lower penalties reduce the effects of woodland. Woodland skill is under Melee.")
        7:
            var traits: Array = Data.TRAITS[cat].duplicate()
            if not draft.weapon: traits.erase("aimed")
            pick("Special ability","trait",traits,draft.trait)
            note(Data.NOTES[draft.trait])
            note("One ability per template. Commander specializations are assigned separately during deployment.")

func edit(key: String, value: Variant, rebuild := false) -> void:
    undo_stack.append(draft.duplicate(true))
    if undo_stack.size()>80: undo_stack.pop_front()
    redo_stack.clear()
    if key == "loadout":
        Data.set_weapon(draft,value,library)
    elif key.begins_with("weapon."):
        draft.weapon[key.get_slice(".",1)] = value
    elif key.begins_with("tag.") or key.begins_with("allow."):
        var tag := key.get_slice(".",1)
        var values: Array = draft.tags if key.begins_with("tag.") else draft.formations
        if value: values.append(tag)
        else: values.erase(tag)
        if tag=="grenadier": Data.reorganize(draft)
        if draft.defaultFormation not in draft.formations: draft.defaultFormation = draft.formations[0]
    else:
        draft[key] = value
        if key == "role": Data.reorganize(draft)
        if key == "trait" and value == "rapid":
            draft.setupSeconds = library.french_horse_artillery.setupSeconds
            draft.limberSeconds = library.french_horse_artillery.limberSeconds
    if key in ["defaultFormation","role","loadout"]: formation.clear()
    dirty = true
    if rebuild: build_form()
    refresh.start(.12)

func restore(stack: Array, other: Array) -> void:
    if stack.is_empty(): return
    other.append(draft)
    draft = stack.pop_back()
    dirty = selected_id == "" or draft != baseline
    formation.clear()
    build_form()
    validate()

func validate() -> void:
    refresh.stop()
    valid_json = bridge.Check(Data.encode(draft))
    var failed := valid_json.is_empty()
    for b in [lab,test,save,export_button]: b.disabled = failed
    undo.disabled = undo_stack.is_empty()
    redo.disabled = redo_stack.is_empty()
    remove.disabled = not selected_id.begins_with("custom_")
    title.text = draft.name + ("  *" if dirty else "")
    source.text = draft.category.capitalize()+"   /   "+("Saved template" if not remove.disabled else "New template · originals stay unchanged")
    if failed:
        message(bridge.ErrorText,true)
        odds.text = "Check your draft"
        return
    message("Unsaved changes  ·  You can test this draft before saving." if dirty else "Select a unit to edit or start with a preset. Drag the preview to rotate and scroll to zoom.")
    var active := formation.text.to_lower()
    formation.clear()
    for key in draft.formations: formation.add_item(key.capitalize())
    formation.select(draft.formations.find(active if active in draft.formations else draft.defaultFormation))
    scale_choice.set_item_text(1,{"cavalry":"Squadron","infantry":"Company","artillery":"Gun crew"}[draft.category])
    var single: bool = draft.category=="infantry" and not Data.companies(draft)
    scale_choice.set_item_disabled(1,single)
    if single and scale_choice.selected == 1: scale_choice.select(2)
    render_preview()
    compare()

func render_preview() -> void:
    if valid_json.is_empty(): return
    var key := [draft.category,draft.visualProfile,draft.faction,draft.strength,draft.guns,
        draft.role,Data.companies(draft),formation.text,scale_choice.selected]
    if preview_key == key: return
    var result: Dictionary = bridge.Preview(valid_json,formation.text.to_lower())
    if result.is_empty(): message(bridge.ErrorText,true); return
    preview_key = key
    preview.display(draft,result,scale_choice.selected)
    var group: String = {"cavalry":"squadrons","infantry":"companies","artillery":"guns"}[draft.category]
    var count: int = draft.guns if draft.category=="artillery" else result.sections
    var organisation := "%d %s" % [count,group] if count>0 else "1 detachment"
    dimensions.text = "%d troops  ·  %s  ·  %.1f × %.1f m" % [draft.strength,organisation,result.width,result.depth]

func build_conditions() -> void:
    conditions.title = "Individual duel · mutual exchange"
    add_child(conditions)
    var box := VBoxContainer.new()
    box.name = "DuelBox"
    conditions.add_child(box)
    label(box,"Open ground, face to face, no supporting attackers or commander.")
    for side in ["Draft","Opponent"]:
        var line := row(box)
        label(line,side,GOLD).custom_minimum_size.x = 82
        var state := {}
        for key in ["cohesion","fatigue"]:
            label(line,key.capitalize())
            var input := SpinBox.new()
            input.value = 100 if key == "cohesion" else 0
            input.max_value = 100
            input.value_changed.connect(func(_value): compare())
            line.add_child(input)
            state[key] = input
        state.morale = OptionButton.new()
        choice(line,state.morale,["Steady","Shaken","Wavering","Routing","Rallying"])
        state.morale.custom_minimum_size.x = 130
        state.morale.item_selected.connect(func(_i): compare())
        fighters.append(state)
    label(box,"Chance of a kill per exchange, not the probability of winning a battle.")
    label(box,"",GOLD,18).name = "Result"

func compare() -> void:
    if valid_json.is_empty(): return
    var enemy: Dictionary = library[against.get_selected_metadata()].duplicate(true)
    enemy.id = bridge.NewId()
    var a = fighters[0]
    var b = fighters[1]
    var result = bridge.Duel(valid_json,Data.encode(enemy),a.cohesion.value,a.fatigue.value,a.morale.selected,
        b.cohesion.value,b.fatigue.value,b.morale.selected)
    if result.is_empty(): message(bridge.ErrorText,true); return
    var index := 0
    for key in ["strength","speed","meleeSkill","initialMorale","range","reloadSeconds"]:
        var left = draft.get(key,(draft.weapon if draft.weapon else {}).get(key,0))
        var right = enemy.get(key,(enemy.weapon if enemy.weapon else {}).get(key,0))
        var caption: String = {"strength":"Troops","speed":"m/s","meleeSkill":"Skill","initialMorale":"Morale","range":"Range","reloadSeconds":"Reload"}[key]
        var cell: Label = stats.get_child(index)
        cell.text = "%s %s / %s" % [caption,format_value(left),format_value(right)]
        cell.tooltip_text = "Draft / opponent   ·   "+cell.text
        cell.add_theme_color_override("font_color",GOLD if left!=right else MUTED)
        index += 1
    odds.text = "Kill per exchange\n%.1f%%   /   %.1f%%" % [result[2]*100,result[3]*100]
    conditions.get_node("DuelBox/Result").text = "Skills %s vs %s     ·     %s" % [result[0],result[1],odds.text.replace("\n","   ")]

func format_value(value: Variant) -> String:
    if value == null or str(value).is_empty(): return "—"
    if value is float: return str(value).trim_suffix(".0")
    if value is Array: return ", ".join(value)
    return str(value)

func show_differences() -> void:
    var dialog := AcceptDialog.new()
    add_child(dialog)
    dialog.title = "Template differences"
    var scroll := ScrollContainer.new()
    dialog.add_child(scroll)
    var grid := GridContainer.new()
    grid.columns = 4
    grid.add_theme_constant_override("h_separation",24)
    scroll.add_child(grid)
    grid.size_flags_horizontal = EXPAND
    var enemy: Dictionary = library[against.get_selected_metadata()]
    for title_text in ["Setting","Draft","Opponent","Draft − opponent"]: label(grid,title_text,GOLD)
    for group in ["unit","weapon"]:
        var left = draft if group=="unit" else draft.weapon
        var right = enemy if group=="unit" else enemy.weapon
        if not left: left = {}
        if not right: right = {}
        var keys: Array = left.keys()
        for key in right:
            if key not in keys: keys.append(key)
        for key in keys:
            if group=="unit" and key in ["id","weapon","ability"]: continue
            var a = left.get(key)
            var b = right.get(key)
            if a==b: continue
            var delta := ""
            if (a is float or a is int) and (b is float or b is int):
                delta = ("+" if a>b else "")+format_value(snappedf(a-b,.0001))
            var field_name: String = key.to_snake_case().capitalize()
            label(grid,("Weapon  ·  " if group=="weapon" else "")+field_name)
            label(grid,format_value(a),Color.WHITE)
            label(grid,format_value(b),Color.WHITE)
            label(grid,delta,GOLD)
    if grid.get_child_count()==4: label(grid,"Identical settings")
    dialog.visibility_changed.connect(func():
        if not dialog.visible: dialog.queue_free())
    dialog.popup_centered_clamped(Vector2i(890,540),.92)

func open_lab() -> void:
    validate()
    if valid_json.is_empty(): return
    var screen = load("res://scenes/matchup.tscn").instantiate()
    var trial := draft.duplicate(true)
    trial.id = bridge.NewId() # Allow comparison against this template's last saved revision.
    screen.draft = Data.encode(trial)
    screen.opponent = against.get_selected_metadata()
    screen.previous = last_report
    screen.settings = last_settings
    screen.return_to_designer.connect(func():
        last_report = screen.previous
        last_settings = screen.settings
        screen.queue_free()
        page.show())
    page.hide()
    add_child(screen)

func open_test() -> void:
    validate()
    if valid_json.is_empty(): return
    var viewer = load("res://scenes/battlefield_3d.tscn").instantiate()
    viewer.live_scenario = "scythemen-test:"+draft.id
    viewer.designer_draft = valid_json
    viewer.return_to_designer.connect(func():
        viewer.queue_free()
        page.show())
    page.hide()
    add_child(viewer)
