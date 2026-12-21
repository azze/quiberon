namespace Quiberon.Simulation;

internal sealed partial class FlexibleMarch
{
    private CrossingGeometry? crossingRoute;
    private int crossingDirection;

    private bool HasCrossing => crossingRoute != null || companyLanes.Length > 0;
    private CrossingGeometry? RouteFor(Soldier s) =>
        companyLanes.Length>0 ? companyLanes[s.Company]?.Crossing : crossingRoute;

    // A rout plans all the way to the map edge. A distant bridge on that
    // route should not send nearby pursuers back to their formation slots.
    // Yield to crossing movement once the first file or gun reaches its lane.
    private bool EnteringCrossing()
    {
        if (!HasCrossing) return false;
        foreach (var s in soldiers)
            if (RouteFor(s) is { } crossing && crossing.Rect.Contains(s.Position)) return true;
        return false;
    }

    internal bool OccupiesBridge(CrossingGeometry bridge) =>
        SweptBounds.Overlaps(new(bridge.Rect.Position.X - bridge.Rect.Radius, bridge.Rect.Position.Y - bridge.Rect.Radius,
            bridge.Rect.Position.X + bridge.Rect.Radius, bridge.Rect.Position.Y + bridge.Rect.Radius)) &&
        soldiers.Any(s => bridge.Rect.Contains(s.Position));

    internal void UpdateCrossingState()
    {
        if (terrain.Environment.Crossings.Count==0) return;
        var nav = unit.Navigation;
        var crossing = terrain.Environment.CrossingAt(unit.Position);
        nav.CrossingId=crossing?.Definition.Id ?? "";
        nav.PlannedCrossing=Marching ? crossingRoute : null;
        nav.Direction=crossingDirection;
        if (Marching && companyLanes.Length>0)
            foreach (var lane in companyLanes)
                if (lane is { } route)
                {
                    nav.PlannedCrossing=route.Crossing;
                    nav.Direction=route.Direction;
                    break;
                }
        nav.InTransit=Marching && crossing!=null;
        nav.Waiting=waitingForPassage && unit.Speed<=.01;
        if (unit.Archetype.Category==UnitCategory.Artillery)
            unit.TransitCompact = crossing != null;
        if (!Marching && crossing!=null && unit.Order.Kind is OrderKind.Hold or OrderKind.Move)
            nav.Status=$"Holding on {crossing.Definition.Id}";
    }

    private bool AdmitCrossingStep(Soldier s, Vec2 to) =>
        RouteFor(s) is not { Definition.Kind: CrossingKind.Bridge, Definition.Width: < 24 } bridge ||
        bridge.Rect.Contains(s.Position) || !bridge.Rect.Contains(to) ||
        sharedSpace!.CanEnterBridge(this, bridge, BridgeDirection(bridge));

    private Vec2? AlignToCrossingFile(Soldier s, Vec2 goal, double stride)
    {
        if (RouteFor(s) is not { } c) return null;
        var from = s.Position;
        double lateral = (goal-from).Dot(c.Rect.Side);
        if (Math.Abs(lateral) < .001) return null;
        // Walk along the bank to the file when contact has displaced a soldier
        // too far sideways for the diagonal approach to clear the deck edge.
        var step = c.Rect.Side * Math.Clamp(lateral, -stride, stride);
        return HardClear(from, from + step) && AdmitCrossingStep(s, from + step) ? step : null;
    }

