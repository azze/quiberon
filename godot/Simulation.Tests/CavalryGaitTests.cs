using Quiberon.Simulation;
using Xunit;

public class CavalryGaitTests
{
    private static BattleSimulation Battle(bool flexible = true, double fatigue = 0, bool ai = false) => new ScenarioDefinition
    {
        Width = 1000, Height = 650, CombatEnabled = true, MoraleEnabled = true, CavalryEnabled = true,
        FlexibleCustomMovement = flexible, BattalionCompanies = flexible, AiEnabled = ai, AiArmies = ai ? [0] : [],
        Units =
        [
            new() { Id = 0, Archetype = "cavalry", Position = new(250, 325), Fatigue = fatigue },
            new() { Id = 1, Army = 1, Position = new(330, 325), Facing = Math.PI }
        ]
    }.Create();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void GaitsTradeSpeedForFatigueAndRestRecoversIt(bool flexible)
    {
        (double Speed, double Fatigue) Measure(CavalryGait gait)
        {
            var battle = Battle(flexible);
            var cavalry = battle.Unit(0)!;
            battle.Unit(1)!.HoldFire = true;
            var move = new Order(OrderKind.Move, new(250, 575), Facing: Math.PI / 2);
            battle.Issue(new(0, move, Gait: gait));
            for (int tick = 0; tick < 100; tick++) battle.Step();

            Assert.Equal(gait, cavalry.Gait);
            Assert.Equal(move, cavalry.Order);
            Assert.Equal(CavalryState.Approach, cavalry.CavalryState);
            var moving = (cavalry.Speed, cavalry.Fatigue);
            Assert.True(moving.Fatigue > 0);
            battle.Issue(new(0, new(OrderKind.Hold, Facing: cavalry.Facing)));
            for (int tick = 0; tick < 10; tick++) battle.Step();
            Assert.True(cavalry.Fatigue < moving.Fatigue);
            Assert.Equal(gait, cavalry.Gait);
            return moving;
        }

        var walk = Measure(CavalryGait.Walk);
        var trot = Measure(CavalryGait.Trot);
        var gallop = Measure(CavalryGait.Gallop);
        Assert.True(walk.Speed < trot.Speed && trot.Speed < gallop.Speed);
        Assert.True(walk.Fatigue < trot.Fatigue && trot.Fatigue < gallop.Fatigue);
    }

    [Fact]
    public void AttackActivatesTheChargeOnlyWhenInFatigueLimitedReach()
    {
        var freshBattle = Battle();
        var fresh = freshBattle.Unit(0)!;
        freshBattle.Issue(new(0, new(OrderKind.Attack, TargetId: 1), Gait: CavalryGait.Walk));
        freshBattle.Step();
        Assert.Equal(CavalryState.Charging, fresh.CavalryState);
        Assert.Equal(CavalryGait.Walk, fresh.Gait);
        Assert.Equal(100, fresh.ChargeRunLimit);
        Assert.Equal(.11, fresh.Fatigue, 8);

        var tiredBattle = Battle(fatigue: 65);
        var tired = tiredBattle.Unit(0)!;
        tiredBattle.Unit(1)!.HoldFire = true;
        tiredBattle.Issue(new(0, new(OrderKind.Attack, TargetId: 1)));
        tiredBattle.Step();
        Assert.Equal(CavalryState.Approach, tired.CavalryState);
        for (int tick = 0; tick < 150 && tired.CavalryState != CavalryState.Charging; tick++) tiredBattle.Step();
        Assert.Equal(CavalryState.Charging, tired.CavalryState);
        Assert.InRange(tired.ChargeRunLimit, 54, 62);

        tired.ChargeDistance = tired.ChargeRunLimit;
        tiredBattle.Step();
        Assert.Equal(CavalryState.Approach, tired.CavalryState);
        Assert.Contains(tiredBattle.Events, e => e.Kind == "charge_aborted" && e.Message.Contains("fatigue"));
    }

    [Fact]
    public void AiUsesGallopToCloseAndWalkForTiredApproaches()
    {
        var battle = Battle(ai: true);
        var cavalry = battle.Unit(0)!;
        cavalry.CavalryTargetId = 1;
        var goal = battle.Unit(1)!.Position;

        battle.Cavalry.SelectGait(cavalry, goal);
        Assert.Equal(CavalryGait.Gallop, cavalry.Gait);
        cavalry.Fatigue = 70;
        battle.Cavalry.SelectGait(cavalry, goal);
        Assert.Equal(CavalryGait.Walk, cavalry.Gait);
    }
}
