using System.Diagnostics;
using Quiberon.Simulation;

// Same soldiers, placements, orders and seed in both modes. Keep sampling out of Step().
internal static class CompanyTrial
{
    public static int FireMarch()
    {
        Console.WriteLine("mode,seed,first_fire_s,arrival_s,shots,attacker_losses,defender_losses,attacker_routs,defender_routs");
        for (int seed = 1; seed <= 10; seed++)
        foreach (var mode in new[] { "march", "keep", "fire" })
        {
            var scenario = Create("open", 2);
            var goal = new Vec2(280, 120);
            scenario.Units[0] = scenario.Units[0] with { Order = new(OrderKind.Move, goal, 0) };
            scenario.Units[1] = scenario.Units[1] with { Order = new(OrderKind.Hold, Facing: Math.PI) };
            var b = (scenario with { IndependentCompanies = true, Seed = seed }).Create();
            var attacker = b.Unit(0)!;
            var defender = b.Unit(1)!;
            if (mode == "fire") b.Issue(new(0, AdvanceByFire: true));
            if (mode == "keep") b.Issue(new(0, AdvanceInFormation: true));
            double? arrival = null, first = null;
            int shots = 0;
            while (b.Tick < 1500 && b.Result == null)
            {
                int previous = attacker.ShotsFired;
                b.Step();
                if (attacker.ShotsFired > previous)
                {
                    first ??= b.Time;
                    shots += attacker.LastVolleyShots;
                }
                if (attacker.Effective && (attacker.Position-goal).Length < 5) arrival ??= b.Time;
            }
            Console.WriteLine(FormattableString.Invariant($"{mode},{seed},{first:F1},{arrival:F1},{shots},{240-attacker.Strength},{240-defender.Strength},{attacker.RoutEvents},{defender.RoutEvents}"));
        }
        return 0;
    }

    public static int Run(string[] args)
    {
        if (args.Length is < 4 or > 5 || !int.TryParse(args[2], out var count) || count is < 2 or > 60 || count % 2 != 0 ||
            !int.TryParse(args[3], out var pairs) || pairs is < 1 or > 100)
            throw new ArgumentException("--company-trial open|frontier|forest-road|vistula EVEN_COUNT PAIRS [OPEN_RECIPE_DIRECTORY] (6 on land maps, 2 at the bridge)");
        var scenario = Create(args[1], count);
        if (args.Length == 5)
        {
            if (args[1] != "open") throw new ArgumentException("Only open ground uses custom battle deployment zones.");
            Directory.CreateDirectory(args[4]);
            foreach (bool independent in new[] { false, true })
            {
                var recipe = BattleConfiguration.FromScenario(scenario with { IndependentCompanies = independent });
                recipe.Save(Path.Combine(args[4], independent ? "companies-on.json" : "companies-off.json"));
            }
        }
        // Prime both paths before measuring, then alternate which one goes first.
        foreach (bool independent in new[] { false, true })
            Measure(scenario with { IndependentCompanies = independent }, false);
        Console.WriteLine("map,units,seed,independent,ticks,mean_ms,p95_ms,bytes_tick,blue_losses,red_losses,routs,unreached,stalled,last_arrival_tick,unformed_companies,shooters,shots,first_fire_s");
        for (int seed = 1; seed <= pairs; seed++)
            for (int i = 0; i < 2; i++)
                Measure(scenario with { Seed = seed, IndependentCompanies = (seed + i) % 2 == 0 }, true);
        return 0;
    }

