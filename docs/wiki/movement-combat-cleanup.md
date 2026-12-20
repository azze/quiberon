# Movement and combat cleanup · 19 December 2026

[Wiki](README.md) · [Pre-change audit](simulation-audit.md) · [New measurements](simulation-audit/after/) · [Regression tests](../../godot/Simulation.Tests/MovementCombatIntegrationTests.cs)

## Current rules

- Native campaign, generated battles, custom battles, testing ground, named
  scenarios and the Matchup Lab use model movement. The main tick gives
  active units a [march](../../godot/Simulation/Core/BattleSimulation.cs)
  including arrivals, guns and the mission wagon. The isolated dry-ground
  demonstration still exercises FlexibleMarch. No regiment movement fallback
  runs on a blocked step or on contact. Rectangles remain useful for deployment,
  footprint checks and finding nearby units. MovementSystem retains helpers.
- Sustained melee and pursuit resolve local opponents. Individual exchanges
  are the default. Grouped timing batches the same model contacts. Impact is
  still a distinct, single charge event. Legacy `pulse` strings select exchanges
  on load. Disabling company layout does not change the casualty rule.
  The runner reports the effective mode. The Python prototype and the
  recording reader are separate. The dormant C# reference factories are gone.
- [Friendly separation](../../godot/Simulation/Movement/SeparationSystem.cs)
  previously computed the alternate position after marches had already
  picked their destinations. The next tick replaced the intent. Now the
  lower-priority neighbour receives a legal alternate destination before
  marching. Arrival clears the temporary goal. Move and Defend remember
  the resolved post until the order changes or the player repeats it.
  Travelling through a friendly formation remains legal. The search is
  bounded and can retry if terrain or other units leave no clearance.
