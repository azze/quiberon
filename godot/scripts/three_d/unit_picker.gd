extends AcceptDialog
## Catalogue shared by both custom rosters. Selection never changes a live battle.
signal units_added(army: int, archetype: String, amount: int)
signal test_scenario_selected(scenario: String)
const LINE_TEST := "line-test:"
const SCYTHEMEN_TEST := "scythemen-test:"
var catalogue: Array=[]
var army: int=0
var category: String="all"
var setup: Object
var choices: ItemList
var details: Label
var amount: SpinBox
var quantity: HBoxContainer
var add_selected: Button
var search: LineEdit
var filters: Dictionary={}
var faction_filter: OptionButton
var filtered: Array=[]
var test_options: HBoxContainer
var opponent: OptionButton
var line_options: HBoxContainer
var test_angle: SpinBox
var test_distance: SpinBox
var melee_options: HBoxContainer
const MELEE_MODES := ["exchanges","grouped"]
var melee_mode: OptionButton

static func is_test_scenario(id: String) -> bool:
    return id.begins_with(SCYTHEMEN_TEST) or id.begins_with(LINE_TEST)

func build_test_options(panel: VBoxContainer) -> void:
    test_options=HBoxContainer.new();panel.add_child(test_options)
    var label:=Label.new();label.text="Opponent";test_options.add_child(label)
    opponent=OptionButton.new();test_options.add_child(opponent)
    opponent.add_item("Charging Scythemen")
    opponent.add_item("Infantry line · Hold fire")
    opponent.add_item("Infantry square · Hold fire")
    opponent.add_item("Infantry column · Hold fire")
    opponent.add_item("Cavalry line · Hold position")
    opponent.add_item("Depleted infantry · Hold fire")
    line_options=HBoxContainer.new();test_options.add_child(line_options)
    var angle_label:=Label.new();angle_label.text="  Angle";line_options.add_child(angle_label)
    test_angle=SpinBox.new();line_options.add_child(test_angle)
    test_angle.min_value=-180;test_angle.max_value=180;test_angle.value=90;test_angle.suffix="°"
    test_angle.tooltip_text="0° front · ±90° flanks · 180° rear"
    var range_label:=Label.new();range_label.text="  Distance";line_options.add_child(range_label)
    test_distance=SpinBox.new();line_options.add_child(test_distance)
    test_distance.min_value=60;test_distance.max_value=250;test_distance.value=90;test_distance.suffix="m"
    test_distance.tooltip_text="Distance between formation centres"
    opponent.item_selected.connect(func(_i):show_details())
    melee_options=HBoxContainer.new();panel.add_child(melee_options)
    var melee_label:=Label.new();melee_label.text="Melee";melee_options.add_child(melee_label)
    melee_mode=create_melee_choice();melee_options.add_child(melee_mode)

static func create_melee_choice() -> OptionButton:
    var choice:=OptionButton.new()
    choice.add_item("Individual exchanges")
    choice.add_item("Grouped exchanges")
    choice.tooltip_text="Up to three attackers per defender. Surprise fades in 3 s.\nIndividual strikes every 1–3 s or grouped rolls every 2 s. In exchange modes a charging rider can hit one opponent in its path."
    return choice

func _ready() -> void:
    title="Add regiments";get_ok_button().text="Back to army"
    var panel:=VBoxContainer.new();panel.custom_minimum_size=Vector2(650,390);add_child(panel)
    build_test_options(panel)
    var scroll:=ScrollContainer.new();scroll.size_flags_vertical=Control.SIZE_EXPAND_FILL;panel.add_child(scroll)
    var box:=VBoxContainer.new();box.size_flags_horizontal=Control.SIZE_EXPAND_FILL;scroll.add_child(box)
    var bar:=HBoxContainer.new();box.add_child(bar)
    for key in ["all","infantry","cavalry","artillery"]:
        var b:=Button.new();b.text=key.capitalize();b.toggle_mode=true;bar.add_child(b);filters[key]=b
        b.pressed.connect(func():set_filter(key))
    faction_filter=OptionButton.new();box.add_child(faction_filter)
    faction_filter.item_selected.connect(func(_i):refresh())
    search=LineEdit.new();search.placeholder_text="Search regiments or factions";box.add_child(search);search.text_changed.connect(func(_text):refresh())
    var content:=HBoxContainer.new();box.add_child(content)
    choices=ItemList.new();choices.custom_minimum_size=Vector2(300,260);choices.size_flags_horizontal=Control.SIZE_EXPAND_FILL;content.add_child(choices)
    choices.item_selected.connect(func(_i):show_details())
    details=Label.new();details.custom_minimum_size.x=260;details.size_flags_horizontal=Control.SIZE_EXPAND_FILL;details.autowrap_mode=TextServer.AUTOWRAP_WORD_SMART;content.add_child(details)
    var footer:=HBoxContainer.new();panel.add_child(footer)
    quantity=HBoxContainer.new();footer.add_child(quantity)
    var label:=Label.new();label.text="Number to add";quantity.add_child(label)
    amount=SpinBox.new();amount.min_value=1;amount.max_value=64;amount.step=1;quantity.add_child(amount);amount.value_changed.connect(func(_v):show_details())
    add_selected=Button.new();add_selected.text="Add to army";footer.add_child(add_selected);add_selected.pressed.connect(confirm_add)
