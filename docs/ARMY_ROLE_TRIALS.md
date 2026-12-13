# Army commander trials

The army commander gained artillery support positions, cavalry support checks, infantry objective assignments and a periodic review of objective progress. The most consistent gains came from the assignments. Of 120 matched map, side and seed combinations, these changed 28 former losses into wins and nine former wins into losses. Enabling progress reviews as well changed ten former wins into losses. [Controller rules](../godot/TACTICAL_DECISIONS.md) · [Individual results (CSV)](army-role-trials.csv)

## Outcomes and casualties

Each win column is out of 12. Casualties are mean personnel lost, rounded to the nearest whole person, in the order **tested army / opponent**. In the control, both armies run the preceding controller. In the other columns only the indicated army changes. Army 0 is the Commonwealth coalition in the campaign.

| Map and tested army | Previous wins | Roles wins | Roles + review wins | Previous casualties | Roles + review casualties |
|---|---:|---:|---:|---:|---:|
| Combined-arms sandbox, army 0 | 4 | 8 | 8 | 538 / 524 | 415 / 525 |
| Combined-arms sandbox, army 1 | 8 | 9 | 9 | 524 / 538 | 478 / 524 |
| The Frontier, Commonwealth | 12 | 12 | 12 | 52 / 370 | 43 / 361 |
| The Forest Road, Prussia | 0 | 0 | 0 | 256 / 137 | 256 / 137 |
| Defence of the Vistula, Prussia | 10 | 10 | 9 | 435 / 242 | 434 / 239 |
| A Dangerous Choice, rescue, Commonwealth | 5 | 4 | 4 | 233 / 156 | 168 / 136 |
| A Dangerous Choice, interception, Commonwealth | 11 | 12 | 12 | 26 / 98 | 5 / 58 |
| The Two Eagles, Commonwealth | 9 | 11 | 11 | 154 / 842 | 140 / 860 |
| The Two Eagles, invaders | 3 | 7 | 7 | 842 / 154 | 738 / 404 |
| The Road to Warsaw, invaders | 0 | 8 | 8 | 1,076 / 129 | 887 / 419 |
| **All tested matchups** | **62 / 120** | **81 / 120** | **80 / 120** | **414 / 319** | **356 / 366** |

With assignments alone, mean casualties across matchups were 357 / 367. Mean duration was 354 simulated seconds with the previous controller, 323 with roles alone and 323 with reviews. All runs produced a game result. Campaign deadlines count according to the authored mission rules. The two sides of the same baseline battle count separately when both are evaluated. The pooled averages weight each tested map and side equally.

## What changed on the battlefield

- **Artillery.** On The Two Eagles, the invaders averaged 9.8 salvos, up from zero. Their battery spent 265 seconds moving, down from 438. On Warsaw the two invading batteries together averaged 19.4 salvos, up from zero, and 338 battery-seconds moving, down from 680. Guns already contributing on the sandbox map did not consistently fire more.
- **Cavalry.** Unsupported engagements fell from 47 of 233 to 14 of 281. An engagement begins when a unit enters charging, melee or pursuit from outside those states. Support means another effective friendly combat regiment within 180 m of the target at entry. Independent pursuit is allowed, so an unsupported engagement can still be worthwhile.
- **Objective entry.** Two Eagles attackers first entered the area at 362 seconds on average, up from 130, despite winning more often. On Warsaw they entered in 10 of 12 runs, averaging 348 seconds when they entered, versus 12 of 12 at 76 seconds previously. Entry alone does not measure control or victory. On Forest Road the attackers entered in only one seed, at 258 seconds, in every mode.
- **Stalls and deadlines.** The observer counted seconds with an empty static objective and friendly infantry within 150 m of its edge after five consecutive seconds without at least 1 m of progress. It recorded zero on Forest Road in all modes and 0.4 seconds per run on the Vistula with review enabled. This measure misses units stalled farther away. Reviews gained no additional mission wins on this sample and cost one Vistula win. Rescue also deserves further work since saving more troops did not improve extraction success.

## Reproduction

From the project root, run one trial as follows.

```bash
bash tools/dotnet.sh build godot/Simulation.Runner -c Release
runner=godot/Simulation.Runner/bin/Release/net10.0/Simulation.Runner.dll
bash tools/dotnet.sh "$runner" --army-trial warsaw 31 1 Previous
bash tools/dotnet.sh "$runner" --army-trial warsaw 31 1 Roles
bash tools/dotnet.sh "$runner" --army-trial warsaw 31 1 Review
```

The CSV supplies the exact map, side, campaign seed and controller arguments for each run. Each row is an autonomous headless battle. Campaign maps start separately with the initial five-regiment player roster, without earned upgrades or prior rewards. The sandbox uses its authored force. Each comparison preserves deployment, terrain, simulation rules and random seed. The former Vistula crossing commander is included in the baseline. This is a controller comparison on fixed rosters and scripts. Human campaign difficulty and later recruitment builds require separate playtesting.

The first eight seeds were 7, 17, 31, 42, 73, 101, 301 and 1796. On four additional seeds (211, 307, 419 and 557), the previous controller won 22 of 40 matchups, roles won 25 and roles with reviews won 24. Twelve seeds per matchup can expose repeatable problems, but small win-count differences merit a larger sample.

Battery movement sums regiment movement seconds. Salvos count battery firing actions. Contact and gun metrics track the tested side's combat regiments registered at setup. First entry and idle time are sampled once per simulated second for attackers on fixed-area objectives. A blank entry means the measure did not apply or no entry was observed.

The final build reproduced all ten map/side rows for seed 31 in Review mode. In a separate check with the new default active on **both** sides, the Commonwealth won Forest Road at 360 s and the invaders won Vistula at 309.9 s, Two Eagles at 409.8 s and Warsaw at 439.8 s. These four runs used `--campaign-stage` with seed 31. The .NET suite passed all 666 tests and the Godot headless scripts passed 62 campaign checks and 23 AI/commander checks.
