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

Keep the original dimensions. A map replaces the scenario's terrain and
weather. Armies, mission objectives, waypoints, and deployments still come
from the campaign definition. If an authored player roster slot is blocked,
deployment finds a nearby legal position inside the same zone. Keep water
and buildings clear of fixed allies, enemies, and scripted arrivals, and
preserve crossing IDs used by the mission. Test the
encounter after redesigning routes or crossings. Remove the override and
rebuild to return to the original terrain.
