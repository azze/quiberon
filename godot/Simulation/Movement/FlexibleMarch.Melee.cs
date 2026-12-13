namespace Quiberon.Simulation;

internal sealed partial class FlexibleMarch
{
    // Regiment envelopes include empty space around actual ranks. Fighters
    // can step into that space but cannot chase an opponent across the map.
    private const double FightingReach = 1.65;
    private const double ApproachRadius = 12;
    private const double MeleeCell = 3;
    private readonly Dictionary<(int, int), Soldier> meleeGrid = new();
    private int meleeGridTick = -1;
    private readonly List<(Soldier Soldier, double Distance)> exposed = new();

    private void IndexFront(int tick)
    {
        if (meleeGridTick == tick) return;
        meleeGridTick = tick;
        meleeGrid.Clear();
        foreach (var s in soldiers)
        {
            var key = ((int)(s.Position.X / MeleeCell), (int)(s.Position.Y / MeleeCell));
            s.NextMeleeNeighbor = meleeGrid.GetValueOrDefault(key);
            meleeGrid[key] = s;
        }
    }

    private Soldier? NearestFighter(Vec2 point, double radius, Soldier? exclude = null)
    {
        Soldier? nearest = null;
        double best = radius * radius;
        // A cell entry may have taken one short combat step since indexing.
        double margin = radius + .15;
        for (int x = (int)((point.X-margin)/MeleeCell); x <= (int)((point.X+margin)/MeleeCell); x++)
        for (int y = (int)((point.Y-margin)/MeleeCell); y <= (int)((point.Y+margin)/MeleeCell); y++)
        for (var s = meleeGrid.GetValueOrDefault((x,y)); s != null; s = s.NextMeleeNeighbor)
        {
            if (s == exclude) continue;
            double distance = (s.Position - point).LengthSquared;
            if (distance < best || distance == best && (nearest == null || s.Identity < nearest.Identity))
            {
                best = distance;
                nearest = s;
            }
        }
        return nearest;
    }

    internal void CloseInfantryContact(FlexibleMarch enemy, int tick)
    {
        if (!unit.Effective || unit.Order.Kind is OrderKind.Move or OrderKind.Disengage) return;
        IndexFront(tick);
        enemy.IndexFront(tick);
        foreach (var s in soldiers)
        {
            if (s.LastFightStep == tick) continue;
            if (s.OpponentRegiment != enemy.Id || tick >= s.NextSearch ||
                s.MeleeOpponent is { } old && (old.Id < 0 || old.Id >= enemy.Count || enemy.soldiers[old.Id] != old))
            {
                s.MeleeOpponent = enemy.NearestFighter(s.Position, FightingReach)
                    ?? enemy.NearestFighter(s.Position, ApproachRadius);
                s.OpponentRegiment = enemy.Id;
                s.NextSearch = tick + 8 + s.Identity % 7;
            }
            if (s.MeleeOpponent is not { } target) continue;
            if (s.LastFightStep < tick - 1)
            {
                s.MeleeOrigin = s.Position;
                s.MeleeAxis = (target.Position - s.Position).Normalized;
            }
            s.LastFightStep = tick;
            s.AtMeleeFront = s.RecoverMeleeFacing = true;
            var delta = target.Position - s.Position;
            double distance = delta.Length;
            if (distance < .001) continue;
            double heading = Math.Atan2(delta.Y, delta.X);
            s.Facing += Math.Clamp(Vec2.AngleDelta(s.Facing, heading), -.22, .22);
            if (distance <= FightingReach * .8) continue;
            var next = s.Position + delta * (Math.Min(.12, distance - FightingReach * .8) / distance);
            var travel = next - s.MeleeOrigin;
            // Keep each fighter in a local file, including on an attacked flank.
            if (Math.Abs(Vec2.Cross(travel, s.MeleeAxis)) > 2) continue;
            if (travel.LengthSquared > ApproachRadius * ApproachRadius ||
                NearestFighter(next, .59, s) != null || !Clear(s.Position, next)) continue;
            s.Position = next;
        }
        UpdateSharedExtent();
    }

    internal bool StillFighting(FlexibleMarch enemy, int tick)
    {
        if (!NextStepBounds.Overlaps(enemy.NextStepBounds)) return false;
        enemy.IndexFront(tick);
        foreach (var s in soldiers)
            if (enemy.NearestFighter(s.Position, FightingReach) is { } opponent &&
                Clear(s.Position, opponent.Position)) return true;
        return false;
    }

    internal int TakeContactLosses(FlexibleMarch enemy, int requested, int tick, ISimulationRandom random)
    {
        if (requested <= 0) return 0;
        enemy.IndexFront(tick);
        exposed.Clear();
        foreach (var s in soldiers)
        {
            if (enemy.NearestFighter(s.Position, FightingReach) is not { } opponent ||
                !Clear(s.Position, opponent.Position)) continue;
            // Small seeded variation breaks ties along an evenly dressed line.
            exposed.Add((s, (opponent.Position - s.Position).Length + random.NextDouble() * .2));
        }
        int count = Math.Min(exposed.Count, requested);
        if (count == 0) return 0;
        exposed.Sort((a,b) =>
        {
            int order = a.Distance.CompareTo(b.Distance);
            return order != 0 ? order : a.Soldier.Identity.CompareTo(b.Soldier.Identity);
        });
        for (int i = 0; i < count; i++) exposed[i].Soldier.Id = -1;
        var survivors = new Soldier[soldiers.Length - count];
        int index = 0;
        foreach (var s in soldiers)
        {
            if (s.Id < 0) continue;
            s.Id = index;
            survivors[index++] = s;
        }
        SetSurvivors(survivors);
        meleeGridTick = -1;
        return count;
    }
}
