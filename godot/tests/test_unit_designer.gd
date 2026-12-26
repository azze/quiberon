extends SceneTree
# Run with isolated XDG_DATA_HOME. This exercises the real user:// unit library.
const Menu = preload("res://scripts/main_menu.gd")
const Setup = preload("res://scripts/three_d/battle_setup.gd")
const Backend = preload("res://scripts/simulation_adapter/LiveSimulationBridge.cs")
var checks := 0
var failed := false

func check(ok: bool, what: String) -> void:
    checks += 1
    if not ok:
        failed = true
        push_error(what)

func _initialize() -> void: run.call_deferred()

func run() -> void:
    root.size = Vector2i(1280,720)
    var menu := Menu.new()
    root.add_child(menu)
    menu.enter("designer")
    var editor = menu.get_child(-1)
    await process_frame
    check(editor.list.item_count >= 23,"Library opens with official templates")
    for id in ["infantry","prussian_grenadiers","cavalry","artillery","austrian_girardoni_jagers","commonwealth_scythemen","hanover_rocket_artillery"]:
        editor.select_unit(id)
        for i in editor.section.item_count:
            editor.section.select(i)
            editor.build_form()
        check(not editor.valid_json.is_empty(),"Valid copy of "+id)
        editor.scale_choice.select(2)
        editor.render_preview()
        await process_frame
        var model = editor.preview.figures.get_child(-1)
        check(model.multimesh.instance_count==editor.draft.strength,"Full strength "+id)
        if not editor.scale_choice.is_item_disabled(1):
            editor.scale_choice.select(1)
            editor.render_preview()
            await process_frame
            check(editor.preview.figures.get_child(-1).multimesh.instance_count<editor.draft.strength,"Subdivision view "+id)
    editor.select_unit("infantry")
    editor.edit("loadout","girardoni",true)
    editor.validate()
    check(editor.draft.defaultFormation=="skirmish" and editor.draft.weapon.magazineCapacity==20,"Repeater uses individual magazines")
    editor.select_unit("infantry")
    editor.edit("name","Test Riflemen")
    editor.edit("role","rifles",true)
    editor.edit("loadout","rifle",true)
    editor.edit("strength",72)
    editor.validate()
    check(editor.draft.defaultFormation=="skirmish" and editor.draft.weapon.id=="rifle","Converted to rifle role")
    editor.show_differences()
    var differences = editor.get_child(-1)
    check(differences.visible and differences.get_child(0).get_child(0).get_child_count()>4,"Stat differences")
    differences.hide()
    var old_odds: String = editor.odds.text
    editor.fighters[0].fatigue.value=80
    check(old_odds!=editor.odds.text,"Odds respond to fatigue")
    editor.edit("strength",0)
    editor.validate()
    check(editor.save.disabled and editor.test.disabled,"Invalid draft disabled")
    editor.undo.pressed.emit()
    check(editor.draft.strength==72,"Undo")
    editor.redo.pressed.emit()
    check(editor.draft.strength==0,"Redo")
    editor.undo.pressed.emit()
    editor.open_lab()
    var lab = editor.get_child(-1)
    lab.trials.value=1
    lab.behaviours[1].select(0)
    lab.run_matchup()
    var deadline := Time.get_ticks_msec()+20000
    while lab.run_button.disabled and Time.get_ticks_msec()<deadline: await create_timer(.02).timeout
    check(lab.previous.contains("Test Riflemen") and lab.previous.contains("Average losses"),"Trial with unsaved draft: "+lab.status.text)
    lab.back_button.pressed.emit()
    await process_frame
    check(editor.page.visible and editor.dirty and editor.last_report!="","Back from lab")
    editor.open_test()
    var viewer = editor.get_child(-1)
    for i in 6: await process_frame
    check(viewer.is_live and viewer.playback.current.units[0].info.archetype==editor.draft.id,"Testing Ground gets draft")
    viewer.action("unit-test")
    check(viewer.hud.test_picker.filtered[0].id==editor.draft.id,"Draft can face alternate test opponents")
    viewer.hud.test_picker.hide()
    viewer.action("menu")
    await process_frame
    check(editor.page.visible and editor.dirty,"Back from Testing Ground")
    editor.save_unit()
    var id: String = editor.draft.id
    check(editor.library.has(id) and not editor.dirty,"Save template")
    editor.export_unit("user://unit-test.json")
    editor.import_unit("user://unit-test.json")
    check(editor.draft.id!=id and editor.draft.strength==72,"Import as a copy")
    editor.closed.emit()
    await process_frame
    var native = Backend.new()
    var setup := Setup.new()
    root.add_child(setup)
    setup.open_setup(native)
    setup.counts[0][id].value=1
    setup.open_unit_designer()
    editor=setup.get_child(-1)
    editor.select_unit(id)
    editor.edit("strength",74)
    editor.save_unit()
    editor.closed.emit()
    await process_frame
    var json:=setup.recipe()
    check(not json.is_empty(),"Round trip configuration: "+setup.message.text)
    check(JSON.parse_string(json).unit_templates[0].strength==74,"Fresh library and existing counts")
    setup.open_unit_designer()
    editor=setup.get_child(-1)
    editor.select_unit(id)
    editor.edit("strength",76)
    editor.save_unit()
    editor.closed.emit()
    await process_frame
    setup.populate(json)
    check(JSON.parse_string(setup.recipe()).unit_templates[0].strength==74,"Saved template has priority")
    setup.use_latest.button_pressed=true
    check(JSON.parse_string(setup.recipe()).unit_templates[0].strength==76,"Use newer revision on request")
    setup.open_unit_designer()
    editor=setup.get_child(-1)
    editor.bridge.Remove(id)
    editor.closed.emit()
    await process_frame
    setup.populate(json)
    check(setup.counts[0][id].value==1 and setup.counts[1][id].value==1,"Setup recovers embedded template")
    check(native.InitializeCustom(setup.recipe()),"Reopen after deletion: "+native.SetupError)
    setup.queue_free()
    menu.queue_free()
    await process_frame
    print("Unit designer checks: ",checks,", failed: ",failed)
    quit(1 if failed else 0)
