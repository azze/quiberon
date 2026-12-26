using System.Buffers.Binary;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Quiberon.Simulation;

public sealed record OfficerChange(int RegimentId, CommanderIdentity Commander);

/// <summary>One external action. A null strategy releases an army to manual control.</summary>
public sealed record ReplayInput(int Tick, int Sequence, Command? Command = null, int? Army = null, string? Strategy = null,
    OfficerChange? Officer = null, ArmyCommanderAssignment[]? Leaders = null)
{
    internal void Validate(IReadOnlySet<int> units, IReadOnlySet<int> armies)
    {
        if (Officer != null || Leaders != null)
        {
            if (Tick != 0 || Command != null || Army != null || Strategy != null ||
                Officer != null && (Leaders != null || !units.Contains(Officer.RegimentId)) ||
                Leaders != null && Leaders.Any(a => a == null || !armies.Contains(a.Army)))
                throw new InvalidDataException($"Invalid officer change at sequence {Sequence}.");
        }
        else if (Command is { } c)
        {
            if (Army != null || Strategy != null || !units.Contains(c.RegimentId) ||
                c.Order?.TargetId is int target && !units.Contains(target) ||
                c.Order is { } order && !Enum.IsDefined(order.Kind) ||
                c.Formation is { } f && !Enum.IsDefined(f) || c.Autonomy is { } a && !Enum.IsDefined(a) ||
                c.Gait is { } g && !Enum.IsDefined(g) || c.Ammunition is { } m && !Enum.IsDefined(m))
                throw new InvalidDataException($"Invalid command at sequence {Sequence}.");
        }
        else if (Army is not int id || !armies.Contains(id) ||
                 Strategy != null && !TacticalAi.Strategies.Contains(Strategy))
            throw new InvalidDataException($"Invalid army change at sequence {Sequence}.");
    }

    internal bool Apply(BattleSimulation battle)
    {
        if (Officer != null) return battle.AssignCommander(Officer.RegimentId, Officer.Commander);
        if (Leaders != null) battle.SetArmyCommanders(Leaders);
        else if (Command != null) battle.Issue(Command);
        else battle.Ai.ConfigureArmy(Army!.Value, Strategy);
        return true;
    }
}

public sealed record ReplayStart(ScenarioDefinition Scenario, bool UseAiDeployment, bool PlanArmyDeployment)
{
    internal BattleSimulation Create() => Scenario.Create(useAiDeployment: UseAiDeployment, planArmyDeployment: PlanArmyDeployment);
}

public sealed record ReplayMarker(int Tick, int? RegimentId = null, string Note = "");

