# Milestone 4 audit and implementation contract

## Live battery models and round shot

Campaign and Custom Battle show one carriage or launcher per operational gun
and one model per surviving crew member at tactical zoom. Each gun team
takes its own terrain route to its assigned battery slot. Teams can pass
different sides of an obstacle and assemble in line at the destination.
Crews follow their assigned guns and close up on narrow ground. After losing a gun, its surviving crew
redistributes among the others. Hanover rocket crews use mounted models.

Round shot checks the same crew positions and simplified carriage volumes.
A crew hit removes the individual and reduces battery strength. A direct
equipment hit disables one gun for the battle without claiming a crew casualty.
A battery can still move with its surviving crew after losing its last gun.
Campaign saves carry crew casualties forward through the roster's strength.
Gun disablement is a battle-only effect.

Source of truth: `simulation/projectiles.py`, `archetypes.py`, `combat.py`,
`morale.py`, `movement.py`, `terrain.py`, `cavalry.py`, `regiment.py`.
Python simulation code remains unchanged. Source checkpoint is
`/tmp/rtt-before-milestone4.tar.gz`; this checkout has no writable Git history.

## Ammunition controls

Select a friendly cannon battery during a battle. **F10** selects round shot,
**F11** selects canister, and **F9** restores automatic ammunition. The order
bar also has buttons for all three settings. The choice applies to subsequent
salvos and does not restart the reload timer or change Hold Fire. Canister
can fire at targets up to 95 m away unless the archetype specifies a different
range. The selected unit's range ring follows the active selection.

Automatic mode retains the battery's existing policy. The Commonwealth
Field Artillery and Russian Licorne switch to canister at close range. The
Licorne fires explosive shells at longer range in Automatic and can fire solid
round shot when manually selected. Hanover's rocket battery uses rockets.

## Audited rules

The original Python audit covered round shot and had no ammunition inventories.
100 m/s muzzle velocity; elevation solves gravity flight to scattered ground aim.
45 m horizontal scatter per axis, limited to half target distance, doubled by
full forest cover. Independent ±3 m/s vertical error. Muzzle elevation +1.2 m;
flat fields clamp pre-error vertical speed nonnegative. Salvos use evenly spaced
origins over 80% battery width. Operational guns are crew-strength dependent.

Flight uses absolute elevation, gravity 9.81, 14 s lifetime, 50 m field margin.
Nonempty terrain uses ≤2 m spatial and ≤.025 s temporal substeps, adapted to
feature radius/4. Surface contact is clipped by 16 binary iterations. Footprint
hits are swept and ordered by entry then ID; shots above ground+3 m miss troops.
Each regiment can be hit once per projectile lifetime (the Python hit-ID rule).
Damage is integer uniform(5,13) × energy, ×.75 against skirmish formation; shock
5×energy. Energy retains .75 after each regiment, including friendly hits.
Shots below 12 m over the local ground lose energy through woodland using
`exp(−density × distance × .035)`. Damage and morale shock use the energy at
the moment of impact. A swept hit on a standing tree trunk stops the shot.
The trunk grid aligns with the live 3D trees. Trunks and undergrowth affect
round shot and canister, and high shots can clear the canopy.
Ground response uses the analytic normal, .78 horizontal damping,
1.26 reflected normal component, and .72 energy retention. Round shot is
removed on its second bounce or when its energy reaches .15.
Formation orientation determines swept intersection.

In three matched Forest Road runs (seeds 17, 31 and 1796), the Commonwealth
field battery went from 751 credited casualties in 35 salvos to 421 in 31.
Trees stopped five projectiles. All three defences still held the exit.

Field battery: 48 crew, six guns, range440, reload19, speed1.8, limber3/setup8 s.
Horse battery: 40 crew, four guns, range360, reload17, speed 3.8, limber1/setup3 s,
shot power .65. Initially stationary batteries are already deployed in Python.
Travelling batteries reset setup, never fire limbered, and retain reload progress.
Explicit artillery targets ignore terrain LOS but obey range/arc; automatic fire
requires own/friendly perception. Once launched, friendly formations are physical
obstacles regardless of targeting. Crew melee remains ×.10.

Prussian Drill: factor clamp((cohesion−40)/50); reload×(1−.25factor), formation
change×(1−.4factor), turning cohesion loss×(1−.5factor), accuracy×(.85+.30factor).
Woodland skirmishers: native stats/forest movement, concealment1.55, forest sight
opacity×(.7 at full cover), forest aim .5, outgoing forest penalty .25;
woodland skill=clamp(cover/.4), forest accuracy up to3.2×, melee power4.5×,
base melee damage/shock1.2×, forest shock2×. Open-field melee power .55.
Grenadiers: morale 96, discipline 1.2, melee 1.5, recovery1.25, shock resistance.78;
steady visible friends within 125 m gain .22 morale/s or .35 rallying, strongest
source only, no stacking; nearby rout shock resistance×.85.
Uhlans: 80 strength, speed 9, charge speed1.05, pursuit1.25, melee.7; impact×1.65
only against broken/disordered unprepared defenders with attacker speed>3.
Rifles: range 235, reload 22, accuracy 1.65; stationary non-melee aimed bonus up to
1.35, scaled by cohesion and visibility. No aiming wind-up exists in Python.

