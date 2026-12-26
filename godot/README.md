# Quiberon 3D battlefield viewer

Godot 4.7.2 offers **Replay Mode** and **Live C# Simulation**, using the same 3D renderer, tactical camera and inspector. Live includes movement/terrain/LOS, infantry fire/melee, **morale, fleeing, rallying, cascades, cavalry charges, recoil and moving pursuit**, without Python. Milestone 4 adds physical round-shot ballistics, battery deployment, friendly fire and all six specialist archetypes. Milestone 5 adds autonomous tactical AI, named commanders, personalities and eight starting specializations. Native custom setup/deployment, infantry bayonet charges, all twelve acquired commander abilities and frozen results are also available. The six-battle Commonwealth campaign is now native C#, with persistent armies, rewards, events, objectives and between-battle saves. The complete Python/Pygame game continues working.

**Current launch:** `bash tools/godot.sh` opens the main menu in fullscreen. Use Godot’s `--windowed` launch option for a window. Choose **New Campaign** for the prologue, or **Custom Battle**
to edit armies/terrain, deploy both sides, choose commander abilities and start.
Completed live battles open the native results report. [Sandbox controls, recipes,
ability effects and headless commands](SANDBOX.md) describe the complete flow.
Command-line live/replay scenarios continue to bypass the menu.

**Custom Battle** records from the start of combat. Press **Ctrl+M** to mark a
moment with the selected regiment and an optional note. **Last battle** opens
the latest automatic save after results, restart or normal exit. Use **Save
replay** during play or in results to keep a named copy. Open the `.qbr` via
**Native Battle Replay** with the same simulation build. Drag the timeline or
choose a bookmark to watch its five-second lead-in and pause on the marked tick.
See [native replay controls and verification](NATIVE_REPLAYS.md).


## The Defence of the Commonwealth campaign

Choose **New Campaign** or **Continue Campaign** in the main menu. The persistent
starting force has two regular infantry, militia, National Cavalry and field
artillery, led by Niesiołowski under Kościuszko. Six stages include a rescue or
interception branch; Cook and Despard introduce allied forces. Use the existing
results screen’s **Continue campaign** button for rewards, events and assignments.

The campaign overview shows a card for each regiment with its faction flag,
strength, figure, and commander. Use **Change commander** to assign a reserve
officer or swap compatible officers between regiments. Each card lists its
commander’s acquired upgrades and their effects.

[Campaign rules, all encounters, upgrades, saves, headless commands, measured
results and AI limitations](../docs/COMMONWEALTH_CAMPAIGN.md).

```bash
bash tools/dotnet.sh build godot/Quiberon.csproj
bash tools/godot.sh
bash tools/dotnet.sh test godot/Simulation.Tests
bash tools/godot.sh --headless --script tests/test_campaign.gd
```

Native save: `user://commonwealth-campaign-v1.json`. Saves occur between battles
and at reward/event screens; completed results apply once. Custom battles and
Python recording replay retain their independent flows. CLI `--campaign-stage=3`
opens an isolated development battle and never overwrites the campaign slot.

## Rivers, crossings and weather

Live battles now support authoritative rivers, timed bridge/ford crossings,
roads/tracks, directional earthworks/barricades and fixed Clear/Rain/Fog weather.
The existing renderer also shows these features in the same battle's 2D view.
[Environment rules, JSON examples, authoring helper, tests, benchmarks and limits](ENVIRONMENT.md).

```bash
bash tools/dotnet.sh build godot/Quiberon.csproj
bash tools/godot.sh -- --live --combat-scenario=environment-vistula --paused
```

Choose an `Environment A–H` laboratory in the Live scenario selector, or load the
Vistula-style laboratory preset in Custom Battle. The setup weather selector keeps
the authored terrain. Right-click the other bank for automatic crossing routing;
**Route** selects a particular bridge/ford. A pinned infantry Line must receive a
Column order before using a narrow bridge. **F8** shows banks, routes, lane reservations
and waiting IDs. Infantry/cavalry/artillery retain their ordinary combat systems;
this milestone adds no crossing-assault planner or campaign missions.

## Commonwealth Stage 1 roster and historical officers

The **15 core campaign units** and **14 recommended historical commanders** are
available for ordinary live/custom battles. This is content preparation, not the
six-mission campaign. [Roster, exact signatures, laboratories and measured results](../docs/COMMONWEALTH_STAGE1.md).

