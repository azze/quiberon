# Native combat

**Individual exchanges** are the default in campaign, custom battles, the
matchup lab and named live scenarios. [The resolver](Simulation/Movement/FlexibleMarch.Exchanges.cs)
uses the same moving models even when independent companies are disabled.
Grouped exchanges change the timing and correlation of rolls on these pairs.
Older recipes requesting `pulse` load with individual exchanges.

Nearby formations are candidates. A front normally requires reachable soldiers
within 6 m, with an 8 m retention radius. Riders stop at a formed opponent's
boundary. Against batteries they can pass between guns, so an active charge
continues until a rider has a clear path to a gunner within 2.4 m. The gun
rectangle and the wider engagement radius cannot trigger or consume that impact.
A reserved opponent outside strike reach takes no damage.

Battery search bounds include every surviving gunner, including files
behind or beside the last carriage. At the start of each movement tick,
riders take their bearings from the crew's current positions. Strikes
still require a reachable gunner at the new positions after movement.

Each soldier attacks one target at a time across all active fronts. Up to
three attackers can engage a defender, each with a clear path. Centre
distances and minimum spacing depend on the models involved.

| Pair | Strike reach | Minimum separation between attackers sharing a victim |
| --- | ---: | ---: |
| Foot and foot | 1.65 m | 0.59 m |
| Rider and foot | 2.40 m | 0.97 m |
| Rider and rider | 3.00 m | 1.35 m |

Vacancies are checked every
four ticks. Prefer the least contested target, then the movement opponent,
distance and stable soldier identity. A wall, separation, death or rout
ends a normal pairing. Move, Withdraw and Disengage interrupt the moving
side's outgoing strikes. An opponent still in reach can finish a pending
strike or start a new one. On a crossing, Move permits both sides to fight.
The initial charge tick cannot share sustained damage.
Further riders can arrive while earlier files are already fighting.

Each attacker rolls independently after 10–30 simulation ticks, then draws
a new delay. A defender may return one attack on their own timer. Opponents
can fall together. A soldier struck several times in one tick dies once.
All fronts roll before any removals, with credit for the first lethal hit
in deterministic front order. Survivors retain their identities and positions.

Base chance uses existing melee power per soldier × 2.75 × melee damage,
including company cohesion, terrain, morale and commander effects. Fatigue
reduces chance by up to 30%. Cap at 40%, then multiply by 1.0, 0.7 or 0.4
in reservation order. Survivors move up when a slot opens. The same weights
scale each attack's pressure of 1/120 of melee shock. Neither an aligned
neighbour nor an idle helper provides a passive bonus.

At first contact, remember each soldier's company facing (unit facing for
unsplit infantry). Relative to that facing the flank multiplier decays
from 1.6 to 1.0 and the rear multiplier from 2.2 to 1.0 over three seconds.
Check the incoming direction against the soldier's current facing as well.
Use the larger modifier for both damage and shock. A real attack from behind
can still benefit after the soldier turns to engage someone else. The same
rules apply to both sides. An intact square retains its protection. Changing
opponents keeps the clock running until the soldier spends more than 1.5 s
out of contact.