    private bool TryPlanCrossing(Vec2 target, Vec2[] slots)
    {
        var environment = terrain.Environment;
        if (RequiredCrossing is null &&
            soldiers.All(s => environment.FootpathWaterClear(s.Position, slots[s.Id], unit.Archetype.Category, AgentRadius, crossings: false))) return false;

        foreach (var c in environment.Crossings
            .Where(c => c.Permits(unit.Archetype.Category) && c.Definition.Width > AgentRadius * 2 && (RequiredCrossing is null || RequiredCrossing == c.Definition.Id))
            .OrderBy(c => (unit.Position-c.Rect.Position).Length + (target-c.Rect.Position).Length)
            .ThenBy(c => c.Definition.Id, StringComparer.Ordinal))
        {
            int direction = (target-c.Rect.Position).Dot(c.Direction) >= 0 ? 1 : -1;
            var forward = c.Direction * direction;
            var entry = direction > 0 ? c.Entry : c.Exit;
            var exit = direction > 0 ? c.Exit : c.Entry;
            if ((unit.Position-entry).Dot(forward) > 0 && !c.Rect.Contains(unit.Position)) continue;
            var paths = new Vec2[soldiers.Length][];
            // Sample the usable deck across its width. Route each soldier through
            // a reachable opening immediately, without bank-side assembly slots.
            double spacing = Math.Max(1.15, AgentRadius * 2);
            int lanes = Math.Clamp((int)((c.Definition.Width - AgentRadius * 2) / spacing) + 1, 1, 16);
            var uses = new int[lanes];
            var deckClear = new bool?[lanes];
            var preferences = new (int Lane, double Cost)[lanes];
            var order = soldiers.OrderByDescending(s => (s.Position-entry).Dot(forward)).ThenBy(s => s.Id);
            bool reachable = true;
            foreach (var s in order)
            {
                var goal = slots[s.Id];
                bool onDeck = c.Rect.Contains(s.Position);
                if (c.Rect.Contains(goal) && Clear(s.Position, goal))
                {
                    paths[s.Id] = [goal];
                    continue;
                }
                for (int lane = 0; lane < lanes; lane++)
                {
                    var offset = LaneOffset(c, lane, lanes, spacing);
                    double distance = (s.Position - (entry + offset)).Length + (goal - (exit + offset)).Length;
                    preferences[lane] = (lane, distance + uses[lane] * .6);
                }
                Array.Sort(preferences, static (a,b) =>
                {
                    int cost = a.Cost.CompareTo(b.Cost);
                    return cost != 0 ? cost : a.Lane.CompareTo(b.Lane);
                });
                foreach (var (lane, _) in preferences)
                {
                    var offset = LaneOffset(c, lane, lanes, spacing);
                    var gate = entry + offset;
                    var outlet = exit + offset;
                    if (c.Rect.Contains(goal) && Clear(gate,goal) &&
                        navigationGraph.LanePath(s.Position,gate,towardsPortal:true) is { } approach)
                    {
                        paths[s.Id] = [..approach,goal];
                        uses[lane]++;
                        break;
                    }
                    bool usable = onDeck ? Clear(s.Position, outlet) : (deckClear[lane] ??= Clear(gate, outlet));
                    if (!usable) continue;
                    var start = onDeck ? Array.Empty<Vec2>() : navigationGraph.LanePath(s.Position, gate, towardsPortal: true);
                    if (start is null || navigationGraph.LanePath(goal, outlet, towardsPortal: false) is not { } end) continue;
                    paths[s.Id] = [..start, outlet, ..end];
                    uses[lane]++;
                    break;
                }
                if (paths[s.Id] is not null) continue;
                reachable = false;
                break;
            }
            if (!reachable) continue;
            foreach (var s in soldiers)
            {
                s.Path = paths[s.Id];
                s.Next = 0;
                s.Rest = slots[s.Id];
            }
            crossingRoute = c;
            crossingDirection = direction;
            MarchDirection = forward;
            phase = Phase.Flow;
            inFormation = false;
            unit.Navigation.Status = $"Crossing {c.Definition.Id} through the usable opening";
            return true;
        }
        return false;
    }

    private static Vec2 LaneOffset(CrossingGeometry bridge, int lane, int lanes, double spacing) =>
        bridge.Rect.Side * ((lane - (lanes - 1) * .5) * spacing);

    internal int BridgeDirection(CrossingGeometry bridge)
    {
        if (!Marching) return 0;
        foreach (var lane in companyLanes)
            if (lane is { } route && route.Crossing == bridge) return route.Direction;
        return crossingRoute == bridge ? crossingDirection : 0;
    }
}
