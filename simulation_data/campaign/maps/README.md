# Campaign terrain overrides

Open a battlefield from **Custom Battle → Design map… → Open campaign map…**.
After editing, choose **Save map…** and save the JSON in this directory using
the suggested filename. Rebuild the Godot project to embed the edited map.

| Encounter | Map file |
| --- | --- |
| The Frontier | `frontier.json` |
| The Forest Road | `forest-road.json` |
| Defence of the Vistula | `vistula.json` |
| A Dangerous Choice, Rescue | `danger-rescue.json` |
| A Dangerous Choice, Interception | `danger-intercept.json` |
| The Two Eagles | `two-eagles.json` |
| The Road to Warsaw | `warsaw.json` |

Keep the original dimensions. An override replaces terrain and weather.
The campaign still provides armies, deployment zones, defensive posts and
reinforcement positions. A blocked player roster slot moves to a nearby
legal position in its zone. Keep fixed deployments and arrivals clear.

For a crossing assault, preserve crossing IDs where possible. If the editor
recreates them, matching prioritizes surviving IDs, then bridges, then
fords. Each missing ID uses the closest unused crossing of the same kind
on the selected river. The Vistula plan uses one bridge and one ford.
Extra crossings remain playable. Reversing the bridge in the editor keeps
the attack on its original side. Approach points, landings, crossing orders
and a bridgehead objective covering the original landing follow the new
geometry. Other objectives and fixed posts stay in place.

A missing crossing without a suitable replacement drops that route and its
crossing waypoints. Losing every route disables the coordinated assault.
Keep room for assembly and landing on both banks and test the encounter
after editing. This matching cannot guarantee that relocated points are
reachable on arbitrary terrain. Remove the override and rebuild to restore
the original map.
