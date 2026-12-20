# Movement and combat audit · 19 December 2026

> Historical baseline. See [the implemented cleanup](movement-combat-cleanup.md) for current behaviour and measurements.

**Decision.** Fix the handoff between overlap recovery and marching first.
Make each battle's effective melee mode visible before comparing balance.
Keep both casualty resolvers during that comparison. The largest measured
allocation opportunity is water geometry. No gameplay or balance settings
changed during this inspection.

This is a snapshot of the working tree based on `05e35fd`, including local
changes. It covers native simulation, mode selection and focused headless
tests. See the [company guide](company-trial.md) and [melee roadmap](melee-roadmap.md)
for design intent. Paths below are relative to [godot/Simulation](../../godot/Simulation/).
The [standalone probes](simulation-audit/probes.md) reproduce the cases outside the usual runner.

## Which game are we measuring?

| Entry point | Movement | Effective sustained melee |
| --- | --- | --- |
| New custom battle, `Setup/BattleConfiguration.cs` | Live marches, battalions and independent companies enabled | Exchanges by default. Disabling either company flag forces Pulse |
| Testing ground, `Core/CombatScenarios.Get` | Generated line and scythemen tests | Non-artillery defaults to Exchanges. Optional pulse, grouped or exchanges suffix. Artillery bypasses this override |
| Six campaign stages, `Campaign/CampaignSession.PrepareBattle` | Live marches and independent subunits for eligible combatants | Pulse. The definition leaves `InfantryMelee` at enum value zero |
| Batch 1v1, `Analysis/MatchupTrial.cs` | Live marches and independent subunits | Pulse by the same default |
| 22 custom JSON presets, loaded through `BattleConfiguration.Load` | All flexible, 18 use battalion geometry | 18 Exchanges, 4 Pulse through compatibility fallback |
| 121 named `CombatScenarios.Available` entries | 112 ordinary regiment movers, 7 explicit shared march trials, 2 isolated one-unit march trials | All define Pulse, including movement-only cases where combat never runs |

The named catalogue count excludes dynamically generated tests. The four
exceptions are `commonwealth_lab_{border,coalition,forest_allies,russian}.json`.
Each omits `battalion_companies`. The loader retries old hand placements that
fail validation with battalions disabled. This preserves existing saves but
can leave a request for Exchanges in the configuration while the running
battle uses Pulse. Report the **resolved** rules alongside requested rules.
A campaign battle and a 1v1 test can agree with one another yet diverge
from what a player just saw in the testing ground.

## Who owns a tick?

The ordinary path in [BattleSimulation.Step](../../godot/Simulation/Core/BattleSimulation.cs)
uses 0.1 s steps. This diagram omits small bookkeeping and exceptional exits.

```text
Orders, mission directives, routing, AI and combat intent
  ↓
Refresh eligible marches → reconcile previous march state
  ↓
BeginSharedTick → PrepareAssault → congestion sample → settle overlaps
  ↓
Per unit
  ├─ existing march → rebuild nearby obstacles → step soldiers → refresh extent
  └─ no march → regiment movement, navigation and separation goals
  ↓
SharedMarchSpace.Resolve → timed congestion update
  ↓
Rebuild combat queries → melee / impact → pursuit → volleys → artillery
  ↓
Cleanup → morale / rally / rout → cavalry recovery → cleanup
  ↓
Reconcile strengths → separate remaining rigid enemies → terrain guard
  ↓
Advance tick → mission objectives or ordinary victory
```