Full tactical skirmisher AI, commander modifiers/upgrades and campaign remain
out of scope. Manual skirmish/disengage must not imply the deferred autonomous AI.
Existing M1–M3 fixtures retain disabled new-system flags for reference stability.

## Implementation and manual use

`Simulation/Artillery/ArtillerySystem.cs` owns stable-ID projectile state and
snapshots. `CombatSystem` owns battery targeting/reload and shared casualty damage;
`MovementSystem` retains the already-ported limber/setup timers. Battery display
state is derived from those timers, not a competing state machine. Full firing
starts from an initially deployed battery, matching Python. Explicit Attack may
fire without LOS; automatic fire requires perception. Hold Fire pauses firing,
retaining target and reload; Resume Fire restores ordinary execution. Shots remain
lethal to friendly troops even if a subsequent cease-fire order is issued.

`SpecialistSystem` centralizes drill, reload, formation timing, aiming, exploit,
and non-stacking aura helpers. The shared archetype JSON contains all nine
archetypes (three generic plus six requested specialists), with stable Python IDs.
Each effect uses the shared terrain, combat, morale or cavalry calculation.
No specialist subclasses, paired-build bonuses, commander effects or new RNG exist.
Aura sources are visible/effective/steady and never support themselves. Support
uses spatial queries, and visibility cache keys now include vegetation opacity.
Specialist activation events are emitted once per effect/source per battle.

`ArtilleryEnabled` and `SpecialistsEnabled` are explicit scenario flags. Existing
M1–M3 headless fixtures keep their historical scope; normal Godot live combat
activates all implemented systems. Movement-only sandboxes remain combat-free.
Recorded Python files and recording format are unchanged. Native projectile
snapshots feed the existing BattleFrame shot DTOs and batched renderer directly;
there is no per-frame JSON or Godot projectile physics. Discontinuous bounces use
the existing interpolation boundary, avoiding a straight interpolation through soil.

Controls: right-click enemy Attack; right-click ground Move. **Y** Hold Fire,
**I** Resume Fire, **O** manual Skirmish stance/loose formation; **X** Disengage.
Skirmish stance permits fire and uses the loose formation, but does not implement
Python's autonomous standoff/withdrawal planner. Players manually move/disengage.
Existing B/U charges/pursuit, H/V hold/advance, L/J/K formations and all camera
controls remain. **F8** toggles trajectory-tangent/range/arc/target/aura debugging;
no debug mesh/height sampling runs when hidden. Tangents are not predictions of
future bounces. Battery energy/bounces remain available in typed projectile frames
and events. The inspector shows actual gun count, reload cycle, deployment timers,
fire hold, and situational drill/aimed factors.

## Demonstrations

All support fixed seeds and headless execution through `Simulation.Runner`:

| ID | Purpose |
|---|---|
| `open-shot` | Six-gun salvo across open ground |
| `ricochet` | Ground bounce and continued travel |
| `artillery-hills` | Analytic hill blocks physical trajectories |
| `enfilade` | Front versus rotated formation geometry |
| `friendly-fire` | Friendly line between muzzle and target |
| `battery-under-attack` | Uhlans reach vulnerable battery crew |
| `prussian-drill` | Generic and disciplined firing lines |
| `woodland-specialists` | Woodland skirmisher versus ordinary infantry |
| `grenadier-support` | Local steady morale anchor |
| `uhlan-charge` | Exploiting a disordered infantry target |
| `rifle-engagement` | 235 m rifle versus 155 m musket |
| `horse-redeployment` | Two batteries move, set up, then resume target fire |
| `combined-arms` | All six specialists in a terrain-aware engagement |

Example:

```bash
bash tools/dotnet.sh build godot/Quiberon.csproj
bash tools/godot.sh -- --combat-scenario=combined-arms --live-seed=17
bash tools/dotnet.sh test godot/Simulation.Tests -c Release
.venv/bin/pytest -q
bash tools/dotnet.sh run --project godot/Simulation.Runner -c Release -- --combat-scenario friendly-fire --duration 70 --output benchmark-results/friendly-fire.json
.venv/bin/python -m migration_tools.artillery_reference
.venv/bin/python -m migration_tools.benchmark_artillery --repeats 3
.venv/bin/python -m migration_tools.benchmark_live --artillery --output-dir benchmark-results/m4-gpu
bash tools/godot.sh --headless --script res://tests/test_artillery.gd
```

## Reference fidelity and limits

