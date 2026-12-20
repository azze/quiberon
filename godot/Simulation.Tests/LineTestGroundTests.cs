using Quiberon.Simulation;
using Xunit;

public class LineTestGroundTests
{
    [Theory]
    [InlineData(0, 90)]
    [InlineData(45, 80)]
    [InlineData(90, 60)]
    [InlineData(-90, 60)]
    [InlineData(180, 90)]
    public void LineWaitsWithoutFiringAndDefendsWhenCharged(int angle, int distance)
    {
        var battle = CombatScenarios.Get($"line-test:infantry:{angle}:{distance}").Create();
        var blue = battle.Unit(0)!;
        var red = battle.Unit(1)!;
        var start = red.Position;
        Assert.False(battle.Rules.AiEnabled);
        Assert.Equal(distance, (red.Position - blue.Position).Length, 6);
        Assert.All(battle.Units, u =>
        {
            Assert.True(u.HoldFire);
            Assert.Equal(240, u.Strength);
            Assert.True(u.CompanyLine);
            Assert.Equal(4, u.Companies!.Length);
        });
        for (int tick = 0; tick < 200; tick++) battle.Step();
        Assert.True((red.Position - start).Length < .001);
        Assert.Equal(0, Vec2.AngleDelta(Math.PI - angle * Math.PI / 180, red.Facing), 6);
        Assert.Equal(OrderKind.Hold, red.Order.Kind);
        Assert.Equal(0, battle.Metrics.Casualties);
        battle.Issue(new(0, new(OrderKind.Charge, TargetId: 1)));
        for (int tick = 0; tick < 750 && battle.Result == null && red.MeleeLosses == 0; tick++)
            battle.Step();
        Assert.True(red.MeleeLosses > 0);
        Assert.All(battle.Units, u => Assert.Equal(0, u.ShotsFired));
    }

    [Theory]
    [InlineData("line-test:infantry:0")]
    [InlineData("line-test:infantry:181:90")]
    [InlineData("line-test:infantry:90:59")]
    [InlineData("line-test:infantry:45:251")]
    public void InvalidSetupsAreRejected(string id) =>
        Assert.Throws<ArgumentException>(() => CombatScenarios.Get(id));
}
