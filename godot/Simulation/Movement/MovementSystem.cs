namespace Quiberon.Simulation;

/// <summary>Deployment, drill and battery state helpers for model movement.</summary>
public static class MovementSystem
{
    public static void ClampToField(Regiment unit, Rules rules)
    {
        var box = unit.Rect; double minX = double.PositiveInfinity, minY = minX, maxX = double.NegativeInfinity, maxY = maxX;
        for (int i = 0; i < 4; i++) { var p = box.Corner(i); minX = Math.Min(minX, p.X); minY = Math.Min(minY, p.Y); maxX = Math.Max(maxX, p.X); maxY = Math.Max(maxY, p.Y); }
        unit.Position += new Vec2(Math.Max(0, -minX) - Math.Max(0, maxX - rules.Width), Math.Max(0, -minY) - Math.Max(0, maxY - rules.Height));
    }
    public static bool CanAboutTurn(Regiment unit) =>
        unit.Effective && !unit.NonCombatant && unit.TransitionLeft<=0 && unit.AboutTurnTicks==0 &&
        unit.CombatState!=CombatState.Melee;

    internal static int AboutTurnDuration(Regiment unit)
    {
        double wheelSeconds=Math.PI/(unit.Archetype.TurnRate*Formations.Get(unit.Formation).Turn);
        return (int)Math.Ceiling(Math.Min(3,wheelSeconds*.4)/Rules.Dt);
    }

    internal static void AdvanceFormationTransition(Regiment unit)
    {
        unit.TransitionLeft = Math.Max(0, unit.TransitionLeft - Rules.Dt);
        if (unit.TransitionLeft > 0) return;
        if (unit.NextFormation is { } next)
        {
            unit.Formation = next;
            unit.NextFormation = null;
        }
    }

    internal static bool AdvanceBatteryTransit(Regiment unit, TerrainMap terrain, bool travelling)
    {
        if (!travelling)
        {
            unit.LimberLeft = 0;
            if (terrain.Environment.CrossingAt(unit.Position)?.Definition.Kind == CrossingKind.Bridge)
            {
                unit.Limbered = true;
                return false;
            }
            unit.SetupLeft = Math.Max(0, unit.SetupLeft - Rules.Dt);
            if (unit.SetupLeft == 0) unit.Limbered = false;
            return true;
        }

        if (!unit.Limbered)
        {
            unit.Limbered = true;
            unit.LimberLeft = unit.Archetype.LimberSeconds * CommanderSystem.Redeploy(unit);
        }
        unit.SetupLeft = unit.Archetype.SetupSeconds * CommanderSystem.Redeploy(unit);
        unit.LimberLeft = Math.Max(0, unit.LimberLeft - Rules.Dt);
        return unit.LimberLeft <= 0;
    }

    internal static bool InCircleBounds(Vec2 point, double radius, Rules rules) => radius <= point.X && point.X <= rules.Width - radius && radius <= point.Y && point.Y <= rules.Height - radius;
}
