# The Defence of the Commonwealth — playable campaign

Spring–Summer 1796. The Commonwealth resists Prussia and Russia, with Revolutionary
British, Irish and Haudenosaunee allies. This implements Part 2 of the supplied
Prologue Design Reference v0.1, using the existing fifteen core units, fourteen
historical definitions, native battle engine and twelve commander upgrades.

## Playing

From the repository root, using the installed **Godot 4.7.2 .NET / .NET 10**:

```bash
bash tools/dotnet.sh build godot/Quiberon.csproj
bash tools/godot.sh
```

Choose **New Campaign**. The overview shows its seed, briefing, force, commander
assignments, reserve officers and acquired abilities. A seed field can start a new
reproducible run. **Continue Campaign** loads the single versioned native save.
Custom Battle, Live laboratories and Python Replay remain separate menu options.

Read the briefing, assign officers, then deploy. Blue outlines show the actual
campaign deployment area. The standard west zone is 330 × 760 m, the Vistula
uses a 340 × 760 m east-bank zone, and the interception has a 305 × 755 m
forward zone. The encounter may override its zone with `playerDeploymentArea`
using `army`, `min` and `max`. Keep the authored roster slots inside those bounds.
The player can reposition their active regiments. Ghost validation checks the whole
footprint, other units and impassable terrain. Existing facing, formations, pause, speed,
selection, tactical camera and same-battle 2D/3D controls are retained. Deployment
Reset restores the initial deployment. The opposing army is hidden in both views
until battle starts. Enemy command/setup edits and rematches are
locked during campaign missions. Normal player move/attack/hold/autonomy orders work.

Both armies use shared-route movement for combat regiments. Line infantry
uses companies, cavalry uses squadrons, and other infantry and artillery
use individual soldiers or guns following shared routes. The live 3D view
shows individual soldiers through melee and regrouping. Round shot hits
individual soldiers, riders, artillery crews and gun carriages along its
path, including friendly troops. Scripted transport wagons use
footprint-based hits.

Authored deployment slots are used when they fit. If a map edit blocks a
player roster slot, the game searches for a nearby clear position inside
the same deployment zone.

Mission text shows progress, deadlines and waiting reinforcements; ground circles
mark objective/safety/exit areas in both views. Arrival events appear in the
existing notification line. After completion, the **existing battle-results dialog**
opens with **Continue campaign**. Results are committed and saved before leaving
this screen. Select one reward, resolve the event(s), assign new/reserve officers
and proceed. There is no ordinary reward after the final battle.

The optional both-armies-AI checkbox is a development/spectator mode. It includes
limited authored friendly guard assignments for defensive missions. It does not
turn an aggressive autonomous army into a general objective planner.

### The Frontier countryside

The 1,200 × 1,000 m field has three farmsteads. The main approach through the
middle remains open for infantry lines and cavalry.

| Farmstead | Approximate location | Features |
| --- | --- | --- |
| North Farm | (640, 140), just east of the original wood | Farmhouse, barn, storehouse, two wheat plots, two hedgerows and a cart track |
| South Farm | (390, 900), behind the Commonwealth's southern flank | Farmhouse, barn, storehouse, two wheat plots, three hedgerows and a cart track |
| East Farm | (1030, 500), behind the Prussian line | Farmhouse, barn, storehouse, two wheat plots, three hedgerows and a cart track |

- Farm walls and roofs block sight and low artillery shots. Regiments detour
  around building footprints, and high shots can clear the roofline.
- Wheat gives up to 4% lower incoming firearm hit probability. The fraction of
  a regiment's footprint inside a plot determines how much protection it gets.
- Low hedgerows give infantry 6% lower incoming firearm hit probability when the
  firing line crosses a row within 16 m of the defender's centre. They permit
  movement and sight, and the strongest cover applies where a row meets wheat.
- The cart tracks use a `0.90` surface multiplier, which yields neutral travel
  speed in Clear weather. The small copses in the northeast and southeast use
  the normal woodland rules at densities of 0.30 and 0.27.
- Broad rises and hollows give roughly 9.3 m of elevation variation across the
  battlefield, with slopes around 3% or less on a 20 m sampling grid.
  A small impassable pond fills the lowest hollow near (45, 845) at
  −0.62 m elevation. Its shoreline follows the doubled terrain contour.
  The Godot terrain colours use seeded meadow shading and varied crop tones
  for appearance.

