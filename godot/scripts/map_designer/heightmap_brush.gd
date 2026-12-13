extends RefCounted
## Editor-only operations on the same 20 m heightmap lattice used by C#.

const SPACING := 20.0
const BASE := Color("#50684d")
const LOW := Color("#446589")
const HIGH := Color("#dec098")
var columns: int
var rows: int
var step := Vector2.ZERO
var base := PackedFloat32Array()
var offsets: Array
var pixels := PackedByteArray()

func load_map(terrain: Dictionary, extent: Vector2) -> void:
    columns = ceili(extent.x / SPACING) + 1
    rows = ceili(extent.y / SPACING) + 1
    step = extent / Vector2(columns - 1, rows - 1)
    var count := columns * rows
    base.resize(count)
    base.fill(0)
    var layer: Variant = terrain.get("heightLayer")
    if layer is Dictionary:
        offsets = layer.offsets
    else:
        offsets = []
        offsets.resize(count)
        offsets.fill(0)
    for hill in terrain.get("hills", []):add_hill(hill)
    pixels.resize(count * 4)
    for i in count:update_pixel(i)

func add_hill(hill: Dictionary) -> void:
    var centre := Vector2(hill.x, hill.y)
    var radius := Vector2(hill.radius_x, hill.radius_y)
    var compact: bool = hill.get("compact", false)
    var support := radius * (3.0 if compact else 6.0)
    var bounds := grid_bounds(centre, support)
    for y in range(bounds.position.y, bounds.end.y):
        for x in range(bounds.position.x, bounds.end.x):
            var distance := ((Vector2(x, y) * step - centre) / radius).length_squared()
            var scale := pow(maxf(0, 1 - distance / 9), 4) if compact else exp(-.5 * distance)
            base[y * columns + x] += float(hill.height) * scale

func grid_bounds(centre: Vector2, radius: Vector2) -> Rect2i:
    var first := Vector2i(((centre - radius) / step).floor()).clamp(Vector2i.ZERO, Vector2i(columns, rows))
    var last := (Vector2i(((centre + radius) / step).ceil()) + Vector2i.ONE).clamp(Vector2i.ZERO, Vector2i(columns, rows))
    return Rect2i(first, last - first)

func sample(point: Vector2) -> float:
    var at := (point / step).clamp(Vector2.ZERO, Vector2(columns - 1, rows - 1))
    var x := mini(int(at.x), columns - 2)
    var y := mini(int(at.y), rows - 2)
    var i := y * columns + x
    return lerpf(lerpf(height(i), height(i + 1), at.x - x),
        lerpf(height(i + columns), height(i + columns + 1), at.x - x), at.y - y)

func height(index: int) -> float:
    return base[index] + float(offsets[index]) * .1

func paint(centre: Vector2, radius: float, strength: float, operation: int) -> bool:
    var bounds := grid_bounds(centre, Vector2.ONE * radius)
    var changed := PackedInt32Array()
    for y in range(bounds.position.y, bounds.end.y):
        for x in range(bounds.position.x, bounds.end.x):
            var weight := 1.0 - (Vector2(x, y) * step).distance_to(centre) / radius
            if weight <= 0:continue
            weight = weight * weight * (3 - 2 * weight)
            var index := y * columns + x
            var delta := strength * weight
            if operation == 2:
                var neighbours := height(y * columns + maxi(0, x - 1)) + height(y * columns + mini(columns - 1, x + 1))
                neighbours += height(maxi(0, y - 1) * columns + x) + height(mini(rows - 1, y + 1) * columns + x)
                delta = (neighbours * .25 - height(index)) * weight * clampf(strength / 16, 0, 1)
            elif operation == 1:delta = -delta
            var next := clampi(roundi(float(offsets[index]) + delta * 10), -2000, 2000)
            if next != int(offsets[index]):
                changed.append(index)
                changed.append(next)
    for i in range(0, changed.size(), 2):
        offsets[changed[i]] = changed[i + 1]
        update_pixel(changed[i])
    return not changed.is_empty()

func update_pixel(index: int) -> void:
    var altitude := height(index)
    var target := LOW if altitude < 0 else HIGH
    var tint := BASE.lerp(target, minf(absf(altitude) / 38, .91))
    var at := index * 4
    pixels[at] = roundi(tint.r * 255)
    pixels[at + 1] = roundi(tint.g * 255)
    pixels[at + 2] = roundi(tint.b * 255)
    pixels[at + 3] = 255

func image() -> Image:
    return Image.create_from_data(columns, rows, false, Image.FORMAT_RGBA8, pixels)
