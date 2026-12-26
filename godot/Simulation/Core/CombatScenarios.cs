using System.Text.Json;
namespace Quiberon.Simulation;

public static class CombatScenarios
{
    private static readonly IReadOnlyDictionary<string,ScenarioDefinition> definitions=Load();
    public static IEnumerable<(string Id,string Name)> Available=>definitions.Where(p=>!p.Key.StartsWith("benchmark-",StringComparison.Ordinal)).OrderBy(p=>p.Key,StringComparer.Ordinal).Select(p=>(p.Key,p.Value.Name));
    public const string ScythemenTestPrefix = "scythemen-test:";
    public const string LineTestPrefix = "line-test:";
    public static ScenarioDefinition Get(string id) => Get(id,null);
    public static ScenarioDefinition Get(string id,RegimentArchetype[]? templates)
    {
        // Preserve old launch IDs without offering identical comparison entries.
        if (id=="flexible-shared-battle-rigid") id="flexible-shared-battle";
        if (id=="flexible-skirmish-standard") id="flexible-skirmish";
        bool line = id.StartsWith(LineTestPrefix, StringComparison.Ordinal);
        if (line || id.StartsWith(ScythemenTestPrefix, StringComparison.Ordinal))
        {
            var parts = id.Split(':');
            int fields = line ? 4 : 2;
            string opponent = "line";
            if (line && parts.Length>fields && parts[fields] is "square" or "column" or "cavalry" or "depleted")
            {
                opponent = parts[fields];
                fields++;
            }
            if (parts.Length != fields && parts.Length != fields+1)
                throw new ArgumentException("Invalid unit test scenario.");
            var tested = UnitTemplates.Resolve(parts[1],templates);
            var mode = parts.Length == fields ? InfantryMeleeMode.Exchanges : parts[^1] switch
            {
                "pulse" => InfantryMeleeMode.Exchanges,
                "grouped" => InfantryMeleeMode.Grouped,
                "exchanges" => InfantryMeleeMode.Exchanges,
                _ => throw new ArgumentException("Unknown melee mode.")
            };
            ScenarioDefinition trial;
            if (line)
            {
                if (!int.TryParse(parts[2], out int angle) || angle is < -180 or > 180 ||
                    !int.TryParse(parts[3], out int distance) || distance is < 60 or > 250)
                    throw new ArgumentException("Expected line-test:<unit>:<angle -180 to 180>:<distance 60 to 250>.");
                trial = LineTest(tested, angle, distance, opponent);
            }
            else trial = ScythemenTest(tested);
            if (UnitTemplates.Custom(tested.Id)) trial=trial with {Templates=[tested]};
            return tested.Category != UnitCategory.Artillery
                ? trial with { InfantryMelee = mode, Name = $"{trial.Name} · {mode}" } : trial;
        }
        return definitions.TryGetValue(id,out var scenario)?scenario:throw new ArgumentException($"Unknown combat scenario: {id}");
    }

    private static ScenarioDefinition LineTest(RegimentArchetype tested, int angle, int distance, string opponent)
    {
        // Keep Blue facing east. Rotate Red in place so angle changes preserve
        // the centre-to-centre distance and the camera works from either flank.
        double facing = Math.PI - angle * Math.PI / 180;
        return new()
        {
            Name = $"{tested.DisplayName} vs holding {opponent} · {angle}° · {distance} m",
            Width = 600, Height = 400, Duration = 600,
            CombatEnabled = true, MoraleEnabled = true, CavalryEnabled = true,
            ArtilleryEnabled = true, SpecialistsEnabled = true,
            BattalionCompanies = true, IndependentCompanies = true, FlexibleCustomMovement = true,
            Units =
            [
                new() { Id = 0, Army = 0, Archetype = tested.Id, Name = tested.DisplayName,
                    Position = new(300 - distance * .5, 200), Autonomy = AutonomyMode.Hold,
                    HoldFire = true, Order = new(OrderKind.Hold, Facing: 0) },
                new() { Id = 1, Army = 1, Archetype = opponent == "cavalry" ? "cavalry" : "infantry", Name = $"Holding {opponent}",
                    // Fewer files at the usual company centres leave three real gaps.
                    Strength = opponent == "depleted" ? 144 : null,
                    Cohesion = opponent == "depleted" ? 60 : 100,
                    Position = new(300 + distance * .5, 200), Formation = opponent switch
                    {
                        "square" => Formation.Square, "column" => Formation.Column, _ => Formation.Line
                    }, Facing = facing,
                    Autonomy = AutonomyMode.Hold, HoldFire = true, Order = new(OrderKind.Hold, Facing: facing) }
            ]
        };
    }

