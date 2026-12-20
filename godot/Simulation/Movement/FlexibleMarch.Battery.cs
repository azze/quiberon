namespace Quiberon.Simulation;

internal sealed partial class FlexibleMarch
{
    private List<int>? crewIdentities;
    private MarchSoldierSnapshot[]? crewSnapshot;

    private void PlanGunTeams(Vec2 target, Vec2[] slots)
    {
        foreach (var gun in soldiers)
        {
            var slot = slots[gun.Id];
            if (FindPath(gun.Position, slot) is not { } path)
            {
                Block("No clear path for the gun teams to regroup");
                return;
            }
            gun.Rest = slot;
            gun.Path = path;
            gun.Next = 0;
        }
        MarchDirection = (target - unit.Position).Normalized;
        phase = Phase.Flow;
        inFormation = false;
        unit.Navigation.Status = "Gun teams moving to their battery slots";
    }

    internal MarchSoldierSnapshot[]? BatteryCrew()
    {
        if (crewIdentities is not { Count: > 0 } crew || !unit.Active) return null;
        if (crewSnapshot is not null) return crewSnapshot;
        var result = new MarchSoldierSnapshot[crew.Count];
        Span<int> displaced = stackalloc int[soldiers.Length];
        displaced.Clear();
        int originalGuns = Math.Max(1,unit.Archetype.Guns); // Convoys use a single wagon anchor.
        int regularSlots = (unit.MaximumStrength + originalGuns - 1) / originalGuns;
        bool mounted = unit.Archetype.Weapon?.Id == "rocket";
        int columns = mounted ? 2 : 3;
        double spacing = mounted ? 1.45 : .85;
        for (int i = 0; i < crew.Count; i++)
        {
            int identity = crew[i];
            int station = 0;
            while (station < soldiers.Length && soldiers[station].Identity != identity % originalGuns) station++;
            int slot = identity / originalGuns;
            if (station == soldiers.Length)
            {
                station = identity % soldiers.Length;
                slot = regularSlots + displaced[station]++;
            }
            var gun = soldiers[station];
            var forward = Vec2.Direction(gun.Facing);
            var side = new Vec2(-forward.Y, forward.X);
            double behind = (mounted ? 2.8 : 1.9) + slot / columns * (mounted ? 2.3 : .9);
            double lateral = (slot % columns - (columns - 1) * .5) * spacing;
            // The convoy's durability belongs to the wagon. Keep its hit points
            // inside that silhouette instead of trailing a battery of phantom crew.
            var offset = unit.NonCombatant ? forward * ((slot % 5 - 2) * .55) + side * (slot % 3 - 1) * .55
                : forward * -behind + side * lateral;
            var position = CrewPosition(gun.Position, offset, mounted ? .65 : .28);
            result[i] = new(position, gun.Facing, Identity: identity);
        }
        return crewSnapshot = result;
    }

    private Vec2 CrewPosition(Vec2 gun, Vec2 offset, double radius)
    {
        var position = gun + offset;
        if (Inside(position, radius) && !terrain.Environment.HasMovementObstacles) return position;
        bool ClearTo(Vec2 point) => Inside(point, radius) &&
            !terrain.Environment.Farm.BlocksFootpath(gun, point, radius) &&
            terrain.Environment.FootpathWaterClear(gun, point, unit.Archetype.Category, radius);
        if (ClearTo(position)) return position;

        // Dress closer to the gun on narrow ground rather than placing its crew
        // through a wall or off the deck when the gun turns.
        double low = 0, high = 1;
        for (int i = 0; i < 6; i++)
        {
            double middle = (low + high) * .5;
            if (ClearTo(gun + offset * middle)) low = middle;
            else high = middle;
        }
        return gun + offset * low;
    }

    internal double FacingAt(int index) => soldiers[index].Facing;
    internal bool RemoveCrew(int identity)
    {
        if (crewIdentities?.Remove(identity) != true) return false;
        crewSnapshot = null;
        return true;
    }

    internal bool DisableGun(int identity)
    {
        if (unit.AvailableGuns == 0 || !soldiers.Any(s => s.Identity == identity)) return false;
        // Keep one march anchor for crews that have lost their last gun.
        unit.DisabledGuns = unit.Archetype.Guns - unit.AvailableGuns + 1;
        if (soldiers.Length > 1) RemoveSoldier(identity);
        return true;
    }
}