Open **New Campaign** to visit the map in the first briefing, or pass
`--campaign-stage=1 --paused` to the Godot launch command for the isolated
development battle. Both battle views display the same features. Use **F8** in
3D to highlight farm footprints and hedge lines.

Authoring data lives under `frontier` in
`simulation_data/campaign/commonwealth.json`. Edit `scenario.terrain` and rebuild
the .NET project. See the [environment format](../godot/ENVIRONMENT.md#farms-wheat-and-hedgerows)
for dimensions, cover and field names.

Before the elevation was doubled and the pond added, matched spectator-mode
runs with seeds 17, 31, 73 and 1796 showed that the Commonwealth
won all four battles on both the one-farm and three-farm maps. Mean Commonwealth
losses were 47.5 and 47.0 soldiers respectively, and mean simulated battle time
was 208.0 and 219.8 seconds. These samples cover the default army and the tested
seeds.

### The Forest Road

The main road bends through the woodland and keeps its western exit at
(140, 480). The terrain crests at approximately 20 m in the northern wood.
The southern ridge and the shallow central hollow leave several routes
toward the exit. In `simulation_data/campaign/commonwealth.json`, edit
`forest-road` under `scenario.terrain` for the relief and road geometry.

The Prussian force uses a coordinated assault assignment linked to the
delay objective. The advance uses parallel lanes and switches to fighting
defenders along the approach. The six-minute objective is unchanged.
See the [assault assignment guide](../godot/TACTICAL_DECISIONS.md#coordinated-objective-assaults)
for use on other maps.

In spectator-mode comparisons on the revised terrain (seeds 17, 31, and
1796), average Prussian casualties fell from 512 with the original waypoint
orders to 346 with the assault assignment. Average Commonwealth casualties
also fell, from 140 to 73. The Commonwealth held the exit in all three runs
with either AI. The new advance is less costly for the attackers, but these
runs did not show an improvement in capturing the exit.

### Defence of the Vistula

The Vistula bends through the valley, with authored widths of 65–126 m.
Broad rises sit behind both banks, and the river bed is the low point.
The current runs south to north on the map. The main road and ford track
bend through the valley and straighten over their crossings.

- The Prussian village is concentrated north of the main road, around
  a winding street and a market lane. Its 18 buildings include low
  cottages, barns, storehouses, farmhouses and a two-storey manor.
- The south-west mill sits on a low rise within four wheat plots, reached
  by a track branching off the ford road. Its timber body is solid and its
  rotating sails are decorative.
- The Commonwealth farm on the south-east bank has a farmhouse, barn,
  storehouse and three wheat plots. A lane connects its yard to the ford
  track.
- Copses break up exposed sightlines on both banks. Ten low hedgerows edge
  lanes, meadows and fields. Buildings can block low artillery trajectories,
  and hedges and wheat provide light cover against firearms.

The south ford is 94 m wide along the river. Pale gravel-coloured shallows
show its usable area in 2D and 3D. A 64 m infantry line fits, and smaller
columns can pick different courses through the water. A move order can end
inside the ford. Water slows movement and the ford excludes artillery.
The banks rise by up to 3.2 m and taper around the bridge and ford approaches.
A column can halt on the bridge with **H**, reverse with **Z**, and march back
to its entry bank.

The [environment authoring guide](../godot/ENVIRONMENT.md#rivers-footprints-and-navigation)
documents the width and flow fields. Use the campaign stage 3 laboratory
(`bash tools/godot.sh -- --campaign-stage=3 --paused`) to inspect the valley.

### Vistula commander

The Prussian battery starts at its assigned west-bank position (498, 510),
facing the bridgehead objective. It spends its normal setup time there.
Its gun crews prioritize perceived targets near the bridgehead that are in range
and clear of friendly formations. Infantry forms groups near a selected crossing.
Units ordered through the main bridge first march to its approach waypoint
using ordinary terrain routing. The next order names the bridge explicitly,
so the river leg uses that deck. Width, terrain and local traffic determine
how the units move across it.
The commander reviews observed defenders and progress, keeps the cuirassiers
back while infantry can lead, and sends reinforcements through the active plan.
An open route can be used before the first salvo. In the 3D inspector, select
an attacker to see its current assignment and the reason for its order.
[Commander rules and mission fields](../godot/TACTICAL_DECISIONS.md#coordinated-river-crossings)

### Vistula starting-post comparison

The original deployment placed the battery at (230, 590). Planned deployment
starts it 280 m nearer its assigned firing post at (498, 510) and uses the
normal gun setup timer. Both versions use the coordinated crossing commander
and identical forces, terrain, and seed within each pair. The defenders use
the autonomous campaign garrison orders. Every battle reached a mission result.

| Commonwealth roster | Prussian wins, original → planned | Mean Prussian losses | Mean Commonwealth losses |
| --- | ---: | ---: | ---: |
| Default, five regiments | 26/32 → 32/32 | 366 → 79 | 226 → 253 |
| Mobile, ten regiments | 4/8 → 6/8 | 695 → 381 | 422 → 522 |
| Firepower, ten regiments | 0/8 → 0/8 | 771 → 814 | 374 → 498 |

With the default roster, the first Prussian salvo moved from 221.1 to 8.4
seconds on average. The battery averaged 13.2 salvos, up from 8.3, and spent
zero seconds moving, down from 206.7. Its crews averaged zero losses, down
from 2.3. Against the expanded firepower roster the battery took roughly 41
crew losses, up from 17. The forward position makes the opening much harder
for the default autonomous defence, and still exposes the guns to sustained
counterfire. These trials test AI defenders. Human deployment and sorties were
outside the measured sample.

Use the stage 3 commands below with `--vistula-ai coordinated` and compare
`--vistula-deployment original` (march from the old position) against the default
`--vistula-deployment planned`. Compare the alternate rosters with `--build mobile`
or `--build firepower`.

The alternate rosters used campaign seeds 7, 17, 31, 42, 73, 101, 301 and
1796. The default roster also used 211, 307, 419, 557, 3, 13, 181, 509, 23, 47,
83, 103, 127, 131, 149, 167, 191, 199, 223, 277, 317, 367, 431 and 467.

### Army-wide deployment trials

The Two Eagles trials below used the battlefield before the upland terrain refresh.

The invaders can use their deployment area to assemble an infantry line,
find clear approaches for their batteries and keep cavalry on the wings
behind the line. The Vistula stages three starting infantry regiments in
column on the western bridge approach, with the cuirassiers in support and
the battery at its existing planned post. The two delayed arrivals keep
their original positions. Starting orders, transports and human deployments
keep their positions. [Deployment rules](../godot/TACTICAL_DECISIONS.md#starting-posts)

The comparison uses the same scenario, forces and AI settings for each seed.
Only the invaders' placement varies. The table shows invader wins and average
casualties for both sides in the order **previous setup → army deployment**.
Every trial reached a result. The sample uses autonomous defenders.

| Encounter and defenders | Invader wins | Invader casualties | Commonwealth casualties |
|---|---:|---:|---:|
| The Frontier | 0/8 → 0/8 | 358 → 358 | 40 → 74 |
| The Forest Road | 0/8 → 0/8 | 303 → 350 | 102 → 142 |
| Vistula, default | 12/12 → 12/12 | 100 → 152 | 265 → 212 |
| Vistula, mobile | 10/12 → 9/12 | 378 → 533 | 515 → 555 |
| Vistula, firepower | 0/12 → 0/12 | 801 → 774 | 478 → 551 |
| Battle 4, rescue | 9/12 → 12/12 | 170 → 115 | 167 → 186 |
| Battle 4, convoy | 0/8 → 0/8 | 134 → 167 | 25 → 35 |
| The Two Eagles, experimental | 6/12 → 2/12 | 729 → 791 | 389 → 380 |
| The Road to Warsaw | 6/12 → 6/12 | 874 → 923 | 458 → 398 |

With the default Vistula roster, the first Prussian regiment entered the
crossing at 26 seconds on average, down from 147. The bridgehead was
secured around 95 seconds earlier on average, with about 52 more Prussian
losses. The new deployment favours speed in this scenario. The expanded
firepower defence held in every run. Automatic deployment also made the
rescue substantially harder. The Two Eagles uses the previous authored
deployment after automatic placement lost four additional trials.

Use the following commands after building the Release runner. For the
experimental Two Eagles comparison, remove its empty `aiDeploymentAreas`
override in the encounter data. This enables the same default invader area
and formation used in the other east-to-west encounters.

```bash
runner=godot/Simulation.Runner/bin/Release/net10.0/Simulation.Runner.dll
bash tools/dotnet.sh "$runner" --campaign-stage 3 --seed 31 --opponent-deployment posts
bash tools/dotnet.sh "$runner" --campaign-stage 3 --seed 31 --opponent-deployment army
```

The eight common campaign seeds were 7, 17, 31, 42, 73, 101, 301 and 1796.
The twelve-seed rows add 211, 307, 419 and 557. Add `--branch intercept` for
the convoy or `--build mobile` and `--build firepower` on stage 3 for the
expanded Commonwealth rosters.

### Vistula commander comparison

Run stage 3 with the default campaign roster and autonomous defenders. The
three modes share the terrain, roster, defence orders and seed. `scripted`
uses the original crossing orders. `artillery` changes the battery assignment.
`coordinated` also enables the crossing commander and is the normal mission
setting. Add `--vistula-defence open` to place defenders outside the objective
area and hold them there.

```bash
bash tools/dotnet.sh build godot/Simulation.Runner -c Release
runner=godot/Simulation.Runner/bin/Release/net10.0/Simulation.Runner.dll
for seed in 7 17 31 42 73 101 301 1796; do
  for ai in scripted artillery coordinated; do
    bash tools/dotnet.sh "$runner" --campaign-stage 3 --seed "$seed" \
      --vistula-ai "$ai" --vistula-deployment original --output "/tmp/vistula-$seed-$ai.json"
  done
done
```

In each report, `vistula.firstSalvoTime` is the first Prussian battery salvo.
`vistula.contestedTime` counts time both sides have troops in the objective
area. `vistula.entriesAfterRout` counts first entries to a crossing after a
previous entrant there has routed. It records the sequence of events, including
reinforcements following an otherwise viable advance. `report.armies[].lost`
counts casualties, excluding survivors who routed or escaped.

Eight matched Release runs per mode gave these results. All runs resolved
under the mission rules.

| Prussian AI | Prussian wins | Mean Prussian losses | Mean Prussian battery salvos | Mean crossing entries after a rout |
| --- | ---: | ---: | ---: | ---: |
| Original script | 0/8 | 634.5 | 0.0 | 2.5 |
| West-bank artillery | 6/8 | 463.3 | 8.3 | 1.1 |
| Artillery and crossing commander | 7/8 | 411.9 | 8.1 | 1.0 |

Both battery variants fired from the west bank. The coordinated version
won seeds 42 and 101 that artillery alone lost, and lost seed 17 that
artillery alone won. On seed 17 the commander switched to the ford late
and the defence timer expired while the reinforcements were still crossing.
With the objective left open on seed 31, the coordinated plan won at
225.8 seconds without the battery firing. The scripted and artillery-only
variants won that check at 182.4 seconds after sending cavalry ahead.
These results measure the authored scenario against automated defenders.

## Six stages / seven encounter definitions

| Stage | Encounter | Actual primary victory / failure |
| --- | --- | --- |
| 1 | The Frontier | Rout-based defeat of Bülow's reduced advance detachment; defeat if player fighting strength collapses |
| 2 | The Forest Road | Deny the western road exit for 360 simulated seconds, or break the enemy; lose after 10 uncontested seconds of enemy control |
| 3 | Defence of the Vistula | Deny an eastern bridgehead for 480 seconds, or break the enemy; bridge and ford are physical, Despard enters after 60 seconds, enemy second wave is scripted |
| 4A | A Dangerous Choice — Rescue | Bring at least 50% of the allied detachment's original strength into the western safety area without enemy control; fail if too few survive or time expires |
| 4B | A Dangerous Choice — Interception | Destroy/disperse both moving supply trains before either enters its eastern escape region; no requirement to annihilate escorts |
| 5 | The Two Eagles | Hold the western road junction against a mixed Prussian–Russian offensive for 540 seconds, or break it; rain, cavalry/artillery and a second wave |
| 6 | The Road to Warsaw | Protect the Warsaw road for 600 seconds, or break Suvorov's attack; prepared works and a combined-arms second wave |

Stage four is a choice, not an extra seventh battle. Rescue adds a temporary allied
support regiment in stage five; interception removes one Russian grenadier regiment.
Enemy wave timings vary deterministically by ±10 seconds. Enemy forces do not
scale in response to player recruitment/upgrades. Only the first two detachments'
starting strengths were reduced for the introductory encounters; unit balance
profiles/combat formulas were not rebalanced.

Cook can join around the forest encounter. Despard and a chosen line/rifle detachment
arrive with the expedition before the Vistula encounter; that detachment is
predeclared as a timed reserve for the battle. Historical individuals are unique.
Kościuszko remains a separate army-level commander; Suvorov commands the final
opponent at army level. Bülow, Blücher, Bagration and Platov use their existing
personalities/signatures in appropriate enemy regiment slots.

### The Two Eagles uplands

Two ridges reach roughly **113 m** and **137 m**. The saddle between them
keeps the valley road and its western junction at low elevation. The main
post road winds through the two existing infantry approach waypoints.
Five smaller roads and tracks link the ridge, commons and farm lanes.
The map has fourteen copses, a timber cottage and threshing barn, five
crop strips and six hedgerows. The cottage and barn use the normal
building movement and line-of-sight rules. Fields and hedges use the
existing modest protection rules. Rain remains a mission condition.
[Terrain authoring guide](../godot/ENVIRONMENT.md)

The final valley layout produced four wins per side in eight headless runs
using seeds 7, 17, 31, 42, 73, 101, 301 and 1796 with the default five-regiment
Commonwealth force. All runs resolved and both invading reinforcements
arrived in each run. These trials use the autonomous defence and the authored
invader approach. The native campaign laboratory is available through
`bash tools/godot.sh -- --campaign-stage=5 --paused`.

## Persistent state and rewards

`Simulation/Campaign/CampaignState.cs`, `CampaignSession.cs` and the embedded
`simulation_data/campaign/commonwealth.json` own progression without Godot.
Persistent regiments retain ID, name, archetype, faction, strength/maximum,
commander assignment, battles fought and damage inflicted. Commanders have a
separate pool: identity/personality/signature and upgrades survive reassignment or
regiment destruction. Assigning an already assigned officer swaps compatible
assignments; a displaced officer otherwise stays in reserve.

Each battle creates **fresh** Regiment objects from records. Morale/cohesion,
projectiles, orders, charge/melee/routing state, AI references and timers reset.
Surviving strength is copied back after a matching finished battle. Destroyed
regiments leave the roster; routed/escaped survivors are not counted as killed.
No commander death, injuries or experience system is implemented.

Use the **Deploy** switch on a roster card to rest a regiment for the next
mission. The selection autosaves and carries forward between missions. New
recruits are selected by default. Choose at least one regiment that can start
on the field. Resting regiments retain their commander, strength and statistics.
They join neither the opening force nor its reinforcement schedule.

Defaults (editable in campaign JSON rules):

- Capacity **10**; bounded configuration supports 5–20 regiments.
- Victory replaces **20% of missing strength** for deployed survivors and
  **45%** for resting regiments, rounded upwards. `reserveRecoveryBonus` adds
  25 percentage points to the normal replacement fraction by default.
- A replenishment reward restores **60% of missing strength**.
- At most **three** acquired upgrades per commander (configurable 1–3).
- Final victory is **Decisive** at ≥55% of the fielded force's maximum strength;
  otherwise **Negotiated**. Destroyed formations count against that denominator.
  A principal mission defeat ends the run as **Defeat**. No hidden ending dice roll.

Three stored offers are generated after ordinary victories: eligible coalition
regiments, historical commanders, upgrades or replacements. A training offer fixes
its recipient and up to three compatible upgrades; the recipient is displayed, and
one ability is chosen. Reopening/loading never rerolls offers. At capacity,
recruitment offers are excluded; full-strength armies do not get empty replacement
offers. Enemy-only units are not in ordinary recruitment. Allied unit pools unlock
through events. Existing sandbox recruitment remains unrestricted.

The twelve **existing mechanical upgrades** are reused:
Rolling Volley, Swift Reform, Rallying Presence, Controlled Charge, Relentless
Pursuit, Shock Commander, Woodland Ambush, Harassing Fire, Steadfast Defence,
Mobile Battery, Calculated Fire and Inspired Attack. Descriptions and compatibility
come from `simulation_data/commander_upgrades.json`; no duplicate combat framework
or regiment-owned upgrade system was added. Starting specializations remain separate.

Historical recruitment includes Dąbrowski, Madaliński, Jasiński, Łaźniński and,
after the relevant alliance unlock, FitzGerald and Cook. Despard/Cook may join via
their events. Names and alternative names are reserved against procedural campaign
officers; no invented Indigenous name generator was introduced.

## Events

The JSON contains a small fixed event schema: title/text, choices, flags, optional
unit and historical officer. Events resolve once, with explicit consequences:

- Haudenosaunee assistance: Cook plus a War Party, or a liaison officer in reserve;
  both unlock War Party recruitment.
- British arrival: Despard with line infantry or rifle specialists; unlock British
  recruitment and FitzGerald availability.
- Dangerous Choice: select rescue or interception and retain its result flag.
- Political tensions: regular infantry or republican Scythemen support.
- Prussian–Russian disagreement: delay the stage-five second wave by 45 seconds,
  or restore 35% of missing strength.
- Commonwealth volunteers: militia or Scythemen before the final battle.

At capacity, a unit-only event supplies replacements; an event recruiting a named
officer retains that officer in reserve even when its regiment does not fit. Text
explains the capacity fallback. No economy, diplomacy simulation or metaprogression.

## Objectives, scripted orders and reinforcements

The optional `ScenarioDefinition.Mission` adds `MissionSystem` to the existing
fixed-step engine. Scenarios without it keep the ordinary victory path. Mission
results own completion, preventing annihilation checks from overriding objectives.

Reusable types: **defeat, capture, hold, delay, rescue, convoy**. Definitions have
stable ID, description, side, centre/radius, duration, optional unit IDs, required
fraction, dependencies and optional/required status. Progress uses simulation time.
Capture needs uninterrupted uncontested control; Hold needs continuous presence
and resets on contest/absence. Delay fails after ten uncontested enemy seconds or
succeeds at its deadline. Routing and transport actors cannot control regions;
a token below max(5 soldiers, 5% original maximum) cannot contest. Rescue also
requires an uncontested safety area. Required failure/player collapse wins a
simultaneous tie. The mission's explicit timeout is a failure, never a fake victory.
An evaluator stopping earlier reports **inconclusive-timeout**.

Directives specify regiment ID, approach waypoints, optional crossing/formation,
arrival time or successful-objective trigger, and an after-route attack/hold action.
They use ordinary movement, real timed formation changes and crossing queues.
Player orders override friendly directives; routing overrides movement. Enemy
crossing assignments are authored. Friendly defensive slots are used only by the
optional autonomous-player mode. These are deliberately narrow scenario workarounds.

Reinforcements are **predeclared inactive reserve regiments**, not appended to a
mutable simulation collection. On trigger they activate only when their authored
entry footprint is water-safe and clear of other active formations. Blocked entries
wait and remain listed in the objective panel. The arrival emits one timestamped
event. Results distinguish `not-arrived` from escaped/destroyed; the report's planned
initial strength includes declared reserves. Permanent allied units are persistent
roster records; temporary rescue/support units have separate IDs and do not leak
into the roster.

Supply trains are a deliberately small **unarmed transport proxy** using an
instance of the existing artillery footprint/mobility model with weapon, guns and
melee disabled. They have crew/durability strength, a fixed route, normal combat
vulnerability and a simple batched wagon mesh. Rout/dispersal counts as disabling a
train. There is no cargo, supply economy, vehicle physics or new recruitable unit.

## Save/load and determinism

Single native slot: `user://commonwealth-campaign-v1.json` (Godot's QuiberonViewer
user directory). It is separate from Python campaign files. Writes use a temporary
file and atomic replacement. Version **1** and campaign ID are required; foreign or
unsupported saves are rejected. This is an initial native schema, not an importer
for the Python prototype.

Saved state includes seed, phase/stage/branch, rules, roster, all commanders and
assignments/upgrades, history, flags, pending event, exact pending offers and the
prepared encounter. Valid phases: overview, battle, rewards, event, ended. Files
are saved between battles and during choice screens; no mid-battle save is offered.
A pre-battle checkpoint survives abandoning a battle. A completed result is applied
once and autosaved before leaving the existing results screen. Repeated callbacks
cannot give another reward or advance a second time. If a save fails after result
application, retrying persistence does not reapply the result.

SHA-256-derived, explicit little-endian seeds separate combat, commander generation,
recruit officers, offers/upgrade selection and arrival variation. Preparation and
viewing choices do not consume the combat RNG. Same campaign seed and choices
reproduce the next encounter and offers. Campaign records never hold live Node or
Regiment references.

## Authoring / headless commands

Edit `simulation_data/campaign/commonwealth.json`, then rebuild. Starting units,
starting officer assignments, rules, briefings, deployments, enemies, environment,
mission objectives/directives, defensive slots and events are data. Existing
native terrain/environment JSON is reused. Branch consequences are a small set of
explicit native flag handlers, not a narrative programming language.

```bash
.venv/bin/python -m migration_tools.author_commonwealth_campaign
bash tools/dotnet.sh test godot/Simulation.Tests
.venv/bin/python -m pytest -q
bash tools/godot.sh --headless --script tests/test_campaign.gd

bash tools/dotnet.sh build godot/Simulation.Runner -c Release
# Natural starting roster, ordinary deterministic rewards, all AI:
bash tools/dotnet.sh godot/Simulation.Runner/bin/Release/net10.0/Simulation.Runner.dll --campaign-run --seed 17 --branch rescue --output /tmp/campaign-run.json
# Full progression/save-load fixture: controlled wins, explicitly NOT AI victories:
bash tools/dotnet.sh godot/Simulation.Runner/bin/Release/net10.0/Simulation.Runner.dll --campaign-fixture --branch intercept --output /tmp/campaign-fixture.json
# Isolated encounter, no invented outcome if the requested limit is insufficient:
bash tools/dotnet.sh godot/Simulation.Runner/bin/Release/net10.0/Simulation.Runner.dll --campaign-stage 3 --seed 31 --duration 120 --output /tmp/vistula-profile.json
# Provisional 10-regiment composition laboratories (not naturally earned rosters):
bash tools/dotnet.sh godot/Simulation.Runner/bin/Release/net10.0/Simulation.Runner.dll --campaign-run --build mobile --seed 31
# Isolated GPU laboratory; never overwrites campaign saves:
bash tools/godot.sh -- --campaign-stage=3 --live-warmup-ticks=1800 --live-speed=4 --benchmark-frames=600 --benchmark-output=/tmp/campaign-render.json
```

## Known limitations and the next AI pass

The campaign is playable end-to-end, but this is **first-playable balance**:

- The 45–90 minute human-run target has not been certified by a human playtest.
  Automated successful runs take roughly 30–40 simulated minutes plus deployment,
  inspection and decisions. Speed controls remain available.
- Interception is short and especially easy for a developed artillery/rifle army;
  convoy durability/route exposure need further tuning. Rescue takes substantially
  longer. Both give a meaningful but simple stage-five advantage.
- Authored guard slots help spectator armies maintain defensive goals. The
  Vistula commander needs authored assembly and landing points. A late change
  of route can still leave too little time to reach the bridgehead.
- Artillery mobility uses current limber/compact-column rules; congestion or enemy
  occupation can delay crossings. Blocked reinforcements wait rather than spawn on
  top of troops. Wider/safely authored approaches remain necessary.
- Escort AI is ordinary local combat AI around a scripted transport route, not a
  coordinated convoy-escort operation. Skirmisher/cavalry pursuit can still divert
  regiments from useful positions; explicit player intervention remains valuable.
- Capture is a goal-completion model, not a permanent contested-frontline network.
  Optional/dependent objectives are supported, but the initial missions mostly use
  defeat, delay, rescue and interception rather than elaborate multi-objective chains.
- Save/load is between battles, with one slot and no campaign save migration from
  Python. No commander injury/death, economy, relationships or metaprogression.
- Temporary support troops do not become permanent recruits unless explicitly
  represented by a persistent event/roster addition.

Next development should use these exact scenarios to improve river approach/
crossing coordination, defence commitment, escort behaviour, objective-taking,
pursuit limits and reserves. Keep regression seeds and report stuck outcomes rather
than disguising them as wins.

## Recorded validation — 6 November 2026

- **581 native tests passed** (551 pre-campaign baseline plus 30 new campaign cases),
  including both six-stage controlled progressions with save/load, strength and
  commander persistence, events/rewards, destroyed/escaped handling, all endings,
  upgrade compatibility/limits, region contesting, rescue/convoy rules, safe arrivals,
  historical name/alternative-name uniqueness and direct player-order precedence.
- **674 Python tests passed**. Python combat/campaign implementation was not changed.
- **568 Godot assertions across 15 scripts passed**, including 29 campaign checks
  and main-menu campaign entry. Existing custom setup, replay, formations, camera,
  facing, environmental features and shared 2D/3D view checks remain in the suite.
- The 29 campaign checks also passed in the real GPU renderer. They exercise the
  overview, actual opening battle, locked campaign deployment, reused results,
  once-only commit/save/reload, rewards/event transition, physical wagon meshes
  and the prohibition on moving rescue targets into safety during deployment.
- Both controlled fixtures reached six stages and the ending with serialization
  boundaries. They are explicitly marked `fixture: true`; they are **not** counted
  as autonomous battlefield wins.

### Actual complete campaigns

These use the **natural five-regiment start**, deterministic ordinary rewards,
alliance/events and subsequent recruitment. Both armies are autonomous; friendly
AI uses the documented authored guard slots. No scripted victory is injected.

| Seed | Stage-four branch | Battles completed | Ending | Simulated minutes |
| --- | --- | ---: | --- | ---: |
| 17 | rescue | 6 | decisive | 38.6 |
| 17 | intercept | 6 | decisive | 29.4 |
| 31 | rescue | 6 | decisive | 36.6 |
| 31 | intercept | 6 | decisive | 32.5 |
| 73 | rescue | 6 | decisive | 31.7 |
| 73 | intercept | 6 | decisive | 27.5 |

All six natural-start runs concluded validly; no evaluator timeouts were hidden.
This supports end-to-end playability, **not** a claim that difficulty or human
playtime is final. First-playable tuning is forgiving, and interception is notably
shorter than rescue. Controlled tests separately verify negotiated victory/defeat.

Additional provisional **10-regiment starting build laboratories** (People's Army,
Mobile Army and Firepower Army, seeds 17/31) also completed six stages. Those
rosters were prefilled for composition testing and are not presented as naturally
earned campaign starts. Twenty-one isolated encounter tests (seven scenario
variants × three seeds) start with the small base roster; wins and losses are
recorded honestly. Those late-stage five-regiment tests are not a balance claim
about a naturally developed late-game army.

Raw reports: `benchmark-results/campaign/default-{rescue,intercept}-{17,31,73}.json`,
`fixture-*.json`, `run-{people,mobile,firepower}-*.json`, and
`stage-{1..6}-*-seed*.json`. Repeat them with
`migration_tools.evaluate_campaign --suite runs|fixtures|builds|encounters`.

### Performance

Ryzen 5 7600X3D, .NET 10 Release. Isolated full encounter measurements below are
medians of seeds 17/31/73 with the base roster and authored AI/objectives enabled.
They include cold/JIT startup ticks rather than claiming a separate AI or objective
microbenchmark. Allocations include the entire simulation and measurement lists.

| Encounter | Mean tick ms | p95 tick ms | Ticks/s | Allocated KiB/tick |
| --- | ---: | ---: | ---: | ---: |
| 3 | 0.375 | 0.586 | 2663 | 153 |
| 5 | 0.500 | 0.904 | 1997 | 122 |
| 6 | 0.477 | 0.872 | 2091 | 132 |

Matched legacy Clear workloads (three runs, 100 warmup / 600 measured ticks) still
match all four pre-campaign final regiment states and combat RNG draw counts.
Observed local timings, rather than a general speed claim:

| Regiments | Before mean ms | After mean ms | Difference |
| --- | ---: | ---: | ---: |
| 12 | 0.226 | 0.231 | +2.3% |
| 24 | 0.500 | 0.517 | +3.3% |
| 36 | 0.772 | 0.805 | +4.2% |
| 60 | 1.255 | 1.233 | -1.7% |

The small 12–36-regiment increases are reported, not concealed; JIT/scheduling
noise and different run dates limit precision. No large baseline regression was
observed. Campaign roster/reward/save operations run outside ordinary battle ticks.

Actual Godot GPU measurements: GTX 1080 / NVIDIA 580.196.07, X11, Godot 4.7.2 .NET,
OpenGL compatibility, shadows, 32 decorative figures, 800 m view, 4× speed,
600 measured frames after 180 simulated seconds. These use isolated 10-regiment
player development rosters, not the small headless roster above.

| Encounter | Mean frame ms | p95 frame ms | FPS |
| --- | ---: | ---: | ---: |
| 3 | 3.58 | 6.75 | 279 |
| 5 | 3.57 | 6.48 | 280 |
| 6 | 3.89 | 7.50 | 257 |

Frame and simulation debt/counters are retained in `render-stage-*.json`; these
local short-window FPS measurements do not guarantee later intense-battle frame
rates. Terrain meshes are retained, and no authoritative ticks are discarded.
