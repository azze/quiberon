# Quiberon project wiki

Quiberon is an alternate-history real-time tactics game. The native game runs
a deterministic C# battle simulation with a Godot interface. It has custom
battles, autonomous armies, and the six-stage **Defence of the Commonwealth**
campaign. The original Python/Pygame prototype remains playable and provides
recordings and migration references.

| Page | Start here when you need to |
| --- | --- |
| [Architecture and code map](architecture.md) | Identify the owner of a mechanic, trace an order or snapshot, or find the renderer and replay entry points |
| [Native battle replays](../../godot/NATIVE_REPLAYS.md) | Open Last battle, bookmark a regiment, rewind, verify recordings headlessly and inspect riders at a chosen tick |
| [Gameplay and AI decisions](gameplay-and-ai.md) | Work on formations, morale, charges, artillery, visibility, objective assaults, or crossing stalls |
| [Independent companies and squadrons](company-trial.md) | Play the farmhouse test and track the five development phases |
| [Opposed duels](duels.md) | Read the F4 odds, compare losses and reproduce the isolated gunner test |
| [Melee overhaul roadmap](melee-roadmap.md) | Review angled charge measurements and track company movement, soldier contact and casualty experiments |
| [Movement and combat cleanup](movement-combat-cleanup.md) | Current movement, melee, canister, campaign outcomes and performance |
| [Movement and combat audit](simulation-audit.md) | Check which controller and casualty rules a mode uses, reproduce edge cases and compare cleanup work against fixed-seed baselines |
| [Campaign and content](campaign-and-content.md) | Edit a mission, unit, officer, terrain feature, or save-related flow |
| [Build, test, and reproduce](validation.md) | Launch the game, choose regression tests, or run a controlled balance comparison |

For exact mechanics, follow the linked subsystem guides and check the current
implementation and scenario data. Benchmark reports describe the versions and
seeds recorded in those reports. The [migration log](../../MIGRATION.md) records
the sequence of ports and historical reference checks.

When maintaining this wiki, keep short explanations and navigation here. Put
numerical rules, data schemas, and detailed test results in the subsystem guide
that owns them. Link to checked-in sources so a reader can use the wiki from a
fresh checkout.
