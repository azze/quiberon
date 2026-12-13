# Build, test, and reproduce

[Wiki home](README.md)

Run these examples from the repository root. See the
[Godot setup guide](../../godot/README.md) for the supported .NET 10 SDK and
Godot 4.7.2 .NET release. The wrappers pick up the project-local tools under
`.tools/`. Python setup is in the [root README](../../README.md#install-and-launch).

## Common commands

```bash
bash tools/dotnet.sh build godot/Quiberon.csproj
bash tools/godot.sh

bash tools/dotnet.sh test godot/Simulation.Tests
bash tools/dotnet.sh test godot/Simulation.Tests --filter FullyQualifiedName~EnvironmentTests
.venv/bin/python -m pytest -q
```

For Godot tests that may write a campaign save, use a fresh user-data directory
on Linux. Environment, campaign, and view-switch checks can be run independently.

```bash
test_data=$(mktemp -d)
XDG_DATA_HOME="$test_data" XDG_CONFIG_HOME="$test_data" \
  bash tools/godot.sh --headless --script tests/test_campaign.gd
bash tools/godot.sh --headless --script tests/test_environment.gd
bash tools/godot.sh --headless --script tests/test_view_switch.gd
```

| Regression | Useful suites |
| --- | --- |
| Navigation, terrain, sight, and weather | [EnvironmentTests](../../godot/Simulation.Tests/EnvironmentTests.cs), [Godot environment checks](../../godot/tests/test_environment.gd) |
| Custom Battle terrain generation and saves | [CustomTerrainTests](../../godot/Simulation.Tests/CustomTerrainTests.cs), [Godot sandbox checks](../../godot/tests/test_sandbox.gd) |
| Heightmap interpolation, slopes, and serialization | [HeightLayerTests](../../godot/Simulation.Tests/HeightLayerTests.cs) |
| Designer outlines, pen strokes, validation, and deployment | [Godot map designer checks](../../godot/tests/test_map_designer.gd) |
| Projectile physics, explosive ammunition, and woodland | [ArtilleryTests](../../godot/Simulation.Tests/ArtilleryTests.cs), [Godot artillery checks](../../godot/tests/test_artillery.gd) |
| Repeating rifle and magazine timing | [RepeatingRifleTests](../../godot/Simulation.Tests/RepeatingRifleTests.cs), [Godot combat checks](../../godot/tests/test_combat.gd) |
| Testing ground vs Scythemen | **Unit Testing Ground** on the main menu or `--combat-scenario scythemen-test:<archetype-id>` in the headless runner. [Live controls](../../godot/README.md), [Test ground regressions](../../godot/Simulation.Tests/ScythemenTestGroundTests.cs) |
| Objective groups and local AI | [TacticalContextTests](../../godot/Simulation.Tests/TacticalContextTests.cs), [ArmyDirectorTests](../../godot/Simulation.Tests/ArmyDirectorTests.cs), [Godot AI checks](../../godot/tests/test_ai.gd) |
| Progression, variant missions, and saves | [CampaignTests](../../godot/Simulation.Tests/CampaignTests.cs), [Godot campaign checks](../../godot/tests/test_campaign.gd) |
| Camera, presentation, and replay | [Camera checks](../../godot/tests/test_camera_3d.gd), [3D viewer checks](../../godot/tests/test_viewer_3d.gd), [view-switch checks](../../godot/tests/test_view_switch.gd), [playback checks](../../godot/tests/test_playback.gd) |
| Infantry contact casualties, rear-rank replacements, regrouping and 3D interpolation | [Godot sandbox checks](../../godot/tests/test_sandbox.gd), [BattalionCompanyTests](../../godot/Simulation.Tests/BattalionCompanyTests.cs) |

Headless Godot verifies scene and input integration. Run a rendered Godot
session to inspect shaders, lighting, mesh seams, and readability. The campaign
and environment test scripts accept `-- --test-capture` in a rendered Linux
session and save previews under `/tmp`.

## Flexible infantry movement trial

```bash
bash tools/dotnet.sh test godot/Simulation.Tests --filter FullyQualifiedName~FlexibleMarchTests
bash tools/dotnet.sh build godot/Quiberon.csproj
bash tools/godot.sh --headless --script tests/test_flexible_march.gd
bash tools/godot.sh -- --combat-scenario=flexible-farm-march-240 --paused --live-speed=4 --focus-id=0
```

The [.NET tests](../../godot/Simulation.Tests/FlexibleMarchTests.cs) sample
the whole march and verify swept building clearance, soldier separation, and
determinism at 36 and 240 soldiers. They also cover a 120-soldier column,
a reversal during the detour, repeated near-180° orders a few metres off
centre, a turn beside the house, and in-place about-face for formed and
loose soldiers. They track individual straight approaches for open-ground
90° and 135° turns with 240 soldiers. The [Godot test](../../godot/tests/test_flexible_march.gd)
checks that the outline and slots update while paused, the shared live 2D
state, ordinary right-drag turns, a 240-soldier right-drag reversal, and the
about-turn command. It
also checks the world-space figure transform when run with a display
using the same test command without `--headless`.

Run `bash tools/dotnet.sh test godot/Simulation.Tests --filter FullyQualifiedName~SharedMarchTests`
for shared friendly passage. The tests exercise 480-soldier head-on,
angled and perpendicular passes, a halt during contact, a redirect and
a farm detour. They check bounded motion, building clearance, exact final
slots and deterministic poses with reversed participant order. A holding
line restores its slots after making room for the moving column. A four-way
crossing exercises all 960 supported participants. The mixed battle also
tests live combat and casualty handoff.

To inspect the pass in Godot, select **Movement lab — March through a holding
line** or **Head-on pass**. The [live guide](../../godot/LIVE_SIMULATION.md#shared-battlefield-trial)
includes a launch command that starts close to contact. The
[traffic measurements](../../PERFORMANCE.md#soft-friendly-passage) distinguish
dense soldiers who keep moving from soldiers who stop.

Use the [flexible infantry skirmish](../../godot/LIVE_SIMULATION.md#flexible-infantry-skirmish)
to exercise passage on both sides during combat. Its standard variant shares
the map, forces, seed and starting orders.

## Reproduce or compare a battle

```bash
bash tools/dotnet.sh build godot/Simulation.Runner -c Release
runner=godot/Simulation.Runner/bin/Release/net10.0/Simulation.Runner.dll

bash tools/dotnet.sh "$runner" --campaign-stage 2 --seed 17 --output /tmp/forest-road-17.json
bash tools/dotnet.sh "$runner" --campaign-stage 3 --seed 31 --output /tmp/vistula-31.json
bash tools/dotnet.sh "$runner" --combat-scenario environment-bridge --seed 17 \
  --output /tmp/bridge-17.json --report /tmp/bridge-report-17.json

bash tools/godot.sh -- --campaign-stage=2 --paused
```

Campaign stage runs use autonomous armies. The Godot campaign-stage laboratory
uses its own test roster and save handling. Use the same entry point for both
sides of a comparison. The `--campaign-fixture` mode is for progression and
save/load tests with controlled outcomes.

Stage 3 supports `--vistula-ai scripted|artillery|coordinated`,
`--vistula-defence open`, and `--vistula-deployment original|planned`. The JSON
report includes the Prussian battery start position and first salvo, first
crossing entries, and objective occupancy.
[Vistula trials](../COMMONWEALTH_CAMPAIGN.md#vistula-starting-post-comparison)

Use `--opponent-deployment posts|army` on any campaign stage to compare a
battle with and without army-wide placement. Both modes use the same
regimental AI during the battle. [Deployment trials](../COMMONWEALTH_CAMPAIGN.md#army-wide-deployment-trials)

1. Record the build or revision, scenario and branch, seed, roster, and time
   limit. Hold terrain and deployment constant when measuring an AI change.
2. For each matched seed, record the objective result and time, forces that
   participated, and casualties. Report unresolved runs separately from actual
   scenario results, including timed defences.
3. Use `report.regiments[].inflicted` for per-regiment credited casualties
   and `report.armies[].lost` for net strength lost. Friendly fire can contribute
   to credited damage, so the aggregates answer different questions.
4. For performance, use Release, the same workload and warm-up, and report tick
   time, allocation, and rendering separately. For a comparative AI suite,
   include mirrored deployments or swap controllers between sides.

See [campaign evaluation](../COMMONWEALTH_CAMPAIGN.md#authoring--headless-commands),
[AI evaluation](../AI_TACTICAL_EVALUATION.md), and the
[performance and profiling notes](../../PERFORMANCE.md). Keep generated
reports in `benchmark-results/` or a temporary directory. Record the
reproduction and conclusions in tracked documentation.

Use the headless runner’s `--army-trial MAP SEED SIDE MODE` to change one army’s
controller while holding its opponent fixed. Modes are `Previous`, `Roles` and
`Review`. The [army-role evaluation](../ARMY_ROLE_TRIALS.md) lists the maps,
seeds, metrics and a reproduction command.

See [custom battle infantry movement](../../godot/SANDBOX.md#flexible-regiment-movement)
for eligibility, the 3D figure count and the figure cap.

For custom battle slowdowns, add `--allocation-profile` to a headless
benchmark and compare the movement phase totals in `metrics`. Godot viewer
benchmarks report regiment rendering CPU time as `unit_presentation_cpu`.
See the [24-regiment profile](../../PERFORMANCE.md#custom-battle-movement-profile).

For matched live and standalone map profiling, use
`--benchmark-export-scenario=PATH` in the viewer and pass the exported file to
the runner's `--scenario`. The viewer accepts `--battle-config=PATH` for a
Custom Battle recipe and `--campaign-branch=intercept` for the other stage-four
mission. In the campaign laboratory, `--starting-roster` keeps the starting
army and the scenario's own allies. Use `--tick-profile PATH` on a separate
runner pass to record per-tick timings, plan counts and allocations.
[Map comparison, call stacks and reproduction commands](../../PERFORMANCE.md#campaign-and-newvist-map-profile)

For the shared crossing path change, compare `metrics.crossingTreeQueries`
with `metrics.crossingTreesBuilt` from the profiled runner. Both cover the
entire run. [newvist timings and crossing checks](../../PERFORMANCE.md#shared-crossing-paths-on-newvist)
