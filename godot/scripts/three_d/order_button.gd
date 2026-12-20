extends Button
## Small, resolution-independent diagrams for the tactical order bar.

const GLYPHS := {
    "line": [[3,8,21,8], [3,15,21,15]],
    "column": [[8,3,8,21], [15,3,15,21]],
    "skirmish": [[3,7,6,7], [10,4,13,4], [17,8,20,8], [5,17,8,17], [14,15,17,15]],
    "square": [[5,5,19,5,19,19,5,19,5,5]],
    "hold": [[6,6,18,6,18,18,6,18,6,6]],
    "about_turn": [[18,19,18,9,15,5,9,5,6,8,6,14], [2,10,6,14,10,10]],
    "advance": [[12,21,12,4], [5,11,12,4,19,11]],
    "step": [[5,5,15,12,5,19,5,5], [19,5,19,19]],
    "fire_march": [[4,21,4,12,10,12,10,21], [7,12,7,3], [3,7,7,3,11,7], [15,16,19,16], [15,13,20,8], [15,19,20,23]],
    "formed_advance": [[12,14,12,3], [7,8,12,3,17,8], [3,17,21,17], [3,21,21,21]],
    "charge": [[5,17,12,10,19,17], [5,10,12,3,19,10]],
    "walk": [[7,6,14,12,7,18]],
    "trot": [[4,6,10,12,4,18], [11,6,17,12,11,18]],
    "gallop": [[2,6,7,12,2,18], [8,6,13,12,8,18], [14,6,19,12,14,18]],
    "pursue": [[3,5,10,12,3,19], [11,5,18,12,11,19]],
    "disengage": [[19,12,4,12], [10,6,4,12,10,18], [21,5,21,19]],
    "reform": [[3,5,8,10,8,5], [21,5,16,10,16,5], [3,19,8,14,8,19], [21,19,16,14,16,19]],
    "cease": [[4,17,18,7,21,10,7,20], [5,4,20,20]],
    "fire": [[4,17,17,8,20,11,7,20], [17,3,17,5], [21,4,20,6], [21,8,23,8]],
    "ammo_automatic": [[4,12,20,12], [15,7,20,12,15,17]],
    "ammo_round_shot": [[8,5,16,5,20,9,20,15,16,19,8,19,4,15,4,9,8,5]],
    "ammo_canister": [[5,7,7,7], [11,5,13,5], [17,8,19,8], [5,16,7,16], [11,19,13,19], [17,16,19,16]],
    "skirmish_order": [[3,16,9,16], [11,18,17,12,21,16], [15,4,20,4], [4,8,9,8]]
}

var order: String
var hotkey: String
var glyph_override: String
var current_formation := false:
    set(value):
        if current_formation == value: return
        current_formation = value
        queue_redraw()

func _ready() -> void:
    custom_minimum_size = Vector2(62, 43)
    focus_mode = Control.FOCUS_NONE
    add_theme_font_size_override("font_size", 11)
    alignment = HORIZONTAL_ALIGNMENT_CENTER
    for state in ["normal", "hover", "pressed", "disabled"]:
        var style := StyleBoxFlat.new()
        style.bg_color = {
            "normal": Color("#26382f"), "hover": Color("#3d5545"),
            "pressed": Color("#526445"), "disabled": Color("#1b2721")
        }[state]
        style.border_color = Color("#d0b779") if state == "pressed" else Color("#526354")
        style.set_border_width_all(1)
        style.set_corner_radius_all(4)
        style.content_margin_top = 23
        style.content_margin_bottom = 3
        add_theme_stylebox_override(state, style)

func _draw() -> void:
    var origin := Vector2((size.x - 24) * .5, 2)
    var ink := Color("#ebd8a6") if button_pressed or current_formation else Color("#eceddd")
    if disabled and not current_formation: ink = Color("#78877b")
    if current_formation:
        draw_rect(Rect2(Vector2(2, 2), size - Vector2(4, 4)), Color("#d0b779"), false, 1.5)
    if not hotkey.is_empty():
        draw_string(get_theme_font("font"), Vector2(5, 12), hotkey, HORIZONTAL_ALIGNMENT_LEFT, -1, 10, ink)
    var glyph := order if glyph_override.is_empty() else glyph_override
    for path in GLYPHS[glyph]:
        var points := PackedVector2Array()
        for i in range(0, path.size(), 2):
            points.append(origin + Vector2(path[i], path[i + 1]) * .84 + Vector2(2, 1))
        draw_polyline(points, ink, 1.65, true)
