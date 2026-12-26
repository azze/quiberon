# Native custom battles, commander abilities and results

Launch from the repository root:

```bash
bash tools/dotnet.sh build godot/Quiberon.sln -m:1
bash tools/godot.sh
```

The main menu offers **Custom Battle**, **Live scenarios / AI battles**, **Native
Battle Replay** and **Python Battle Replay**. The native sandbox has no campaign, recruitment,
rewards, replenishment, permanent progression, or campaign save migration.
The existing Python game and its campaign remain independent and operational.

**Ctrl+M** pauses a custom battle to bookmark the moment and selected regiment.
**Last battle** opens the latest automatic save. **Save replay** during play
or in results keeps a separate named copy through the last completed tick.
Use **Native Battle Replay** to watch the `.qbr` in a matching build. Drag the
timeline or choose **Bookmarks** to replay the lead-in to a mark.
[Replay guide](NATIVE_REPLAYS.md). **Save setup**
stores a starting configuration and **Export report** stores battle statistics.

## Unit Designer

Open **Unit Designer** from the main menu or the Custom Battle header.
Pick an official unit to work on a new copy, or use **+ New unit** to start
from one of seven presets. The search accepts names and factions. **My units**
shows saved designs. Editing a saved design retains its ID. **Duplicate**
keeps the original and carries current edits into a new draft. The star
means there are unsaved changes. Use Undo, Redo or the arrow beside a number
to return it to its value when opened or last saved.

- **Identity & appearance** sets the name, map symbol, description, faction
  palette and a compatible equipment model. The description is editable prose.
  Check it after changing mechanics. Mounted rockets use a matching crew model.
- **Organisation** sets strength, gun count, tactical role, citizen and
  grenadier tags, supported formations and default formation. Category comes
  from the starting template. Formed line troops and grenadiers use the
  existing four companies, cavalry the four squadrons, and guns their crews.
  Light infantry uses a single detachment. Rifle detachments also support Line and Column. The sandbox movement switches
  still apply. The model count and dimensions under the preview describe the
  whole unit. Drag to rotate, scroll to zoom, double click to reset. Switching
  preview formation leaves the starting formation alone.
- **Weapons**, **Melee**, **Mobility**, **Morale & cohesion** and **Terrain**
  use the [simulation stats](../simulation_data/regiment_archetypes.md).
  Changing weapons loads preset weapon stats. Girardoni rifles use individual
  magazines in all three formations. Round shot uses the engine's
  standard scatter. Shells and rockets offer accuracy controls.
- **Special ability** selects one compatible starting trait. Rapid loads the
  horse battery's timing values, which remain individually editable. Officers
  and their upgrades stay at deployment level. New abilities, arbitrary
  subdivision counts and individual clothing parts are outside this editor.

### Balance a draft

Choose an opponent under **Compare**. The first value in each pair is the
draft. **Differences** shows both sets of changed values and the numeric
difference. **Duel settings** changes the condition of each fighter for
the calculator only. It uses the engine's mutual exchange odds on level
open ground with one opponent, facing each other, without commanders or
pursuit. A kill percentage applies to one exchange. It cannot predict how
many soldiers will make contact or who wins a formation fight.

**Testing Ground** opens a paused engagement against charging Scythemen.
Choose **Unit test** for another angle or opponent, then **← Designer**
to return. **1v1 Matchup Lab** runs the current draft on Blue. Set Red to
the saved version to test a change against its original. Run a batch,
return, edit, and reopen to see the previous summary alongside the next
result. Check terrain, behaviours, distance and sample size before drawing
conclusions. This history lasts for the editor session.

### Files and compatibility

**Save unit** updates the native sandbox library immediately. It never writes
the embedded roster or campaign. **Export** writes a version-1 JSON document
with a complete `unit` definition. **Import** validates a document up to 64 KiB
and gives it a new ID. Save the imported draft to use it elsewhere. Each
library file is `user://units/custom_<id>.json`. Use the in-game importer
rather than renaming files. Malformed files are skipped. The validator
checks IDs, formations, weapons, numerical bounds and trait compatibility.
Those checks do not guarantee tactical balance or a fit on every map.
Large numbers of soldiers retain the engine's standard formation footprints.

Custom Battle embeds used definitions in `unit_templates`. Reloading prefers
these snapshots even if their library versions changed or were deleted.
**Use current library** substitutes available revisions with matching IDs
and resets deployment. Missing templates retain their saved versions.
Native replays carry the definitions with their starting scenario and still
require a compatible build. Loading a setup does not install its units.

## Custom battle flow

