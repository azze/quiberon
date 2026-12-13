# Battlefield environment

Environmental terrain is implemented in the standalone C# simulation and the
Godot live renderer. It is used by development battlefields and authored
campaign missions. Python combat/replay files and legacy Clear scenarios remain
supported.

## Try it

From the repository root (Godot **4.7.2 .NET**, **.NET SDK 10**):

```bash
bash tools/dotnet.sh build godot/Quiberon.csproj
bash tools/godot.sh -- --live --combat-scenario=environment-vistula --paused
```

The existing Live scenario selector includes eight laboratories:

| ID suffix (prefix `environment-`) | Demonstration |
| --- | --- |
| `river` | Deep water, no crossing |
| `bridge` | Single narrow bridge, mixed categories |
| `ford` | Bridge plus an infantry/cavalry ford |
| `roads` | Line/column/cavalry/artillery road march |
| `defences` | Earthwork and barricade firing positions |
| `rain` | Road march in rain |
| `fog` | Restricted spotting with woodland |
| `vistula` | Broad river, bridge, ford, roads, works and combined arms |

In **Custom Battle**, load **Environment H — Vistula-style crossing laboratory**
from the preset list, edit the armies, choose Clear/Rain/Fog, then deploy normally.
Existing file load/save retains the environmental geometry. Changing the terrain
preset intentionally generates a new battlefield; simply changing weather retains
its features. Custom configurations use the existing version-1 wrapper.

Right-click dry ground on the other bank to route through a suitable crossing.
**Route: Auto / crossing ID** in the top toolbar pins a specific crossing for the
next movement order, including right-drag arrival facing. Select Auto to release
the preference. Infantry explicitly pinned to a wide line waits: issue **Column**
to permit a narrow crossing. Right-click the deck to stop there, or press **H**
to halt during a crossing. Press **Z** or select **About-turn** to reverse facing.
A move order toward the entry bank also reverses the regiment automatically when
the turn and return route fit.

**F8** extends the existing combat debug display with banks, crossing limits and
entry/exit, building and wheat footprints, hedge lines, active route segments,
live crossing occupants, waiting regiment IDs and their blockers. The selected-unit
inspector shows crossing/formation/waiting/blocked-route status and road surface.
Static meshes are retained; debug route geometry is updated only while enabled.

## Authoring and format

