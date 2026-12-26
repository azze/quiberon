# Build, test, and reproduce

[Wiki home](README.md)

Run these examples from the repository root. See the
[Godot setup guide](../../godot/README.md) for the supported .NET 10 SDK and
Godot 4.7.2 .NET release. The wrappers pick up the project-local tools under
`.tools/`. Python setup is in the [root README](../../README.md#install-and-launch).

## Common commands

Use xUnit for gameplay regressions and the Godot scripts for live integration.
Pytest covers recording export, viewer integration and the campaign comparison
tools. The original Pygame gameplay tests and cross-language assertions have
been retired. The eleven movement inputs still run twice in C# to check
determinism. Fixed landmark tests use the bundled original terrain, while
campaign launch checks exercise the current map overrides.

```bash
bash tools/dotnet.sh build godot/Quiberon.csproj
bash tools/godot.sh

bash tools/dotnet.sh test godot/Simulation.Tests
bash tools/dotnet.sh test godot/Simulation.Tests --filter FullyQualifiedName~EnvironmentTests
.venv/bin/python -m pytest -q
```

For [native headless replays](../../godot/NATIVE_REPLAYS.md#try-it-headlessly),
use the crossing riders fixture to record and verify a battle across processes.
Run `bash tools/dotnet.sh test godot/Simulation.Tests -c Release --filter FullyQualifiedName~ReplayTests`
for per-tick comparison, file validation, repeated seeks and exact bookmark stops.
The [Godot replay test](../../godot/tests/test_native_replay.gd) exports and
reopens partial and finished custom battles. It checks the rolling last battle,
timeline cancellation, 10× bookmark playback, unit focus and reconstructed frames.
Run it with isolated user data so your own last battle stays intact.

```bash
XDG_DATA_HOME="$(mktemp -d)" bash tools/godot.sh --headless --script res://tests/test_native_replay.gd
```

For matched standard infantry runs, see the [company trial comparison](company-trial.md#paired-benchmark).
The [runner](../../godot/Simulation.Runner/CompanyTrial.cs) accepts open ground
or a campaign map, alternates the order of the two modes and can export
matching open-ground recipes for the 3D viewer.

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
| [Unit Designer](../../godot/SANDBOX.md#unit-designer) | Run `bash tools/dotnet.sh test godot/Simulation.Tests -c Release --filter FullyQualifiedName~UnitTemplateTests` for library, deployment, duel and replay tests. After building Godot, run `XDG_DATA_HOME="$(mktemp -d)" bash tools/godot.sh --headless --script res://tests/test_unit_designer.gd` on Linux. It writes templates and an export in the isolated user directory. |
| Batch 1v1 matchups | **1v1 Matchup Lab** on the main menu or `bash tools/godot.sh --headless --script tests/test_matchup.gd`. [Matchup setup and report](../../godot/SANDBOX.md#1v1-matchup-lab) |
| Testing ground vs Scythemen | **Unit Testing Ground** on the main menu or `--combat-scenario scythemen-test:<archetype-id>` in the headless runner. [Live controls](../../godot/README.md), [Test ground regressions](../../godot/Simulation.Tests/ScythemenTestGroundTests.cs) |
| Practise a charge against a silent line | **Unit Testing Ground → Infantry line · Hold fire** or `bash tools/godot.sh -- --live --combat-scenario=line-test:infantry:90:60`. The last two values rotate Red in degrees and set centre distance in metres. Press **B**, then **Space**. **R** resets. [Simulation checks](../../godot/Simulation.Tests/LineTestGroundTests.cs) and [viewer checks](../../godot/tests/test_combat.gd) |
| Check tired cavalry on open ground | Run `bash tools/dotnet.sh test godot/Simulation.Tests -c Release --filter FullyQualifiedName~SharedMarchTests`. With Keep Ranks on and off at 36 starting fatigue check both flanks and an oblique rear attack after a long approach. [Movement rules](../../godot/MORALE_CAVALRY.md) |
| Individual fighters | [F4 inspector](../../godot/README.md#inspecting-individual-fighters) in live 3D or a native replay. Pin a dot, step with **.**, compare the current opponent with the last attack, then rewind. Run `bash tools/dotnet.sh test godot/Simulation.Tests -c Release --filter FullyQualifiedName~FighterInspectionTests` for identity, speed, attack rolls and replay reconstruction. |
| Cavalry closing | Run `bash tools/dotnet.sh test godot/Simulation.Tests -c Release --filter FullyQualifiedName~MountedClosingTests` for model contact, following files and withdrawing Jägers. See the [replay comparison](melee-roadmap.md#phase-2-results). |
| Cavalry wings | Run `bash tools/dotnet.sh test godot/Simulation.Tests -c Release --filter FullyQualifiedName~MountedWingTests` for both flanks, a moving battery, a barn, a reserve, pursuit and disengagement. Compare [rider paths](melee-roadmap.md#phase-3-results) and inspect **Rounding flank** in F4. |
| Opposed duels | Run `bash tools/dotnet.sh test godot/Simulation.Tests -c Release --filter FullyQualifiedName~DuelTests` and the [seeded duels and remnant trials](duels.md#reproduce). |
| Mixed mounted melee | Select a regiment in a live 3D battle and press **F4**. Pause and press **.** to inspect exchanges tick by tick. Run `bash tools/dotnet.sh test godot/Simulation.Tests -c Release --filter FullyQualifiedName~MountedCrowdTests` for [crossing charges, simultaneous routs and reform](../../godot/Simulation.Tests/MountedCrowdTests.cs). [Measurements](melee-roadmap.md#mixed-mounted-melee) |
| Compare rear charges | **Custom Battle → Squadron Rear Charges** → load, deploy, start. Compare the three **Melee** modes. Run `bash tools/dotnet.sh test godot/Simulation.Tests -c Release --filter FullyQualifiedName~CustomMelee` or the Godot sandbox checks. |
| Check defensive wings and pursuit | **Unit Testing Ground → Standard Cavalry → Infantry line · Hold fire**, 180°, 100 m, individual exchanges. Attack Red, watch the ends close and all four squadrons follow the rout. [MountedExchangeTests](../../godot/Simulation.Tests/MountedExchangeTests.cs) also isolate two fixed lines at 4 m and 10 m centre spacing. Only the closer ranks should suffer pursuit or resistance losses. |
| Check wider melee searches | In the same setup, use 90° and 100 m with either attacking infantry or cavalry. Watch files outside the first 6 m find openings. Run `bash tools/dotnet.sh test godot/Simulation.Tests -c Release --filter FullyQualifiedName~DistantAttackers` to check that they close to strike. |
| Compare infantry casualties | Select **Melee** in either infantry practice setup. Run `bash tools/dotnet.sh test godot/Simulation.Tests -c Release --filter FullyQualifiedName~InfantryExchangeTests`. The [melee runner and results](melee-roadmap.md#phase-3-measurements) cover individual and grouped timing. Pulse data is archival. |
| Check cavalry, squares and columns | Run `bash tools/dotnet.sh test godot/Simulation.Tests -c Release --filter FullyQualifiedName~MountedExchangeTests` and `bash tools/dotnet.sh run --project godot/Simulation.Runner -c Release -- --melee-trial formations 10`. Compare [matched headless samples](melee-roadmap.md#phase-4-measurements). |
| Reproduce an oblique cavalry attack | **Standard Cavalry → Infantry line · Hold fire**, 165°, 100 m. Right-click Red. Run `bash tools/dotnet.sh run --project godot/Simulation.Runner -c Release -- --melee-trial rear 10` for [squadron participation and losses](melee-roadmap.md#oblique-cavalry-impact). |
| Inspect local defensive movement | Run `bash tools/dotnet.sh run --project godot/Simulation.Runner -c Release -- --melee-trial defence` to sample [participation and waiting](melee-roadmap.md#local-defence) at six approach angles. |
| Check [infantry pursuit](melee-roadmap.md#infantry-pursuit) | Run `bash tools/dotnet.sh run --project godot/Simulation.Runner -c Release -- --melee-trial foot-pursuit`. For a natural rout in Unit Testing Ground, use Standard Line Infantry vs Depleted infantry · Hold fire, 0° or 180°, 100 m. Charge with **B**, start with **Space** and recall with **H**. |
| Check [physical breakthroughs](melee-roadmap.md#physical-breakthroughs) | **Unit Testing Ground → Standard Cavalry → Depleted infantry · Hold fire**, 180°, 100 m. Attack Red. Compare 0° and a full line. Run `bash tools/dotnet.sh run --project godot/Simulation.Runner -c Release -- --melee-trial breaches 5` for the CSV. Append `45` for a 45 s [far-side follow-up](melee-roadmap.md#fighting-after-a-breakthrough). Replace `breaches 5` with `breach-load` for simultaneous rear charges. |
| Objective groups and local AI | [TacticalContextTests](../../godot/Simulation.Tests/TacticalContextTests.cs), [ArmyDirectorTests](../../godot/Simulation.Tests/ArmyDirectorTests.cs), [Godot AI checks](../../godot/tests/test_ai.gd) |
| Progression, variant missions, and saves | [CampaignTests](../../godot/Simulation.Tests/CampaignTests.cs), [Godot campaign checks](../../godot/tests/test_campaign.gd) |
| Camera, presentation, and replay | [Camera checks](../../godot/tests/test_camera_3d.gd), [3D viewer checks](../../godot/tests/test_viewer_3d.gd), [view-switch checks](../../godot/tests/test_view_switch.gd), [playback checks](../../godot/tests/test_playback.gd) |
| [Grenadiers and cavalry squadrons](company-trial.md) | [IndependentSquadronTests](../../godot/Simulation.Tests/IndependentSquadronTests.cs) and the mixed-roster inspector checks in [test_sandbox.gd](../../godot/tests/test_sandbox.gd) |
| [Independent company placement, fire, melee and crossings](company-trial.md) | [IndependentCompanyTests](../../godot/Simulation.Tests/IndependentCompanyTests.cs), [CompanyMeleeTests](../../godot/Simulation.Tests/CompanyMeleeTests.cs), [CompanyGeometryTests](../../godot/Simulation.Tests/CompanyGeometryTests.cs), [CompanyCrossingTests](../../godot/Simulation.Tests/CompanyCrossingTests.cs) and the [Godot sandbox checks](../../godot/tests/test_sandbox.gd) |
| [Independent Square and compact Column](company-trial.md) | [CompanySquareTests](../../godot/Simulation.Tests/CompanySquareTests.cs) and the **Company Square** preset in the Godot sandbox checks |
| [Local company cohesion and shared morale](company-trial.md) | [CompanyCohesionTests](../../godot/Simulation.Tests/CompanyCohesionTests.cs) and the **Company River Crossing** inspector check in the Godot sandbox |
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
tests continuity through combat and casualties. See [cleanup validation](movement-combat-cleanup.md) for mode migration, crew hits, gap and separation tests.

The same suite checks infantry charge acceleration in open terrain, woodland,
rain and with fatigue. For the [movement inspector](../../godot/LIVE_SIMULATION.md#movement-inspector)
use **Unit Testing Ground** with standard infantry against a holding line
at 0° and 90 m. Order a charge and watch **Marching** change to **Charging**
inside 55 m. The headless Godot checks in `tests/test_combat.gd` cover that
transition and `tests/test_flexible_march.gd` checks both sides of a friendly pass.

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