| Part | Active responsibility and boundary |
| --- | --- |
| `Core/ScenarioDefinition.cs`, `Units/Regiment.cs` | Line infantry and tagged grenadiers supporting line and column, plus cavalry, qualify for subunits. Independent state requires both company flags. `CompanyFronts` is active in line or square. Column still uses regiment-level fire selection |
| `Movement/FlexibleMarch.cs` and partials | Soldier identities, slots and movement. Companies, Independent and Drill plan and reform groups. Battery moves gun sections. Flow, Crossing and CompanyCrossings handle different local and water routes. Assault, Defence, Melee, Impact and Exchanges own local contact work |
| `Movement/MovementSystem.cs`, `SeparationSystem.cs`, `RoutingSystem.cs` | Regiment fallback, order and turn helpers, escape intent and overlap resolution. Shared movement also calls movement helpers. Deleting the controller wholesale would break convoys and named fixtures |
| `Geometry/SpatialIndex.cs`, `Movement/SharedMarchSpace.cs`, `FlexibleMarch.Melee.cs` | Regiment queries, 2.4 m friendly push grid, and 3 m enemy model grid respectively. Different items and update times. Reusing an earlier snapshot after casualties could change who can fight |
| `Combat/CombatSystem.Companies.cs`, `CombatSystem.cs` | Independent sectors can fire while others are tied up. Ordinary firearms roll statistical hits using target exposure. Company losses can be allocated locally. Strength reconciliation also handles losses without individual victim IDs |
| `Combat/CombatSystem.CompanyMelee.cs`, `CombatSystem.ResolveMelee` | Company proximity and contact masks select participating fronts. Physical reach is 1.65 m foot against foot, 2.4 m mixed and 3 m mounted against mounted. The search for opponents can extend farther. Retaining an engagement alone does not grant another impact |
| `Combat/CavalrySystem.cs`, `InfantryChargeSystem.cs` | Charge approach, momentum, contact gate, impact, cooldown and pursuit. A mounted impact still depends on formation contact before local sustained fighting. Keep the one-impact guard when changing that boundary |
| `Artillery/ArtillerySystem.cs` | Swept trajectories, terrain, trees, structures, ordered hits, energy and ricochets. Per-model round shot requires the live movement flag and a supported target march. Other intersections can use the enclosing regiment rectangle |

### Where the rules diverge

- Pulse resolves aggregate strikes at the normal two-second interval. Live
  infantry can still close physically. Seeing soldiers approach does not
  identify the damage algorithm. Exchanges reserves opponents and schedules
  individual attacks. Grouped shares contact logic with batched timing.
  These choices also affect how a fight develops and consumes random draws.
- For infantry pairs with two marches the individual contact path is
  available. Mounted sustained exchanges also require local fronts and a
  non-Pulse mode. Batteries and missing marches can fall through to aggregate
  strikes. The Vistula exchange run recorded three pulses and zero individual
  melee strikes. The totals alone cannot identify the responsible pairs.
- Pursuit has its own gate. With both marches and a non-artillery victim it
  uses paired contacts even under Pulse, with grouped timing outside
  Exchanges. Other cases still have a weighted group damage calculation.
  A global search for `PursuitDamage` therefore gives only part of the story.
- The standalone dry-ground trial has its own early return. The shared dry
  trial limits participants and can hand off at enemy contact or an order
  change. Live marches stay through routing and combat while eligible.
  These are distinct from an active unit waiting for its **first** march.

## Confirmed edge cases

### A separation goal fails to reach a live march

Two friendly lines at (300,300) and (301,300) hold on an empty 900 × 600 map.
Seed 17, no combat, all three movement flags toggled together. This deliberately
forces extreme overlap outside normal deployment validation.

| Unit 1 | Tick 21 | Tick 120 | Tick 700 |
| --- | --- | --- | --- |
| Live march | Goal near (314.13,312.73), no march destination | x 301.41, congestion 0.53 | x 301.41, congestion 0.53, still separating |
| Regiment comparison | Goal (319,300) | x 317.20, congestion 0 | x 318.01, holding |

In `BattleSimulation.Step`, `BeginSharedTick` consumes the approach before
`SeparationSystem.Settle` writes its adjusted intent. The march branch
then calls `march.Step` and continues past the regiment destination handling.
The live goal is visible but never becomes a march destination in this test.
The two layouts have different footprints. This reproduces a handoff defect
and does not establish how often it happens in ordinary deployments.
Add a legal march-through-and-stop test alongside this stress case. Keep
explicit orders authoritative and ensure both physical separation and status
clear when the obstruction leaves.

### Live campaign units can start without a march

In the seed 1796 Vistula run, Prussian reinforcements 106 and 105 became
active at ticks 1501 and 1531. Both started a line-to-column transition on
passable ground. The first live marches appeared at ticks 1543 and 1573,
42 ticks each. This accounts for all 84 active combatant unit-ticks without
a march. The observed gate was `TransitionLeft`, despite the navigation
message about an obstacle. No permanent crossing failure was observed here.

