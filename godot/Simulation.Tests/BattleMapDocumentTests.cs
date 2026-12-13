using System.Text.Json;
using Quiberon.Simulation;
using Xunit;

public class BattleMapDocumentTests
{
    [Fact]
    public void StandaloneMapRoundTripsPastTheFormerBuildingAndPondCaps()
    {
        var buildings = Enumerable.Range(0, 40)
            .Select(i => new BuildingDefinition($"house-{i}", new(20 + 20 * i, 100), 0, 8, 8, 4, 2))
            .ToArray();
        var ponds = Enumerable.Range(0, 40).Select(i =>
        {
            double x = 20 + 20 * i;
            return new PondDefinition($"pond-{i}", [new(x, 200), new(x + 8, 200),
                new(x + 8, 208), new(x, 208)], 0);
        }).ToArray();
        var map = new BattleMapDocument(1000, 600, new([], [], new(Buildings: buildings, Ponds: ponds)));

        var loaded = BattleMapDocument.Parse(map.ToJson());
        var environment = loaded.Terrain.CreateMap(loaded.Width, loaded.Height).Environment;

        Assert.Equal(40, environment.Buildings.Count);
        Assert.Equal(40, environment.Ponds.Count);
    }

    [Fact]
    public void StandaloneMapPreservesTerrainAndContainsNoBattleState()
    {
        var terrain=BattleConfiguration.GenerateTerrain("Farming Countryside",1000,600,17) with
        {
            HeightLayer=new(Enumerable.Repeat(25,51*31).ToArray())
        };
        var original=new BattleMapDocument(1000,600,terrain);
        string json=original.ToJson();
        using var root=JsonDocument.Parse(json);
        Assert.Equal("quiberon-map",root.RootElement.GetProperty("format").GetString());
        Assert.False(root.RootElement.TryGetProperty("blue",out _));
        Assert.False(root.RootElement.TryGetProperty("placements",out _));
        var loaded=BattleMapDocument.Parse(json);
        Assert.Equal(original.ToJson(),loaded.ToJson());
    }

    [Fact]
    public void CampaignOverrideReplacesOnlyTerrainAndRequiresTheAuthoredDimensions()
    {
        var encounter=CampaignContent.Encounter(1,"");
        var map=new BattleMapDocument(encounter.Scenario.Width,encounter.Scenario.Height,new([new(175,200,40,40,6)],[]));
        var edited=CampaignContent.WithMap(encounter,map);
        Assert.Same(map.Terrain,edited.Scenario.Terrain);
        Assert.Same(encounter.Scenario.Units,edited.Scenario.Units);
        Assert.Same(encounter.Scenario.Mission,edited.Scenario.Mission);
        Assert.Same(encounter.Deployment,edited.Deployment);
        Assert.Throws<ArgumentException>(()=>CampaignContent.WithMap(encounter,map with {Width=1000}));
        Assert.Throws<ArgumentException>(()=>BattleMapDocument.Parse(new BattleConfiguration().ToJson()));
    }
}
