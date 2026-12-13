using System.Text.Json;
namespace Quiberon.Simulation;

public sealed record WeaponProfile(string Id = "musket", double Range = 155, double ReloadSeconds = 12, double Accuracy = 1,
    int MagazineCapacity = 0, double CycleSeconds = 0, double VolleyFraction = 1);
public sealed record RegimentArchetype(string Id, string Name, string Faction, string Symbol, UnitCategory Category,
    int Strength, double Speed, double TurnRate, IReadOnlyList<Formation> Formations, Formation DefaultFormation,
    double InitialMorale = 85, double ForestSlow = 1, double ForestLoss = 1, double SlopeLoss = 1,
    double Recovery = 1, double LimberSeconds = 0, double SetupSeconds = 0, int Guns = 0,
    WeaponProfile? Weapon = null, double Discipline = 1, double Melee = 1,
    double ShockResistance = 1, double ChargeSpeed = 1, double Pursuit = 1,
    double MeleeDamage = 1, double MeleeShock = 1, string Trait = "", string Ability = "",
    double Concealment = 1, double ForestFire = 1, double ForestVision = 1, double ForestAim = 1,
    double ForestAccuracy = 1, double ForestMeleeDamage = 1, double ForestMeleeShock = 1, double ProjectilePower = 1,
    string Role = "", bool CampaignCore = false, string CampaignName = "", IReadOnlyList<string>? Tags = null,
    double ManoeuvreLoss = 1, double FormationTime = 1, double DefensiveResolve = 1,
    double Impact = 1, double CanisterRange = 0, double? LooseVolleyParticipation = null)
{
    public bool MeleeOnly => Category == UnitCategory.Infantry && Weapon is null && Role == "assault";
    public bool Citizen => Tags?.Contains("citizen") == true;
    public bool Skirmisher => Role is "skirmisher" or "rifles";
    internal bool LightDetachment => Skirmisher && Formations.Count == 1 && Formations[0] == Formation.Skirmish;
    public string DisplayName => CampaignName.Length > 0 ? CampaignName : Name;
}

public static class Archetypes
{
    private const string ResourceName = "regiment_archetypes.json";
    private static readonly Dictionary<string, RegimentArchetype> definitions = Load();
    public static IEnumerable<RegimentArchetype> All => definitions.Values;
    public static RegimentArchetype Get(string id) => definitions.TryGetValue(id, out var value) ? value : throw new ArgumentException($"Unknown regiment archetype: {id}");
    internal static int PreviousRosterStrength(RegimentArchetype archetype) => archetype.Id switch
    {
        "royal_grenadiers" => 180,
        "russian_grenadiers" => 220,
        "revolutionary_rifles" or "haudenosaunee_skirmishers" => 140,
        "austrian_girardoni_jagers" => 120,
        _ => archetype.Strength
    };

    internal static RegimentArchetype PythonReference(string id)
    {
        var archetype = Get(id);
        IReadOnlyList<Formation> formations = id switch
        {
            "revolutionary_rifles" => [Formation.Line, Formation.Column, Formation.Skirmish],
            "haudenosaunee_skirmishers" => [Formation.Column, Formation.Skirmish],
            "austrian_girardoni_jagers" => [Formation.Skirmish, Formation.Column],
            _ => archetype.Formations
        };
        return archetype with { Strength = PreviousRosterStrength(archetype), Formations = formations };
    }

    internal static Formation? NormalizeLooseFormation(RegimentArchetype archetype, Formation? formation) =>
        archetype.LightDetachment && (formation is Formation.Line or Formation.Column) ? Formation.Skirmish : formation;
    private static Dictionary<string, RegimentArchetype> Load()
    {
        using var stream = typeof(Archetypes).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidDataException($"Missing embedded regiment data: {ResourceName}");
        var list = JsonSerializer.Deserialize<RegimentArchetype[]>(stream, ScenarioJson.Options) ?? throw new InvalidDataException("Missing archetypes");
        return list.Select(a => a with { Formations = Array.AsReadOnly(a.Formations.ToArray()), Tags = Array.AsReadOnly((a.Tags??[]).ToArray()) }).ToDictionary(a => a.Id, StringComparer.Ordinal);
    }
}
