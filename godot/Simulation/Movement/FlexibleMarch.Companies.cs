namespace Quiberon.Simulation;

internal sealed partial class FlexibleMarch
{
    private const int CompanyCount = 4;
    private bool Mounted => unit.Archetype.Category == UnitCategory.Cavalry;
    // Width includes half a file on both edges. A 25-rider squadron
    // needs 13 files while the standard 24-rider squadron needs 12.
    private double LinePitch => unit.Companies == null ? (Mounted ? 18 : 23) :
        Mounted ? (unit.MaximumStrength > 96 ? 19 : 18) : unit.MaximumStrength == 200 ? 19.2 : 23;
    private double LineDepth => Mounted ? 2 * RankSpacing : posts!=null ? 6 : 3;
    private double FileSpacing => Mounted ? 1.45 : Formations.InfantryFileSpacing;
    private double RankSpacing => Mounted ? 2.8 : Formations.InfantryRankSpacing;
    private int TravelFiles => Mounted ? 4 : 3;
    private double CompanyClearance => Mounted ? 3 : 1.35;
    private double CrossingLaneSpacing => Mounted ? 6.5 : 3.2;
    private readonly record struct CompanyLane(Vec2 Approach, Vec2 Entry, Vec2 Exit, Vec2 Runout,
        CrossingGeometry Crossing, int Direction)
    {
        public Vec2 Forward => Crossing.Direction * Direction;
    }
    private CompanyLane?[] companyLanes = [];
    private readonly bool[] companyMayEnter = new bool[CompanyCount];

    // Indices within a company preserve rank order on redirects. A square's
    // companies face away from the centre along their own sides.
    private double CompanyHeading(int company, double heading) =>
        heading + (unit.Formation == Formation.Square ? company * Math.PI / 2 : 0);

    private Vec2[] CompanySlots(Vec2 anchor, double heading, Formation? preview = null)
    {
        var formation = preview ?? unit.Formation;
        int count = AgentCount(unit);
        var slots = new Vec2[count];
        for (int company = 0; company < CompanyCount; company++)
        {
            int id = company;
            var members = soldiers is null
                ? Enumerable.Range(0, count).Where(i => CompanyOf(i, count) == id).ToArray()
                : soldiers.Where(s => s.Company == id).Select(s => s.Id).ToArray();
            if (members.Length == 0) continue;
            var forward = Vec2.Direction(formation == Formation.Line ? heading : CompanyHeading(company,heading));
            var side = new Vec2(-forward.Y, forward.X);
            int files = formation switch
            {
                Formation.Column => TravelFiles,
                Formation.Square => unit.CompanySquare ? unit.SquareFiles : (members.Length + 2) / 3,
                _ => (members.Length + 1) / 2
            };
            int ranks = (members.Length + files - 1) / files;
            var centre = formation switch
            {
                Formation.Column => forward * ((1.5 - company) * (Mounted ? 20 : 18)),
                Formation.Square => forward * (unit.CompanySquare ? unit.SquareOffset : 11),
                _ => side * ((company - 1.5) * LinePitch)
            };
            if (formation==Formation.Line && posts!=null)
            {
                DressLine(company,members,slots,centre,forward,side);
                continue;
            }
            for (int i = 0; i < members.Length; i++)
            {
                int rank = i / files;
                int inRank = Math.Min(files, members.Length - rank * files);
                slots[members[i]] = centre + forward * ((ranks - 1) * .5 - rank) * RankSpacing
                    + side * (i % files - (inRank - 1) * .5) * FileSpacing;
            }
        }
        // A weakened flank must not move the remaining slots outside their
        // certified line footprint when the formation is ordered again.
        if (unit.Companies != null && formation is Formation.Line or Formation.Square)
        {
            for (int i = 0; i < count; i++) slots[i] += anchor;
            return slots;
        }
        var mean = slots.Aggregate(Vec2.Zero, (sum, p) => sum + p) / count;
        for (int i = 0; i < count; i++) slots[i] += anchor - mean;
        return slots;
    }

