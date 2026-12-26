extends RefCounted
## Procedural shared meshes, not per-soldier scene/physics objects. Local +X front.
static func uniform_profile(profiles: Dictionary, archetype: String, category: String, faction: String) -> Dictionary:
    var profile: Dictionary = profiles.get(archetype, profiles.get(category, {})).duplicate()
    var palettes: Dictionary = profiles.get("factions", {})
    profile.merge(palettes.get(faction, {}), true)
    return profile

static func material(unshaded: bool = false, transparent: bool = false) -> StandardMaterial3D:
    var m := StandardMaterial3D.new();m.vertex_color_use_as_albedo = true;m.vertex_color_is_srgb = false;m.roughness = 0.9
    if unshaded:m.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
    if transparent:m.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
    return m

static func box(size: Vector3) -> BoxMesh:
    var mesh := BoxMesh.new();mesh.size = size;return mesh

static func cylinder(radius: float, height: float, top: float = -1) -> CylinderMesh:
    var mesh := CylinderMesh.new();mesh.bottom_radius = radius;mesh.top_radius = top if top >= 0 else radius
    mesh.height = height;mesh.radial_segments = 8;mesh.rings = 1;return mesh

static func part(tool: SurfaceTool, mesh: Mesh, pos: Vector3, color: Color, rotation: Vector3 = Vector3.ZERO, scale: float = 1.0) -> void:
    var transform := Transform3D(Basis.from_euler(rotation).scaled(Vector3.ONE * scale), pos)
    var arrays := mesh.surface_get_arrays(0)
    var vertices: PackedVector3Array = arrays[Mesh.ARRAY_VERTEX]
    var normals: PackedVector3Array = arrays[Mesh.ARRAY_NORMAL]
    var indices: PackedInt32Array = arrays[Mesh.ARRAY_INDEX]
    for i in range(indices.size() if not indices.is_empty() else vertices.size()):
        var k := indices[i] if not indices.is_empty() else i
        tool.set_color(color.srgb_to_linear());tool.set_normal((transform.basis * normals[k]).normalized());tool.add_vertex(transform * vertices[k])

static func human(tool: SurfaceTool, profile: Dictionary, origin := Vector3.ZERO, scale: float = 1.0, armed: bool = true, raised_arms: bool = false) -> void:
    var coat := Color(profile.get("coat", "#9b9b8d"));var dark := Color("#343733");var skin := Color("#c0a181")
    part(tool, box(Vector3(.3,.65,.45)), origin + Vector3(0,1.12,0)*scale, coat, Vector3.ZERO, scale)
    if profile.has("facings"):
        var facings := Color(profile.facings)
        part(tool, box(Vector3(.055,.32,.26)), origin + Vector3(.151,1.21,0)*scale, facings, Vector3.ZERO, scale)
    for side in [-1,1]:
        part(tool, box(Vector3(.19,.72,.17)), origin + Vector3(0,.43,side*.12)*scale, Color("#55594f"), Vector3.ZERO, scale)
        if not raised_arms:
            part(tool, box(Vector3(.16,.51,.14)), origin + Vector3(.04,1.12,side*.30)*scale, coat.darkened(.08), Vector3(0,0,-.15), scale)
    part(tool, box(Vector3(.29,.29,.28)), origin + Vector3(.02,1.64,0)*scale, skin, Vector3.ZERO, scale)
    var hat: String = profile.get("headwear", "cap")
    if hat == "bearskin":
        var fur := Color("#25231f")
        part(tool, cylinder(.205,.43,.235), origin + Vector3(0,1.99,0)*scale, fur, Vector3.ZERO, scale)
        part(tool, cylinder(.235,.085,.17), origin + Vector3(0,2.246,0)*scale, fur.lightened(.07), Vector3.ZERO, scale)
    elif hat != "none":
        var mesh: Mesh = box(Vector3(.34,.18,.34)) if hat == "square_cap" else cylinder(.20,.43 if hat == "tall_cap" else .20)
        part(tool, mesh, origin + Vector3(0,1.89 if hat == "tall_cap" else 1.84,0)*scale, dark, Vector3.ZERO, scale)
    else:
        part(tool, box(Vector3(.29,.09,.28)), origin + Vector3(0,1.81,0)*scale, dark, Vector3.ZERO, scale)
    if profile.get("armour",false):part(tool,box(Vector3(.33,.48,.47)),origin+Vector3(0,1.17,0)*scale,Color("#a9aba3"),Vector3.ZERO,scale)
    if not armed: return
    if profile.get("scythe",false):
        part(tool,box(Vector3(.055,2.1,.055)),origin+Vector3(.28,1.25,-.38)*scale,Color("#735334"),Vector3.ZERO,scale)
        part(tool,box(Vector3(.65,.08,.06)),origin+Vector3(.55,2.27,-.38)*scale,Color("#b9c1be"),Vector3(0,0,.22),scale)
    else:
        part(tool, box(Vector3(.055,1.35,.055)), origin + Vector3(.25,1.17,-.38)*scale, Color("#654a32"), Vector3(0,0,-.17), scale)

