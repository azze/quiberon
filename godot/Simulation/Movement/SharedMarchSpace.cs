namespace Quiberon.Simulation;

/// <summary>Friendly contact is resolved once, after all intended movement, in stable soldier order.</summary>
internal sealed class SharedMarchSpace(IReadOnlyList<Regiment> units, CombatMetrics? profile = null)
{
    internal CombatMetrics? Profile => profile;
    private readonly Dictionary<(UnitCategory, double), MarchNavigationGraph> navigationGraphs = new();

    // All participants share one immutable battlefield. Crossing permissions depend on category.
    internal MarchNavigationGraph NavigationGraph(BattleEnvironment environment, Rules rules, UnitCategory category, double radius)
    {
        if (!navigationGraphs.TryGetValue((category, radius), out var graph))
            navigationGraphs[(category, radius)] = graph = new(environment, rules, category, radius, profile);
        return graph;
    }

    // Integer grid keys keep the exact row/column and iteration order.
    // Avoid the general tuple hash on nine neighbouring cells per model.
    private readonly record struct GridCell(int X,int Y)
    {
        public override int GetHashCode() => unchecked(X * 100003 + Y);
    }
    private readonly Dictionary<GridCell, int> heads = new();
    private readonly List<(int Id,OrientedRect Box)> enemies = new();
    private readonly List<FlexibleMarch> localBlockers = new();
    private const double IntervalRadius = 1.45;
    private const double CellSize = 2.4;
    private struct Entry
    {
        public FlexibleMarch March;
        public int Soldier, Next;
        public Vec2 Position, Correction;
        public bool Yielding, FriendlyContact;
        public double Closest, Radius;
        public Vec2 Interval;
    }
    private Entry[] entries = [];
    private static (int, int) Cell(Vec2 p) =>
        ((int)Math.Floor(p.X / CellSize), (int)Math.Floor(p.Y / CellSize));

    private IReadOnlyDictionary<int, FlexibleMarch>? marches;
    public void SetMarches(IReadOnlyDictionary<int, FlexibleMarch> participants) => marches = participants;

    public bool CanEnterBridge(FlexibleMarch moving, CrossingGeometry bridge, int direction)
    {
        if (marches is null) return true;
        foreach (var other in marches.Values)
            if (other != moving && other.Army==moving.Army && other.BridgeDirection(bridge) != direction && other.OccupiesBridge(bridge))
                return false;
        return true;
    }

    public double TrafficCost(Regiment moving, Vec2 point)
    {
        double cost = 0;
        foreach (var u in units)
        {
            if (u.Id == moving.Id || u.Army != moving.Army || !u.Active || u.DispersedRiders) continue;
            for (int i=0;i<u.PartCount;i++)
            {
                var part = u.Part(i);
                if (part.Width>0 && part.Contains(point)) { cost += .35; break; }
            }
        }
        return Math.Min(.70, cost);
    }

    private readonly List<FlexibleMarch> routingBatteries = new();
    private bool movingMounted;
    public FlexibleMarch? ApproachTarget { get; private set; }
    public void Rebuild(IReadOnlyList<Regiment> active, FlexibleMarch moving)
    {
        movingMounted = moving.MountedInCombat || moving.RegroupingRiders;
        ApproachTarget = null;
        enemies.Clear();
        localBlockers.Clear();
        routingBatteries.Clear();
        foreach (var u in active)
        {
            if (u.Army == moving.Army || !u.Active) continue;
            // Fugitives can escape between scattered pursuers. A company
            // envelope can still straddle the entire retreat route.
            bool approaching=moving.Approaching(u);
            if (marches!=null && marches.TryGetValue(u.Id,out var other) &&
                (approaching || moving.NeedsLocalClearance || u.DispersedRiders || other.PursuingOnFoot(moving) || u.Archetype.Category==UnitCategory.Artillery))
            {
                if (moving.WithinFrontBounds(other,approaching ? FlexibleMarch.ApproachSearch : 0) ||
                    u.Archetype.Category==UnitCategory.Artillery && moving.NextStepBounds.Overlaps(
                        new(u.Position.X-u.Rect.Radius,u.Position.Y-u.Rect.Radius,u.Position.X+u.Rect.Radius,u.Position.Y+u.Rect.Radius)))
                {
                    other.IndexMovementBlockers();
                    localBlockers.Add(other);
                    // Pursuit steering already owns spacing. Pushing committed
                    // riders away here would let a trapped gun shove them aside.
                    if (moving.RegroupingRiders && u.State==MoraleState.Routing &&
                        u.Archetype.Category==UnitCategory.Artillery && !u.NonCombatant)
                        routingBatteries.Add(other);
                    if (approaching) ApproachTarget=other;
                }
                continue;
            }
            if (u.CompanyFronts)
            {
                foreach (var company in u.Companies!)
                    if (company.Strength > 0) Include(u.Id,company.Rect);
            }
            else Include(u.Id,u.Rect);
        }
        void Include(int id,OrientedRect rect)
        {
            if (moving.NextStepBounds.Overlaps(new(rect.Position.X - rect.Radius, rect.Position.Y - rect.Radius,
                rect.Position.X + rect.Radius, rect.Position.Y + rect.Radius))) enemies.Add((id,rect));
        }
    }

    // A horse can use the clear part of the final stride before impact.
    // Clip only a blocked final stride. A whole step may reach the far
    // side of the gap between strike reach and body clearance.
    public Vec2 ChargeStep(Vec2 from, Vec2 step)
    {
        double lo=0, hi=1;
        for (int i=0;i<7;i++)
        {
            double t=(lo+hi)*.5;
            if (Clear(from,from+step*t)) lo=t;
            else hi=t;
        }
        return step*lo;
    }