`RefreshCustomMarches` also skips pending about-turns, invalid footprints,
inactive units, empty agent sets and noncombatants. In the intercept branch,
supply trains 900 and 901 deliberately use the regiment controller. In Two
Eagles, reinforcements 107 and 106 entered with marches. Preserve these
distinctions in tests and expose a reason for each fallback. Verify continuity
of formation, targetability and model identity across reinforcement activation.

### A gap in a line is solid to canister

In `line-test:infantry:180:100`, remove all models within 6 m of y 200 from
the target, reconcile strength and refresh its extent. Send one synthetic
projectile from (338,200), height 1.1 m and velocity (150,0), for one step.
The nearest occupied file was 6.56 m off the ray.

| Type | Hits | Casualties |
| --- | ---: | ---: |
| Round shot | 0 | 0 |
| Canister | 1 | 2 |

`ArtillerySystem` gathers soldier hits for round shot and skips those targets
in the rectangle scan. Canister uses the rectangle scan and a seeded damage
roll. Explosive ordnance has separate impact and blast logic. Decide whether
a canister projectile represents a pellet or a spread before changing this.
The probe isolates collision semantics. It cannot estimate a real battery's
hit rate or how many Vistula casualties would change.

### Two dynamics assertions have one shared prerequisite

`godot/tests/test_dynamics.gd` lines 85–86 expected the infantry-under-fire
fixture to finish by tick 6000 and the HUD to report completion. The native
runner at both 600 and 1200 s showed no result, two routs and two rallies,
strengths 125/132 versus 167/139, and steady units near x 364 versus x 570.
Doubling the duration produced no further combat. This does not isolate a HUD
defect. Split the test into a reliable victory fixture and a separate check
of post-rally orders and engagement range. Preserve genuine stalemates.

## Gameplay baselines

[Combat counters](simulation-audit/combat.csv) and [losses by weapon](simulation-audit/damage.csv)
cover three presets and three independently started campaign stages. Each
campaign pair uses seed 1796, rescue branch, default starter army without
earned rewards, current AI deployment and both armies autonomous.
The probe creates a fresh session per stage and changes only the melee rule
between the two runs. Stage-specific combat seeds are in the CSV. These
are single-seed comparisons, not six-battle playthroughs or win-rate estimates.
Different contact decisions and random consumption change the rest of a battle.

| Stage | Mode | Result and time | Blue / red losses | Direct melee | Round shot | Successful / impacts | Routs / rallies |
| --- | --- | --- | ---: | ---: | ---: | ---: | ---: |
| Frontier | Pulse | Blue 457.9 s | 136 / 287 | 3 | 48 | 1 / 1 | 3 / 1 |
| Frontier | Exchanges | Blue 498.2 s | 139 / 272 | 0 | 33 | 1 / 1 | 3 / 1 |
| Vistula | Pulse | Red 203 s | 41 / 248 | 3 | 41 | 0 / 0 | 2 / 0 |
| Vistula | Exchanges | Red 203 s | 41 / 248 | 3 | 41 | 0 / 0 | 2 / 0 |
| Warsaw | Pulse | Blue 600 s | 425 / 887 | 582 | 270 | 5 / 5 | 10 / 6 |
| Warsaw | Exchanges | Blue 600 s | 257 / 555 | 13 | 567 | 2 / 3 | 5 / 4 |

Blue is army 0. Direct melee counts only events labelled `melee`. The
`melee` column in combat.csv is broader, also including charge impacts,
pursuit and resistance. The eight loss reasons in damage.csv sum to both
armies’ losses in every row. Vistula recorded 212 canister losses out of
289 in both runs. Warsaw ended with the same winner but **1,312 versus
812 total losses**. The different mix of artillery fire, melee and routing
makes a silent mode change especially risky for persistent campaign rosters.

The counters cover complete runs including warmup. `settle_ticks` counts
active combatant unit-ticks with a march and settling goal. `marchless_ticks`
counts active combatant unit-ticks without a march. The overlap stress
case did not recur in these nine samples. `window` means a cutoff without
a result. `first_engagement` uses the engine's FirstEngagement metric, which can record a volley even when it misses.

