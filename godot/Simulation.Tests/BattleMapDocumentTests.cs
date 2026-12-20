using System.Text.Json;
using Quiberon.Simulation;
using Xunit;

public class BattleMapDocumentTests
{
    [Fact]
    public void EditedCrossingsKeepTheAssaultOnOneRiverAndFaceTheDefendingBank()
    {
        var original=CampaignContent.BuiltIn("vistula");
        var terrain=original.Scenario.Terrain!;
        var env=terrain.Environment!;
        var bridge=env.Crossings!.Single(c=>c.Kind==CrossingKind.Bridge);
        var ford=env.Crossings!.Single(c=>c.Kind==CrossingKind.Ford);
        var moved=bridge with { Id="new-bridge",Position=bridge.Position+new Vec2(0,50),Facing=Math.PI };
        var edited=terrain with { Environment=env with { Crossings=[
            ford with { Id="near-ford",RiverId="tributary" },moved,
            ford with { Id="far-ford",Position=ford.Position+new Vec2(0,80) }] } };
        var mission=CampaignContent.WithMap(original,new(original.Scenario.Width,original.Scenario.Height,edited)).Scenario.Mission!;
        var routes=mission.CrossingAssault!.Routes;
        var main=routes.Single(r=>r.Crossing==moved.Id);
        Assert.True(main.Assembly.X<moved.Position.X && main.Landing.X>moved.Position.X);
        Assert.Equal(moved.Position.Y,main.Landing.Y,6);
        Assert.Contains(routes,r=>r.Crossing=="far-ford");
        var objective=mission.Objectives.Single(o=>o.Id==mission.CrossingAssault.ObjectiveId);
        Assert.True((objective.Position-main.Landing).Length<objective.Radius);
        Assert.All(mission.Directives!.Where(d=>d.Crossing!=null),d=>Assert.Contains(routes,r=>r.Crossing==d.Crossing));
    }

    [Fact]
    public void PreparedVistulaSaveWithStaleOrdersLoadsWithoutRerolling()
    {
        var campaign=CampaignSession.New(31);
        campaign.State.Stage=3;
        var prepared=campaign.PrepareBattle();
        campaign.State.Encounter=prepared with { Mission=CampaignContent.BuiltIn("vistula").Scenario.Mission };
        var restored=CampaignSession.Deserialize(campaign.Serialize());
        var saved=CampaignSession.Deserialize(restored.Serialize()).State.Encounter!;
        Assert.Equal(prepared.Seed,saved.Seed);
        Assert.Equal(prepared.Units.Select(u=>u.Position),saved.Units.Select(u=>u.Position));
        Assert.Equal(prepared.Mission!.CrossingAssault!.Routes,saved.Mission!.CrossingAssault!.Routes);
        saved.Create();
    }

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