const Frame = preload("res://scripts/battle_frame.gd")

static func standard(tool: SurfaceTool, faction: String, number: String, coat: Color) -> void:
    var ivory := Color("#fff4d8")
    var red := Color("#b62639")
    var ink := Color("#20273a")
    var gold := Color("#efb641")
    var direction := -1 if number.is_empty() else 1
    var pole := Vector3(.14,1.91,.29*direction)
    part(tool,cylinder(.034,3.54),pole,Color("#895325"))
    part(tool,cylinder(.09,.26,0),pole+Vector3.UP*1.89,gold)
    var centre := pole+Vector3(0,1.06,.87*direction)
    part(tool,box(Vector3(.032,1.21,1.74)),centre,gold)
    part(tool,box(Vector3(.04,1.10,1.63)),centre,ivory)
    if not number.is_empty():
        var label := TextMesh.new()
        label.text = number
        label.font_size = 64
        label.depth = .012
        label.pixel_size = .016
        var bounds := label.get_aabb()
        var fit := minf(1,1.43/maxf(.01,bounds.size.x))
        for face in [-1,1]:
            var rotation := Vector3(0,face*PI/2,0)
            var origin := centre + Vector3(.035*face,0,0) - Basis.from_euler(rotation)*bounds.get_center()*fit
            part(tool,label,origin,ink,rotation,fit)
        return
    match faction:
        "Polish-Lithuanian Commonwealth", "Prussia":
            var prussian := faction == "Prussia"
            var emblem := ink if prussian else ivory
            if prussian:
                for edge in [-1,1]:
                    part(tool,box(Vector3(.05,.12,1.63)),centre+Vector3(0,.49*edge,0),ink)
            else:
                part(tool,box(Vector3(.05,.60,1.63)),centre,red)
            for wing in [-1,1]:
                part(tool,box(Vector3(.06,.23,.42)),centre+Vector3(0,.04,.22*wing),emblem,Vector3(-.45*wing,0,0))
            part(tool,box(Vector3(.07,.53,.18)),centre,emblem)
            part(tool,box(Vector3(.08,.09,.19)),centre+Vector3(0,.28,.05),gold)
        "Bourbon France":
            for offset in [-.49,0,.49]:
                var lily := centre+Vector3(0,0,offset)
                part(tool,box(Vector3(.06,.59,.09)),lily,gold)
                for wing in [-1,1]:
                    part(tool,box(Vector3(.06,.25,.085)),lily+Vector3(0,.045,.099*wing),gold,Vector3(.78*wing,0,0))
                part(tool,box(Vector3(.07,.07,.29)),lily-Vector3.UP*.1,gold)
        "Russia":
            part(tool,box(Vector3(.05,.37,1.63)),centre,Color("#34569b"))
            part(tool,box(Vector3(.05,.37,1.63)),centre-Vector3.UP*.365,red)
        "Revolutionary Britain":
            part(tool,box(Vector3(.05,1.10,1.63)),centre,Color("#284468"))
            for signum in [-1,1]:
                part(tool,box(Vector3(.06,.12,1.87)),centre,ivory,Vector3(.58*signum,0,0))
            part(tool,box(Vector3(.08,.25,1.63)),centre,ivory)
            part(tool,box(Vector3(.08,1.1,.25)),centre,ivory)
            part(tool,box(Vector3(.09,.16,1.63)),centre,red)
            part(tool,box(Vector3(.09,1.1,.16)),centre,red)
        _:
            part(tool,box(Vector3(.05,1.10,1.63)),centre,coat)
            part(tool,box(Vector3(.06,.53,.53)),centre,ivory,Vector3(PI/4,0,0))

