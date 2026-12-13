# Native C# live simulation

Live now includes [Milestone 4 artillery and specialists](ARTILLERY_SPECIALISTS.md), plus infantry combat and the [Milestone 3 morale/cavalry systems](MORALE_CAVALRY.md); the default is Player versus AI, with [native AI and named officers](AI_COMMANDERS.md). The original movement-only scenario remains in the selector as Movement Sandbox: six controllable Blue regiments (four infantry, cavalry, artillery) and two Red obstacles. The movement foundation below applies to both. [README.md](README.md) contains setup, controls and test commands.

## Simulation/presentation boundary

```text
Pure .NET Simulation library → immutable BattleSnapshot records
              ↓
LiveSimulationBridge.cs → native Godot in-memory collections, only on tick changes
              ↓
live_source.gd → BattleFrame / UnitState pairs + alpha
              ↓
Existing regiment/terrain/marker renderer + camera + inspector
              ↑
RecordingSource → BattlePlayback (unchanged replay path)
```

The standalone library references only .NET. No Node, Godot vector, scene tree, physics server or Godot navigation agent enters authoritative code. `Vec2` uses doubles and Python's X-right/Y-down clockwise convention. Godot receives float vectors at the presentation boundary; the existing `world_3d.gd` converts XY to XZ and negative Y-axis yaw. The bridge copies state; renderer interpolation cannot modify regiments. No JSON is generated or parsed per live frame. Offline fixture/runner JSON is a separate tool.

`SimulationClock` accumulates real seconds × speed, executing exact **0.1 s** ticks. The live driver measures monotonic `Time.get_ticks_usec()` intervals, avoiding Godot's capped/scaled/smoothed process delta under load. It retains excess time after its default **16-tick-per-frame** budget. It never discards ticks or uses a variable simulation step. Debt above one tick appears in the status line. Command queues apply at the next tick; pause does not accumulate additional time. Single stepping displays the completed tick. Normal rendering interpolates the latest two completed states, introducing up to one tick of visual latency. Camera motion always uses real frame delta.

## Regiment status badges

The unit markers in both live views show status badges derived from C# snapshots.
These cover morale, melee, charges, cover, commander support, prepared defence,
aimed fire, fatigue, cohesion, congestion, roads, fords, rain, steep slopes and
hold fire. The terrain-cover badge evaluates wheat, hedges and works from the
regiment's front. Woodland is shown separately. Four badges and an overflow
count fit above a regiment. Select it to read the full list in the inspector.
These badges report existing conditions without modifying their effects.

## Ported mechanics

- Commands precede shared intents, previous-velocity congestion, stable settling, bounded avoidance, terrain steering, movement, post-move congestion loss, idle recovery and enemy SAT correction. Regiment iteration is sorted by ID, matching Python `Battle` construction.
- Line/column/skirmish dimensions and speed/turn coefficients match Python. Cavalry and artillery keep their original 40×18 / 28×18 m footprints. Line's 0.75 speed coefficient also applies to them, as in Python.
- Arrival is within 1 m. Right-click issues a move, and right-drag adds a rate-limited final facing. Completed Move orders retain their preferred destination.
- Formation changes take 7 s and cost 6 cohesion; movement pauses during the transition. Cavalry/artillery currently support their existing line formation only. The skirmisher supports column/loose.
- A conventional battery has 3 s limber and 8 s setup delays. Individual profiles can use other timings. Live combat uses the [physical artillery system](ARTILLERY_SPECIALISTS.md).
- Friendly OBB overlap remains passable. Congestion uses exact clipped area, the worst pair rather than stacking sums, measured velocity directions and relative speed. Stationary overlap alone does not continuously damage cohesion.
- Substantial persistent overlap triggers gradual settling after a delay. Explicit Hold priority, rest time and stable ID ties decide who stays. At most 24 nearby endpoint/route candidates are tried. Preferred orders remain intact; alternative goals stay reserved with retry/timeout hysteresis. No teleporting or global packing solver is introduced.
- Avoidance tries one conservative bounded detour per destination; moving allies are crossed. Timeout/congestion cancels the detour and preserves soft passage.
- Spatial queries use conservative 100 m cells and original deterministic candidate order; oriented footprints cache pose-derived geometry. Small battles retain direct pair iteration. Mutable enemy correction preserves its original three-pass pair traversal.
- Analytic compact/Gaussian elevation, gradients, smooth forests, five-point footprint movement sampling, slope/formation/category costs and bounded cavalry/artillery terrain detours are ported. Static forest coefficients for the selected archetypes remain data, not combat abilities. `--live-terrain` uses these actual rules, not visual-only hills.

## Flexible infantry movement trial

Open **Live scenarios / AI battles** and select **Movement lab — Flexible
march around a farmhouse** or its **240 soldiers** variant. The preloaded
order sends either 36 or 240 soldiers around the house and reforms them
facing about 26° beyond it.

```bash
bash tools/dotnet.sh build godot/Quiberon.csproj
bash tools/godot.sh -- --combat-scenario=flexible-farm-march --paused --live-speed=4
bash tools/godot.sh -- --combat-scenario=flexible-farm-march-240 --paused --live-speed=4 --focus-id=0
```