    private static ScenarioDefinition Create(string map, int count)
    {
        static BattleMapDocument Load(string name) => BattleMapDocument.Parse(File.ReadAllText($"simulation_data/campaign/maps/{name}.json"));
        var field = map switch
        {
            "open" => new BattleMapDocument(540, Math.Max(240, count * 49 + 40), new()),
            "frontier" or "forest-road" when count == 6 => Load(map),
            "vistula" when count == 2 => Load(map),
            _ => throw new ArgumentException("Expected open, frontier/forest-road (6 units), or vistula (2 units).")
        };
        var units = new UnitDefinition[count];
        for (int id = 0; id < count; id++)
        {
            int side = id % 2, sign = 1 - 2 * side;
            var centre = new Vec2(field.Width / 2, field.Height / 2 + (id / 2 - (count / 2 - 1) * .5) * (map == "open" ? 98 : 190));
            var position = centre - new Vec2(sign * 110, 0);
            double facing = side * Math.PI;
            Order order = new(OrderKind.Move, centre - new Vec2(sign * 60, 0), facing);
            if (map == "vistula")
            {
                // A single, uncontested passage. The second battalion holds clear of the route.
                var bridge = field.Terrain.Environment!.Crossings!.Single(c => c.Kind == CrossingKind.Bridge && c.Position.Y > 500);
                var axis = Vec2.Direction(bridge.Facing);
                facing = side == 0 ? bridge.Facing : 0;
                position = side == 0 ? bridge.Position - axis * 115 : new(160, 780);
                order = side == 0 ? new(OrderKind.Move, bridge.Position + axis * 115, facing, ViaCrossing: bridge.Id) : new();
            }
            units[id] = new() { Id = id, Army = side, Name = $"Infantry {id}", Position = position, Facing = facing, Formation = Formation.Line, Order = order };
        }
        return new() { Name = map, Width = field.Width, Height = field.Height, Terrain = field.Terrain,
            FlexibleCustomMovement = true, BattalionCompanies = true, CombatEnabled = true, MoraleEnabled = true,
            Units = units, Duration = map == "vistula" ? 240 : 90 };
    }

    private static void Measure(ScenarioDefinition scenario, bool report)
    {
        var battle = scenario.Create();
        if (battle.Units.Any(u => (u.Companies != null) != scenario.IndependentCompanies))
            throw new InvalidOperationException("The selected roster did not enter the requested company mode.");
        const int warmup = 100;
        var times = new double[(int)Math.Round(scenario.Duration / Rules.Dt) - warmup];
        var arrived = new int[scenario.Units.Length];
        var lastPosition = scenario.Units.Select(u => u.Position).ToArray();
        var lastProgress = new int[arrived.Length];
        var volleys = new int[arrived.Length];
        int shots = 0;
        int samples = 0;
        long bytes = 0;
        while (battle.Tick < times.Length + warmup && battle.Result == null)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            battle.Step();
            double elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if (battle.Tick > warmup)
            {
                times[samples++] = elapsed;
                bytes += GC.GetAllocatedBytesForCurrentThread() - before;
            }
            foreach (var u in battle.Units)
            {
                int id = u.Id;
                // Several independent firings can share a tick. LastVolleyShots is their total.
                if (u.ShotsFired != volleys[id])
                {
                    volleys[id] = u.ShotsFired;
                    shots += u.LastVolleyShots;
                }
                if (!u.Effective || arrived[id] != 0 || scenario.Units[id].Order?.Destination is not { } goal) continue;
                if ((goal - u.Position).Length < 5) arrived[id] = battle.Tick;
                if ((u.Position - lastPosition[id]).Length >= 1)
                {
                    lastPosition[id] = u.Position;
                    lastProgress[id] = battle.Tick;
                }
            }
        }
        if (!report) return;
        if (samples == 0) throw new InvalidOperationException("Battle ended during warmup.");
        Array.Sort(times, 0, samples);
        int Losses(int side) => battle.Units.Where(u => u.Army == side).Sum(u => u.MaximumStrength - u.Strength);
        var pending = battle.Units.Where(u => u.Effective && arrived[u.Id] == 0 && scenario.Units[u.Id].Order?.Destination != null).ToArray();
        int stalled = pending.Count(u => battle.Tick - lastProgress[u.Id] >= 100);
        int? unformed = scenario.IndependentCompanies
            ? battle.Units.Where(u => u.Effective).Sum(u => u.Companies!.Count(c => c.Strength > 0 && !c.Formed))
            : null;
        double mean = times.Take(samples).Average(), p95 = times[(int)Math.Ceiling(.95 * samples) - 1];
        Console.WriteLine(FormattableString.Invariant($"{scenario.Name},{arrived.Length},{scenario.Seed},{scenario.IndependentCompanies},{battle.Tick},{mean:F4},{p95:F4},{bytes / samples},{Losses(0)},{Losses(1)},{battle.Units.Sum(u => u.RoutEvents)},{pending.Length},{stalled},{arrived.Max()},{unformed},{volleys.Count(v => v > 0)},{shots},{battle.Metrics.FirstEngagement:F1}"));
    }
}
