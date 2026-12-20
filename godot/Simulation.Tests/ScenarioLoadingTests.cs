using Quiberon.Simulation;
using Xunit;

public class ScenarioLoadingTests
{
    [Fact]
    public void AllPublishedCombatScenariosLoadAndRemainValid()
    {
        Assert.Equal(119,CombatScenarios.Available.Count());
        Assert.Same(CombatScenarios.Get("flexible-shared-battle"),CombatScenarios.Get("flexible-shared-battle-rigid"));
        Assert.Same(CombatScenarios.Get("flexible-skirmish"),CombatScenarios.Get("flexible-skirmish-standard"));
        foreach (var (id,_) in CombatScenarios.Available)
        {
            var definition=CombatScenarios.Get(id);
            var battle=definition.Create();
            Assert.Equal(!definition.FlexibleInfantryTrial && !id.StartsWith("flexible-cross-",StringComparison.Ordinal),
                battle.Rules.CombatEnabled);
            for (int tick=0;tick<20;tick++)
            {
                definition.IssueScheduled(battle);
                battle.Step();
            }
            Assert.All(battle.Units,u=>
            {
                Assert.InRange(u.Strength,0,u.MaximumStrength);
                Assert.InRange(u.Cohesion,0,100);
                Assert.True(u.Position.Finite);
            });
        }
    }

    [Fact]
    public void EveryBundledCustomPresetLoadsAndPrepares()
    {
        var assembly=typeof(BattleSimulation).Assembly;
        var presets=assembly.GetManifestResourceNames().Where(n=>n.StartsWith("battle_presets.",StringComparison.Ordinal));
        Assert.NotEmpty(presets);
        foreach (var name in presets)
        {
            using var stream=assembly.GetManifestResourceStream(name)!;
            using var reader=new StreamReader(stream);
            var config=BattleConfiguration.Parse(reader.ReadToEnd()).Prepare();
            config.Validate();
            Assert.NotEmpty(config.Placements);
            Assert.All(config.Scenario().Create().Units,u=>Assert.True(u.CommanderAssigned));
        }
    }
}
