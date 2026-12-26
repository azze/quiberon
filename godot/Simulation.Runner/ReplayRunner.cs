using System.Text.Json;
using Quiberon.Simulation;

internal static class ReplayRunner
{
    internal static ReplayInput[] ReadInputs(string path)
    {
        var inputs = JsonSerializer.Deserialize<ReplayInput[]>(File.ReadAllBytes(path), ScenarioJson.Options);
        if (inputs == null || inputs.Any(i => i == null)) throw new InvalidDataException("Invalid input list.");
        return inputs;
    }

    internal static int Run(string[] args)
    {
        if (args.Length < 2) throw new ArgumentException("Expected --replay FILE.qbr");
        bool? verify = null;
        int? tick = null, unit = null;
        for (int i = 2; i < args.Length; i++)
        {
            int Number() => ++i < args.Length && int.TryParse(args[i], out var value) ? value :
                throw new ArgumentException("Expected an integer option value.");
            switch (args[i])
            {
                case "--verify" when verify == null: verify = true; break;
                case "--unverified" when verify == null: verify = false; break;
                case "--at-tick": tick = Number(); break;
                case "--unit": unit = Number(); break;
                default: throw new ArgumentException($"Unknown or conflicting replay option {args[i]}.");
            }
        }
        var file = ReplayFile.Load(args[1]);
        if (tick < 0 || tick > file.EndTick) throw new ArgumentException($"Tick must be in 0..{file.EndTick}.");
        bool strict = verify ?? true;
        var player = new ReplayPlayer(file, strict);
        var battle = player.Battle;
        // Inspection is a sample. Verification always continues to the recorded end.
        object? sample = null;
        do
        {
            if (tick == battle.Tick || tick == null && unit != null && player.Finished)
                sample = unit is int id ? player.Inspect(id) : battle.Snapshot();
        } while (player.Step());
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            mode = strict ? "verified" : "unverified experiment", file.Start.Scenario.Name, file.Start.Scenario.Seed,
            file.Build, currentBuild = ReplayFile.CurrentBuild, file.Runtime, file.EndTick, finalTick = battle.Tick,
            player.LastMatchingTick, verifiedChecks = strict ? file.Checks.Length : 0,
            inputs = file.Inputs.Length, file.Markers, battle.Result, randomDraws = battle.Random.Draws,
            strengths = battle.Units.Select(u => new { u.Id, u.Strength }), sample
        }, ScenarioJson.Options));
        return 0;
    }
}
