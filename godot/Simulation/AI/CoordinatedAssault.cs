namespace Quiberon.Simulation;

public sealed partial class TacticalAi
{
    private sealed record AssaultPlan(Vec2 Forward, Vec2 Origin, double MedianProgress, int? Blocker,
        int[] Wings, double? ContactSince, bool Supported, double ReviewAt);
    private readonly Dictionary<string, AssaultPlan> assaults = new(StringComparer.Ordinal);

    private AssaultPlan ReviewAssault(Regiment unit, TacticalAssignmentDefinition assignment)
    {
        if (assaults.TryGetValue(assignment.Id, out var prior) && battle.Time < prior.ReviewAt &&
            (prior.Blocker is null || battle.Unit(prior.Blocker.Value)?.Effective == true))
            return prior;

        var members = battle.Units.Where(u => u.Army == unit.Army && u.Effective && !u.NonCombatant &&
            Autonomous(u) && (assignment.Units is null || assignment.Units.Contains(u.Id))).ToArray();
        var infantry = members.Where(u => u.Archetype.Category == UnitCategory.Infantry).ToArray();
        var body = infantry.Length > 0 ? infantry : members;
        var origin = prior?.Origin ?? new Vec2(body.Average(u => Anchors[u.Id].X), body.Average(u => Anchors[u.Id].Y));
        var forward = (assignment.Position - origin).Normalized;
        if (forward.LengthSquared < .01) forward = Vec2.Direction(unit.Facing);
        var side = new Vec2(-forward.Y, forward.X);
        var progress = body.Select(u => (u.Position - origin).Dot(forward)).Order().ToArray();
        double median = progress[(progress.Length - 1) / 2];
        double destination = (assignment.Position - origin).Dot(forward);
        double width = Math.Max(140, assignment.Radius + 55);
        var threats = new Dictionary<int, (Regiment Unit, int Observers)>();
        foreach (var member in members)
            foreach (var enemy in battle.Combat.Nearby(member.Position, 295))
            {
                if (!enemy.Effective || enemy.NonCombatant || enemy.Army == assignment.Army ||
                    (enemy.Position - member.Position).LengthSquared > 295 * 295) continue;
                var offset = enemy.Position - origin;
                double advance = offset.Dot(forward);
                if (advance < median - 95 || advance > destination + assignment.Radius ||
                    Math.Abs(offset.Dot(side)) > width || !battle.Perceives(member, enemy)) continue;
                threats[enemy.Id] = (enemy, threats.GetValueOrDefault(enemy.Id).Observers + 1);
            }
        var blocker = threats.Values.OrderBy(t => Math.Abs((t.Unit.Position - origin).Dot(forward) - median) +
            Math.Abs((t.Unit.Position - origin).Dot(side)) * .3 - t.Observers * 18 -
            (t.Unit.Id == prior?.Blocker ? 30 : 0)).ThenBy(t => t.Unit.Id).FirstOrDefault().Unit;
        var lanes = infantry.OrderBy(u => Anchors[u.Id].Dot(side)).ThenBy(u => u.Id).ToArray();
        int[] wings = lanes.Length >= 4 ? [lanes[0].Id, lanes[^1].Id] :
            lanes.Length == 3 ? [lanes[^1].Id] : [];
        double? contactSince = blocker is null ? null : prior?.ContactSince ?? battle.Time;
        bool supported = blocker is not null && infantry.Count(u => (u.Position - blocker.Position).Length <= 240) >= 2;
        var plan = new AssaultPlan(forward, origin, median, blocker?.Id, wings, contactSince, supported, battle.Time + 5);
        assaults[assignment.Id] = plan;
        return plan;
    }

    // Returns true when this regiment receives a movement/assembly order. In
    // contact the normal firing, formation and melee logic owns the engagement.
    private bool CoordinateAssault(Regiment u, TacticalAssignmentDefinition assignment, Regiment[] enemies, out Regiment? preferred)
    {
        preferred = null;
        var plan = ReviewAssault(u, assignment);
        u.AiArmyGoal = assignment.Position;
        var blocker = battle.Unit(plan.Blocker ?? -1);
        var local = enemies.FirstOrDefault();
        var side = new Vec2(-plan.Forward.Y, plan.Forward.X);
        double offset = Math.Clamp((Anchors[u.Id] - plan.Origin).Dot(side), -190, 190);
        if (blocker is not null && battle.Perceives(u, blocker) &&
            (local is null || (local.Position - u.Position).Length >= 70 || local.Id == blocker.Id))
        {
            preferred = blocker;
            u.AiArmyPlan = "Assault: concentrate on a defender blocking the objective";
            var distance = (blocker.Position - u.Position).Length;
            if (plan.Supported && plan.ContactSince is { } since && battle.Time - since >= 25 &&
                plan.Wings.Contains(u.Id) && u.Cohesion >= 45 && distance is > 70 and < 265 &&
                u.CombatState != CombatState.Melee && u.Navigation.Route.Count == 0)
            {
                var station = Clamp(u, blocker.Position - plan.Forward * 30 + side * (offset < 0 ? -105 : 105));
                if ((station - u.Position).Length > 18 && ValidFiringPosition(u, station, blocker))
                {
                    RecordTarget(u, blocker);
                    ChooseFormation(u, Formation.Line);
                    Note(u, "Assault wing: move around the defender while the centre engages", new(OrderKind.Move, station,
                        Facing: Vec2.AngleTo(station, blocker.Position)));
                    return true;
                }
            }
            return false;
        }
        if (local is not null && (local.Position - u.Position).Length <= 165)
        {
            preferred = local;
            return false;
        }

        double advance = (u.Position - plan.Origin).Dot(plan.Forward);
        double remaining = (assignment.Position - u.Position).Dot(plan.Forward);
        if (remaining > assignment.Radius && advance > plan.MedianProgress + 85 && u.Navigation.Route.Count == 0)
        {
            u.AiArmyPlan = "Assault: keep the line together";
            u.AiTarget = null;
            Note(u, "Wait for supporting regiments", new(OrderKind.Move, u.Position, Facing: Vec2.AngleTo(u.Position, assignment.Position)));
            return true;
        }

        double laneLimit = Math.Max(25, assignment.Radius * .85);
        double lane = Math.Clamp(offset, -laneLimit, laneLimit);
        Vec2 goal = assignment.Position + side * lane;
        if (remaining > 130)
        {
            double step = Math.Min(remaining - 50, 170);
            goal = u.Position + plan.Forward * step + side * (offset - (u.Position - plan.Origin).Dot(side));
        }
        if (blocker is not null)
        {
            // An allied sighting guides movement only. Firing still needs
            // this regiment's own LOS through the ordinary combat system.
            double range = u.Archetype.Weapon?.Range ?? 100;
            var support = blocker.Position - plan.Forward * (range * .72) + side * offset * .6;
            if ((support - u.Position).Dot(plan.Forward) > 15) goal = support;
            else goal = blocker.Position - plan.Forward * 35 + side * Math.Clamp(offset * .85, -130, 130);
        }
        goal = Clamp(u, goal);
        u.AiArmyPlan = blocker is null ? "Assault: advance in separate lanes" : "Assault: support the attack on a reported defender";
        u.AiTarget = null;
        PrepareApproach(u, blocker is null ? assignment.Position : goal, enemies);
        Note(u, blocker is null ? "Advance with the assault line" : "Move into supporting range",
            (goal - u.Position).Length > 8 ? new(OrderKind.Move, goal) : new(OrderKind.Hold));
        return true;
    }
}