1. Choose a preset or use **+ Add units…** for either army. A separate catalogue
   has All/Infantry/Cavalry/Artillery filters, search, unit statistics, abilities,
   and an amount to add. The main screen lists only chosen archetypes with their
   counts. The catalogue includes all 23 native archetypes.
   [Regiment stat reference](../simulation_data/regiment_archetypes.md)
   Symmetric rosters can be disabled; mirrored additions and army limits are respected.
2. Choose battlefield dimensions, terrain preset, battle seed, terrain seed,
   officer seed, army objectives, and regiment limits (default 12 per archetype,
   48 total; configurable up to 64 and 256 respectively).
   **Melee** beside **Play as** selects **Individual exchanges** (default)
   or **Grouped exchanges** (shared two-second rolls on actual pairs).
   Both use [per-rider charge impacts](COMBAT.md) and work with either
   company layout. Recipes store `exchanges` or `grouped` in `melee_mode`.
   Older `pulse` and missing values load as individual exchanges.
   For a quick comparison load **Squadron Rear Charges**. Leave both sides
   manual and start without editing the orders. Three cavalry lines charge
   three stationary infantry lines from 158 m at 180°, 165° and 155°.
   Reload the preset and change just **Melee** to repeat with the same seed.
3. **Deploy armies** opens the battlefield at tick zero. The opposing AI's
   formations are hidden in both battlefield views until **Start battle**.
   Both sides can be arranged when Red is set to Manual. Select a regiment, right-click terrain
   to place the selected formation, **hold right mouse and drag** to choose facing,
   or use **Rotate selected 15°**. A translucent formation ghost and arrow show
   the final position/heading before release; invalid placements turn red. Use
   L/J/K or formation buttons to change its initial formation. Invalid
   candidates do not change the recipe. At Start, Red AI can arrange its
   eligible regiments within its deployment zone. Starting footprints must stay in their
   zones and cannot overlap. Reset positions retains regiment/officer identities.
4. The **AI** dialog edits personalities, starting specializations, and up to
   three compatible acquired abilities per commander. Rerolling generates a fresh
   officer. Assign abilities after rerolling. Army strategies and individual Blue
   autonomy can be adjusted. Officers/abilities lock after the first tick.
5. **Start battle** or Space starts the authoritative simulation. Blue regiments
   begin with Hold orders unless the recipe explicitly supplies another order or
   enables their AI. Camera motion is independent of deployment and simulation.
6. Results open automatically when combat finishes. Tab also opens a frozen
   mid-battle report. Return to battlefield to inspect the final positions;
   Restart repeats the same setup/seed, New seed changes only combat randomness,
   and Edit setup returns to the recipe editor.

**Load file / Save file** use the version-1 Python `BattleConfig` JSON schema,
including actual terrain features, placements, names, strengths, orders,
commander identities, traits and acquired abilities. All twelve existing Python
custom-battle presets are embedded in the standalone assembly; no Python process
is needed. Python can load recipes using shared roster IDs. Designer templates are native-only. Optional per-placement
`commander_nation` and `autonomy` fields are native extensions which Python ignores;
Python resaving will discard those two extensions. Loading is limited to 1 MB.
Unknown archetypes/traits/upgrades, invalid numbers, duplicate identities,
incompatible abilities, excessive counts and invalid deployments are rejected.
Between-battle recipes are saved, not in-progress combat state.

Use **Play as** in Custom Battle setup to command the Blue or Red army.
Changing sides swaps the current AI strategy selections between the two armies.
Recipes save the selected side, and older recipes default to Blue.

## 1v1 Matchup Lab

Open **1v1 Matchup Lab** from the main menu. Pick one full-strength regiment per
side, choose its behaviour, then set the terrain, centre-to-centre distance, and
number of runs. **Melee** orders a charge and holds ranged fire. **Stand ground**
keeps the unit in place and fires when it can. **Skirmish** uses the existing
infantry skirmish behaviour and adopts Loose where supported. Artillery uses
Stand ground. Infantry needs a ranged weapon to skirmish.

The lab runs the live simulation in the background without opening a battlefield.
A batch keeps its terrain fixed and uses consecutive combat seeds starting at 17.
Each run ends on a normal battle result or after 240 simulated seconds. The
report includes wins, draws, timeouts, duration, losses from ranged fire and
close combat, and the first time each side routed. Charge and pursuit losses
count as close combat. The report text can be selected and copied.

## Generated battlefields

New terrain recipes use a single seeded generator across the whole battlefield.
Larger maps add landforms and woodland at different scales and locations. **Open
Field** stays flat. **Central Hill** has one dominant rise, **Ridge Defence**
places a curving ridge on one side, and **Rolling Hills** combines broad rises
with smaller slopes and dips. **Wooded Battlefield** and **Mixed Terrain** vary
grove sizes, density, and gaps across the map.

