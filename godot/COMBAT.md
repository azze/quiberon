# Native combat

**Individual exchanges** are the default in campaign, custom battles, the
matchup lab and named live scenarios. [The resolver](Simulation/Movement/FlexibleMarch.Exchanges.cs)
uses the same moving models even when independent companies are disabled.
Grouped exchanges change the timing and correlation of rolls on these pairs.
Older recipes requesting `pulse` load with individual exchanges.

Nearby formations are candidates. A front normally requires reachable soldiers
within 6 m, with an 8 m retention radius. An active cavalry charge uses
individual enemy positions for obstacle checks and continues until a rider
has a clear path to a model within strike reach. This includes loose infantry
and gunners. A formation boundary or the retention radius alone cannot spend a charge.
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

### Opposed duels

When two models target one another they share a timer and one random draw.
Each combatant has a current skill of at least 1. Start with the archetype's
[`meleeSkill`](../simulation_data/regiment_archetypes.md#melee-charges-and-pursuit)
and add the following points. Company values apply where there is an
independent front. [DuelRules.cs](Simulation/Combat/DuelRules.cs) supplies
both gameplay and the F4 inspector.

| Condition | Points |
|---|---|
| Cohesion ≥90 / ≥70 / ≥50 / ≥30 / lower | +1 / 0 / −1 / −2 / −3 |
| Fatigue <25 / <50 / <75 / higher | 0 / −1 / −2 / −3 |
| Steady / shaken / wavering / routing / rallying | 0 / −1 / −3 / −6 / −4 when morale is enabled |
| Facing away from this opponent by ≥60° / ≥2.3 radians (about 132°) | −2 / −4, except intact squares |
| One / two / three attackers actually in striking range and assigned | 0 / −0.5 / −1 |
| Terrain | Woodland points plus −1 uphill and +2 for appropriate frontal defences |
| Commander | Applicable historical, defensive, frontal and pursuit traits combined, limited to −1 through +3 |
| Pursuing a routing target while unbroken | Round five times the archetype's pursuit modifier above 1, limited to −1 through +2 |

Opening surprise uses the initial company or regiment facing. It fades linearly
over three seconds. Use the worse of that penalty and the current individual
angle. Changing opponents keeps the clock running until the soldier spends
more than 1.5 s out of contact. Uphill uses the enemy centre relative to the
company or regiment, with more than 10% grade over a minimum 10 m baseline.
Woodland points reach full value at 40% cover and round to whole points.

```text
A kills B = clamp(6% + (skill A − skill B) × 0.5 percentage points, 1%, 20%)
B kills A = clamp(6% + (skill B − skill A) × 0.5 percentage points, 1%, 20%)
```

For skills 12 and 10 the first 7% of rolls kill B, the next 5% kill A
and the other 88% kill neither. A pair cannot kill each other on that draw.
A fighter targeting somebody else cannot reply. These one-way attacks use
only the first probability and their own timers. Every attacker uses the same
formula, regardless of reservation order. Several opponents can still land
hits on the same tick. All fronts roll before removal, with credit for the
first lethal hit in deterministic front order. Counters count both attack
opportunities in a mutual duel. Head count affects available opponents and
morale. Category still governs reach and movement. Shock is separate from
the chance of killing a fighter. The initial charge uses its own impact rules.

Each new individual timer draws 10–30 ticks (1–3 seconds, mean 2 seconds)
for both mutual duels and one-way attacks. Fatigue reduces the fighter's
skill while leaving the timing of both sides unchanged. The optional grouped mode resolves
every 20 ticks using the same odds with a shared random offset per company
pair in each direction. The default uses individual exchanges.

A fighting remnant at 20% strength or below samples effective models within
10 m of its latest contact every 0.5 s. If outnumbered, it loses
`clamp(2 × (hostile / max(1, friendly) − 1), 0, 4)` morale per second
in place of ordinary outnumbering pressure. Positive isolation pressure
suspends support auras. Stationary fighting troops cannot use idle formation
recovery. There is no forced kill or surrender timer.
See [balance trials and replay inspection](../docs/wiki/duels.md).

**Mounted melee.** Cavalry approaches under the gait, fatigue and
charge controller. Even when a charge is unavailable, riders can enter
empty space in the designated enemy's formation. Within 9 m they close
directly on the nearest model along a clear, dry path at the current gait.
Reaching strike distance starts melee without granting an impact.
Incidental contact with other formed enemies still requires formation
contact and a clear model pair within 6 m. Dispersed riders, gun crews
and incoming charges use the models directly. A fight can
remain registered out to 8 m without triggering an impact in that gap. Only a regiment
committed to an Attack, Charge or Advance in Melee can send squadrons
forward. Riders turn up to 0.11 radians per tick. Within 6 m of their
approach point or an enemy, they normally walk up to 0.28 m per tick.
When the target moves away, a clear file can accelerate by 0.2 m/s per
tick up to a 5.5 m/s trot. In open space riders can trot and turn in
arcs. For up to 3.5 s after impact they can also carry forward their own
remaining charge speed, braking by at least 0.6 m/s per tick above a
trot. Tight bends, short approaches and physical resistance can slow
them sooner. Only a straight, unspent run can produce an impact roll.
When attacking the
end of a line, centre squadrons choose sections first, leaving the wings
room to come around them. Assaulting horses check their paths against
steps already taken in their regiment and the starts of horses still to move.
Local clearance is 1.35 m within the regiment and 1.65 m or 2.2 m against
enemy infantry or riders. These steering distances are soft when both sides
move. A mounted Hold can counter an attack locally and return to its posts.
When the direct step is blocked outside strike reach, a rider tries two
diagonal steps, then two lateral steps, favouring the outside shoulder
when approaching an individual opponent. Two consecutive blocked steps
allow a short local detour, up to six 0.16 m side or backing steps.
Every step rechecks clearance. A reachable target cancels the detour.
The shared opening search also penalizes a congested first 2 m.
Each attempt uses the same terrain and spacing checks. Only one step can
succeed. Separation corrections respect the close combat walk limit.
Columns continue to feed riders along their own axis.
Recoil, reformation and pursuit interrupt ordinary mounted exchanges.
The existing initial impact is
separate and cannot be refreshed by another squadron arriving. Detailed
3D models use the simulated positions and headings for both sides.

**Cavalry wings after impact.** When a cavalry line charges with more
than 0.1 momentum, project the living defenders onto the incoming direction
and its perpendicular. For a target up to 36 m deep, a rider already moving
forward can round a flank if both the rider and the squadron centre are
outside that edge. The rider needs at least the normal clearance plus 1 m,
a clear path and no straight impact run left. Files more than 36 m outside
the edge or behind the far end stay with ordinary local steering.

The two wings take turns reserving side and rear openings every 0.9 s.
An actual opponent in reach takes priority. Riders keep their original side
between reviews, carrying forward past the flank before turning in. A bend
in open space does not itself trigger the 6 m slowdown. The approach follows
the target's position for up to 18 s. Waiting files aim for staggered points
around the far edge. Blocked routes, contact with a reserve within 6 m,
disengagement and pursuit release affected riders to ordinary movement.
All steps still check obstacles and spacing. Turning the corner gives no
new charge roll or special melee bonus. The F4 motion readout can show
**Rounding flank** and **Holding flank** during this approach.

**Mixed cavalry fights.** A dispersed squadron retains membership, cohesion
and an enclosing rectangle for spatial queries. Empty stretches of this
rectangle no longer obstruct movement or impose friendly overlap penalties.
Individual spacing, terrain, obstacles and friendly push-out still apply.
The order sets the preferred enemy. Attacking riders in Line can also use
openings on other engaged fronts. Secondary openings cost an extra 25 in
the squared-distance score. Local assignments leave the player's order
intact. Crossing routes, column file movement and a holding defender's
limited counter-movement retain their own rules. A completed targeted
attack orders the line to hold and regroup. Disengage instead takes the
survivors to the requested point. Both preserve surviving rider identities
and squadron membership.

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
in each file. Leaders step first. A following rider checks relative motion
throughout the tick with 2.1 m nose-to-tail and 1.35 m lateral clearance.
Combat rolls retain stable model order. An obstacle, recoil, pursuit,
loss of contact or cancelling the attack ends the run. No extra charge
movement on a crossing. Later hits count towards the original charge's
losses and success threshold. Gunners are eligible through their own positions.

**[Passing through a line](Simulation/Movement/FlexibleMarch.Breakthrough.cs).**
After a real charge impact, infantry companies and cavalry squadrons in
line can exploit interior gaps in another battalion's infantry line.
This applies in campaign, custom battles and the testing ground. The
direction of attack must be within about 49° of the original front or
rear. End-on attacks use ordinary wrapping. Recoil, pursuit, crossings,
columns and squares retain their own movement rules.

For 15 s after impact, check the positions of living defenders every
0.4 s. Project both ranks across the original front in 25 cm bins.
An opening between two posts must persist across two consecutive checks.
Both posts must be within 4 m of the front and within 3 m of each other
in depth. Leave 1.05 m clearance per side on foot or 1.65 m mounted,
plus 40 cm against steady shoulders with both companies at 70 cohesion
or better, otherwise 5 cm. A hole in just the front rank is insufficient.

The attack needs at least 0.1 impact momentum, less than 85 fatigue,
and 30 cohesion in both the regiment and the entering company. Require
two attackers within 7 m of depth and 4 m laterally. Assign nearby,
forward-facing attackers to up to four lanes per opening per review.
Riders first finish their original impact run. Committed individuals
have up to 6 s, within ordinary movement budgets and collision checks.
Four blocked steps cancel the attempt with a 2 s retry delay. A free
defender may close the gap. A wavering or low-cohesion defender under
pressure from two enemies may briefly give ground.

After reaching the exit, each attacker drops the old approach target.
Keep reachable duels and check for local opponents every tick. Every
0.4 s, attackers without a duel share a search for free fighting positions
up to 36 m away along the far face of the same regiment. Candidate posts
must be at least 1 m beyond the original centre plane and face out from
the line. Prefer room to the side of the exit and reserve space so
adjacent fighters can spread out. If all posts are occupied, wait on
that side and retry. Ordinary strike distances and exchange limits still
apply. Each attacker can only pass once per assault. A new move order or
pursuit releases these assignments.

The historical `breakthrough` charge event denotes formation disruption.
Only a model reaching its far-side exit triggers `line_pierced` (once
per assault). This grants no extra impact, damage roll or morale shock.
Battle reports count `passageAttempts`, `filesThrough` (individuals)
and `linesPierced` (assaults). See the [controlled trials](../docs/wiki/melee-roadmap.md#physical-breakthroughs).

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

**Infantry following a rout.** When a battalion already engaged under
a bayonet charge order breaks its target, line or loose infantry can
chase from their present positions on the next 0.1 s tick. The local
chase requires at least 25 cohesion and less than 85 fatigue (the shared
pursuit thresholds). Soldiers follow nearby fugitives at their individual
walking speed, subject to terrain, fatigue and collision checks. Those
without an opponent move towards the retreating group. Fugitives can
escape between individual pursuers where the company footprint overlaps
their retreat. The movement display reads **pursuing**.

Ordinary exchanges continue between models still within reach, with
existing timers and reduced fighting power for fleeing soldiers. These
losses count as melee. Continued contact cannot trigger another charge.
A new order, loss of local contact, rally, escape, crossing or insufficient
cohesion or stamina ends local steering. The underlying order then
governs movement. Holding and firing alone never initiate this chase.
Columns and squares keep their existing formation behaviour.
See [infantry pursuit tests](Simulation.Tests/InfantryPursuitTests.cs).

**Mounted pursuit.** Riders and fleeing infantry or cavalry with live soldier
positions use the same strike reservations, reach, obstacle checks, casualty
identities and simultaneous resolution as local melee. A rider must still
be in reach when the strike falls due. Resistance also requires a real
opponent. Mounted pursuit and resistance use the same [duel odds](#opposed-duels)
and timing, with a [pursuit casualty ceiling](MORALE_CAVALRY.md).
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

In Line, the Experimental Rifle Corps alternates ranks. In Loose, it uses 50% of its current strength per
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

For **Attack** in an independent infantry or grenadier Line, a formed
company with a valid shot can fire from its current post. When closing,
the preferred line is at 95% of weapon range (147.25 m for a 155 m musket).
The nearby search projects the four company centres onto each prospective
line and checks range, arc, terrain and screening against the designated
target or its live sections. It prefers more usable companies, retaining
the earlier post on ties. The search stops at full coverage or after
16 legal candidates from the first usable one. A completely screened line
waits and retries after two simulated seconds. FireAt does not request this
approach. The projection assumes a straight line. Actual fire always checks
each company's real position, facing, readiness and sister-company screens.
Ready companies may shoot while others finish dressing.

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

The 60-man detachment starts in Loose and can form Line or Column. Each soldier has an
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
