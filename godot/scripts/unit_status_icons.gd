extends RefCounted
## Keep these bit positions in sync with Simulation/Core/RegimentStatus.cs.
const GREEN := Color("#a3e4b7")
const AMBER := Color("#ffd097")
const RED := Color("#ffa0a1")
const BLUE := Color("#acd9ff")
const ITEMS := [
    [0, "↓", "Routing", RED], [1, "+", "Rallying", GREEN],
    [2, "!", "Wavering", RED], [3, "!", "Shaken", AMBER],
    [4, "×", "In melee", RED], [5, "»", "Charging", AMBER],
    [6, "›", "Pursuing", GREEN], [7, "↻", "Recovering after charge", AMBER],
    [8, "▣", "Terrain cover from the front", GREEN], [9, "♠", "Woodland cover", GREEN],
    [10, "+", "Commander support", GREEN], [11, "◈", "Prepared defence", GREEN],
    [12, "⊕", "Aimed fire", GREEN], [13, "−", "Fatigued", AMBER],
    [14, "~", "Low cohesion", AMBER], [15, "≡", "Congested", AMBER],
    [16, "≈", "Fording", BLUE], [17, "⋮", "Rain penalties", BLUE],
    [18, "↑", "Road movement", GREEN], [19, "⊘", "Holding fire", AMBER],
    [20, "▲", "Steep ground", AMBER]
]
const LIMIT := 4
const SPACING := 19.0
const FILL := Color("#192520")

static func describe(flags: int) -> String:
    var labels := PackedStringArray()
    for item in ITEMS:
        if flags & (1 << int(item[0])):
            labels.append(item[1] + " " + item[2])
    return " · ".join(labels)

static func draw(canvas: CanvasItem, font: Font, center: Vector2, flags: int, pixel: float = 1.0) -> void:
    if flags == 0:
        return
    var count := 0
    for item in ITEMS:
        if flags & (1 << int(item[0])):
            count += 1
    var x := -(minf(count, LIMIT + 1) - 1) * SPACING * .5
    var shown := 0
    canvas.draw_set_transform(center, 0, Vector2.ONE * pixel)
    for item in ITEMS:
        if flags & (1 << int(item[0])):
            draw_badge(canvas, font, x, item[1], item[3])
            shown += 1
            x += SPACING
            if shown == LIMIT:
                break
    if count > LIMIT:
        draw_badge(canvas, font, x, "+" + str(count - LIMIT), Color.WHITE, 10)
    canvas.draw_set_transform(Vector2.ZERO, 0, Vector2.ONE)

static func draw_badge(canvas: CanvasItem, font: Font, x: float, glyph: String, color: Color, font_size: int = 13) -> void:
    var badge := Rect2(x - 8, -8, 16, 16)
    canvas.draw_rect(badge, FILL)
    canvas.draw_rect(badge, Color(color, .8), false, 1)
    var width := font.get_string_size(glyph, HORIZONTAL_ALIGNMENT_LEFT, -1, font_size).x
    var baseline := (font.get_ascent(font_size) - font.get_descent(font_size)) * .5
    canvas.draw_string(font, Vector2(x - width * .5, baseline), glyph, HORIZONTAL_ALIGNMENT_LEFT, -1, font_size, color)
