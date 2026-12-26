# Melee overhaul roadmap

[Wiki home](README.md) · [Current company rules](company-trial.md#3-local-melee--trial-playable) · [Baseline runs](melee-baseline.csv)

**Phases 1–4 have reached all native battle modes.** See the
[rollout and test results](movement-combat-cleanup.md). Historical tables
below preserve the retired comparison runs. See [physical breakthroughs](#physical-breakthroughs) for the latest comparison.

## Replay investigations · December 2026

The fighter inspector, mounted closing, flank manoeuvre and
[opposed duel changes](duels.md) are implemented. The following replay
measurements describe the earlier rules. The source is a local custom battle
ending at tick 4666, simulation build `f8e02476-a535-471e-823f-7bc8c4219787`,
replay SHA-256 `3b4a90b88f11b0102dabed7b8a2ec793735df4a6fb3f5c5151f04e9944834048`.
The rolling Last battle slot can be overwritten. Use a matching named copy
with the [replay tools](../../godot/NATIVE_REPLAYS.md) for reproduction.

### Replay investigation phase 1 · fighter inspector implemented

- [x] [F4 in live 3D and native replays](../../godot/README.md#inspecting-individual-fighters)
  identifies survivors by regiment and stable model ID. Hover or pin a dot.
  F2 toggles numbers and F3 toggles all links. Check model speed, turning,
  local obstruction, steering target and actual exchange partner separately.
- [x] [Simulation inspection](../../godot/Simulation/Movement/FlexibleMarch.Inspection.cs)
  retains the last resolved strike on each surviving fighter. Read its type,
  opponent, rank, tick, modified probability, roll and outcome. The overlay
  distinguishes pending exchanges from past attacks. Turning refines the
  display only. The original replay activity codes remain unchanged.

The original inputs reproduced all 99 state and random draw checks through
frame 4666 with inspection active. For example, in frame 4006 Blue #9 rider
57 attacked Red #23 crew member 1 as the second attacker. At step 4005
the rider rolled 3.66% against a 1.40% chance and missed. The steering and
combat proposals below remain separate from this diagnostic change.

### 0:53 · Advance Guard Lancers closing on loose Jägers

Select Blue #8 against Red #18. The first bookmark is at tick 573. An
isolated instrumented simulation reproduced the recorded checks through
tick 1200. Event ticks label the step being processed. Frame ticks count
completed steps. Speeds below use individual model displacement over 0.1 s.

- At event tick 565 the formation contact test triggered impact. The nearest
  pair after the step was 5.19 m apart, beyond 2.4 m strike reach. The first
  ordinary fighter appeared in frame 575. Terrain speed was 1 and fatigue 16.
- [Charge contact](../../godot/Simulation/Movement/FlexibleMarch.Impact.cs)
  assigned 55 of 73 riders straight runs. On the first attempt 33 lost their
  run when all three stride lengths failed the 2.1 m same-unit clearance
  check against start positions. Their mean speed fell from 11.69 to 3.53 m/s
  in one tick. In total 41 runs ended on obstruction, 12 reached the end
  without a victim and two rolled for impact. Neither roll killed.
- [Assault steering](../../godot/Simulation/Movement/FlexibleMarch.Assault.cs)
  caps ordinary closing at 5.5 m/s, or 2.8 m/s within 6 m of any enemy on
  that front or the approach goal. Riders turn in place above about 46°.
  Rider 2 spent frames 567–574 turning with a target about 20 m away.
- Rider 73 stayed blocked for 58 consecutive steps (frames 623–680).
  At 1:04 the nearest Jäger was 2.476 m away with all three attack slots
  occupied. The assigned enemy was 21.45 m away. Friendly horses blocked
  the forward, diagonal and lateral attempts. At 1:07.7 the Jägers were
  moving again, faster than the close steering cap. Separate this episode
  from the Cuirassiers joining at event tick 704.

### Phase 2 results

Implemented in the shared native simulation. [Mounted closing tests](../../godot/Simulation.Tests/MountedClosingTests.cs)
cover first contact against six targets, rear files following leaders and
a loose screen ordered to withdraw. See [the combat guide](../../godot/COMBAT.md)
for distances, speeds and limits.

- [x] Require actual strike reach for charge impact against every formation.
- [x] Resolve leading files first and check relative movement for trailing riders.
- [x] Carry forward individual momentum and shorten the arc as the turn tightens.
- [x] Accelerate towards a moving opponent that opens a gap during melee.
- [x] Penalize blocked approaches and try short detours around other horses.
  The three-attacker limit and one initial impact opportunity per rider remain.

The same initial state and inputs were run under both versions through
frame 704, before the Cuirassiers joined. This is a new simulation of the
encounter. Changes to movement and the order of rolls affect later outcomes.

| Blue #8 vs Red #18, frames 560–704 | Phase 1 | Phase 2 |
| --- | ---: | ---: |
| Impact step / first completed frame within reach | 565 / 575 | 570 / 571 |
| Closest pair after the impact step | 5.19 m | 1.92 m |
| Mean rider speed one step after impact | 5.07 m/s | 9.99 m/s |
| Blocked rider-steps | 877 | 265 |
| Turning in place, rider-steps | 604 | 645 |
| Longest uninterrupted block, any rider | 5.8 s | 1.7 s |
| Longest block, rider 73 | 5.8 s | 0.5 s |
| Distinct riders in exchanges | 53 | 63 |
| Impact rolls / kills | 2 / 0 | 9 / 3 |

At frame 640 rider 73 was closing at 2.8 m/s on Jäger 37 and by frame
660 he was fighting. The local Phase 2 replay ends at frame 704 and
has three bookmarks on #8. Earlier recordings still require their own builds.

**Controlled comparisons.** Each row averages seeds 17, 23, 37, 42, 51
and 62, from the first impact frame through 120 further steps. Start
100 m apart on flat ground with fire held. A blocked rider-step counts
one surviving rider marked Blocked on one completed step. Attackers count
distinct riders in active exchanges. The last column counts all Red losses.

| Attacker → defender | Blocked before → after | Attackers before → after | Red losses before → after |
| --- | ---: | ---: | ---: |
| Lancers → withdrawing Jägers | 290 → 116 | 55.3 → 66.3 | 22.0 → 24.8 |
| Lancers → Jägers on Hold | 595 → 590 | 79.3 → 79.5 | 21.7 → 23.3 |
| Standard cavalry → infantry flank | 1,973 → 973 | 53.0 → 55.3 | 5.8 → 6.8 |
| National Cavalry → rocket battery flank | 1,505 → 1,028 | 44.3 → 45.3 | 5.3 → 4.8 |
| Standard cavalry → infantry rear | 1,473 → 864 | 84.3 → 85.3 | 46.8 → 47.5 |
| Standard cavalry → infantry square | 0 → 0 | 0 → 0 | 1.3 → 1.3 |
| Standard cavalry → cavalry front | 2,275 → 975 | 52.8 → 54.3 | 28.5 → 27.8 |

For both Jäger trials the lancers approached from behind. Only the moving
test disabled morale to isolate closing from pursuit. Red received a Move
order to (545, 200) five seconds after impact. The square repelled the
attack before sustained exchanges. Riders still have to wait in dense
fights, and some spend longer turning. In the infantry flank test the
mean longest block fell from 10.1 to 6.0 seconds.

### 2:23 · National Cavalry converging on the front of a rocket battery

Blue #9 attacked Red #23. The 2:24.6 bookmark has Blue #5 selected, so
select #9 after jumping. An isolated diagnostic run matched the recording's
checks through tick 2000. Stop at frame 1648, just before Red Cuirassiers
enter the same melee.

![Recorded positions of the four squadrons and rocket crew before and after the wings turn inward](melee-rocket-wings.png)

- At impact (event 1471), 100 riders spanned about 72 m across the charge
  direction and 19 crew spanned 20 m. All 18 straight run opportunities
  belonged to squadrons 2 and 3. In frame 1473 all 50 outer riders stopped
  to turn, before friendly blocking became the dominant problem.
- [Mounted targeting](../../godot/Simulation/Movement/FlexibleMarch.Mounted.cs)
  sampled 67 approach points. Squadron 1 chose first. All 25 took openings,
  but the extra approach offset placed their initial goals on the near side
  of the battery. On this frontal approach the offset runs along the
  battery's facing, back towards the attackers.
- By squadron 4's turn, the nine remaining points all led to crew with
  three claims. All 25 riders fell back to their squadron's assigned
  frontage. Neither wing had a persistent route around its own flank.
- At 2:36, six outer riders were attacking, two closing and 42 blocked.
  All five movement attempts for each blocked rider failed against friendly
  horses. Only six distinct wing riders attacked before the Cuirassiers arrived.

### Phase 3 results

[Wing steering](../../godot/Simulation/Movement/FlexibleMarch.Wings.cs)
uses live model positions to find the edges of a charged formation. Clear
outer files take staggered paths past their own flank. Both sides get first
choice of reachable side and rear openings after local contacts. See the
[combat rules](../../godot/COMBAT.md) for limits and cancellation conditions.

![Positions and trails from the same charge before and after the change](melee-wing-comparison.png)

Fresh simulations with the original deployment and input log agreed on
the impact positions of all 100 riders and 24 crew at frame 1472. Earlier
combat changes account for the difference from the original recording's 19
survivors. The table covers squadrons 1 and 4 through frame 1648, counting
only exchanges with Red #23 as attacks. Rear means beyond the last living
crew member along the charge axis. A rider-tick is one rider for 0.1 s.

| Blue #9 vs Red #23 | Phase 2 | Phase 3 |
|---|---:|---:|
| First exchange after impact, squadron 1 / 4 | 5.7 / 2.5 s | 4.9 / 3.3 s |
| Distinct attackers, squadron 1 / 4 | 4 / 2 | 9 / 8 |
| Riders reaching the rear | 0 | 50 |
| Fighting rider-ticks, all / at rear | 499 / 0 | 1,126 / 420 |
| Blocked rider-ticks | 2,256 | 1,001 |
| Active outer riders / blocked at 2:36 | 3 / 17 | 8 / 10 |
| Crew remaining at 2:44.8 | 14 | 17 |

The longer approach delayed first contact on one side. More riders got
involved, but the battery lost fewer men in this sample. Both runs had
one charge. A fresh local Debug replay, `recordings/phase3-wings.qbr`,
has four bookmarks on #9 and requires the matching simulation build.

**Controlled trials.** National Cavalry charged a holding Hanover rocket
battery from 100 m at 0°, with fire and morale disabled. The moving variant
ordered the battery east to (548, 200) at tick 85. Means cover impact
through 17.6 s later for seeds 17, 23, 37, 42, 51 and 62.

| Battery | Both wings fought, runs | Distinct outer attackers | Blocked rider-ticks | Rear fighting rider-ticks |
|---|---:|---:|---:|---:|
| Holding | 6 → 6 | 20.3 → 19.7 | 1,672 → 1,245 | 451 → 584 |
| Moving | 0 → 6 | 8.8 → 17.5 | 229 → 276 | 0 → 0 |

The moving battery still draws the riders into side contacts. An experimental
longer lead nearly doubled time to first contact without gaining rear
exchanges, so the approach follows the battery's current position.
[Regression tests](../../godot/Simulation.Tests/MountedWingTests.cs) also
cover a blocked flank, a reserve intercepting one side, a late rout and a
direct disengagement. The separate split-pursuit test breaks the battery
early with a fixed eastward retreat so its two spatial bands remain meaningful.

### 6:30 · National Cavalry against the last rocket crewman

Blue #9 entered melee with Red #23 at tick 3915. Red #21's round shot 394
killed two of its own side's three remaining crewmen and a Blue rider at
tick 3994. Three riders then resolved 95 attacks against the survivor over
67 seconds. Their individual kill chances ranged from 0.48% to 1.40%.
With those chances, survival was about 37%. The shaken riders had low
cohesion and 58 fatigue. Red's morale rose from 65.5 to 73.1 despite contact.
Nearby support counted distant allies and #21's Inspirer aura outweighed
melee pressure. Stationary crew cohesion recovered from 88.8 to 100.

### Opposed duel roadmap · implemented

1. Replace category and damage multipliers with one sustained melee skill per archetype. Keep impact and morale shock separate.
2. Resolve mutual pairs on one clock and one roll. Keep independent extra attackers, up to three real threats per fighter.
3. Include readiness, fatigue, fading surprise, position, commander traits and pursuit in the skill comparison. Show the same calculation in F4.
4. Address stationary recovery and isolation in direct contact. Use local fighter counts for depleted troops across all categories.
5. [Compare both builds](duels.md) across matched seeds, the lone crewman, dense contacts and three campaign stages. Follow up on elite infantry, losses during routs and Warsaw before further tuning.

## What should happen at an angle?

A battalion charges from the left. A reaches one corner of the defender. Its nearest files fight, the next files move towards gaps and the rear rank backs them up. B closes on the next exposed stretch. C and D continue marching towards different reachable parts of the line. If a wall leaves room for only A and B, C and D support them until space opens. Nobody needs to wait for the battalion rectangle to align.

A defender on Hold turns locally, fills gaps and keeps the rest of the line in place. A formed, uncommitted company can still fire through a safe lane. A narrow point of contact is a good starting condition. The problem is when it stays narrow despite open ground, or when soldiers far from the fight contribute full damage.

## Starting point before phases 1 and 2

- [AssaultFront](../../godot/Simulation/Movement/FlexibleMarch.Independent.cs) already aims infantry companies at a face and has a narrow-end wrapping manoeuvre. It still uses the enemy centre, facing and rectangle. A bad company slot can send the whole plan back to the formation fitting routine. This branch excludes riders.
- [PrepareFronts](../../godot/Simulation/Combat/CombatSystem.CompanyMelee.cs) can mark a company from one reachable soldier within 6 m, retaining the regiment pair to 8 m. A flag signals proximity, not a count of fighting soldiers. Mounted contact also requires touching formation geometry.
- [CloseContact](../../godot/Simulation/Movement/FlexibleMarch.Melee.cs) already uses a 3 m spatial grid, individual opponents and staggered searches. It only closes participating companies. The 12 m approach radius, 2 m lateral limit and nearest-opponent choice can strand files or attract several to one opponent. [March steering](../../godot/Simulation/Movement/FlexibleMarch.Flow.cs) skips the normal charge step for front fighters. The charge intent can continue towards the enemy, so removing one battalion stop check would be insufficient.
- [ResolveMelee](../../godot/Simulation/Combat/CombatSystem.cs) normally rolls every two seconds per regiment pair. Power starts from regiment strength and is scaled by participating company shares. The local casualty selector already removes exposed individuals. An entire company can contribute even when only a few of its people could reach an enemy. Infantry uses 1.65 m for actual contact. The 6 m mounted casualty search is a separate approximation.
- [3D rendering](../../godot/scripts/three_d/regiment_view_3d.gd) uses actual march positions for flexible infantry fighting infantry. Other pairings can use visual offsets. Measure simulation positions, then compare them with what the player sees.

## Measured baseline

Two 240-person infantry Lines, flat open ground, fire held on both sides. Blue charges Red on Hold. Four seeds per row. Values are mean Blue soldiers within 1.65 m of any Red soldier during each interval after first reach. The last columns show mean companies flagged for melee and total Blue / Red losses over the same 20 seconds.

| Angle | 0–5 s | 5–10 s | 10–15 s | 15–20 s | Flagged of 4 | Losses |
|---:|---:|---:|---:|---:|---:|---:|
| 0° | 119.8 | 128.0 | 135.7 | 138.8 | 4.00 | 27.8 / 32.3 |
| 15° | 26.8 | 72.3 | 116.7 | 123.9 | 3.60 | 27.0 / 29.0 |
| 30° | 15.4 | 39.5 | 67.1 | 93.8 | 2.99 | 19.0 / 26.8 |
| 45° | 11.1 | 27.2 | 45.9 | 59.2 | 2.56 | 14.0 / 22.3 |
| 60° | 6.4 | 18.2 | 30.3 | 40.2 | 2.38 | 12.0 / 24.8 |
| 75° | 5.4 | 8.6 | 5.8 | 6.4 | 3.52 | 1.0 / 43.0 |
| 90° | 4.1 | 8.0 | 4.3 | 7.5 | 3.62 | 0.8 / 40.5 |

At 75° an average of only 39 distinct Blue soldiers came within reach in 20 s. Red lost 43 soldiers even with no recorded charge impact. This warrants checking participation and local facing together. The test does not isolate a single cause. Multiple attackers can be near the same defender. Proximity is an upper bound on participation, not a duel count. Do not aim for frontal participation at every angle.

**Reproduction.** A temporary Release probe used the [company melee test](../../godot/Simulation.Tests/CompanyMeleeTests.cs) setup. Use a 900 × 600 m map, combat, morale, battalion companies, independent companies and flexible custom movement enabled. No AI. Set both HoldFire flags before stepping. Blue ID 0 at (200,300) faces 0, with Charge targeting ID 1. Red at (200 + dx,300 + dy) holds facing π − angle in radians. Main rows use (60,0). The CSV includes six additional offset and short approaches. Seeds 17–20. After each 0.1 s step compare live march positions, count each Blue identity at most once per step, and tally companies by CompanyAt and separately by MeleeTargetId. Start the 200 samples on the first step in reach. Stop early at 120 s, a battle result or either side losing effectiveness. All 52 runs completed the window. A repeat matched all common metrics. The diagnostic scan is for measurement only and timings would include its cost.

## Flank approach after losses

The [approach planner](../../godot/Simulation/Movement/FlexibleMarch.Independent.cs)
now measures the occupied end of a Line before local melee begins. The
earlier approach could finish outside the 6 m search radius after the end
files died. With the 90° setup below and the nearest 40 defenders removed
before the charge, both middle companies stopped 10.1 m short. In the
corrected seed 17 run both reached fighting distance by 12.4 s, followed
by the wings at 22.4 and 24.8 s (sampled every 0.2 s). The regression
`CentreCompaniesReachTheSurvivingEndBeforeTheWings` also removes files
during the approach and checks the mirrored flank and depleted attackers.

## Phases 1 and 2 results before the flank approach correction

Same test as the baseline, including the offsets. All 52 cases ran for 200 samples, none delivered more than one impact, and a second run matched the entire CSV. Counts are means across seeds 17–20. “In reach” counts charging soldiers within 1.65 m of an opponent, once per tick. The first and last windows use the new movement.

| Angle | In reach before | In reach now | First 5 s | Last 5 s | Distinct attackers now | Losses now, Blue / Red |
|---:|---:|---:|---:|---:|---:|---:|
| 0° | 130.6 | 127.6 | 124.9 | 130.1 | 177.3 | 26.3 / 33.0 |
| 15° | 84.9 | 102.0 | 35.6 | 138.1 | 186.0 | 25.8 / 28.8 |
| 30° | 54.0 | 67.3 | 20.0 | 114.8 | 171.0 | 20.8 / 26.5 |
| 45° | 35.9 | 48.7 | 16.2 | 80.9 | 124.8 | 16.5 / 19.8 |
| 60° | 23.8 | 39.1 | 13.0 | 65.6 | 103.5 | 12.5 / 21.3 |
| 75° | 6.5 | 27.5 | 11.9 | 41.2 | 112.3 | 7.0 / 47.5 |
| 90° | 6.0 | 28.7 | 12.7 | 41.4 | 110.5 | 8.3 / 55.3 |

The open flank now develops over time. At 90° the average number of distinct attackers rose from 34.5 to 110.5. Both sides lost more soldiers there. Review that matchup when changing casualty budgets. At that stage the two-second pulse used company shares and existing flank modifiers. A reservation is a movement decision and grants no damage.

[CompanyMeleeTests](../../godot/Simulation.Tests/CompanyMeleeTests.cs) covers mirrored flanks, holding distance, a partially blocked approach, shared targets, surviving identities, disengagement and recovery. In an additional seed 17 probe with the 90° defender removed at tick 230 and another enemy far away, all four attacking companies were formed again at tick 430 (20 s). Re-forming takes real movement time and depends on the shape of the survivors and terrain. Run `bash tools/dotnet.sh test godot/Simulation.Tests -c Release --filter FullyQualifiedName~CompanyMeleeTests`.

### Headless cost in dense contact

Release, tiered compilation disabled, seed 17, independent 240-soldier infantry pairs in open ground, 60 m initial separation, Charge against Hold, fire disabled. Pairs are spaced 200 m apart and cycle through 27°, 54° and 81°. After 200 warmup ticks, time the next 120 without the diagnostic scan. Mean of two runs per version, alternating order. Times in ms per simulation tick, including all battle work.

| Battalions | Mean before | Mean now | p95 before | p95 now |
|---:|---:|---:|---:|---:|
| 2 | 0.32 | 0.33 | 0.40 | 0.40 |
| 12 | 2.13 | 2.20 | 2.30 | 2.41 |
| 24 | 4.20 | 4.41 | 4.54 | 4.84 |
| 36 | 6.33 | 6.66 | 7.01 | 7.39 |
| 60 | 10.63 | 11.14 | 11.61 | 12.25 |

At 60 battalions, thread allocations averaged 339 kB/tick before and 340 kB/tick now. These are local simulation measurements. They exclude rendering, tactical AI and campaign terrain.

## Phase 3 measurements

**Unit Testing Ground → Standard Line Infantry → Infantry line · Hold fire**.
Set 60 m and choose **Individual exchanges**
or **Grouped exchanges**. Press **B**, then **Space**. **R** resets the same
mode. [Contact and casualty rules](../../godot/COMBAT.md) describe what each
soldier contributes. The [automated cases](../../godot/Simulation.Tests/InfantryExchangeTests.cs)
include a controlled first round on identical contacts, two opponents on the
same battalion, a casualty before the due tick, rout, withdrawal, terrain,
loose infantry and deterministic replays.

Run from the repository root. The [runner](../../godot/Simulation.Runner/MeleeTrial.cs)
takes seed count, time limit in seconds, then angles. Each scenario starts
with a fresh battlefield. A missing 20-second observation is -1. A timeout
is inconclusive.

```bash
bash tools/dotnet.sh build godot/Simulation.Runner -c Release
runner=godot/Simulation.Runner/bin/Release/net10.0/Simulation.Runner.dll
bash tools/dotnet.sh "$runner" --melee-trial 30 180 0 45 90 180
bash tools/dotnet.sh "$runner" --melee-trial 30 55 0 --swap
bash tools/dotnet.sh "$runner" --melee-trial defence
DOTNET_TieredCompilation=0 bash tools/dotnet.sh "$runner" --melee-trial benchmark
```

### Local defence

Stationary Lines in the exchange trial can seek openings around an
attacking file. See the [movement rules](../../godot/COMBAT.md). The
[regression test](../../godot/Simulation.Tests/InfantryExchangeTests.cs)
leaves four attacking files two deep on one wing. With casualties suppressed,
at least two defenders must get behind the attackers and engage, the far
wing must hold and all companies must reform after the attackers leave.

[Before and after](melee-defence.csv), seeds 17–22, 240 vs 240, 60 m,
individual exchanges. Sample Red every half second for the first 40 s
from the first attack reservation. Active counts soldiers with a reserved
strike, including time between rolls. Waiting counts defenders within 4.5 m
without a strike who moved less than 15 cm per sample for four successive
samples. This includes legitimate reserves. A lower waiting count alone
does not prove more participation.

| Angle | Active before | Active after | Waiting before | Waiting after |
|---:|---:|---:|---:|---:|
| 0° | 145.5 | 147.0 | 45.0 | 9.7 |
| 45° | 78.8 | 97.3 | 56.4 | 6.1 |
| 75° | 51.7 | 51.9 | 18.0 | 1.6 |
| 90° | 56.5 | 58.6 | 13.3 | 0.5 |
| −90° | 54.0 | 52.3 | 13.5 | 1.4 |
| 180° | 147.1 | 152.8 | 40.8 | 6.4 |

The clearest increase was at 45°. At −90° slightly fewer defenders fought.
Watch for unnecessary shuffling in dense ranks. The largest displacement
including friendly pushes was 6.22 m. In one [headless timing run](melee-defence-timings.csv)
with 60 battalions, individual resolution with local defence took 13.68 ms
mean and 15.00 ms p95 against 11.67 and 12.93 ms for pulses. This comparison
includes the different casualty systems. Earlier individual runs below
predate local defence.

### Independent attacks and fading surprise

The individual trial gives each soldier one target. Up to three soldiers in
reach can attack a defender at 100%, 70% and 40% effectiveness. Their clocks
are independent in **Individual exchanges**. The first three seconds blend
opening surprise with the soldier's actual exposure. Both sides then rely
on individual facing. See [the rules](../../godot/COMBAT.md) for spacing,
timer resets and simultaneous casualties.

[360 battles](melee-independent.csv), seeds 17–46, 60 m separation, fire
held, 240 soldiers per side. All finished within 180 seconds. Each row
below covers 30 individual runs. The loss columns count the first 20 s
from observed contact including initial impact. Rout time starts at
battle start. The earlier comparison below used a paired roll.

| Angle | Blue / Red losses | Mean impact losses | Blue wins | Mean first rout (s) |
|---:|---:|---:|---:|---:|
| 0° | 25.4 / 34.7 | 7.3 | 30 | 87.4 |
| 45° | 9.3 / 9.4 | 0 | 19 | 111.8 |
| 90° | 6.6 / 9.0 | 0 | 30 | 104.3 |
| 180° | 23.3 / 42.1 | 11.8 | 30 | 72.6 |

The 90° attack still wins, but average rout time increased from 81.3 to
104.3 s. Frontal dominance also persists with no defensive fire. The
one-off charge remains a separate balance question. Grouped rolls produced
25 Blue wins, four Red wins and one draw at 45°. This is a different
distribution from individual timing. In the new CSV, fighter_seconds
counts active outgoing reservations. The secondary and third columns
count attacks within the total, including misses.

[Dense contact timings](melee-independent-timings.csv) use the same headless
setup as the earlier trial. Mean of two runs, average tick / p95 in ms.

| Battalions | Pulse | Individual | Grouped |
|---:|---:|---:|---:|
| 12 | 2.30 / 2.75 | 2.39 / 2.76 | 2.38 / 2.76 |
| 24 | 4.83 / 5.76 | 4.88 / 5.58 | 5.02 / 5.79 |
| 36 | 7.09 / 8.27 | 7.40 / 8.31 | 7.35 / 8.38 |
| 60 | 11.86 / 13.48 | 12.60 / 13.98 | 12.43 / 13.82 |

### Earlier paired exchange baseline

[270 battles](melee-exchanges.csv), seeds 17–46, same starting setup as
the angled baseline. The attacker alternates unit IDs. Losses are means for
Blue charging / Red holding over the first 20 s beginning at the first
observed physical contact. They include impact. Rout time starts at battle
start. The rate counts sustained casualties per 100 paired fighter-seconds
(two fighters per pair, excluding helpers). Contact evolves independently
after the first rolls. No trial hit the 180 s limit.

| Angle | Mode | Blue / Red losses | Blue wins of 30 | Mean first rout (s) | Rate |
|---:|---|---:|---:|---:|---:|
| 0° | Pulse | 27.2 / 34.5 | 30 | 93.9 | — |
| 0° | Individual | 24.5 / 38.8 | 30 | 82.9 | 0.86 |
| 0° | Grouped | 26.3 / 35.9 | 29 | 84.9 | 0.88 |
| 45° | Pulse | 16.1 / 21.7 | 29 | 86.7 | — |
| 45° | Individual | 10.1 / 10.7 | 18 | 111.3 | 0.83 |
| 45° | Grouped | 11.0 / 10.8 | 19 | 112.5 | 0.84 |
| 90° | Pulse | 9.1 / 52.6 | 30 | 40.4 | — |
| 90° | Individual | 6.9 / 12.5 | 30 | 81.3 | 1.32 |
| 90° | Grouped | 7.6 / 13.9 | 30 | 77.3 | 1.47 |

The frontal individual result changes combined early losses by +2.6%.
Both sides stay within 15% separately. Initial impact averaged 7.27 frontal
casualties for all modes and zero at these other two angles. The existing
charge controller still needs room for a run-up. The [same frontal seeds with
IDs reversed](melee-exchanges-swap.csv) changed individual Blue losses by
at most one and Red losses by zero at 20 s. This checks unit ordering, not
army symmetry.

The flank remains dangerous per engaged fighter, but fewer soldiers can
participate early. At 45° the exchange is much more even. Eighteen individual
fights were unresolved at 120 s, yet all had a rout by 134 s. Before wider
rollout, inspect oblique exposure and support, especially where a small
part of a company is surrounded. Soldier pairing is greedy in stable order,
so a first opponent can keep an eligible fighter while a second one waits.
These phase 3 results predate the mounted trial. The one-off charge formula and breakthrough logic are separate.

[Simulation timings](melee-exchange-timings.csv) use the dense setup above,
with separate idle controls, three runs and the same 200 warmup / 120 timed
ticks. Cells are average mean / average p95 in ms per tick.

| Battalions | Pulse | Individual | Grouped |
|---:|---:|---:|---:|
| 12 | 2.23 / 2.61 | 2.43 / 2.86 | 2.35 / 2.78 |
| 24 | 4.47 / 5.02 | 4.67 / 5.16 | 4.65 / 5.26 |
| 36 | 6.73 / 7.55 | 7.08 / 7.81 | 6.89 / 7.65 |
| 60 | 11.37 / 12.61 | 11.71 / 12.76 | 11.70 / 12.91 |

At 60 battalions idle means were 4.01 / 4.11 / 4.02 ms, all allocating
332,728 bytes per tick on the simulation thread. Dense allocation rose
from 340,546 to 347,701 bytes per tick with individual resolution.
Grouped rolls save little time because they still validate pairs.
These runs exclude Godot rendering and AI. They cover early fighting on
open ground. Long siege-like engagements still need profiling.

## Cavalry against batteries · 20 December 2026

The [combat guide](../../godot/COMBAT.md) covers the current rules. A
charging squadron used to enter melee as much as 6 m from the crew and
could lose its impact if the gun rectangle had not made contact. The
new gate uses actual crew positions. Moving out of melee interrupts the
mover's own strikes and leaves nearby opponents free to attack.

Isolated Vistula check with the stage 3 terrain and commanders from
campaign seed 1796, battery 103 at (498, 510) holding fire, and National
Cavalry starting 100 m away. At seed 17, 24 approaches in 15° steps
registered 24 single impacts, previously 22. The two missing impacts
were the perpendicular attacks. Testing both flanks with combat seeds
17–21 gave these means from first registered contact to battery rout.

| Battery order | Seconds before → after | Gunners lost before → after |
| --- | ---: | ---: |
| Hold | 109.5 → 58.0 | 8.9 → 6.6 |
| Move to current position after 5 s | 167.2 → 55.3 | 0 → 7.0 |

The second case isolates order handling without giving the crew a head
start. Impact shock can break a battery with fewer deaths. On Hold, a mean
of 5.5 riders were engaged at once before the steering changes below.
See [battery regressions](../../godot/Simulation.Tests/MountedExchangeTests.cs)
and [pending strike tests](../../godot/Simulation.Tests/InfantryExchangeTests.cs).

### Following moving crews

Blocked riders outside reach now try angled and lateral steps. The
movement snapshot tracks gunners each tick and the target search includes
the whole crew. In the +90° Vistula check above, riders 32, 34, 35 and 36
all had attacks at 20 seconds. Steering alone left all four idle.

For the moving test, use the same commanders and flat ground. Place the
battery at (320, 300) moving east to (850, 300). Start the cavalry directly
behind it with cohesion 65 so the battery can survive the first shock.
Distances of 30, 35, 40, 55, 70, 85 and 95 m with seeds 17–21 gave 35
single impacts. All 35 continued into sustained exchanges, averaging
12.0 riders attacking at a time through rout. Steering alone produced
zero follow-up strikes. These are isolated silent-battery tests.

Run `bash tools/dotnet.sh test godot/Simulation.Tests -c Release --filter FullyQualifiedName~MountedExchangeTests`
for the angled battery, moving rear charge, wrapping and split pursuit tests.

### Reserve riders and split pursuits

[Mounted steering](../../godot/Simulation/Movement/FlexibleMarch.Mounted.cs)
shares free approach points across squadrons. [Combat rules](../../godot/COMBAT.md)
cover the search distances, attack limits and higher sustained melee lethality.
Impact and pursuit retain their own probabilities.

[Matched trials](melee-openings.csv) compare `7949b0f` with both changes
enabled. Use `line-test:<attacker>:<angle>:100` on flat ground with
seeds 17–21. Front, flank and rear use 0°, 90° and 180°. National Cavalry
attacks a silent infantry line (Foot) or a substituted artillery battery
(Guns). Line uses an infantry charge against infantry. Horse uses standard
cavalry on both sides. Sample from first impact or melee until defender
rout or 40 s, then track pursuit until rally, battle end or 22 s.
Attackers and pursuers are mean simultaneous outgoing attack reservations.
Unique counts distinct attackers before rout. Exchange losses include
both sides and exclude impact and pursuit. Side losses include impact.

| Five-seed means | Before | After |
| --- | ---: | ---: |
| Frontal infantry exchange losses | 93.8 | 140.8 |
| Distinct riders attacking infantry from the flank | 45 | 81 |
| Cavalry losses on that flank | 5 | 20.6 |
| Seconds to battery rout from the flank | 19.8 | 13.8 |
| Pursuit kills after flank attack on guns | 11.6 | 17 |
| Pursuit kills after rear attack on guns | 10.6 | 7.8 |

Rear attacks broke the battery almost immediately, leaving fewer riders
in contact during pursuit. The separate `PursuitSplitsBetweenStrandedAndEscapingGunTeams`
test uses seed 17, forced rout 16 s after impact and fixed high rolls
to keep crews alive. In the last 7 s, at least five riders attacked the
escaping group and at least one attacked the pinned group simultaneously
on 52 of 70 ticks, previously zero. This measures distribution independent
of kills. It does not guarantee simultaneous contact on every map.

### Pursuit near river crossings

Routing units plan to the map edge. Previously a bridge anywhere along
that route put riders back into marching formation even while the status
said Pursuit. [Crossing checks](../../godot/Simulation/Movement/FlexibleMarch.Crossing.cs)
now check the first file or gun entering its assigned crossing. The riders'
own river route, dry step checks and physical strike reach still apply.

Isolated Vistula check with campaign seed 1796, combat seed 17, AI and
mission scripts disabled. Place National Cavalry at (398, 510) facing
east and a silent battery at (498, 510). Keep a second enemy at (122, 110)
to prevent early victory. Mean riders with an attack reserved during the
first 12 s after rout rose from 9.8 to 24.4 in a rear attack (battery
facing east) and from 19.7 to 33.5 in a flank attack (battery facing
+π/2). For a map-independent check, run
`PursueGunnersOnDryGroundUntilTheyReachTheirPlannedBridge` in
[MountedExchangeTests](../../godot/Simulation.Tests/MountedExchangeTests.cs).

## Oblique cavalry impact

The first mounted trial spread initial casualties across the defending
regiment and slowed all riders when the first squadron arrived. The
[revised impact](../../godot/Simulation/Movement/FlexibleMarch.Impact.cs)
uses one chance per actual rider contact. [Rules and limits](../../godot/COMBAT.md)
explain who is eligible. Individual and grouped exchanges use this
behaviour. Campaign uses the same rider checks.

[Matched charges](melee-rear.csv) use Standard Cavalry against a silent
infantry line at 100 m, seeds 17–26, before and after the change. Sample
15 s after contact or until battle end. Count each rider with a reserved
melee attack once, even if they fight several opponents. First participation
times are seconds from the first impact, with negative values for no match.
A rider can deliver impact without surviving long enough to make a reservation.

| Red angle | Mean distinct riders A / B / C / D before | After | Mean impact losses before → after |
| --- | --- | --- | ---: |
| 180° | 13.5 / 12.2 / 12.4 / 13.7 | 13.7 / 12.6 / 12.4 / 13.6 | 34.6 → 35.6 |
| 165° | 10.3 / 0 / 2.8 / 13.4 | 13.1 / 12.2 / 12.3 / 13.3 | 34.7 → 37.0 |
| 155° | 12.2 / 10.2 / 1.0 / 12.4 | 13.5 / 12.8 / 12.7 / 13.8 | 34.7 → 34.7 |
| 90° | 2.1 / 11.0 / 6.4 / 1.0 | 7.1 / 10.7 / 6.8 / 7.6 | 27.7 → 0.9 |

All four squadrons joined within 2.5 s in all 80 rear approaches after the
change, including the mirrored approaches. At 90° all four joined within
8.5 s, but very few horses could physically hit the thin end of the line
during the charge. Check the balance of flank attacks and rout rates
before rollout. The 15 s red loss column includes pursuit and is distinct
from impact losses. Run `bash tools/dotnet.sh run --project godot/Simulation.Runner -c Release -- --melee-trial rear 10`
to reproduce the current rows.

## Phase 4 measurements

These are historical figures from before per-rider impact. The controls
and original matchup suite remain available for comparison.

In **Unit Testing Ground** choose **Standard Cavalry**, a holding opponent,
100 m and **Individual exchanges**. Right-click Red and press **Space**.
Try 0° against the square to see recoil, then 90° against the line to
see the squadrons close. Test all four square faces by rotating Red.
For the column test, put Blue in Column and finish reforming before
attacking. **R** restores the scenario's starting formations.

[200 samples](melee-formations.csv) cover ten matchups, seeds 17–26,
both Old (company pulses) and Trial (individual exchanges). Blue attacks
from 100 m on clear flat ground, guns silent. Count total losses including
impact and pursuit through 30 s after first engagement or earlier battle
end. The last column averages each run's peak number of Blue models
with an outgoing attack reserved, after casualty removal. It excludes
the initial charge. These measurements do not establish win rates.

| Blue vs holding Red | Angle | Old losses Blue / Red | Trial losses Blue / Red | Peak Blue fighters |
| --- | ---: | ---: | ---: | ---: |
| Cavalry vs infantry line | 0° | 20.6 / 7.6 | 4.9 / 3.5 | 30.9 |
| Cavalry vs infantry line | 90° | 4.0 / 36.6 | 1.4 / 34.6 | 27.2 |
| Cavalry vs infantry line | 180° | 7.0 / 88.2 | 5.6 / 89.1 | 49.9 |
| Cavalry vs cavalry line | 0° | 12.1 / 47.9 | 4.1 / 32.4 | 48.1 |
| Cavalry vs infantry square | 0° | 13.2 / 6.8 | 1.4 / 2.6 | 12.1 |
| Infantry line vs square | 45° | 19.4 / 46.0 | 8.8 / 12.0 | 42.2 |
| Infantry line vs cavalry | 0° | 10.4 / 31.7 | 7.4 / 28.2 | 129.7 |
| Infantry line vs column | 0° | 41.6 / 35.7 | 3.7 / 10.0 | 26.3 |
| Infantry column vs line | 0° | 8.6 / 39.5 | 3.3 / 3.7 | 9.3 |
| Cavalry column vs infantry line | 90° | 27.2 / 28.7 | 1.0 / 13.9 | 4.0 |

Reproduce from the repository root with
`bash tools/dotnet.sh run --project godot/Simulation.Runner -c Release -- --melee-trial formations 10`.
CSV times are seconds since start. A negative time means no observation.
Pulses have no individual reservations. The sections column counts distinct
attacking companies or squadrons over the sample. A result of **sample**
means the observation stopped without declaring a winner.

Every cavalry trial delivered one initial impact. All frontal cavalry
charges against steady infantry lines and squares recoiled. In these
two cases about 21 s elapsed before riders re-engaged in striking reach.
Earlier pulses could apply losses during recoil. Check whether failed
charges are now too cheap before changing live battle defaults. A mounted
column can reach its first model contact a tick later than the old
rectangle-only check. Infantry columns fed only the leading company in
these samples. The 45° infantry attack on square made sustained contact
without a separate charge impact.

The [tests](../../godot/Simulation.Tests/MountedExchangeTests.cs) cover
turning, rider spacing, seeded repetition, a contested bridge, explicit
withdrawal, pursuit, all square faces and mixed opponents. A fresh rear
charge can break light or irregular defenders immediately, so the sustained
mixed tests start on cooldown. [Combat rules](../../godot/COMBAT.md)
describe reach, movement limits and the artillery exception. The 72
recorded infantry defence rows in [phase 3](melee-defence.csv) reproduced
exactly after this extension. Visual assessment in a rendered game and
performance tests at army scale remain open.

## Implementation sequence

### 0 · Make contact observable

- [x] Record the angled infantry baseline above.
- [ ] Add a repeatable headless runner with mirrored approaches, army and ID swaps, both sides charging, a fixed defender, and the same cases without damage for movement diagnosis. Record charge start, cancellation reason, first contact, impact and release separately. A short approach may legitimately produce no impact.
- [ ] Add a selected-unit overlay for each group's assigned frontage, remaining distance, fighters, supports, blocked files, reason for waiting and time since progress. Draw actual reach and target links on request. Keep debug scans out of normal ticks.

### 1 · Keep the assault moving

- [x] Start with infantry Line on open ground. Preserve the player's designated enemy separately from the transient opponent reported by combat. Keep a company assignment across first impact and casualty pulses. Allow at most one impact per regiment charge sequence. Late companies join sustained combat without refreshing the impact.
- [x] Derive short exposed segments from occupied enemy files. Assign each approaching company a reachable segment using distance, turning, friendly claims, continuity and available width. Preserve left-to-right order where possible. Reserve capacity locally across friendly attackers, release it on invalidation and review stalled assignments. Never make a distant unit own a lane indefinitely.
- [x] Reuse company paths for the approach and as a fallback for obstructed files. Use battalion bounds for broad searches. Check terrain along each local step, then test the destination against occupied positions at tick start. Use the existing crossing controller over water.
- [ ] Stress-test dense opposing charges and split approaches around narrow obstacles. Spacing checks use short fixed steps, without continuous collision between two moving soldiers. A blocked long route can still require a battalion replan.
- [x] Separate Charge from Hold, Fire At and ordinary ranged Attack. Unsplit melee-only units retain their existing approach. Hold permits nearby defence without pursuing. Move, Withdraw, Disengage, rout and target loss cancel incompatible assignments. A routing target leaves local assault handling.

**Pass condition.** On an open oblique approach, each surviving attacking company is fighting, making measurable progress towards a separate opening, or supporting a genuinely full front. Flag two seconds of waiting with reachable space as a diagnostic. Check the defender's free wing still holds and fires. Keep existing damage rolls for this phase.

### 2 · Let soldiers find space

- [x] Within a closing company, keep a valid opponent or search a few nearby grid cells. Score a short list by reachable distance, facing, free space and existing claimants. Try the next candidate if a wall blocks the closest one. Prefer a free neighbour over joining a crowd.
- [x] Give each fighter one primary opponent. Allow one nearby helper where space permits. Other soldiers follow their file, protect a side or fill the next vacancy. Let charging files sidestep blockers and seek openings within the local search radius. Limit defender drift to the local breach. Keep separation and a single movement budget per tick.
- [x] Recheck reach and barriers every tick, stagger expensive searches and invalidate dead or detached identities immediately. Check regiment ID and the living soldier object, breaking ties by stable Identity. Array indices change after casualties. Compute desired steps from a common snapshot, resolve conflicts in stable order, then refresh contact geometry.
- [x] At separation, release opponents and return survivors from their actual positions. Use the existing cohesion and reform rules. Prevent snap-back, repeated melee entry effects and continuous movement through a retreat order.

**Manual check still needed.** Use **Unit Testing Ground → Infantry line · Hold fire** with **Standard Line Infantry** at 60 m. Start paused, press **B** then **Space**. Watch 45°, 75° and 90° in both views. Look for an expanding front where space exists, bounded crowding, replacements stepping forward and no ring around a single victim. Use Custom Battle for narrow lanes, a wall and two attackers. Check casualties mid-approach and withdrawal. Record time to reform.

### 3 · Replace sustained infantry casualty rolls

- [x] Compare two alternatives with the same starting contact, then allow casualties to change the fight. **Local exchanges** are the trial default. **Grouped exchanges** remain a comparison option. Both use the same contact rules, existing morale events and casualty identities.
- [x] Persist individual targets and stagger each fighter's next opportunity over 1–3 s. Revalidate identities, distance, terrain, orders and morale. Give at most three spaced attackers independent strikes. One soldier cannot double their attack by fighting on several fronts.
- [x] Decay formation-based surprise over three seconds. Retain exposure from the actual direction of each incoming attack. Remove passive helper and neighbour bonuses.
- [x] Evaluate due exchanges from one tick snapshot. Deduplicate victims, then apply losses in a stable batch per attacker and victim regiment. Invalidate lost identities before the next step. Reuse seeded simulation randomness and existing damage attribution. Do not also run the old sustained pulse for the same fight.
- [x] For grouped exchanges, count actual engaged files and limited support on each segment. Roll once per segment with fractional rounding and select victims from reachable exposed identities. Never enforce a minimum kill per pair. Compare outcomes, tick cost and how often casualties visibly match contact.
- [x] Reuse melee skill, damage, shock, local cohesion, terrain, fatigue where supported, commander modifiers and morale state once each. Evaluate flank exposure from the local defended front, without erasing surprise when a single model turns. Test bounded pressure from multiple sides separately. Keep immediate impact distinct from sustained fighting. Aggregate morale shocks so many small exchanges cannot multiply a battalion-wide penalty.

**Pass condition.** Zero casualties from proximity alone, walls, stale pairs or duplicate victims. Preserve front-on casualty rates within a provisional 15% across at least 30 paired seeds before tuning flanks. Compare rout times, loss distribution, casualties per fighter-second and attacker ID bias. Preserve a reason to maintain formation.

### 4 · Extend to squadrons and special formations

- [x] Give riders wider personal space, turning limits and their own contact distances measured against model spacing. Preserve gait, fatigue, charge, recoil and pursuit. A squadron can close only while the regiment is committed. Never give it another charge impact. Make mounted rendering follow the simulation where local movement is authoritative.
- [x] Square defends each face without peeling off to chase. Column feeds from the head without projecting rear strength through the front. Preserve crossing lanes. Test mixed fights against loose infantry, militia, Scythemen and batteries. Do not treat gun positions as individual crew members. Keep the existing crew resolution until crew contact is represented.

### 5 · Performance and rollout

- [x] Open exchanges to Custom Battle. Compare **Squadron Rear Charges** with both timing settings in **Melee**. [Custom melee tests](../../godot/Simulation.Tests/CustomMeleeTests.cs) check the saved rules, deployment orders and three simultaneous impacts. Campaign uses individual exchanges.

- [ ] Compare current, movement-only and new resolution builds under identical seeds and orders. Run 12, 24, 36 and 60 regiments with little contact and with simultaneous dense fighting. Include the farm, Vistula crossing, Two Eagles and a mounted engagement. Measure simulation mean and p95 tick, allocations, contact searches, replans, due exchanges and Godot frame time separately.
- [ ] Use active fronts only, reuse buffers and spatial grids, stagger decisions by stable ID, and batch survivor compaction. No per-soldier scene physics or long-range path searches. Initial target under 10% added p95 tick cost in dense fights and negligible idle cost. Reassess after profiling. Use one deterministic resolution mode per test build, never switch based on frame rate.
- [ ] Extend [company](../../godot/Simulation.Tests/CompanyMeleeTests.cs), [retention](../../godot/Simulation.Tests/MeleeRetentionTests.cs) and [squadron](../../godot/Simulation.Tests/IndependentSquadronTests.cs) tests. Check repeated runs, independent fire, manual orders, battle reports, campaign carryover and 2D/3D agreement. Trial in Custom Battle before changing campaign defaults.

## Physical breakthroughs

[Rules](../../godot/COMBAT.md) · [Regression tests](../../godot/Simulation.Tests/BreakthroughTests.cs) · [Matched trial data](melee-breaches.csv)

In **Unit Testing Ground**, choose **Standard Cavalry** against
**Depleted infantry · Hold fire**, 180°, 100 m. Order an attack and watch
for **line pierced**. Compare a 0° approach, a full infantry line, and a
bayonet charge with Standard Line Infantry. The depleted line has 144
soldiers and 60 cohesion. Its four companies have fewer files at their
normal centres, leaving real gaps.

Run `--melee-trial breaches 5` on the Release runner. These initial observations, before the far-side follow-up,
compare 7193e8a with the new movement under the same orders, seeds 17–21.
The observer counts distinct attackers at least 2.5 m behind the original
centre plane within the central 58 m, until either side breaks or 15 s
after impact. This independent measure can include ordinary wrapping.
The separate through counter requires completing a planned passage.
Blank counters in the old CSV mean the mechanic did not exist.

| Attacker against 144 | Mean behind, before → after | Mean attacking from behind, before → after | Mean defender losses, before → after |
|---|---:|---:|---:|
| Infantry, front | 0 → 17 | 0 → 1.4 | 36.4 → 37.6 |
| Infantry, rear | 0 → 20.6 | 0 → 1.6 | 40.4 → 46.4 |
| Cavalry, front | 0 → 0 | 0 → 0 | 7.4 → 7.4 |
| Cavalry, rear | 2 → 15.4 | 1.8 → 9.6 | 38 → 37.6 |

All 40 cases per build had one impact. No full-strength control saw a
central passage. Depleted rear attacks averaged 13.2 completed rider
passages. The defender routed in two of five such cases in each build.
Infantry seldom struck while still 2.5 m behind. Check their return paths
visually before changing strike reach or lethality.

### Performance and campaign checks

Local Release headless measurements with tiered compilation disabled,
in milliseconds per simulation tick (mean / p95). The mounted test
uses `--melee-trial breach-load`, 100 warmup and 120 timed ticks with
one pair per 200 m. Average of two runs per build in opposite order.
Infantry uses `--melee-trial benchmark`. Timings include differences in
the ensuing fights and normal machine noise.

| Regiments | Infantry before | Infantry after | Mounted before | Mounted after |
|---:|---:|---:|---:|---:|
| 12 | 2.927 / 3.244 | 2.912 / 3.303 | 1.732 / 2.082 | 1.752 / 2.171 |
| 24 | 5.846 / 6.570 | 5.736 / 6.326 | 2.633 / 4.045 | 2.536 / 3.864 |
| 36 | 8.646 / 9.511 | 8.480 / 9.359 | 3.898 / 5.994 | 3.663 / 5.599 |
| 60 | 14.538 / 15.914 | 14.508 / 15.860 | 6.449 / 10.016 | 6.107 / 9.427 |

At 60 regiments mounted allocations rose from 274,335 to 276,661 bytes
per tick. Both new runs had 377 completed passages. Rendering frame time
remains unmeasured.

Seed 1796 isolated missions (including both branches and their Two Eagles
variants) matched winners and army losses. Default persistent runs with
seeds 1796–1798 all won the first two battles and lost at the Vistula
in both builds. None of these AI encounters completed a passage. This
checks compatibility, leaving frequency in ordinary play an open question.
The planner exploits gaps within one target. It does not choose a second
target behind the line or direct whole squadrons to exploit a breach.

### Fighting after a breakthrough

The first version let attackers fall back to their original company frontage
or keep a target on the near side after clearing a gap. The follow-up shares
the mounted approach planner with infantry who have crossed, reserves posts
along the far face, and keeps reachable duels. A fresh player order still
ends the assignment. See [the steering rules](../../godot/COMBAT.md).

Run `--melee-trial breaches 5 45` for the [longer comparison](melee-far-side.csv).
Same seeds and geometry as above, up to 45 seconds after impact or until a
rout. The extra columns track only attackers who completed a planned passage.
Count each identity once for an exchange at least 1 m beyond the original
centre plane (`engaged_far_side`) and once if it ever recrosses the plane
(`returned`). Both can happen to one fighter. `far_side_fighter_ticks` sums
their time in those exchanges in 0.1 s steps. The earlier 2.5 m observation
can miss a foot soldier fighting just outside the second rank.

| Against 144 soldiers | Mean completed passages | Mean engaged on far side | Mean returned | Mean fighter-seconds on far side |
|---|---:|---:|---:|---:|
| Infantry, front | 17 → 16 | 15.4 → 15.8 | 1.6 → 0 | 187.5 → 227.5 |
| Infantry, rear | 21 → 21.6 | 16.6 → 20.4 | 5 → 0 | 174.0 → 273.0 |
| Cavalry, rear | 13.2 → 11 | 12 → 11 | 0 → 0 | 98.1 → 103.1 |

All 55 riders who completed a planned passage engaged on the far side.
Fewer riders cleared the exit, a trade-off to watch in dense fights. The
first version already had zero mounted returns in these five runs.
At 60 regiments one headless mounted load run measured 6.59 ms mean and
10.17 ms p95, compared with 6.11 and 9.43 ms for the initial version.
These are small samples. A fighter who only approaches the exit or circles
the end of the line still uses ordinary steering.

### Infantry pursuit

When the target routed, infantry dropped their assault targets and
resumed walking to formation slots. The [running fight](../../godot/COMBAT.md)
now uses individual pursuit movement and retains existing melee exchanges
within reach. A second issue appeared when fugitives ran into the occupied
rectangle of a scattered pursuing company. For that pair, retreat checks
now use the actual pursuers as obstacles.

Reproduce with `--melee-trial foot-pursuit`. Standard infantry charge
144 depleted defenders holding fire at 100 m. Set defender morale to zero
6 s into the engagement, then let routing and combat proceed normally.
Means below cover seeds 17–21. Distances project centre displacement onto
the initial escape direction. Defender losses cover only the first five
seconds after the rout. No defender losses occurred in that window before
the change. The runner also records attacker ticks in reach and total
impacts including the original charge.

| Angle | Attacker at 1 s, before → after (m) | Attacker at 5 s, before → after (m) | Defenders at 5 s, after (m) | Mean defender losses after |
|---|---:|---:|---:|---:|
| 0° | 0.13 → 1.08 | 0.67 → 6.90 | 9.71 | 8.8 |
| 45° | 1.63 → 1.67 | 8.47 → 9.26 | 10.76 | 2.8 |
| 90° | 1.46 → 1.53 | 8.23 → 8.87 | 10.94 | 1.8 |
| 180° | −0.09 → 1.15 | 1.16 → 7.95 | 9.86 | 14.2 |

Six additional runs with natural morale loss at 0° and 180° (seeds 17–19)
all started pursuit on the next tick and continued throughout the next
10 seconds. Each had one charge impact. This small open-ground sample
does not establish the balance of long pursuits in combined-arms battles.

## Mixed mounted melee

[MountedCrowdTests](../../godot/Simulation.Tests/MountedCrowdTests.cs) sends
four 96-rider cavalry lines across one another on open terrain, with two
regiments per side. Each attacks the diagonally opposite regiment. The
[controller](../../godot/Simulation/Movement/FlexibleMarch.Mounted.cs)
can assign riders to either engaged front. It retains squadron identities
for regrouping. See the [movement rules](../../godot/COMBAT.md) and
[live F4 inspector](../../godot/README.md).

The headless comparison sampled surviving riders with an active outgoing
exchange each tick from 20.0 through 39.9 seconds. Values are per regiment,
averaged over all four regiments and 200 ticks. The final column counts
resolved pursuit strikes in **both directions** across the battle when
surviving pursuers switch to gallop at the first rout.

| Seed | Previous active riders | Updated active riders | Updated pursuit strikes at gallop |
| --- | ---: | ---: | ---: |
| 17 | 26.87 | 47.31 | 45 |
| 53 | 29.38 | 48.61 | 56 |
| 99 | 29.87 | 49.73 | 53 |

At default trot the previous version lost all attack assignments during
the final simultaneous rout. Updated pursuers could start exchanges but
the escaping horses pulled clear before the timed strikes landed in all
three runs. This is a small cavalry-only test. Participation, successful
kills and the results of a combined-arms battle measure different things.
