# Campaign and content

[Wiki home](README.md)

## The native campaign

**The Defence of the Commonwealth** is the Godot campaign set in 1796.
A run has six stages. Stage four offers a rescue or interception branch,
so the data contains seven encounters. Start from
[the campaign guide](../COMMONWEALTH_CAMPAIGN.md) or inspect the
[authored campaign JSON](../../simulation_data/campaign/commonwealth.json).

| Stage | Encounter | Useful for observing |
| --- | --- | --- |
| 1 | The Frontier | A conventional field battle, farm obstacles, wheat and hedge cover, and a low-lying pond |
| 2 | The Forest Road | An objective assault through woodland and a timed defence of the exit |
| 3 | Defence of the Vistula | Winding routes to the bridge and wide ford, a Prussian village, a windmill, an east-bank farm, and timed reinforcements |
| 4 | A Dangerous Choice | Rescue and withdrawal or convoy interception |
| 5 | The Two Eagles | Mixed Prussian and Russian forces, upland copses and roads, and consequences from stage four |
| 6 | The Road to Warsaw | Final combined-arms defence and campaign ending |

[CampaignSession](../../godot/Simulation/Campaign/CampaignSession.cs) owns the
roster, progression, rewards, events, and save validation.
[MissionSystem](../../godot/Simulation/Campaign/MissionSystem.cs) runs objectives,
arrivals, and scripted orders inside a live battle. The campaign prepares a
scenario from the persistent roster and records surviving strength and results
when the battle ends. Commander assignments and upgrades live with the roster.
The deployment switch on each roster card controls which formations take the
field. Resting units recover more missing soldiers after a victory.

The [campaign screen](../../godot/scripts/campaign_screen.gd) and
[roster cards](../../godot/scripts/campaign) present that state through the
[Godot campaign bridge](../../godot/scripts/simulation_adapter/CampaignBridge.cs).
The native save is `user://commonwealth-campaign-v1.json` and supports
between-battle progression. Use an isolated laboratory or user-data directory
when reproducing a battle. The Python prototype has its own five-battle campaign
and save format. [Native save details](../COMMONWEALTH_CAMPAIGN.md#saveload-and-determinism)

## Content authoring

| To change | Edit or inspect |
| --- | --- |
| Campaign deployments, briefings, objective timers, forces and reinforcement routes | [Commonwealth campaign JSON](../../simulation_data/campaign/commonwealth.json) and [authoring guide](../COMMONWEALTH_CAMPAIGN.md#authoring--headless-commands) |
| Other ready-to-run native scenarios | [Combat scenarios](../../simulation_data/combat_scenarios) and [scenario registry](../../godot/Simulation/Core/CombatScenarios.cs) |
| Unit archetypes and their stats | [Stat tuning guide](../../simulation_data/regiment_archetypes.md), [archetype JSON](../../simulation_data/regiment_archetypes.json), and [campaign roster IDs](../COMMONWEALTH_STAGE1.md#core-roster) |
| Generated and historical officers or upgrades | [Commander definitions](../../simulation_data/commander_definitions.json), [historical roster](../../simulation_data/commonwealth_commanders.json), and [upgrades](../../simulation_data/commander_upgrades.json) |
| Terrain, weather, and crossing geometry | [Environment schema](../../godot/Simulation/Environment/EnvironmentDefinition.cs) and [terrain authoring guide](../../godot/ENVIRONMENT.md#authoring-and-format) |
| Generated Custom Battle terrain | [Native terrain generator](../../godot/Simulation/Setup/BattlefieldTerrainGenerator.cs) and [presets and save compatibility](../../godot/SANDBOX.md#generated-battlefields) |
| Design and save standalone maps | [Battlefield Designer](../../godot/SANDBOX.md#battlefield-designer) and [campaign terrain overrides](../../simulation_data/campaign/maps/README.md) |
| Visual silhouettes, formation figures, and roster art | [Godot resources](../../godot/resources), [3D mesh kit](../../godot/scripts/three_d/mesh_kit.gd), and [roster art](../../godot/scripts/campaign/roster_art.gd) |

A regiment's faction describes its identity. Its army or side determines
allegiance. Coalition scenarios can put multiple factions on the same side.
Keep stable IDs for authored units, archetypes, objectives, officers, and
environment features. Rebuild the native project after editing embedded content.
Use the [validation recipes](validation.md) to check both the authored data
and the gameplay it produces.

Live unit markers in both battlefield views show current terrain cover,
commander support, morale, and other battle conditions. The selected-unit
inspector gives the full list. [Status definitions](../../godot/Simulation/Core/RegimentStatus.cs)
