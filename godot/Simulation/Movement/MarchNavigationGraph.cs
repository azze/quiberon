namespace Quiberon.Simulation;

/// <summary>Static footpaths around buildings and ponds and through permitted crossings for one clearance class.</summary>
internal sealed class MarchNavigationGraph
{
    private readonly BattleEnvironment environment;
    private readonly UnitCategory category;
    private readonly double radius, clearance, width, height;
    private readonly Vec2[] corners;
    private readonly double[,] links;
    // Keys are authored lane endpoints only. Moving soldiers and destination slots never enter this cache.
    private readonly Dictionary<Vec2, PathTree> laneTrees = new();
    private readonly CombatMetrics? profile;
    private readonly record struct PathTree(double[] Distance, int[] Parent);

    public MarchNavigationGraph(BattleEnvironment environment, Rules rules, UnitCategory category, double radius, CombatMetrics? profile = null)
    {
        this.environment = environment;
        this.category = category;
        this.radius = radius;
        this.profile = profile;
        clearance = Math.Max(FlexibleMarch.BuildingClearance, radius);
        width = rules.Width;
        height = rules.Height;
        corners = environment.Buildings.SelectMany(building =>
        {
            // Give short and wide detours separate corner approaches.
            return new[] { 2.0, 4.5, 7.0 }.SelectMany(clearance =>
            {
                var bounds = new OrientedRect(building.Position, building.Facing, building.Width + 2 * clearance, building.Length + 2 * clearance);
                return Enumerable.Range(0, 4).Select(bounds.Corner);
            });
        }).Concat(PondCorners())
            .Concat(environment.Crossings.Where(c=>c.Permits(category)).SelectMany(c=>new[] { c.Entry, c.Exit }))
            .Where(p => Clear(p, p)).ToArray();
        links = new double[corners.Length, corners.Length];
        for (int i = 0; i < corners.Length; i++)
            for (int j = i + 1; j < corners.Length; j++)
                links[i, j] = links[j, i] = Clear(corners[i], corners[j])
                    ? (corners[i] - corners[j]).Length : double.PositiveInfinity;
    }

    private IEnumerable<Vec2> PondCorners()
    {
        // The swept rectangle extends by radius along and across the path.
        // A padded shoreline keeps its corner waypoints clear at any heading.
        double padding = radius * Math.Sqrt(2) + .25;
        Vec2[] offsets = [new(-padding, -padding), new(-padding, padding),
            new(padding, -padding), new(padding, padding)];
        foreach (var pond in environment.Ponds)
            foreach (var corner in EnvironmentGeometry.Hull(pond.Points.SelectMany(point =>
                offsets.Select(offset => point + offset))))
                yield return corner;
    }

    private bool Inside(Vec2 p) => p.X >= clearance && p.X <= width - clearance &&
        p.Y >= clearance && p.Y <= height - clearance;

    public bool Clear(Vec2 from, Vec2 to) => Inside(from) && Inside(to) &&
        !environment.Farm.BlocksFootpath(from, to, clearance) && environment.FootpathWaterClear(from, to, category, radius);

    public Vec2[]? FindPath(Vec2 start, Vec2 goal)
    {
        if (Clear(start, goal)) return [goal];
        var tree = Search(start, goal, out int end);
        return end < 0 ? null : Waypoints(tree, end, goal, towardsRoot: false);
    }

    public Vec2[]? LanePath(Vec2 point, Vec2 portal, bool towardsPortal)
    {
        var final = towardsPortal ? portal : point;
        if (towardsPortal ? Clear(point, portal) : Clear(portal, point)) return [final];
        if (profile is not null) profile.CrossingTreeQueries++;
        if (!laneTrees.TryGetValue(portal, out var tree))
        {
            tree = Search(portal, null, out _);
            laneTrees.Add(portal, tree);
            if (profile is not null) profile.CrossingTreesBuilt++;
        }

        // The entire path from each corner to the portal is already known.
        // Test a soldier's own connecting segment only if it can beat the current path.
        int connector = -1;
        double best = double.PositiveInfinity;
        for (int i = 0; i < corners.Length; i++)
        {
            if (tree.Distance[i] >= best) continue;
            double cost = tree.Distance[i] + (point - corners[i]).Length;
            if (cost >= best) continue;
            if (!(towardsPortal ? Clear(point, corners[i]) : Clear(corners[i], point))) continue;
            best = cost;
            connector = i;
        }
        return connector < 0 ? null : Waypoints(tree, connector, final, towardsPortal);
    }

    private Vec2[] Waypoints(PathTree tree, int end, Vec2 final, bool towardsRoot)
    {
        int count = 1;
        for (int i = end; i >= 0; i = tree.Parent[i]) count++;
        var path = new Vec2[count];
        int index = towardsRoot ? 0 : count - 2;
        for (int i = end; i >= 0; i = tree.Parent[i])
        {
            path[index] = corners[i];
            index += towardsRoot ? 1 : -1;
        }
        path[^1] = final;
        return path;
    }

    // Ordinary point-to-point searches stop at the best reachable goal. A portal
    // search settles the whole tree once for all soldiers, regiments and replans.
    private PathTree Search(Vec2 start, Vec2? goal, out int end)
    {
        int count = corners.Length;
        var distance = new double[count];
        var previous = new int[count];
        var visited = new bool[count];
        Array.Fill(previous, -1);
        for (int i = 0; i < count; i++)
            distance[i] = Clear(start, corners[i]) ? (start - corners[i]).Length : double.PositiveInfinity;

        end = -1;
        double best = double.PositiveInfinity;
        while (true)
        {
            int next = -1;
            double nearest = best;
            for (int i = 0; i < count; i++)
            {
                if (visited[i] || distance[i] >= nearest) continue;
                next = i;
                nearest = distance[i];
            }
            if (next < 0) break;
            visited[next] = true;
            if (goal is { } target)
            {
                double candidate = nearest + (target - corners[next]).Length;
                if (candidate < best && Clear(corners[next], target))
                {
                    best = candidate;
                    end = next;
                }
            }
            for (int i = 0; i < count; i++)
            {
                double via = nearest + links[next, i];
                if (!visited[i] && via < distance[i])
                {
                    distance[i] = via;
                    previous[i] = next;
                }
            }
        }
        return new(distance, previous);
    }
}
