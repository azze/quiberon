using System.Diagnostics;
using Quiberon.Simulation;

// Observe the authoritative soldiers. Keep sampling and spatial queries outside the tick timer.
internal static class MarchTrafficTrial
{
    public static int Run(string[] args)
    {
        foreach (var id in args.Skip(1).DefaultIfEmpty("flexible-shared-battle"))
        {
            var scenario = File.Exists(id) ? ScenarioDefinition.Load(id) : CombatScenarios.Get(id);
            if (scenario.SharedMarchRegiments is not [0, 1] || scenario.Units.Length < 2)
                throw new ArgumentException("Expected a shared traffic trial with regiments 0 and 1.");
            long setupStart = Stopwatch.GetTimestamp();
            var battle = scenario.Create();
            double setupMs = Stopwatch.GetElapsedTime(setupStart).TotalMilliseconds;
            double firstTickMs = 0;
            var previous = battle.Snapshot().Units.Take(2).SelectMany(u => u.MarchSoldiers!).ToArray();
            int count = previous.Length / 2;
            if (battle.Snapshot().Units.Take(2).Any(u => u.MarchSoldiers?.Length != count))
                throw new ArgumentException("The traffic comparison requires equal-sized columns.");
            var arrival = new int[2];
            var lateralSign = new int[previous.Length];
            var lastMove = new int[previous.Length];
            var directions = scenario.Units.Take(2).Select(u => Vec2.Direction(u.Facing)).ToArray();
            var times = new List<double>();
            int denseStops = 0, denseMoving = 0, peakDense = 0, reversals = 0;
            var heads = new Dictionary<(int, int), int>();
            var next = new int[previous.Length];
            for (int tick = 1; tick <= 1400; tick++)
            {
                long start = Stopwatch.GetTimestamp();
                scenario.IssueScheduled(battle);
                battle.Step();
                double elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                if (tick == 1) firstTickMs = elapsed;
                if (tick > 100) times.Add(elapsed);
                var units = battle.Snapshot().Units;
                var current = units.Take(2).SelectMany(u => u.MarchSoldiers!).ToArray();
                heads.Clear();
                for (int i = 0; i < current.Length; i++)
                {
                    var p = current[i].Position;
                    var cell = ((int)(p.X / 2), (int)(p.Y / 2));
                    next[i] = heads.GetValueOrDefault(cell, -1);
                    heads[cell] = i;
                }
                int dense = 0;
                for (int i = 0; i < current.Length; i++)
                {
                    int group = i / count;
                    var p = current[i].Position;
                    var step = p - previous[i].Position;
                    if (step.LengthSquared > .0001) lastMove[i] = tick;
                    double side = Vec2.Cross(directions[group], step);
                    if (Math.Abs(side) > .04)
                    {
                        if (lateralSign[i] == -Math.Sign(side)) reversals++;
                        lateralSign[i] = Math.Sign(side);
                    }
                    int neighbors = 0;
                    bool mixed = false;
                    int x = (int)(p.X / 2), y = (int)(p.Y / 2);
                    for (int row = y - 1; row <= y + 1; row++)
                    for (int col = x - 1; col <= x + 1; col++)
                    for (int j = heads.GetValueOrDefault((col, row), -1); j >= 0; j = next[j])
                    {
                        if (i == j || (current[j].Position - p).LengthSquared > 1.75 * 1.75) continue;
                        neighbors++;
                        mixed |= j / count != group;
                    }
                    if (mixed && neighbors >= 5)
                    {
                        dense++;
                        if (step.LengthSquared < .0009) denseStops++;
                        else denseMoving++;
                    }
                }
                for (int group = 0; group < 2; group++)
                    if (arrival[group] == 0 && units[group].MovementState == "arrived") arrival[group] = tick;
                peakDense = Math.Max(peakDense, dense);
                previous = current;
            }
            times.Sort();
            Console.WriteLine($"{id}: arrival ticks [{string.Join(", ", arrival)}] (0=timeout); " +
                $"dense mixed-crowd soldier-seconds {denseStops * Rules.Dt:F1}; moving {denseMoving * Rules.Dt:F1}; peak mixed {peakDense}; lateral reversals {reversals}; " +
                $"settling spread in ticks [{string.Join(", ", lastMove.Chunk(count).Select(a => a.Max() - a.Min()))}]; " +
                $"setup/first tick {setupMs:F2}/{firstTickMs:F2} ms; mean/p95 tick {times.Average():F2}/{times[(int)(times.Count * .95)]:F2} ms");
        }
        return 0;
    }
}
