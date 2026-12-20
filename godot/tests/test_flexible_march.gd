extends SceneTree
const Viewer=preload("res://scripts/three_d/viewer_3d.gd")
const World=preload("res://scripts/three_d/world_3d.gd")
var failures := 0

func _initialize() -> void:run.call_deferred()

func check(ok: bool, message: String) -> void:
    if not ok:
        failures+=1
        push_error(message)

func run() -> void:
    root.size=Vector2i(1280,800)
    var viewer := Viewer.new()
    root.add_child(viewer)
    await process_frame
    await process_frame
    viewer.set_process(false)
    viewer.action("scenario:flexible-farm-march")
    if not viewer.is_live or viewer.live_scenario!="flexible-farm-march" or viewer.playback.current.units.size()!=1:
        push_error("Could not load the flexible march trial")
        quit(1)
        return
    viewer.playback.playing=false
    viewer.units.selected=0
    var initial: Object=viewer.playback.current.units[0]
    check(initial.march_positions.size()==36,"All soldiers are present in the initial live frame")
    var ghost: Dictionary=viewer.playback.backend.GetFlexibleMarchPreview(0,Vector2(235,120),1.2)
    check(ghost.position==Vector2(235,120) and ghost.slots.size()==36,"The live preview carries the destination and all slots")
    check(viewer.playback.issue_move(0,Vector2(235,120),1.2),"A new arrival facing can be queued while paused")
    viewer.refresh_frame()
    check(viewer.playback.tick==0 and viewer.march_destination_preview.active and viewer.march_destination_preview.slots.size()==36,"The outline and all slots appear before moving or advancing the clock")
    check(absf(angle_difference(viewer.march_destination_preview.facing,1.2))<.001,"The destination immediately shows the new facing")
    check(viewer.playback.current.units[0].march_positions==initial.march_positions,"The preview does not move the soldiers")
    check(viewer.playback.issue_move(0,Vector2(235,120),.45),"The live order adapter accepts destination and facing")
    viewer.playback.warm_start(360)
    viewer.refresh_frame()
    var in_transit: Object=viewer.playback.current.units[0]
    check(in_transit.march_positions.size()==36 and in_transit.march_positions!=initial.march_positions,"Live frames carry individual moving positions")
    check(viewer.units.visuals[0].visible_count==36,"A MultiMesh figure is allocated for every trial soldier")
    if in_transit.march_positions.size()==36:
        var sample: Vector2=in_transit.march_positions[0]
        check(viewer.units.pick(World.ground(sample,viewer.surface.height_at(sample)))==0,"A detached figure can be picked")
        if DisplayServer.get_name()!="headless":
            var visual: Dictionary=viewer.units.visuals[0]
            var transform: Transform3D=visual.root.transform*visual.figures.multimesh.get_instance_transform(0)
            check(World.horizontal(transform.origin).distance_to(sample)<.01,"Rendered figure follows the authoritative position")

    viewer.action("2d")
    check(viewer.view_2d and viewer.playback.current.units[0].march_positions==in_transit.march_positions,"The live 2D view retains the current soldiers")
    check(viewer.flat_view.march_goal.active and viewer.flat_view.march_goal.slots.size()==36,"2D shows the same destination positions")
    viewer.action("2d")
    viewer.playback.warm_start(640)
    viewer.refresh_frame()
    viewer.refresh_ui()
    var final: Object=viewer.playback.current.units[0]
    check(final.movement_state=="arrived" and final.position.distance_to(Vector2(235,120))<.01,"The live march reaches the destination")
    check(absf(angle_difference(final.facing,.45))<.001,"The regiment restores the requested facing")
    check(viewer.hud.inspector.text.contains("Formation restored"),"The inspector reports march completion")
    check(not viewer.march_destination_preview.active,"The destination preview clears after reformation")
    viewer.action("scenario:flexible-farm-march-240")
    viewer.units.selected=0
    viewer.refresh_frame()
    check(viewer.units.visuals[0].visible_count==240 and viewer.march_destination_preview.slots.size()==240,"The full-strength trial shows 240 figures and 240 destination slots")
    check(viewer.playback.issue_hold(0),"The full-strength detachment can be halted")
    viewer.refresh_frame()
    check(not viewer.march_destination_preview.active,"Hold clears the committed preview while paused")
    viewer.playback.single_step()
    viewer.action("2d")
    viewer.flat_view.focus_on(Vector2(89,120))
    var close_target := Vector2(89,120)
    var drag_start: Vector2=viewer.flat_view.world_to_screen(close_target)
    var drag_end: Vector2=viewer.flat_view.world_to_screen(close_target+Vector2(-60,0))
    viewer.begin_order(drag_start)
    viewer.finish_order(drag_end)
    check(viewer.march_destination_preview.active and absf(angle_difference(viewer.march_destination_preview.facing,PI))<.001,
        "An off-centre right-drag previews the reversed facing (drag %.1f px, facing %.1f°)" %
        [drag_start.distance_to(drag_end),rad_to_deg(viewer.march_destination_preview.facing)])
    viewer.playback.warm_start(100)
    viewer.refresh_frame()
    var reversed: Object=viewer.playback.current.units[0]
    check(reversed.movement_state=="arrived" and reversed.position.distance_to(close_target)<.01,"The 240-soldier regiment completes the off-centre turn")
    check(absf(angle_difference(reversed.facing,PI))<.001,"In-place about-face finishes at the ordered bearing")
    viewer.action("live:about_turn")
    viewer.playback.warm_start(35)
    viewer.refresh_frame()
    var about_face: Object=viewer.playback.current.units[0]
    check(about_face.movement_state=="holding" and absf(angle_difference(about_face.facing,0.0))<.001,"The about-turn command pivots the lab regiment in place")
    check(about_face.march_positions==reversed.march_positions,"The about-turn command leaves every soldier in their physical slot")
    var onward := Vector2(102,155)
    viewer.begin_order(viewer.flat_view.world_to_screen(onward))
    viewer.finish_order(viewer.flat_view.world_to_screen(onward+Vector2(0,45)))
    viewer.playback.single_step()
    viewer.refresh_frame()
    var walking: Object=viewer.playback.current.units[0]
    check(walking.position.distance_to(about_face.position)>.001 and walking.movement_state=="walking to slots",
        "A normal right-drag starts moving into the rotated slots on the first tick")
    viewer.playback.warm_start(500)
    viewer.refresh_frame()
    var turned: Object=viewer.playback.current.units[0]
    check(turned.movement_state=="arrived" and turned.position.distance_to(onward)<.01 and
        absf(angle_difference(turned.facing,PI/2))<.001,"The normal turn reaches the previewed position and facing")
    viewer.action("2d")
    viewer.action("scenario:flexible-shared-battle")
    viewer.playback.playing=false
    viewer.playback.warm_start(360)
    viewer.rig.span=850
    viewer.refresh_frame()
    check(viewer.playback.current.units.size()==26,"The shared trial loads a 26-regiment live battle")
    for id in [0,1]:
        check(viewer.playback.current.units[id].march_positions.size()==240 and
            viewer.units.visuals[id].capacity==240 and viewer.units.visuals[id].visible_count==240 and
            viewer.units.visuals[id].figures.multimesh.visible_instance_count==240,
            "Shared-trial infantry shows all 240 figures during the crossing")
    check(viewer.units.visuals[2].visible_count==viewer.playback.current.units[2].strength,"Supporting infantry also uses one model per soldier")
    check(viewer.playback.issue_hold(0),"Issue Hold to the first trial regiment")
    check(viewer.playback.current.units[0].march_target==null and viewer.playback.current.units[1].march_target!=null,
        "Queued orders update only their own regiment's preview")
    viewer.presentation.cap_shared_march=true
    viewer.action("scenario:flexible-shared-battle")
    viewer.refresh_frame()
    check(viewer.units.visuals[0].visible_count==viewer.presentation.figures_per_regiment,
        "The benchmark override caps rendered figures")
    check(viewer.playback.current.units[0].march_positions.size()==240,
        "The override preserves all simulated soldier positions")
    viewer.presentation.cap_shared_march=false
    for layout in ["flexible-cross-open", "flexible-cross-head-on", "flexible-cross-off-axis", "flexible-cross-farm", "flexible-cross-held-line"]:
        viewer.action("scenario:"+layout)
        viewer.playback.warm_start(410)
        viewer.rig.span=850
        viewer.refresh_frame()
        check(viewer.live_scenario==layout and viewer.playback.current.units.size()==2,
            "The live menu loads the isolated crossing layout "+layout)
        for id in [0,1]:
            check(viewer.units.visuals[id].figures.multimesh.visible_instance_count==240,
                "The crossing layout renders the full column in "+layout)
        if layout=="flexible-cross-off-axis":
            var east: Object=viewer.playback.current.units[0]
            var west: Object=viewer.playback.current.units[1]
            check(east.movement_state=="moving through friendly troops" and west.movement_state=="moving through friendly troops"
                and east.friendly_contact>0 and west.friendly_contact>0,
                "Both off-axis columns are marching")
            var gap := INF
            for a: Vector2 in east.march_positions:
                for b: Vector2 in west.march_positions:
                    gap=minf(gap,a.distance_to(b))
            check(gap<1.45 and absf(east.position.x-west.position.x)<28,
                "Soldiers from both columns share the passage")
    viewer.queue_free()
    await process_frame
    print("Flexible march viewer checks: %d failures" % failures)
    quit(1 if failures>0 else 0)
