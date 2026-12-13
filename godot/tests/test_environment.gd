extends SceneTree
const Viewer=preload("res://scripts/three_d/viewer_3d.gd")
var checks:=0
var failed:=false
func check(value: bool,message: String) -> void:
    checks+=1
    if not value:failed=true;push_error(message)
func _initialize() -> void:run.call_deferred()
func capture(path: String) -> void:
    if DisplayServer.get_name()=="headless" or "--test-capture" not in OS.get_cmdline_user_args():return
    await process_frame;await process_frame;RenderingServer.force_draw();root.get_texture().get_image().save_png(path)
func capture_horizon(viewer: Control, path: String) -> void:
    if "--test-capture" not in OS.get_cmdline_user_args():return
    var rig: TacticalCameraRig = viewer.rig
    var saved_pitch := rig.pitch
    var saved_span := rig.span
    rig.pitch = deg_to_rad(6)
    rig.span = 280.0
    rig.update_pose()
    await capture(path)
    rig.pitch = saved_pitch
    rig.span = saved_span
    rig.update_pose()
func check_rain_coverage(viewport: SubViewport, rain: MultiMeshInstance3D, mode: String) -> void:
    if DisplayServer.get_name()=="headless" or "--test-capture" not in OS.get_cmdline_user_args():return
    rain.hide()
    await process_frame;await process_frame;RenderingServer.force_draw()
    var dry := viewport.get_texture().get_image()
    rain.show()
    await process_frame;await process_frame;RenderingServer.force_draw()
    var wet := viewport.get_texture().get_image()
    var corner := wet.get_size() / 4
    for x in [0, wet.get_width() - corner.x]:
        for y in [0, wet.get_height() - corner.y]:
            var changed := 0
            for py in range(y, y + corner.y, 2):
                for px in range(x, x + corner.x, 2):
                    if wet.get_pixel(px, py).b - dry.get_pixel(px, py).b > .018:
                        changed += 1
            check(changed > 8, "%s rain reaches viewport corner (%d, %d), %d samples" % [mode, x, y, changed])
