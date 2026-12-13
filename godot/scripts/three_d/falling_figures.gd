extends MultiMeshInstance3D
## Short-lived world-space casualty poses for one regiment, driven by battle time.
const World = preload("res://scripts/three_d/world_3d.gd")
const CAPACITY := 128
const FALL_TIME := .65
const LIFETIME := 3.0

class Fall:
    var origin: Vector3
    var heading: Basis
    var angle: float
    var start: float

var falls: Array[Fall] = []

func configure(mesh: Mesh, material: Material) -> void:
    multimesh = MultiMesh.new()
    multimesh.transform_format = MultiMesh.TRANSFORM_3D
    multimesh.mesh = mesh
    multimesh.instance_count = CAPACITY
    multimesh.visible_instance_count = 0
    material_override = material
    cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF

func add_loss(point: Vector2, facing: float, identity: int, time: float, surface: Object) -> void:
    if falls.size() >= CAPACITY: return
    var pose := Fall.new()
    var sign_side := 1.0 if (identity % 2 == 0) else -1.0
    var along_ground := Vector2(-sin(facing), cos(facing)) * sign_side
    var ground: float = surface.height_at(point)
    var slope := atan2(float(surface.height_at(point + along_ground * 1.6)) - ground, 1.6)
    pose.origin = World.ground(point, ground)
    pose.heading = World.facing_basis(facing)
    pose.angle = sign_side * (PI * .5 - slope)
    pose.start = time
    falls.append(pose)

func advance(time: float, detailed: bool) -> void:
    var count := 0
    for pose in falls:
        var age := time - pose.start
        if age >= LIFETIME or age < 0: continue
        falls[count] = pose
        if detailed:
            var phase := clampf(age / FALL_TIME, 0, 1)
            var tipped := smoothstep(0, 1, phase)
            var basis := pose.heading * Basis(Vector3.RIGHT, pose.angle * tipped)
            multimesh.set_instance_transform(count, Transform3D(basis, pose.origin + Vector3.UP * .25 * tipped))
        count += 1
    falls.resize(count)
    multimesh.visible_instance_count = count if detailed else 0
