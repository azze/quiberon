namespace Quiberon.Simulation;

public sealed partial class ArtillerySystem
{
    internal const double CanisterHalfAngle = .12;
    private static readonly double ConeCosine = Math.Cos(CanisterHalfAngle);

    internal static double CanisterChance(double distance, double range, double power)
    {
        if (distance <= 0 || distance > range) return 0;
        double near = 1 - distance / range;
        return Math.Clamp((.035 + .32 * near * near) * power, 0, .85);
    }

    private void AdvanceCanister(Projectile shot,double dt)
    {
        var owner = battle.Unit(shot.OwnerId)!;
        var axis = shot.Velocity.Normalized;
        double range = owner.CanisterRange;
        double previous = shot.Distance;
        shot.Distance = Math.Min(range, previous + shot.Velocity.Length * dt);
        shot.Position = shot.Origin + axis * shot.Distance;
        shot.Height = battle.Terrain.Elevation(shot.Position) + 1.2;
        Span<double> victims = stackalloc double[4];
        foreach (var unit in battle.Units)
        {
            if (!unit.Active || unit == owner || battle.March(unit.Id) is not { } march) continue;
            // Soldier positions can extend beyond the nominal battalion rectangle.
            double margin = shot.Distance + (unit.Archetype.Category == UnitCategory.Artillery
                ? 6 + unit.MaximumStrength * 1.15 : 0);
            var origin = shot.Origin;
            if (!march.SweptBounds.Overlaps(new(origin.X-margin, origin.Y-margin, origin.X+margin, origin.Y+margin))) continue;

            march.UpdateStrength();
            victims.Clear();
            int losses = march.CanisterLosses(battle, shot, axis, previous, range, victims);
            if (losses == 0) continue;
            battle.Combat.Damage(unit, losses, owner, .6 * losses * shot.Energy, "canister", ranged:true, companyWeights:victims);
            battle.Metrics.ProjectileHits += losses;
            bool friendly = owner.Army == unit.Army;
            if (friendly) battle.Metrics.FriendlyFireHits += losses;
            battle.Emit(friendly ? "friendly_fire" : "projectile_hit", owner, unit, shot.Position, .8,
                losses, $"Canister {shot.Id} struck {unit.Name}");
        }
        if (shot.Distance >= range) shot.Energy = 0;
    }

    internal static bool InsideCone(Vec2 offset, Vec2 axis, double distance) =>
        offset.Dot(axis) >= distance * ConeCosine;
}

internal sealed partial class FlexibleMarch
{
    internal int CanisterLosses(BattleSimulation simulation, Projectile shot, Vec2 axis,
        double previous, double range, Span<double> victims)
    {
        int lost = 0;
        foreach (var model in Fighters)
        {
            var offset = model.Position - shot.Origin;
            double distance = offset.Length;
            if (distance <= previous || distance > shot.Distance ||
                !ArtillerySystem.InsideCone(offset, axis, distance) ||
                !shot.Tested!.Add((Id, model.Identity))) continue;
            simulation.Metrics.ProjectileCollisionChecks++;
            // Terrain intercepts individual rays. Fog only limits target acquisition.
            var sight = terrain.GeometricVisibility(shot.Origin, model.Position, 1);
            if (!sight.Visible || simulation.Random.NextDouble() >=
                sight.Transmission * ArtillerySystem.CanisterChance(distance, range, shot.Energy)) continue;
            if (unit.Companies != null) victims[model.Company]++;
            model.Id = -1;
            lost++;
        }
        if (lost > 0) CompactLosses(lost);
        return lost;
    }
}
