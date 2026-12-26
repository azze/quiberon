using System.Diagnostics;
using System.Text.Json;

namespace Quiberon.Simulation;

/// <summary>Drives an ordinary scenario. External callers must submit all battle inputs here.</summary>
public sealed class ReplayRecorder
{
    private readonly ReplayStart start;
    private readonly int interval;
    private readonly List<ReplayInput> inputs = [];
    private readonly List<ReplayCheck> checks = [];
    private readonly List<ReplayMarker> markers = [];
    public int MarkerCount => markers.Count;
    private readonly HashSet<int> units, armies;
    private int completedInputs;
    private ReplayCheck? beforePolicyChange;
    public BattleSimulation Battle { get; }

    public ReplayRecorder(ScenarioDefinition scenario, int checkInterval = 50, bool useAiDeployment = true,
        bool planArmyDeployment = true, bool measureAllocations = false)
    {
        if (checkInterval is < 1 or > 50) throw new ArgumentOutOfRangeException(nameof(checkInterval));
        ReplayFile.ValidateScenario(scenario);
        // Records contain mutable arrays and dictionaries. Freeze them before the caller can edit a rematch.
        var frozen = JsonSerializer.Deserialize<ScenarioDefinition>(
            JsonSerializer.SerializeToUtf8Bytes(scenario, ReplayFile.Json), ReplayFile.Json)!;
        start = new(frozen, useAiDeployment, planArmyDeployment);
        interval = checkInterval;
        Battle = frozen.Create(measureAllocations, useAiDeployment, planArmyDeployment);
        units = Battle.Units.Select(u => u.Id).ToHashSet();
        armies = Battle.Units.Select(u => u.Army).ToHashSet();
        checks.Add(ReplayCheck.Capture(Battle));
    }

    public void Issue(Command command) => Submit(new(Battle.Tick, inputs.Count, Command: command));
    public void ConfigureArmy(int army, string? strategy) =>
        Submit(new(Battle.Tick, inputs.Count, Army: army, Strategy: strategy));
    public bool AssignCommander(int id, CommanderIdentity commander) =>
        TrySubmit(new(Battle.Tick, inputs.Count, Officer: new(id, commander)));
    public void SetArmyCommanders(IEnumerable<ArmyCommanderAssignment> leaders) =>
        Submit(new(Battle.Tick, inputs.Count, Leaders: leaders.ToArray()));

    public void Submit(ReplayInput input)
    {
        if (!TrySubmit(input)) throw new InvalidDataException($"Rejected replay action {input.Sequence}.");
    }

    private bool TrySubmit(ReplayInput input)
    {
        if (Battle.Result != null || input.Tick != Battle.Tick || input.Sequence != inputs.Count ||
            inputs.Count >= ReplayFile.MaxInputs)
            throw new InvalidOperationException("Expected the next input for the current tick of an active battle.");
        input.Validate(units, armies);
        // Commands only enqueue. Policy changes mutate the live state immediately, including while paused.
        if (input.Command == null) beforePolicyChange ??= CurrentCheck();
        if (!input.Apply(Battle)) return false;
        inputs.Add(input);
        return true;
    }

    private ReplayCheck CurrentCheck() => checks[^1].Tick == Battle.Tick ? checks[^1] : ReplayCheck.Capture(Battle);

    public void Mark(int? regimentId = null, string note = "")
    {
        if (markers.Count >= ReplayFile.MaxMarkers) throw new InvalidOperationException("This replay already has 256 bookmarks.");
        if (regimentId is int id && !units.Contains(id)) throw new ArgumentException("Unknown regiment.");
        if (note.Length > ReplayFile.MaxNoteLength || note.Any(char.IsControl))
            throw new ArgumentException("Use one line of up to 160 characters.");
        // A paused direct edit belongs to the next tick, just as on partial export.
        if (checks[^1].Tick != Battle.Tick) checks.Add(beforePolicyChange ?? CurrentCheck());
        markers.Add(new(Battle.Tick, regimentId, note.Trim()));
    }

    public void Step()
    {
        if (Battle.Result != null || Battle.Tick >= ReplayFile.MaxTicks)
            throw new InvalidOperationException("Recording has reached its end.");
        start.Scenario.IssueScheduled(Battle);
        Battle.Step();
        completedInputs = inputs.Count;
        beforePolicyChange = null;
        if (Battle.Tick % interval == 0) checks.Add(ReplayCheck.Capture(Battle));
    }

