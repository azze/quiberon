# Regiment stat reference

Edit [regiment_archetypes.json](regiment_archetypes.json) to tune the Godot/C#
roster. Each entry defines a regiment type. Search by its stable `id`, such as
`commonwealth_regulars` or `prussian_line`. The table defaults below apply to
fields omitted from an entry. Most multipliers use `1.0` for standard
behaviour. Distances are in metres and timers in simulation seconds.
[C# schema and defaults](../godot/Simulation/Units/RegimentArchetype.cs)

For sandbox experiments, [Unit Designer](../godot/SANDBOX.md#unit-designer)
lets you copy any official entry, tune it and run matchups without rebuilding.
Its versioned files add a `visualProfile` pointing to an official model of
the same category. Faction chooses the uniform palette. Custom IDs begin with
`custom_` and are local to the sandbox or the scenario that embeds them.

## Editing and testing

1. Change one or two values at a time. Test the same matchup and seed before
   and after the edit so you can see which difference they make.
2. Rebuild with `bash tools/dotnet.sh build godot/Quiberon.csproj` and relaunch
   Godot. The build embeds the JSON in the simulation DLL.
3. Use a fresh campaign if you change `strength` or `faction`. Existing campaign
   saves validate each regiment's saved maximum strength and faction against
   the archetype. Keep `id` stable so saves and scenarios can still resolve it.
   The `strength` value on an individual scenario unit controls its starting
   headcount up to the archetype's maximum.

The standalone Python game has its own definitions. The migration tests
compare the shared archetypes with Python and preserve several original
balance values. A deliberate balance change to a shared unit may require
reviewing those reference expectations. [Python profiles](../simulation/archetypes.py)
· [Validation commands](../docs/wiki/validation.md)

## Identity and roles

| Field | Default | Effect |
|---|---|---|
| `id` | Required | Stable key used by scenarios, saved rosters, and visual profiles. |
| `name` | Required | Base display name. |
| `campaignName` | Empty | Display name used by the native catalogue and campaign when supplied. |
| `faction` | Required | Faction identity for the roster, visuals and some commander effects. The scenario assigns battlefield sides separately. |
| `symbol` | Required | Short marker shown on the battlefield. |
| `category` | Required | `infantry`, `cavalry`, or `artillery`. Selects category-specific movement, combat and visuals. |
| `role` | Empty | Tactical role. `rifles` and `skirmisher` use harassment behaviour, `militia` can hold a defensive line, and `light_cavalry` is selective about charges. Infantry with `assault` and a null weapon is melee-only. |
| `trait` | Empty | Recognized specialization key. `drill` enables cohesion-dependent drill, `aimed` enables a stationary rifle bonus, `woodland` enables woodland effects, `prestige` supplies morale support, and `exploit` boosts suitable cavalry impacts. The horse battery's `rapid` profile gets its timings from the numeric fields. |
| `ability` | Empty | Descriptive text for the specialist ability. |
| `campaignCore` | `false` | Marks an entry as part of the 15-unit campaign core roster. Recruitment uses campaign availability rules. |
| `tags` | Empty list | Classification tags. `citizen` makes the unit eligible for citizen-specific command effects. |

[Unit catalogue](../docs/COMMONWEALTH_STAGE1.md#core-roster) ·
[Specialist mechanics](../godot/ARTILLERY_SPECIALISTS.md) ·
[Authoritative recruitment rules](../godot/Simulation/Campaign/CampaignSession.cs)

Commander upgrade eligibility uses a separate check based on category, formation,
and certain stable archetype IDs. [Upgrade eligibility](../godot/Simulation/Commanders/UpgradeSystem.cs)

## Movement, formations, and morale

| Field | Default | Effect |
|---|---|---|
| `strength` | Required | Maximum personnel or horsemen. A new full regiment starts here, and current strength influences volley size and how many fighters can engage.
| `speed` | Required | Base speed in m/s before formation, terrain, fatigue and congestion. |
| `turnRate` | Required | Base turning rate in radians per second before formation and situational modifiers. |
| `formations` | Required | Allowed formations from `line`, `column`, and `skirmish`. |
| `defaultFormation` | Required | Formation used when the scenario gives none. Include it in `formations`. |
| `formationTime` | `1.0` | Scales the time to change formation. Drill and commander effects stack subject to the existing minimum duration. |
| `manoeuvreLoss` | `1.0` | Scales cohesion loss on turns and contributes to congestion-related loss in commander-enabled battles. Lower values retain more cohesion. |
| `forestSlow` | `1.0` | Scales the woodland speed penalty. Lower values reduce the slowdown. |
| `forestLoss` | `1.0` | Scales cohesion loss while marching in woodland. Lower values reduce disruption. |
| `slopeLoss` | `1.0` | Scales cohesion loss from marching over steep terrain. Speed on slopes comes from the shared category profile. |
| `initialMorale` | `85` | Starting morale on the 0–100 scale, unless a scenario gives an explicit value. |
| `recovery` | `1.0` | Scales ordinary cohesion recovery and morale recovery in safety or while rallying. Eligibility and caps are set by the recovery rules. |
| `discipline` | `1.0` | Higher values reduce incoming morale loss and help ordinary morale recovery away from threats. |
| `shockResistance` | `1.0` | Scales incoming morale shock from hits and nearby routs. Lower values resist more shock, within the applicable shock floors. |
| `defensiveResolve` | `1.0` | Values below `1.0` reduce incoming shock while holding a prepared position. The unit needs a steady, stationary line with at least 60 cohesion. |

[Formation profiles](../godot/Simulation/Units/Formation.cs) ·
[Terrain movement](../godot/Simulation/Terrain/TerrainMap.cs) ·
[Morale and recovery](../godot/MORALE_CAVALRY.md)

## Weapons and woodland combat

Set `weapon` to an object for a ranged unit, or use `null` for a unit without
ranged fire. The object fields below use defaults only when the object exists.

| Field | Default | Effect |
|---|---|---|
| `weapon` | `null` | Optional ranged weapon profile. |
| `looseVolleyParticipation` | Unset | Optional archetype-level fraction of current strength firing each volley in Loose formation, bounded to 0–1. Firing-lane and volley modifiers apply, with a one-shot minimum when a volley is permitted. |
| `weapon.id` | `musket` | Weapon name in the data. Current profiles use `musket`, `rifle`, `round_shot`, `rocket`, `shell`, or `girardoni`. Rockets and shells burst on contact. Shells use a higher ballistic arc than round shot. |
| `weapon.range` | `155` m | Nominal firing range. The AI also uses it to estimate usable engagement distance. |
| `weapon.reloadSeconds` | `12` s | Base time between ordinary salvos, or the full reload time after depleting a magazine. Subject to existing reload modifiers. |
| `weapon.magazineCapacity` | `0` | A positive value tracks an independent magazine per soldier. Each shot spends one round, and empty magazines refill after each soldier's reload. |
| `weapon.cycleSeconds` | `0` s | Base interval between shots while a repeating weapon still has rounds. Set a positive value for repeating weapons. |
| `weapon.volleyFraction` | `1.0` | Scales the number of shots in an infantry volley and the direct morale shock of infantry fire. For repeating rifles it scales only direct morale shock. |
| `weapon.accuracy` | `1.0` | Multiplies the hit probability of infantry fire before the final cap. Rockets and shells divide horizontal scatter by this value (bounded to 0.05–3) before the existing distance cap. Round shot and canister use their usual spread. |
| `concealment` | `1.0` | Higher values make the target's woodland location more opaque to observers. |
| `forestVision` | `1.0` | Below `1.0`, a regiment observing from woodland loses less visibility to vegetation. |
| `forestFire` | `1.0` | Scales the penalty for firing from woodland. Lower values reduce the penalty. |
| `forestAim` | `1.0` | Below `1.0`, the regiment retains more of its firing accuracy through vegetation while in woodland. |
| `forestAccuracy` | `1.0` | Scales the woodland accuracy effect. It blends from `1.0` on open ground to the configured value as forest cover increases. |

Hills, buildings, and vegetation still govern sight and firing lanes.
The woodland combat coefficients apply in scenarios with specialists enabled.
[Sight and firing calculations](../godot/Simulation/Combat/CombatSystem.cs)

## Melee, charges, and pursuit

| Field | Default | Effect |
|---|---|---|
| `meleeSkill` | `10` | Base skill per fighter. Use 1–20. Each point of advantage adds half a percentage point to the chance of killing the opponent, within the duel limits. AI estimates normalize this rating by dividing by 10. |
| `woodlandMelee` | `0` | Signed skill points in woodland, scaled up to full value at 40% cover. |
| `meleeShock` | `1.0` | Sustained melee morale pressure per attack. Casualties separately affect morale. |
| `forestMeleeShock` | `1.0` | Specialist modifier for shock in woodland, including infantry charges. |
| `impact` | `1.0` | Initial infantry charge power or mounted charge impact. |
| `impactLossScale` | `1.0` | Scales the one-off infantry impact casualty roll with fractional rounding. |
| `forestImpact` | `1.0` | Woodland modifier for specialist infantry charge power only. |
| `chargeSpeed` | `1.0` | Scales the cavalry charge speed cap and changes how speed contributes to momentum. |
| `pursuit` | `1.0` | Each 0.2 above neutral is worth one skill point against a routing target, rounded and clamped to −1 through +2. |

The old `melee`, `meleeDamage` and `forestMeleeDamage` fields are retired.
For example, Scythemen have skill 13 in sustained combat. Their initial
bayonet rush still uses impact 1.4 and impact loss scale 1.15. Tune the
opening separately from extended fighting. Starting strengths and model
counts determine how many actual attackers can bring that skill to bear.

[Opposed duel rules](../godot/COMBAT.md#opposed-duels)
· [Infantry charge calculation](../godot/Simulation/Combat/InfantryChargeSystem.cs)
· [Cavalry impact and pursuit](../godot/Simulation/Combat/CavalrySystem.cs)

## Artillery

| Field | Default | Effect |
|---|---|---|
| `guns` | `0` | Maximum operational guns for a full battery. Crew losses reduce the count in proportion to remaining strength, rounded up. |
| `limberSeconds` | `0` s | Base time to prepare a deployed battery to move. |
| `setupSeconds` | `0` s | Base time to set up a limbered battery before it can fire. |
| `projectilePower` | `1.0` | Starting projectile energy. For round shot and canister it scales impact casualties and decreases during bounce, woodland travel, and penetration. Explosive blasts have their own damage values. |
| `canisterRange` | `0` m | A positive value sets the canister firing range and enables automatic close-range selection. A cannon with zero here can still use manually selected canister up to 95 m. The shared canister projectile travel limit still applies. |

Use the battery's `weapon.range` and `weapon.reloadSeconds` for engagement
distance and salvo timing. Global gravity, scatter and projectile options
live with the battle rules. [Ballistics](../godot/Simulation/Artillery/ArtillerySystem.cs)
· [Battle rules](../godot/Simulation/Core/Rules.cs)
