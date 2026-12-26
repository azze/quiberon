# Gameplay and AI decisions

[Wiki home](README.md)

| When investigating | Start with | Read the rules in |
| --- | --- | --- |
| Footprints, turning, congestion, or settling | [Movement](../../godot/Simulation/Movement), [Formation](../../godot/Simulation/Units/Formation.cs), [OrientedRect](../../godot/Simulation/Geometry/OrientedRect.cs) | [Live simulation](../../godot/LIVE_SIMULATION.md) |
| Sight, firing arcs, friendly obstruction, or melee contact | [CombatSystem](../../godot/Simulation/Combat/CombatSystem.cs), [TerrainMap](../../godot/Simulation/Terrain/TerrainMap.cs) | [Combat](../../godot/COMBAT.md) |
| Morale, fleeing, rallying, charges, or pursuit | [MoraleSystem](../../godot/Simulation/Combat/MoraleSystem.cs), [RoutingSystem](../../godot/Simulation/Movement/RoutingSystem.cs), [CavalrySystem](../../godot/Simulation/Combat/CavalrySystem.cs) | [Morale and cavalry](../../godot/MORALE_CAVALRY.md) |
| Cavalry gait selection, fatigue, and charge reach | [CavalrySystem](../../godot/Simulation/Combat/CavalrySystem.cs) | [Cavalry gaits and fatigue](../../godot/MORALE_CAVALRY.md#cavalry-gaits-and-fatigue) |
| Artillery trajectories and cover | [ArtillerySystem](../../godot/Simulation/Artillery/ArtillerySystem.cs), [WoodlandTrees](../../godot/Simulation/Terrain/WoodlandTrees.cs), [FarmTerrain](../../godot/Simulation/Environment/FarmTerrain.cs) | [Artillery and specialists](../../godot/ARTILLERY_SPECIALISTS.md) |
| Army roles, local orders, and officer effects | [AI](../../godot/Simulation/AI), [Commanders](../../godot/Simulation/Commanders), [SpecialistSystem](../../godot/Simulation/Combat/SpecialistSystem.cs) | [Army director](../../godot/ARMY_DIRECTOR.md), [tactical decisions](../../godot/TACTICAL_DECISIONS.md), [AI and commanders](../../godot/AI_COMMANDERS.md) |
| Bridges, fords, and route selection | [CrossingNavigation](../../godot/Simulation/Environment/CrossingNavigation.cs) | [Environment](../../godot/ENVIRONMENT.md#rivers-footprints-and-navigation) |

## Order authority and coordination

Explicit player orders take priority over autonomous choices. Mandatory
behavior such as routing can interrupt them. Authored mission directives can
steer autonomous units through waypoints. The army director supplies shared
purposes and supports cavalry reserves. Regimental AI chooses targets,
formations, and firing positions using what units can perceive.

The Forest Road uses a reusable `assault` assignment instead of sending
every attacker to the same waypoint. Infantry advances in separate lanes,
rallies support for the leading units, and fights perceived defenders along the
approach. Wings can maneuver while the centre engages. Use it on another
map by assigning an objective and giving the affected group room to make
its own approach. Keep the formation behavior in tactical AI and the
assignment parameters in scenario data.
[Tactical assignment format](../../godot/TACTICAL_DECISIONS.md#coordinated-objective-assaults)

The Vistula uses a separate battery assignment and an authored crossing plan.
[Campaign terrain overrides](../../simulation_data/campaign/maps/README.md)
rebind the assault routes and bridgehead to edited crossings. Fixed deployment
posts stay at their authored coordinates. The battery starts at its west-bank fire support post and sets up there.
Army deployment also stages the first infantry wave on the near bank and puts
cavalry behind it. Other missions and Custom Battle can plan starting
formations within their deployment areas. The planner works before combat
and uses mission objectives and terrain to choose positions.
[Starting posts](../../godot/TACTICAL_DECISIONS.md#starting-posts)

The AI reviews visible defenders, readiness and progress before it commits
more regiments. Local navigation still owns bridge and ford traffic. Use the
headless stage 3 runner to compare the old script, artillery support alone and
the coordinated plan. [Vistula rules and comparison](../COMMONWEALTH_CAMPAIGN.md#vistula-commander-comparison)

## Flexible infantry trial

The farmhouse movement lab tests individual dry-ground building detours,
soldiers yielding to one another, and formation recovery with up to 240
soldiers. The simulation defines the destination slots shown in both live
views. [FlexibleMarch](../../godot/Simulation/Movement/FlexibleMarch.cs) owns
detour planning, yielding, and slot assignment. The [shared march and drill](../../godot/Simulation/Movement/FlexibleMarch.Drill.cs)
cover direct walks into the destination slots and about-face. See the [launch
instructions and trial results](../../godot/LIVE_SIMULATION.md#flexible-infantry-movement-trial).

The shared battlefield trial adds two flexible columns to a live AI
battle. [SharedMarchSpace](../../godot/Simulation/Movement/SharedMarchSpace.cs)
owns clearance between trial regiments. See the [matched battle
measurements](../../PERFORMANCE.md#shared-battlefield-trial).

## Crossing stalls

Check the selected unit's route status and the **F8** overlay in 3D. An
explicitly pinned line may need a **Column** order. Check permissions and
width, then inspect actual occupants and the blocking regiment ID. Distant route
choices carry no priority at the bridge. Friendly columns can share the deck as
space opens. Conflicting friendly directions yield at the bank. A live defender
or a parked formation can still block the exit. **H** halts on the bridge and
**Z** orders an about-turn. Right-clicking the entry bank can also trigger
the turn automatically. On dry ground navigation uses the faster of wheeling
or reversing and correcting the heading.

The lighter water marks traversable ford ground in both views. Orders can stop
or turn inside it if the formation fits. The headless tests cover destroyed lead
and middle regiments, opposing columns, mid-ford orders and the Vistula bridge.
See the [environment guide](../../godot/ENVIRONMENT.md#bridges-and-traffic) for
footprints, local admission and terrain penalties.

## Balance results and limits

- The live round-shot limit is two bounces. Trunk impacts stop projectiles,
  and woodland attenuates low shots along their flight. Campaign and Custom
  Battle round shot can hit individual soldiers, riders, artillery crews and
  guns, including allies.
  Exact Python artillery
  fixtures run with their historical reference rules. [Artillery validation](../../godot/ARTILLERY_SPECIALISTS.md)
- Hanover rockets and Licorne shells fly through gaps between models.
  [Blast damage](../../godot/Simulation/Artillery/Blast.cs) selects only living
  models within 33 m for rockets and 18 m for shells, on either side. Rockets
  favour morale shock over casualties. Use the Hanover
  live scenario to check spread and impact effects. [Rocket battery guide](../../godot/ARTILLERY_SPECIALISTS.md#hanover-mounted-rocket-battery)
- The Russian Licorne uses a higher shell arc and compact blasts, and switches
  to canister at close range. The Licorne live scenario shows firing over a
  ridge, and headless tests compare it with a field gun. [Licorne guide](../../godot/ARTILLERY_SPECIALISTS.md#russian-licorne-battery)
- Select round shot, canister, or automatic ammunition from the cannon
  order bar. Each [canister spray](../../godot/ARTILLERY_SPECIALISTS.md#canister-spread)
  shows one simulated cone per gun in both views. [Ammunition controls](../../godot/ARTILLERY_SPECIALISTS.md#ammunition-controls)
- Austrian Girardoni Jägers keep a magazine and shot timer per rifle in C#.
  Target checks and rendering effects are shared by the detachment. The HUD
  shows the total rounds loaded and the number of rifles reloading.
  [Repeating rifle guide](../../godot/COMBAT.md#austrian-girardoni-jägers)
- In the Forest Road comparison, the coordinated attackers lost fewer troops
  on the same revised terrain. The defenders still held the exit in all three
  seeds. Keep survival, damage, and objective results separate when assessing
  changes. [Forest Road results](../COMMONWEALTH_CAMPAIGN.md#the-forest-road)
- Historical AI evaluations cover different controller versions. Use them
  to select regressions and test scenarios, and run a fresh comparison for
  current balance claims. [AI evaluation](../AI_TACTICAL_EVALUATION.md) and
  [army director comparison](../../godot/ARMY_DIRECTOR.md#comparison-against-the-exact-previous-ai)

## Army roles and objective progress

The [army director](../../godot/Simulation/AI/ArmyDirector.cs) reviews missions on
its existing five-second schedule. [Army tasks](../../godot/Simulation/AI/ArmyTasks.cs)
select an objective regiment, check its progress and let batteries take a clear
shot while the infantry advances. Authored routes, crossing plans and player
orders have their own ownership rules. The [matched map trials](../ARMY_ROLE_TRIALS.md)
include both sides’ casualties, objective outcomes, cavalry contacts and battery activity.

[Flexible movement](../../godot/SANDBOX.md#company-movement-for-line-infantry)
is used by both armies in Custom Battle and the campaign. Line infantry and
grenadiers use companies, cavalry uses squadrons, and light infantry uses a
loose detachment. [Artillery gun teams](../../godot/ARTILLERY_SPECIALISTS.md#live-battery-models-and-round-shot)
route independently and regroup in their battery slots. Infantry that halts to engage settles
into its assigned formation before firing. **Keep formation** can shorten
that wait when the unit reaches the halt with its ranks intact. For blocked
moves, check [nearby placement](../../godot/LIVE_SIMULATION.md#nearby-formation-placement-in-live-battles).
For a line firing between houses, check [firing positions and partial cover](../../godot/COMBAT.md#firing-positions-near-obstacles)
and reproduce with `FiringPositionTests`. [AttackHandoffTests](../../godot/Simulation.Tests/AttackHandoffTests.cs)
covers the 95% company firing approach, a moving friendly screen, and
[mounted pursuit recovery](../../godot/MORALE_CAVALRY.md). A rider can
still strike a fugitive in reach while the regiment reforms. Campaign convoy
wagons follow authored waypoints with the same shared navigation.
[Movement and combat cleanup](movement-combat-cleanup.md) explains changes
to model contact, settlement, grouped timing and canister spread.

With [independent companies](company-trial.md) enabled by default in
Custom Battle and the campaign, line infantry and grenadiers have local cohesion for fire, contact and bracing.
Cavalry uses squadron fronts for contact and movement while gait, fatigue
and charge decisions remain regimental. The AI sees
the strength-weighted average for battalion decisions. Morale, routing
and rallying still apply to the battalion as a whole.