**Grouped exchanges** uses these same attackers and weights every two seconds
with a shared random offset per company pairing in each direction. Only
**Individual exchanges** gives each fighter an independent clock.
See the [comparison and limitations](../docs/wiki/melee-roadmap.md#phase-3-measurements).

**Mounted melee.** Cavalry approaches under the gait, fatigue and
charge controller. The first engagement requires formation contact and a
clear model pair within 6 m. Retain the local front to 8 m. Only a regiment
committed to an Attack, Charge or Advance in Melee can send squadrons
forward. Riders turn up to 0.11 radians per tick and walk up to 0.28 m
per tick toward openings. Riders more than 6 m from both their approach
point and the nearest opponent may trot up to 0.55 m per tick. When attacking the
end of a line, centre squadrons choose sections first, leaving the wings
room to come around them. Local steps check the start-of-tick positions,
with 1.35 m between riders on the same side and 1.65 m or 2.2 m against
enemy infantry or riders. These steering distances are soft when both sides
move. A mounted Hold can counter an attack locally and return to its posts.
When the direct step is blocked outside strike reach, a rider tries two
diagonal steps, then two lateral steps, favouring the outside shoulder
when approaching an individual opponent.
Each attempt uses the same terrain and spacing checks. Only one step can
succeed. Separation corrections respect the close combat walk limit.
Columns continue to feed riders along their own axis.
Recoil, reformation and pursuit interrupt ordinary mounted exchanges.
The existing initial impact is
separate and cannot be refreshed by another squadron arriving. Detailed
3D models use the simulated positions and headings for both sides.

**[Mounted impact](Simulation/Movement/FlexibleMarch.Impact.cs) in both exchange modes.**
The regiment still spends one charge and delivers morale shock once.
Against troops with individual models, a moving rider gets one seeded
roll against the first body in its path. Require a clear segment, strike
reach and a lateral offset within 0.93 m against foot or 1.35 m against
riders. A direct hit takes precedence over a graze on the same rank.
Remove the actual victim identity. A miss or a simultaneous hit on an
already fallen opponent spends the opportunity. No spare damage transfers
to another soldier. Chance is twice the old expected impact power divided
by charging strength, capped at 95%. This accounts for a two-rank line
usually presenting half the regiment.

Files already on course can finish along the incoming heading at the
arrival speed, up to 36 m and 3.5 s, bounded by the initial enemy depth
in each file. Collision checks still apply. An obstacle, recoil, pursuit,
loss of contact or cancelling the attack ends the run. No extra charge
movement on a crossing. Later hits count towards the original charge's
losses and success threshold. Gunners are eligible through their own positions.

**[Mounted approaches](Simulation/Movement/FlexibleMarch.Mounted.cs).**
Each tick, riders keep viable contacts and look for immediate openings
within 3 m. Every 0.9 s the squadrons share a list of free positions
sampled in eight directions around each opponent. Reserve riders look
up to 36 m away, weighing distance, facing, congestion and their previous
target. Selecting a position removes nearby alternatives from that list.
An outside rider can swing up to 10 m wide to clear the front. During
pursuit the search extends to 48 m and favours troops ahead along the
retreat direction. The planner skips fugitives with two claims. Local
combat can still put a third attacker in reach. Without a suitable opening
the rider searches directly for a target within 18 m (24 m in pursuit).
These distances only govern movement. A planned approach grants no hit.

**Moving pursuit.** Riders and fleeing infantry or cavalry with live soldier
positions use the same strike reservations, reach, obstacle checks, casualty
identities and simultaneous resolution as local melee. A rider must still
be in reach when the strike falls due. Resistance also requires a real
opponent. Individual mode uses the usual 10–30 tick timers. Grouped exchanges resolve the current pairs together every two seconds.
[Pursuit](MORALE_CAVALRY.md) retains its own odds and casualty ceiling.
The attack and resistance counters are separate from sustained melee.

**Special formations in the trial.** A holding square stays on its posts
and defends the sides actually reached. A committed Column feeds the
front along its axis, bounded by the nearest enemy rank across its width.
Surviving files step into openings. Only actual models in reach can trade
blows. A narrow point of contact allows infantry to walk even when the
whole battalion centre barely advances. Active crossing routes take priority
over local steering. Gun anchors move equipment. Melee casualties come from the crew. [Practice controls and measurements](../docs/wiki/melee-roadmap.md#phase-4-measurements).

**Infantry and cavalry assaults.** At first contact, attacking
companies and squadrons continue towards separate occupied stretches.
Within each assaulting infantry unit, nearby files claim reachable enemies within
6 m first. Remaining files search up to 18 m, periodically checking for
closer openings. This never increases strike reach. Up to three fighters can approach one opponent.
Assignments govern movement. Defenders can wrap within their local post limit.
Defeating the designated target ends the charge and the
survivors walk back into formation. See the [company rules](../docs/wiki/company-trial.md#3-local-melee--trial-playable)
for scope and exceptions.

**Defenders in the exchange trial.** Stationary infantry and cavalry on Hold
or Defend can [wrap around an attack](Simulation/Movement/FlexibleMarch.Defence.cs)
in a company, squadron or unsplit detachment already in contact. The opposing unit must have a Charge
or Attack order. Crossings retain ordinary movement. A soldier faces the
opponent they are fighting. Free soldiers check for a target in reach,
then look within 5 m for an approach to a less crowded opponent. If that
fails, they search out to 18 m from their current position. They try
the near side, diagonals and both shoulders, and can step sideways around
a blocked file. A full front can wait for an opening. Soldiers move at most
0.12 m per defensive step, within 15 m of their own post (5.5 m when
containing the head of a column), keeping a clear
return route. Friendly pushes can add displacement. The reach table and three-attacker
limit apply. Returning soldiers keep some
homeward progress when squeezed by their own rear rank.

**Ordinary local defence and fallback.** Free soldiers can look up to 18 m
for an opening and step toward local contact at up to 1.2 m/s.
A 0.59 m spacing check lets the next soldier in a file occupy a fallen
comrade's place. Local steps stay within 18 m of the point where the soldier
joined the fight and within 2 m sideways of the initial approach. Standing
survivors walk back to their slots and turn to their formation heading after
contact. Routing, movement and disengage orders take priority. Bayonet impacts allocate losses among exposed opponents within reach.

**Current status:** [Milestone 3](MORALE_CAVALRY.md) adds morale/routing/rallying and cavalry charge/pursuit to normal Live mode. This page retains the musket/ordinary-melee audit and the **frozen-morale M2 reference contract**; its temporary annihilation rule is now only used by legacy fixtures. Current launch controls and scope are in [README.md](README.md).

## Audit and port decisions

The current reference is `simulation/terrain.py`, `combat.py`, `ai.py:destination/turn_toward`, and the phase order in `battle.py`. Milestone 1 already ports analytic hills/forests, five-point footprint terrain movement/cohesion, spatial candidates, soft congestion and stable settling. These are extended, not replaced. Python combat code remains unchanged.

The implementation preserves these ordinary-infantry rules:

- LOS samples every `min(4 m, minimum feature radius / 4)` along the centre ray. Sight height is ground +1.7 m at each end. Intervening ground above the interpolated sight line blocks fire. Forest density accumulates below the 12 m canopy: 75 vegetation-metres is opaque, transmission is `exp(-vegetation/60)`. Queries are deterministic and cached by exact endpoints.
- Range is 155 m; half firing arc is 0.65 radians; reload is `max(.5,12*(1+fatigue*.003))` simulated seconds. Line/column/loose firing coefficients are 1/.32/.52. Ordinary shots are `max(1,int(strength*.42*formation*lane_factor))`.
- Base hit probability is `.14*(1-.65*distance/range)*(.3+cohesion/140)`, multiplied by cover and firing conditions, then clamped to [0,.95]. Moving fire is ×.45. The Python reference uses ×.65 for dispersed targets. Casualties use independent Bernoulli draws and the current ×1.10 volley multiplier with seeded fractional rounding.
- Forest protection is directional, using actual footprint cover and sight-line vegetation. Outgoing woodland fire is impaired by `.45*cover*min(1,vegetation/40)`, incoming protection by `.60*target_cover*min(1,vegetation/4)`. Ordinary infantry has no specialist woodland bonuses.
- Friendly fire uses three frontage rays at −.35/0/+.35 widths, with elevation clearance .5 m. Coincident formations share frontage instead of becoming mutually opaque; loose screens have .35 density. Overlapping target groups remain hittable. This reuses the existing OBB/spatial geometry.
- The original prototype used formation-wide melee rolls. Current local reach, engagement timing and casualty rules are described above.
- Damage reduces cohesion by `losses/max_strength*130 + shock*.35`. Volley shock is `.9*lane_factor`; melee shock follows flank/terrain. Morale changes, morale-state penalties, charges, commanders and specialist abilities remain excluded; no provisional routing is introduced.

Simple standing orders use the existing rate-limited threat facing and attack/advance stopping rules. Explicit targets remain binding while valid. Melee does not prevent an explicit movement order from disengaging. Temporary completion counts surviving combat-enabled infantry armies; movement-only cavalry/artillery do not keep a finished engagement running.

The RNG boundary is explicit: live C# uses a specified **SplitMix64-v1** stream, not `System.Random` or assumed Python seeding compatibility. The signed seed is converted to uint64; each draw adds `0x9E3779B97F4A7C15`, applies SplitMix64's xor/multiply mixing, and divides the top 53 bits by 2⁵³. Uniform draws use `a+(b-a)*draw`. Stable ID/pair/shot order and fractional rounding are part of the contract. A finite controlled tape and an isolated Python implementation validate exact draws/casualty ordering without changing Python's actual game RNG. The first 100 golden doubles are checked exactly.

Before editing, 578 pytest and 38 xUnit tests passed and the movement benchmark was saved. `/tmp/rtt-before-milestone2.tar.gz` holds a source checkpoint; `.git` is a read-only empty stub. Implementation followed terrain/visibility → combat/standing orders → fixed tick/events → reference comparisons → existing live renderer. No Python game algorithms or camera controller were edited.

## Architecture and terrain

- `Simulation/Terrain/TerrainMap.cs`: the existing analytic elevation/gradient/forest/movement model plus direct visibility sampling. Compact/Gaussian hills and smooth elliptical forests are immutable battlefield definitions. Footprint terrain uses centre + four corners, column/loose forest multipliers and the existing category profiles. Cohesion loss scales with actual distance travelled; stationary woodland troops recover rather than continually deteriorating.
- `Terrain/Visibility.cs`: exact `(from,to)` cache, shared by intent, acquisition and firing. The 32,768-entry cap clears without changing results. No quantized positions, delayed firing visibility, render raycasts or geometry generation enters authority.
- `Combat/CombatSystem.cs`: reusable arc, obstruction, volley and melee calculations; standing orders; damage/cohesion; bounded pair cooldowns and cleanup. Spatial broad phases and cached formation geometry are reused. The friendly-overlap group is rebuilt only when queried after a phase/pose change.
- `Combat/CombatEvent.cs`: stable sequence/tick/time events and temporary result. Events retain at most 4,096 entries; Godot receives the recent window only on tick changes. Damage and effects never consume separate RNG streams.
- `Core/BattleSimulation.cs` resolves movement and spacing before local strikes, firing, cleanup and morale. Opposing strikes use the same pre-casualty snapshot.
- The frozen Milestone 2 fixtures use the standard infantry weapon profile. The native roster now has full [regiment profiles](../simulation_data/regiment_archetypes.json) and a [field-by-field reference](../simulation_data/regiment_archetypes.md). The combat scenarios are shared inputs for Live Mode, the console runner, and reference tests.

Godot's bridge exports the **same** analytic hill/forest definitions to `BattleFrame.TerrainData`; the existing cached terrain mesh is a presentation approximation of those definitions. Gameplay does not sample a different decorative mesh. High ground changes LOS, slope movement and uphill melee resistance; no new universal high-ground accuracy bonus is added.

## Orders and presentation

Line infantry and grenadiers in Line alternate front and rear ranks on
successful volleys. In a clear lane, each rank fires half of current strength.
The front rank gets the extra soldier when strength is odd. A 240-soldier
battalion fires 120 shots per volley, and a 200-soldier grenadier battalion
fires 100. Reload timing, per-shot accuracy and firing-lane obstruction still
apply. The inspector identifies the last firing rank. The historical Python
fixtures retain their 42% participation rule.

Live infantry fire estimates target exposure from surviving infantry positions
projected across the direction of fire. Each roughly 3 m strip of frontage
contributes up to two ranks of coverage. The first rank supplies 70% of a full
strip's coverage and the second supplies the rest. Empty strips reduce hit
chance even if another strip is crowded. A 35% aimed-fire component lets
marksmen still engage isolated survivors. A full, dressed line is the accuracy
baseline. Rifle and repeating-rifle fire use the same target rule. This changes
the probability of each shot while preserving the number fired and existing
cover modifiers. Regiment-only scenarios approximate exposure from strength
and formation. Artillery resolves its own physical projectiles.

In Loose, the Experimental Rifle Corps uses 50% of its current strength per
volley and the Haudenosaunee War Party uses 40%, rounded down. At full
60-soldier strength they fire 30 and 24 shots respectively in a clear lane.
Girardoni air rifles use individual shot timers.

### Firing positions near obstacles

In live battles, formed infantry can shoot immediately inside their existing
0.65 radian half arc if loaded and otherwise eligible. Marching infantry
still dress their ranks when stopping to engage. Hold keeps the unit in place.
Attack tracks its designated enemy. Advance normally engages at 85% range,
with autonomous preferences set by commander policy. An approach on obstructed
terrain looks for room to form short of the enemy. If turning in place fails,
Attack, Advance and infantry FireAt can shift up to 32 m for a legal formation
with sight, range and a clear firing lane. The original order remains active.
When a house hides the enemy, the approach can use the last known point.
The unit needs renewed sight to fire.

Near buildings, live infantry check five sight lines at the centre and at
20% and 40% of each frontage on either side. Each lane uses the terrain
visibility query. A building masking some lanes reduces ordinary volley
size by the blocked share. For example, four lanes give a fresh line 96
shots before friendly obstruction. Repeating rifles apply the lane factor
to hit probability instead. The inspector reports partial building cover,
fully blocked sight and the last volley lane separately from march status.
This samples formations, so individual soldiers can still differ from the
estimate. Fog range, ridge and forest centre-ray rejections still apply.

Move permits firing under the existing ×.45 accuracy penalty and can disengage
from melee. Reload continues during movement, melee and reformation. Formation
transitions and melee contact prevent firing.

In Godot, choose **Live (C#)** then the scenario selector. Right-click an enemy to attack, ground to move, **H** to hold/fire, **V** to advance. **L/J/K** change supported formations, **.** steps paused authority. Space/speeds/reset and all camera controls are preserved. See [README.md](README.md) for launch commands. The selected-unit inspector shows target, weapon range, reload, visibility, last volley frontage/accuracy, terrain and cohesion. Morale is labelled inactive; live flag bars show strength instead. Damage reduces stable decorative-figure slots without replacing regiment nodes. Authoritative volley/contact/destruction events drive smoke, rings and MELEE labels. Replay seeking and live reset rebuild effects from the appropriate event window.

The six scenarios cover opposing firing lines, uphill attackers/ridge defenders, forest concealment, immediate flank contact, front/rear/clear-flank firing lanes, and twelve combined-arms movement actors with infantry combat. Terrain scenarios use scheduled Red attack orders. The combined scenario's cavalry/artillery are movable/damageable obstacles with outgoing combat explicitly disabled.

## Reference validation

`migration_tools/combat_reference.py` calls current Python terrain, movement, standing-order and combat functions with neutral commanders and frozen morale states. It excludes routing, charges, artillery and army-level AI in **both** implementations. Python game sources and its normal `random.Random` stream are untouched.

Twenty-six probes compare elevation, forests, slopes, LOS/transmission, firing arc/frontage/accuracy, controlled casualties/reload, friendly screens, overlapping lines/targets and front/flank/rear/forest/uphill melee. Six traces cover five live scenarios (30 s; ridge/forest 90 s) and a 70 s mixed-terrain **moving-under-fire + melee** workload. Sampled positions, facing, strength, cohesion, reload, combat states and RNG draw counts are compared at 1e-5 tolerance, with exact repeated C# output. The eleven original movement fixtures are retained. Tests also cover actual timed disengagement, enemy destruction/target cleanup, completion, clock scheduling, invariants at all four benchmark sizes and effect/reset/replay integration.

## Deliberate limits and differences

- Morale remains fixed; no state transitions, routing, rallying, morale penalties, support auras or commander/specialist effects are applied. Cohesion damage/recovery is functional. Standard infantry uses steady melee effectiveness. No temporary morale threshold is invented.
- Only weapon-enabled ordinary infantry deals damage. Cavalry, artillery and the movement skirmisher have no provisional attack model. Infantry can damage them, but these unsupported units do not prolong temporary infantry-annihilation victory. This is a test rule, separate from campaign/proper morale-driven victory.
- Infantry Charge is not ported. Attack seeks a firefight; moving to ground beyond an enemy can initiate normal melee. Artillery projectiles remain replay-only. No enemy army planner or flanking AI is present.
- Explicit hidden targets remain bound; a regiment approaches its last-seen/ordered position. This is a small adaptation around Python perception/shared-army knowledge dependencies, not a full fog-of-war model. Invalid/dead targets are removed.
- Destruction clears combat references. Fresh contact must wait for a scheduled strike.
- Exact RNG parity is claimed only for the **controlled oracle**, not a normal Python battle using MT19937. Neutral frozen-morale engagements are not complete Python battle replays. Different CPUs/math libraries still require tolerance-aware validation.
- Without morale, last survivors can fight for a long time. The seed-17 duel reaches annihilation at 919.7 simulated seconds. There is no campaign or after-action screen in native live mode; completion displays the winning army and Reset remains available.

Validation: **102 xUnit**, **614 pytest**, **39 native combat**, **39 preserved live movement**, **58 camera**, **74 3D viewer** and **60 playback** checks pass. The combat suite runs headlessly and in an actual GPU window, including completion, final-frame display, follow cleanup, reset and small-window controls. All six sampled combat traces have zero observed numeric difference on this host. Headless/GPU timings are in [MIGRATION.md](../MIGRATION.md) and [PERFORMANCE.md](../PERFORMANCE.md). Commands for regenerating fixtures, console exports, tests and JSON/CSV performance runs are in [README.md](README.md). Generated reports stay under ignored `benchmark-results/`; no profiler dumps are source assets.

## Austrian Girardoni Jägers

The Austrian skirmisher unit takes its inspiration from the Girardoni repeating
air rifle supplied to the Austrian army. The fire and reload timings below
are game balance values. [Museum collection](https://www.nramuseum.org/guns/the-galleries/a-prospering-new-republic-1780-to-1860/case-8-romance-of-the-long-rifle/girardoni-air-rifle-as-used-by-lewis-and-clark.aspx)

| Game stat | Austrian Girardoni Jägers | Standard infantry |
| --- | ---: | ---: |
| Nominal range | 115 m | 155 m |
| Base firing interval | 2 s per loaded rifle | 12 s between volleys |
| Magazine | 20 shots per rifle | — |
| Base reload after the last round | 40 s | — |
| Base accuracy multiplier | 1.65 | 1.0 |

The 60-man detachment fights in skirmish formation. Each soldier has an
independent magazine and shot timer. Under continuous fire at the base rate,
three rifles fire every 0.1 s, with up to 1,200 shots before the first
magazines finish reloading. Each rifle starts its 40 s reload as soon as it
fires its twentieth shot. Changing orders preserves loaded rounds and reload
progress.

The engine shares range, firing-lane and line-of-sight checks at regiment
level and rolls individual shot outcomes in a batch. Each round uses the
common infantry hit calculation, including the rifle's accuracy multiplier.
Friendly formations partly blocking the firing lane reduce the effective
chance to hit. Direct morale shock is spread across the staggered shots.
Muzzle effects are grouped. The individual clocks are independent of the
rendered soldier models.

Autonomous Jägers avoid closing on a target with an empty magazine and can
use the usual limited skirmisher withdrawal when pressed. Their poor melee
performance and short reach make unsupported positions risky.
Nearby visible enemy strength can also erode morale without an attack.
In default conditions, more than 1.6 times the local friendly strength
within the 160 m threat radius costs an unsupported unit 0.35 morale per
second. Effective friendly regiments within 130 m contribute to local support.

Filter for **Austria** or **Infantry** in Custom Battle, or load **Austrian
Girardoni Jägers — Firing Drill** in Live Mode. Select the Jägers to see the
total rounds loaded and the number of rifles reloading.

## Company fire

Custom Battle and campaign armies use **Independent companies / squadrons**
by default. Line infantry and grenadiers in Line form around buildings and fire in four
groups with separate reloads. Against infantry, engaged companies close
locally while other companies can still fire through safe lanes. Load
**Company Farmhouse** for placement or **Company Wing Contact** for melee.
In **Company Square**, each face covers 90° and fires up to 20 shots from
60 soldiers. Revolutionary Line faces fire up to 19 from 55 and grenadier faces up to 17 from 50. A closed perimeter
removes flank and rear bonuses. All four faces must be formed, have
at least one rank's worth of soldiers (20, 19 or 17) and have no adjacent
empty files. A breach disables bracing until the perimeter closes again.
Ordinary morale, cohesion and speed checks still apply. Column waits for
every surviving company's reload before firing a shared volley.
In Line and Square, cohesion belongs to each company. Its own cohesion affects
accuracy, its contribution in melee and its readiness to brace. Local hits
and movement costs disrupt the affected companies. Unengaged companies can
recover even while another company fights. Morale and routing remain shared.
The battalion's cohesion is the mean weighted by survivors.
Cavalry squadrons use local contact and cohesion in Line. Only engaged
squadrons contribute their share to sustained melee. Riders use the
existing charge controller and one impact per regiment. The cavalry
contact test uses occupied fronts and keeps the ordinary disengagement
margin. It does not use infantry wrapping or independent volleys.
See the [company rules and test history](../docs/wiki/company-trial.md)
for geometry, firing, melee, limitations and test commands.