public sealed record ReplayFile(string Format, int Version, Guid Build, string Runtime, double TickSeconds,
    ReplayStart Start, ReplayInput[] Inputs, int CheckInterval, ReplayCheck[] Checks, int EndTick, BattleResult? Result)
{
    public ReplayMarker[] Markers { get; init; } = [];
    internal const int MaxMarkers = 256;
    internal const int MaxNoteLength = 160;
    // Deterministic assembly identifier covers the simulation code and embedded gameplay resources.
    public static Guid CurrentBuild => typeof(BattleSimulation).Module.ModuleVersionId;
    internal static string Platform => $"{RuntimeInformation.FrameworkDescription} {RuntimeInformation.RuntimeIdentifier}";
    internal const int MaxTicks = 1_000_000;
    internal const int MaxInputs = 100_000;
    private const int MaxBytes = 32 * 1024 * 1024;
    internal static readonly JsonSerializerOptions Json = new(ScenarioJson.Options)
    {
        WriteIndented = false, RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true,
        MaxDepth = 48, AllowDuplicateProperties = false
    };

    internal static void ValidateScenario(ScenarioDefinition scenario)
    {
        if (scenario.Units.Length is < 1 or > 512 || scenario.Units.Any(u => u is null || u.Id < 0) ||
            scenario.Units.Select(u => u.Id).Distinct().Count() != scenario.Units.Length ||
            scenario.Width is <= 0 or > 20000 || scenario.Height is <= 0 or > 20000 ||
            scenario.Commands.Length > MaxInputs || scenario.Commands.Any(c => c is null || c.Tick < 0))
            throw new InvalidDataException("Invalid replay battlefield or unit list.");
    }

    internal void Validate()
    {
        if (Format != "quiberon-replay" || Version != 1 || TickSeconds != Rules.Dt)
            throw new InvalidDataException("Unsupported native replay format, version or timestep.");
        ValidateScenario(Start.Scenario);
        if (EndTick is < 0 or > MaxTicks || CheckInterval is < 1 or > 50 ||
            Result != null && Result.Tick != EndTick || Inputs.Length > MaxInputs ||
            Markers.Length > MaxMarkers || Checks.Length > 1 + (EndTick + CheckInterval - 1) / CheckInterval + Markers.Length)
            throw new InvalidDataException("Invalid replay timeline or missing checks.");
        var ids = Start.Scenario.Units.Select(u => u.Id).ToHashSet();
        var armies = Start.Scenario.Units.Select(u => u.Army).ToHashSet();
        foreach (var scheduled in Start.Scenario.Commands)
            new ReplayInput(scheduled.Tick, 0, scheduled.Command).Validate(ids, armies);
        for (int i = 0; i < Inputs.Length; i++)
        {
            var input = Inputs[i];
            if (input == null || input.Sequence != i || input.Tick < 0 || input.Tick >= EndTick ||
                i > 0 && input.Tick < Inputs[i-1].Tick)
                throw new InvalidDataException($"Invalid input order at sequence {i}.");
            input.Validate(ids, armies);
        }
        int previous = -1;
        var marked = new HashSet<int>();
        foreach (var marker in Markers)
        {
            if (marker == null || marker.Tick < 0 || marker.Tick < previous || marker.Tick > EndTick ||
                marker.RegimentId is int id && !ids.Contains(id) || marker.Note.Length > MaxNoteLength ||
                marker.Note.Any(char.IsControl))
                throw new InvalidDataException("Invalid replay bookmark.");
            marked.Add(marker.Tick);
            previous = marker.Tick;
        }
        int checkIndex = 0;
        void RequireCheck(int tick)
        {
            if (checkIndex >= Checks.Length) throw new InvalidDataException($"Missing replay check at tick {tick}.");
            var check = Checks[checkIndex++];
            if (check == null || check.Tick != tick || check.Draws < 0 ||
                check.Hash.Length != 64 || !ids.SetEquals(check.Units.Keys) ||
                check.Units.Values.Any(hash => hash is not { Length: 64 }))
                throw new InvalidDataException($"Invalid replay check at tick {tick}.");
        }
        int periodic = 0;
        foreach (int tick in marked.Append(EndTick).Distinct().Order())
        {
            while (periodic < tick) { RequireCheck(periodic); periodic += CheckInterval; }
            RequireCheck(tick);
            if (periodic == tick) periodic += CheckInterval;
        }
        if (checkIndex != Checks.Length) throw new InvalidDataException("Unexpected replay checks.");
    }

    public void Save(string path)
    {
        Validate();
        var full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        string temporary = full + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(this, Json);
            if (bytes.Length > MaxBytes) throw new InvalidDataException("Replay exceeds the 32 MiB limit.");
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            using (var gzip = new GZipStream(file, CompressionLevel.Fastest))
                gzip.Write(bytes);
            File.Move(temporary, full, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }

    public static ReplayFile Load(string path)
    {
        using var file = File.OpenRead(path);
        if (file.Length is < 18 or > MaxBytes + 65536) throw new InvalidDataException("Invalid replay file length.");
        // GZipStream can return EOF even for a missing footer. Require the exact single-member length.
        file.Position = file.Length - 4;
        Span<byte> size = stackalloc byte[4];
        file.ReadExactly(size);
        uint length = BinaryPrimitives.ReadUInt32LittleEndian(size);
        if (length is 0 or > MaxBytes) throw new InvalidDataException("Invalid or oversized replay.");
        file.Position = 0;
        using var gzip = new GZipStream(file, CompressionMode.Decompress);
        var bytes = new byte[length];
        gzip.ReadExactly(bytes);
        if (gzip.ReadByte() != -1) throw new InvalidDataException("Unexpected trailing replay data.");
        var replay = JsonSerializer.Deserialize<ReplayFile>(bytes, Json) ?? throw new InvalidDataException("Empty replay.");
        replay.Validate();
        return replay;
    }
}
