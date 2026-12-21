extends SceneTree

const Lab = preload("res://scenes/matchup.tscn")

func _initialize() -> void:
    run.call_deferred()

func run() -> void:
    var lab = Lab.instantiate()
    root.add_child(lab)
    lab.trials.value = 2
    lab.behaviours[1].select(0)
    lab.run_matchup()
    var deadline := Time.get_ticks_msec() + 20000
    while lab.run_button.disabled and Time.get_ticks_msec() < deadline:
        await create_timer(.02).timeout
    var raw: String = lab.backend.Poll()
    var data = JSON.parse_string(raw) if not raw.is_empty() else null
    if data == null or not data.has("results") or data.results.size() != 2:
        push_error("Matchup batch failed: " + lab.status.text)
        quit(1)
        return
    var ranged := 0
    var melee := 0
    var routs := 0
    for result in data.results:
        ranged += int(result.red.ranged)
        melee += int(result.blue.melee) + int(result.red.melee)
        if result.red.firstRout != null or result.blue.firstRout != null: routs += 1
        if result.blue.ranged != 0:
            push_error("The melee side should hold its fire")
            quit(1)
            return
    if ranged == 0 or melee == 0 or routs == 0 or not lab.report.text.contains("Average losses"):
        push_error("Matchup report lacks expected ranged losses, melee losses or rout timing")
        quit(1)
        return
    print(lab.status.text)
    print(lab.report.text)
    lab.trials.value = 1
    lab.melee_mode.select(1)
    lab.distance.value = 350
    lab.behaviours[1].select(1)
    lab.run_matchup()
    deadline = Time.get_ticks_msec() + 20000
    while lab.run_button.disabled and Time.get_ticks_msec() < deadline:
        await create_timer(.02).timeout
    raw = lab.backend.Poll()
    data = JSON.parse_string(raw) if not raw.is_empty() else null
    if data == null or not data.has("results") or data.results[0].outcome != "Timeout" or data.results[0].seconds != 240 or not lab.report.text.contains("Grouped exchanges"):
        push_error("An out-of-range standoff should end as a timeout")
        quit(1)
        return
    print("Matchup Lab verified melee, ranged losses, routs and timeouts.")
    quit()
