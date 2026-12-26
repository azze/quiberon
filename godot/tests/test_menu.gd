extends SceneTree
const Menu=preload("res://scripts/main_menu.gd")
var checks:=0
var failed:=false
func check(value: bool,message: String) -> void:
    checks+=1
    if not value:failed=true;push_error(message)
func _initialize() -> void:run.call_deferred()
func run() -> void:
    root.size=Vector2i(1280,800)
    var menu:=Menu.new();root.add_child(menu);current_scene=menu
    await process_frame
    check(menu.get_child_count()>0,"Main menu is constructed")
    menu.enter("custom")
    for i in 8:await process_frame
    var viewer: Node=current_scene
    check(viewer.has_method("start_live") and viewer.hud.setup_dialog.visible,"Main menu opens custom battle setup")
    check(not viewer.is_live,"Editing a recipe does not begin a battle")
    viewer.action("custom:"+viewer.hud.setup_dialog.recipe())
    viewer.action("deploy:start")
    viewer.playback.advance(.5)
    viewer.playback.playing=false
    var exited_tick: int=viewer.playback.tick
    viewer.action("menu")
    for i in 3:await process_frame
    check(current_scene is Menu,"Battlefield returns to the main menu")
    check(FileAccess.file_exists(Menu.LAST_BATTLE),"Leaving a partial battle saves the rolling slot")
    current_scene.enter("last-battle")
    for i in 8:await process_frame
    check(current_scene.native_replay and current_scene.playback.replay_end==exited_tick,"Last battle opens the exited custom session")
    current_scene.action("menu")
    for i in 3:await process_frame
    current_scene.enter("live")
    for i in 8:await process_frame
    check(current_scene.is_live and not current_scene.playback.playing,"Live menu opens a paused player-versus-AI battle")
    current_scene.action("menu")
    for i in 3:await process_frame
    current_scene.enter("native-replay")
    for i in 8:await process_frame
    check(current_scene.hud.native_dialog.visible and current_scene.playback==null,"Native replay waits for a QBR file without starting the Python demo")
    current_scene.hud.native_dialog.hide()
    current_scene.hud.native_dialog.canceled.emit()
    for i in 3:await process_frame
    check(current_scene is Menu,"Canceling native replay returns to menu")
    current_scene.enter("replay")
    for i in 8:await process_frame
    check(not current_scene.is_live and not current_scene.playback.current.units.is_empty(),"Replay menu preserves Python recordings")
    current_scene.action("menu")
    for i in 3:await process_frame
    current_scene.enter("campaign-new")
    for i in 8:await process_frame
    check(current_scene.has_method("refresh") and current_scene.bridge.HasCampaign(),"Main menu starts native campaign overview")
    check(JSON.parse_string(current_scene.bridge.GetView()).state.roster.size()==5,"New campaign menu creates persistent starting army")
    print("Godot main-menu checks: ",checks,", failed: ",failed);quit(1 if failed else 0)
