extends SceneTree
const Viewer=preload("res://scripts/three_d/viewer_3d.gd")
const MeleeFigures=preload("res://scripts/three_d/melee_figures.gd")
var checks:=0
var failed:=false
func check(value: bool,message: String) -> void:
    checks+=1
    if not value:failed=true;push_error(message)
func _initialize() -> void:run.call_deferred()
func capture(path: String) -> void:
    if DisplayServer.get_name()=="headless" or "--test-capture" not in OS.get_cmdline_user_args():return
    await process_frame;await RenderingServer.frame_post_draw;root.get_texture().get_image().save_png(path)
func run() -> void:
    check_melee_spacing()
    root.size=Vector2i(1280,800);var v:=Viewer.new();root.add_child(v)
    await process_frame;await process_frame;v.set_process(false);v.action("setup")
    check(v.hud.setup_dialog.visible and v.hud.blocked(),"Setup blocks navigation and selection")
    check(not v.viewport.get_parent().visible,"Setup replaces the battlefield view")
    var setup=v.hud.setup_dialog
    check(setup.battalion_companies.button_pressed and setup.independent_companies.button_pressed,"New custom battles default to independent companies and squadrons")
    check(setup.preset_choice.item_count>=12,"Python custom presets are bundled")
    check(setup.counts[0].has("prussian_line") and setup.counts[0].has("french_horse_artillery"),"All archetypes editable")
    var json: String=setup.recipe()
    check(setup.strategies[1].selected==1,"Loading a recipe retains the Red AI setting")
    check(json!="","Godot-produced numeric JSON validates: "+setup.message.text)
    check(setup.melee_mode.visible and JSON.parse_string(json).melee_mode=="exchanges","Custom Battle defaults to individual exchanges")
    setup.melee_mode.select(1)
    var grouped_recipe: String=setup.recipe()
    setup.populate(json)
    setup.populate(grouped_recipe)
    check(setup.melee_mode.selected==1,"Reload restores grouped exchanges")
    setup.independent_companies.button_pressed=false
    check(setup.melee_mode.visible,"Local melee works without independent companies")
    setup.independent_companies.button_pressed=true
    check(setup.melee_mode.visible and JSON.parse_string(setup.recipe()).melee_mode=="grouped","Re-enabling independent companies restores grouped exchanges")
    setup.populate(json)
    setup.player_side.select(1)
    setup.player_side.item_selected.emit(1)
    var red_recipe: String = setup.recipe()
    var parsed: Dictionary = JSON.parse_string(red_recipe)
    check(int(parsed.player_army)==1 and parsed.ai_armies.size()==1 and int(parsed.ai_armies[0])==0,
        "Playing Red saves the selected side and switches the default opponent to Blue")
    v.action("custom:"+red_recipe)
    var red_id: int = v.playback.current.units.keys()[0]
    check(v.playback.current.units.values().all(func(u):return u.info.army==1),
        "Blue AI deployment is concealed when playing Red")
    v.units.selected=red_id;v.refresh_ui()
    check(v.hud.order_buttons.line.visible, "Red has formation controls during deployment")
    check(v.playback.issue_autonomy(red_id,true) and not v.playback.issue_autonomy(0,true),
        "Deployment autonomy follows the chosen side")
    v.action("deploy:start")
    check(v.playback.current.units[red_id].local_melee,"Red player uses local melee after deployment")
    check(v.playback.backend.IssueMove(red_id,Vector2(760,300)) and
        not v.playback.backend.IssueMove(0,Vector2(240,300)), "Movement orders are restricted to Red")
    v.action("custom:"+json)
    check(v.is_live and v.playback.backend.IsDeployment() and not v.playback.playing,"Custom armies open in deployment")
    check(v.playback.current.units.size()==6,"Only Blue is visible against the Red AI during deployment")
    v.playback.advance(2);v.playback.single_step();check(v.playback.tick==0,"Deployment never advances simulation")
    v.units.selected=0;v.refresh_frame();v.refresh_ui()
    check(v.hud.order_buttons.line.visible and not v.hud.order_buttons.charge.visible,
        "Deployment shows formation commands and hides battle orders")
    check(v.hud.order_buttons.line.current_formation and not v.hud.order_buttons.column.current_formation,
        "The selected regiment's current formation is highlighted in deployment")
    check(v.units.visuals[0].visible_count==v.playback.current.units[0].strength,"Custom infantry displays one model per soldier")
    for unit in v.playback.current.units.values():
        if unit.info.category=="cavalry":
            check(unit.march_positions.size()==unit.strength,"Custom cavalry has an individual pose for each rider")
        elif unit.info.category=="artillery":
            check(unit.march_positions.size()==unit.info.guns,"Custom artillery has an individual pose for each gun")
            check(unit.crew_positions.size() == unit.strength
                and v.units.visuals[unit.info.id].crew.multimesh.visible_instance_count == unit.strength,
                "Custom artillery has one model for every member of its crew")
    check(v.playback.issue_autonomy(0,true),"Individual autonomy can be assigned during deployment")
    check(v.playback.current.units[0].autonomy=="autonomous","Deployment autonomy is visible immediately")
    check(v.playback.current.units[1].autonomy!="autonomous","Releasing one regiment does not release its whole army")
    check(v.playback.issue_autonomy(0,false),"Selected regiment can be pinned to Hold before battle")
    v.action("army:1:hold_the_line")
    var edited=JSON.parse_string(v.playback.backend.GetConfiguration())
    check(edited.ai_strategies[1]=="hold_the_line","Saved recipe retains AI-dialog strategy edits")
    v.action("army:1:balanced")
    v.action("army:1:manual")
    check(v.playback.current.units.size()==12,"Both sides are visible in manual custom setup")
    var frame: Object=v.playback.current
    var fighter: Object=frame.units[0]
    var enemy: Object=frame.units.values().filter(func(unit):return unit.info.army!=fighter.info.army)[0]
    var state: String=fighter.combat_state
    var target: int=fighter.target
    fighter.combat_state="melee"
    fighter.target=enemy.info.id
    v.units.display(frame,frame,0,1.0,100)
    v.units.display(frame,frame,0,1.1,100)
    check(v.units.visuals[0].get("melee_poses", {}).is_empty(),
        "Infantry melee displays the live soldier positions directly")
    fighter.combat_state=state
    fighter.target=target

    v.action("army:1:balanced")
    check(v.playback.current.units.size()==6,"Re-enabling Red AI hides its deployment immediately")
    check(v.hud.deploy_button.visible and not v.hud.order_buttons.column.disabled,"Deployment formation controls active")
    var p: Vector2=v.playback.current.units[0].position
    check(not v.playback.edit_deployment(0,Vector2(500,300),0,"line"),"Out-of-zone position rejected")
    check(v.playback.current.units[0].position==p,"Invalid edit is transactional")
    check(v.playback.edit_deployment(0,p-Vector2(8,0),0,"line"),"Valid deployment movement")
    var pixel: Vector2=v.rig.camera.unproject_position(Vector3(p.x-12,0,p.y))
    v.move_selected(pixel)
    check(v.playback.current.units[0].position.distance_to(p-Vector2(12,0))<.1,"Right-click deployment uses terrain-aware picking")
    check(v.playback.edit_deployment(0,p-Vector2(24,0),0,"line"),"Move inland to leave room for the deeper company column")
    v.action("live:column");check(v.playback.current.units[0].formation=="column" and v.playback.tick==0,"Deployment formation changes are immediate and safe")
    v.refresh_ui()
    check(v.hud.order_buttons.column.current_formation and not v.hud.order_buttons.line.current_formation,
        "Only the new formation stays highlighted after changing formation")
    v.action("deploy:reset");check(v.playback.current.units[0].position==p,"Reset positions preserves stable regiment IDs")
    await capture("/tmp/rtt-sandbox-deployment.png")
    var officer: String=v.playback.current.units[0].info.commander
    v.hud.ai_dialog.popup_centered_clamped(Vector2i(620,650),.95);v.refresh_ui()
    check(v.hud.upgrade_options.has("rolling_volley"),"Ability selection lists compatible options")
    check(v.playback.set_upgrades(0,["rolling_volley","swift_reform","rallying_presence"]),"Three sandbox abilities assigned to officer")
    check(not v.playback.set_upgrades(0,["mobile_battery"]),"Incompatible ability rejected")
    check(not v.playback.set_upgrades(0,["rolling_volley","swift_reform","rallying_presence","inspired_attack"]),"Ability limit enforced")
    v.refresh_ui();check(v.hud.inspector.text.contains("Acquired abilities") and v.hud.inspector.text.contains("Rolling Volley"),"Inspector displays owned abilities")
    v.hud.ai_dialog.hide()
    var path: String="user://sandbox-roundtrip.json"
    check(v.playback.backend.SaveConfiguration(ProjectSettings.globalize_path(path)),"Recipe saves from deployment")
    var saved:=FileAccess.get_file_as_string(path)
    v.action("setup");setup.loading=true;setup.file_selected(path)
    check(setup.message.text.begins_with("Loaded"),"Setup file chooser loads saved recipes")
    setup.hide()
    v.action("custom:"+saved)
    check(v.playback.current.units[0].info.commander==officer and v.playback.current.units[0].upgrades.size()==3,"Officers and abilities survive file roundtrip")
    var recipe=JSON.parse_string(saved);recipe.blue={"infantry":1,"cavalry":0,"artillery":0,"specialists":{}};recipe.red=recipe.blue.duplicate(true);recipe.placements=[]
    recipe.ai_armies=[0,1];recipe.terrain=null;recipe.width=600;recipe.height=400;recipe.name="UI integration duel"
    v.action("custom:"+JSON.stringify(recipe))
    var before: Dictionary=JSON.parse_string(v.playback.backend.GetConfiguration())
    var red: Dictionary=before.placements.filter(func(unit):return unit.army==1)[0]
    check(not v.playback.current.units.has(int(red.id)),"The opposed deployment remains concealed while the army plan is prepared")
    v.action("deploy:start")
    check(not v.playback.backend.IsDeployment() and v.playback.playing,"Start enters live combat")
    check(v.playback.current.units[int(red.id)].position!=Vector2(red.position[0],red.position[1]),"The AI deploys its custom army at Start")
    v.units.selected=0
    v.refresh_ui()
    check(v.hud.order_buttons.charge.visible and not v.hud.order_buttons.pursue.visible,
        "Infantry shows its charge but hides cavalry pursuit")
    v.action("live:formed_advance")
    v.playback.single_step()
    v.refresh_ui()
    check(v.playback.following.units[0].advance_in_formation and v.hud.order_buttons.formed_advance.button_pressed,
        "Keep formation applies to the selected unit and lights its toggle")
    v.action("live:formed_advance")
    v.playback.single_step()
    check(not v.playback.following.units[0].advance_in_formation,"Keep formation can be switched off")
    v.playback.warm_start(10000);v.refresh_frame();v.refresh_ui()
    check(v.playback.result!="","Full custom AI duel reaches a result")
    if v.playback.result=="":quit(1);return
    v._process(.01)
    check(v.hud.results_dialog.visible,"Existing live battle transitions to results")
    var report=v.hud.results_dialog.report
    check(report.armies.size()==2 and report.regiments.size()==2,"Results contain both armies and individual regiments")
    check(v.hud.results_dialog.size.y<=root.size.y,"Results fit the viewport")
    await capture("/tmp/rtt-sandbox-results.png")
    v.hud.results_dialog.view_filter.select(1);v.hud.results_dialog.refresh()
    check(v.hud.results_dialog.rows().size()==2,"Grouped archetype statistics")
    v.hud.results_dialog.army_filter.select(1);v.hud.results_dialog.refresh()
    check(v.hud.results_dialog.rows().size()==1,"Report army filtering")
    v.hud.results_dialog.hide();v.action("rematch")
    check(v.playback.tick==0 and v.playback.backend.GetSeed()==18,"Rematch uses a new combat seed")
    check(not v.playback.edit_commander(0,"methodical","artillerist"),"Commander compatibility remains authoritative")
    v.action("setup");check(v.hud.setup_dialog.visible,"Return from battle to editable setup")
    setup=v.hud.setup_dialog;setup.loading=true;setup.file_selected("user://missing-battle.json")
    check(setup.message.text.contains("Cannot open"),"Missing configuration errors are readable")
    setup.hide();v.action("mode:replay");check(not v.is_live and not v.playback.current.units.is_empty(),"Python replay still works")
    v.action("setup")
    setup.width_input.value=2400;setup.height_input.value=1500
    var countryside: int=setup.terrains.find("Farming Countryside")
    check(countryside>=0,"Setup lists Farming Countryside from the native catalogue")
    setup.terrain_choice.select(countryside)
    var generated: String=setup.recipe()
    var countryside_recipe: Dictionary=JSON.parse_string(generated)
    check(countryside_recipe.terrain_generator==2,"Editing terrain selects the full-map generator")
    var features: Dictionary=countryside_recipe.terrain.environment
    check(features.roads.size()>1 and features.buildings.size()>1 and features.wheatFields.size()>0 and features.hedgerows.size()>0,"Huge recipe includes connected farm features")
    setup.hide();v.action("custom:"+generated)
    check(v.environmental_view.feature_count>=features.buildings.size()+features.roads.size()+features.wheatFields.size()+features.hedgerows.size(),"The generated features reach the 3D terrain renderer")
    v.rig.fit(true);v.refresh_frame()
    await capture("/tmp/rtt-sandbox-countryside.png")
    v.action("mode:replay")
    root.size=Vector2i(800,600);await process_frame;v.action("setup");await process_frame
    check(v.hud.setup_dialog.size.x<=root.size.x and v.hud.setup_dialog.size.y<=root.size.y,"Setup fits small windows")
    if DisplayServer.get_name()!="headless" and "--test-capture" in OS.get_cmdline_user_args():
        await process_frame;await RenderingServer.frame_post_draw;root.get_texture().get_image().save_png("/tmp/rtt-sandbox-setup.png")
    setup.battalion_companies.button_pressed=true
    setup.independent_companies.button_pressed=true
    var company_recipe: String=setup.recipe()
    check(not company_recipe.is_empty(),"Company trial recipe validates")
    v.action("custom:"+company_recipe)
    var battalion_id: int=-1
    for u in v.playback.current.units.values():
        if u.info.army==0 and u.info.archetype=="infantry":
            battalion_id=u.info.id
            break
    check(battalion_id>=0 and v.playback.formations.get(battalion_id,[])==["line","column","square"],
        "Standard infantry exposes company trial formations")
    check(v.playback.current.units[battalion_id].march_positions.size()==240,
        "Company trial supplies 240 individual soldier poses")
    check(v.playback.current.units[battalion_id].companies.size()==4,"Independent companies reach the live viewer")
    var mixed={"version":1,"width":1000,"height":600,"symmetric":false,
        "battalion_companies":true,"independent_companies":true,"terrain":{"hills":[],"forests":[]}}
    mixed.blue={"infantry":0,"cavalry":1,"artillery":0,"specialists":{"royal_grenadiers":1}}
    mixed.red=mixed.blue.duplicate(true)
    mixed.placements=[]
    mixed.ai_armies=[]
    v.action("custom:"+JSON.stringify(mixed))
    check(v.playback.current.units.size()==4,"Squadron recipe opened: "+str(v.hud.setup_dialog.message.text))
    v.action("deploy:start")
    v.playback.playing=false
    var inspected:=0
    for u in v.playback.following.units.values():
        if u.info.army!=0:continue
        v.units.selected=u.info.id
        v.refresh_frame();v.refresh_ui()
        var mounted: bool=u.info.category=="cavalry"
        check(u.companies.size()==4 and u.companies[0].strength==(24 if mounted else 50),"Grenadiers and cavalry have independent fronts")
        check(v.hud.order_buttons.fire_march.visible== (not mounted),"Only grenadiers get Advance by Fire")
        if mounted:
            check(v.hud.inspector.text.contains("Squadrons · riders") and not v.playback.backend.IssueAdvanceByFire(u.info.id,true),"Mounted inspector and fire order protection")
        inspected+=1
    check(inspected==2,"Inspect both trial unit types")
    setup.populate(v.playback.backend.GetBattlePreset("company_farmhouse"))
    var farm_recipe: String=setup.recipe()
    check(setup.independent_companies.button_pressed and not farm_recipe.is_empty(),"Company farmhouse loads with trial enabled")
    v.action("custom:"+farm_recipe)
    v.action("deploy:start")
    v.playback.playing=false
    v.units.selected=0
    v.refresh_frame();v.refresh_ui()
    check(v.march_destination_preview.company_boxes.size()==4,"Four separate company destination outlines")
    check(v.hud.inspector.text.contains("Companies"),"Company readiness in the inspector")
    check(v.hud.order_buttons.fire_march.visible,"Advance by fire available in company line")
    v.action("live:fire_march")
    v.playback.single_step()
    v.refresh_ui()
    check(v.playback.following.units[0].advance_by_fire and v.hud.order_buttons.fire_march.button_pressed,"Advance by fire toggle")
    v.action("live:formed_advance")
    v.playback.single_step()
    check(not v.playback.following.units[0].advance_by_fire and v.playback.following.units[0].advance_in_formation,"Keep ranks replaces advance by fire")
    v.action("live:formed_advance")
    v.playback.single_step()
    v.action("2d");await process_frame
    v.action("2d")
    v.playback.warm_start(850)
    v.refresh_frame();v.refresh_ui()
    check(v.playback.current.units[0].companies.any(func(c):return c.shots>0),"Farmhouse companies fire in a live battle")
    setup.populate(v.playback.backend.GetBattlePreset("company_river_crossing"))
    var river_recipe: String=setup.recipe()
    check(setup.independent_companies.button_pressed and not river_recipe.is_empty(),"Company river crossing loads with trial enabled")
    v.action("custom:"+river_recipe)
    v.action("deploy:start")
    v.playback.playing=false
    v.units.selected=0
    v.playback.warm_start(740)
    v.refresh_frame();v.refresh_ui()
    for site in ["bridge","ford"]:
        check(v.playback.current.units[0].companies.any(func(c):return c.crossing==site and c.on_crossing>0),
            "Company using the "+site+" in a live battle")
    check(v.hud.inspector.text.contains("crossing"),"Company crossing progress in the inspector")
    var cohesion_values: Array=v.playback.current.units[0].companies.map(func(c):return c.cohesion)
    check(cohesion_values.max()>cohesion_values.min() and v.hud.inspector.text.contains("men · cohesion"),
        "Different crossing costs reach the live company inspector")
    setup.populate(v.playback.backend.GetBattlePreset("squadron_rear_charges"))
    var charges_recipe: String=setup.recipe()
    check(not charges_recipe.is_empty(),"Squadron rear charges preset validates")
    v.action("custom:"+charges_recipe)
    v.action("deploy:start")
    v.playback.playing=false
    v.playback.warm_start(500)
    v.refresh_frame()
    var charge_metrics: Dictionary=v.playback.backend.GetMetrics()
    check(charge_metrics.charge_impacts==3 and charge_metrics.impact_casualties>0,"All three preset charges reach impact")
    check(charge_metrics.melee_exchanges>0,"Live custom cavalry fights through exchanges")
    v.action("custom:"+grouped_recipe)
    v.action("deploy:start")
    check(v.playback.current.units[0].local_melee,"Saved comparison uses local melee")
    setup.populate(v.playback.backend.GetBattlePreset("company_square"))
    var square_recipe: String=setup.recipe()
    check(not square_recipe.is_empty(),"Company Square preset validates")
    v.action("custom:"+square_recipe)
    v.action("deploy:start")
    v.playback.playing=false
    v.units.selected=0
    v.refresh_frame();v.refresh_ui()
    check(v.hud.inspector.text.contains("Square perimeter · Closed"),"Square perimeter in inspector")
    v.playback.warm_start(650)
    v.refresh_frame();v.refresh_ui()
    check(v.playback.current.units[0].companies.filter(func(c):return c.shots>0).size()==3,"Three faces engage in Company Square")
    v.action("2d");await process_frame
    v.action("2d")
    v.action("scenario:combined-arms")
    v.playback.playing=false
    for unit in v.playback.current.units.values():
        if unit.info.army==0 and unit.info.category=="artillery":
            v.units.selected=unit.info.id
            break
    v.refresh_ui()
    var fire_policy = v.hud.order_buttons.artillery_fire
    check(fire_policy.visible and fire_policy.hotkey=="Y" and fire_policy.text=="Fire at will"
        and not v.hud.order_buttons.cease.visible, "Artillery shows one fire policy button with its shortcut")
    fire_policy.pressed.emit()
    v.playback.single_step()
    v.refresh_ui()
    check(v.playback.following.units[v.units.selected].hold_fire and fire_policy.text=="Hold fire",
        "Fire policy button holds artillery fire")
    var shortcut := InputEventKey.new()
    shortcut.keycode=KEY_Y
    shortcut.pressed=true
    v._handle_key(shortcut)
    v.playback.single_step()
    v.refresh_ui()
    check(not v.playback.following.units[v.units.selected].hold_fire and fire_policy.text=="Fire at will",
        "Artillery shortcut toggles back to fire at will")
    recipe.blue={"infantry":0,"cavalry":0,"artillery":0,
        "specialists":{"royal_grenadiers":1,"revolutionary_rifles":1}}
    recipe.symmetric=false
    recipe.battalion_companies=true
    recipe.width=1000
    recipe.height=600
    recipe.placements=[]
    v.action("custom:"+JSON.stringify(recipe))
    check(v.playback.backend.IsCustom(), "Grenadier and light-infantry recipe opens in Custom Battle")
    for unit in v.playback.current.units.values():
        if unit.info.army!=0:continue
        if unit.info.archetype=="royal_grenadiers":
            check(unit.strength==200 and v.playback.formations[unit.info.id]==["line","column","square"],
                "Custom Battle fields 200 grenadiers with the three battalion formations")
        if unit.info.archetype=="revolutionary_rifles":
            v.units.selected=unit.info.id
            v.refresh_ui()
            check(unit.strength==60 and unit.march_positions.size()==60 and v.hud.order_buttons.skirmish.visible
                and not v.hud.order_buttons.line.visible and not v.hud.order_buttons.column.visible,
                "Custom Battle fields a 60-soldier rifle detachment with only Loose available")
    v.queue_free();await process_frame
    print("Godot sandbox checks: ",checks,", failed: ",failed);quit(1 if failed else 0)

