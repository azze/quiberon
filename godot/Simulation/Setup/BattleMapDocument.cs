using System.Text;
using System.Text.Json;

namespace Quiberon.Simulation;

/// <summary>A portable battlefield without any army, objective, or deployment data.</summary>
public sealed record BattleMapDocument(double Width, double Height, TerrainDefinition Terrain)
{
    public const string FormatId = "quiberon-map";
    private const int MaximumFileSize = 1_000_000;
    public string Format { get; init; } = FormatId;
    public int Version { get; init; } = 1;

    public void Validate()
    {
        if (Format != FormatId || Version != 1 || Terrain is null)
            throw new ArgumentException("Expected a version 1 Quiberon map.");
        new BattleConfiguration { Width=Width, Height=Height, Terrain=Terrain }.Validate(false);
    }

    public static BattleMapDocument Parse(string json)
    {
        if (Encoding.UTF8.GetByteCount(json)>MaximumFileSize) throw new ArgumentException("Map file exceeds 1 MB.");
        using var root = JsonDocument.Parse(json);
        if (root.RootElement.ValueKind != JsonValueKind.Object ||
            !root.RootElement.TryGetProperty("format",out var format) || format.ValueKind != JsonValueKind.String ||
            format.GetString() != FormatId || !root.RootElement.TryGetProperty("version",out _))
            throw new ArgumentException("Expected a version 1 Quiberon map. Use Custom Battle → Load file for battle recipes.");
        var map = root.RootElement.Deserialize<BattleMapDocument>(ScenarioJson.Options)
            ?? throw new ArgumentException("Map file is empty.");
        try { map.Validate(); }
        catch(NullReferenceException e)
        {
            throw new ArgumentException("Map file contains incomplete terrain geometry.",e);
        }
        return map;
    }

    public string ToJson()
    {
        string json=JsonSerializer.Serialize(this,ScenarioJson.Options);
        if(Encoding.UTF8.GetByteCount(json)+1>MaximumFileSize)
            throw new ArgumentException("Map file exceeds 1 MB.");
        return json;
    }
}
