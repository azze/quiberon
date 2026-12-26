# Native battle replays

**Phases 1–3 implemented · December 2026.** The first use case is sharing a custom
battle in which riders stop looking for opponents. Someone else should be able
to open one file, see the lead-up from any angle and inspect the same soldiers.
The same file should run in the standalone simulation for regression testing.

A battle using [Unit Designer](SANDBOX.md#unit-designer) stores its custom
definitions in the starting scenario's optional `templates` array. The
player's unit library is never consulted while reconstructing that battle.

## Save and watch a custom battle

1. Choose **Custom Battle**, deploy and start. Recording begins with the final
   deployment. Select a regiment of interest and press **Ctrl+M** or **Mark
   moment**. Add an optional one-line note and confirm. This also works while
   paused or with no regiment selected. Press Space to resume.
2. Use **Save replay** during play or in **Battle results** to keep a named
   `.qbr` file. Saving pauses play. The picker defaults to `user://replays/`.
   Exports end at the last completed tick and include all bookmarks so far.
3. On the main menu choose **Last battle** to watch the latest automatic save,
   or **Native Battle Replay** to open a file from a matching simulation build.
   Playback starts paused. The empty inspector shows the build and result or
   partial status. The status bar shows the last verified tick. A mismatch
   stops playback.
4. Drag the timeline to a time and release to reconstruct the fight. Press
   **Esc** during a long seek to stop at the current reconstruction tick.
   Gold ticks show bookmarks. Pick one from **Bookmarks** to focus its regiment,
   watch up to five seconds of lead-in at the chosen speed and pause on the
   exact marked tick. The clock uses minutes, seconds and tenths.
5. Press Space to play, period to step and R to restart. Click a regiment to
   inspect it. Use F to focus, C to follow, F4 for melee activity in 3D,
   Tab for the battle report and **2D view** to change views. Playback is
   read-only. Share the file with the tick and regiment ID for investigation.

For the [F4 fighter inspector](README.md#inspecting-individual-fighters),
include the model ID too. Hover or click a dot to inspect a survivor. F2
toggles numbers and F3 toggles all opponent links. Seeking rebuilds each
fighter's last attack from the original combat calculations. The attack tick
labels the step being processed, so an attack at tick 4005 first appears
in frame 4006 (6:40.6). No extra rolls or replay fields are needed.
Recordings still require a matching simulation build.

**Last battle** is a single rolling file at `user://last-battle.qbr`. On Linux
the default directory is `~/.local/share/QuiberonViewer/`. The game writes
it on results, restart, rematch or normal exit from a custom battle with at
least one completed tick. Entering deployment and watching replays leave it
alone. Keep a named export for anything you want to retain. A crash before
the next save can lose progress.

The viewer uses [LiveSimulationBridge](scripts/simulation_adapter/LiveSimulationBridge.cs)
for both live and recorded native frames. [SimulationClock](Simulation/Core/SimulationClock.cs)
delegates each tick to the recorder or player, including every tick in a
multi-step frame. Army policy changes and late officer edits before the first
step are logged in sequence. A commander reroll records the selected identity.
Playback has no connection to a campaign session. Campaign and testing ground
capture are reserved for phase 4.

Use the same simulation assembly for recording and playback. With the normal
Godot Debug build, run these commands from the repository root.

```bash
bash tools/godot.sh -- --replay=/absolute/path/to/battle.qbr --paused --seek=25
bash tools/dotnet.sh run -c Debug --project godot/Simulation.Runner -- \
  --replay /absolute/path/to/battle.qbr --verify --at-tick 250 --unit 0
```

## Try it headlessly

The standalone .NET runner can record and verify a battle. From the project
root, run the four-regiment cavalry example in two processes.

```bash
bash tools/dotnet.sh run -c Release --project godot/Simulation.Runner -- \
  --scenario scenarios/replays/crossing-riders.json \
  --inputs scenarios/replays/crossing-riders.inputs.json \
  --record /tmp/riders.qbr > /tmp/riders-run.json

bash tools/dotnet.sh run -c Release --project godot/Simulation.Runner -- \
  --replay /tmp/riders.qbr --verify --at-tick 250 --unit 0
```

The second command needs only the replay and a matching simulation build.
It samples Blue 1 after 25 seconds and checks the rest of the fight through
tick 320. The JSON shows the last external order, current order, enemy contact,
opponent assignments and activity counts among surviving models. Assignments
include fighters closing on an opponent. F4's Fighting count covers attacks
on the preceding step. Omit `--unit` to sample a full snapshot or omit
`--at-tick` to inspect the unit at the end. Without either, the runner prints
the verification summary, including bookmarks. Godot takes `--seek` in seconds.
The runner takes `--at-tick` in completed simulation steps. A null result describes a partial battle.

Add `--record FILE.qbr` to `--scenario`, `--combat-scenario` or `--battle-config`
runs. Use a separate destination from any report or input. The optional
`--inputs` file is a JSON array with zero-based contiguous sequence numbers,
ordered by tick. Each item supplies either a complete C# command, as in the
[fixture](../scenarios/replays/crossing-riders.inputs.json), or an army change
such as `{"tick":12,"sequence":0,"army":1,"strategy":"hold_the_line"}`.
A null strategy returns that army to manual control. Tick-zero inputs can
also carry an officer assignment or the list of army commanders. The runner rejects
unused external inputs after an early finish.

Verification is the default. A mismatched build, invalid timeline or different
check produces a nonzero exit. The build identifier is the simulation
assembly's module version ID and includes embedded gameplay resources. Keep
the same build configuration. Even a Debug/Release switch can change it.
Use `--unverified` in place of `--verify` to explicitly experiment with the
same inputs on a different build. This still validates the file structure
and skips all state checks. Cross-platform equivalence is untested.

### Simulation API

[ReplayRecorder](Simulation/Replay/ReplaySession.cs) owns the battle and
freezes the scenario at construction. Submit external actions via `Issue` and
`ConfigureArmy` and advance via `Step`. Calling the underlying battle directly
bypasses recording. `Export().Save(path)` writes a completed prefix at any time.
Use `new ReplayPlayer(ReplayFile.Load(path))` and call `Step()` until false.
Call `recorder.Mark(regimentId, note)` to add a bookmark.
Use `player.SeekTowards(tick, budget)` repeatedly until it returns true or omit
the budget to complete the seek synchronously. Read `player.Battle` again
after rewinding because the player reconstructs it from the frozen start.
Checks cover tick zero, every 50 steps, each marked tick and the final state. Pass
`checkInterval: 1` to the recorder for a short per-tick investigation.

[ReplayFile](Simulation/Replay/ReplayFile.cs) limits a recording to 32 MiB
decompressed, one million ticks and 100,000 external inputs. It uses a temporary
file and atomic replacement. Checks diagnose simulation drift. They do not
establish authorship or guarantee that arbitrary files are safe. Use trusted
recordings. The [state projection](Simulation/Replay/ReplayCheck.cs) includes
model and opponent identities, activity, positions and combat state. It cannot
restore the full simulation from a check.

## Record decisions and reconstruct the fight

Use the fixed 0.1 s simulation step to regenerate movement, AI, ammunition,
casualties, duels and mission events. This keeps recording cost independent of
render FPS and lets a developer inspect simulation internals on demand.
The trade-off is that exact reproduction depends on compatible game code and
data. Long-term visual archiving would need a separate sampled recording.

Keep the engine-facing types in `Simulation`. Put file dialogs, playback controls
and camera behavior in `scripts`. The bridge forwards external actions to one
typed input gateway shared with the headless player. Never record internal AI
decisions as player commands.

### File v1

Use gzip-compressed UTF-8 JSON with [ScenarioJson](Simulation/Core/ScenarioDefinition.cs)
conventions and an explicit replay schema. Serialize in C# to preserve 64-bit
seeds and double coordinates. The file is self-contained for a compatible build.

| Section | Contents |
| --- | --- |
| Header | Magic, schema, simulation assembly ID, runtime/platform and tick duration |
| Start | Frozen scenario including title, player army and final deployment edits, plus deployment switches |
| Inputs | Ordered tuples of completed tick, sequence, action type and payload |
| Checks | Tick zero, periodic, marked and final state digests, per-regiment digests and RNG draw count |
| Markers | Optional array in tick order, up to 256 entries. Each contains a tick, optional regiment ID and single-line note up to 160 UTF-16 code units. Notes do not affect simulation digests |
| End | Last completed tick and nullable expected outcome |

**Capture initialization exactly.** In [LiveSimulationBridge](scripts/simulation_adapter/LiveSimulationBridge.cs),
the custom deployment preview disables army planning. `StartDeployedBattle`
initializes again with the final custom scenario. Freeze the actual arguments
to this last `Create` before generated commanders are written back. Include
resolved terrain, weather, seeds, scenario commands, gameplay flags, officers,
upgrades, player placements, AI settings and any mission definitions. Embed
the map so moving or editing its source file cannot change the recording.
Replay the same initialization once. Feeding AI-adjusted positions back
through deployment can move batteries twice or change limber timers.

For future campaign capture, where deployment reuses the preview battle, retain
the last construction recipe and log subsequent accepted setup edits, including
direct placement and commander changes. Discard abandoned previews. Verify
the effective starting positions, officers, orders and deployment state at
tick zero. Each reset or rematch starts a new recording.

### The timing contract

Let S(t) be the state after t completed steps, before new external inputs.
For each t below the saved end tick, use this order.

1. Apply external actions stamped t in original sequence. Enqueue the complete
   [Command](Simulation/Orders/Command.cs) via `Issue`. Execute direct changes
   such as `ConfigureArmy` synchronously in their original place in the sequence.
2. Run `ScenarioDefinition.IssueScheduled` exactly once, as the live
   [SimulationClock](Simulation/Core/SimulationClock.cs) does before each step.
3. Call `BattleSimulation.Step()` once. Verify S(t+1) if a check is due.

Record the resolved move destination, facing and crossing after preview
adjustments, plus target, formation, autonomy, keep ranks, advance by fire,
gait, ammunition and fire discipline as applicable. Preserve nullable fields,
multiple orders in one tick and commands later ignored by the simulation.
Omit UI requests rejected before submission. `ScheduledCommand` only covers
orders and formations. Keep scenario schedules separate from the input log.

Buffer paused inputs until the next step. A partial export at tick 2720
(04:32) ends at S(2720), excluding everything pending for step 2720. Preserve
the live queue so saving cannot change play. Cache the last completed check
or compute it before the first direct edit at a tick. Pause, speed and camera
control the viewer only. Stop at the recorded end even in a partial battle.

## Verification, inspection and seeking

- Fingerprint the actual simulation build and gameplay resources, including
  local edits. A commit ID alone misses uncommitted changes. Handle schema
  support separately from simulation compatibility.
- Hash a versioned binary projection with fixed ordering and numeric precision.
  Include stable IDs, strengths, morale, orders, AI targets, formations, charge
  and gun timers, projectile state, mission state, RNG draw count and individual
  model positions, opponents and activity. Use per-regiment subhashes for
  diagnosis. Avoid presentation state, transient profiling data and runtime
  object hash codes. A matching sample checks those fields at that instant.
- On divergence pause, identify the last matching and first differing check,
  affected regiments and expected/actual RNG counts. Include unexpected early
  results. Never claim the exact first bad tick from sparse checks. Offer an
  explicitly **unverified** run on changed builds for comparing a fix. Preserve
  the original recording. Reject malformed or unsupported files.
- Forward seeks run ordinary ticks without rendering intermediate states.
  Backward seeks rebuild from the start. The viewer waits for slider release
  and targets 8 ms of work per rendered frame. A single tick can run longer.
  Seeking clears stale effects and interpolation. At pause the viewer shows
  the completed state with `MeleeActivity` from its last step.
  `BattleSnapshot` lacks the full movement, RNG, AI and duel state for resuming.
- Keep [Python playback](scripts/playback.gd) and its indexed frames intact.
  Distinguish access to a native simulation from permission to give orders.
  Enforce read-only playback in the bridge as well as the HUD. Disable
  campaign completion, autosaves, rewards, setup edits and recursive recording.
- Validate lengths, decompressed size, tick limits, IDs, numeric values and
  ordering before playback. Allow only known data and action types. Never
  resolve paths or execute scripts from a shared file. Save via a temporary
  file and atomic replacement. Surface failures without losing the live log.

## Delivery order and acceptance checks

1. **Headless round trip (implemented).** [ReplayTests](Simulation.Tests/ReplayTests.cs)
   cover crossing riders at every tick, same-tick orders, paused edits, scheduled
   actions, strategy changes, mission results, altered inputs and truncated files.
2. **Custom battle recording and playback (implemented).** The
   [Godot replay test](tests/test_native_replay.gd) covers the finalized
   deployment, policy and officer changes, both export controls, restart,
   rematch, partial and finished battles, exact frame comparison and spectator
   restrictions. A short rear-charge test with depleted defenders reached Blue
   victory at tick 528 in Godot and in the standalone Debug runner.
3. **Investigation tools (implemented).** Bookmarks, precise playback stops,
   cancellable seeks and automatic last-battle storage for custom battles.
4. **Campaign and testing ground (deferred).** Record individual encounters with their
   objectives, temporary forces and reinforcements. Test that opening,
   seeking and finishing a replay leave all campaign files unchanged.

### Phase 3 validation

All 843 Release .NET tests passed, including 13 replay cases. The tests cover
multiple marks at a paused tick, invalid markers, verification after repeated
seeks and precise stops at 0.25×, 1× and 10×. Godot replay and menu tests cover
the rolling slot, named exports, seeking, cancellation, unit focus and frame
equality. A separate Debug runner verified a Godot export through tick 75,
including the bookmark for regiment 0 at tick 65.

A local Release probe used the six-unit
[Vistula lab](../scenarios/presets/environment_vistula_lab.json), seed 1796,
1,200 ticks (120 simulated seconds), and marks at 207 and 697. With tiered
compilation disabled, after warm-up the median of eight alternating runs per
mode was 285.4 ms without recording and 289.0 ms with recording (+1.2%).
These exclude initialization, export and rendering. The file was 11,500 bytes.
All runs produced the same final state digest.

| Verified seek in ticks | Median headless time, five runs |
| --- | ---: |
| 0 → 1,200 | 292.8 ms |
| 1,200 → 900 | 234.5 ms |
| 900 → 300 | 64.7 ms |
| 300 → 600 | 69.5 ms |
| 600 → 0 | 1.1 ms |

These measure simulation work. Viewer wall time also depends on frame rate
and rendering. Rewinding near the end of a long battle can cost almost a full
resimulation. There are no resumable checkpoints yet.

### Phase 1 validation

The Release CLI recorded the six inputs and eight checks in 3,873 bytes on
Linux x64. A separate process verified through tick 320. At tick 250 Blue 1
had 80 survivors, with 59 fighting, 12 blocked and 9 closing. Moving the
gallop input one tick later caused the CLI to exit with code 1 at the first
periodic check (tick 50). The per-tick test identified the first difference
at tick 9. The Vistula laboratory, company river crossing preset and combined
arms scenario also round-tripped. The complete suite passed 840 tests,
including 10 replay cases.

### Earlier feasibility check

A temporary Release probe used seed 17 and the four crossing cavalry lines
from MountedCrowdTests. It issued trot for regiment 0 and four cyclic attack
orders at tick 0, then gallop for regiment 0 at tick 8. Another process loaded
the compressed scenario and six commands and stepped headlessly. All 321
states through 32 seconds matched on this machine, including snapshots,
rider IDs, positions, opponent regiment IDs and F4 activity. Final strengths
were 74/85/95/91. Moving gallop to tick 9 first diverged at S(9) and produced
73/84/95/93. The input payload was 772 bytes compressed, excluding verification
and metadata. Three headless rebuilds took 169–321 ms each. This small test
leaves long battles, cross-platform playback and full UI capture to validate.
