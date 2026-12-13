extends RefCounted
## Presentation-only movement around the contact line. Poses survive casualty
## pulses by soldier identity. The simulation owns combat and formation slots.

const CELL_SIZE := 2.0
const RETURN_SPEED := 1.15
const FIGHT_SPEED := 1.85
const MAX_REACH := 4.5

class Pose:
    var offset := Vector2.ZERO
    var heading: float
    var position: Vector2
    var correction := Vector2.ZERO
    var spacing: float
    var in_contact: bool

var poses: Array[Pose] = []
var grid: Dictionary = {}
var dt: float
var has_contact: bool

func begin(delta: float) -> void:
    poses.clear()
    grid.clear()
    dt = delta
    has_contact = false

static func contact_direction(origin: Vector2, enemy: Vector2, facing: float, depth: float, width: float) -> Vector2:
    var relative := (origin - enemy).rotated(-facing)
    var edge := relative.clamp(Vector2(-depth, -width) * .5, Vector2(depth, width) * .5)
    var normal := (edge - relative).rotated(facing)
    return normal.normalized() if normal.length_squared() > .001 else origin.direction_to(enemy)

func place(previous: Pose, base: Vector2, heading: float, spacing: float, contact: Vector2,
        front_gap: float, behind_front: float, time: float, identity: int) -> Pose:
    var pose := previous
    if pose == null:
        pose = Pose.new()
        pose.heading = heading
    var participation := clampf(1.0 - behind_front / (2.8 * spacing), 0.0, 1.0)
    pose.in_contact = contact != Vector2.ZERO and participation > 0.01
    has_contact = has_contact or pose.in_contact
    var goal := Vector2.ZERO
    var direction := heading
    if pose.in_contact:
        var phase := identity * 2.399963 + time * (1.5 + (identity % 7) * .15)
        var lateral := Vector2(-contact.y, contact.x)
        var advance := clampf(front_gap * .5 + .55 + sin(phase) * .65, -.9, MAX_REACH)
        goal = (contact * advance + lateral * sin(phase * .73) * .9) * participation
        direction = contact.angle() + sin(phase) * .27
    pose.offset = pose.offset.move_toward(goal, dt * (FIGHT_SPEED if pose.in_contact else RETURN_SPEED))
    pose.heading = rotate_toward(pose.heading, direction, dt * 3.8)
    pose.position = base + pose.offset
    pose.spacing = spacing
    pose.correction = Vector2.ZERO
    poses.append(pose)
    return pose

func separate() -> void:
    if not has_contact or dt <= 0.0: return
    for pose in poses:
        var cell := Vector2i((pose.position / CELL_SIZE).floor())
        for y in range(cell.y - 1, cell.y + 2):
            for x in range(cell.x - 1, cell.x + 2):
                var neighbors: Variant = grid.get(Vector2i(x, y))
                if neighbors == null: continue
                for neighbor: Pose in neighbors:
                    if not pose.in_contact and not neighbor.in_contact: continue
                    var difference := pose.position - neighbor.position
                    var spacing := (pose.spacing + neighbor.spacing) * .5
                    var squared := difference.length_squared()
                    if squared >= spacing * spacing: continue
                    var gap := sqrt(squared)
                    var normal := difference / gap if gap > .0001 else Vector2.RIGHT
                    var correction := normal * (spacing - gap)
                    if pose.in_contact and neighbor.in_contact: correction *= .5
                    if pose.in_contact: pose.correction += correction
                    if neighbor.in_contact: neighbor.correction -= correction
        if not grid.has(cell): grid[cell] = []
        grid[cell].append(pose)
    for pose in poses:
        var correction := pose.correction.limit_length(dt * 4.0)
        var offset := (pose.offset + correction).limit_length(MAX_REACH + 1.0)
        pose.position += offset - pose.offset
        pose.offset = offset
