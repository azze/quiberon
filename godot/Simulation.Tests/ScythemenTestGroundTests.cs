using Quiberon.Simulation;
using Xunit;

public class ScythemenTestGroundTests
{
    [Theory]
    [InlineData("austrian_girardoni_jagers")]
    [InlineData("cavalry")]
    [InlineData("artillery")]
    public void ScythemenApproachAndChargeTheSelectedUnit(string archetype)
    {
        var battle = CombatScenarios.Get(CombatScenarios.ScythemenTestPrefix + archetype).Create();
        Assert.Equal(2, battle.Units.Count);
        var tested = battle.Unit(0)!;
        var attacker = battle.Unit(1)!;
        Assert.Equal(archetype, tested.Archetype.Id);
        Assert.Equal(AutonomyMode.Hold, tested.Autonomy);
        Assert.Equal("commonwealth_scythemen", attacker.Archetype.Id);
        Assert.Equal(OrderKind.Charge, attacker.Order.Kind);
        Assert.Equal(tested.Id, attacker.Order.TargetId);
        battle.Issue(new(tested.Id, new(OrderKind.HoldFire)));

        for (int i = 0; i < 1000 && battle.Result is null && battle.Metrics.ChargeStarts == 0; i++)
            battle.Step();

        Assert.Contains(battle.Events, e => e.Kind == "charge_start" && e.UnitId == attacker.Id && e.TargetId == tested.Id);
        Assert.True((tested.Position - new Vec2(350, 250)).Length < 1e-6);
        Assert.True(attacker.Position.X < 440);
    }

    [Fact]
    public void UnknownTestArchetypeIsRejected()
    {
        Assert.Throws<ArgumentException>(() => CombatScenarios.Get(CombatScenarios.ScythemenTestPrefix + "missing"));
    }
}