    public Vec2? BlockerTangent(Vec2 from, Vec2 to, int? except = null)
    {
        foreach (var other in localBlockers)
            if (other.Id!=except && other.BlockingTangent(from,to, movingMounted || other==ApproachTarget) is { } tangent) return tangent;
        foreach (var (id,box) in enemies)
        {
            if (id==except) continue;
            const double padding = FlexibleMarch.SoldierSpacing;
            if (OrientedRect.Segment(from, to, box, padding) is not { } t) continue;
            // Soldiers caught inside the enemy's footprint can step out. Testing
            // against the same box prevents a retreat from cutting back through it.
            if (t <= 1e-8 && Penetration(box,to) < Penetration(box,from) - 1e-8) continue;
            return box.ContactTangent(from + (to - from) * t);
        }
        return null;
    }

    private static double Penetration(OrientedRect box, Vec2 point)
    {
        var offset = point-box.Position;
        return FlexibleMarch.SoldierSpacing + Math.Min(box.Depth / 2 - Math.Abs(offset.Dot(box.Forward)),
            box.Width / 2 - Math.Abs(offset.Dot(box.Side)));
    }

    public bool Clear(Vec2 from, Vec2 to) => enemies.Count == 0 && localBlockers.Count == 0 || BlockerTangent(from, to) is null;

    public void Resolve(IReadOnlyList<Regiment> active, Dictionary<int,FlexibleMarch> marches)
    {
        int count = 0;
        heads.Clear();
        foreach (var march in marches.Values)
        {
            if (entries.Length < count + march.Count) Array.Resize(ref entries, Math.Max(count + march.Count, entries.Length * 2));
            for (int i = 0; i < march.Count; i++, count++)
            {
                var pos = march.PositionAt(i);
                var (x, y) = Cell(pos);
                entries[count] = new() { March = march, Radius = march.AgentRadius, Soldier = i, Position = pos, Closest = double.PositiveInfinity, Next = heads.GetValueOrDefault(new(x,y), -1) };
                for (int row = y - 1; row <= y + 1; row++)
                for (int col = x - 1; col <= x + 1; col++)
                    for (int j = heads.GetValueOrDefault(new(col,row), -1); j >= 0; j = entries[j].Next)
                        Contact(ref entries[j], ref entries[count]);
                heads[new(x,y)] = count;
            }
        }
        int index = 0;
        foreach (var march in marches.Values)
        {
            Rebuild(active, march);
            int contacts = 0;
            for (int i = 0; i < march.Count; i++, index++)
            {
                if (entries[index].FriendlyContact) contacts++;
                var correction = entries[index].Correction;
                foreach (var battery in routingBatteries)
                    correction += battery.CrewClearance(entries[index].Position);
                march.ApplyPush(i, correction, entries[index].Yielding, entries[index].Interval);
            }
            march.SetFriendlyContacts(contacts);
            march.FinishPushes();
        }
    }

    private static void Contact(ref Entry a, ref Entry b)
    {
        if (a.March.Army != b.March.Army) return;
        var delta = b.Position - a.Position;
        double squared = delta.LengthSquared;
        bool same = a.March == b.March;
        double spacing = Math.Max(FlexibleMarch.SoldierSpacing, a.Radius + b.Radius);
        double range = same ? spacing : Math.Max(spacing, IntervalRadius);
        if (squared >= range * range) return;
        double gap = Math.Sqrt(squared);
        var normal = gap > .000001 ? delta / gap : new Vec2(0, 1);
        double overlap = Math.Max(0, spacing - gap);
        if (same)
        {
            a.Correction -= normal * (.5 * overlap);
            b.Correction += normal * (.5 * overlap);
            return;
        }
        // Count each participant once, including the side with priority.
        a.FriendlyContact = b.FriendlyContact = true;
        bool aLeads = a.March.Marching != b.March.Marching ? a.March.Marching : a.March.Id < b.March.Id;
        ref var lead = ref (aLeads ? ref a : ref b);
        ref var yield = ref (aLeads ? ref b : ref a);
        var away = aLeads ? normal : normal * -1;
        yield.Correction += away * (.5 * overlap);
        yield.Yielding = true;
        if (!lead.March.Marching || !yield.March.OpeningIntervals(yield.Soldier)) return;
        var side = new Vec2(-lead.March.MarchDirection.Y, lead.March.MarchDirection.X);
        // Parallel files keep an interval open across successive ranks. At an
        // intersection the nearest file changes, so adapt the interval locally.
        if (Math.Abs(Vec2.Cross(lead.March.MarchDirection, yield.March.MarchDirection)) > .02 || !yield.March.Marching)
        {
            double across = away.Dot(side);
            double sign = Math.Abs(across) < .02 ? (yield.Soldier % 2 == 0 ? 1 : -1) : Math.Sign(across);
            yield.Correction += side * (sign * Math.Max(0, IntervalRadius - gap) * .22);
            return;
        }
        if (gap >= yield.Closest) return;
        yield.Closest = gap;
        double lateral = (aLeads ? delta : delta * -1).Dot(side);
        // Keep a consistent handedness for exactly aligned files.
        yield.Interval = side * (Math.Abs(lateral) < .12 ? .80 : Math.CopySign(Math.Max(.12, .80 - Math.Abs(lateral)), lateral));
    }
}
