# Opposed melee duels

[Wiki](README.md) · [Combat rules and formula](../../godot/COMBAT.md#opposed-duels) · [Archetype fields](../../simulation_data/regiment_archetypes.md#melee-charges-and-pursuit) · [Earlier investigation](melee-roadmap.md#630--national-cavalry-against-the-last-rocket-crewman)

The same resolver runs in native campaign, custom battles, the matchup lab
and practice. Two fighters targeting each other share a timer. Equal
fighters each have a 6% chance of killing the other when it expires.
Compare current skills, adding half a percentage point per point of advantage,
with each probability limited to 1–20%. Only physical contacts count.
A defender can fight back against one of up to three attackers. Extra
attackers get their own chances and the surrounded fighter loses half a
skill point per additional opponent.

Individual timers draw 1–3 s with an average of 2 s. Fatigue still reduces
skill by up to three points. It no longer slows either participant's timer
or a one-way attack. Grouped mode retains its fixed two-second cadence.

## Reading an exchange

Select a regiment in a 3D battle or native replay, press **F4**, pause
and click a fighter. Press **.** to step. **Last attack** records the roll
that actually happened. **Current** recalculates both skills and chances
as the contact changes. The compact panel omits the detailed rows on small
screens.

![Pinned surviving gunner and rider in a native replay](duel-inspector.png)

The gunner starts at 4, loses 3 for wavering and 1 for facing three
attackers, and reaches the floor of 1. The rider starts at 12 and loses
5 from cohesion, fatigue and morale. Their effective skills are 1 and 7.
The rider now has a 9% chance and the gunner a 3% chance. During the
previous exchange the gunner was still shaken and had a 3.5% chance.
The 87.29% roll missed both intervals. Either fighter might lose contact
before the next exchange.

## Current balance

[70 trial results with strike breakdowns](duel-balanced.csv). Ten seeds
(17–26) per pairing, frontal attack from 100 m against a holding opponent,
both sides holding fire. Losses include initial impact and follow-up
through victory. All trials resolved within 120 s. Each skill point changes
the chance by 0.5 percentage points. An additional attacker now costs the
defender 0.5 skill, giving a 0.25 percentage point shift before limits.

| Attacker → defender | Mean losses, attacker / defender | Attacker wins |
|---|---:|---:|
| Standard infantry → same | 117.2 / 136.2 | 8/10 |
| Prussian Grenadiers → infantry | 41.3 / 154.0 | 10/10 |
| Infantry → Citizen Militia | 52.8 / 136.5 | 10/10 |
| Scythemen → infantry | 56.7 / 143.3 | 10/10 |
| National Cavalry → Hanover rockets | 0.3 / 11.7 | 10/10 |
| National Cavalry → infantry | 40.4 / 18.7 | 0/10 |
| Prussian Cuirassiers → infantry | 39.9 / 37.9 | 0/10 |

The grenadier casualty ratio fell from 10.6 to 3.7 infantry per grenadier.
Losses through the first rout averaged 38.7 / 118.3. The live rule halves
the penalty before applying the minimum skill of 1. The earlier sensitivity
trial adjusted the odds after the skill floor and averaged 41.2 grenadier
losses. The difference matters for fighters already at minimum skill.

## Earlier matchups before reducing skill and outnumbering effects

[All 140 results](duel-matchups.csv). Ten seeds per row (17–26) on each
build. Blue attacks directly from 100 m. Red holds. Both hold fire.
The clock starts at the order and stops at victory or 120 seconds.
Losses are mean attacker / defender melee losses including the initial
impact and follow-up. The exchange counter records opportunities, so a
mutual duel contributes two even though it uses one draw. No run timed out.

| Attacker → defender | Previous losses | Opposed losses | Mean seconds, previous → opposed | Attacker wins in each sample |
|---|---:|---:|---:|---:|
| Standard infantry → same | 70.5 / 104.3 | 83.6 / 144.9 | 102.5 → 78.2 | 9/10 |
| Prussian Grenadiers → infantry | 42.8 / 131.7 | 16.7 / 176.2 | 90.6 → 74.2 | 10/10 |
| Infantry → Citizen Militia | 51.6 / 94.1 | 21.4 / 150.0 | 97.3 → 72.4 | 10/10 |
| Scythemen → infantry | 46.5 / 126.3 | 25.6 / 155.3 | 93.6 → 68.4 | 10/10 |
| National Cavalry → Hanover rockets | 0.1 / 9.9 | 0.5 / 12.3 | 29.7 → 26.9 | 10/10 |
| National Cavalry → infantry | 35.9 / 15.3 | 42.2 / 12.6 | 63.6 → 55.5 | 0/10 |
| Prussian Cuirassiers → infantry | 38.8 / 15.2 | 39.0 / 45.6 | 64.2 → 62.6 | 0/10 |

The results separate cavalry types and increase the cost of losing a melee.
Check how much of the loss occurs after a rout before strengthening elites.
The frontal charges include the advantage of an opening impact. A firing
line that can shoot during the approach presents a different test, especially
for Scythemen. Seeds match across builds but changes to draws and losses
alter later encounters. These are small balance samples.

## Earlier loss breakdown

[Per-seed breakdown](duel-breakdown.csv). Repeating the 70 trials after
removing the fatigue delay reproduced all original matchup CSV values.
Neither of the following fights accumulated enough fatigue to incur a
skill penalty on a strike through the first rout. The timing change is
more visible in the exhausted rider test below.

| Attacker against 240 holding infantry | 200 Prussian Grenadiers | 100 Prussian Cuirassiers |
|---|---:|---:|
| Initial defender losses from impact | 9.2 | 3.9 |
| Strikes through first rout, attacker / defender | 879.4 / 915.8 | 447.5 / 926.6 |
| Mean kill chance per strike, attacker / defender | 13.15% / 1.41% | 9.08% / 4.29% |
| Mean effective skill on own strikes, attacker / defender | 14.37 / 7.70 | 12.57 / 10.15 |
| Losses through first rout including impact, attacker / defender | 15.2 / 124.5 | 39.0 / 45.6 |
| Additional losses after first rout, attacker / defender | 1.5 / 51.7 | 0 / 0 |
| First side to break in all ten runs | Defender | Attacker |

The 14 vs 10 base skill comparison alone produces 10% vs 2%, a fivefold
difference. As one side loses men it also loses cohesion and morale. The
grenadiers averaged +0.79 cohesion points and zero morale penalty on their
strikes, compared with −0.88 and −1.16 for the defenders. This frequently
leaves the infantry near the 1% minimum. The disparity is large before
pursuit. Beyond that point another 51.7 infantry died on average.

The cuirassiers have higher base skill (16) but every attack in this sample
met a prepared front. [Readiness](../../godot/Simulation/Combat/CavalrySystem.cs)
can cut initial impact by 85%, and a repulsed charge costs cohesion and
morale. The riders then faced twice as many attacks. Of 926.6 defending
strikes, 685.0 were one-way. A one-way strike means the target was not
targeting that opponent. It could still fight someone else. Riders averaged
−1.38 skill from multiple opponents on their own strikes versus −0.09 for
the infantry. Their mean cohesion and morale penalties were −0.75 and
−1.29. The infantry had +0.34 and −0.08 respectively.

### Sensitivity checks

These experiments ran in a separate build using the same ten seeds per
matchup. Each row gives mean final losses, attacker / infantry. The final row
is now the default. The experiments
change only the odds formula unless specified. Routing and movement stay
active throughout.

| Trial | Grenadiers | Cuirassiers | Cuirassier wins |
|---|---:|---:|---:|
| Original opposed rules | 16.7 / 176.2 | 39.0 / 45.6 | 0/10 |
| Equal base skill of 10 in duels only | 100.4 / 133.7 | 45.6 / 7.6 | 0/10 |
| Omit cohesion points | 26.2 / 174.1 | 35.4 / 80.1 | 1/10 |
| Omit morale points | 17.8 / 172.7 | 35.5 / 66.1 | 0/10 |
| Omit both cohesion and morale points | 35.8 / 161.1 | 32.2 / 111.5 | 1/10 |
| Omit outnumbering points | 14.5 / 179.8 | 22.7 / 143.0 | 7/10 |
| Half weight for outnumbering | 16.1 / 177.3 | 32.1 / 93.9 | 2/10 |
| 0.5 percentage points per skill point | 42.2 / 154.8 | 41.3 / 29.8 | 0/10 |
| 0.5 points per skill point and half weight for outnumbering | 41.2 / 154.0 | 39.9 / 37.9 | 0/10 |

Grenadiers won all ten in each row except the equal-base trial (8/10).
The smaller slope avoids
pushing ordinary opponents to the minimum so quickly. Outnumbering already
generates additional real attacks, so the extra skill penalty was also halved.
Flank charges and mixed melees still need broader playtesting. These trials cannot establish historical
loss rates.

## Isolated crewman

[All 120 results](duel-remnants.csv). A controlled reconstruction of the
last rocket crewman's situation starts 6 m apart, with a supporting infantry
regiment 105 m away. National Cavalry begins shaken at 40 cohesion, 58 fatigue
and 52 morale. The Hanover battery has one surviving gunner at 88 cohesion
and 65 morale. Contact began at 2.7 s in all runs. No impact roll was needed.

| Rules, seeds 17–46 | Killed | Routed | Still fighting at 75 s | Mean observed seconds from contact |
|---|---:|---:|---:|---:|
| Previous | 19 | 0 | 11 | 46.06 |
| Opposed, fatigue delay | 21 | 9 | 0 | 6.54 |
| Opposed, no fatigue delay | 25 | 5 | 0 | 5.87 |
| Current, reduced skill and outnumbering effects | 22 | 8 | 0 | 6.61 |

The previous mean includes 72.3 s of observation for each unresolved fight.
It understates how long those fights would have taken to finish. The longest
run under any opposed system took 10.4 s from contact. Local isolation and suspended idle recovery
can now force a rout even with a long sequence of missed attacks. No special
rule kills the last gunner. The old recording needs its matching simulation
build. New recordings use the current build and its random sequence.

## Performance and campaign checks

Original opposed rules with the fatigue delay. Release headless simulation,
individual exchanges, simultaneous infantry
charges, 200 warmup ticks and 120 timed ticks per size. Each cell gives
mean / p95 milliseconds per 100 ms simulation step. These single runs include
movement and casualties. They exclude Godot rendering.

| Regiments | Previous | Opposed |
|---:|---:|---:|
| 12 | 2.272 / 2.874 | 2.316 / 2.865 |
| 24 | 4.553 / 5.424 | 4.736 / 5.697 |
| 36 | 6.829 / 8.025 | 6.879 / 7.862 |
| 60 | 11.427 / 12.989 | 11.640 / 13.375 |

Separate campaign stages, seed 1796, default roster, AI on both sides.
Each cell gives winner, simulated seconds, then mean / p95 milliseconds per tick.

| Stage | Previous | Opposed |
|---|---|---|
| The Frontier | Blue, 400.2 s, 1.47 / 3.63 | Blue, 529.3 s, 1.21 / 2.54 |
| Defence of the Vistula | Red, 211.6 s, 2.19 / 5.49 | Red, 204.9 s, 2.37 / 8.77 |
| The Road to Warsaw | Blue, 575.4 s, 1.76 / 3.18 | Red, 504.6 s, 1.67 / 3.90 |

The 60-regiment mean rose 1.9%. Vistula's p95 rose more substantially.
Battle lengths, losses and movement paths differ, so profile comparable
crossing and contact windows before attributing the Vistula change to the
resolver. Repeat Warsaw across seeds and real campaign builds before changing
difficulty. These isolated runs skip progression and rewards.

## Reproduce

From the repository root, the first two trials print per-seed CSV.
Append `--breakdown` to `duels 10` to record starting strength, failed
charges, impact losses, losses through the first rout and strike details.
Strike counts include both sides of mutual exchanges. The observer stops
after the first rout tick or runs to the end if neither side breaks.
Chance and skill components are means over each side's own resolved strikes
within one run. Tables average those per-run values equally. The campaign
runner emits a JSON report. Use stage 1 or 6 to check the
other two missions.

```sh
bash tools/dotnet.sh test godot/Simulation.Tests -c Release --filter FullyQualifiedName~DuelTests
bash tools/dotnet.sh run --project godot/Simulation.Runner -c Release -- --melee-trial duels 10
bash tools/dotnet.sh run --project godot/Simulation.Runner -c Release -- --melee-trial remnant 30
bash tools/dotnet.sh run --project godot/Simulation.Runner -c Release -- --melee-trial benchmark
bash tools/dotnet.sh run --project godot/Simulation.Runner -c Release -- --campaign-stage 3 --seed 1796 --duration 750
```

[Trial setups](../../godot/Simulation.Runner/DuelTrial.cs) · [Rules](../../godot/Simulation/Combat/DuelRules.cs) · [Contact resolver](../../godot/Simulation/Movement/FlexibleMarch.Exchanges.cs) · [Focused tests](../../godot/Simulation.Tests/DuelTests.cs)
