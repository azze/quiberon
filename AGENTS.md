# Working on Quiberon

Start with the [project wiki](docs/wiki/README.md). The
[system map](docs/wiki/architecture.md) shows where to make a change, and
[validation](docs/wiki/validation.md) gives the build, test, and reproduction
commands.

- For native gameplay, trace the mechanic into `godot/Simulation`. Keep Godot
  presentation and input in `godot/scripts`. Python is a separate playable
  prototype and the source of recordings and historical reference fixtures.
- Preserve the fixed simulation step, seeded randomness, explicit player orders,
  and the terrain and formation checks used by the headless engine.
- Check the working tree before editing. Keep existing user changes and use an
  isolated user-data directory for Godot tests that write campaign saves.
- When a change affects a documented rule, update the guide that owns it.
  Update the wiki when an entry point, cross-system decision, or test recipe
  changes.
