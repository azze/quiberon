extends SceneTree
const Screen=preload("res://scripts/campaign_screen.gd")
const Viewer=preload("res://scripts/three_d/viewer_3d.gd")
const StatusIcons=preload("res://scripts/unit_status_icons.gd")
var failed:=false
var checks:=0
func check(value: bool,text: String) -> void:
    checks+=1
    if not value:failed=true;push_error(text)
func _initialize() -> void:run.call_deferred()
func capture(path: String) -> void:
    if DisplayServer.get_name()=="headless" or "--test-capture" not in OS.get_cmdline_user_args():return
    await process_frame;await process_frame;RenderingServer.force_draw();root.get_texture().get_image().save_png(path)

func choose_card_commander(card: PanelContainer, id: String) -> bool:
    var menu: PopupMenu = card.change_button.get_popup()
    for index in menu.item_count:
        if menu.get_item_metadata(index) == id:
            menu.index_pressed.emit(index)
            return true
    return false

func run() -> void:
    root.size=Vector2i(1280,800)
    if DisplayServer.get_name()!="headless":root.show()
    var b=load("res://scripts/simulation_adapter/CampaignBridge.cs").new();root.add_child(b)
    check(b.NewCampaign("1796"),"Native campaign starts")
    check(b.HasSave(),"Versioned campaign autosave exists")
    var screen:=Screen.new();root.add_child(screen);await process_frame
    var view: Dictionary=JSON.parse_string(b.GetView())
    check(view.state.roster.size()==5 and view.state.stage==1,"Starting roster reaches actual overview UI")
    check(view.state.commanders.size()==6,"Replaced generic leader remains in reserve")
    check(screen.roster_grid.get_child_count()==5 and screen.roster_grid.columns==3,"One card per regiment in a three-column grid")
    var first: PanelContainer = screen.roster_grid.get_child(0)
    check(first.find_child("RegimentName",true,false).text == view.state.roster[0].name,"Card shows the persistent regiment name")
    check(first.find_child("Strength",true,false).text == "240/240","Card shows current and maximum strength")
    check(first.find_child("FactionFlag",true,false).banner == "commonwealth","Card shows the regiment faction flag")
    check(first.find_child("RegimentFigure",true,false)!=null and first.find_child("CommanderPortrait",true,false)!=null,"Card has both illustrations")
    check(first.find_child("CommanderName",true,false).text.contains("Niesiołowski"),"Card shows the assigned historical commander")
    check(first.find_child("SignatureEffect",true,false).text.contains("18%"),"Card explains the starting specialization")
    var take: CheckButton = first.find_child("FieldRegiment",true,false)
    take.button_pressed=false
    check(take.text=="Rest" and JSON.parse_string(b.GetView()).state.restingRegiments.has(view.state.roster[0].id),"Roster card rests a regiment")
    check(b.LoadCampaign() and JSON.parse_string(b.GetView()).state.restingRegiments.has(view.state.roster[0].id),"Resting selection survives autosave")
    take.button_pressed=true
    check(take.text=="Deploy" and JSON.parse_string(b.GetView()).state.restingRegiments.is_empty(),"Rested regiment can return to the field roster")
    var briefing_toggle: Button = screen.box.find_child("BriefingToggle",true,false)
    var briefing: Control = screen.box.find_child("BattleBriefing",true,false)
    briefing_toggle.button_pressed = true
    check(briefing.visible,"The full briefing remains available")
    briefing_toggle.button_pressed = false
    var upgrades := screen.index_by_id(view.upgrades)
    var officer: Dictionary = screen.index_by_id(view.state.commanders)[view.state.roster[0].commanderId].duplicate()
    officer.upgrades = ["swift_reform"]
    var upgraded_card := Screen.RegimentCard.new()
    upgraded_card.configure(view.state.roster[0], {"category": "infantry"}, officer, {}, upgrades, [], {})
    var upgrade_list := upgraded_card.find_child("Upgrades",true,false)
    check(upgrade_list.get_child(1).text == upgrades.swift_reform.name and upgrade_list.get_child(2).text == upgrades.swift_reform.description,"Acquired upgrades show names and effects")
    upgraded_card.free()
    var grid := screen.roster_grid
    var reserve: Dictionary = view.state.commanders.filter(func(c):return view.state.roster.all(func(r):return r.commanderId!=c.id))[0]
    check(choose_card_commander(first,reserve.id),"Commander menu offers compatible reserve officer")
    check(screen.roster_grid != grid and screen.roster_grid.get_child(0).find_child("CommanderName",true,false).text==reserve.name,"Commander selection updates the card")
    check(choose_card_commander(screen.roster_grid.get_child(0),view.state.roster[0].commanderId),"Replaced commander can be reassigned")
    check(b.LoadCampaign() and JSON.parse_string(b.GetView()).state.roster[0].commanderId==view.state.roster[0].commanderId,"Card assignment survives save/load")
    root.size=Vector2i(800,600)
    await process_frame
    await process_frame
    check(screen.roster_grid.columns==2 and screen.roster_grid.size.x<=screen.scroll.size.x,"Cards fit a two-column grid at minimum window width")
    await capture("/tmp/rtt-campaign-narrow.png")
    root.size=Vector2i(1280,800)
    await capture("/tmp/rtt-campaign-overview.png")
    if DisplayServer.get_name()!="headless":
        var unit_image: Control = screen.roster_grid.get_child(0).find_child("RegimentFigure",true,false)
        var viewport: SubViewport = unit_image.get_child(0)
        var figure := viewport.get_texture().get_image()
        check(figure.get_used_rect().size.y>100,"Visible card contains a rendered regiment model")
    screen.queue_free();await process_frame
    check(b.Prepare(true),"Prepared campaign encounter has independent deterministic battle seed")
    get_root().set_meta("menu_mode","campaign")
    var v:=Viewer.new();root.add_child(v);await process_frame;await process_frame;v.set_process(false)
    check(v.is_live and v.playback.backend.IsCampaign(),"Campaign uses existing C# live renderer")
    check(v.playback.backend.IsDeployment(),"Campaign enters deployment")
    check(v.playback.current.units.size()==5 and not v.units.poses.has(100),"Deployment renders only the player’s starting force")
    v.units.display(v.playback.current,v.playback.following,0,v.playback.time,100)
    for unit in v.playback.current.units.values():
        if unit.info.archetype in ["commonwealth_regulars","commonwealth_national_cavalry"]:
            check(unit.companies.size()==4,"Campaign deploys four independent groups for "+unit.info.name)
        var models: int = unit.guns if unit.info.category == "artillery" else unit.strength
        check(unit.march_positions.size() == models and v.units.visuals[unit.info.id].visible_count == models,
            "Campaign deploys each individual soldier, rider or gun for " + unit.info.name)
        if unit.info.category == "artillery":
            check(unit.crew_positions.size() == unit.strength
                and v.units.visuals[unit.info.id].crew.multimesh.visible_instance_count == unit.strength,
                "Campaign deploys one model for each artillery crew member")
    var environment: Dictionary = v.playback.source.terrain.environment
    var authored: Dictionary = JSON.parse_string(v.playback.backend.GetScenarioDefinitionJson()).terrain.environment
    check(environment.buildings.size() == authored.buildings.size()
        and environment.wheat_fields.size() == authored.wheatFields.size()
        and environment.hedgerows.size() == authored.hedgerows.size(), "Frontier meshes use the current campaign map")
    check(environment.water.size() == authored.ponds.size() and environment.water[0].id == authored.ponds[0].id,
        "Frontier pond uses the current campaign map's water geometry")
    var feature_count: int = 0
    for kind in ["water", "roads", "crossings", "defences", "wheat_fields", "buildings", "hedgerows"]:
        feature_count += environment.get(kind, []).size()
    check(v.environmental_view.feature_count == feature_count
        and v.environmental_view.has_node(authored.hedgerows[0].id), "All Frontier environment features have 3D meshes")
    v.action("2d")
    check(v.flat_view.configured_terrain.environment==environment,"The same farm layout is available in the 2D battle view")
    check(not v.flat_view.units_view.current.units.has(100),"The 2D deployment view also conceals Prussian regiments")
    v.action("2d")
    var surface := v.rig.surface
    check(surface.maximum>surface.minimum,"The current Frontier heightmap reaches the renderer")
    check(not v.playback.backend.EditDeployment(100,Vector2(200,300),0,"line"),"Cannot deploy enemy forces")
    v.action("results")
    check(not v.hud.results_dialog.visible,"Deployment cannot inspect a report on concealed enemy units")
    check(not v.playback.backend.EditDeployment(1,Vector2(950,300),0,"line"),"Player deployment zone enforced")
    check(not v.playback.backend.EditDeployment(1,Vector2(120,150),0,"line"),"The narrower western zone rejects the old outer margin")
    check(v.playback.backend.EditDeployment(1,Vector2(330,150),0,"line"),"Player can reposition persistent regiment")
    v.playback.synchronize();v.refresh_frame();v.refresh_ui()
    check(not v.playback.backend.RerollCommander(1),"Campaign officers cannot be rerolled in sandbox AI dialog")
    check(v.mission_panel.visible and v.mission_panel.text.contains("Prussian"),"Objective panel displayed")
    await capture("/tmp/rtt-campaign-frontier.png")
    if "--test-capture" in OS.get_cmdline_user_args():
        v.markers.hide()
        for shot in [
            [Vector2(600,500),82.0,1070.0,false,"/tmp/rtt-frontier-overview.png"],
            [Vector2(672,167),32.0,208.0,true,"/tmp/rtt-frontier-north-farm.png"],
            [Vector2(373,884),29.0,252.0,true,"/tmp/rtt-frontier-south-farm.png"],
            [Vector2(1039,502),31.0,255.0,true,"/tmp/rtt-frontier-east-farm.png"],
            [Vector2(51,844),48.0,162.0,true,"/tmp/rtt-frontier-pond.png"],
        ]:
            v.rig.focus_on(shot[0])
            v.rig.focus = v.rig.target_focus
            v.rig.pitch = deg_to_rad(shot[1])
            v.rig.span = shot[2]
            v.rig.perspective = shot[3]
            v.rig.update_pose()
            await capture(shot[4])
        v.markers.show()
        v.rig.configure(surface)
    v.action("deploy:start");v.playback.playing=false
    check(not v.playback.backend.IsDeployment(),"Existing deployment start enters battle")
    check(v.playback.tick==0 and v.playback.current.units.size()==9 and v.units.poses.has(100),"Enemy formations appear at Start without advancing the simulation")
    check(v.playback.current.units[100].march_positions.size() == v.playback.current.units[100].strength,
        "Enemy units enter battle with individual movement")
    check(JSON.parse_string(b.GetView()).state.phase=="battle","Campaign state crosses battle boundary once")
    for i in 6500:
        v.playback.single_step()
        if v.playback.result!="":break
    check(v.playback.result!="","Actual autonomous opening battle concludes")
    v._process(0);v.set_process(false)
    check(v.hud.results_dialog.visible,"Existing battle results screen opens")
    check(v.hud.results_dialog.campaign_button.visible,"Same results screen offers campaign transition")
    check(JSON.parse_string(b.GetView()).state.history.size()==1,"Result committed before player can leave results")
    check(v.playback.backend.CompleteCampaign(),"Repeated presentation callback is idempotent")
    check(JSON.parse_string(b.GetView()).state.history.size()==1,"No duplicated history/rewards")
    await capture("/tmp/rtt-campaign-results.png")
    check(b.LoadCampaign(),"Committed reward/defeat screen survives reload")
    var state: Dictionary=JSON.parse_string(b.GetView()).state
    if state.phase=="rewards":
        var reward: Dictionary=state.rewards[0]
        check(b.Claim(reward.id,reward.upgrades[0] if reward.get("upgrades")!=null else ""),"Reward choice transitions to event")
        var event_view: Dictionary=JSON.parse_string(b.GetView())
        var e: Dictionary=event_view.events.filter(func(e):return e.id==event_view.state.pendingEvent)[0]
        check(b.ChooseEvent(e.choices[0].id),"Allied event resolves to next overview")
        check(JSON.parse_string(b.GetView()).state.stage==2,"Native UI actions reach second campaign stage")
    v.queue_free();await process_frame
    check(b.PrepareLaboratory(2,"1796","rescue",true),"Forest Road laboratory loads")
    get_root().set_meta("menu_mode","campaign")
    var forest_view:=Viewer.new()
    root.add_child(forest_view)
    await process_frame;await process_frame
    forest_view.set_process(false)
    var forest_terrain: Dictionary = forest_view.playback.source.terrain.environment
    var forest_authored: Dictionary = JSON.parse_string(forest_view.playback.backend.GetScenarioDefinitionJson()).terrain.environment
    check(forest_terrain.roads.size() == forest_authored.roads.size() and forest_terrain.roads[0].points.size() > 2,
        "Forest Road renders the authored winding roads")
    check(forest_view.surface.maximum > forest_view.surface.minimum, "The current Forest Road heightmap reaches the renderer")
    await capture("/tmp/rtt-forest-road.png")
    forest_view.queue_free();await process_frame
    check(b.PrepareLaboratory(3,"1796","rescue",true),"Vistula valley laboratory loads")
    get_root().set_meta("menu_mode","campaign")
    var vistula:=Viewer.new()
    root.add_child(vistula)
    await process_frame;await process_frame
    vistula.set_process(false)
    var valley: Dictionary=vistula.playback.source.terrain.environment
    var valley_map: Dictionary=JSON.parse_string(vistula.playback.backend.GetScenarioDefinitionJson()).terrain.environment
    check(valley.buildings.size()==valley_map.buildings.size() and valley.roads.size()==valley_map.roads.size(),"Current village and roads reach the live viewer")
    check(valley.hedgerows.size()==valley_map.hedgerows.size() and valley.wheat_fields.size()==valley_map.wheatFields.size() and vistula.forests.count>0,"Vistula fields, hedges and copses render")
    for site in valley_map.buildings:
        check(vistula.environmental_view.has_node(site.id),"Vistula building renders "+site.id)
        if site.kind!="windmill":continue
        var sails: Node3D=vistula.environmental_view.get_node_or_null(site.id+"/Sails")
        check(sails!=null,"Windmill renders with a separate sail mesh")
        if sails!=null:
            var start_angle:=sails.rotation.x
            await create_timer(.16).timeout
            check(not is_equal_approx(start_angle,sails.rotation.x),"Windmill sails turn in the paused battlefield")
    check(valley.crossings.size()==valley_map.crossings.size(),"Current crossings reach the live viewer")
    for crossing in valley.crossings:
        if crossing.kind=="ford":
            check(not crossing.shallows.is_empty() and vistula.environmental_view.has_node("FordShallows-"+crossing.id),"Playable ford surface is visible "+crossing.id)
    check(vistula.environmental_view.has_node("RiverCurrent"),"Vistula current mesh renders from the authored flow")
    await capture("/tmp/rtt-vistula-valley.png")
    if "--test-capture" in OS.get_cmdline_user_args():
        vistula.rig.focus_on(Vector2(345,322))
        vistula.rig.focus=vistula.rig.target_focus
        vistula.rig.pitch=deg_to_rad(48)
        vistula.rig.span=450
        vistula.rig.update_pose()
        vistula.markers.hide()
        await capture("/tmp/rtt-vistula-village.png")
        vistula.rig.focus=Vector2(339,827)
        vistula.rig.yaw=.5
        vistula.rig.span=220
        vistula.rig.update_pose()
        await capture("/tmp/rtt-vistula-mill.png")
        vistula.rig.focus=Vector2(955,881)
        vistula.rig.yaw=0
        vistula.rig.update_pose()
        await capture("/tmp/rtt-vistula-farm.png")
    check(not vistula.playback.current.units.has(103) and not vistula.units.poses.has(103),"Vistula battery remains hidden during deployment")
    vistula.action("deploy:start");vistula.playback.playing=false
    check(vistula.playback.tick==0 and vistula.playback.current.units.get(103)!=null,"Vistula battery is revealed at the start of battle")
    if vistula.playback.current.units.has(103):
        check(vistula.playback.current.units[103].position==Vector2(498,510) and vistula.playback.current.units[103].battery_state=="deploying","Vistula battery starts setting up at the west-bank firing post")
    vistula.queue_free();await process_frame
    check(b.PrepareLaboratory(4,"1796","intercept",true),"Isolated interception laboratory prepares without overwriting the save")
    var coalition := Screen.new()
    root.add_child(coalition)
    await process_frame
    var faction_colors := {}
    for card in coalition.roster_grid.get_children():
        var flag: Control = card.find_child("FactionFlag",true,false)
        faction_colors[flag.banner] = card.get_theme_stylebox("panel").bg_color
    check(faction_colors.has_all(["commonwealth","britain","haudenosaunee"]) and faction_colors.values().count(faction_colors["commonwealth"])==1,"Mixed armies retain distinct faction flags and card colors")
    coalition.scroll.scroll_vertical=920
    await capture("/tmp/rtt-campaign-coalition.png")
    coalition.queue_free()
    await process_frame
    get_root().set_meta("menu_mode","campaign")
    var convoy_view:=Viewer.new();root.add_child(convoy_view);await process_frame;await process_frame;convoy_view.set_process(false)
    check(not convoy_view.playback.current.units.has(900),"The opposing convoy is also concealed during deployment")
    convoy_view.action("deploy:start");convoy_view.playback.playing=false
    check(convoy_view.playback.current.units[900].transport and convoy_view.units.mesh_cache.has("transport"),"Physical transport actors render with wagon silhouettes after Start")
    await capture("/tmp/rtt-campaign-convoy.png")
    convoy_view.queue_free();await process_frame
    check(b.PrepareLaboratory(4,"1796","rescue",true),"Rescue laboratory prepares")
    get_root().set_meta("menu_mode","campaign")
    var rescue_view:=Viewer.new();root.add_child(rescue_view);await process_frame;await process_frame;rescue_view.set_process(false)
    check(not rescue_view.playback.backend.EditDeployment(850,Vector2(180,450),0,"line"),"Cannot bypass rescue by redeploying the separated allied detachment")
    rescue_view.queue_free();await process_frame
    check(b.PrepareLaboratory(5,"1796","rescue",true),"The Two Eagles laboratory builds with the refreshed terrain")
    get_root().set_meta("menu_mode","campaign")
    var eagles:=Viewer.new()
    root.add_child(eagles)
    await process_frame;await process_frame
    eagles.set_process(false)
    var uplands: Dictionary=eagles.playback.source.terrain.environment
    check(eagles.surface.maximum>105 and uplands.roads.size()==6 and eagles.playback.source.terrain.forests.size()==14,"The Two Eagles terrain reaches both the renderer and the native snapshot")
    check(eagles.environmental_view.has_node("eagles-smallholding") and eagles.environmental_view.has_node("eagles-threshing-barn"),"The Two Eagles renders the cottage and barn")
    var deployed_in_wheat := false
    for field in uplands.wheat_fields:
        var heading: float = field.facing + PI / 2.0
        if eagles.playback.backend.CheckDeployment(1,field.position,heading,"line").is_empty():
            deployed_in_wheat = eagles.playback.edit_deployment(1,field.position,heading,"line")
            if deployed_in_wheat: break
    check(deployed_in_wheat,"Infantry can deploy in an available wheat strip")
    eagles.units.selected=1
    eagles.refresh_frame();eagles.refresh_ui()
    var flags: int=eagles.playback.current.units[1].status_flags
    check(StatusIcons.describe(flags).contains("Terrain cover") and StatusIcons.describe(flags).contains("Rain penalties"),"Live frame carries both cover and rain badges at the same time")
    check(eagles.hud.inspector.text.contains("Terrain cover") and eagles.hud.inspector.text.contains("Rain penalties"),"Inspector decodes the status badges")
    eagles.action("2d")
    check(eagles.flat_view.units_view.current.units[1].status_flags==flags,"2D view uses the same authoritative status flags")
    eagles.action("2d")
    await capture("/tmp/rtt-two-eagles-uplands.png")
    if "--test-capture" in OS.get_cmdline_user_args():
        eagles.rig.focus_on(Vector2(400,535))
        eagles.rig.focus=eagles.rig.target_focus
        eagles.rig.span=300
        eagles.rig.pitch=deg_to_rad(49)
        eagles.rig.update_pose()
        eagles.refresh_frame()
        await capture("/tmp/rtt-two-eagles-smallholding.png")
    eagles.queue_free();b.queue_free();await process_frame
    print("Godot campaign checks: ",checks," failed: ",failed);quit(1 if failed else 0)