static func wind_player(tool: SurfaceTool, profile: Dictionary, bugle: bool) -> void:
    var coat := Color(profile.get("coat","#9b9b8d"))
    var brass := Color("#ebc56c")
    var mouth := Vector3(.19,1.56,0)
    if bugle:
        var axis := Vector3(0,0,-PI/2)
        part(tool,cylinder(.025,.43),mouth+Vector3(.21,0,0),brass,axis)
        part(tool,cylinder(.034,.32),mouth+Vector3(.26,-.175,0),brass,axis)
        for end in [-1,1]:
            part(tool,cylinder(.032,.175),mouth+Vector3(.26+.16*end,-.0875,0),brass)
        part(tool,cylinder(.035,.25,.15),mouth+Vector3(.535,0,0),brass,axis)
        part(tool,cylinder(.16,.035),mouth+Vector3(.66,0,0),brass,axis)
        part(tool,cylinder(.133,.01),mouth+Vector3(.68,0,0),Color("#65370f"),axis)
    else:
        part(tool,cylinder(.034,.65),mouth+Vector3(0,0,.225),Color("#59351e"),Vector3(PI/2,0,0))
        for band in [-.09,.025,.53]:
            part(tool,cylinder(.04,.03),mouth+Vector3(0,0,band),brass,Vector3(PI/2,0,0))
    for side in [-1,1]:
        var elbow := Vector3(.21,1.16,.33*side)
        var hand := mouth+Vector3(.013,-.024,.12 if side<0 else .40)
        if bugle:
            hand = mouth+Vector3(.26+.08*side,-.17,.035*side)
        var forearm := hand-elbow
        part(tool,box(Vector3(.14,.36,.15)),Vector3(.1,1.28,.30*side),coat,Vector3(0,0,.74))
        part(tool,box(Vector3(.12,forearm.length(),.12)),(elbow+hand)*.5,coat,
            Quaternion(Vector3.UP,forearm.normalized()).get_euler())
        part(tool,box(Vector3(.105,.105,.11)),hand,Color("#c0a181"))