Resume to watch the detour, or select the detachment and right-drag on clear
ground to set a new destination and facing. The blue outline marks the
destination footprint and each cross marks one soldier's final slot.
Releasing the mouse commits the outline and slots immediately, including
while paused. **Z** orders an about-face in place, including during a
detour. **H** clears the destination and holds soldiers in their current
locations. The inspector reports the current manoeuvre, restored formation,
or why a destination is blocked. Both views draw the same soldiers and
destination slots.

The scenario's `flexibleInfantryTrial` flag opts a single dry-ground
detachment of up to 240 infantry into this test. For an ordinary change
of facing, the regiment assigns the final slots when it plans the move.
Soldiers walk straight to those slots when their paths are clear and
turn toward the ordered facing during their individual approaches.
Clear moves use a shared completion time so the soldiers can keep their
spacing through the turn.

An about-face uses the standard drill duration and pivots the soldiers
in place. For a formed regiment ordered to move and face within 10° of
the reverse bearing, the soldiers walk to their slots and then complete
the about-face. On an exact half-turn, the old rear rank becomes the
front and the slot positions are unchanged relative to the regiment.

When a building blocks the direct routes, soldiers take short and wide
corner approaches to their final slots. The soldier entering a file can
claim a deeper slot from someone farther back in that file. Local
yielding and swept spacing checks apply during the detour. Routes keep
0.55 m of building clearance and 0.72 m between soldiers. Local 2 m grid
cells limit the neighbour checks.

The centre follows the mean of the soldiers' positions during detours.
The destination needs room for the full formation. Dispersion temporarily
reduces cohesion, which recovers as the detachment reforms. The simulation
publishes soldier poses at 0.1 s intervals. Godot interpolates them and
draws one figure per soldier in a single MultiMesh.

This trial covers building detours on dry ground. It does not simulate
combat, bridges, fords, or traffic between regiments. Ordinary battles use
regiment movement and representative figures.

| Test | Reformed at | Soldiers who yielded |
| --- | ---: | ---: |
| 36 in line | 79.0 s | 18 |
| 120 in column | 65.2 s | 114 |
| 240 in line | 92.6 s | 191 |
| 240 in line, ordered back at 39 s | 80.6 s | 179 |

