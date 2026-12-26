extends Control
var center := CenterContainer.new()
const LAST_BATTLE := "user://last-battle.qbr"
func _ready() -> void:
    if not OS.get_cmdline_user_args().is_empty():enter("viewer");return
    set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
    var background:=ColorRect.new();background.color=Color("#172b27");background.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT);add_child(background)
    center.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT);add_child(center)
    var box:=VBoxContainer.new();box.custom_minimum_size=Vector2(430,0);box.add_theme_constant_override("separation",9);center.add_child(box)
    var title:=Label.new();title.text="QUIBERON";title.add_theme_font_size_override("font_size",42);title.horizontal_alignment=HORIZONTAL_ALIGNMENT_CENTER;box.add_child(title)
    var subtitle:=Label.new();subtitle.text="Combined-arms tactics · Commonwealth campaign";subtitle.horizontal_alignment=HORIZONTAL_ALIGNMENT_CENTER;box.add_child(subtitle)
    for spec in [["New Campaign","campaign-new"],["Continue Campaign","campaign-continue"],["Custom Battle","custom"],["Unit Designer","designer"],["Unit Testing Ground","unit-test"],["1v1 Matchup Lab","matchup"],["Live scenarios / AI battles","live"],["Native Battle Replay","native-replay"],["Python Battle Replay","replay"],["Quit","quit"]]:
        var b:=Button.new();b.text=spec[0];b.custom_minimum_size.y=44;box.add_child(b);var key: String=spec[1];b.pressed.connect(func():enter(key))
        if key=="native-replay":
            var replay_row:=HBoxContainer.new();box.add_child(replay_row)
            b.reparent(replay_row,false);b.size_flags_horizontal=Control.SIZE_EXPAND_FILL
            var last:=Button.new();last.text="Last battle";last.custom_minimum_size.x=150
            last.disabled=not FileAccess.file_exists(LAST_BATTLE)
            last.tooltip_text="Watch your most recent custom battle" if not last.disabled else "Play a custom battle to record it here"
            replay_row.add_child(last);last.pressed.connect(func():enter("last-battle"))
        if key=="campaign-continue":
            var state=load("res://scripts/simulation_adapter/CampaignBridge.cs").new();b.disabled=not state.HasSave();state.free()
func enter(mode: String) -> void:
    if mode.begins_with("campaign-"):
        var c=load("res://scripts/simulation_adapter/CampaignBridge.cs").new()
        if mode=="campaign-new":c.NewCampaign(str(Time.get_unix_time_from_system()).get_slice(".",0))
        else:
            if not c.LoadCampaign():c.free();return
        c.free();get_tree().change_scene_to_file.call_deferred("res://scenes/campaign.tscn");return
    if mode=="designer":
        var designer=load("res://scripts/unit_designer/unit_designer.gd").new()
        center.hide()
        designer.closed.connect(center.show)
        designer.closed.connect(designer.queue_free)
        add_child(designer)
        return
    if mode=="quit":get_tree().quit();return
    if mode=="matchup":get_tree().change_scene_to_file.call_deferred("res://scenes/matchup.tscn");return
    get_tree().root.set_meta("menu_mode",mode)
    get_tree().change_scene_to_file.call_deferred("res://scenes/battlefield_3d.tscn")