func open_picker(owner_setup: Object,side: int,definitions: Array) -> void:
    setup=owner_setup;army=side;amount.value=1
    title=("Blue" if army==0 else "Red")+" army — add regiments"
    open_catalogue(definitions)
func open_test_picker(definitions: Array) -> void:
    setup=null
    title="Unit testing ground"
    open_catalogue(definitions)
func open_catalogue(definitions: Array) -> void:
    catalogue=definitions
    quantity.visible=setup!=null
    test_options.visible=setup==null
    add_selected.text="Add to army" if setup!=null else "Start test"
    get_ok_button().text="Back to army" if setup!=null else "Cancel"
    var old_faction:=faction_filter.get_item_text(faction_filter.selected) if faction_filter.item_count>0 else "All factions"
    faction_filter.clear();faction_filter.add_item("All factions")
    var factions: Array=[]
    for a in catalogue:
        if not a.faction in factions:factions.append(a.faction)
    factions.sort()
    for value in factions:faction_filter.add_item(value)
    for i in faction_filter.item_count:
        if faction_filter.get_item_text(i)==old_faction:faction_filter.select(i)
    set_filter(category);popup_centered_clamped(Vector2i(840,540),.95)
func set_filter(value: String) -> void:
    category=value
    for key in filters:filters[key].button_pressed=key==category
    refresh()
func refresh() -> void:
    var previous: String=filtered[choices.get_selected_items()[0]].id if not choices.get_selected_items().is_empty() else ""
    filtered=catalogue.filter(func(a):return (category=="all" or a.category==category) and (faction_filter.selected<=0 or a.faction==faction_filter.get_item_text(faction_filter.selected)) and (search.text.is_empty() or (a.name+" "+a.faction).to_lower().contains(search.text.to_lower())))
    choices.clear();var index:=0
    for a in filtered:
        choices.add_item(a.name)
        if a.id==previous:index=choices.item_count-1
    if not filtered.is_empty():choices.select(index)
    show_details()
func show_details() -> void:
    line_options.visible=opponent.selected>0
    var selected:=choices.get_selected_items();add_selected.disabled=selected.is_empty()
    melee_options.visible=setup==null and not selected.is_empty() and filtered[selected[0]].category!="artillery"
    if selected.is_empty():details.text="No matching regiments.";return
    var a: Dictionary=filtered[selected[0]]
    var weapon: String="Range %.0f m · Reload %.1f s" % [a.range,a.reload] if a.range>0 else "Close combat; no ranged weapon"
    if a.get("magazine_capacity",0)>0:
        weapon="Range %.0f m · Shot interval %.1f s\n%d shots per rifle · Reload %.1f s" % [a.range,a.cycle,a.magazine_capacity,a.reload]
    details.text="%s\n%s · %s\n\nStrength %d · Speed %.1f m/s · Melee %d\n%s\nFormations: %s\n\n%s" % [a.name,a.faction,a.category.capitalize(),a.maximum,a.speed,a.melee_skill,weapon,", ".join(a.formations),a.ability]
    if setup==null:
        if opponent.selected>0:
            details.text+="\n\nBoth sides hold fire. Red stays put and fights back in melee. Set 0° for the front, ±90° for either flank or 180° for the rear."
            if opponent.selected==5:details.text+="\n144 soldiers at 60 cohesion. Try a rear attack at 180° through the gaps between companies."
            if a.category=="cavalry":details.text+="\n\nRight-click Red to attack. Riders charge automatically. Space runs and R resets."
            elif a.category=="infantry":details.text+="\n\nStart paused. Press B to charge, then Space to run. R resets."
        else:
            details.text+="\n\nYou control this unit. One Scythemen regiment will charge it across open ground. The battle starts paused."
        return
    var existing:=int(setup.counts[army][a.id].value)
    var total: int=setup.roster_total(0)+setup.roster_total(1)
    var copies:=2 if setup.symmetric.button_pressed else 1
    var fits: bool=existing+int(amount.value)<=int(setup.per_type_input.value) and total+int(amount.value)*copies<=int(setup.total_input.value) and not (army==1 and setup.symmetric.button_pressed)
    add_selected.disabled=not fits
    details.text+="\n\nIn this army: %d\nTotal regiments: %d / %d%s" % [existing,total,int(setup.total_input.value),"\nSymmetric rosters: also adds to Red." if copies==2 else ""]
    if not fits:details.text+="\nCannot add: army locked or regiment limit reached."
func confirm_add() -> void:
    show_details()
    if add_selected.disabled:return
    var id: String=filtered[choices.get_selected_items()[0]].id
    hide()
    if setup==null:
        var scenario:=SCYTHEMEN_TEST+id
        if opponent.selected>0:
            scenario=LINE_TEST+"%s:%d:%d" % [id,int(test_angle.value),int(test_distance.value)]
            scenario+=["",":square",":column",":cavalry",":depleted"][opponent.selected-1]
        if melee_options.visible:
            if melee_mode.selected>0:scenario+=":"+MELEE_MODES[melee_mode.selected]
        test_scenario_selected.emit(scenario)
    else:units_added.emit(army,id,int(amount.value))
