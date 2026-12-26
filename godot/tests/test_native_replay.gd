extends SceneTree

const Viewer=preload("res://scripts/three_d/viewer_3d.gd")
const PATH="user://replays/crossfire.qbr"
var checks:=0
var failed:=false

func check(value: bool,message: String) -> void:
    checks+=1
    if not value:
        failed=true
        push_error(message)

func _initialize() -> void:run.call_deferred()

func finish_seek(v: Object) -> void:
    for i in 200:
        if v.playback.seek_target<0:break
        v._process(.01)
    check(v.playback.seek_target<0 and v.playback.source.error=="","Seek finishes without drift")

func run() -> void:
    root.size=Vector2i(1280,800)
    var v:=Viewer.new()
    root.add_child(v)
    await process_frame
    await process_frame
    v.set_process(false)
    v.action("setup")
    v.action("custom:"+v.hud.setup_dialog.recipe())
    var live: Object=v.playback.backend
    check(live.IsDeployment() and not live.CanSaveReplay(),"No recording of the hidden deployment preview")
    check(v.playback.issue_autonomy(0,false),"Edit pre-battle autonomy")
    v.action("deploy:start")
    check(live.CanSaveReplay() and v.hud.save_replay.visible,"Recording starts with finalized deployment")
    check(live.RerollCommander(0),"Post-start tick-zero officer edit")
    check(live.AssignArmyCommander(0,"tadeusz_kosciuszko"),"Post-start army leader edit")
    check(live.IssueMoveOriented(0,Vector2(480,380),0.15),"Player move accepted")
    v.playback.advance(.5)
    check(live.ConfigureArmy(1,"hold_the_line"),"Army change accepted")
    check(live.IssueFormation(1,"column"),"Formation order accepted")
    for i in 6:v.playback.advance(1.)
    v.units.selected=0
    v.hud.mark_button.pressed.emit()
    check(v.hud.mark_dialog.visible and not v.playback.playing,"Mark moment pauses at the selected tick")
    v.hud.mark_note.text="Watch Blue 1"
    v.hud.mark_dialog.hide()
    v.hud.mark_dialog.confirmed.emit()
    var marked: Dictionary=live.GetFrame(false)
    v.action("pause")
    v.playback.advance(1.)
    var end: int=live.GetTick()
    check(end==75,"Clock advances multiple fixed ticks per call")
    var expected: Dictionary=live.GetFrame(false)
    v.hud.save_replay.pressed.emit()
    check(not v.playback.playing and v.hud.native_dialog.visible and v.hud.blocked(),"Saving pauses play and blocks input")
    v.hud.native_dialog.hide()
    v.hud.native_dialog.file_selected.emit(ProjectSettings.globalize_path(PATH))
    check(FileAccess.file_exists(PATH),"Custom export succeeded. "+live.SetupError)
    v.action("results")
    check(v.hud.results_dialog.save_replay.visible,"Existing battle report can save a replay")
    v.hud.results_dialog.save_replay.pressed.emit()
    check(v.hud.native_dialog.visible and v.hud.native_dialog.get_parent()==v.hud.results_dialog,"Results owns its file dialog")
    v.hud.native_dialog.hide()
    v.hud.native_dialog.file_selected.emit(ProjectSettings.globalize_path("user://replays/second.qbr"))
    check(FileAccess.file_exists("user://replays/second.qbr"),"Results export succeeded")
    v.hud.results_dialog.hide()
    v.action("restart")
    check(live.GetTick()==0 and live.CanSaveReplay(),"Restart records from scratch")
    var previous:=FileAccess.get_file_as_bytes(Viewer.LAST_BATTLE)
    check(not previous.is_empty() and previous==FileAccess.get_file_as_bytes(PATH),"Restart preserves the previous fight as Last battle")
    v.action("rematch")
    check(live.GetTick()==0 and live.CanSaveReplay(),"Rematch gets its own recording")
    v.action("open-native")
    check(v.hud.native_dialog.visible and v.hud.native_dialog.file_mode==FileDialog.FILE_MODE_OPEN_FILE,"Open native picker")
    v.hud.native_dialog.hide()
    v.hud.native_dialog.file_selected.emit(ProjectSettings.globalize_path(PATH))
    check(v.native_replay and not v.playback.playing,"Opens paused. "+v.load_error)
    if not v.native_replay:quit(1);return
    var replay: Object=v.playback.backend
    check(replay.GetTick()==0 and replay.ReplayEndTick()==end,"Recorded duration")
    check(v.hud.timeline.editable and v.hud.bookmark_menu.visible and v.playback.bookmarks.size()==1,"Bookmark picker and timeline are available")
    v.hud.inspect_unit(null,{})
    check(v.hud.inspector.text.contains("Partial battle") and v.hud.inspector.text.contains("Build "),"Replay inspector identifies recording status and build")
    check(v.playback.bookmarks[0].note=="Watch Blue 1" and v.playback.bookmarks[0].tick==65,"Bookmark metadata survives saving")
    check(not replay.IsCampaign() and not replay.IsCustom() and not replay.CanSaveReplay(),"Isolated from campaign and recorder")
    check(not replay.RerollCommander(0) and not replay.AssignArmyCommander(0,"") and not replay.ConfigureArmy(1,"manual"),"Officer and strategy edits forbidden even at tick zero")
    check(not replay.IssueMove(0,Vector2(400,300)) and not replay.IssueHold(0) and not replay.IssueFormation(0,"column"),"Bridge rejects manual orders")
    check(not replay.Rematch(92) and not replay.CompleteCampaign(),"No rematch or campaign progress")
    check(not v.hud.live_orders.visible and not v.hud.cavalry_orders.visible and not v.hud.ai_button.visible and not v.hud.save_replay.visible,"Read-only HUD")
    v.units.selected=0
    v.action("live:charge")
    v.action("setup")
    v.action("army:0:balanced")
    v.action("follow")
    check(v.rig.follow_id==0 and not v.hud.setup_dialog.visible,"Can follow, cannot edit")
    var debug:=InputEventKey.new()
    debug.keycode=KEY_F4;debug.pressed=true
    v._handle_key(debug)
    check(v.markers.melee_debug,"Replay keeps the F4 inspector")
    v.action("live:step")
    check(replay.GetTick()==1 and v.playback.time==.1,"Inspect exact completed step")
    v.action("2d")
    v.action("2d")
    v.action("speed:10")
    v.action("pause")
    for i in 8:v._process(.25)
    v.refresh_ui()
    check(replay.GetTick()==end and replay.ReplayVerifiedTick()==end,"Stops on final verified partial tick. "+replay.ReplayError)
    check(not v.playback.playing and v.playback.result=="" and v.playback.time==expected.time,"Partial replay never manufactures victory")
    check(replay.GetFrame(false)==expected,"Same final Godot frame including individual models")
    check(not v.hud.results_dialog.visible,"No campaign or battle transition on reaching end")
    v.hud.timeline.value=2.2
    v.hud.timeline.value=3.0
    finish_seek(v)
    check(replay.GetTick()==30 and v.playback.current.tick==30 and not v.playback.playing,"Scrubbing coalesces to the most recent request")
    v.units.selected=2
    v.hud.bookmark_menu.get_popup().index_pressed.emit(0)
    finish_seek(v)
    check(replay.GetTick()==15 and v.playback.playing and v.units.selected==0,"Bookmark focuses the recorded unit five seconds early")
    var overlay=v.markers.melee
    check(overlay.regiment==0 and overlay.details.size()==v.playback.current.units[0].strength and overlay.inspected_frame.tick==15,"F4 refreshes surviving model identities on rewind")
    check(overlay.details.values().all(func(row):return not row.has("last") or row.last.tick<15),"No attacks from after the replay cursor")
    for i in 7:v._process(.23)
    check(replay.GetFrame(false)==marked and not v.playback.playing and v.playback.current.tick==65,"Pre-roll stops on the bookmarked frame at 10x")
    v.seek(999.)
    finish_seek(v)
    check(replay.GetFrame(false)==expected and v.playback.time==expected.time,"Seek clamps at the final partial tick")
    check(previous==FileAccess.get_file_as_bytes(Viewer.LAST_BATTLE),"Playback and zero-tick resets leave Last battle alone")
    v.action("results")
    check(not v.hud.results_dialog.save_replay.visible and not v.hud.results_dialog.sandbox_buttons[0].visible,"Read-only results")
    v.hud.results_dialog.hide()
    v.action("pause")
    check(replay.GetTick()==0 and v.playback.playing,"Space at end replays the battle")
    check(not v.load_native_replay("user://missing.qbr") and v.playback.backend==replay,"Failed open preserves previous session")
    v.action("mode:replay")
    check(not v.is_live and not v.native_replay and v.hud.timeline.editable,"Python recording still available")
    # A short completed battle exercises the automatic results screen and the replay end condition.
    var charges: Dictionary=JSON.parse_string(live.GetBattlePreset("squadron_rear_charges"))
    for placement in charges.placements:
        if int(placement.army)==1:placement.strength=8
    v.action("custom:"+JSON.stringify(charges))
    v.action("deploy:start")
    v.playback.warm_start(900)
    v._process(.01)
    check(v.playback.result!="" and v.hud.results_dialog.visible,"Short charge opens results automatically")
    check(previous!=FileAccess.get_file_as_bytes(Viewer.LAST_BATTLE),"Automatic results replace Last battle")
    check(previous==FileAccess.get_file_as_bytes(PATH),"Named export survives a later battle")
    var winner: String=v.playback.result
    var finish: int=v.playback.tick
    check(v.save_replay("user://replays/finished.qbr"),"Can save the completed battle")
    v.hud.results_dialog.hide()
    check(v.load_native_replay("user://replays/finished.qbr"),"Can load the completed battle")
    v.playback.playing=true
    v.playback.speed=10
    for i in 60:
        v.playback.advance(.2)
        if not v.playback.playing:break
    v._process(.01)
    check(v.playback.result==winner and v.playback.backend.ReplayVerifiedTick()==finish,"Reproduces final outcome and tick")
    check(not v.hud.results_dialog.visible and not v.playback.playing,"Finished replay stops without opening a new results screen")
    v.seek(0)
    finish_seek(v)
    check(v.playback.result=="" and v.playback.tick==0,"Rewinding clears a completed result")
    v.seek(finish*.1)
    v._process(.01)
    if v.playback.seek_target>=0:v.pump_replay_seek(true)
    check(not v.playback.playing and v.playback.seek_target<0 and not v.playback.backend.IsSeeking(),"Cancel leaves a usable paused frame")
    v.seek(finish*.1)
    finish_seek(v)
    check(v.playback.result==winner and v.playback.backend.ReplayVerifiedTick()==finish,"Re-seeking restores the verified conclusion")
    print("Native replay checks: ",checks,", failed: ",failed)
    quit(1 if failed else 0)