### Controlled melee

[Infantry trials](simulation-audit/foot.csv) use five seeds 17–21, attacker ID
alternating by seed, a charge against a silent line 60 m away and a 90 s cap.
Angles rotate the defender around its centre, so a long line can make first
contact much sooner from the flank. Losses are arithmetic means at result
or cutoff. Fighter-seconds accumulate both sides' reserved fighter ticks,
including repeat participation. Pulse does not collect exchange counters.

| Angle | Mode | First contact | Attacker / defender lost | Fighter-seconds | Blue wins / timeouts |
| --- | --- | ---: | ---: | ---: | ---: |
| 0° | Pulse | 23.1 s | 54.6 / 72.4 | — | 0 / 5 |
| 0° | Exchanges | 23.1 s | 45.2 / 78.8 | 17,068 | 2 / 3 |
| 0° | Grouped | 23.1 s | 61.0 / 75.0 | 19,323 | 0 / 5 |
| 90° | Pulse | 5.4 s | 12.8 / 105.2 | — | 5 / 0 |
| 90° | Exchanges | 5.3 s | 31.8 / 63.6 | 10,795 | 0 / 5 |
| 90° | Grouped | 5.3 s | 30.6 / 74.6 | 10,105 | 0 / 5 |

The 90° runs are a useful regression case. First contact was within one
tick across modes, while subsequent damage and rout timing diverged.
A timeout indicates an unresolved fight. Compare fixed post-contact windows
and mirrored IDs before deciding which behaviour to adopt.

[Mounted trials](simulation-audit/rear.csv) use the same five seeds over ten
angles. Cavalry attacks silent infantry from 100 m. Observe at most 50 s
and stop at 15 s after first impact or battle end. Every run had one impact.
A–D count distinct riders seen with attack reservations during this period,
including pursuit. A missing first reservation appears as −0.1 s.

| Angle | Impact losses | Riders A / B / C / D | Rider / infantry losses |
| --- | ---: | ---: | ---: |
| 180° | 36.2 | 19.0 / 14.8 / 15.2 / 20.0 | 2.2 / 48.4 |
| 165° | 37.2 | 17.4 / 15.6 / 16.8 / 22.2 | 2.6 / 47.4 |
| 90° | 0.8 | 5.2 / 6.4 / 4.8 / 5.8 | 1.2 / 2.4 |
| 0° | 3.8 | 0 / 0 / 0 / 0 | 0 / 3.8 |

A registered impact is not a successful breakthrough. Review 90° contact
geometry separately from frontal recoil before changing charge damage.
The larger squadron preset produced 4 successful impacts, 70 impact losses,
71 direct melee losses, 116 pursuit losses, 3 resistance losses and 3 routs.

## Performance and repeatability

Linux, Ryzen 5 7600X3D, .NET SDK 10.0.403 Release, headless. These are
simulation timings. They exclude 3D rendering and input. Compare identical
harnesses on the same machine. The short trials include runtime compilation
noise, especially the first attacking Pulse case. No pre-change build was
compared and these measurements do not establish a regression.

| [Preset](simulation-audit/presets.csv) · seed 17 | Units | Mean / p95 ms | Ticks/s | B/tick | Outcome |
| --- | ---: | ---: | ---: | ---: | --- |
| Balanced engagement | 12 | 1.081 / 3.438 | 925 | 82,666 | 180 s window, 255 losses |
| Company river crossing | 2 | 0.575 / 2.135 | 1,739 | 494,174 | 180 s window, 70 losses |
| Squadron rear charges | 6 | 1.404 / 3.466 | 712 | 13,134 | Blue at 80.9 s, 260 losses |

First run shown. Timing excludes the first 100 ticks. Two runs of each
matched on final snapshot checksum, RNG draw count, result and final tick.
A snapshot hash does not cover every internal state. In the river run the
moving unit reached x 449.2 by 160 s and held x 450 by 170 s. Zero reported
route plans and empty crossing occupancy describe the regiment navigator.
They miss the company crossing activity. Instrument both paths independently.