func run() -> void:
    root.size=Vector2i(1280,800)
    if DisplayServer.get_name()!="headless":root.show()
    var v:=Viewer.new();root.add_child(v);await process_frame;await process_frame;v.set_process(false)
    v.live_scenario="environment-vistula";check(v.start_live(),"Vistula development map loads");v.playback.playing=false
    var b=v.playback.backend
    var e: Dictionary=v.playback.source.terrain.environment
    check(e.water.size()>0 and e.crossings.size()==2 and e.roads.size()==2 and e.defences.size()==2,"Same native map exports every environment feature")
    check(v.surface.nx>100 and v.surface.heights.size()>10000,"Native elevation grid used by terrain mesh")
    check(v.surface.model.is_water(Vector2(600,200)),"Water polygon matches actual river")
    check(v.surface.bridge_decks.size()==1 and absf(v.surface.height_at(Vector2(600,412.9))-.15)<.001,"Soldiers and picking use exact bridge deck elevation")
    check(v.hud.crossing_choice.item_count==3,"Manual crossing choice includes bridge, ford, automatic")
    v.action("route:south_ford");check(v.playback.preferred_crossing=="south_ford","Player can pin a crossing")
    check(not b.IssueMove(0,Vector2(600,200)),"Manual destination rejects deep water")
    v.rig.fit(true);v.refresh_frame();v.refresh_ui()
    var builds: int=v.environmental_view.builds
    check(v.atmosphere.background_mode==Environment.BG_SKY,"Clear weather uses a sky")
    var backdrop: MeshInstance3D = v.terrain_view.backdrop
    var terrain_arrays: Array = v.terrain_view.mesh_instance.mesh.surface_get_arrays(0)
    var backdrop_arrays: Array = backdrop.mesh.surface_get_arrays(0)
    check(backdrop_arrays[Mesh.ARRAY_VERTEX][0]==terrain_arrays[Mesh.ARRAY_VERTEX][0] and
        backdrop_arrays[Mesh.ARRAY_COLOR][0]==terrain_arrays[Mesh.ARRAY_COLOR][0],"The scenery starts at the playable edge with matching height and tint")
    check(backdrop.get_aabb().position.x<0 and v.surface.raycast(Vector3(-100,50,100),Vector3.DOWN)==null,
        "The backdrop extends beyond the playable picking surface")
    await capture_horizon(v,"/tmp/rtt-sky-clear.png")
    v.effects.debug_enabled=true;v.refresh_frame()
    check(v.environmental_view.line_count>0,"Debug overlay exposes river banks and crossings")
    check(v.environmental_view.feature_count>=7,"Static environment geometry built")
    await capture("/tmp/rtt-environment-vistula.png")
    v.playback.single_step();v.refresh_frame()
    check(v.terrain_view.backdrop==backdrop,"Simulation steps reuse the backdrop")
    check(v.environmental_view.builds==builds,"Simulation ticks reuse static environment meshes")
    var tick: int=v.playback.tick;v.action("2d")
    check(v.view_2d and v.playback.tick==tick,"2D retains current river battle")
    await capture("/tmp/rtt-environment-2d.png")
    v.units.selected=0
    var before_turn: float=v.playback.current.units[0].facing
    v.action("live:about_turn")
    v.playback.single_step()
    check(v.playback.current.units[0].movement_state=="about turn","2D command reaches the live about-turn timer")
    for step in 35:
        v.playback.single_step()
    check(absf(absf(angle_difference(before_turn,v.playback.current.units[0].facing))-PI)<.01,"Live order reverses facing")
    v.action("2d");check(not v.view_2d,"Return to same 3D battle")
    v.live_scenario="environment-rain";check(v.start_live(),"Rain scenario loads");v.playback.playing=false;v.rig.fit(true);v.refresh_frame()
    var rain: MultiMeshInstance3D=v.environmental_view.rain
    check(rain!=null and rain.multimesh.instance_count==8192,"Rain uses a bounded instanced world field")
    check(v.sunlight.light_energy<1,"Rain dims atmospheric lighting")
    check(v.atmosphere.sky.sky_material.get_shader_parameter("cloud_cover")==.78,"Rain uses the overcast sky")
    var flat_colors: PackedColorArray = v.terrain_view.mesh_instance.mesh.surface_get_arrays(0)[Mesh.ARRAY_COLOR]
    var min_green := 1.0
    var max_green := 0.0
    for tint in flat_colors:
        min_green = minf(min_green, tint.g)
        max_green = maxf(max_green, tint.g)
    check(max_green-min_green>.001 and max_green-min_green<.10,"Flat maps use subtle grass variation")
    await capture_horizon(v,"/tmp/rtt-sky-rain.png")
    await capture("/tmp/rtt-environment-rain.png")
    if rain!=null:
        var origin:=rain.global_transform
        var rig: TacticalCameraRig=v.rig
        rig.focus=rig.surface.size*Vector2(.73,.59)
        rig.span=rig.max_span
        rig.update_pose();v.refresh_frame()
        check(v.environmental_view.rain==rain and rain.global_transform==origin,"Rain field stays in world space while panning and zooming")
        await check_rain_coverage(v.viewport,rain,"Maximum perspective zoom")
        await capture("/tmp/rtt-rain-max-perspective.png")
        rig.perspective=false;rig.pitch=deg_to_rad(87);rig.yaw=.63
        rig.update_pose();v.refresh_frame()
        check(v.environmental_view.rain==rain and rain.global_transform==origin,"Overhead mode reuses the same rain field")
        await check_rain_coverage(v.viewport,rain,"Maximum overhead zoom")
        await capture("/tmp/rtt-rain-max-overhead.png")
    v.live_scenario="environment-fog";check(v.start_live(),"Fog scenario loads");v.playback.playing=false;v.rig.fit(true);v.refresh_frame()
    check(v.atmosphere.fog_enabled,"Fog preset controls existing world atmosphere")
    var hidden:=0
    for u in v.playback.current.units.values():
        if not u.observed:hidden+=1;check(not v.units.poses.has(u.info.id),"Unseen enemy has no pickable pose")
    check(hidden>0,"Distant enemies hidden by authoritative army LOS")
    check(v.atmosphere.sky.sky_material.get_shader_parameter("cloud_cover")==0.0,"Fog uses the diffuse sky")
    await capture_horizon(v,"/tmp/rtt-sky-fog.png")
    await capture("/tmp/rtt-environment-fog.png")
    v.action("setup");var setup=v.hud.setup_dialog
    check(setup.weather_choice.item_count==3,"Custom setup offers fixed Clear, Rain and Fog")
    setup.hide()
    var recipe: String=b.GetBattlePreset("environment_vistula_lab")
    check(recipe!="","Editable custom laboratory preset bundled")
    var fog_recipe: String=b.ConfigurationWeather(recipe,"fog")
    check(fog_recipe!="" and b.InitializeCustom(fog_recipe),"Weather override preserves custom environmental geometry")
    var saved: String=b.GetConfiguration()
    check(saved.contains("vistula") and saved.contains("fog") and saved.contains("crossings"),"Save includes versioned environmental definition")
    check(b.InitializeCustom(saved),"Saved custom battlefield reloads")
    v.action("mode:replay");v.seek(60)
    check(not v.is_live and v.playback.time==60,"Python replay seeking still works")
    check(not v.atmosphere.fog_enabled and v.environmental_view.rain==null,"Weather clears when returning to old recording")
    check(v.atmosphere.sky.sky_material.get_shader_parameter("cloud_cover")>.3,"Legacy replay resets to the default clear sky")
    v.queue_free();await process_frame
    print("Godot environment checks: ",checks," failed: ",failed);quit(1 if failed else 0)