    private static int CompanyOf(int id, int count) => id * CompanyCount / count;

    private bool TryPlanCompanies(Vec2 target, Vec2[] slots)
    {
        var companies = soldiers.GroupBy(s => s.Company)
            .Select(group => group.ToArray()).ToArray();
        // One clearance graph for all companies. Its radius covers outer
        // files plus an infantryman, while individual steps still check terrain.
        var graph = sharedSpace!.NavigationGraph(terrain.Environment, rules, unit.Archetype.Category, CompanyClearance);
        var paths = new Vec2[soldiers.Length][];
        var centres = companies.Select(company => (
            Start: Mean(company.Select(s => s.Position), company.Length),
            End: Mean(company.Select(s => slots[s.Id]), company.Length))).ToArray();
        var crossings = terrain.Environment.Crossings
            .Where(c => c.Permits(unit.Archetype.Category) && (RequiredCrossing is null || c.Definition.Id == RequiredCrossing))
            .OrderBy(c => (c.Rect.Position - unit.Position).Length + (c.Rect.Position - target).Length)
            .ThenBy(c => c.Definition.Id, StringComparer.Ordinal);
        if (unit.Companies != null && unit.Formation != Formation.Square && terrain.Environment.Crossings.Count>0 &&
            soldiers.Any(s => !DryStep(s.Position,slots[s.Id])) &&
            PlanIndependentCrossings(companies,centres,graph,crossings,slots,paths) is { } routes)
        {
            StartCompanyMarch(target,slots,paths,routes);
            unit.Navigation.Status = "Independent crossings: " + string.Join(", ",
                routes.Where(r=>r.HasValue).Select(r=>r!.Value.Crossing.Definition.Id).Distinct());
            return true;
        }
        // Try the same crossing for the entire battalion if direct routes fail,
        // or if the order names a specific crossing.
        IEnumerable<CrossingGeometry?> options = crossings;
        if (RequiredCrossing is null) options = options.Prepend(null);
        foreach (var crossing in options)
        {
            bool success = true;
            int direction = crossing is not null && (target - crossing.Rect.Position).Dot(crossing.Direction) < 0 ? -1 : 1;
            var lanes = crossing is null ? [] : CrossingLanes(graph, crossing, direction);
            if (crossing is not null && lanes.Length == 0) continue;
            var assigned = new CompanyLane?[CompanyCount];
            // Assign the nearest available lanes before sharing one. Break
            // ties by company order so a narrow opening gets one stable queue.
            var uses = new int[lanes.Length];
            foreach (int i in Enumerable.Range(0, companies.Length).OrderByDescending(i =>
                crossing is null ? 0 : (centres[i].Start - crossing.Rect.Position).Dot(crossing.Direction) * direction))
            {
                var (start, end) = centres[i];
                if (crossing is null)
                {
                    var spine = CompanySpine(graph, start, end);
                    success = spine is not null && BuildCompanyFiles(companies[i], start, spine, slots, paths);
                }
                else
                {
                    success = false;
                    foreach (int laneIndex in Enumerable.Range(0, lanes.Length)
                        .OrderBy(lane => uses[lane])
                        .ThenBy(lane => (start - lanes[lane].Approach).LengthSquared + (end - lanes[lane].Runout).LengthSquared))
                    {
                        var lane = lanes[laneIndex];
                        var approach = graph.LanePath(start, lane.Approach, towardsPortal: true);
                        var departure = graph.LanePath(end, lane.Runout, towardsPortal: false);
                        if (approach is null || departure is null ||
                            !BuildCompanyFiles(companies[i], start, [..approach, lane.Entry, lane.Exit, lane.Runout, ..departure], slots, paths))
                            continue;
                        assigned[companies[i][0].Company] = lane;
                        uses[laneIndex]++;
                        success = true;
                        break;
                    }
                }
                if (!success) break;
            }
            if (!success) continue;
            StartCompanyMarch(target,slots,paths,crossing is null ? [] : assigned);
            crossingRoute = crossing;
            crossingDirection = direction;
            unit.Navigation.Status = crossing is null ? $"{(Mounted ? "Squadrons" : "Companies")} marching and reforming" : $"{(Mounted ? "Squadrons" : "Companies")} crossing {crossing.Definition.Id}";
            return true;
        }
        if (sharedSpace.Profile is { } metrics) metrics.CompanyFallbacks++;
        return false;
    }

