using Quiberon.Simulation;
using Xunit;

public class CustomMeleeTests
{
    static BattleConfiguration Preset(string id)
    {
        using var stream=typeof(BattleSimulation).Assembly.GetManifestResourceStream($"battle_presets.{id}.json")!;
        using var reader=new StreamReader(stream);
        return BattleConfiguration.Parse(reader.ReadToEnd()).Prepare();
    }

    [Fact]
    public void CustomDefaultAlsoAppliesToOlderRecipesButDoesNotChangeOtherScenarios()
    {
        Assert.Equal(InfantryMeleeMode.Exchanges,new BattleConfiguration().Scenario().InfantryMelee);
        Assert.Equal(InfantryMeleeMode.Exchanges,Preset("company_wing_contact").Scenario().InfantryMelee);
        Assert.Equal(InfantryMeleeMode.Exchanges,new ScenarioDefinition().InfantryMelee);
    }

    [Theory]
    [InlineData(true,false)]
    [InlineData(false,true)]
    [InlineData(false,false)]
    public void IndependentMovementFlagsPreserveExchangePreference(bool companies,bool independent)
    {
        var config=new BattleConfiguration { BattalionCompanies=companies,IndependentCompanies=independent,MeleeMode=InfantryMeleeMode.Grouped };
        var loaded=BattleConfiguration.Parse(config.ToJson());
        Assert.Equal(InfantryMeleeMode.Grouped,loaded.Scenario().InfantryMelee);
        Assert.Equal(InfantryMeleeMode.Grouped,(loaded with {BattalionCompanies=true, IndependentCompanies=true}).Scenario().InfantryMelee);
    }

    [Theory]
    [InlineData(InfantryMeleeMode.Exchanges)]
    [InlineData(InfantryMeleeMode.Grouped)]
    public void ThreeRearChargesUseSavedRulesAndOrders(InfantryMeleeMode mode)
    {
        var config=Preset("squadron_rear_charges") with {MeleeMode=mode};
        var scenario=BattleConfiguration.Parse(config.ToJson()).Prepare().Scenario();
        Assert.Equal(mode,scenario.InfantryMelee);
        Assert.Equal(mode,BattleConfiguration.FromScenario(scenario).MeleeMode);
        var battle=scenario.Create();
        for(int i=0;i<500 && battle.Result==null;i++) battle.Step();
        var m=battle.Metrics;
        Assert.Equal(3,m.ChargeImpacts);
        Assert.True(m.ImpactCasualties>0);
        Assert.All(battle.Units.Where(u=>u.Army==1),u=>Assert.True(u.MeleeLosses>0));
        Assert.True(m.MeleeExchanges>0);
    }
}