| [Campaign runner](simulation-audit/campaign.csv) · 360 s cap | Mean / p95 ms | Ticks/s | B/tick | Result |
| --- | ---: | ---: | ---: | --- |
| Frontier | 1.314 / 3.518 | 761 | 137,346 | Inconclusive |
| Vistula | 2.386 / 5.878 | 419 | 1,821,877 | Red at 203 s |
| Warsaw | 1.456 / 2.769 | 686 | 195,907 | Inconclusive |

This separate stock runner includes startup ticks. Vistula comparison
sampling is outside timed Step calls but inside allocation and throughput
measurement. The CSV's `deployed` counts opposing positions changed by AI.
The complete campaign-stage results above use longer runs.

| [Paired infantry load](simulation-audit/load.csv) · Exchanges | Idle mean ms | Attack mean / p95 ms | Attack B/tick |
| --- | ---: | ---: | ---: |
| 12 | 0.543 | 2.397 / 3.268 | 64,670 |
| 24 | 1.089 | 4.483 / 5.185 | 129,154 |
| 36 | 1.726 | 6.871 / 7.749 | 225,336 |
| 60 | 2.948 | 11.649 / 13.287 | 349,236 |

One sweep, pairs spaced 200 m apart, seed 17, 200 warmup steps and 120
measured. At 60 attacking units Pulse averaged 9.125 ms and Grouped 11.395
ms. Grouped saved little here. This independent-pair workload does not
simulate a dense many-regiment scrum.

### Where to profile first

1. **Water geometry and allocation.** In the river preset, a 0.2 m
   infantry `FootpathWaterClear` query with 0.3 m clearance allocated 0 B
   at (120,250), 3,888 B on the bridge at (360,210) and about 4,099 B for a
   rejection at (360,250). Each measurement used 1,000 warmups and 19,000
   calls. Vistula's first 1,800 ticks sampled 34,554 runtime allocation
   events, including 10,925 Vec2 arrays, 10,240 water query iterators and
   2,784 Vec2 lists. These are sampled types, not byte shares or attributed
   stacks. Trace `Environment/BattleEnvironment.FootpathWaterClear`,
   grid enumeration and `EnvironmentGeometry.Clip`. Try reusable clipping
   buffers and allocation-free enumeration. Require identical outcomes
   on bank tangencies, pond edges, permitted crossings and swept steps.
2. **Friendly contact work.** In the fully instrumented combat probe,
   `SharedMarchSpace.Resolve` took 717 of 1,355 ms on Balanced and 696
   of 1,444 ms on River. These are about 53% and 48% of measured step time
   within that probe. This timer includes grid building, friendly pair
   checks, obstacle refresh and push application, separate from enemy melee.
   Split these costs before trying to skip stationary groups. A moving
   neighbour still needs a stationary line to yield.
3. **Repeated work.** Inspect `EndSharedMarches` copying keys twice per
   tick, repeated extent and company refreshes, obstacle rebuilds before
   stepping and applying pushes, and per-segment model scans for round
   shot. Count unchanged inputs before caching. The planning, steering
   and contact counters cover multiple operations. Allocation buckets
   omit some work outside their boundaries.
4. **Preserve temporal boundaries.** The first congestion pass samples
   current overlap, the second charges elapsed time. Combat cleanup
   surrounds morale changes. Removing units can invalidate spatial
   ordinals before morale and mission queries. Similar calls here protect
   different states of the same tick.

## Proposed cleanup sequence

| Priority | Work | Evidence required before merging |
| --- | --- | --- |
| 1 · correctness | Add overlap, post-rally, reinforcement and canister-gap fixtures. Fix the missed settling intent separately from tuning | Legal march-through and forced overlap both recover, explicit Hold/Move respected, defenders can still yield and reform, HUD tested with a real result |
| 2 · comparison | Emit resolved controller, melee mode and fallback reason in test reports. Make the 1v1 mode selectable. Keep current defaults during evaluation | Same authored encounter and seed across UI and runner, 0°/90° plus ID swaps, both campaign branches, per-weapon and persistent losses |
| 3 · cost | Remove water-query allocations, then profile friendly contact and refreshes independently | Repeat tables above with matched inputs. Behaviour-preserving changes retain checksums, RNG draws, model identities and route legality |
| 4 · retirement | Isolate dormant reference switches, then review trials and the aggregate fallback separately | Repository and external caller checks, preset and replay loading, replacement coverage for convoy, missing marches, batteries and named fixtures |
| 5 · balance | Decide canister semantics and campaign melee adoption as explicit gameplay changes | Multi-seed campaign runs with depletion, mirrored trials and manual inspection of impacts, wraps, routs and pursuit |