In Custom Battle, use **+ Add units…** and combine faction/category filters to
build coalition armies. Load a `Commonwealth lab …` preset for a ready deployment.
Before starting, select any regiment and open **AI** to assign a compatible unique
historical officer or reroll a generic commander. Army commanders have separate
Blue/Red selectors. Historical signatures are fixed; acquired abilities remain the
existing optional sandbox setup. Saves retain both types of assignment.

Choose **Unit Testing Ground** from the main menu or **Unit test** in the
battle viewer. Pick a unit for Blue and an opponent. Tests start paused on
flat ground with Blue selected.

- Pick a holding **Infantry line**, **Infantry square**, **Infantry column**
  or **Cavalry line** to practise charges. Select Blue's unit, set the angle
  and distance, then press **Start test**.
  Blue faces Red. The angle rotates Red in place, from 0° head-on to ±90°
  on the flanks and 180° from behind. Distance is 60–250 m between centres.
  Both sides start with fire withheld. Red holds its position and fights back
  in melee. Press **B** for infantry Charge or right-click Red to order
  cavalry to attack. Riders charge automatically. Press **Space** to run. **R** resets the same test paused. Reopen **Unit
  test** to change the angle.
- **Charging Scythemen** sends a Scythemen regiment towards you from 180 m
  away. **R** restarts the same matchup.

