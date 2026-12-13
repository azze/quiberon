extends PanelContainer

signal commander_requested(commander_id: String)
signal deployment_requested(fielded: bool)

const Art = preload("res://scripts/campaign/roster_art.gd")
const PAPER := Color("#fcf1dc")
const MUTED := Color("#ead7c4")
const MINIMUM_WIDTH := 326
static var bold: FontVariation
var change_button: MenuButton
var assignment_error: Label
var deployment_toggle: CheckButton

func configure(regiment: Dictionary, unit: Dictionary, officer: Dictionary, historical: Dictionary,
        upgrade_defs: Dictionary, choices: Array, assigned_regiments: Dictionary, fielded: bool = true) -> void:
    var palette: Array = Art.palette(regiment.faction)
    var accent := Color(palette[2])
    var frame := _style(Color(palette[1]), accent, 10, 14)
    frame.border_width_top = 3
    add_theme_stylebox_override("panel", frame)
    custom_minimum_size.x = MINIMUM_WIDTH
    size_flags_horizontal = Control.SIZE_EXPAND_FILL

    var content := VBoxContainer.new()
    content.add_theme_constant_override("separation", 9)
    add_child(content)
    var faction_row := HBoxContainer.new()
    faction_row.add_theme_constant_override("separation", 8)
    content.add_child(faction_row)
    var flag := Art.new()
    flag.subject = "flag"
    flag.banner = palette[0]
    flag.accent = accent
    flag.name = "FactionFlag"
    flag.custom_minimum_size = Vector2(30, 20)
    flag.size_flags_vertical = Control.SIZE_SHRINK_CENTER
    flag.tooltip_text = regiment.faction
    faction_row.add_child(flag)
    var faction := _label(faction_row, regiment.faction, 13, MUTED)
    faction.size_flags_horizontal = Control.SIZE_EXPAND_FILL
    deployment_toggle = CheckButton.new()
    deployment_toggle.name = "FieldRegiment"
    deployment_toggle.add_theme_font_size_override("font_size", 13)
    deployment_toggle.tooltip_text = "Rest this regiment to recover more of its missing strength after a victory."
    faction_row.add_child(deployment_toggle)
    set_fielded(fielded)
    deployment_toggle.toggled.connect(func(value: bool): deployment_requested.emit(value))

    var heading := HBoxContainer.new()
    heading.add_theme_constant_override("separation", 12)
    heading.custom_minimum_size.y = 62
    content.add_child(heading)
    var title := _label(heading, regiment.name, 21, PAPER, true)
    title.name = "RegimentName"
    title.size_flags_horizontal = Control.SIZE_EXPAND_FILL
    title.size_flags_vertical = Control.SIZE_SHRINK_CENTER
    var readiness := VBoxContainer.new()
    readiness.custom_minimum_size.x = 76
    readiness.size_flags_vertical = Control.SIZE_SHRINK_CENTER
    readiness.add_theme_constant_override("separation", 4)
    heading.add_child(readiness)
    var strength := _label(readiness, "%d/%d" % [regiment.strength, regiment.maximum], 19, PAPER, true)
    strength.name = "Strength"
    strength.horizontal_alignment = HORIZONTAL_ALIGNMENT_RIGHT
    var fill := ProgressBar.new()
    fill.custom_minimum_size.y = 4
    fill.mouse_filter = Control.MOUSE_FILTER_IGNORE
    fill.show_percentage = false
    fill.max_value = regiment.maximum
    fill.value = regiment.strength
    fill.add_theme_stylebox_override("background", _style(Color(palette[1]).darkened(.27), Color.TRANSPARENT, 2, 0))
    fill.add_theme_stylebox_override("fill", _style(Color("#dfc18e"), Color.TRANSPARENT, 2, 0))
    readiness.add_child(fill)

    var illustrations := HBoxContainer.new()
    illustrations.add_theme_constant_override("separation", 14)
    content.add_child(illustrations)
    var unit_art := Art.new()
    unit_art.name = "RegimentFigure"
    unit_art.subject = "regiment"
    unit_art.accent = accent
    unit_art.mouse_filter = Control.MOUSE_FILTER_IGNORE
    unit_art.custom_minimum_size = Vector2(125, 156)
    unit_art.size_flags_horizontal = Control.SIZE_EXPAND_FILL
    unit_art.size_flags_vertical = Control.SIZE_SHRINK_BEGIN
    illustrations.add_child(unit_art)
    unit_art.add_figure(regiment.archetype, unit.category, regiment.faction)

    var profile := VBoxContainer.new()
    profile.custom_minimum_size.x = 135
    profile.size_flags_horizontal = Control.SIZE_EXPAND_FILL
    profile.add_theme_constant_override("separation", 5)
    illustrations.add_child(profile)
    var portrait := Art.new()
    portrait.name = "CommanderPortrait"
    portrait.subject = "commander"
    portrait.portrait_seed = String(officer.id).hash()
    var background: String = officer.background
    var officer_palette: Array = Art.palette(background)
    portrait.accent = Color(officer_palette[2]) if officer_palette != Art.NEUTRAL else accent
    portrait.bare_head = background == "Haudenosaunee Confederacy"
    portrait.custom_minimum_size = Vector2(92, 87)
    portrait.size_flags_horizontal = Control.SIZE_SHRINK_CENTER
    portrait.mouse_filter = Control.MOUSE_FILTER_IGNORE
    profile.add_child(portrait)
    var commander_name := _label(profile, officer.name, 15, PAPER, true)
    commander_name.name = "CommanderName"
    commander_name.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
    var signature: String = historical.get("specializationName", String(officer.specialization).capitalize())
    var summary := _label(profile, "%s · %s" % [String(officer.personality).capitalize(), signature], 13, MUTED)
    summary.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
    summary.tooltip_text = historical.get("description", officer.biography)
    _add_commander_menu(profile, officer, choices, assigned_regiments)

    var divider := ColorRect.new()
    divider.color = Color(accent, .47)
    divider.custom_minimum_size.y = 1
    divider.mouse_filter = Control.MOUSE_FILTER_IGNORE
    content.add_child(divider)
    var signature_effect: String = historical.get("description", "")
    if not signature_effect.is_empty():
        var description := _label(content, signature_effect, 13, MUTED)
        description.name = "SignatureEffect"
    var upgrades: Variant = officer.get("upgrades")
    var upgrade_list := VBoxContainer.new()
    upgrade_list.name = "Upgrades"
    upgrade_list.add_theme_constant_override("separation", 4)
    content.add_child(upgrade_list)
    _label(upgrade_list, "Upgrades", 14, PAPER, true)
    if upgrades == null or upgrades.is_empty():
        _label(upgrade_list, "None acquired", 13, MUTED)
    else:
        for key in upgrades:
            var upgrade: Dictionary = upgrade_defs.get(key, {})
            var entry := _label(upgrade_list, upgrade.get("name", key), 14, PAPER, true)
            entry.tooltip_text = upgrade.get("description", "")
            _label(upgrade_list, entry.tooltip_text, 13, MUTED)