Choose **Farming Countryside** for rolling ground, scattered copses, a winding
main road, and clusters of farmhouses and outbuildings linked by tracks. The
farms use the existing terrain rules. Buildings block movement and sight,
wheat and hedgerows provide light cover, and roads affect movement. The setup
places starting regiments clear of structures. There are no generated rivers
in this preset.

Changing the terrain preset, dimensions, or terrain seed generates a fresh map.
Select **Regenerate terrain** to rebuild a saved map using the same inputs and
the current generator. Regeneration resets deployments. The setup keeps seeds
as text so signed 64-bit numbers round-trip exactly. Terrain uses a separate RNG
from combat and commanders.

Saves keep the generated feature lists and a `terrain_generator` version in
the existing version-1 battle recipe. Explicit terrain is authoritative.
Older recipes that supply only a terrain seed use the original sector
generator until regenerated. The legacy hills and forests retain Python
reference parity. Native countryside features use the simulation environment
schema and require the Godot/C# simulation for their gameplay effects.

## Infantry bayonet charges

**B / Charge** commands infantry. Cavalry attacks with a right-click and charges
automatically. Infantry approaches its
specified enemy, aligns within 0.7 radians, and starts a bayonet rush within 55 m
with at least 4 m of footprint clearance, cohesion 35+, and fatigue below 85.
The rush raises the formation speed cap by 20%. The simulation adjusts that
cap for ground and fatigue, then adds at most 0.08 m/s to the previous
measured speed per 0.1 s tick (0.8 m/s²). Terrain and fatigue apply once to
the cap. Standard line infantry can reach about 2.52 m/s on open ground
or 1.64 m/s in full-density woodland before fatigue. The [movement
inspector](LIVE_SIMULATION.md#movement-inspector) shows both caps.
The rush aborts after 30 seconds or a 1.4-radian loss of alignment. It cannot fire
volleys while rushing.

Momentum combines actual speed, distance, cohesion and movement alignment. One
impact uses `strength × .035 × momentum × melee × morale effectiveness`, multiplied
by forest/slope conditions, flank/rear factors 1.3/1.6 and a controlled random
factor 0.8–1.2. Base morale shock is `6 × momentum`, with matching situational
factors. Skirmish impact power is ×.65. Afterwards the regiment uses ordinary
melee, without double-counting its first impact as a sustained-melee hit.

Each charge has an explicit sequence/impact lock. A new charge requires 20 seconds
cooldown and 3 seconds clear of melee with at least 18 m of clearance. Reissuing
orders does not reset those locks. Infantry Firebrand is now active and available
in ordinary generation/setup. Autonomous exposed-target infantry assaults use this
same charge system; they do not have a separate damage calculation.

## Commander-owned acquired abilities

The registry and tuning are in `simulation_data/commander_upgrades.json`, derived
from Python `simulation/upgrades.py`. These are separate from personality and the
starting specialization. There are no levels or reward transactions in this port.

| Ability | Eligibility | Actual effect |
|---|---|---|
| Rolling Volley | Infantry supporting line formation | Reload ×.8 while stationary, in line, cohesion ≥70, with a visible steady infantry ally within 90 m. |
| Swift Reform | Infantry/cavalry | Formation time ×.75; turning disruption ×.8; quiet cohesion recovery ×1.35. |
| Rallying Presence | All categories | Strongest visible steady source within 125 m grants .30 morale/s, or .45 while rallying, and reduces nearby-rout shock. |
| Controlled Charge | Cavalry | Charge turning ×1.2, alignment ×1.1, failed-impact disorder ×.7, cooldown ×.8, reform time ×.7. |
| Relentless Pursuit | Cavalry | Pursuit power ×1.2; recover 8 cohesion once per enemy routed by this officer per battle. |
| Shock Commander | Cavalry and Grenadiers | Exposed, unprepared targets receive ×1.35 charge morale shock above .25 momentum. |
| Woodland Ambush | Woodland skirmishers/rifles | Concealed stationary opening forest volley adds 6 morale shock and removes 8 cohesion. Another activation requires ≥30 s without attacking and ≥40 m relocation. |
| Harassing Fire | Woodland skirmishers/rifles | A damaging volley removes 3 additional cohesion; casualty damage is unchanged. |
| Steadfast Defence | Infantry with line formation | Steady stationary defensive line at cohesion ≥60 gains prepared charge/cohesion resistance and ×.8 morale shock; autonomous infantry prefers holding a useful firing position. |
| Mobile Battery | Artillery | Limber and setup times ×.6, using the same deployment and AI routines. |
| Calculated Fire | Artillery | After 6 seconds stationary and deployed, horizontal/vertical scatter ×.65; moving or redeploying resets preparation. |
| Inspired Attack | Infantry/cavalry | Damaging a wavering/routing enemy grants 3 morale to visible non-routing allies within 100 m; shared 20-second army cooldown. |

All twelve are rank one, unique, limited to three per officer, and validated against
archetype category/role/formations. Commander lists are defensively copied; transient
activation state belongs to the battle regiment and resets on restart. Strongest
aura only, with a .45/s cap. Swift Reform can lower formation duration to 40% of
base; manoeuvre floor .4, cohesion recovery cap 1.8, scatter floor .45, combined
charge-shock cap 1.8, and upgraded pursuit cap 1.8 preserve valid stacking. Shared
pursuit casualty budgets and charge-instance locks remain. Bonuses use existing
combat/terrain/morale/movement calculations and spatial queries.

Examples include Prussian infantry + Drillmaster + Rolling Volley/Swift Reform;
Uhlans + Firebrand + Controlled Charge/Relentless Pursuit; woodland skirmishers +
Pathfinder + Woodland Ambush/Harassing Fire; and horse artillery + Artillerist +
Mobile Battery/Calculated Fire. No combination-specific bonus is scripted.

## Results and controls

The native report reproduces the Python report's read-only data model. Army totals
distinguish lost, surviving, effective, destroyed and escaped troops. Per-regiment
and grouped-archetype tables support army filters, sorting and pagination. Select a
regiment row for its commander, abilities, morale, cohesion, charges, routs and
rallies. Export saves the frozen report as JSON. Caused casualties include friendly
fire; escaping does not count survivors as killed. Counters are retained per unit,
so the bounded transient event queue cannot truncate battle totals.

- The bottom order bar shows illustrated commands for the selected friendly
  unit. Each button shows its shortcut in the upper-left corner. During deployment the bar shows
  formation commands, and while paused the Step button advances one tick.
- For artillery, click **Hold fire** / **Fire at will** or press **Y** to
  switch the selected battery’s fire policy. Fire at will uses the normal
  targeting and reload rules.
- Tab: report; Tab/Escape closes it.
- F5 or R: same-seed restart. F6: new combat seed. F7: edit setup.
- B: infantry charge. U: cavalry pursuit. 5/6/7: cavalry walk, trot and gallop.
- Hold right mouse on ground, drag toward the desired front, release to commit.
  The initial click fixes the destination; an 8-pixel deadzone preserves ordinary
  click-to-move. A plain movement click keeps automatic facing; a plain deployment
  click preserves the existing heading. Releasing outside the battlefield, losing
  focus, resizing or cancelling clears the ghost without issuing an order.
- Deployment: right-click/drag to place and face; L/J/K formations; Space to start.
- A selected ranged regiment shows its nominal weapon radius and highlighted
  forward firing arc in Live and Replay modes. This is a geometric envelope, not
  a guarantee of visibility or a clear friendly firing lane. Melee-only cavalry
  has no weapon-range ring.
- Alt + middle drag tilts down to 0° (parallel to the ground). The eye stays above
  terrain; minimum tilt can be tuned in Camera settings.
- Existing camera, pause/speed, move/attack, fire control and replay controls remain.

## Headless use and validation

```bash
bash tools/dotnet.sh test godot/Simulation.Tests
.venv/bin/pytest -q
bash tools/godot.sh --headless --script tests/test_sandbox.gd
bash tools/godot.sh --headless --script tests/test_menu.gd
bash tools/godot.sh -- --combat-scenario=infantry-bayonet --paused
bash tools/godot.sh -- --combat-scenario=upgraded-combined
bash tools/dotnet.sh run --project godot/Simulation.Runner -c Release -- \
  --battle-config saves/custom-battle.json --duration 1200 \
  --output /tmp/custom-battle.json --report /tmp/custom-report.json
```

`--battle-config` loads a standalone recipe. `--report` exports frozen statistics
alongside the runner's existing snapshots/benchmark output. The runner reports a
timeout as inconclusive; it does not manufacture a winner. Regenerate reference
data intentionally with `.venv/bin/python -m migration_tools.sandbox_reference`.
It reads Python gameplay without modifying it and regenerates the upgrade registry,
45 numerical probes, terrain fixtures, and two demonstration scenarios.

Validation includes native tests for all twelve effects, activation conditions,
stacking, recovery/impact locks, transactional placement, independent restart
state, signed terrain seeds, all legacy presets, and frozen report accounting.
Godot checks cover menu/setup/deployment/picking/start/results/rematch/file roundtrip,
ability assignment, small windows and returning to replay. Existing movement,
combat, dynamics, artillery, AI, camera and replay tests remain.

## Current limits

This is a battle sandbox. Abilities are selected freely before combat and have no
campaign acquisition, cost or persistence between separate recipes. There is no
mid-battle save/resume. The deployment controls edit existing regiment positions,
facing and formation; counts and terrain are edited in setup. Regimental names and
starting strengths are preserved from files but do not yet have separate text
editors. Native-only orders/autonomy metadata are not all expressible in the Python
order enum. Local AI steering retains its existing limitations. Campaign, campaign
save compatibility, Windows and packaged exports remain outside this change.

## Measured validation

The final suite passes **475 xUnit tests** and **672 Python tests**. Native Godot
checks pass: 6 menu, 41 sandbox, 21 AI, 40 artillery, 36 dynamics, 39 combat,
39 movement, 74 viewer, 58 camera and 60 replay assertions. Builds are clean and
the .NET editor imports/exits without errors. GPU setup/deployment/report layout
was inspected at 1280×800 and 800×600.

Two-run release headless means for 12/24/36/60 regiments were
**.409/.835/1.351/2.388 ms per tick**, with p95 **.620/1.178/1.906/3.330 ms**.
Checksums agree between repeats. A 60-regiment GPU sample at 4× speed, 800 m camera
span and 32 figure slots per regiment averaged **15.94 ms/frame (~63 FPS)**,
p95 26.77 ms, with 1,431 visible figures. These whole-frame measurements include
simulation and rendering, and are observations on the development GTX 1080,
not hardware-independent guarantees. The upgraded 12-regiment combined-arms run
finished by morale victory in 319.5 simulated seconds. Detailed measurements and
limitations are in [MIGRATION.md](../MIGRATION.md).


The follow-up tactical-controls validation adds 42 checks covering filtered unit
selection, symmetric additions and limits, press/drag/release arrival facing,
read-only/invalid ghosts, camera rotation, hill picking/grounding, cancellation,
resizing, cached weapon ranges, replay ranges and level-camera terrain clearance.
The original 475 native tests and 672 Python tests still pass.


## Melee retention and 2D/3D views

Nearby units can enter [local melee](COMBAT.md) at 6 m of clear model
contact and retain the front to 8 m. Actual strikes have shorter reach.
Routing and disengagement remain mobile.

**2D view** switches the current battlefield renderer; **3D view** switches back.
The same battle/replay object, seed, clock, frame pair, selection, queued orders,
pause and speed are retained. Live combat, manual movement/facing, formation
controls, deployment, results and replay seeking use the same HUD. 2D camera
controls: WASD pan, middle drag, cursor-centred wheel zoom, Home to fit, F to focus
and C to follow. 3D camera state is retained separately. The terrain raster is
cached between switches, and only the active renderer advances its camera; neither
renderer advances the simulation independently.

Validation: **482 native tests**, **672 pytest tests**, the existing Godot regression
scripts, and **22 new shared-view assertions** pass. The shared-view tests also run
on the actual GPU, covering retained live/replay state, queued commands, 2D picking,
oriented movement, deployment and returning to 3D.

## Battlefield Designer

In **Custom Battle**, set the map size and base terrain, then choose **Design
map…**. Use **Open Field** for a blank starting map, choose a generated preset
to reshape it, or use **Load file** to edit the map in a saved battle.

Use the icons at the top of the left palette to browse **Buildings**,
**Natural features**, **Rivers**, and **Roads**. Choose an illustrated option
to activate its tool. **Select / Move** is available in every category.

- With **Woodland** or **Wheat field**, click the corners of an outline,
  then right-click or choose **Finish path**. The outline determines woodland
  density or field cover as well as what you see in the battle. Inward bends
  are supported. Edges must not cross.
- With **Hill / Hollow**, click and drag up to raise ground or down to lower
  it. Higher **Steepness** makes new hills and hollows narrower for the same
  elevation change. Drag from an existing hill's centre to change its height.
- With **Main road**, **Track**, or **River**, hold and drag as with a pen.
  Releasing commits the path and simplifies near-straight samples while
  keeping bends. For precision, click successive points and right-click or
  choose **Finish path**.
- Place buildings and defensive works with a click. Draw
  hedges and pond shorelines with successive clicks. A pond shoreline needs
  at least three points and must be convex. Set its water level above the
  underlying terrain or add a shallow hollow. The sidebar can fine-tune
  selected features.
- Click on a river to place a bridge or ford. The initial crossing runs across
  the nearest river segment. Adjust its length or angle if the banks curve.
  The simulation requires both ends to reach dry ground.
- Use **Select / Move** to drag a feature. Drag the white handles to adjust
  individual path points. Middle-drag pans the map.
  The dashed lines mark the inner deployment limits. Deleting a river also
  deletes its crossings. Undo restores both.

Turn on **Heightmap layer** for direct ground edits. Choose **Raise**, **Lower**,
or **Smooth**, then set the brush diameter and strength. Paint a stroke to make
slopes, hollows, embankments, or gradual transitions. The colour preview and
cursor readout show the composite ground height before river and crossing
geometry is applied. One undo removes the whole stroke. Toggle the layer off
to return to the feature tools.

These edits add elevation offsets to both generated terrain and placed hills.
They are saved in the battle recipe on an approximately 20 m grid. The C#
simulation blends between points, so the sculpted ground affects movement,
line of sight, and projectile impacts. Existing river channels and crossing
surfaces retain their own elevation rules.

Custom Battle and Battlefield Designer each use the full game screen. The
designer’s **Custom Battle** button returns to the army setup. **Use map**
returns with the current draft applied. File choosers open only when needed.

Choose **Orchard** under **Natural features** and draw its outline as you would
for sparse forest. Orchards use the same default density (0.35) and woodland
rules, with shorter trees and rounded crowns in the 3D preview and battlefield.

Choose **Dense forest** (0.90 density) or **Sparse forest** (0.35 density)
and draw its outline. The Buildings palette includes a church, tavern, timber
house, and brick house. Click a building, crossing, or defence with
**Select / Move**, then scroll to rotate it in 15° steps. **Ctrl + scroll**
zooms while an object is selected. Rotation participates in Undo and Redo.
Wheat surfaces follow the rendered terrain triangles on slopes.

**Use map** validates the draft against the simulation's terrain rules and
returns to Custom Battle. It resets deployment positions for the edited map.
**Save file** keeps the map in the battle recipe. **Deploy armies** opens the
map in the live battle. Changing the terrain seed, dimensions, or preset
replaces the layout, as does **Regenerate terrain**. The map editor is
top-down. Use live deployment to inspect the result in 3D.

Toggle **3D preview** to inspect the draft beside the editor. It refreshes
after edits. Left-drag in the preview to orbit, middle-drag to pan, and scroll
to zoom. Invalid terrain keeps the last valid preview visible while you fix it.

### Standalone maps and campaign terrain

Use **Save map…** and **Load map…** inside the designer to work with maps
independently of Custom Battle recipes. A standalone file contains the
battlefield dimensions, relief, heightmap, environment, and weather. It can
be saved straight from the editor, before applying it to any army. **Use map**
applies the terrain and dimensions to Custom Battle and keeps the selected army
compositions.

The designer accepts any number of buildings, rivers, crossings, roads,
defences, wheat fields, hedgerows, and ponds within the map file size and
terrain spatial-index limits. Each feature must have valid geometry.

For campaign work, choose an encounter from **Open campaign map…**. Save the
edited map under its suggested filename in [the campaign maps
directory](../simulation_data/campaign/maps/README.md), then rebuild with
`bash tools/dotnet.sh build godot/Quiberon.csproj`. Campaign terrain files are
embedded in the simulation. The same override is used by Godot and headless
campaign runs, and the encounter keeps its authored dimensions, objectives,
armies, and orders. Test crossings and spawn locations after changing them.

### Flexible regiment movement

Custom battles use model movement for every active regiment. Each available artillery gun has
its own route. Batteries retain their limbering and deployment delays, and
mounted regiments retain charge acceleration, momentum and pursuit speed
limits. Riders and guns require more clearance than infantry. A move across a river selects a permitted bridge or ford
with reachable approaches, or follows the crossing explicitly requested by
the order. Each soldier, rider or gun routes through a reachable part of the opening and
continues from the far bank to their ordered slot. There are no assembly
positions at either end. Regiments of the same category and clearance share
the static obstacle graph for the battle. It includes corners around buildings
and waypoints beyond pond shorelines so soldiers can detour and reform on the
far side. If the formation centre is over an obstacle when an order changes,
soldiers plan from their own locations. The viewer hides a current-position
outline that would overlap impassable terrain and still shows the soldiers.
Soldiers, riders, and guns use circular clearance against ponds so a change of
heading on the bank cannot widen their footprint. A stalled straggler can
find a new route to its slot even after reaching its last waypoint.
When a direct crossing approach or
exit is obstructed, the first route request builds a shortest-path tree for
that lane endpoint. Subsequent soldiers connect their own position or
destination slot to a reachable corner and follow the cached path. The
crossing's speed and cohesion settings still
apply, and swept checks keep soldiers within the usable surface. Oncoming friendly columns wait at narrow bridges under 24 m
wide when the span is occupied by traffic coming the other way.

Eligible infantry use flexible paths as they close on an attack target.
When they can fire from their position, they walk to new firing slots if
they need to change facing. Survivors keep their positions and paths when
the unit takes casualties while using flexible movement. Close contact and
routing keep the same agents. Retreats use the morale system's escape
heading and flexible terrain routes. If the heading leads to an unusable
route, the regiment tries nearby headings along the bank or toward another
field edge. The flexible route planner normally uses one crossing per order.
Independent companies can split a battalion across several sites
on the same river. Use separate move orders for a
route that spans multiple rivers or requires intermediate waypoints.

In loose formation, infantry deploy in staggered ranks with individual forward
and sideways offsets. Each regiment has a repeatable pattern that rotates and
translates with its orders. These are the simulation positions used by round
shot and melee, and generating them consumes no combat random draws.

At soldier-detail zoom, custom battles show one model per surviving infantry
soldier or cavalry rider. Artillery uses gun models. The `--figures=N`
launch option caps the figure count for performance comparisons.


An eligible infantry regiment uses individual movement for a bayonet charge
approach. Charge momentum and impact use the existing regiment combat
rules. [Live melee figures](VIEWER_3D.md#live-melee-figures) spread along the
contact line and regroup as combat ends. Combat uses simulation positions.

Both armies use flexible movement in the campaign and Custom Battle,
including specialist infantry and artillery. Infantry and cavalry have one
movement agent per surviving soldier or rider. Artillery has one agent per
operational gun. The 240-soldier limit applies to the dedicated movement
trials. Campaign convoy wagons follow authored waypoints with the same model
navigation. Turning off independent companies changes how units organize
their files and fire. All layouts still use model movement and contact.

### Company movement for line infantry

Company movement is enabled by default in Custom Battle and applies to
line infantry and grenadiers in Custom Battle and campaign encounters.
This includes Standard Line Infantry, Commonwealth Regular Infantry,
Prussian Line Infantry, Revolutionary Line Infantry, and Russian Musketeers.
Each battalion has four persistent companies sized to its starting strength.
A full-strength 240-soldier battalion has 60 soldiers per company.
French Royal, Prussian, and Russian grenadiers each field 200 soldiers
in four companies of 50. They use the same line, column, and square drills.
The Custom Battle checkbox is saved as `battalion_companies`. Older recipes
with positions that only fit the legacy formations retain their layout.
To convert those recipes, enable the option and redeploy the armies. Select the battalion and use **J** for column
(three files per company), **L** for line (two ranks side by side), or **M**
for square (one outward-facing company per side, three ranks per company).

Companies share routes and use three files during longer moves. Soldiers
keep their company after redirects and casualties, and local steps still
check terrain and contact. A tight approach can use the existing individual
routing when a company route cannot be joined safely. The battalion remains
the unit of command. Square has four outward-facing companies. Column
retains a shared combat footprint.

British Riflemen and Austrian Girardoni Jägers each field a single
60-person company. They start in **Loose** (K). **Line** (L) dresses two
ranks of 28 with the captain, lieutenant, bugler and rear sergeant behind.
Two front sergeants occupy the left end and the file just right of centre.
**Column** (J) marches three abreast. All six posts follow individual
soldiers through formation changes. The bugler carries a brass bugle and
wears an ivory sash. The Haudenosaunee War Party retains its Loose drill.

[Benchmarks and validation](../PERFORMANCE.md#battalion-company-trial-on-newvist)

For a company crossing, the planner checks room for the files from 9 m
before the entrance to 12 m past the exit. It assigns separate lanes where
there is space. Companies in the same battalion can queue for a shared
lane. The company follows the lane onto dry ground before forming up.

### Line infantry company staff

With company movement enabled, each line infantry or grenadier company
assigns six soldiers to posts at the start of battle. This includes
company infantry templates. The grenadier tag selects a fifer. Look for these sashes in **Line** (L), reading
left and right from the soldiers' perspective.

| Sash | Post | Position |
|---|---|---|
| Scarlet | Three sergeants | Front left end, front just right of centre, and behind the ranks |
| Gold | Captain | Behind the ranks |
| Ivory | Line drummer or grenadier fifer | Behind the ranks |
| Turquoise | Lieutenant | Behind the ranks |

### Battalion HQ and colours

Each line or grenadier battalion draws eight more people from its existing strength.
The inner companies each supply a colour officer and a colour sergeant
with a pike. The faction standard and battalion number stand side by side
at the centre, with their guards one rank behind. The central right
company's left sergeant stands beside its standard. The numbered colour
uses the trailing number in the unit name, falling back to battle ID plus
one. Generic units use a coat-coloured standard with an ivory diamond.

The mounted lieutenant-colonel (gold sash) and adjutant (turquoise) ride
behind the colours. A mounted major (ivory) stands at each wing. Each
horse and rider counts as one infantry member for movement and combat.
The HQ and colour party follow their parent companies, including when
terrain separates them. Column and Square use the usual infantry slots,
so horses can overlap nearby models in tight formations.

A 60-person company dresses ranks of 28 and 27, with four company staff
and one mounted officer 1.90 m behind the second rank. A 50-person
grenadier company dresses ranks of 23 and 22 with five behind. Companies starting
with six to eight people only assign company staff. Smaller groups use
ordinary infantry. The 2D view uses sash colours for the individual posts.

Posts stay with the same soldiers through turns, fighting and formation
changes. Rear attacks can hit the staff first. A fallen soldier leaves
the post vacant until the next battle, when assignments are made afresh.
These roles leave volley counts, combat ratings and the battalion's named
commander unchanged.

### Round shot and soldiers

In Custom Battles, round shot sweeps through the live infantry and cavalry
poses. Each struck soldier or rider is removed from the formation and counts
as one casualty. A ball can pass between files or over their heads. A hit
uses the soldier's ground elevation and a body-sized collision volume. The
cannonball loses some energy and can continue through additional soldiers,
including friendlies. Units without individual poses use the formation
collision model, as do gun batteries. Canister, shells and rockets keep
their existing resolution.

Cavalry uses the same shared routing with four squadrons when **Company and
squadron movement** is enabled. Standard Cavalry has 96 riders, 24 per
squadron. **L** forms two ranks and **J** forms a four-file column. Other
cavalry archetypes keep their roster strengths and divide them evenly
between four squadrons at full strength.

### Advance in formation

Select a friendly infantry or cavalry unit during battle and press **N** or
click **Keep formation**. Ordinary movement runs at 65% of its usual pace.
On clear ground, soldiers walk directly to their destination slots, including
when the order specifies a different arrival facing. The current formation
button stays highlighted during deployment and battle. When the footprint
cannot fit along the route, the unit can
use its normal obstacle or crossing paths and reform after the obstruction.
Charge, pursuit and rout movement use their normal pace. Cavalry with
**Keep Ranks** holds its facing on an ordinary ground move unless you set an
arrival facing. On an attack order it turns towards the target while approaching
at 65% pace. The rush uses full charge pace once the usual alignment, run-up,
fatigue and terrain checks pass. The toggle stays selected for the next move.

Infantry that halts to engage a target dresses its assigned ranks before
firing, even if it is already facing the enemy. Troops using **Keep formation**
can fire as soon as they halt if their ranks are still aligned. Troops that
had to break formation for terrain still need to dress their ranks.

### Advance by Fire (8)

Keep **Company and squadron movement** and **Independent companies / squadrons** enabled.
Select line infantry or grenadiers in Line during battle, press **8** or
click **Advance by fire**, then right-click a destination. Press **8** again
for ordinary marching or **N** to replace it with Keep Ranks. Changing
formation clears the setting. The mode modifies movement to a point.
The **V** advance order, targeted attacks, charges and routs keep their
existing behaviour.

On clear ground each company keeps its ranks at 45% of normal line pace.
Moving companies reload at 65% of the stationary rate. A loaded, aligned
company with at least 40 cohesion and a clear target stops for one second,
fires and resumes its march. Losing the lane cancels the halt. Obstacle
detours and crossing files must reform before firing. See company states
in the inspector. Reload values are seconds of work at the stationary rate.

## Independent companies and squadrons

Cavalry uses four squadrons. In Line, select a regiment to inspect each
squadron's riders, cohesion and contact. **N** keeps ranks on clear ground.
Cavalry keeps its gait controls and cannot use Advance by Fire. The regiment
still has one shared charge, pursuit, cooldown and morale state.

Custom Battle and campaign armies use **Independent companies / squadrons**
by default. Line infantry and grenadiers in Line form around buildings and fire in four
groups with separate reloads. Against infantry, engaged companies close
locally while other companies can still fire through safe lanes. Load
**Company Farmhouse** for placement or **Company Wing Contact** for melee.
Load **Company River Crossing** to see a battalion use a bridge and a ford
at once. Select Blue to see how many soldiers in each company are crossing.
Line and Column can use separate routes. In Line, companies that reach
their slots can open fire as the remaining companies arrive.
Load **Company Square** to defend against three directions. Select Blue
to check perimeter closure and the four loads. **M** forms Square, **J**
forms Column and **L** forms Line.
In Line or Square the percentage beside each company's strength is its
cohesion. Compare the four values during **Company Wing Contact**. A quiet
company can recover while its neighbour is in melee. One shared morale
value still governs whether the battalion holds or routs.
See the [company rules and test history](../docs/wiki/company-trial.md)
for geometry, firing, melee, limitations and test commands.
