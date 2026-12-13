extends VBoxContainer

signal tool_selected(index: int)

const CATEGORIES := ["Buildings", "Natural features", "Rivers", "Roads"]
const GROUPS := [[9,10,11,12,18,19,20,21,15,16], [1,2,17,22,13,14], [5,6,7,8], [3,4]]
const ART := [
    '<path fill="#eee5cd" d="M12 7l7 32 7-10 11-2z"/>',
    '<path fill="#a88d60" d="M2 37Q15 6 25 16q9 7 21 21z"/><path fill="none" stroke="#e1c993" stroke-width="2" d="M8 34q13-19 35 0m-29-5q10-10 22 0"/>',
    '<path fill="#548369" d="M3 32l10-25 10 25zm12 5l12-30 12 30zm15-7 8-20 8 20z"/><path stroke="#b48b64" stroke-width="3" d="M13 31v10m14-5v7m11-14v9"/>',
    '<path fill="none" stroke="#a79581" stroke-width="12" d="M6 48Q40 30 23 19T34 0"/><path fill="none" stroke="#e6cc98" stroke-width="2" stroke-dasharray="4 4" d="M6 48Q40 30 23 19T34 0"/>',
    '<path fill="none" stroke="#c6a575" stroke-width="5" stroke-dasharray="6 3" d="M8 46q34-14 17-28T33 2"/>',
    '<path fill="none" stroke="#579bb6" stroke-width="11" d="M4 48Q42 36 25 19T32 0"/><path fill="none" stroke="#9cd0d9" stroke-width="2" d="M8 45Q39 35 24 20"/>',
    '<path stroke="#579bb6" stroke-width="14" d="M25 0v48"/><path stroke="#dfba86" stroke-width="9" d="M3 23h42"/><path stroke="#86654a" stroke-width="2" d="M7 18h34M7 28h34"/>',
    '<path stroke="#579bb6" stroke-width="14" d="M25 0v48"/><path stroke="#dec995" stroke-width="4" stroke-dasharray="3 4" d="M3 23h42"/>',
    '<ellipse cx="24" cy="24" rx="20" ry="13" fill="#579bb6"/><path fill="none" stroke="#9cd0d9" stroke-width="2" d="M10 24q10-8 22-4"/>',
    '<path fill="#e1bb90" d="M8 20h31v20H8z"/><path fill="#a35f48" d="M3 21 23 6l22 15z"/><path fill="#684e40" d="M21 27h8v13h-8z"/>',
    '<path fill="#99634a" d="M5 19h38v22H5z"/><path fill="#be8561" d="m3 20 8-11h26l8 11z"/><path fill="#5b4135" d="M15 24h18v17H15z"/>',
    '<path fill="#e9d3ac" d="M12 24h25v15H12z"/><path fill="#907c53" d="M7 25 24 10l17 15z"/><path fill="#57767b" d="M16 28h6v6h-6z"/>',
    '<path fill="#d0af8a" d="M15 42l4-29h10l4 29z"/><path stroke="#eee3c5" stroke-width="4" d="m10 6 28 27M37 5 10 33"/>',
    '<rect x="3" y="8" width="42" height="32" rx="3" fill="#ad914b"/><path stroke="#e5c670" stroke-width="2" d="m6 18 10-8M6 30l25-20M11 39l33-24M25 40l19-14"/>',
    '<path fill="none" stroke="#759855" stroke-width="8" stroke-linecap="round" stroke-dasharray="2 5" d="M5 32q17-17 38-15"/>',
    '<path fill="#a98968" d="m3 35 8-17h27l7 17z"/><path stroke="#dbc8a0" stroke-width="3" d="M11 19h27"/>',
    '<path stroke="#cda580" stroke-width="4" d="m5 34 11-20 10 20 9-20 9 20M5 26h39"/>',
    '<path fill="#749470" d="M3 32l10-25 10 25zm28 4l7-21 7 21z"/><path stroke="#b48b64" stroke-width="3" d="M13 31v10m25-6v8"/>',
    '<path fill="#cabfa5" d="M5 40V24h19V14l7-12 8 12v26z"/><path fill="#746257" d="M3 24l12-10 11 10zm26 16V28h6v12z"/>',
    '<path fill="#dfbc8b" d="M6 39V20h36v19z"/><path fill="#924c39" d="M3 20l9-10h24l9 10z"/><path stroke="#69503b" stroke-width="3" d="M19 22v17m5-15h14v8H24"/>',
    '<path fill="#c6a47e" d="M9 40V21h30v19z"/><path fill="#694d38" d="M4 23 24 6l20 17zM10 24l19 16h-5L9 28zm28 0L19 40h-5l24-20z"/>',
    '<path fill="#ac6851" d="M8 40V19h32v21z"/><path fill="#625653" d="M4 20l8-10h24l8 10z"/><path stroke="#e1c4a0" stroke-width="2" d="M10 25h28m-28 7h28m-19-14v6m12 2v6m-12 1v7"/>',
    '<path stroke="#b48b64" stroke-width="3" d="M12 23v12m24-12v12"/><circle cx="12" cy="19" r="10" fill="#78954a"/><circle cx="36" cy="19" r="10" fill="#78954a"/><path stroke="#e18c57" stroke-width="4" stroke-linecap="round" d="M8 16h0m7 6h0m18-6h0m6 6h0"/>'
]
var tabs: Array[Button] = []
var options: VBoxContainer
var entries: Array
var choice := 0
var category := 0
var images: Array[Texture2D] = []