    /// <summary>Export only completed ticks, leaving queued actions intact for the next live step.</summary>
    public ReplayFile Export()
    {
        var last = beforePolicyChange ?? CurrentCheck();
        return new("quiberon-replay", 1, ReplayFile.CurrentBuild, ReplayFile.Platform, Rules.Dt, start,
            inputs.Take(completedInputs).ToArray(), interval,
            checks[^1].Tick == last.Tick ? checks.ToArray() : [.. checks, last], Battle.Tick, Battle.Result)
            { Markers = markers.ToArray() };
    }
}

public sealed class ReplayPlayer
{
    private readonly ReplayFile file;
    private readonly bool verify;
    private int nextInput, nextCheck;
    public BattleSimulation Battle { get; private set; }
    public int? LastMatchingTick { get; private set; }
    public bool Finished => Battle.Tick == file.EndTick || Battle.Result != null;

    public ReplayPlayer(ReplayFile replay, bool verify = true)
    {
        replay.Validate();
        if (verify && replay.Build != ReplayFile.CurrentBuild)
            throw new InvalidDataException($"Replay build {replay.Build} differs from {ReplayFile.CurrentBuild}. " +
                "Use the original simulation build or explicitly select --unverified.");
        file = replay;
        this.verify = verify;
        Battle = replay.Start.Create();
        VerifyState();
    }

    private void VerifyState()
    {
        if (!verify) return;
        if (Battle.Result != null && Battle.Tick < file.EndTick)
            throw new InvalidDataException($"Unexpected early result at tick {Battle.Tick}, expected {file.EndTick}. Last matching check {LastMatchingTick}.");
        if (nextCheck < file.Checks.Length && file.Checks[nextCheck].Tick == Battle.Tick)
        {
            file.Checks[nextCheck].Verify(Battle, LastMatchingTick);
            LastMatchingTick = Battle.Tick;
            nextCheck++;
        }
        if (Battle.Tick == file.EndTick && file.Result != Battle.Result)
            throw new InvalidDataException($"Replay outcome mismatch at tick {Battle.Tick}.");
    }

    public bool Step()
    {
        if (Finished) return false;
        while (nextInput < file.Inputs.Length && file.Inputs[nextInput].Tick == Battle.Tick)
        {
            var input = file.Inputs[nextInput++];
            if (!input.Apply(Battle)) throw new InvalidDataException($"Rejected replay action {input.Sequence}.");
        }
        file.Start.Scenario.IssueScheduled(Battle);
        Battle.Step();
        VerifyState();
        return true;
    }

    /// <summary>Advance without presentation snapshots. Rebind the presentation clock after a seek.</summary>
    public bool SeekTowards(int tick, TimeSpan? budget = null)
    {
        if (tick < 0 || tick > file.EndTick) throw new ArgumentOutOfRangeException(nameof(tick));
        long start = Stopwatch.GetTimestamp();
        if (tick < Battle.Tick)
        {
            Battle = file.Start.Create();
            nextInput = nextCheck = 0;
            LastMatchingTick = null;
            VerifyState();
        }
        while (Battle.Tick < tick)
        {
            if (!Step()) throw new InvalidDataException("Battle ended before the requested tick.");
            if (budget is { } limit && Stopwatch.GetElapsedTime(start) >= limit) break;
        }
        return Battle.Tick == tick;
    }

    public ReplayInspection Inspect(int regimentId)
    {
        var unit = Battle.Unit(regimentId) ?? throw new ArgumentException($"Unknown regiment {regimentId}.");
        var march = Battle.March(regimentId);
        var activities = (march?.ReplayActivity(Battle.Tick - 1) ?? []).GroupBy(state => state)
            .ToDictionary(g => g.Key.ToString(), g => g.Count());
        var opponents = (march?.ReplayOpponents() ?? []).GroupBy(id => id)
            .ToDictionary(g => g.Key, g => g.Count());
        var last = file.Inputs.Take(nextInput).LastOrDefault(a => a.Command?.RegimentId == regimentId && a.Command.Order != null);
        return new(Battle.Tick, unit.Id, unit.Name, unit.Strength, unit.Order, last, unit.EnemyContact, opponents, activities);
    }
}

public sealed record ReplayInspection(int Tick, int RegimentId, string Name, int Strength, Order Order,
    ReplayInput? LastPlayerOrder, bool EnemyContact, Dictionary<int,int> OpponentAssignments,
    Dictionary<string,int> Activity);