func check_melee_spacing() -> void:
    var figures := MeleeFigures.new()
    var left: MeleeFigures.Pose
    var right: MeleeFigures.Pose
    for step in range(60):
        figures.begin(.1)
        left = figures.place(left, Vector2.ZERO, 0.0, .85, Vector2.RIGHT, 1.0, 0.0, step * .1, 0)
        right = figures.place(right, Vector2(1, 0), PI, .85, Vector2.LEFT, 1.0, 0.0, step * .1, 53)
        figures.separate()
    check(left.position.distance_to(right.position) >= .64, "Opposing melee figures keep spacing at contact")
    var previous := left.offset.length()
    check(previous > .2, "Contact leaves a soldier out of their formation slot")
    figures.begin(.1)
    left = figures.place(left, Vector2.ZERO, 0.0, .85, Vector2.ZERO, 0.0, 0.0, 6.0, 0)
    check(left.offset.length() > 0.0 and left.offset.length() < previous, "Regrouping moves soldiers gradually")
    for step in range(60):
        figures.begin(.1)
        left = figures.place(left, Vector2.ZERO, 0.0, .85, Vector2.ZERO, 0.0, 0.0, 6.1 + step * .1, 0)
    check(left.offset.is_zero_approx() and is_zero_approx(left.heading), "Regrouping restores soldier position and facing")
