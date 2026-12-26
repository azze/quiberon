# Architecture and code map

[Wiki home](README.md)

## Native game and reference prototype

[Movement and combat](movement-combat-cleanup.md) now use model marches
across native modes. The campaign, lab and custom battle share the
exchange resolver and per-gun canister rules.


| Area | Authoritative entry point | Further detail |
| --- | --- | --- |
| Native launcher and scene selection | [Main menu scene](../../godot/scenes/main_menu.tscn) and [main menu script](../../godot/scripts/main_menu.gd) | [Godot launch guide](../../godot/README.md) |
| Fixed-step C# battle | [BattleSimulation](../../godot/Simulation/Core/BattleSimulation.cs), [Rules](../../godot/Simulation/Core/Rules.cs), [SimulationRandom](../../godot/Simulation/Core/SimulationRandom.cs) | [Live simulation](../../godot/LIVE_SIMULATION.md) |
| Sandbox unit templates | [Validation, library and resolution](../../godot/Simulation/Units/UnitTemplates.cs), [Godot bridge](../../godot/scripts/simulation_adapter/UnitDesignerBridge.cs), [designer](../../godot/scripts/unit_designer/unit_designer.gd) | [Editing and snapshot rules](../../godot/SANDBOX.md#unit-designer) |
| Native scenario and custom battle setup | [ScenarioDefinition](../../godot/Simulation/Core/ScenarioDefinition.cs), [BattleConfiguration](../../godot/Simulation/Setup/BattleConfiguration.cs), [CombatScenarios](../../godot/Simulation/Core/CombatScenarios.cs) | [Sandbox](../../godot/SANDBOX.md) |
| Live input and snapshot bridge | [LiveSimulationBridge](../../godot/scripts/simulation_adapter/LiveSimulationBridge.cs), [live source](../../godot/scripts/simulation_adapter/live_source.gd) | [Live simulation](../../godot/LIVE_SIMULATION.md) |
| Battlefield view and input | [3D viewer](../../godot/scripts/three_d/viewer_3d.gd), [battle frame](../../godot/scripts/battle_frame.gd), [2D battlefield](../../godot/scripts/battlefield_2d.gd) | [3D viewer](../../godot/VIEWER_3D.md), [camera](../../godot/CAMERA.md) |
| Campaign | [CampaignSession](../../godot/Simulation/Campaign/CampaignSession.cs), [MissionSystem](../../godot/Simulation/Campaign/MissionSystem.cs), [Godot campaign bridge](../../godot/scripts/simulation_adapter/CampaignBridge.cs) | [Campaign and content](campaign-and-content.md) |
| Python game and tools | [main.py](../../main.py), [simulation](../../simulation), [viewer](../../viewer), [campaign](../../campaign) | [Python launch guide](../../README.md#install-and-launch) |
| Native custom battle replays | [Recorder and player](../../godot/Simulation/Replay/ReplaySession.cs), [Godot bridge](../../godot/scripts/simulation_adapter/LiveSimulationBridge.cs), [runner](../../godot/Simulation.Runner/ReplayRunner.cs) | [Watch and verify a battle](../../godot/NATIVE_REPLAYS.md) |
| Python recorded playback | [Python recorder](../../migration_tools/recording.py), [Godot recording source](../../godot/scripts/recording_source.gd) | [Recording format](../../migration_tools/FORMAT.md) |

## Follow an order through the game

Godot handles selection, input, and previews. The live adapter sends a typed
[command](../../godot/Simulation/Orders/Command.cs) to C#. The simulation applies
commands on its 0.1-second tick and resolves AI intent, movement, combat, morale,
and mission state. Godot reads snapshots and events and interpolates visuals.
The in-battle 2D and 3D views share the same live state and clock.

Keep gameplay checks in C#. For a move order, inspect the command, its applied
order, movement intent, and any navigation waypoint before changing the visual
preview. When changing a snapshot or event, check the bridge export and its
Godot readers alongside the headless behavior.

## Terrain and coordinates

- Simulation coordinates use metres in the horizontal plane. Facing zero is
  +X, and increasing radians turn toward +Y. A formation's depth follows its
  facing and its width runs across it. See [OrientedRect](../../godot/Simulation/Geometry/OrientedRect.cs).
- [TerrainMap](../../godot/Simulation/Terrain/TerrainMap.cs) and
  [BattleEnvironment](../../godot/Simulation/Environment/BattleEnvironment.cs)
  provide gameplay elevation, cover, obstacles, and crossing geometry.
  [Visibility](../../godot/Simulation/Terrain/Visibility.cs) serves sight queries.
- Godot maps a point to `(x, elevation, z=y)` and negates facing for 3D yaw.
  Projectile height is already absolute. [World conversion](../../godot/scripts/three_d/world_3d.gd) and
  [terrain surface](../../godot/scripts/three_d/terrain_surface.gd) handle rendering,
  grounding, and camera picking.
- Grass shading, skies, and the scenery beyond the map are presentation.
  Playable bounds and picking use the main battlefield surface. Farms, rivers,
  wheat, and hedgerows get their gameplay geometry through the C# environment.
  [Environment guide](../../godot/ENVIRONMENT.md)

Python recordings are presentation data with sampled frames and event streams.
Use the [recording format](../../migration_tools/FORMAT.md) for playback changes,
and the [native campaign guide](../COMMONWEALTH_CAMPAIGN.md#saveload-and-determinism)
for persistent game state.
