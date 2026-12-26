# Independent companies and squadrons

[Wiki home](README.md) · [Combat rules](../../godot/COMBAT.md) · [Movement](../../godot/LIVE_SIMULATION.md)

## Play the demonstration

In **Custom Battle**, select **Company Farmhouse**, click **Load preset**,
deploy and start. Blue already has a move order to the farmhouse at (200, 180).
Select Blue to see the four destination outlines, then watch the two wings
form and engage Red. Red has orders to hold. Both sides use ordinary standing
orders with army AI off. Try a second move onto open ground to close the gap.

Both armies use independent groups by default in Custom Battle and every
campaign mission, including encounters prepared in older saves. Line
infantry and grenadiers can use **Advance by Fire** in Line. Cavalry
uses squadrons and keeps its gait controls. Light infantry, militia,
Scythemen, guns and transports retain their own movement rules.

For [line infantry company staff](../../godot/SANDBOX.md#line-infantry-company-staff),
zoom in on a company in Line. The [slot rules](../../godot/Simulation/Movement/FlexibleMarch.Officers.cs)
assign posts by soldier identity. The live bridge passes them in `march_posts`
to both views. [CompanyOfficerTests](../../godot/Simulation.Tests/CompanyOfficerTests.cs)
checks facing, placement and survival through formation changes.

The [battalion HQ and colours](../../godot/SANDBOX.md#battalion-hq-and-colours)
follow their parent companies through the same movement and casualty system.

![Commonwealth standards, pike guards and mounted headquarters in Line](company-officers.png)

French Royal, Prussian and Russian grenadiers use the same posts, with
one fifer per company. The fifer wears an ivory sash and carries a
transverse fife.

![French Royal Grenadier fifer behind the ranks](grenadier-fifer.png)

British Riflemen and Austrian Girardoni Jägers use a single company with
a bugler. Switch between Loose (K), Line (L) and Column (J) to see the
same six staff take their positions.

![Girardoni bugler in Line](rifle-bugler.png)

Custom Battle saves the **Independent companies / squadrons** checkbox as
`independent_companies`. An omitted key defaults to on. An explicit false
keeps shared combat, and disabling **Company and squadron movement** also
disables independent groups. Native standalone scenarios still require
both `independentCompanies` and `battalionCompanies` for controlled comparisons.
The matchup and Scythemen test grounds use the live defaults.

| Unit | Strength per company or squadron | Line spacing between centres |
|---|---:|---:|
| Standard infantry, Commonwealth Regulars, Prussian and Russian Musketeers | 60 | 23 m |
| Revolutionary Line Infantry | 55 | 23 m |
| Royal, Prussian and Russian grenadiers | 50 | 19.2 m |
| Uhlans and Cossacks | 20 | 18 m |
| Standard cavalry | 24 | 18 m |
| National Cavalry and Cuirassiers | 25 | 19 m |

All have four persistent groups. In Column the combat footprint is shared.
Grenadiers have 25 shots per full company Line volley and 17 files per
Square face. They support Advance by Fire. Mounted units retain two ranks
in Line and four files in Column, with one gait, charge and fatigue state.
The inspector labels them as squadrons. The existing infantry company data
structure stores their positions, casualties, local cohesion and contacts.
[Squadron tests](../../godot/Simulation.Tests/IndependentSquadronTests.cs)
cover membership, split orders, crossings, firing restrictions and impact.

## Progress and next experiments

One battalion keeps its orders, commander, AI, morale and campaign identity.
The four companies keep their membership throughout a battle. Update this
checklist as each experiment lands.

### 1. Independent geometry — trial playable

- [x] Persistent A–D membership, strength, positions and company footprints.
- [x] Adapt the line around buildings. Route each company to its slots, preview
  the destinations in both views and close up on an open-ground order.
- [x] Permit small independent facing changes beside obstacles in Phase 4A.
- [ ] Test dense villages, repeated redirects and halted companies in transit.
  Deployment still requires a single legal footprint.

[Placement](../../godot/Simulation/Movement/FlexibleMarch.Independent.cs)
first tries the standard line. If it cannot fit, each group tests a rectangle
as wide as its centre spacing and 3 m deep (5.6 m for cavalry) up to 30 m to either side and 16 m back, in 2 m steps. The solver
preserves company order and minimizes the sum of squared lateral displacement
plus four times squared setback. The existing pathfinder checks each route.
The anchor may lie inside a building when all four companies fit outside it.
Water and named crossings retain their movement checks.

### 2. Independent fire — trial playable

- [x] Separate rank, reload, target, firing effects and readiness per company.
- [x] Different free-fire targets, explicit target priority, friendly screening,
  local losses in company duels, and shared morale shock accounting.
- [ ] Review mixed opponents and balance. Incoming ordinary battalion volleys
  still use the existing battalion loss distribution. Some cover checks, command abilities
  and some AI visibility decisions still use the battalion centre.
- [ ] Compare staggered fire against synchronized fire over several seeds.

[Company firing](../../godot/Simulation/Combat/CombatSystem.Companies.cs)
samples three lanes per company. A company must settle at its slots and face
the ordered direction. Full strength gives 30 shots per alternating rank.
A screened company retains its load. The battalion HUD reports the earliest
reload in Line and Square. Column waits for the slowest reload, then uses
shared fire. The inspector lists each company's strength, readiness, last
shot count and target. Volley metrics count one firing tick per battalion.
Each participating company emits its own visual event.

### 3. Local melee — trial playable

See the [melee overhaul roadmap](melee-roadmap.md) for the angled charge baseline, current results and remaining experiments.
Campaign, Custom Battle, the 1v1 Matchup Lab and Unit Testing Ground use
[individual exchanges](../../godot/COMBAT.md) by default. Grouped timing
is available for comparison with the same model reach rules.

- [x] Detect reachable infantry at individual soldiers. Commit only the
  companies in contact. Keep safe firing lanes and explicit targets.
- [x] Assign distinct charge destinations, preserve survivor identities,
  check withdrawal and verify the line dresses again after separation.
- [x] Compare frontal, offset, flank, mixed infantry, two attackers and farm fights.
- [ ] Tune flank pressure and measure reform times across terrain and crowding.
  The withdrawal test allows 45 seconds for separation and recovery.

Load **Company Wing Contact** in Custom Battle and start with the preset orders.
Select Blue. Watch the inspector for **Melee #1** while free companies engage
the supporting line. The inspector shows the first local opponent in stable
pair order when a company faces several enemies.

[Contact detection](../../godot/Simulation/Movement/FlexibleMarch.Melee.cs)
requires a clear path between soldiers within 6 m, retaining contact to 8 m
for an existing pair. See [local defence](melee-roadmap.md#local-defence)
for movement limits. Foot strikes require 1.65 m of reach. Bayonet impacts
draw from exposed soldiers. Withdraw and Disengage interrupt closing.
Unengaged, formed companies may fire through clear lanes, excluding engaged
enemy companies. An explicit attack restricts fire to the designated enemy.

[Combat resolution](../../godot/Simulation/Combat/CombatSystem.CompanyMelee.cs)
reserves occupied companies for fighting. Initial bayonet impact uses their
share of surviving strength, split between opponents on that frontage.
Sustained exchanges resolve at the individual level.
Morale, routing, charge cooldown and command stay with the battalion.
Phase 4D adds local cohesion to the companies on each front.
Cavalry and artillery contact still suppresses the whole line.

A charge approaches a formed line by its occupied company positions. On
a flank approach to an infantry Line, the middle companies aim at the
last occupied file, closing the centre gap according to their own surviving
rank widths. The outside companies turn inward along the sides. Losses on
either side refresh the approach before local contact, even if the enemy
centre has hardly moved. The wings can still engage first when closer. Two
nearby battalions charging the same broad face offset their approaches by
46 m each. This simple rule can still crowd three or more attackers.
Movement keeps terrain checks and falls back to the line placement solver
for obstructed slots. Company rectangles remain approximate in a moving scrum.

Once an independent infantry Line charging infantry enters local contact,
[assault movement](../../godot/Simulation/Movement/FlexibleMarch.Assault.cs)
takes over. The order target survives other contacts. Every second each
company scores both sides of four occupied sections along the original
defending axis. Distance, turning, width, nearby friendly claims and the
previous assignment influence the choice. Two stalled reviews penalize the
old assignment. A full section places reinforcements farther back. If a
straight approach is obstructed, the marcher can use its existing route.
The infantry line plan tolerates up to 1.5 s of lost contact. Crossings keep
their existing routes. In all native battles, [phase 4](melee-roadmap.md#phase-4-measurements)
extends local exchanges to squadrons, holding squares and compact columns.

A soldier or rider searches the existing 3 m grid out to 6 m, preferring nearby
reachable opponents ahead with free space. Unassigned attackers can then
search to 18 m. Pursuit uses 24 m. Each opponent admits up to three approach claims. Nearby fighters get first
choice within their unit. [Defensive movement and strike reach](../../godot/COMBAT.md)
have separate limits. Other soldiers follow their files. Recheck
living identities, range and obstructions every tick. Unassigned soldiers
retry every 3–7 ticks. Steps use the ordinary movement budget and tick-start
positions, then friendly spacing resolves. The selected enemy's rectangle
gives way to individual spacing checks. Other enemies still block normally.

If the ordered target is destroyed or leaves, the line holds and reforms at
its current centre. It cannot inherit a charge against the next visible enemy.
A new order or rout takes priority. A morale-only replan leaves a holding
defender's posts in place.

#### Controlled comparison

Seeds 17–20, 120 s limit, fire disabled, Blue charges, Red holds. Ordinary
battalion subdivision was on in both runs. Only the independent trial switch
changed. The figures are mean Blue / Red losses and Blue wins out of four.
All other outcomes reached the time limit. These runs compare the entire
trial with the shared battalion model, including approach movement.

| Fight | Shared losses | Trial losses | Shared wins | Trial wins |
|---|---:|---:|---:|---:|
| Frontal | 59.25 / 84 | 63.5 / 88 | 1 | 4 |
| Offset | 0 / 7.5 | 55 / 97.75 | 0 | 4 |
| Flank | 12.25 / 64.5 | 3.75 / 89.75 | 3 | 4 |
| Scythemen attacking | 30 / 130.5 | 40.75 / 117.25 | 4 | 4 |
| Two attackers | 0 / 14.75 | 26.75 / 84.25 | 0 | 4 |
| Farm building | 60.25 / 79.25 | 72 / 72.75 | 1 | 0 |

Blue started at (300,300), Red at (345,300). Offset moves Red to y=365.
Flank moves Blue to x=254 and faces Red at π/2. Two attackers use y=250
and 350. The farm adds a 17 × 12 m building at (324,300). The offset and
two-attacker cases recovered sustained contact. Flank losses are very
one-sided. Farm fights continued trading losses through the cutoff.
These small melee-only samples do not establish overall battle balance.

### 4A. Independent geometry — trial playable

- [x] Check traffic, congestion, enemy blocking, charge contact and firing
  lanes against occupied company spans. Keep a conservative battalion
  envelope for finding nearby units. A destroyed company leaves a gap.
- [x] Try a 16° turn either way when a straight company cannot fit.
  The solver charges six cost points for turning. A new open-ground order
  straightens the line. The 2D and 3D previews follow the slot angles.
- [x] Sample forest and slope at the centre and corners of each company.
  Local movement accounts for road shelter and rain. Company volleys use the
  firing and targeted sections for woodland effects, and the target section
  for fields, hedges and directional earthworks.

On ordinary marches the leaders ease toward the slowest company's pace
between 6 and 12 m ahead of the rear company along the march direction.
This never requires waiting for a blocked soldier. Keep Formation uses the
slowest pace from the start. Charges and designated crossing routes skip
the gradual slowdown. Since Phase 4D, terrain disruption affects the
company moving through the difficult ground.
A company still has a rectangular envelope, so a curved file can enclose
empty ground. Deployment, strategic target selection, ordinary incoming
battalion volleys and some route checks retain battalion geometry.

#### Phase 4A movement comparison

Independent trial before and after 4A, fixed orders, fire held, 0.1 s steps,
180 s cutoff. Each row is a single deterministic check. All arrived.

| Movement | Before (s) | After (s) |
|---|---:|---:|
| Open 120 m | 67.2 | 67.2 |
| Split at 16 m farmhouse | 67.5 | 67.5 |
| House corner | 67.2 | 67.2 |
| Redirect past farmhouse at 45 s | 96.6 | 96.6 |
| Column through missing company, friendly or enemy | 63.3 | 63.3 |
| Through friendly line | 86.7 | 86.7 |
| Forest on one wing | 74.1 | 99.2 |

The sum of congestion fraction × timestep fell from 2.86 to 0 through
the friendly gap and 3.85 to 1.36 through a friendly line. This measures
overlap exposure, not seconds saved. The shared marcher already used
soldier-level pushes. Woodland now exposes slow files that had previously
travelled at the battalion average. Peak front-to-back separation in that
test was 12 m. No conclusion about general pathfinding speed or bridge
deadlocks follows from these checks.

### 4B. Independent crossings — trial playable

- [x] Route Line and Column companies through different openings on one
  river. Preserve explicit crossing orders and the files already on a deck.
- [x] Test narrow lanes, loss of a leading company, reversals, a blocked
  bridge exit and a timed change from Column to a split Line beside a barn.
- [x] Allow a formed company in Line to fire from the far bank while other
  companies are still crossing. Show the approach and number crossing per
  company in the Line inspector.

Load **Company River Crossing** in Custom Battle and start deployment
without changing Blue's orders. Select Blue and watch the inspector around
74 s. The [preset](../../scenarios/presets/company_river_crossing.json)
has a 9 m bridge, a 38 m ford and a cottage on the far bank. Try changing
Blue's destination while both crossings are occupied.

The [planner](../../godot/Simulation/Movement/FlexibleMarch.CompanyCrossings.cs)
prefers a dry route where possible. Otherwise it ranks legal lanes by
approach, crossing and departure distance, adding a cost equivalent to
24 m per company already assigned to the lane. Line also favours keeping
the wings in lateral order. A named `ViaCrossing` limits the candidates.
The three-file paths need 1.35 m clearance on each side of the centre
and lane centres are 3.2 m apart. They normally line up 9 m before entry
and continue 12 m beyond the exit. A blocked exit can use a 2 m clear
stretch before turning. Speed and cohesion costs follow each soldier's
crossing. The battalion keeps one order and reports average cohesion.

On a redirect, soldiers already across can head directly to their new
slots. Soldiers on a deck keep their actual lateral position until the
exit, including when ordered back. The planner can fall back to a
shared crossing or individual paths if it cannot fit all the companies.
Multiple rivers still require separate orders. This test does not cover
army-level coordination or guarantee that contested bridges stay clear.

#### Phase 4B movement comparison

Single deterministic marches, 240 infantry, 0.1 s steps, from (300,325)
to (500,325) across a 42 m river at x=400. Times include re-forming.
Redirects at 66 s went to (510,330) or back to (300,320).

| Movement | 4A (s) | 4B (s) |
|---|---:|---:|
| 5 m bridge | 139.4 | 139.4 |
| 13 m bridge | 121.3 | 119.6 |
| 60 m ford | 160.4 | 160.4 |
| Bridge and ford, automatic | 177.3 | 157.2 |
| Bridge and ford, ford specified | 171.4 | 171.4 |
| Redirect on bridge | 194.6 | 121.3 |
| Reverse on bridge | 169.4 | 135.5 |
| House beyond exit | 118.7 | 119.9 |

Both versions arrived in every case. The automatic order now used both
sites. The house cost 1.2 s more while keeping shared company paths
instead of switching to individual routes. These are simulated travel
times. They do not measure CPU performance.

### 4C. Square and Column — trial playable

- [x] Give each side of Square its own outward fire, reload and contact.
- [x] Require a closed perimeter for all-around defence. Report the
  perimeter and any gaps in the inspector.
- [x] Keep Column compact and preserve reloads across formation changes.

Load [Company Square](../../scenarios/presets/company_square.json) and
select Blue. Red holds the centre and marches two wings around the sides.
Watch A, B and D engage while C keeps its load. Try **J** for Column,
**L** for Line or **M** to form Square again.

Each company faces outwards from the battalion centre. At full strength
it occupies 20 files, three ranks deep. The centre of each face sits
8.74 m from the anchor so the rear ranks meet at the corners. The
26 × 26 m planning footprint still reserves room to manoeuvre.
Each company covers a 90° sector measured from the anchor. Range, sight,
screening and fire effects use the company's own position. One third of
its strength rounded up can fire through a clear lane, up to 20 shots at
full strength. Square preserves the next alternating Line rank. The
nominal range rings illustrate sectors and do not test local obstructions.

The [perimeter check](../../godot/Simulation/Movement/FlexibleMarch.Independent.cs)
counts occupied files across all ranks. Each face must settle, have at least
20 survivors and have no two neighbouring files empty. A soldier behind
a casualty covers that file. A single breach removes all-around protection.
Closing up after a move can restore it. **Hold** during a march requests
re-formation on the spot if dry ground allows it.

When closed, every approach counts as frontal for melee, charges, relevant
commander effects and cavalry opportunity scoring. Ordinary speed, morale
and cohesion requirements still govern bracing. A broken square cannot
brace and uses normal flank and rear exposure. An unengaged face can
still fire if it is formed. Column retains its single compact footprint
and shared volley. Its companies can still use the 4B crossing routes.
AI evaluates the perimeter but does not yet choose when to form Square.

#### Controlled first cavalry impacts

Ten seeds (1–10) per orientation, with and without the independent trial.
One standard cavalry regiment charged from 90 m against a steady, stationary
240-person square holding fire. The table shows mean infantry casualties
on first impact only. All 60 charges reached contact.

| Approach | Shared battalion | Closed trial square |
|---|---:|---:|
| Front | 2.1 | 2.1 |
| Side | 26.6 | 2.1 |
| Rear | 33.9 | 2.1 |

All 30 charges against the intact trial square recoiled. The shared model
produced recoil only from the front. This isolates the directional effect.
It does not establish balance against sustained fire or multiple attackers.

### 4D. Company cohesion — trial playable

- [x] Track cohesion for A–D through movement, combat, casualties and
  formation changes. Keep morale, rallying and routing at battalion level.
- [x] Use local cohesion for volley accuracy, melee power and bracing.
- [x] Show company values in the live inspector and compare the four presets.

Load **Company Wing Contact**. Select Blue and watch the four percentages
as Red approaches. For the movement case, use **Company River Crossing**
and compare the inspector rows while the two routes are in use. The Line
and Square inspector shows each company's strength, cohesion, readiness
and last shots. Column still displays one combat group. Changing formation
preserves each company's cohesion and applies the usual six-point cost.

The [battalion](../../godot/Simulation/Units/Regiment.cs) starts every
company at its scenario cohesion. For orders, AI, status and rally checks,
it reports the mean weighted by each company's surviving strength. A lost
company has no weight. All changes are clamped to 0–100 per company.

- Line movement charges terrain cost by actual distance travelled in
  each company. Crossing costs use each soldier's crossing. Friendly
  congestion uses the fraction of each company footprint overlapped in
  Line and Square. Speed and the battalion congestion indicator still use
  the existing shared movement rules.
- Company volleys, physical soldier hits and contact losses identify
  their victims. The existing cohesion cost is distributed by each
  company's share of the hit, with four times the effect when a single
  company takes it all. This factor follows the number of groups, independent of their size.
  Morale shock and casualties are recorded once per battalion hit.
  Broad effects without a known victim, including ordinary shared
  volleys and blast damage, apply the same cohesion change to all.
- Fire uses the shooting company's cohesion, including the cohesion
  checks for Steady Volley, Sharpshooter and Rolling Volley. Local melee
  uses the participating companies, weighted by the strength they can
  commit to that opponent. Cavalry preparation and impact disruption
  use the nearest living company centre as an approximation. A physically
  closed Square can have a weak face. The **Closed** label refers to
  geometry, not readiness against every charge.
- Trial recovery runs once after combat. A settled company recovers
  0.65 points/s and a moving or forming company 0.1 points/s before
  commander modifiers. Firing, local melee and disruption pause recovery
  on the affected wing. Shared melee, charging and timed formation
  changes interrupt it across the battalion. Routing costs 1 point/s
  everywhere. Rallying retains the existing shared recovery rules.

#### Phase 4D comparison

Run each preset with combat seeds 1–5, unchanged placements and commander
assignments. Stop at the battle result or tick 1,800 (180 s). The table
gives means for 4C → 4D. Cohesion is Blue's final battalion reading.

| Preset | Blue casualties | Red casualties | Blue cohesion | Blue routs in five runs |
|---|---:|---:|---:|---:|
| Company Farmhouse | 88.0 → 87.4 | 69.6 → 67.8 | 96.43 → 96.81 | 0 → 0 |
| Company Wing Contact | 71.4 → 72.4 | 36.0 → 36.0 | 68.20 → 57.35 | 5 → 5 |
| Company River Crossing | 58.6 → 58.8 | 18.2 → 14.8 | 98.53 → 84.65 | 0 → 0 |
| Company Square | 98.2 → 98.0 | 20.2 → 18.8 | 75.39 → 70.03 | 5 → 5 |

With seed 1 at 45 s, Blue in Wing Contact had 100, 55.3, 100 and 49.5
cohesion from A to D. The 191 survivors averaged 82.15. The largest
change was the drop in cohesion after river crossings. The previous
movement and end-of-tick passes could both restore cohesion. Test longer
engagements and repeated crossings before wider rollout. These short
comparisons do not establish win rates.

### 5. Validation and rollout — initial comparison complete

- [x] Compare enabled and disabled runs on identical seeds, including open
  ground, campaign maps and 12/24/36/60 regiment workloads. Record casualties,
  stalls, average and p95 tick times and rendering cost.
- [x] Reproduce and fix soldiers failing to reform on a wooded slope.
- [ ] Check longer engagements, AI and explicit redirects on mixed terrain.
  Compare the time to first shot and the new sight lines during balance testing.
- [x] Extend the opt-in trial to grenadiers and cavalry squadrons.
- [x] Enable all line infantry and make independent groups standard in custom
  and campaign battles. [Regression tests](../../godot/Simulation.Tests/IndependentCompanyTests.cs)
  cover custom armies, explicit opt-out, all six stages and both fourth missions.

#### Paired benchmark

[Raw CSV for all 56 runs](company-trial-results.csv). Each entry below gives
trial off → on, averaged over combat seeds 1–4. The control still uses
company movement. The trial also gives companies independent fronts, fire,
contact and cohesion. Both use identical orders without AI or commanders.
These are controlled tests on saved terrain, separate from campaign missions.

| Terrain | Battalions | Mean tick ms | Mean of run p95s ms | Combined losses |
|---|---:|---:|---:|---:|
| Open | 12 | 0.508 → 0.530 | 1.094 → 1.045 | 547.25 → 520 |
| Open | 24 | 1.113 → 1.182 | 2.091 → 2.149 | 1060.25 → 996.5 |
| Open | 36 | 1.630 → 1.763 | 3.118 → 3.246 | 1610.75 → 1492.25 |
| Open | 60 | 2.737 → 2.948 | 5.054 → 5.411 | 2681.75 → 2499.5 |
| Frontier | 6 | 0.320 → 0.357 | 0.658 → 0.772 | 123.5 → 152.5 |
| Forest Road | 6 | 0.381 → 0.435 | 0.728 → 0.770 | 19.5 → 64.75 |
| Vistula | 2 | 0.245 → 0.266 | 0.701 → 0.691 | 0 → 0 |

Two lines each advance 50 m to finish 120 m apart. Stop at 90 s.
On open ground the control first fired at 16.5 s, the trial at 32.5 s.
The control could fire during the approach while the trial required formed
companies. Forest Road had two firing battalions in the control and four
in the trial. At the middle pair the forest blocked the centre sight line,
but parts of the frontage could see one another. Average shots increased
from 1,419 to 1,756. Frontier similarly gained two firing battalions around
a ridge. Check the visibility of individual files in these fights before
adjusting general accuracy. No battalions routed in these short runs.

Vistula instead gives one battalion 240 s to cross the southern bridge
unopposed. The centre came within 5 m of the goal at 131.3 → 137.0 s.
This tests passage and reformation. Contested crossings still need testing.
Estimated allocation on the simulation thread was about 524 → 560 kB/tick
here, high even compared with 531 → 380 kB/tick on the 60-unit open map.

The runner counts effective battalions that never came within 5 m and
flags those moving less than 1 m for the last 10 s. It separately checks
surviving companies still unformed at the cutoff. All three counters were
zero after the fix. Before it, ten soldiers were still displaced after
360 s on Forest Road despite the battalion centre reaching the order.
The final file waypoint could shift as neighbours pushed against one
another. A Line soldier within 1.2 m can now leave that waypoint for
a clear, dry last leg. After traffic clears, separation can undo at most
75% of the last step. Crossing admission and obstacle checks still apply.
The [regression test](../../godot/Simulation.Tests/CompanyGeometryTests.cs)
uses a synthetic 20% cross-slope. Rechecking the four 4D presets after
this fix changed mean casualties by at most 0.2 per side.

Release runner from the repository root. Each mode gets a full warmup
run, then alternates going first. Only Step is timed, excluding the first
100 ticks. The optional directory exports two viewer recipes on open ground.

```bash
bash tools/dotnet.sh build godot/Simulation.Runner -c Release
runner=godot/Simulation.Runner/bin/Release/net10.0/Simulation.Runner.dll
out=$(mktemp -d)
bash tools/dotnet.sh "$runner" --company-trial open 12 4 "$out"
for n in 24 36 60; do
  bash tools/dotnet.sh "$runner" --company-trial open "$n" 4
done
for map in frontier forest-road; do
  bash tools/dotnet.sh "$runner" --company-trial "$map" 6 4
done
bash tools/dotnet.sh "$runner" --company-trial vistula 2 4
```

In Godot 4.7.2 Compatibility on a GTX 1080, the 12-battalion recipes
averaged 8.99 → 10.18 ms/frame with p95 14.07 → 17.47 ms. Unit
presentation CPU averaged 6.77 → 7.33 ms. These are one 300-frame
sample per mode covering ticks 310–360. The viewer uses custom battle
rules and seed 17. The two sides can be at different points in their
reload cycles over this interval, so treat this as a short live sample.

```bash
for mode in off on; do
  XDG_DATA_HOME="$out/data" XDG_CONFIG_HOME="$out/config" XDG_CACHE_HOME="$out/cache" \
    bash tools/godot.sh --windowed --resolution 1280x720 --audio-driver Dummy -- \
    "--battle-config=$out/companies-$mode.json" --camera-span=650 \
    --live-warmup-ticks=300 --benchmark-fixed-fps=60 --benchmark-warmup-frames=60 \
    --benchmark-frames=300 "--benchmark-output=$out/view-$mode.json"
done
```

### Advance by Fire

[Controls and rules](../../godot/SANDBOX.md#advance-by-fire-8) ·
[Ten seeds per mode](fire-march-results.csv) ·
[Regression tests](../../godot/Simulation.Tests/CompanyFireMarchTests.cs)

The trial checks how closely each moving company matches its own translated
slots. This permits a local firing halt without marking the battalion as
arrived. A company 10 m ahead of the rear company slows to a quarter of its
marching pace. This is a soft limit. The regular company targeting and
reload rules determine timing. Companies may fire together when they are
ready at the same time. An offset enemy can bring one wing into range first.

Run `bash tools/dotnet.sh run --project godot/Simulation.Runner -c Release -- --fire-march-trial`.
Two 240-person trial battalions start 220 m apart in Line on open ground.
The attacker moves 120 m. The defender holds and returns fire. No AI or
commander bonuses. Means over seeds 1–10 at 150 seconds follow. Arrival
means the centre came within 5 m. No unit routed.

| Mode | First attacking shot | Arrival | Attacker shots | Attacker losses | Defender losses |
|---|---:|---:|---:|---:|---:|
| March | 65.6 s | 56.1 s | 647.5 | 89.3 | 53.6 |
| Keep Ranks | 87.5 s | 84.4 s | 506.2 | 81.1 | 43.3 |
| Advance by Fire | 69.8 s | 124.9 s | 537.2 | 54.0 | 41.1 |

Advance by Fire opened fire before reaching the destination. It also spent
less time at close range. The fixed cutoff makes this a comparison of the
approach, not an estimate of win rates or a defensive bonus.

## Reproduce

Run `bash tools/dotnet.sh test godot/Simulation.Tests --filter 'FullyQualifiedName~Company'`.
The [cohesion tests](../../godot/Simulation.Tests/CompanyCohesionTests.cs)
cover movement, fire, contact, direct projectile losses, shared routing,
formation changes, square defence and independent recovery.
The [square tests](../../godot/Simulation.Tests/CompanySquareTests.cs)
cover independent fire, screening, formation changes, a rear charge,
gaps across ranks, halting, closure and the three-sided preset.
The [crossing tests](../../godot/Simulation.Tests/CompanyCrossingTests.cs)
check legal paths, named orders, redirects, formation changes and early fire.
The [geometry tests](../../godot/Simulation.Tests/CompanyGeometryTests.cs)
include two diagonal passes through a holding line. They check that every
soldier returns to the original slot and that all four companies can fire
again without a new movement order.
The [melee tests](../../godot/Simulation.Tests/CompanyMeleeTests.cs) exercise local contact and the wing preset. The [placement and fire tests](../../godot/Simulation.Tests/IndependentCompanyTests.cs) include
the [farmhouse preset](../../scenarios/presets/company_farmhouse.json), repeated
seeded runs, split and rejoin, screened volleys, reloads, losses, target
selection and recipe compatibility. The [sandbox test](../../godot/tests/test_sandbox.gd)
checks the live preset and preview using the [Godot test setup](validation.md).