Terrain can also define an optional `heightLayer` with an `offsets` array.
Entries are signed decimetres within ±200 m. The dimensions are
`ceil(width / 20) + 1` columns and `ceil(height / 20) + 1` rows, in row-major
order across the whole battlefield. The simulation bilinearly interpolates the
offsets and adds them to the analytic hills before applying river geometry.
The [Battlefield Designer](SANDBOX.md#battlefield-designer) can author this
layer in Custom Battle, and live Godot terrain samples the result from C#.

Coordinates are simulation metres. A position is `{ "x": 600, "y": 400 }`;
facing is radians, zero towards +X, positive towards +Y. Formation width is
perpendicular to facing; depth and crossing length follow facing.

Use the small Python **authoring helper** (it does not run Python combat):

```bash
# Native headless scenario, ready to edit/run.
.venv/bin/python -m migration_tools.environment_maps --map vistula --weather rain --output /tmp/river-battle.json
bash tools/dotnet.sh run --project godot/Simulation.Runner -- --scenario /tmp/river-battle.json --duration 120 --output /tmp/river-states.json

# Existing custom-battle recipe, load with Custom Battle > Load.
.venv/bin/python -m migration_tools.environment_maps --map ford --custom --output /tmp/crossing-custom.json
bash tools/dotnet.sh run --project godot/Simulation.Runner -- --battle-config /tmp/crossing-custom.json --duration 60
```

`migration_tools/environment_maps.py` exposes `river`, `crossing`, `road`,
`defence`, `unit` and `environment` helpers. Change a few endpoints and parameters,
then regenerate a file; no terrain-editor scene or hundreds of points are needed.
`--write-bundled` intentionally regenerates the eight scenarios, twenty benchmark
workloads and custom Vistula preset. To add a permanent Godot laboratory, save a
native scenario in `simulation_data/combat_scenarios/` and rebuild. These JSON files
are embedded by the existing standalone project. Files prefixed `benchmark-` are
excluded from the normal scenario selector.

Both formats accept optional **`terrain.environment`**, with its own `version: 1`.
Native `terrain.hills` / `terrain.forests` keep their old camelCase definitions;
the custom wrapper keeps its existing snake_case hill/forest fields. Environment
keys are camelCase in both. Omitted lists mean empty; omitted weather means Clear.

Example environmental definition (merge under `terrain.environment`):

```json
{
  "version": 1,
  "rivers": [{
    "id": "river", "name": "Test river",
    "points": [{"x": 600, "y": -100}, {"x": 600, "y": 1100}],
    "width": 90, "waterHeight": -0.4, "depth": 2
  }],
  "crossings": [
    {"id": "bridge", "riverId": "river", "position": {"x": 600, "y": 400},
     "facing": 0, "length": 140, "width": 26, "kind": "bridge"},
    {"id": "ford", "riverId": "river", "position": {"x": 600, "y": 650},
     "facing": 0, "length": 140, "width": 42, "kind": "ford",
     "fordDepth": "moderate", "speed": 0.45, "cohesionPerMetre": 0.10}
  ],
  "roads": [{
    "id": "main", "name": "Bridge road", "width": 10, "surface": "mainRoad",
    "points": [{"x": 100, "y": 400}, {"x": 600, "y": 400}, {"x": 1100, "y": 400}]
  }],
  "defences": [{
    "id": "work", "position": {"x": 850, "y": 400}, "facing": 3.141592653589793,
    "width": 90, "depth": 3, "kind": "earthwork", "protectionDepth": 36,
    "musketExposure": 0.70, "chargeResistance": 0.65
  }],
  "weather": {"type": "clear", "visibilityLimit": 180}
}
```

IDs must be globally unique within the environmental definition. Crossings must
reference a river, have their centre in it, and both endpoints on dry banks.
`permitted: ["infantry", "cavalry", "artillery"]` overrides category defaults.
A native move order may include `viaCrossing: "ford"`; the custom placement-order
wrapper uses `via_crossing`. Unknown crossing IDs are rejected.

## Farms, wheat and hedgerows

The optional lists `buildings`, `wheatFields` and `hedgerows` are available in
version-1 `terrain.environment` data. Both Godot views place them from the
authoritative definitions. Distances, widths and heights are metres and facing
is in radians. A rectangle's `length` follows its facing and its `width` runs
across it.

```json
{
  "version": 1,
  "buildings": [{
    "id": "farmhouse", "kind": "farmhouse", "position": {"x": 615, "y": 153},
    "facing": -0.2, "width": 13, "length": 25, "wallHeight": 4.3, "roofHeight": 3
  }],
  "wheatFields": [{
    "id": "wheat", "position": {"x": 641, "y": 220}, "facing": 0.1,
    "width": 54, "length": 108, "musketExposure": 0.96
  }],
  "hedgerows": [{
    "id": "wheat-hedge", "points": [{"x": 574, "y": 239}, {"x": 605, "y": 248}, {"x": 653, "y": 256}],
    "width": 3.4, "height": 1.35, "musketExposure": 0.94
  }]
}
```

| Feature | Gameplay |
| --- | --- |
| Building | A solid oriented footprint. Formation movement can detour around it. Sight and artillery use the walls and gabled roof above the terrain at the building centre. Visual styles include `farmhouse`, `barn`, `storehouse`, `cottage`, `manor`, and `windmill`. The windmill's rotating sails and building chimneys are decorative. |
| Wheat | Passable ground with full visibility. Incoming musket and rifle hit probability uses `1 − (1 − musketExposure) × overlap fraction`. The overlap is based on the defender's formation footprint. |
| Low hedgerow | A strip per polyline segment. Infantry on the opposite side from the shooter receives the exposure multiplier if the shot crosses the strip within 16 m of the defender's centre. Regiments can move and see through a hedge. Hedge height controls the 3D profile and accepts 0.4–1.65 m. The rendered strip follows the terrain surface. |

For wheat and hedges, `musketExposure` ranges from `0.90` to `1`. Lower values
give stronger cover. Wheat, hedge and defensive-work exposure use the strongest
applicable modifier. Charge resistance still comes from defensive works.
Omit any unused list. Ids share the existing environment namespace.

On [The Frontier](../docs/COMMONWEALTH_CAMPAIGN.md#the-frontier-countryside), the
farmsteads also use ordinary `roads` entries for cart tracks and
`terrain.forests` entries for copses. For gentle relief, use broad elevation
features in `terrain.hills` with small positive and negative `height` values.
All 3D maps bake low-contrast seeded grass shading at load time. Farm plots
add their own crop tones and furrows.

### Skies and the 3D horizon

Clear weather uses a blue sky and scattered clouds. Rain uses an overcast
sky and world-space streaks across the 3D viewport. The shader animates
fixed world grids and draws nearby cells, so the camera can pan across the
rain. Orthographic views blend two grid scales to keep rain visible when
zoomed out. Terrain and buildings occlude streaks through ordinary depth
testing. Fog uses a diffuse sky and distance fog. Legacy recordings default
to Clear.

The 3D renderer extends the terrain beyond the map into distant hills. The
extension begins with the playable mesh's edge heights, normals and colours,
then blends into a procedural landscape. It is rebuilt when the map changes.
The simulation, orders, and picking still use the original battlefield
bounds. The 2D view continues to show those bounds, and authored roads and
waterways remain within the scenario geometry.

## Rivers, footprints and navigation

Standalone ponds use the optional `terrain.environment.ponds` list. Each pond
has an `id`, a convex shoreline in `points` (3–64 vertices), and a flat
`waterHeight`. Place the shoreline along the desired elevation contour. The
authored ground is the pond bed. The water surface appears in both views and
uses the same footprint for projectile impacts and impassable terrain.

A river is a polyline. Supply `widths` with one full width per centreline point
for tapered banks, or use `width` for a uniform corridor. Each segment is a
cached convex polygon spanning its two rounded ends. The exact same polygons are
exported for water rendering (clipped only to battlefield bounds). A static 100 m
spatial index filters overlap tests. Each feature's geometry is validated.
Split very long diagonal polylines to reduce the number of grid cells they cover.
There is no hydrology, swimming or independent Godot navigation/physics layer.

Set `flowSpeed` above zero to show flow from the first centreline point to the
last. Godot animates streaks along the river in 3D and draws current arrows in
2D. Flow speed is a visual rate in metres per second.

The whole **oriented formation footprint**, with 0.1 m clearance, must remain dry
or have all water-overlap geometry inside a permitted crossing rectangle. Swept
translation and bounded angular subdivisions check the area traversed, including
turns; movement cannot tunnel over narrow water. Separation and formation changes
are guarded as well. Invalid steps restore the previous safe pose and cancel
stored charge momentum. A bounded, swept clearance step can back a formation away
from a bank to make turning possible. Invalid initial/deployment footprints are
rejected, not teleported onto the far bank.

Crossings expose entry/exit points and a distance-only visibility graph. Dry links
are joined to compatible crossing edges using deterministic Dijkstra selection;
fords have twice the route cost per metre. Dry links use the travelling
regiment's footprint, and approach points use the first dry setback with
turning clearance. Columns centre on the approach before lining up with the
deck. A preferred crossing constrains its river and allows crossings on other
rivers. Changing the preference replans on dry ground, even when the destination
is the same. An unreachable route retries at most every three simulated seconds
for unchanged goals.
Routing units use reachable, bounded movement along a bank when no crossing route
exists. Normal threat-based fleeing and escape rules remain in use.

This is **local mechanical navigation**, not a bridge assault planner. It does
not choose a strategically safe crossing, coordinate armies, or solve intricate
concave-bank mazes. Author broad, clear approaches and keep the approach nodes
inside the map. Infantry without an allowed Column cannot use a narrow crossing.
The player can deliberately approach another crossing or pin it in the toolbar.

Custom Battle and the Map Designer preview grade custom rivers on both sides
of the waterline. The submerged shelf blends into the bed over 20% of nominal
river width (1–12 m). Dry ground meets the water surface, rises toward the
bank crest halfway across `bankWidth`, and blends back into local terrain at
the outer edge (32 m by default). Adjust **Bank width (m)** on a selected
river to lengthen or shorten the slope. These heights feed both gameplay and the 3D
terrain grid. Crossing permissions still follow the river outline. Set
`smoothBanks: false` on a river to retain the original bank profile.
Standalone scenarios and campaign definitions can opt in with `smoothBanks: true`.

For the original bank profile, set a river's `bankHeight` (metres of relief at the shore)
and `bankWidth` (metres over which the relief fades back into the original
ground). The Vistula uses **3.2 m** and **32 m**. Relief follows the actual water
polygons on both sides. It fades around bridge and ford approaches so the route
surface retains its grade. Elevation, sight lines and rendered terrain share
the same height data. A river without a bank height uses its existing terrain.

### Bridges and traffic

A bridge is a traversable oriented rectangle, with surface height defaulting to
water + **0.55 m** (override `surfaceHeight`). Visible deck/rails match its width
and length. Bridge movement factor defaults to **0.85**. All three categories are
permitted by default.

Infantry uses its existing **timed Column** change (base seven seconds, existing
traits apply), never an instantaneous width reduction. A 26 m bridge accommodates
the 22 m infantry column plus clearance. Pinned lines wait for a player formation
order. Cavalry and artillery need **four simulated seconds** to enter compact
travel footprints, **12 × 60 m** and **12 × 42 m** respectively, when their ordinary
width does not fit. They take four seconds to reform once safely clear. Artillery
retains limber/setup/reload state and cannot fire in compact transit.

A route across a bridge gives a regiment a dry approach and a landing. The
approach belongs only to that formation. A distant artillery battery can plan
its route first and a nearby column can still enter ahead of it. Entry is decided
locally when the leading rank is within **5 m** of the deck. The whole travelling
footprint must fit. Long columns keep moving until their rear ranks have turning
room on the landing.

Friendly columns heading the same way can follow as space opens on the deck.
Oncoming friends with conflicting footprints yield on their own bank. After
**8 simulated seconds** of local waiting, the opposing bank gets a turn when
existing traffic clears. Physical occupants come from active regiment footprints
each tick. A destroyed or withdrawn regiment releases its space immediately.
A live regiment holding the deck or landing can block entry. Enemy occupation
uses ordinary combat.

Navigation compares a normal wheel to an about-turn plus any remaining wheel
toward the next waypoint or arrival facing. It reverses only when that saves time
and the remaining turn fits the terrain. On a bridge it checks the route to
the bank before reversing. An about-turn exchanges the front and rear ranks in place. It takes **40%** of
the normal time to wheel 180°, up to **3 seconds**, rounded up to a simulation
tick. The formation holds that footprint during the turn. A regiment cannot
start the manoeuvre in melee, while reforming or while routing or rallying.
Unless it has a pending move, it holds its new facing after the turn.
A battery that stops on the deck stays limbered. A regiment turning back can
use the entry bank as its exit, subject to the usual spacing and enemy contact.

The headless suite covers distant orders, casualty removal at the front and
middle of a column, two-way traffic, oblique decks and a full AI approach to
the campaign bridge. On the Vistula, use **F8** to distinguish a regiment
waiting for a particular friend from one reforming or turning at the bank.

### Fords

Fords use the same actual crossing rectangle. Default **moderate** depth permits
infantry and cavalry; **shallow** additionally permits artillery. Permissions are
configurable. Default speed is **0.45**, with **0.10 cohesion loss per metre** of
movement added while the footprint overlaps water. Stationary units do not receive
movement disorder. Full-footprint width requirements still apply.

A legal straight or diagonal movement order through shallow ground uses the
ordinary destination, including destinations inside the ford. Orders can change
in the water. For an indirect approach the crossing graph guides the regiment
towards the ford, and local steering can pass a stationary friend on either side
when the footprint fits. There is no direction queue in the shallows. In 2D
and 3D the pale gravel bed shows the intersection of the authored ford and
the actual river polygons. The bank markers identify both ends.

While fording, charge distance resets to zero and momentum is capped at **0.15**;
crossing navigation cancels charge/pursuit acceleration in favour of marching.
Cavalry must clear the crossing and prepare a genuine subsequent charge. Fords do
not give musket cover or arbitrary damage immunity.

## Terrain elevation and presentation

The river bed is water height minus depth; ford ground is water height minus
0.15 m by default. Bridge deck elevations override the bed. Native terrain and
ballistics query these same definitions; bank gradients use central 1 m sampling.
The Godot river terrain is sampled from C# at **5 m** spacing, increased only for
the approximately 196k-vertex budget, with the existing triangular interpolation.
Soldier placement and picking override bridge deck height exactly. Bank edges are
therefore visually smoothed at grid resolution; narrow/strongly angled features
can have small visual edge differences. The authoritative polygon always governs
passability. Hills/forests retain their existing formulas and data.

Round shot can fly over water. A low shot striking water loses its remaining
energy and emits `projectile_water`; it does not ricochet off deep water. Gravity,
flight, formation collisions and friendly fire otherwise use the existing system.
Bridges have a ground/deck collision surface. Trees are not placed in river water.

## Roads and tracks

A road is a polyline strip. Benefits use distance to its centreline and alignment
with the segment (absolute heading dot product **> 0.85**). Marching along it:

| Category / formation | Main road | Track |
| --- | --- | --- |
| Infantry Column | ×1.08 | ×1.036 |
| Infantry Line / Skirmish | ×1.00 | ×1.00 |
| Cavalry marching | ×1.05 | ×1.0225 |
| Artillery | ×1.20 | ×1.09 |

Optional `multiplier` is bounded 0.8–1.15; total road benefit is capped at ×1.25,
and total terrain speed at ×1.30. Slope, forest, formation and congestion still
apply. Charging receives no marching road bonus. Road navigation is not a network
planner; units benefit naturally when their path lies along the strip.

The 3D renderer joins bends and draws worn wheel paths and softer verges over
the same terrain surface. The Two Eagles post road and its five branches use
this shared road geometry in both battlefield views.

## Directional works

Earthworks and barricades share configurable mechanics and have distinct simple
meshes. Their facing points **towards the protected approach**. A defender must be
stationary, combat-effective, cohesion at least **45**, not changing formation,
not in Skirmish, facing within **45°** of the work, fully behind its front edge,
within `protectionDepth`, and fit its frontage. The attacker must be on the front
side within the forward **60° half-cone**. The strongest applicable modifier wins;
works never stack.

Default musket exposure is **×0.70**. Default frontal cavalry impact/casualty/
cohesion/shock factor is **×0.65** and additionally requires Steady morale. A
Shaken organized unit can still use physical musket cover. Rear/flank attacks,
moving/disorganized formations or incompatible positions receive no bonus.

**Works are not projectile colliders.** An earthwork does not magically absorb
cannonballs or grant artillery immunity. Physical barrier collision, fortification
construction/destruction and an AI occupation planner remain future work.

## Constant weather

| Preset | Authoritative effect | Presentation |
| --- | --- | --- |
| Clear | Exact legacy movement/reload/LOS path when no new features exist | Original light/terrain |
| Rain | Off-road infantry ×0.90, cavalry ×0.88, artillery ×0.80; firearm reload ×1.08, artillery reload ×1.03 | Dimmer light and a world-space rain field drawn in one instanced batch |
| Fog | Default hard visibility limit **180 m**; beyond 55% of limit transmission fades from 1 to 0.35 at limit | Distance atmosphere; unobserved enemies hidden from 3D/2D/picking/markers |

Rain increases existing movement-disorder loss by **×1.12**, plus **0.004 cohesion
per off-road metre**. Main roads remove **80%**, tracks **40%** of the wet movement
penalty/additional flat disorder. Rain uses reload alone for firearm effects: no
additional random misfire, accuracy or gravitational penalties.

Weather parameters are fields of `weather` (`infantryWetSpeed`, `cavalryWetSpeed`,
`artilleryWetSpeed`, `firearmReload`, `artilleryReload`, `wetDisorder`,
`visibilityLimit`), with validated modest bounds. Weather is immutable per battle.
Fog combines with hill/forest LOS and applies to manual/automatic targeting,
including artillery acquisition. Existing artillery spotter/obscured-fire rules
remain subject to the distance limit; **a projectile already in flight can travel
beyond it**. The AI uses existing detected/last-contact behaviour, not a new
intelligence system. The viewer uses Blue's army LOS; this is not persistent
fog-of-war or a recon campaign system. Fog density compensates for tactical camera
height so close friendly units remain readable.

## Validation and measurements

```bash
bash tools/dotnet.sh test godot/Simulation.Tests
.venv/bin/python -m pytest -q
bash tools/godot.sh --headless --script tests/test_environment.gd
# Actual GPU / visual checks (not --headless):
bash tools/godot.sh --rendering-method gl_compatibility --script tests/test_environment.gd -- --test-capture

bash tools/dotnet.sh build godot/Simulation.Runner -c Release
.venv/bin/python -m migration_tools.benchmark_environment --repeat 3
.venv/bin/python -m migration_tools.benchmark_live --environment river --frames 600
```

All headless regression suites, deterministic scenario runs, actual measured
performance, Clear-reference comparison and remaining limits are recorded below.

### Recorded validation (6 November 2026)

- **551 .NET tests passed**, including 39 environmental cases added to the 512-test
  baseline. Existing movement/combat/RNG reference fixtures remain intact.
- **674 Python tests passed**; no Python simulation files were changed.
- **537 Godot checks passed across 14 scripts**, including 28 environment checks.
  These exercise live/native geometry, wet/fog presentation, hidden enemies, custom
  weather/save/load, crossing selector, terrain mesh retention, 2D switching,
  existing camera controls and Python replay seeking. The 28 environment checks
  also passed in the real X11/OpenGL renderer on the GTX 1080, with screenshots.
- All eight lab states/events/random streams reproduced exactly across repeated
  headless runs; invariants check every active footprint against water each step.
  Native and custom files produced by the documented authoring commands ran
  successfully in the standalone runner.
- Geometry/interaction coverage includes swept water exclusion; pinned lines;
  timed infantry/cavalry/artillery passage; opposite friendly traffic and stale
  queue cancellation; selected fords; two-river routing; ford permissions/charge
  momentum; routing along banks; stationary rain recovery; reload ratios; fog AI
  acquisition; actual volley/charge protection and unshielded physical shot;
  water impacts; save compatibility and exact Clear traces.

### Headless performance

Ryzen 5 7600X3D, .NET 10 Release. Each row is the median of three independent
70-simulated-second runs (100 warmup ticks, 600 measured ticks, fixed seed 1796).
These are **movement-heavy matched initial workloads** with the existing combat
systems enabled and explicit march orders. Different obstacles change subsequent
positions/contact, so timings are not a pure isolated geometry microbenchmark or
an AI/combat throughput claim. Initial inputs are shared across variants; AI
planning is not measured in this matrix. Allocation totals include the complete
native tick, not just environmental work.

| Regiments | Map | Mean ms/tick | p95 ms/tick | Ticks/s | KiB allocated/tick | Geometry queries | Route plans |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 12 | baseline | 0.226 | 0.229 | 4421 | 67 | 0 | 0 |
| 12 | river | 0.383 | 0.424 | 2609 | 162 | 170 | 12 |
| 12 | roads | 0.245 | 0.248 | 4066 | 76 | 16742 | 0 |
| 12 | rain | 0.231 | 0.242 | 4312 | 75 | 16742 | 0 |
| 12 | fog | 0.235 | 0.237 | 4243 | 68 | 0 | 0 |
| 24 | baseline | 0.500 | 0.545 | 1997 | 136 | 0 | 0 |
| 24 | river | 0.936 | 1.324 | 1067 | 338 | 1755 | 24 |
| 24 | roads | 0.530 | 0.575 | 1885 | 154 | 33484 | 0 |
| 24 | rain | 0.522 | 0.581 | 1915 | 153 | 33484 | 0 |
| 24 | fog | 0.513 | 0.562 | 1946 | 138 | 0 | 0 |
| 36 | baseline | 0.772 | 0.922 | 1294 | 214 | 0 | 0 |
| 36 | river | 1.107 | 1.840 | 903 | 487 | 1831 | 36 |
| 36 | roads | 0.824 | 0.982 | 1212 | 241 | 50226 | 0 |
| 36 | rain | 0.853 | 0.991 | 1171 | 240 | 50226 | 0 |
| 36 | fog | 0.922 | 1.048 | 1084 | 222 | 0 | 0 |
| 60 | baseline | 1.255 | 2.224 | 797 | 368 | 0 | 0 |
| 60 | river | 1.171 | 3.209 | 853 | 791 | 2135 | 60 |
| 60 | roads | 1.195 | 2.295 | 836 | 406 | 83704 | 0 |
| 60 | rain | 1.218 | 2.138 | 821 | 411 | 83704 | 0 |
| 60 | fog | 1.607 | 2.319 | 622 | 390 | 0 | 0 |

Query counts are diagnostic geometry calls/narrow-phase work, not an isolated
query timer. Static grids reject dry swept bounds before hull/clip allocation.
This measured change reduced the 60-regiment river workload from approximately
1,200 to **791 KiB allocated per tick**; clip/hull buffers near water and the
existing general movement/combat collections remain allocation hotspots. Fog
rejects out-of-range pairs before allocating LOS cache entries or sampling terrain.
No authoritative ticks are dropped.

[Raw final headless reports](../benchmark-results/environment-after.json),
[pre-change same-input baseline](../benchmark-results/environment-before.json).
The latter is one run per count, not an equally repeated benchmark; timing varies
with JIT/scheduling and should not be interpreted as a precise speed regression.
Here are the observed values rather than a claimed speedup:

| Regiments | Before Clear mean ms | After Clear mean ms | Final state / RNG match |
| --- | ---: | ---: | --- |
| 12 | 0.223 | 0.226 | Exact |
| 24 | 0.571 | 0.500 | Exact |
| 36 | 0.765 | 0.772 | Exact |
| 60 | 1.589 | 1.255 | Exact |

All four matched final positions, strength, morale, cohesion, routing/withdrawal
states and random-draw counts exactly. Whole-snapshot hashes differ because the
new optional environment DTO adds serialized fields; they are not used as an
incorrect cross-version determinism comparison. Within-version repeated benchmark
hashes match. New terrain/weather rules have no Python equivalents yet; existing
Python movement/combat fixtures provide legacy regression coverage.

### Actual Godot rendering

X11, NVIDIA GTX 1080 (driver 580.196.07), Godot 4.7.2 .NET, OpenGL compatibility,
shadows, 32 decorative figures per regiment, 800 m camera span, 4× simulation.
Each run measures 600 frames after 300 simulation warmup ticks. Vsync is disabled.
Frame values are complete frame times, not console tick timings. Each terrain
mesh was built **once**; no snapshot backlog/cache accumulated (ordinary fixed-step
fractional debt remains below one tick). Fog renders fewer soldiers, so its FPS
must not be presented as an equal-visible-load optimization over Clear.

| Regiments | Map | Mean frame ms | p95 frame ms | FPS (1000/mean) |
| --- | --- | ---: | ---: | ---: |
| 12 | baseline | 2.41 | 4.22 | 414 |
| 12 | river | 2.60 | 4.57 | 385 |
| 12 | roads | 2.43 | 4.20 | 412 |
| 12 | rain | 2.49 | 4.24 | 401 |
| 12 | fog | 1.71 | 3.53 | 586 |
| 24 | baseline | 4.61 | 7.79 | 217 |
| 24 | river | 5.14 | 8.77 | 195 |
| 24 | roads | 4.63 | 7.78 | 216 |
| 24 | rain | 4.82 | 8.11 | 208 |
| 24 | fog | 2.64 | 5.67 | 378 |
| 36 | baseline | 7.29 | 11.51 | 137 |
| 36 | river | 8.15 | 12.46 | 123 |
| 36 | roads | 7.25 | 11.64 | 138 |
| 36 | rain | 7.45 | 11.84 | 134 |
| 36 | fog | 4.19 | 9.29 | 239 |
| 60 | baseline | 15.21 | 23.10 | 66 |
| 60 | river | 17.03 | 28.71 | 59 |
| 60 | roads | 14.79 | 22.48 | 68 |
| 60 | rain | 15.18 | 22.94 | 66 |
| 60 | fog | 9.07 | 17.49 | 110 |

Full frame/CPU/tick/debt/visibility data is in
`benchmark-results/environment-{baseline,river,roads,rain,fog}-live-{12,24,36,60}.json`.
The initial river/fog measurements are retained as `*-live-before-*.json`; bridge
height queries now use cached deck axes/extents, and far fog checks do not create
LOS-cache entries. These are local development measurements, not a hardware-independent
FPS guarantee. Larger/high-detail battles still have visible frame-time variation;
profile them again with actual campaign deployments and objectives.

### Remaining limitations / next campaign step

- No coordinated crossing assault, safe-crossing score, bridgehead or defensive
  occupation planner. Army-centre/last-contact goals can be unreachable, in which
  case navigation waits rather than marching through water. Give explicit crossing
  movement orders on difficult maps. Empty/no-crossing laboratories can remain
  inconclusive; no artificial victory is declared.
- The dry visibility graph is conservative. Sharp bends, cramped approaches,
  crossing endpoints near map boundaries, or deliberate enemy/held formations on
  the deck can block routes. Broader navigation and tactical AI should be tested
  with the actual six campaign maps, not inferred from these laboratories.
- A bridge with an occupied landing or a ford completely filled by held formations
  may require a player order to clear space. Compact transit uses timed regiment
  footprints.
- Rivers use tapered or uniform segments with authored banks. Rendering samples
  bank height at 5 m; there is no erosion, continuous ford hydrodynamics, variable
  soil, seasons or weather transitions. Author forest regions sensibly around
  riverbanks; forest definitions remain the existing analytic regions.
- Defensive cover is geometric/modifier based. No earthwork/barricade projectile
  collision, construction/destruction, engineer behaviour or physical building
  simulation is claimed.
- New environmental rules are native C# features. Python replays are preserved;
  the Python application does not simulate these new JSON environmental fields.
- Allocation remains measurable near banks and in the existing simulation systems.
  The benchmarks report it rather than claiming allocation-free simulation.

Next: author the campaign battlefields and crossing approaches with these data
helpers, then evaluate objective-driven AI on them. Add coordinated crossings and
fortification occupation only when those concrete campaign behaviours require it.

## Terrain3D renderer trial

The opt-in Terrain3D 1.1.0 trial is available on Linux x86-64. Install the
pinned upstream binary, then launch the
Vistula campaign laboratory:

```bash
bash tools/install-terrain3d-trial.sh
bash tools/godot.sh -- --campaign-stage=3 --paused --terrain3d-trial
```

Omit `--terrain3d-trial` to compare with the standard renderer. The flag also
works with `--combat-scenario=environment-vistula`. Both versions use the
same authoritative C# terrain and the same scenery and formations. The trial
imports the existing rendered heights into Terrain3D at 2 m spacing. Its
collision is disabled, so the existing picking and grounding rules remain in
use. The import is sampled and may differ visually along steep banks or
playable boundaries. The Battlefield Designer continues using its standard
preview. The optional binary is installed locally under `godot/addons/terrain_3d`.
Grass and dirt materials live in [terrain_trial](resources/terrain_trial/README.md).
The trial paints dirt from the authored road centreline and width, with a
soft shoulder blended into grass. The original road mesh is hidden only
while the trial is active. Terrain3D uses its physically based material
shader with the existing battlefield sun, ambient fill, and weather lighting.

On the GTX 1080 development machine, a 120-frame paused run of the campaign
Vistula measured 1.1 ms median / 1.9 ms p95 with the standard renderer and
1.7 ms median / 3.2 ms p95 with Terrain3D. This comparison uses a fixed camera
and does not measure large-map scaling or active combat.

Bridge decks in both renderers have their own plank material. Painted roads
stop at the bridge footprint. The Terrain3D trial lowers only the rendered
height samples under the deck to avoid competing surfaces. The bridge's
simulation height and crossing rules still come from the scenario.


Custom-battle flexible movement uses the same crossing surfaces as the
formation controller. Individual route checks test swept footprints against
deep water and the usable bridge or ford deck. See the [custom battle
guide](SANDBOX.md#flexible-regiment-movement) for eligibility and limits.