static func company_figure(profile: Dictionary, rank: int, faction: String, number: String) -> ArrayMesh:
    var sash: Color = Frame.SASHES[rank]
    var drummer := rank == Frame.Post.DRUMMER
    var tool := SurfaceTool.new()
    tool.begin(Mesh.PRIMITIVE_TRIANGLES)
    if rank in [Frame.Post.LIEUTENANT_COLONEL,Frame.Post.ADJUTANT,Frame.Post.MAJOR]:
        horse(tool,profile)
        human(tool,profile.merged({"headwear":"none"},true),Vector3(0,1.35,0),.85,false)
        for face in [-1,1]:
            part(tool,box(Vector3(.046,.59,.13)),Vector3(.15*face,2.34,0),sash,Vector3(-.57,0,0))
        part(tool,box(Vector3(.42,.12,.65)),Vector3(0,2.89,0),Color("#242328"))
        part(tool,box(Vector3(.15,.26,.12)),Vector3(0,3.03,-.12),sash)
        tool.index()
        return tool.commit()
    var wind := rank in [Frame.Post.FIFER,Frame.Post.BUGLER]
    human(tool, profile, Vector3.ZERO, 1.0, not drummer and rank < Frame.Post.FACTION_ENSIGN, wind)
    if wind:
        wind_player(tool,profile,rank == Frame.Post.BUGLER)
    if rank in [Frame.Post.FACTION_ENSIGN,Frame.Post.BATTALION_ENSIGN]:
        standard(tool,faction,number if rank==Frame.Post.BATTALION_ENSIGN else "",Color(profile.coat))
    elif rank == Frame.Post.COLOUR_SERGEANT:
        # Keep the pike heads clear of the two flagpoles.
        part(tool,cylinder(.034,2.82),Vector3(.14,1.49,.18),Color("#815535"),Vector3(-.14,0,0))
        part(tool,cylinder(.09,.42,0),Vector3(.14,3.09,-.045),Color("#e0e5eb"),Vector3(-.14,0,0))
    # Shoulder to opposite hip, visible over both coat and facings.
    for face in [-1, 1]:
        part(tool, box(Vector3(.043,.665,.125)), Vector3(.17*face,1.165,0), sash, Vector3(-.57,0,0))
    part(tool, box(Vector3(.38,.065,.13)), Vector3(0,1.45,-.185), sash)
    part(tool, box(Vector3(.35,.085,.48)), Vector3(0,.91,0), sash)
    part(tool, box(Vector3(.10,.23,.09)), Vector3(-.105,.81,.24), sash, Vector3(-.25,0,0))
    if drummer:
        var centre := Vector3(.39,.925,.14)
        var rim := Color("#aa3931")
        var skin := Color("#f3ddb0")
        part(tool, cylinder(.245,.36), centre, Color("#ae692b"))
        for height in [-.18,.18]:
            part(tool, cylinder(.265,.05), centre+Vector3.UP*height, rim)
        part(tool, cylinder(.232,.02), centre+Vector3.UP*.205, skin)
        for i in range(8):
            var angle := i*TAU/8
            part(tool, box(Vector3(.022,.365,.022)), centre+Vector3(cos(angle),0,sin(angle))*.246, skin)
        for hand in [-1,1]:
            var grip := Vector3(.19,1.21,.26*hand)
            var tip := centre + Vector3(.04,.23,.105*hand)
            var stick := tip-grip
            part(tool,box(Vector3(.105,.32,.11)),Vector3(.132,1.07,.28*hand),
                Color(profile.get("coat","#9b9b8d")),Vector3(0,0,-.38))
            part(tool,box(Vector3(.1,.09,.1)),grip,Color("#c0a181"))
            part(tool,box(Vector3(stick.length(),.028,.028)),(tip+grip)*.5,
                Color("#563820"),Vector3(0,-atan2(stick.z,stick.x),asin(stick.y/stick.length())))
    tool.index()
    return tool.commit()

static func horse(tool: SurfaceTool, profile: Dictionary, origin := Vector3.ZERO) -> void:
    var brown := Color(profile.get("horse", "#815536"))
    part(tool, box(Vector3(1.85,.75,.65)), origin+Vector3(0,1.24,0), brown)
    for x in [-.62,.62]:
        for z in [-.23,.23]:part(tool, box(Vector3(.18,1.0,.18)), origin+Vector3(x,.52,z), brown.darkened(.12))
    part(tool, box(Vector3(.40,.85,.40)), origin+Vector3(.77,1.70,0), brown, Vector3(0,0,-.30))
    part(tool, box(Vector3(.66,.36,.34)), origin+Vector3(1.0,2.02,0), brown)
    part(tool, box(Vector3(.15,.73,.15)), origin+Vector3(-1.0,.95,0), Color("#302d29"), Vector3(0,0,-.25))

