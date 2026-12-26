extends SceneTree
## Exercises the real C# bridge and shared 3D renderer, not a mock replay.
const Viewer=preload("res://scripts/three_d/viewer_3d.gd")
const World=preload("res://scripts/three_d/world_3d.gd")
var checks:=0
var failed:=false
func check(value: bool,message: String) -> void:
    checks+=1
    if not value:failed=true;push_error(message)
func _initialize() -> void:run.call_deferred()
func run() -> void:
    root.size=Vector2i(1280,800)
    var v:=Viewer.new();root.add_child(v)
    await process_frame;await process_frame;v.set_process(false)
    v.live_scenario="infantry-duel";v.live_dynamics=false # Preserve the M2 frozen-morale integration contract.
    v.action("mode:live")
    check(v.is_live and v.playback.combat_enabled,"Live defaults to combat")
    check(v.playback.current.units.size()==4,"Infantry duel loads two regiments per side")
    v.playback.playing=false;v.units.selected=0;v.action("live:step")
    var a: Object=v.playback.current.units[0]
    check(a.strength<240 and a.reload_left>11,"C# volleys inflict casualties and begin reloading")
    check(a.last_volley_shots==120 and a.last_volley_rank=="front" and v.hud.inspector.text.contains("Last volley (front rank): 120 shots"),"A fresh infantry battalion fires 120 shots from its front rank")
    check(a.weapon_range==155 and a.target==2 and not a.morale_simulated,"Weapon/target state is authoritative; morale is inactive")
    check(v.hud.inspector.text.contains("Morale: not simulated") and v.hud.inspector.text.contains("Reload:"),"Existing inspector shows combat fields")
    check(v.effects.smoke_count>0,"Authoritative volley events create smoke")
    var seq: int=-1
    for e in v.playback.events:
        check(e.sequence>seq and e.tick==0 and e.time==0,"Stable event IDs and simulation timestamps");seq=e.sequence
    var root_before: Node3D=v.units.visuals[0].root
    for _i in range(250):v.playback.single_step()
    v.refresh_frame();v.refresh_ui()
    check(v.units.visuals[0].root==root_before,"Casualties reuse the existing regiment node")
    check(v.units.visuals[0].visible_count==v.playback.current.units[0].strength and v.units.visuals[0].visible_count<240,"Casualties remove the corresponding models")
    if DisplayServer.get_name()!="headless" and "--test-capture" in OS.get_cmdline_user_args():
        v.rig.span=400;v.rig.target_span=400;v.rig.focus=Vector2(500,310);v.rig.target_focus=v.rig.focus;v.rig.update_pose();v.refresh_frame()
        await process_frame;await RenderingServer.frame_post_draw
        root.get_texture().get_image().save_png("/tmp/rtt-m2-combat.png")
    v.rig.span=550;v.rig.target_span=550;v.rig.update_pose();v.refresh_frame()
    # Same handler used by right-click picking, including a rotated 3D camera.
    var enemy_pixel: Vector2=v.rig.camera.unproject_position(v.units.poses[3].world)
    v.move_selected(enemy_pixel);v.playback.single_step()
    check(v.playback.current.units[0].order=="attack" and v.playback.current.units[0].target==3,"Right-click enemy binds an attack order")
    check(not v.playback.issue_attack(2,0),"Player cannot command enemies")
    var original: Vector2=v.playback.current.units[0].position
    var before: Vector2=v.rig.focus
    Input.action_press("camera_forward");v._process(.2);Input.action_release("camera_forward")
    check(v.rig.focus!=before and v.playback.current.units[0].position==original,"Camera remains independent while combat is paused")
    v.action("scenario:ridge-defence")
    check(v.surface.maximum>10 and v.playback.combat_enabled,"Ridge uses the actual analytic terrain")
    var enemy_before: Vector2=v.playback.following.units[2].position
    v.playback.single_step();check(v.playback.following.units[2].position.x>enemy_before.x,"Scenario commands run on exact ticks through the bridge")
    v.action("scenario:forest-engagement")
    check(v.forests.count>0 and v.surface.model.forests.size()==2,"Forest scenario shares authoritative and rendered regions")
    v.playback.single_step();check(v.playback.following.units[0].forest_cover>0,"Live inspector receives actual forest coverage")
    v.action("scenario:flank-attack")
    # The old rectangles touch, but the outermost models are still apart.
    v.playback.single_step()
    check(v.playback.current.units[0].combat_state!="melee","Empty frontage does not start a fight")
    check(v.playback.issue_move(0,Vector2(405,300)),"Advance the front rank into contact")
    for _i in range(50):
        v.playback.single_step()
        if v.playback.current.units[0].combat_state=="melee":break
    v.refresh_frame()
    check(v.playback.current.units[0].combat_state=="melee","Oriented enemy contact enters melee")
    check(v.playback.backend.GetMetrics().melee_exchanges==0,"First contact precedes individual strikes")
    check(v.effects.halo_mesh.get_surface_count()>0,"Melee event has visual feedback")
    v.action("scenario:friendly-obstruction");v.playback.single_step()
    check(v.playback.current.units[0].reload_left==0 and v.playback.current.units[1].reload_left>0,"Rear line is blocked while the front line can fire")
    v.action("scenario:combined");v.playback.single_step()
    check(v.playback.current.units.size()==12,"Combined scenario includes twelve regiments")
    check(not v.playback.current.units[4].combat_capable and not v.playback.current.units[5].combat_capable,"Cavalry and artillery outgoing combat are explicitly disabled")
    v.units.selected=5;v.refresh_ui()
    check(v.hud.inspector.text.contains("Outgoing combat: disabled"),"Unsupported units are labelled honestly")
    v.action("restart")
    check(v.playback.tick==0 and v.playback.events.is_empty(),"Reset clears transient combat events")
    # The unsupported flank can be defeated under frozen morale. Two pairs
    # in the duel can lose opposite wings and end up outside each other's range.
    v.action("scenario:flank-attack");v.playback.speed=10
    for _i in range(400):
        v.playback.advance(.16)
        if v.playback.result!="":break
    var defeated_id := 0 if v.playback.result=="army_1" else 2
    v.rig.follow_id=defeated_id;v._process(0);v.refresh_ui()
    check(v.playback.result in ["army_0","army_1"] and not v.playback.playing,"A complete native live duel reaches the temporary result and pauses")
    check(not v.playback.current.units[defeated_id].active and not v.units.visuals[defeated_id].root.visible,"Final casualties and destruction are displayed without a stale interpolation frame")
    check(v.rig.follow_id==-1 and v.hud.notices.text.contains("Battle complete"),"Destroyed follow target ends safely and existing HUD reports completion")
    check(not v.playback.issue_move(0,Vector2(300,300)),"Completed battle rejects further orders")
    v.action("restart")
    check(v.playback.playing and v.playback.tick==0 and v.playback.current.units[2].active,"Restart after completion restores the army and resumes")
    v.live_dynamics=true;v.action("scenario:girardoni-drill");v.playback.playing=false;v.units.selected=0
    v.playback.warm_start(4);v.refresh_frame();v.refresh_ui()
    check(v.playback.current.units[0].magazine_rounds==1188,"Girardoni detachment spends three individual rounds per tick")
    check(v.hud.inspector.text.contains("Rounds loaded: 1188 / 1200") and v.hud.inspector.text.contains("Rifles reloading: 0 / 60"),"Inspector shows loaded rounds and reload count")
    v.playback.warm_start(396);v.refresh_frame();v.refresh_ui()
    check(v.hud.inspector.text.contains("Rounds loaded: 0 / 1200") and v.hud.inspector.text.contains("Rifles reloading: 60 / 60"),"Inspector shows the detachment reloading after each rifle's twentieth round")
    v.action("unit-test")
    var picker: Object=v.hud.test_picker
    check(picker.visible and not picker.quantity.visible,"Testing ground opens the shared catalogue for one unit")
    picker.search.text="Girardoni";picker.refresh();picker.confirm_add()
    check(v.playback.current.units.size()==2 and v.units.selected==0 and not v.playback.playing,"Selected test matchup loads paused with the player's unit selected")
    check(v.playback.current.units[0].info.archetype=="austrian_girardoni_jagers" and v.playback.current.units[0].strength==60,"The test uses the selected 60-soldier detachment")
    check(v.playback.current.units[1].info.archetype=="commonwealth_scythemen" and v.playback.current.units[1].order=="charge" and not v.playback.issue_hold(1),"The opposing Scythemen have a standing charge order and reject player orders")
    v.playback.warm_start(100)
    check(v.playback.current.units[1].position.x<520,"The Scythemen advance toward the tested unit")
    v.action("unit-test")
    picker.opponent.select(1);picker.opponent.item_selected.emit(1)
    picker.search.text="Standard Line Infantry";picker.refresh()
    picker.test_angle.value=-90;picker.test_distance.value=60
    check(picker.line_options.visible,"Charge practice offers angle and distance controls")
    picker.confirm_add()
    check(v.live_scenario=="line-test:infantry:-90:60" and v.units.selected==0 and not v.playback.playing,"Charge practice starts paused with Blue selected")
    check(v.playback.current.units[0].hold_fire and v.playback.current.units[1].hold_fire and not v.playback.issue_hold(1),"Both sides hold fire and only Blue accepts orders")
    v.refresh_frame()
    var line: Object=v.playback.current.units[0]
    var uniform: Dictionary=v.units.visuals[0]
    check(line.march_posts.size()==240 and line.march_posts.count(0)==208,"Company posts replace 32 ordinary infantry")
    check(uniform.figures.multimesh.visible_instance_count==208,"Only ordinary soldiers use the base uniform")
    var expected := {1:4,2:4,3:4,4:12,7:1,8:1,9:2,10:1,11:1,12:2}
    for role in expected:
        var staff: MultiMesh=uniform.staff[role].figures.multimesh
        check(staff.visible_instance_count==expected[role],"Staff count for uniform %d" % role)
        check(staff.mesh!=uniform.figures.multimesh.mesh,"Distinct sash for uniform %d" % role)
    v.action("live:charge");v.playback.single_step()
    check(v.playback.current.units[0].order=="charge" and v.playback.current.units[1].order=="hold","Charge button works from the paused start")
    v.refresh_ui()
    check(v.hud.inspector.text.contains("Movement: marching") and v.hud.inspector.text.contains("In friendly traffic: 0.0%"), "A lone battalion marches without traffic")
    v.playback.warm_start(200)
    check(v.playback.current.units[1].strength<240,"The infantry reach melee")
    var melee: Dictionary=v.playback.backend.GetMetrics()
    check(melee.melee_exchanges>0,"Testing ground uses individual exchanges by default")
    v.playback.playing=true;v.units.selected=-1;v.action("restart")
    check(not v.playback.playing and v.units.selected==0 and v.playback.current.units[1].strength==240 and v.playback.current.units[1].hold_fire,"Restart resets the holding line and reselects Blue")
    for mode in [1]:
        v.action("unit-test")
        picker.melee_mode.select(mode);picker.confirm_add()
        v.action("restart");v.action("live:charge");v.playback.warm_start(225)
        melee=v.playback.backend.GetMetrics()
        check(v.live_scenario.ends_with(":grouped") and melee.melee_exchanges>0,"Restart preserves melee comparison mode %d" % mode)
    # At 90 degrees the end of the line is already in reach before a full run-up.
    v.action("unit-test")
    picker.test_angle.value=0;picker.test_distance.value=90;picker.melee_mode.select(0)
    picker.confirm_add()
    v.action("live:charge")
    v.playback.warm_start(200)
    v.refresh_ui()
    check(v.hud.inspector.text.contains("Movement: charging") and v.hud.inspector.text.contains("Base cap: 2.52 m/s") and v.hud.inspector.text.contains("speed penalty"), "The inspector shows charge pace and speed factors")
    v.action("unit-test")
    picker.search.text="Standard Cavalry";picker.refresh()
    picker.melee_mode.select(0);picker.test_angle.value=0;picker.test_distance.value=100
    picker.opponent.select(4);picker.opponent.item_selected.emit(4)
    check(picker.melee_options.visible,"Mounted practice offers individual exchanges")
    picker.confirm_add()
    check(v.live_scenario=="line-test:cavalry:0:100:cavalry" and v.playback.issue_attack(0,1),"Cavalry can attack a holding cavalry line")
    v.playback.warm_start(175)
    var rider=v.playback.current.units[0]
    check(rider.local_melee and rider.march_positions.size()==rider.strength and v.playback.backend.GetMetrics().melee_exchanges>0,"Mounted exchanges use live rider positions")
    var debug_key:=InputEventKey.new()
    debug_key.keycode=KEY_F4
    debug_key.pressed=true
    v._handle_key(debug_key)
    await process_frame
    check(v.markers.melee_debug and v.markers.melee_activity.has(1),"F4 shows actual combat exchanges for the selected regiment")
    var inspector=v.markers.melee
    check(inspector.details.size()==rider.strength,"One inspectable model per living rider")
    var duels: Array=inspector.details.values().filter(func(row):return row.has("duel") and row.duel.mutual)
    check(not duels.is_empty(),"F4 reports mutual duels")
    if not duels.is_empty():
        var info: Dictionary=duels[0].duel
        var chance:=clampf(0.06+0.005*(info["self"][9]-info.enemy[9]),0.01,0.20)
        check(is_equal_approx(chance,info.chance) and info.counter>0 and duels[0].seconds>0,"Duel strengths match the displayed chance and clock")
    var attacker: int=inspector.latest
    check(attacker>=0,"Overlay identifies the latest surviving attacker")
    if attacker>=0:
        var attack=inspector.details[attacker].last
        check(attack.regiment==1 and attack.model>=0 and attack.tick<175 and attack.chance>0 and attack.roll>=0 and attack.roll<1,"Resolved attack reports a real opponent and roll")
        # A headless viewport may never draw. Give the input handler one projected dot.
        inspector.pixels={attacker: Vector2(400,200)}
        v.select_at(Vector2(400,200))
        check(inspector.pinned==attacker and v.units.selected==0,"Clicking a model pins its stable identity without changing selection")
    debug_key.keycode=KEY_F2
    v._handle_key(debug_key)
    debug_key.keycode=KEY_F3
    v._handle_key(debug_key)
    check(not inspector.show_ids and inspector.show_links,"F2 and F3 switch inspector layers")
    debug_key.keycode=KEY_F4
    check(rider.dispersed_riders() and not v.march_destination_preview.visible,"Dispersed squadrons hide their march layout")
    v._handle_key(debug_key)
    check(not v.markers.melee_debug and v.markers.melee_activity.is_empty() and inspector.pinned==-1 and inspector.details.is_empty(),"F4 releases the activity overlay")
    var mounted_frame: Object=v.playback.current
    v.units.display(mounted_frame,mounted_frame,0,mounted_frame.time,100)
    check(rider.combat_state=="melee" and v.units.visuals[0].get("melee_poses",{}).is_empty() and v.units.visuals[1].get("melee_poses",{}).is_empty(),"Both squadrons display their live positions without synthetic offsets")
    v.action("unit-test")
    picker.opponent.select(5);picker.opponent.item_selected.emit(5)
    picker.test_angle.value=180
    picker.confirm_add()
    check(v.live_scenario=="line-test:cavalry:180:100:depleted" and v.playback.current.units[1].strength==144 and v.playback.issue_attack(0,1),"Practice against a depleted line")
    v.playback.warm_start(170)
    check(v.playback.backend.GetMetrics().files_through>0 and v.playback.current.units[0].charge_result=="line pierced","Physical penetration reaches the live inspector")
    for option in [2,3]:
        v.action("unit-test")
        picker.opponent.select(option);picker.opponent.item_selected.emit(option)
        picker.confirm_add()
        check(v.live_scenario.ends_with(":square" if option==2 else ":column"),"Practice defender formation %d" % option)
    v.action("mode:replay");v.seek(60)
    check(not v.is_live and v.playback.time==60 and v.hud.timeline.visible,"Replay still supports timeline seeking")
    v.seek(0)
    var expected_smoke: int=0
    for e in v.playback.events:
        if e.time<=0 and e.time+e.duration>=0 and e.kind in ["volley","artillery_fire","impact","charge_impact"]:expected_smoke+=7 if e.kind in ["volley","artillery_fire"] else 1
    check(v.effects.smoke_count==expected_smoke,"Backward seek displays only effects belonging to the new time (including initial volleys)")
    root.size=Vector2i(800,600);await process_frame;await process_frame
    v.action("mode:live")
    check(v.hud.live_orders.get_global_rect().end.x<=800,"Live order buttons fit at 800×600")
    if DisplayServer.get_name()!="headless" and "--test-capture" in OS.get_cmdline_user_args():
        await process_frame;await RenderingServer.frame_post_draw
        root.get_texture().get_image().save_png("/tmp/rtt-m2-combat-small.png")
    v.queue_free();await process_frame
    print("Godot combat checks: %d, failed: %s" % [checks,failed]);quit(1 if failed else 0)