    private static ScenarioDefinition ScythemenTest(RegimentArchetype tested) => new()
    {
        Name = $"{tested.DisplayName} vs Scythemen",
        Width = 900, Height = 500, Duration = 180,
        CombatEnabled = true, MoraleEnabled = true, AiEnabled = true, AiArmies = [1],
        CavalryEnabled = true, ArtilleryEnabled = true, SpecialistsEnabled = true,
        BattalionCompanies = true, IndependentCompanies = true, FlexibleCustomMovement = true,
        Units =
        [
            new() { Id = 0, Army = 0, Archetype = tested.Id, Name = tested.DisplayName,
                Position = new(350, 250), Autonomy = AutonomyMode.Hold },
            new() { Id = 1, Army = 1, Archetype = "commonwealth_scythemen", Name = "Scythemen",
                Position = new(530, 250), Facing = Math.PI, Autonomy = AutonomyMode.Ordered,
                Order = new(OrderKind.Charge, TargetId: 0) }
        ]
    };
    private static IReadOnlyDictionary<string,ScenarioDefinition> Load()
    {
        var assembly=typeof(CombatScenarios).Assembly;var result=new Dictionary<string,ScenarioDefinition>(StringComparer.Ordinal);
        foreach(var name in assembly.GetManifestResourceNames().Where(n=>n.StartsWith("combat_scenarios.",StringComparison.Ordinal)))
        {
            using var stream=assembly.GetManifestResourceStream(name)!;
            var scenario=JsonSerializer.Deserialize<ScenarioDefinition>(stream,ScenarioJson.Options)??throw new InvalidDataException(name);
            result.Add(name["combat_scenarios.".Length..^5],scenario);
        }
        var shared = result["flexible-shared-battle"];
        // Isolate the crossing layouts from combatants that can occupy the destination.
        // The original 26-regiment scenario continues to exercise both systems together.
        var pair = shared with { Units = shared.Units.Take(2).ToArray(), CombatEnabled = false,
            AiEnabled = false, AiArmies = [], ArtilleryEnabled = false, CavalryEnabled = false, MoraleEnabled = false };
        result.Add("flexible-cross-open", pair with { Name = "Movement lab — Open crossing", Terrain = null });
        var opposing = pair.Units.ToArray();
        opposing[1] = opposing[1] with { Name = "Westbound infantry", Position = new(315, 175),
            Facing = Math.PI, Order = new(OrderKind.Move, new(80, 175), Facing: Math.PI) };
        result.Add("flexible-cross-head-on", pair with { Name = "Movement lab — Head-on pass", Terrain = null, Units = opposing });
        var heldLine = new[] {
            opposing[0] with { Name = "Holding infantry line", Position = new(195,175), Formation = Formation.Line, Order = new(OrderKind.Hold) },
            opposing[1] with { Name = "Moving infantry line", Formation = Formation.Line }
        };
        result.Add("flexible-cross-held-line", pair with { Name = "Movement lab — March through a holding line", Terrain = null, Units = heldLine });
        var angled = opposing.ToArray();
        angled[1] = angled[1] with { Position = new(315, 184), Order = new(OrderKind.Move, new(80, 169)) };
        result.Add("flexible-cross-off-axis", pair with { Name = "Movement lab — Off-axis head-on pass", Terrain = null, Units = angled });
        var farm = pair.Units.ToArray();
        farm[1] = farm[1] with { Position = new(211, 52), Order = new(OrderKind.Move, new(211, 277), Facing: Math.PI / 2) };
        result.Add("flexible-cross-farm", pair with { Name = "Movement lab — Farm approach crossing", Units = farm });
        return result;
    }
}