- [Canister](../../godot/ARTILLERY_SPECIALISTS.md#canister-spread) sweeps a
  separate cone from each operational gun. The front travels at 100 m/s,
  spreads 6.88° either side and uses the battery's range. A living soldier
  or gunner in the cone gets one chance per gun, including friendlies.
  Obstruction, transmission, distance and projectile power matter. An empty
  file cannot take a hit. Individual pellets and shielding by troops are
  outside this approximation. [Source and tuning](../../godot/Simulation/Artillery/Canister.cs).

## Validation

Release xUnit passed 787/787. Godot built with zero warnings and errors.
Headless Godot passed combat (66), dynamics (41), sandbox (113), campaign
(124), shared-view (22), flexible march and Matchup Lab. These include
recording playback. Interactive 3D behaviour and rendering cost remain
untested here.

The overlap test starts two friendly centres one metre apart, protects a
player Hold and checks separation and cleared congestion after 700 ticks,
with and without companies. Another unit marches 180 m through a friend.
Other cases cover the first formation transition after arrival, old saves,
empty files, near and far cone rolls, survivor identities and gun crews.
A water-step test compares 2,436 poses against generic polygon clipping.

### Battle observations

[Combat counters](simulation-audit/after/combat.csv) and [cause of death](simulation-audit/after/damage.csv)
agree on total losses for all six samples. Active combatant ticks without
a march fell from 84 to zero on the Vistula and were zero throughout the other
samples. Single-stage AI battles use campaign seed 1796 with fresh forces.

| Stage | Result | Seconds | Mean / p95 tick, ms |
| --- | --- | ---: | ---: |
| Frontier | Commonwealth | 416.9 | 1.50 / 3.39 |
| Forest Road | Commonwealth | 360 | 1.09 / 3.98 |
| Vistula | Invaders | 213.5 | 2.24 / 8.23 |
| Rescue | Commonwealth | 413.7 | 1.46 / 2.45 |
| Intercept | Invaders | 315.9 | 1.77 / 2.82 |
| Two Eagles after rescue | Commonwealth | 540 | 2.29 / 3.78 |
| Two Eagles after intercept | Commonwealth | 540 | 2.06 / 3.10 |
| Warsaw | Invaders | 595.8 | 1.77 / 3.62 |

On the Vistula, canister accounted for 50 of 94 losses across both armies
(previously 212 of 289). Warsaw flipped from a successful defence to a
defeat with 4.2 seconds left. Round shot caused 564 of 861 losses there.
The comparisons include movement, contact and random-stream changes.
Use the isolated tests to judge the cone itself.

Both scripted campaign fixtures reached six victories and the decisive
ending. In [actual persistent runs](simulation-audit/after/carryover.csv),
1796 and 1798 lost at the Vistula, and 1797 reached the Frontier's 900 s
mission deadline. Both branch requests produced identical results before
the decision, so this is three independent runs. [Standalone stages](simulation-audit/after/campaign.csv)
exercise both branches even when the persistent roster fails early. The
runner's deployed count measures enemy positions changed at deployment.

[Foot](simulation-audit/after/foot.csv) and [swapped IDs](simulation-audit/after/swap.csv)
use seeds 17–21. Over 90 s, attacker / defender losses averaged 50.2 / 77.6
frontally and 30.4 / 64.9 at 90° in individual exchanges. All 20 exchange
trials reached the window limit. These are casualty samples, not wins.
In the [rear test](simulation-audit/after/rear.csv) all four squadrons
engaged within 0.1 s after a 180° impact in all five seeds.

## Performance

[Preset repeats](simulation-audit/after/presets.csv) use the audit's Release
runner recipe with seed 17, 100 warmup ticks and a 180 s limit. Values are
averages of two runs, including the two reported p95s. Allocation is per tick.
Both repeats agreed on checksum and RNG draw count in all three cases.
Only the river preset retained the old checksum. The rear battle now ends
at 92.1 s rather than 80.9 s. Timing changes include changed battle states.

| Preset | Mean ms before → now | p95 ms before → now | Bytes before → now |
| --- | ---: | ---: | ---: |
| Balanced Engagement | 1.083 → 1.261 | 3.381 → 1.901 | 82,661 → 80,547 |
| Company River Crossing | 0.573 → 0.598 | 2.176 → 1.923 | 494,174 → 168,587 |
| Squadron Rear Charges | 1.461 → 1.083 | 3.233 → 3.940 | 13,137 → 13,408 |

Water steps clip a small convex shape using stack storage. The three
warmed dry, open and blocked step probes each measured zero managed bytes.
The contact grid caches radii and uses integer cell keys. Separation reuses
battle-local scratch collections. The [load test](simulation-audit/after/load.csv)
with 60 battalions and 30 attacking pairs took 12.37 ms mean and 14.37 ms
p95, up from 11.65 and 13.29 ms for individual exchanges. Vistula allocations
fell from 1.82 MB to 0.94 MB per tick, while p95 rose from 5.88 to 8.23 ms.
Future profiling should separate intent allocation, contact spikes and the
cost of longer engagements. Check more Vistula and Warsaw seeds before
changing battery power or mission balance.

## Reproduce

Use the [audit commands](simulation-audit.md#verification-and-reproduction)
and [combat probe](simulation-audit/probes.md#casualties-and-tick-counters).
For the current campaign table use a 900 s window. From the repository root
after building the Release runner and setting the runner and out variables above, run

```bash
bash tools/dotnet.sh "$runner" --melee-trial 5 90 0 90 --swap > "$out/swap.csv"
for branch in rescue intercept; do
  bash tools/dotnet.sh "$runner" --campaign-fixture --branch "$branch" --seed 1796 --output "$out/fixture-$branch.json"
  for seed in 1796 1797 1798; do
    bash tools/dotnet.sh "$runner" --campaign-run --branch "$branch" --seed "$seed" --duration 900 --output "$out/$branch-$seed.json"
  done
  for stage in 1 2 3 4 5 6; do
    bash tools/dotnet.sh "$runner" --campaign-stage "$stage" --branch "$branch" --seed 1796 --duration 900 --output "$out/$branch-stage-$stage.json"
  done
done
```
