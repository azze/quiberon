namespace Quiberon.Simulation;

internal sealed partial class FlexibleMarch
{
    // Keep the per-regiment casualty cap and shock curve. Only the exposed
    // models can be removed, nearest first with stable identity tie-breaking.
    internal (int Losses, double Falloff) BlastLosses(BattleSimulation simulation,
        Vec2 point, double height, double radius, bool rocket, Span<double> victims)
    {
        exposed.Clear();
        double nearest=radius*radius;
        double bodyHeight=Mounted || unit.Archetype.Weapon?.Id=="rocket" ? 3 : 1.95;
        foreach (var model in Fighters)
        {
            double squared=(model.Position-point).LengthSquared;
            if (squared>=radius*radius) continue;
            // Distance to the upright fighter, including elevation on steep ground.
            double dz=height-terrain.Elevation(model.Position);
            dz-=Math.Clamp(dz,0,bodyHeight);
            squared+=dz*dz;
            if (squared>=radius*radius) continue;
            nearest=Math.Min(nearest,squared);
            exposed.Add((model,squared));
        }
        if (exposed.Count==0) return (0,0);
        double falloff=1-Math.Sqrt(nearest)/radius;
        if (!rocket && terrain.Forests.Count>0)
            falloff*=1-.45*terrain.ForestDensity(unit.Position);
        int requested=simulation.Combat.ScaleCasualties(rocket?4:8,falloff);
        return (RemoveExposed(requested,victims),falloff);
    }
}