    private void StartCompanyMarch(Vec2 target, Vec2[] slots, Vec2[][] paths, CompanyLane?[] assigned)
    {
        if (sharedSpace!.Profile is { } profile) profile.CompanyPlans++;
        foreach (var soldier in soldiers)
        {
            soldier.Path = paths[soldier.Id];
            soldier.Rest = slots[soldier.Id];
            soldier.Next = 0;
        }
        MarchDirection = (target - unit.Position).Normalized;
        companyLanes = assigned;
        phase = Phase.Flow;
        inFormation = false;
    }

    private static Vec2 Mean(IEnumerable<Vec2> points, int count) =>
        points.Aggregate(Vec2.Zero, (sum, p) => sum + p) / count;

    private Vec2[]? CompanySpine(MarchNavigationGraph graph, Vec2 start, Vec2 end)
    {
        var dryRoute = graph.FindPath(start, end);
        if (dryRoute is null || terrain.Environment.Rivers.Count == 0) return dryRoute;
        var from = start;
        foreach (var point in dryRoute)
        {
            if (!terrain.Environment.FootpathWaterClear(from, point, unit.Archetype.Category, CompanyClearance, crossings: false))
                return null;
            from = point;
        }
        return dryRoute;
    }

    private CompanyLane[] CrossingLanes(MarchNavigationGraph graph, CrossingGeometry crossing, int direction)
    {
        double usableWidth = crossing.Definition.Width - 2 * CompanyClearance;
        if (usableWidth < 0) return [];
        var forward = crossing.Direction * direction;
        var entry = direction > 0 ? crossing.Entry : crossing.Exit;
        var exit = direction > 0 ? crossing.Exit : crossing.Entry;
        int count = 1 + (int)(usableWidth / CrossingLaneSpacing);
        var lanes = new List<CompanyLane>(count);
        for (int i = 0; i < count; i++)
        {
            var offset = crossing.Rect.Side * ((i - (count - 1) * .5) * CrossingLaneSpacing);
            var gate = entry + offset;
            var outlet = exit + offset;
            var approach = gate - forward * 9;
            var runout = outlet + forward * 12;
            // Keep the full runout where possible, but let files turn
            // earlier on dry ground at a built-up bridge exit.
            if (unit.Companies != null && !graph.Clear(outlet,runout))
                runout = outlet + forward * 2;
            // A lane needs a clear strip across the crossing and enough dry
            // space at either end for the files to enter and leave.
            if (graph.Clear(approach, runout) &&
                terrain.Environment.FootpathWaterClear(approach, gate, unit.Archetype.Category, CompanyClearance, crossings: false) &&
                terrain.Environment.FootpathWaterClear(outlet, runout, unit.Archetype.Category, CompanyClearance, crossings: false))
                lanes.Add(new(approach, gate, outlet, runout, crossing, direction));
        }
        return lanes.ToArray();
    }

    private void UpdateCompanyAdmission()
    {
        if (companyLanes.Length == 0) return;
        Span<double> front = stackalloc double[CompanyCount];
        Span<double> rear = stackalloc double[CompanyCount];
        front.Fill(double.NegativeInfinity);
        rear.Fill(double.PositiveInfinity);
        foreach (var soldier in soldiers)
        {
            if (companyLanes[soldier.Company] is not { } lane) continue;
            double distance = (soldier.Position - lane.Entry).Dot(lane.Forward);
            front[soldier.Company] = Math.Max(front[soldier.Company], distance);
            rear[soldier.Company] = Math.Min(rear[soldier.Company], distance);
        }
        for (int i = 0; i < CompanyCount; i++)
        {
            companyMayEnter[i] = true;
            if (companyLanes[i] is not { } assigned) continue;
            for (int j = 0; j < CompanyCount; j++)
            {
                if (i == j || companyLanes[j] != assigned || rear[j] > 4) continue;
                // Give an already-entering company priority. A distant
                // company never reserves the lane from a nearer company.
                if (front[j] >= -12 && (front[j] > front[i] || (front[j] == front[i] && j < i)))
                    companyMayEnter[i] = false;
            }
        }
    }

