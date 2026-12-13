using System.Text.Json;
namespace Quiberon.Simulation;

public static class CombatScenarios
{
    private static readonly IReadOnlyDictionary<string,ScenarioDefinition> definitions=Load();
    public static IEnumerable<(string Id,string Name)> Available=>definitions.Where(p=>!p.Key.StartsWith("benchmark-",StringComparison.Ordinal)).OrderBy(p=>p.Key,StringComparer.Ordinal).Select(p=>(p.Key,p.Value.Name));
    public const string ScythemenTestPrefix = "scythemen-test:";
    public static ScenarioDefinition Get(string id)
    {
        if (id.StartsWith(ScythemenTestPrefix, StringComparison.Ordinal))
            return ScythemenTest(Archetypes.Get(id[ScythemenTestPrefix.Length..]));
        return definitions.TryGetValue(id,out var scenario)?scenario:throw new ArgumentException($"Unknown combat scenario: {id}");
    }

    private static ScenarioDefinition ScythemenTest(RegimentArchetype tested) => new()
    {
        Name = $"{tested.DisplayName} vs Scythemen",
        Width = 900, Height = 500, Duration = 180,
        CombatEnabled = true, MoraleEnabled = true, AiEnabled = true, AiArmies = [1],
        CavalryEnabled = true, ArtilleryEnabled = true, SpecialistsEnabled = true,
        BattalionCompanies = true, FlexibleCustomMovement = true,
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
        result.Add("flexible-shared-battle-rigid", shared with
        {
            Name = "Movement lab — Shared battlefield (standard movement)",
            SharedMarchRegiments = null
        });
        var skirmish = result["flexible-skirmish"];
        result.Add("flexible-skirmish-standard", skirmish with
        {
            Name = "Skirmish — Standard infantry (12 regiments)",
            SharedMarchRegiments = null
        });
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
