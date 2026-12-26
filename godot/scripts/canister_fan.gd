extends RefCounted
## One visual spray per simulated canister front. Reconstruct from the shot
## and interpolation fraction so that seeking and pausing need no particle clock.
const COUNT := 28

static func visible_shots(current: Object, following: Object, alpha: float) -> Array:
    var shots: Array=current.shots.values()
    # The first snapshot is already one tick downrange. Start at the muzzle.
    if following!=null and alpha>0:
        for id in following.shots:
            if not current.shots.has(id) and following.shots[id].type=="canister":
                shots.append(following.shots[id])
    return shots

static func distance(shot: Object, current: Object, following: Object, alpha: float) -> float:
    var start: float = shot.muzzle.distance_to(shot.position)
    if not current.shots.has(shot.id):return start*alpha
    var end: float = shot.muzzle.distance_to(following.position) if following else shot.canister_range
    return lerpf(start,end,alpha)

# Horizontal position in XZ, height above local ground in Y. Stratify the
# pellets across the cone, jitter their direction, speed and lift separately.
static func particle(shot: Object, index: int, front: float) -> Vector3:
    var seed_bits := hash(Vector2i(shot.id,index))
    var jitter := (seed_bits & 255) / 255.0
    var speed := 1.0 - ((seed_bits >> 8) & 255) / 255.0 * .17
    var lift := ((seed_bits >> 16) & 255) / 255.0 * 2.0 - 1.0
    var angle: float = shot.half_angle * (2.0 * (index+jitter) / COUNT - 1.0)
    var travel := front * speed
    var point: Vector2 = shot.muzzle + Vector2.from_angle(shot.velocity.angle()+angle) * travel
    var spread := minf(1.0,travel*.025)
    return Vector3(point.x,1.2 + spread*lift,point.y)