### Code with little or no visible use

- No in-tree callers were found for the internal `ScenarioDefinition.CreatePythonReference`
  or `CreatePythonArtilleryReference` factories. They feed old roster,
  volley, automatic turn, gait and artillery branches. The artillery
  reference permits five bounces versus two and changes woodland handling.
  Good isolation candidates after confirming external fixture needs.
  `PreviousRosterStrength` still supports saved content. The
  [Python recording reader](../../godot/scripts/recording_source.gd) is separate.
- `Rules.AiDebug`, `Visibility.CachedCount` and
  `TacticalContext.RemoveAssignment` have no clear native consumers in this
  search. Public diagnostics, documented extension points and reflection
  need separate checks. Text searches alone do not prove dead code.
- Pulse, Grouped, regiment navigation, formation geometry, non-model pursuit
  and dry-ground trials all have identifiable consumers or supported cases.
  Keep them until those cases are explicitly migrated or retired.

## Verification and reproduction

Release xUnit passed 780/780. Godot 4.7.2 Mono headless combat (65), sandbox
(113), campaign (124) and view switch (22) checks passed. Dynamics ran 41
checks with the two failures described above. No interactive 3D profiling,
exhaustive replay survey or full campaign balance sweep was performed.

Run from repository root with restored dependencies. See
[validation](validation.md) for the environment and
[diagnostic listings](simulation-audit/probes.md) for the extra probes.

```bash
bash tools/dotnet.sh test godot/Simulation.Tests -c Release --no-restore
bash tools/dotnet.sh build godot/Simulation.Runner -c Release
runner=godot/Simulation.Runner/bin/Release/net10.0/Simulation.Runner.dll
out=$(mktemp -d)
bash tools/dotnet.sh "$runner" --melee-trial 5 90 0 90 > "$out/foot.csv"
bash tools/dotnet.sh "$runner" --melee-trial rear 5 > "$out/rear.csv"
bash tools/dotnet.sh "$runner" --melee-trial benchmark > "$out/load.csv"
for name in balanced_engagement company_river_crossing squadron_rear_charges; do
  for repeat in 1 2; do
    bash tools/dotnet.sh "$runner" --battle-config "scenarios/presets/$name.json" \
      --duration 180 --seed 17 --warmup 100 --benchmark --allocation-profile \
      --report "$out/$name-$repeat-report.json" --output "$out/$name-$repeat.json"
  done
done
for stage in 1 3 6; do
  bash tools/dotnet.sh "$runner" --campaign-stage "$stage" --seed 1796 \
    --duration 360 --output "$out/stage-$stage.json"
done
for seconds in 600 1200; do
  bash tools/dotnet.sh "$runner" --combat-scenario infantry-under-fire \
    --duration "$seconds" --benchmark --output "$out/under-$seconds.json"
done
bash tools/dotnet.sh build godot/Quiberon.csproj --no-restore -m:1
for t in combat dynamics sandbox campaign view_switch; do
  XDG_DATA_HOME="$out/user-$t" XDG_CONFIG_HOME="$out/config-$t" \
    bash tools/godot.sh --headless --script "tests/test_$t.gd"
done
```

Source fingerprint for the selected simulation, runner and content inputs
was `cca2b66ebf8ae0e1939db7a29883aa11d11581e6d7101c9753edc4c544fb51f5`.
It excludes UI code, build products and external dependencies.

```bash
find godot/Simulation godot/Simulation.Runner simulation_data scenarios/presets \
  -type f \( -name '*.cs' -o -name '*.json' \) ! -path '*/bin/*' ! -path '*/obj/*' |
  LC_ALL=C sort | xargs sha256sum | sha256sum
```
