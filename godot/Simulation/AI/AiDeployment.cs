namespace Quiberon.Simulation;

/// <summary>Assigns starting posts using scenario orders and terrain before either army acts.</summary>
internal static partial class AiDeployment
{
    private static bool CanReposition(UnitDefinition unit) =>
        unit.Autonomy is not (AutonomyMode.Hold or AutonomyMode.Ordered) &&
        unit.Order is null or { Kind: OrderKind.Hold, Destination: null, Facing: null, TargetId: null, ViaCrossing: null };

    public static List<Regiment> Place(ScenarioDefinition scenario, Regiment[] units, TerrainMap terrain, bool planArmy)
    {
        var placed = new HashSet<int>();
        var batteries = new List<Regiment>();
        PlaceAtPosts(scenario,units,terrain.Environment,placed,batteries);
        if (scenario.AiEnabled && planArmy)
            PlaceArmies(scenario,units,terrain,placed,batteries);
        return batteries;
    }

    private static void PlaceAtPosts(ScenarioDefinition scenario, Regiment[] units, BattleEnvironment terrain,
        HashSet<int> placed, List<Regiment> batteries)
    {
        if (!scenario.AiEnabled || scenario.Mission is not { Assignments: { } assignments } mission ||
            !assignments.Any(a => a.DeployAtPost)) return;

        var definitions = scenario.Units.ToDictionary(u => u.Id);
        var byId = units.ToDictionary(u => u.Id);
        var origins = units.ToDictionary(u => u.Id,u => u.Position);
        var directives = (mission.Directives ?? []).ToDictionary(d => d.UnitId);
        foreach (var post in assignments.Where(a => a.DeployAtPost && scenario.AiArmies.Contains(a.Army))
                     .OrderBy(a => a.Id,StringComparer.Ordinal))
        {
            if (post.Units is not { Length: > 0 } ids || !post.Position.Finite) continue;
            var focus = mission.Objectives.FirstOrDefault(o => o.Id == post.ObjectiveId)?.Position;
            if (!origins.TryGetValue(ids.Min(),out var groupOrigin)) continue;
            foreach (int id in ids.Order())
            {
                if (!byId.TryGetValue(id,out var unit) || unit.Army != post.Army || !unit.Effective ||
                    unit.NonCombatant || placed.Contains(id)) continue;
                if (!CanReposition(definitions[id])) continue;
                var entry = directives.GetValueOrDefault(id);
                if (entry is { Arrival: > 0 } or { Condition: not null } or { Convoy: true }) continue;
                if (entry is { Waypoints.Length: > 0, AllowArmyRole: false } && post.Kind != "bombard") continue;
                if (mission.CrossingAssault?.Units.Contains(id) == true) continue;

                Vec2 position = TacticalAi.AssignmentSlot(post,origins[id]-groupOrigin);
                double facing = focus is { } goal && (goal-position).LengthSquared > 1
                    ? Vec2.AngleTo(position,goal) : unit.Facing;
                var footprint = new OrientedRect(position,facing,unit.Width,unit.Depth);
                bool FitsField(Vec2 p) => p.X >= 0 && p.X <= scenario.Width && p.Y >= 0 && p.Y <= scenario.Height;
                if (!FitsField(footprint.Corner(0)) || !FitsField(footprint.Corner(1)) ||
                    !FitsField(footprint.Corner(2)) || !FitsField(footprint.Corner(3)) ||
                    units.Any(other => other.Id != id && other.Active && OrientedRect.Touching(footprint,other.Rect,3)))
                    continue;

                // Check the same bank without requiring a straight march through the approach's buildings.
                var approach = new OrientedRect(unit.Position,facing,unit.Width,unit.Depth);
                if (!terrain.Passable(footprint,unit.Archetype.Category,crossings:false) ||
                    !terrain.DryDeploymentApproach(approach,footprint,unit.Archetype.Category)) continue;
                unit.Position = position;
                unit.Facing = facing;
                placed.Add(id);
                if (unit.Archetype.Category == UnitCategory.Artillery) batteries.Add(unit);
            }
        }
    }
}