func icon(index: int) -> Texture2D:
    if images.is_empty():
        for art in ART:
            var img := Image.new()
            img.load_svg_from_string('<svg xmlns="http://www.w3.org/2000/svg" width="48" height="48" viewBox="0 0 48 48">' + art + '</svg>')
            images.append(ImageTexture.create_from_image(img))
    return images[index]

func configure(tools: Array) -> void:
    entries = tools
    custom_minimum_size.x = 158
    var bar := HBoxContainer.new()
    add_child(bar)
    for i in CATEGORIES.size():
        var tab := Button.new()
        tab.toggle_mode = true
        tab.icon = icon([9,2,5,3][i])
        tab.add_theme_constant_override("icon_max_width", 23)
        tab.tooltip_text = CATEGORIES[i]
        tab.pressed.connect(show_category.bind(i))
        bar.add_child(tab)
        tabs.append(tab)
    add_child(option(0))
    var scroll := ScrollContainer.new()
    scroll.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
    scroll.size_flags_vertical = Control.SIZE_EXPAND_FILL
    add_child(scroll)
    options = VBoxContainer.new()
    options.size_flags_horizontal = Control.SIZE_EXPAND_FILL
    scroll.add_child(options)
    show_category(0)

func option(index: int) -> Button:
    var button := Button.new()
    button.text = entries[index][0]
    button.icon = icon(index)
    button.alignment = HORIZONTAL_ALIGNMENT_LEFT
    button.add_theme_constant_override("icon_max_width", 31)
    button.toggle_mode = true
    button.set_pressed_no_signal(index == choice)
    button.pressed.connect(func():tool_selected.emit(index))
    return button

func show_category(index: int) -> void:
    category = index
    for i in tabs.size():tabs[i].set_pressed_no_signal(i == index)
    for child in options.get_children():
        options.remove_child(child)
        child.queue_free()
    for entry in GROUPS[index]:options.add_child(option(entry))

func select(index: int) -> void:
    choice = index
    get_child(1).set_pressed_no_signal(index == 0)
    for i in GROUPS.size():
        if index in GROUPS[i]:
            show_category(i)
            return
    show_category(category)

func set_available(enabled: bool) -> void:
    modulate.a = 1.0 if enabled else .45
    process_mode = Node.PROCESS_MODE_INHERIT if enabled else Node.PROCESS_MODE_DISABLED
    get_child(1).disabled = not enabled
    for tab in tabs:tab.disabled = not enabled
    for row in options.get_children():row.disabled = not enabled
