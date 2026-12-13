class_name BattlefieldTerrain
extends Node2D
## Build once per map. Camera changes transform retained CanvasItem commands.
const Frame = preload("res://scripts/battle_frame.gd")
var terrain: Frame.TerrainData
var texture: ImageTexture
var trees: Array = []
var build_ms: float = 0.0
var builds: int = 0

func configure(value: Frame.TerrainData) -> void:
    var start := Time.get_ticks_usec()
    terrain = value;trees.clear()
    # Bounded visual raster only; the original analytic features are retained.
    var scale := minf(1.0, 640.0 / maxf(terrain.size.x, terrain.size.y))
    var w := maxi(2, int(terrain.size.x * scale))
    var h := maxi(2, int(terrain.size.y * scale))
    var image := Image.create(w, h, false, Image.FORMAT_RGB8)
    var previous: PackedFloat32Array = PackedFloat32Array();previous.resize(w)
    for y in range(h):
        var left := 0.0
        for x in range(w):
            var point := Vector2(float(x) / (w - 1), float(y) / (h - 1)) * terrain.size
            var elevation := terrain.elevation(point)
            var density := terrain.forest_density(point)
            var ground := Color(0.22, 0.34, 0.22).lerp(Color(0.51, 0.54, 0.32), clampf(elevation / 65.0, 0.0, 1.0))
            if elevation < 0:ground = ground.darkened(minf(0.2, -elevation / 100.0))
            if (x > 0 and floorf(elevation / 5.0) != floorf(left / 5.0)) or (y > 0 and floorf(elevation / 5.0) != floorf(previous[x] / 5.0)):
                ground = ground.darkened(0.16)
            ground = ground.lerp(Color(0.07, 0.21, 0.13), density * 0.78)
            image.set_pixel(x, y, ground);left = elevation;previous[x] = elevation
    texture = ImageTexture.create_from_image(image)
    for forest in terrain.forests:
        var spacing := lerpf(30.0, 18.0, forest.density)
        for x in range(int((forest.center.x - forest.radius.x) / spacing), int((forest.center.x + forest.radius.x) / spacing) + 1):
            for y in range(int((forest.center.y - forest.radius.y) / spacing), int((forest.center.y + forest.radius.y) / spacing) + 1):
                var point := Vector2(x * spacing + sin(float(y) * 3.1) * 4.0, y * spacing)
                if not terrain.is_water(point) and Rect2(Vector2.ZERO, terrain.size).has_point(point) and terrain.forest_density(point) > 0.15:
                    trees.append(point)
    builds += 1;build_ms = (Time.get_ticks_usec() - start) / 1000.0
    queue_redraw()

func _draw() -> void:
    if terrain == null:return
    draw_texture_rect(texture, Rect2(Vector2.ZERO, terrain.size), false)
    for water in terrain.environment.get("water",[]):draw_colored_polygon(PackedVector2Array(water.points),Color("#4d8b9d"))
    for river in terrain.environment.get("river_flows", []):
        for i in range(1,river.points.size()):
            var a: Vector2=river.points[i-1]
            var b: Vector2=river.points[i]
            var tangent: Vector2=(b-a).normalized()
            var count:=maxi(1,roundi(a.distance_to(b)/50))
            for j in count:
                var tip:=a.lerp(b,(j+.5)/count)
                if not Rect2(Vector2.ZERO,terrain.size).has_point(tip):continue
                var tail:=tip-tangent*7
                var side:=tangent.orthogonal()*4
                draw_polyline(PackedVector2Array([tail+side,tip,tail-side]),Color("#85bbc6"),1.5,true)
    for road in terrain.environment.get("roads",[]):
        draw_polyline(PackedVector2Array(road.points),Color("#a18c6b") if road.surface=="mainroad" else Color("#9f956f"),road.width,true)
    for crossing in terrain.environment.get("crossings",[]):
        if crossing.kind == "bridge":
            draw_line(crossing.entry,crossing.exit,Color("#aa9169"),crossing.width)
        elif not crossing.has("shallows"):
            draw_line(crossing.entry,crossing.exit,Color("#93aaab"),crossing.width)
        else:
            for patch in crossing.shallows:
                draw_colored_polygon(PackedVector2Array(patch.points), Color("#a8bda1"))
    for work in terrain.environment.get("defences",[]):
        var side: Vector2=Vector2.UP.rotated(work.facing)*work.width/2
        draw_line(work.position-side,work.position+side,Color("#74593e"),work.depth)
    for plot in terrain.environment.get("wheat_fields", []):
        draw_colored_polygon(PackedVector2Array(plot.points), Color("#b39650"))
        if plot.get("outline", false):continue
        var axis := Vector2.RIGHT.rotated(plot.facing) * float(plot.length) * .5
        var side := axis.normalized().orthogonal()
        for row in range(2, int(plot.width), 4):
            var center: Vector2 = plot.position + side * (row - plot.width * .5)
            draw_line(center - axis, center + axis, Color("#8c6f39"), .7)
    for site in terrain.environment.get("buildings", []):
        var points := PackedVector2Array(site.points)
        var roof := Color("#6b594b")
        match site.kind:
            "farmhouse": roof = Color("#85553e")
            "cottage": roof = Color("#917247")
            "manor": roof = Color("#695453")
            "windmill", "church": roof = Color("#544a42")
            "tavern": roof = Color("#8c4735")
            "timberhouse": roof = Color("#66503a")
            "brickhouse": roof = Color("#a65b48")
        draw_colored_polygon(points, roof)
        points.append(points[0])
        draw_polyline(points, Color("#42382b"), 1.0)
        if site.kind == "windmill":
            var center: Vector2 = site.position
            for angle in [-.78, .78]:
                var arm := Vector2.RIGHT.rotated(site.facing + angle) * 8.0
                draw_line(center - arm, center + arm, Color("#d7c296"), 1.8, true)
    for hedge in terrain.environment.get("hedgerows", []):
        draw_polyline(PackedVector2Array(hedge.points), Color("#5a6c3b"), hedge.width, true)
    for point in trees:
        draw_line(point, point + Vector2(0, 5), Color(0.15, 0.16, 0.10), 1.5)
        draw_colored_polygon(PackedVector2Array([point + Vector2(0, -5), point + Vector2(-4, 2), point + Vector2(4, 2)]), Color(0.12, 0.28, 0.16, 0.85))
    draw_rect(Rect2(Vector2.ZERO, terrain.size), Color(0.65, 0.71, 0.49), false, 2.0)