Choosing infantry or cavalry reveals **Melee**.
**Individual exchanges** is the default here and in [Custom Battle](SANDBOX.md#custom-battle-flow) and the campaign. Fighters strike on
separate 1–3 second timers within 1.65 m for foot against foot,
2.4 m for riders against infantry and 3 m between riders. Up to three attackers
can engage a soldier at 100%, 70% and 40% effectiveness. Opening surprise
fades over three seconds. Individual facing still matters after that.
**Grouped exchanges** checks the same individual contacts with a shared
two-second roll per company pairing. Both modes resolve cavalry impact per
rider. Try **Standard Cavalry** at 165° and 100 m. In the 1v1 Matchup Lab use
**Melee timing** to compare the modes. For a live scenario append
`:grouped` to a test ID. The optional target suffix
`:square`, `:column` or `:cavalry` comes before the mode. Omitting the
target suffix keeps the original infantry line.

```bash
bash tools/godot.sh -- --live --combat-scenario=line-test:infantry:90:60
bash tools/godot.sh -- --live --combat-scenario=line-test:cavalry:0:100:square
bash tools/godot.sh -- --live --combat-scenario=commonwealth-battle-coalition
bash tools/dotnet.sh test godot/Simulation.Tests
bash tools/godot.sh --headless --script tests/test_commonwealth.gd
.venv/bin/python -m migration_tools.evaluate_commonwealth --suite battles --seeds 17 31 73 --swap
.venv/bin/python -m migration_tools.benchmark_ai --commonwealth --repeats 3
.venv/bin/python -m migration_tools.benchmark_live --commonwealth --frames 600
```

The existing camera, facing ghosts, nominal range rings, pause/speed controls,
same-battle 2D/3D view switch and Python Replay Mode are shared with this content.

## Build and launch live mode

Use **Godot 4.7.2 .NET** and a **.NET 10 SDK**. Tested locally: SDK 10.0.403, runtime 10.0.14 and the official Linux x86_64 Godot .NET build. The ordinary installed `godot` remains usable for replay, but cannot run C#.

From the repository root:

```bash
# First-time Linux x86_64 setup, if needed; installs only into ignored .tools/:
bash tools/bootstrap_dotnet.sh
bash tools/dotnet.sh build godot/Quiberon.csproj
bash tools/godot.sh                 # Main menu: Custom Battle, Live scenarios or Replay
bash tools/godot.sh -- --live        # Or enter live mode directly
bash tools/godot.sh --editor        # Open the matching .NET editor
```

The toolchain is already installed and the project built in this workspace. The wrappers set `DOTNET_ROOT`, SDK lookup and local caches. If using an existing installation, set `GODOT_DOTNET` to the .NET Godot executable and use a system .NET 10 SDK. On other platforms, use `dotnet build godot/Quiberon.csproj`, then the matching .NET editor/executable with `--path godot`. The SDK's global configuration accepts .NET 10 feature-band updates. [Official Godot downloads](https://godotengine.org/download/), [Microsoft SDK installation](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-install-script).

The top-left selector offers **Python replay**, **Native replay** and **Live (C#)**.
Python replay reopens the last selected Python recording. The bundled completed battle is the initial Python replay. A standard Godot launch still works independently:

```bash
godot --path godot
# Preserved original viewer:
godot --path godot --scene res://scenes/battlefield.tscn
```

Python replay needs no .NET SDK or additional assets. **Open recording** selects another `metadata.json` in Python mode or a `.qbr` in native replay mode. Existing Python version-1 recordings work without conversion. The **2D view** button displays the current live battle or replay without restarting it. **3D view** returns to the same battle. Both views share the clock and selection. [Legacy standalone 2D instructions](README_2D.md) remain available.

## Live controls

Live defaults to **Player versus AI** (`ai-player`), opening paused when selected through the mode selector. Use **AI** to configure Blue/Red strategies and the selected commander before Play. `ai-combined` runs both armies autonomously. The top-row selector reads the native scenario registry: eleven AI/commander demonstrations, thirteen artillery/specialist demonstrations, nine morale/cavalry demonstrations, six infantry combat scenarios, and preserved **Movement Sandbox** / **Terrain March**. Only Blue is controllable. AI scenarios use the four native army doctrines and autonomous commanders; older fixtures retain their explicit historical rules.

| Input | Live action |
|---|---|
| Left click | Select friendly formation/flag |
| Right click terrain | Move; hold and drag to set arrival facing before release |
| Right click enemy | Attack that regiment; approach, turn and fire when a lane is available |
| L / J / K | Line / column / loose skirmish; also available as buttons |
| H / V | Hold and fire / advance and engage; also available as buttons |
| B / U | Charge / pursue current enemy (cavalry only; pursuit needs a routing target) |
| X / G | Disengage / reform by holding for ordinary recovery |
| Space | Pause/resume |
| 1 / 2 / 3 / 4 | 1× / 2× / 4× / 10× |
| . | Advance one tick while paused |
| R | Reset the live scenario with fresh state |

C remains camera-follow, so **J** replaces the Python column shortcut. Formation controls respect archetype compatibility and the seven-second transition. Queued orders take effect on the next tick. Strength, morale, cohesion, fatigue, reload and visibility are authoritative. Flags show morale/cohesion/strength plus state warnings; the inspector includes charge state, actual speed, momentum, cooldown, pursuit target, rally progress and recent reasons. **Routing/rallying units reject ordinary orders until they return to duty.** Reform is a hold/recovery command, not instant rallying or a charge reset. Hold can still fight enemies already in contact; Disengage turns and moves away normally.

Infantry Attack seeks a firefight; Cavalry Attack approaches and charges when eligible, then may pursue a broken target. Hold does not initiate a distant pursuit. Explicit Pursue ends when its assigned target dies, escapes or recovers. Battles finish when an army remains below **18% effective starting strength for 12 seconds**; routed survivors are not counted as casualties. Reset restores fresh state. Live has no timeline seeking. All camera controls remain independent and work while paused.

Launch any new demonstration directly:

```bash
bash tools/godot.sh -- --combat-scenario=prepared-charge
# Other IDs: infantry-under-fire, cascading-rout, flank-charge, wavering-charge,
# routing-pursuit, shared-pursuit, safe-rally, difficult-charge
bash tools/godot.sh -- --combat-scenario=routing-pursuit --live-seed=31
```

The six previous IDs (`infantry-duel`, `ridge-defence`, `forest-engagement`, `flank-attack`, `friendly-obstruction`, `combined`) also run with morale/cavalry in normal Live mode. `--combat-scenario=benchmark-dynamics-60` loads an active stress fixture; `--live-warmup-ticks=140 --live-speed=4` pre-rolls exactly 14 simulated seconds before viewing at 4×. Developer pre-roll executes real ticks, not replay seeking. `--legacy-combat` preserves the frozen M2 rules for regression/benchmark comparisons only. Old headless fixture JSON retains its explicit dynamics flags.

Movement developer flags are preserved: `--live-terrain`, or `--live --live-count=60 --march`. All six specialists are functional in normal live combat, including woodland fire/melee, Prussian drill, Grenadier support, Uhlan exploitation, rifle aiming and horse-battery mobility. Batteries fire physical projectiles and remain weak in crew melee. All surviving effective regiment strength counts toward morale victory, as in Python. [MORALE_CAVALRY.md](MORALE_CAVALRY.md) documents current dynamics; [COMBAT.md](COMBAT.md) retains the musket/melee foundation and [LIVE_SIMULATION.md](LIVE_SIMULATION.md) the movement architecture.

## Controls

| Input | Action |
|---|---|
| WASD / arrows | Pan relative to camera heading |
| Q / E | Orbit left/right around the ground focus |
| Shift | Faster pan |
| Middle drag | Grab and drag terrain |
| Alt + middle drag | Orbit and tilt, from 0° (level) to 88° |
| Wheel | Physically move closer to / farther from terrain under the cursor |
| Home | Smooth overview of the whole battlefield |
| F | Focus selected regiment, preserving angle/zoom |
| C | Follow selected regiment; manual pan/orbit cancels |
| T | Toggle near-vertical orthographic tactical view; restore previous view |
| P | Switch orthographic/perspective, preserving focal-plane scale |
| Left click | Select a formation or its flag |
| Escape | Deselect / end following |
| Space / R | Pause or restart replay |
| 1 / 2 / 4 | Replay speed |

The timeline seeks both directions. Replay rate/pause never changes camera speed. UI panels consume selection/scroll; camera shortcuts are disabled during text entry and modal dialogs. The right information panel scrolls on small windows.

The default camera is **perspective**. Wheel input dollies the camera through the scene with a fixed field of view, so approaching formations also brings the camera lower and closer to them. Scrolling from an orthographic/overhead view switches to perspective for this same physical movement. `--perspective` and `--orthographic` explicitly select the initial projection.

**Camera settings** exposes live sensitivities and responsiveness. Defaults and all other limits are exported in [tactical_camera.tres](resources/tactical_camera.tres), implemented by [camera_settings.gd](scripts/three_d/camera_settings.gd). Remap `camera_*` actions in **Project Settings → Input Map**. See [CAMERA.md](CAMERA.md) for detailed behaviour and tuning. Live settings last for the session; edit the resource for persistent defaults.

## World and visuals

One Godot unit is one metre: Python `(x,y)` maps to Godot `(x,elevation,z=y)`. Models face local +X and rotate about Y by **negative** recorded facing. Cannonball height is already absolute elevation and is not added to the terrain again.

Terrain is an indexed, shaded heightfield mesh generated once from the recording's analytic Gaussian/compact hills. The default spacing is 5 m, with a 200,000-vertex target that adapts on large maps. Mesh grounding and mouse rays use identical triangular interpolation, avoiding a separate flat picking plane. Finite-feature supports and static forest candidate cells avoid all-feature scans during map construction. Forests use deterministic, ground-aligned tree batches grouped into 160 m cells. Nearby selected foliage fades; distant foliage is lighter. Flags remain visible above/through trees.

Regiments use MultiMesh batches of low-poly bodies, heads, legs, headwear and muskets; cavalry adds horses/riders and Uhlan lances; artillery has cannons, wheels, crew and horse-battery teams. Default infantry/cavalry visual capacity is **32 figures**, scaled down with actual surviving strength; artillery uses recorded gun count. Stable centre-out slots avoid repacking all survivors after casualties. Line, column and loose footprints come from snapshots; cohesion/routing add bounded visual disorder only.

[unit_visuals.json](resources/unit_visuals.json) maps stable archetype IDs to placeholder uniform/model profiles. Allegiance remains visible in flags/borders so mixed-faction sandbox armies work. Woodland infantry uses a neutral, unexaggerated design. These are stylized placeholders, not detailed historical uniform reconstructions.

[presentation_3d.tres](resources/presentation_3d.tres) controls figure count, terrain resolution/budget, forest density/chunks, foliage fading, distant figure cutoff and shadows. Above the distant cutoff, tactical footprints/flags remain while figures are omitted; selection keeps its figures visible. Meshes/materials are shared, static terrain is cached, and unchanged paused regiment transforms are reused. No decorative figure has a Node, collider, pathfinding, AI, health or morale of its own.

## Structure

- `scenes/battlefield_3d.tscn`: default presentation controller and UI.
- `scripts/three_d/viewer_3d.gd`: recording/playback orchestration; a dedicated 3D SubViewport keeps camera rays separate from HUD coordinates.
- `tactical_camera.gd` / `camera_settings.gd` / `camera_bindings.gd`: reusable camera, resource tuning and InputMap defaults.
- `world_3d.gd` / `terrain_surface.gd` / `terrain_mesh.gd`: coordinate contract and shared surface/mesh.
- `mesh_kit.gd` / `regiment_view_3d.gd` / `forest_view.gd`: procedural assets and batches.
- `effects_3d.gd` / `unit_markers.gd`: recorded shots/smoke/impacts/rout/rally effects and readable tactical markers.
- `replay_hud.gd`: replay controls and the existing inspection pattern adapted to 3D.
- Existing `recording_source.gd`, `battle_frame.gd`, `playback.gd`: reused file adapter, presentation DTOs and replay clock. `battlefield_2d.gd` reuses the 2D terrain/unit renderers inside the current viewport, sharing live/replay frames and controls. The original standalone replay scene remains runnable.
- `Simulation/`: standalone double-precision .NET library, independent of Godot.
- `Simulation.Tests/`, `Simulation.Runner/`: xUnit tests and headless executable, hidden from Godot asset import with `.gdignore`.
- `scripts/simulation_adapter/`: C# bridge and live source supplying the same `BattleFrame` pairs without JSON.
- `Quiberon.csproj` / `Quiberon.sln`: small Godot adapter project and solution; ordinary headless projects remain separately buildable.

## C# tests, fixtures and headless execution

Use the [validation guide](../docs/wiki/validation.md) for the current test
suite. Python reference generation and comparison commands below are
optional migration tools. Historical snapshots may differ from current gameplay.

```bash
bash tools/dotnet.sh test godot/Simulation.Tests/Simulation.Tests.csproj -c Release
bash tools/dotnet.sh build godot/Simulation.Runner/Simulation.Runner.csproj -c Release
bash tools/dotnet.sh run --project godot/Simulation.Runner -c Release --no-build -- --scenario straight --seed 17 --output benchmark-results/straight-csharp.json
.venv/bin/python -m migration_tools.movement_reference --compare benchmark-results/straight-csharp.json
bash tools/godot.sh --headless --script tests/test_live.gd
bash tools/godot.sh --headless --script tests/test_combat.gd
bash tools/godot.sh --headless --script tests/test_dynamics.gd
.venv/bin/pytest -q

# Regenerate Python movement fixtures, only when intentionally updating the oracle:
.venv/bin/python -m migration_tools.movement_reference --generate
# Equivalent movement-only workloads, three sequential repeats:
.venv/bin/python -m migration_tools.benchmark_movement --repeats 3
# All four live GPU counts, run sequentially:
.venv/bin/python -m migration_tools.benchmark_live --frames 600
# Equivalent M2 ordinary-infantry phases; three sequential repeats, JSON + CSV:
.venv/bin/python -m migration_tools.benchmark_combat --repeats 3
# Matched M3 morale/routing/charge/pursuit workloads:
.venv/bin/python -m migration_tools.benchmark_dynamics --repeats 3
.venv/bin/python -m migration_tools.benchmark_live --dynamics --frames 600
bash tools/dotnet.sh run --project godot/Simulation.Runner -c Release --no-build -- --combat-scenario routing-pursuit --duration 60 --output benchmark-results/pursuit.json
# Separate allocation diagnostic pass; do not use its timings as benchmark data:
bash tools/dotnet.sh run --project godot/Simulation.Runner -c Release --no-build -- --combat-scenario benchmark-dynamics-60 --benchmark --allocation-profile --output benchmark-results/dynamics-allocations.json
# GPU live combat timing (independent of the console benchmark):
.venv/bin/python -m migration_tools.benchmark_live --combat --frames 600
bash tools/dotnet.sh run --project godot/Simulation.Runner -c Release --no-build -- --combat-scenario infantry-duel --duration 1200 --output benchmark-results/duel.json
# Regenerate the isolated Python combat oracle only when intentionally updating it:
.venv/bin/python -m migration_tools.combat_reference --generate
.venv/bin/python -m migration_tools.dynamics_reference --generate
# Live GPU timing, independent of the headless movement benchmark:
bash tools/godot.sh -- --live --live-count=60 --march --camera-span=800 --benchmark-frames=600 --benchmark-output="$PWD/benchmark-results/live-60.json"
```

The runner accepts fixture paths or names, `--duration SECONDS`, `--seed N`, `--benchmark` and `--warmup`. Keep the fixture's default duration when comparing every reference sample. It exports JSON only for offline inspection, never as a per-frame live bridge. [Fixture format](../migration_tools/movement_fixtures/README.md) and [measured results/migration status](../MIGRATION.md) explain scope and numerical tolerances. The standard .NET test runner uses local loopback sockets; restricted sandboxes must permit them. A full solution build can use `bash tools/dotnet.sh build godot/Quiberon.sln -m:1`.

## Recording, tests and benchmarks

```bash
.venv/bin/python -m migration_tools.record_battle --seed 7 --duration 650 --output recordings/new-battle
godot --path godot -- --recording="$PWD/recordings/new-battle/metadata.json"
.venv/bin/pytest -q
godot --headless --path godot --script tests/test_camera_3d.gd
godot --headless --path godot --script tests/test_viewer_3d.gd
godot --headless --path godot --script tests/test_playback.gd

.venv/bin/python -m migration_tools.benchmark_viewer --mode prepare
.venv/bin/python -m migration_tools.benchmark_viewer --mode graphics --viewer 3d --frames 600
.venv/bin/python -m migration_tools.benchmark_viewer --mode graphics --viewer 2d --frames 600
```

The tool reuses prepared recordings; choose a fresh `--output-dir` for new inputs. Reports distinguish GPU rendering from headless validation and Python simulation. See [VIEWER_3D.md](VIEWER_3D.md) for measured results, validation and limitations. Native tests skip through pytest if Godot is absent.

Repeatable visual inspection:

```bash
godot --path godot -- --paused --seek=60 --focus-id=4 --camera-span=32 --camera-pitch=35 --screenshot=/tmp/cavalry.png
godot --path godot -- --perspective --benchmark-frames=600 --benchmark-output=/tmp/3d.json
```

A sample interval of 0.5 s keeps the bundled replay compact; use the exporter's default 0.1 s interval when examining short projectile flights/bounces. Effects are rebuilt from the current event window on every seek/reset. Campaign remains in Python; acquired abilities can now be selected and saved in native sandbox recipes. Windows and packaged executable exports remain untested. Include JSON/JSONL/profile files as non-resource files when packaging. Shader warm-up and large map construction can pause the viewer briefly at load.


## Milestone 4 combined arms

The developer selector includes `open-shot`, `ricochet`, `artillery-hills`,
`enfilade`, `friendly-fire`, `battery-under-attack`, `prussian-drill`,
`woodland-specialists`, `grenadier-support`, `uhlan-charge`, `rifle-engagement`,
`horse-redeployment` and `combined-arms`. All use fixed seeds. Normal live combat
also enables new mechanics in earlier templates; old headless reference fixtures
preserve their original explicit feature flags.

```bash
bash tools/dotnet.sh build godot/Quiberon.csproj
bash tools/godot.sh -- --combat-scenario=combined-arms --live-seed=17
bash tools/godot.sh -- --combat-scenario=friendly-fire
bash tools/godot.sh --headless --script res://tests/test_artillery.gd
.venv/bin/python -m migration_tools.artillery_reference
.venv/bin/python -m migration_tools.benchmark_artillery --repeats 3
.venv/bin/python -m migration_tools.benchmark_live --artillery --output-dir benchmark-results/m4-gpu
```

**Y / I** hold/resume fire without forgetting the target; **O** selects manual
skirmish stance/loose formation; **X** disengages. Right-click enemy orders Attack,
including automatic battery reload/fire and cavalry charge/pursuit. Ground moves
limber artillery and require setup on arrival. **F8** toggles shot tangents,
range/arcs/targets/aura rings and projectile energy/bounce text. Camera bindings
are unchanged. Skirmish stance does not run the deferred autonomous standoff AI.

### Inspecting individual fighters

Select a regiment in a live **3D** battle or a native replay and press **F4**.
Hover a dot to inspect a soldier, rider or gunner. Click the dot to pin it
and click it again to release. Without a pin or hover, the panel follows the
most recent attack by a surviving model. Pause and press **.** for one tick.

- **F2** toggles stable model numbers. Zoom in to separate overlapping labels.
  The highlighted number stays visible. IDs start at zero within each regiment
  and surviving models keep their numbers when others die.
- **F3** toggles all opponent links. The highlighted link is gold.
  **Approach #23 / 1** means the fighter is steering towards model 1 of
  regiment 23. **Duel** identifies the actual exchange partner. Attacker
  number gives the fighter's place among attackers engaging that opponent.
- Green indicates a pending or active exchange, yellow closing, blue searching,
  red a blocked step, orange turning, white reforming, purple pursuit and grey
  other activity. Speed measures individual displacement over the latest 0.1 s.
  Dispersed cavalry hide squadron outlines and march previews during combat.
- **Last attack** retains the most recent resolved melee, pursuit, resistance
  or mounted impact attempt. Its opponent can differ from the current target.
  The panel shows the actual roll, its lethal interval and the result.
  The second participant's interval starts where the first one's ends.
  Grouped timing displays the shared roll as applied to this strike.
  **Current** shows each opponent's effective skill, kill chance and the
  remaining time to the next attack. Expand the window vertically for
  the full modifier breakdown. See [duel examples](../docs/wiki/duels.md).
  A successful roll can still meet the pursuit limit or hit a model already
  killed in the same step. An exchange may lose contact before it rolls.
  Aggregate fire and infantry impact effects have no individual roll here.

The battery inspector exposes crew-supported operational guns, limber/setup/reload
and hold-fire state. Rifle aimed bonus and Prussian drill are situational factors;
trait descriptions are in the same panel. The 23 native profiles share the
same battalion renderer and faction visual definitions.
See the [regiment stat reference](../simulation_data/regiment_archetypes.md) for
the fields, defaults, and rebuild command.
See [full artillery/specialist rules and limitations](ARTILLERY_SPECIALISTS.md),
[MIGRATION.md](../MIGRATION.md) and [performance measurements](../PERFORMANCE.md).


## Milestone 5 autonomous battles and officers

```bash
bash tools/dotnet.sh build godot/Quiberon.csproj
bash tools/godot.sh -- --combat-scenario=ai-player --paused
bash tools/godot.sh -- --combat-scenario=ai-combined --live-speed=4
bash tools/dotnet.sh run --project godot/Simulation.Runner -c Release -- --combat-scenario ai-combined --duration 1200 --output benchmark-results/ai-battle.json
bash tools/godot.sh --headless --script res://tests/test_ai.gd
.venv/bin/python -m migration_tools.ai_reference
.venv/bin/python -m migration_tools.evaluate_ai --seeds 17 31 73 --swap
.venv/bin/python -m migration_tools.benchmark_ai --repeats 3
.venv/bin/python -m migration_tools.benchmark_live --ai --output-dir benchmark-results/m5-gpu
```

The **AI** dialog selects manual/balanced/all_out_attack/hold_the_line/skirmish
for each army; defensive anchors are original deployment positions. Before the
first tick, select a regiment and reroll its officer or choose compatible traits.
After starting, those edits lock. Army objectives and selected-Blue autonomy remain
adjustable. Explicit unit Hold/Move/Attack/Disengage and manual formation choices
stay pinned; release **Autonomous** to resume planning. Hold-fire control remains
independent. Mandatory routing/rallying overrides ordinary orders. Reset preserves
commander and army setup. Commanders use a separate seed, so changing combat seed
does not silently reroll them. Enemy regiments are inspectable in AI scenarios;
manual battlefield orders still control Blue only.

The selected-unit inspector shows actual decisions/reasons, order owner, next
scheduled decision, threat/target assessment and conditional trait effects.
Current targets/destinations and F8 debug remain available; camera controls are
unchanged. All camera motion works while paused and at every simulation speed.

Additional scenario IDs: `ai-infantry`, `ai-cavalry-reserve`, `ai-exposed-flank`,
`ai-forest`, `ai-rifles`, `ai-artillery`, `ai-horse-artillery`, `ai-personalities`,
`ai-specializations`. [AI_COMMANDERS.md](AI_COMMANDERS.md) documents actual policies,
modifier caps, generation, source differences and limitations; [MIGRATION.md](../MIGRATION.md)
and [PERFORMANCE.md](../PERFORMANCE.md) contain measured results. JSON scenarios
can set `aiEnabled`, `commandersEnabled`, `commanderSeed`, `aiDecisionTicks`,
`aiArmies`, `aiStrategies`, and per-unit `commander`/`autonomy`. The runner reports
`timedOut` separately from victory and includes participation telemetry.