static func figure(profile: Dictionary, category: String, embedded_crew: bool = true) -> ArrayMesh:
    var tool := SurfaceTool.new();tool.begin(Mesh.PRIMITIVE_TRIANGLES)
    if profile.get("rocket_battery",false):
        horse(tool,profile)
        if embedded_crew: human(tool,profile,Vector3(0,1.35,0),.85)
        part(tool,box(Vector3(1.7,.28,.7)),Vector3(-1.35,1.36,0),Color("#69523a"))
        for side in [-1,0,1]:
            part(tool,box(Vector3(1.85,.10,.10)),Vector3(-1.35,1.54,side*.23),Color("#736e58"),Vector3(0,0,.24))
    elif category == "cavalry":
        horse(tool, profile);human(tool, profile, Vector3(0,1.35,0), .85)
        if profile.get("lance",false):part(tool, box(Vector3(3.8,.045,.045)), Vector3(1.4,2.7,-.43), Color("#b9a780"), Vector3(0,0,.18))
    elif category == "artillery":
        part(tool, box(Vector3(1.8,.32,.65)), Vector3(-.1,.64,0), Color("#5e4e37"))
        var barrel_length := float(profile.get("barrel_length",2.7))
        var barrel_radius := float(profile.get("barrel_radius",.24))
        part(tool, cylinder(barrel_radius,barrel_length), Vector3(.45,1.08,0), Color(profile.get("gun","#555f59")), Vector3(0,0,-PI/2+.08))
        for side in [-1,1]:part(tool, cylinder(.67,.18), Vector3(-.3,.68,side*.83), Color("#4d4131"), Vector3(PI/2,0,0))
        if embedded_crew:
            human(tool, profile, Vector3(-1.7,0,-1.5))
            human(tool, profile, Vector3(-1.9,0,1.6))
        if profile.get("horse_battery",false):horse(tool, profile, Vector3(-3.4,0,3))
    else:human(tool, profile)
    tool.index();return tool.commit()

static func artillery_crew(profile: Dictionary) -> ArrayMesh:
    var tool := SurfaceTool.new()
    tool.begin(Mesh.PRIMITIVE_TRIANGLES)
    if profile.get("rocket_battery", false):
        horse(tool, profile)
        human(tool, profile, Vector3(0,1.35,0), .85, false)
    else:
        human(tool, profile, Vector3.ZERO, 1.0, false)
    tool.index()
    return tool.commit()

static func tree(foliage: bool, orchard: bool = false) -> ArrayMesh:
    var tool := SurfaceTool.new();tool.begin(Mesh.PRIMITIVE_TRIANGLES)
    if orchard:
        if foliage:
            var crown := SphereMesh.new()
            crown.radius = 1.45
            crown.height = 2.45
            crown.radial_segments = 8
            crown.rings = 4
            part(tool, crown, Vector3(0,2.85,0), Color("#799647"))
            part(tool, crown, Vector3(-.9,2.42,.25), Color("#617f3a"), Vector3.ZERO, .73)
            part(tool, crown, Vector3(.82,2.54,-.27), Color("#8aa34d"), Vector3.ZERO, .75)
        else:
            part(tool, cylinder(.19,2.1), Vector3(0,1.05,0), Color("#70523a"))
    elif foliage:
        part(tool, cylinder(2.3,4.8,0), Vector3(0,4.9,0), Color("#426d42"))
        part(tool, cylinder(1.7,3.8,0), Vector3(0,7.0,0), Color("#507d46"))
    else:part(tool, cylinder(.26,3.8), Vector3(0,1.9,0), Color("#6e5540"))
    tool.index();return tool.commit()

static func batch(mesh: Mesh, count: int, mat: Material, colors: bool = false) -> MultiMeshInstance3D:
    var mm := MultiMesh.new();mm.transform_format = MultiMesh.TRANSFORM_3D;mm.use_colors = colors;mm.mesh = mesh;mm.instance_count = count
    var node := MultiMeshInstance3D.new();node.multimesh = mm;node.material_override = mat
    return node

static func wagon() -> ArrayMesh:
    var t:=SurfaceTool.new();t.begin(Mesh.PRIMITIVE_TRIANGLES)
    part(t,box(Vector3(3,1.1,1.6)),Vector3(0,1.1,0),Color("#967f5d"))
    part(t,box(Vector3(2.8,.3,1.5)),Vector3(0,1.8,0),Color("#c4b799"))
    for x in [-1,1]:
        for z in [-1,1]:part(t,cylinder(.55,.18),Vector3(x,.55,z*.9),Color("#45413a"),Vector3(PI/2,0,0))
    t.index();return t.commit()