func _add_commander_menu(parent: VBoxContainer, officer: Dictionary, choices: Array, assigned_regiments: Dictionary) -> void:
    change_button = MenuButton.new()
    change_button.name = "ChangeCommander"
    change_button.text = "Change commander"
    change_button.tooltip_text = "Choose a compatible officer. Selecting an assigned officer swaps commanders."
    change_button.flat = false
    change_button.focus_mode = Control.FOCUS_ALL
    change_button.custom_minimum_size.y = 31
    change_button.add_theme_font_size_override("font_size", 13)
    change_button.add_theme_color_override("font_color", Color("#2c2720"))
    change_button.add_theme_color_override("font_hover_color", Color("#2c2720"))
    change_button.add_theme_color_override("font_pressed_color", Color("#2c2720"))
    change_button.add_theme_stylebox_override("normal", _style(Color("#dfccb0"), Color("#aa8a69"), 5, 5))
    change_button.add_theme_stylebox_override("hover", _style(Color("#f5e4c6"), Color("#bc9d78"), 5, 5))
    change_button.add_theme_stylebox_override("pressed", _style(Color("#c9ad89"), Color("#bc9d78"), 5, 5))
    parent.add_child(change_button)
    var menu := change_button.get_popup()
    for choice in choices:
        var caption: String = "%s · %s" % [choice.name, String(choice.personality).capitalize()]
        if choice.id == officer.id:
            caption += " · Current"
        elif assigned_regiments.has(choice.id):
            caption += " · Swap with %s" % assigned_regiments[choice.id]
        else:
            caption += " · Reserve"
        var index := menu.item_count
        menu.add_check_item(caption, index)
        menu.set_item_metadata(index, choice.id)
        menu.set_item_checked(index, choice.id == officer.id)
    menu.index_pressed.connect(func(index: int):
        var id: String = menu.get_item_metadata(index)
        if id != officer.id:
            commander_requested.emit(id))
    assignment_error = _label(parent, "", 13, PAPER)
    assignment_error.hide()

func show_assignment_error(error: String) -> void:
    assignment_error.text = error
    assignment_error.show()

func set_fielded(fielded: bool) -> void:
    deployment_toggle.set_pressed_no_signal(fielded)
    deployment_toggle.text = "Deploy" if fielded else "Rest"

static func _label(parent: Node, value: String, font_size: int, color: Color, heavy := false) -> Label:
    var field := Label.new()
    field.text = value
    field.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
    field.add_theme_font_size_override("font_size", font_size)
    field.add_theme_color_override("font_color", color)
    if heavy:
        if bold == null:
            bold = FontVariation.new()
            bold.base_font = ThemeDB.fallback_font
            bold.variation_embolden = .65
        field.add_theme_font_override("font", bold)
    parent.add_child(field)
    return field

static func _style(background: Color, border: Color, radius: int, margin: float) -> StyleBoxFlat:
    var style := StyleBoxFlat.new()
    style.bg_color = background
    style.border_color = border
    style.set_border_width_all(0 if border.a == 0 else 1)
    style.set_corner_radius_all(radius)
    for side in [SIDE_LEFT, SIDE_TOP, SIDE_RIGHT, SIDE_BOTTOM]:
        style.set_content_margin(side, margin)
    return style