    private bool AdmitCompanyStep(Soldier soldier, Vec2 to)
    {
        if (companyLanes.Length == 0 || companyMayEnter[soldier.Company] ||
            companyLanes[soldier.Company] is not { } lane) return true;
        var forward = lane.Forward;
        return (soldier.Position - lane.Entry).Dot(forward) >= -3 ||
            (to - lane.Entry).Dot(forward) < -3;
    }

    private bool BuildCompanyFiles(Soldier[] company, Vec2 start, Vec2[] spine, Vec2[] slots, Vec2[][] paths)
    {
        // A straight leg also needs a few stations so a line forms files
        // near its starting point and stays in them until the approach ends.
        var route = new List<Vec2> { start };
        foreach (var point in spine)
        {
            var origin = route[^1];
            double length = (point - origin).Length;
            if (length < .01) continue;
            int steps = (int)Math.Ceiling(length / 16);
            for (int i = 1; i <= steps; i++)
                route.Add(origin + (point - origin) * ((double)i / steps));
        }
        double travel = (spine[^1] - start).Length;
        if (((travel < 25 && route.Count <= 3) || (Mounted && unit.CavalryState == CavalryState.Charging)) && company.All(s => Clear(s.Position, slots[s.Id])))
        {
            foreach (var soldier in company) paths[soldier.Id] = [slots[soldier.Id]];
            return true;
        }

        var tracks = new Vec2[TravelFiles][];
        for (int file = 0; file < tracks.Length; file++)
        {
            var track = new List<Vec2>();
            for (int j = 1; j < route.Count; j++)
            {
                var axis = (route[j] - route[j - 1]).Normalized;
                if (j + 1 < route.Count) axis = (axis + (route[j + 1] - route[j]).Normalized).Normalized;
                var side = new Vec2(-axis.Y, axis.X);
                var from = track.Count > 0 ? track[^1] : start;
                var point = route[j] + side * ((file - (TravelFiles - 1) * .5) * FileSpacing);
                if (!Clear(from, point))
                {
                    point = route[j];
                    if (!Clear(from, point)) return false;
                }
                track.Add(point);
            }
            if (track.Count == 0) return false;
            tracks[file] = track.ToArray();
        }

        var firstDirection = (route[1] - start).Normalized;
        int ranks = (company.Length + TravelFiles - 1) / TravelFiles;
        for (int i = 0; i < company.Length; i++)
        {
            var soldier = company[i];
            var goal = slots[soldier.Id];
            var track = tracks[i % TravelFiles];
            double rank = (ranks - 1) * .5 - i / TravelFiles;
            var assembly = track[0] + firstDirection * (rank * RankSpacing);
            var path = new List<Vec2>();
            if (Clear(soldier.Position, assembly) && Clear(assembly, track[0]))
            {
                // A leading rank can join the second station directly and
                // avoid stepping backwards to the first file waypoint.
                path.Add(assembly);
            }
            else if (!Clear(soldier.Position, track[0]))
            {
                if (FindPath(soldier.Position, track[0]) is not { } connector) return false;
                path.AddRange(connector[..^1]);
            }
            int first = path.Count > 0 && rank > 0 && track.Length > 1 && Clear(path[^1], track[1]) ? 1 : 0;
            path.AddRange(track.AsSpan(first));
            if (!Clear(path[^1], goal))
            {
                if (FindPath(path[^1], goal) is not { } departure) return false;
                path.AddRange(departure);
            }
            else path.Add(goal);
            paths[soldier.Id] = path.ToArray();
        }
        return true;
    }
}