Five complete 20 s traces run **actual Python Battle.step**, neutral commanders,
no army AI, and the shared SplitMix64 test stream. They compare sampled positions,
facing, strength, morale, cohesion, reload and complete active projectile physics,
plus RNG consumption. Five additional direct Python physics traces exercise flat
flight, hill impact, forest drag, overflight misses and repeated ricochets. Nine
specialist probes compare current Python trait, visibility and terrain calculations.
Python tests regenerate these observations to guard against stale oracle data.
Ordinary Python still uses MT19937; equal game seeds alone do not guarantee parity.
The frozen physics and battle comparisons use the historical five-bounce and
woodland-drag rules. Live and headless battles use the current rules above.

Current Python has no per-rank penetration/enfilade damage, hit re-entry damage,
calibre/ammunition system or timed rifle aiming. The port deliberately does not
invent them: one projectile hits each regiment at most once for its whole lifetime;
orientation changes whether a path intersects, not an unconditional damage bonus.
The flat-field one-piece update and nonempty-terrain adaptive substeps are preserved.
A shallow surface hit loses the remainder of that substep, as in Python. This is
an arcade deterministic ballistic model, not continuous rigid-body physics.

Artillery ballistics and specialist abilities do not require full tactical AI.
Skirmisher autonomous retreat, battery autonomous position selection, commanders,
upgrades and campaigns remain deferred. No new assets, independent soldiers,
regiment types, terrain types, after-battle screen or camera algorithms were added.


One numerical migration fix is deliberately local to ballistics: a compensated,
scaled Euclidean norm reproduces Python `math.hypot` at integer substep boundaries.
A 1-ulp speed difference around 100 m/s otherwise changes ceil(speed×dt/2) from
5 to 6, and clipped ricochet position by centimetres. A 1,000-direction golden
fixture plus eight 700-tick stress comparisons guard this rule. General regiment
vector arithmetic and previous movement/cavalry fixtures remain unchanged.


## Validation results

261 xUnit and 668 pytest tests pass. Native checks pass: 40 artillery/specialist,
36 morale/cavalry,39 combat,39 movement,58 camera,74 3D viewer,60 replay. The
artillery suite also passes in a real GPU window. Godot/.NET builds and editor
load are clean. Eight matched stress workloads agree with Python final states
and draws across all repeats. Full headless/GPU measurements, allocation costs
and the measured +6.2% frozen-M3 guard are in [MIGRATION.md](../MIGRATION.md)
and [PERFORMANCE.md](../PERFORMANCE.md).

## Hanover Mounted Rocket Battery

The Hanover battery is a 24-person artillery unit with three launchers and a
base movement speed of 4.4 m/s, compared with 3.8 m/s for French Horse Artillery.
Find it under **Artillery** in Custom Battle or load the **Hanover Mounted Rocket Battery** live test scenario. It uses standard limbering,
deployment, targeting, and reload orders with a 25-second base reload and
650 m nominal range. Its 0.24 weapon accuracy gives roughly 4.2 times baseline
artillery scatter before the distance cap and commander modifiers.

Each rocket bursts on contact with a regiment, terrain, water, tree, or building.
The blast deals up to four casualties and applies a raw morale shock of up to
13 through the standard damage system. Both effects fall off over 33 m,
measured from the blast to the nearest point of each formation's footprint.
Allies can also be affected. Rockets have no ricochet. Their corkscrew trail
and expanding burst ring render from authoritative projectile and event data.

## Russian Licorne Battery

The Licorne represents a light Russian field gun-howitzer. The historical
family used short, lighter barrels and could fire shells, canister, and solid
shot. [Museum of Artillery catalogue](https://ar.culture.ru/en/subject/12-funtovyy-edinorog-1757-g)

| Game stat | Russian Licorne | Standard Field Artillery |
| --- | ---: | ---: |
| Guns / starting crew | 4 / 32 | 6 / 48 |
| Base movement | 2.15 m/s | 1.8 m/s |
| Limber / deploy | 2.5 / 7 s | 3 / 8 s |
| Nominal range | 400 m | 440 m |
| Base reload | 18 s | 19 s |

The Licorne automatically fires canister within 95 m and explosive shells
farther out. The shell's higher arc can clear ridges and troops, but it takes
longer to arrive than standard round shot. The Licorne gives up ricochet and
penetration, so it is less useful for firing down a long line or into deep
columns. The AI checks for allies along the nominal arc and near the aiming
point. Scatter can still cause friendly fire.

Each shell bursts on first contact. The compact blast has an 18 m radius, a
maximum of eight casualties per regiment, and five base morale shock. Damage
and shock fall off to the edge of the radius, measured against each formation's
footprint. Woodland reduces both effects by up to 45% depending on density.
The game uses impact bursts as an abstraction for historical fused shells and
compresses firing distances to fit its battlefields.

Choose **Russian Licorne Battery** under Artillery in Custom Battle, or load
**Russian Licorne — Shells over a Ridge** in Live Mode. The built-in ridge
scenario starts a Licorne behind terrain that blocks ordinary round shot.