These are simulated times from the start of the farmhouse fixture, sampled
every 0.2 seconds.
On the local machine, a Release headless run of the moving phase
(600 measured ticks) averaged 0.040 ms per tick for 36 soldiers and
0.591 ms for 240. The 95th percentiles were 0.076 ms and 1.955 ms.
See the [validation recipe](../docs/wiki/validation.md#flexible-infantry-movement-trial).

### Shared battlefield trial

Select **Movement lab — Shared battlefield (26 regiments)** in the live
scenario menu. The two friendly columns already have orders to cross
each other's routes. The eastbound column also passes a farmhouse.
The same menu has a **standard movement** control.

```bash
bash tools/godot.sh -- --combat-scenario=flexible-shared-battle --paused --focus-id=0 --camera-span=850
```

Try **Movement lab — March through a holding line** to see a 240-soldier
infantry line narrow into a marching column, pass through another 240
infantry on Hold and spread back into its ordered line. To start shortly
before contact, run

```bash
bash tools/godot.sh -- --combat-scenario=flexible-cross-held-line --live-warmup-ticks=510 --focus-id=0 --camera-span=95 --live-speed=1
```

A move order builds one destination-directed flow field. Each friendly
regiment footprint adds 0.35 to the cost of a route sample, capped at 0.70
for stacked footprints. A short route may go directly through friendly
troops. Soldiers share the route and take individual corner paths when
their file would clip a building. On orders of at least 75 m, infantry
with access to Column use column slots in transit. They narrow over the
first quarter of the route and spread into the ordered formation over
the last quarter. This is a soldier movement drill. The selected formation,
combat profile and destination preview retain the player's order.

Every 0.1 s the simulator advances the soldiers, indexes their resulting
positions in a spatial hash and accumulates contact corrections before
applying them. Within a regiment two soldiers share the correction for
overlap inside 0.72 m. Between regiments, a moving regiment has priority
over a stationary one. The lower regiment ID breaks ties. Soldiers in the
yielding regiment open intervals within 1.45 m of passing files and return
to their slots afterward. Total push per soldier is capped at the smaller of
0.10 m and 30% of base infantry stride. Brief body overlap is possible.

Buildings, the map edge and enemies still constrain a step. An obstructed
soldier tries a tangent, angled steps at 30° and 60° in either direction, and
a half step. Three low-progress ticks allow the opposite tangent. After eight,
the soldier drops voluntary interval steering for up to 16 ticks while body
push-out and obstacle checks continue. Soldiers delayed at a building can
recalculate an individual corner path. An inaccessible or permanently occupied
destination can still prevent exact reformation.

The full soldier simulation is opt-in for up to four dry-ground infantry
regiments. Other friendlies contribute a footprint to route cost and have
no individual yielding soldiers. Casualties, routing, close enemy contact
and combat orders hand the trial regiment back to the standard battle
systems. The existing single-regiment drill remains available.

The live menu also offers **Open crossing**, **Head-on pass**, **Off-axis
head-on pass** and **Farm approach crossing**. Shared-trial units display
all 240 soldiers by default at soldier-detail zoom. The optional
`--figures=32` flag caps the rendered count for benchmarks.
[Measurements and reproduction commands](../PERFORMANCE.md#soft-friendly-passage)

### Flexible infantry skirmish

Select **Skirmish — Flexible infantry (12 regiments)** in the Live (C#)
scenario menu. Each side has a holding line, a marching infantry reserve,
flank infantry, skirmishers, cavalry and artillery. The four line and
reserve regiments use individual movement, up to 960 soldiers at once.
The two reserves have orders to pass through their own lines and form up
near the centre. The eight supporting regiments use tactical AI. Player
orders can redirect the march. The same setup is available as **Skirmish —
Standard infantry (12 regiments)** for comparison.

Start just before the reserves reach the lines with

```bash
bash tools/godot.sh -- --combat-scenario=flexible-skirmish --live-warmup-ticks=805 --focus-id=0 --camera-span=640
```

The standard combat handoff applies in this scenario. Once a participating
regiment takes casualties, routs, meets enemies at close range or receives
an order outside trial movement, it resumes standard movement. See the
[headless and rendered comparison](../PERFORMANCE.md#flexible-infantry-skirmish).

## Tuning

The [regiment tuning guide](../simulation_data/regiment_archetypes.md) covers the
23 native profiles and their defaults. The simulation DLL embeds their
[archetype JSON](../simulation_data/regiment_archetypes.json). Shared defaults
live in [battle rules](Simulation/Core/Rules.cs), [formation profiles](Simulation/Units/Formation.cs)
and [terrain movement](Simulation/Terrain/TerrainMap.cs).

| Parameter | Initial value |
|---|---:|
| Tick / formation duration | 0.1 s / 7 s |
| Minimum congestion speed | 0.5× |
| Same-direction / cavalry same-direction cost | 0.20 / 0.06 of crossing cost |
| Overtaking coefficient / stationary disruption fraction | 0.35 / 0.35 |
| Persistent overlap threshold / delay | 25% of both footprints / 2 s |
| Settling radius / gap / retry / timeout | 110 m / 4 m / 5 s / 60 s |
| Maximum avoidance extra distance / ratio | 100 m / 1.5× |
| Rest / moving cohesion recovery | 0.65 / 0.10 points per second |
| Terrain speed bounds | 0.20–1.12× |

Numerical data follows Python. Commander modifiers, Prussian Drill and acquired abilities are neutral/out of scope. Commander identity/name fields are plain data; default names are placeholders. Movement-only scenarios keep morale/strength constant. Normal combat enables morale, routing/rallying, fatigue recovery and cavalry: shaken/wavering movement is ×.65, charging uses bounded acceleration/turning, routed units lose cohesion and flee local threats. Those extensions use the same movement function and optional motion parameters, not a second mover.

## Validation and limitations

Eleven shared inputs test straight motion, turning, formation changes, opposing friendly crossing, cavalry overtaking, stationary separation, destination conflict, dense movement, bounds, artillery relocation and woodland traversal. C# xUnit tests compare sampled position, facing, formation, cohesion, movement state, orders, alternate destinations, fatigue and movement modifiers against Python, at **1e-5 absolute tolerance**. Repeated C# runs compare exact serialized snapshots. The Python harness calls the current movement functions and is independently checked against the original sandbox `Battle.step()` for eight cases. See [fixture documentation](../migration_tools/movement_fixtures/README.md).

Movement reference scenarios consume no simulation RNG. M2 combat uses the specified SplitMix64-v1 stream, with a finite draw tape and Python counterpart for reference tests; Python's actual game still uses its original RNG. Math library/tie differences on other platforms still need comparison tests. Terrain sampling caches have bounded size; C# clears a full footprint cache rather than reproducing Python's LRU eviction, affecting only cache performance.

The original bounded SAT correction prevents enemies marching through each other. Combat resolves infantry/cavalry contact first; pursuit instead matches the fleeing edge and uses a separate shared casualty interval. Shared compatible cavalry uses the original .02 pursuit congestion fraction and stable lateral lanes. Routing/rallying units cannot settle into stationary positions. M3 retains the Python correction participant list through the tick; spatial ordinals are rebuilt if casualties remove members before morale queries.

The M1/M2 fixtures explicitly select their historical movement and combat rules.
Current Live battles can enable artillery, bayonet charges, tactical AI and
commander abilities. Campaign saves persist roster data between encounters.
[AI and commanders](AI_COMMANDERS.md) · [Native campaign](../docs/COMMONWEALTH_CAMPAIGN.md)

Runtime costs remain in spatial-index reconstruction and short-lived query collections; this milestone preserves the algorithm rather than prematurely replacing it. Managed allocation/tick is measured separately from renderer/native allocations. GPU frame results are live Open Field samples, not comparable to mixed-terrain combat replays. Current results and next migration priorities are in [MIGRATION.md](../MIGRATION.md).
