using Quiberon.Simulation;
using Xunit;

public class InfantryPursuitTests
{
    // Let the charge spread out across the defending files before the
    // defender breaks. Only the morale loss is scripted.
    private static BattleSimulation BreakLine(string type="infantry",int angle=0,bool keepRanks=false)
    {
        var setup=CombatScenarios.Get($"line-test:{type}:{angle}:100:depleted");
        var b=(setup with { Seed=17 }).Create();
        var blue=b.Unit(0)!;
        var red=b.Unit(1)!;
        b.Issue(new(0,new(OrderKind.Charge,TargetId:1),AdvanceInFormation:keepRanks));
        while (b.Tick<600 && !b.Combat.IsEngaged(blue,red)) b.Step();
        for (int i=0;i<60;i++) b.Step();
        Assert.True(b.Combat.IsEngaged(blue,red));
        Assert.True(red.Effective);
        red.Morale=0;
        b.Step();
        Assert.Equal(MoraleState.Routing,red.State);
        return b;
    }

    [Theory]
    [InlineData("infantry",0,false)]
    [InlineData("infantry",90,false)]
    [InlineData("infantry",180,true)]
    [InlineData("prussian_grenadiers",0,true)]
    public void PursueStraightFromContactWithoutWheelingOrAnotherImpact(string type,int angle,bool keepRanks)
    {
        var b=BreakLine(type,angle,keepRanks);
        var blue=b.Unit(0)!;
        var red=b.Unit(1)!;
        var march=b.March(0)!;
        var start=blue.Position;
        var retreat=red.Position;
        var impacts=b.Metrics.ChargeImpacts;
        long exchanges=b.Metrics.MeleeExchanges;
        b.Step();
        Assert.True(march.FollowingFugitives);
        Assert.Equal(red.Id,blue.PursuitId);
        Assert.Equal("pursuing",march.State);
        Assert.True(b.Snapshot().Units[0].Status.HasFlag(RegimentStatus.Pursuing));
        Assert.Null(march.Destination);
        Assert.Contains(Enumerable.Range(0,march.Count),i=>march.AttackingAt(i,b.Tick-1));
        var heading=red.RoutHeading!.Value;
        for (int i=1;i<10;i++) b.Step();
        Assert.True((blue.Position-start).Dot(heading)>.5);
        for (int i=10;i<50;i++) b.Step();
        Assert.True((blue.Position-start).Dot(heading)>4);
        Assert.True((red.Position-retreat).Dot(heading)>5);
        Assert.True(b.Metrics.MeleeExchanges>exchanges);
        Assert.Equal(0,b.Metrics.PursuitExchanges);
        Assert.Equal(impacts,b.Metrics.ChargeImpacts);
    }

    [Theory]
    [InlineData(OrderKind.Hold)]
    [InlineData(OrderKind.Disengage)]
    [InlineData(OrderKind.Move)]
    [InlineData(OrderKind.Withdraw)]
    public void RecallEndsTheChaseAndPendingStrikes(OrderKind order)
    {
        var b=BreakLine();
        b.Step();
        Assert.True(b.March(0)!.FollowingFugitives);
        b.Issue(new(0,new(order,order==OrderKind.Move ? new Vec2(170,200) : null)));
        long before=b.Metrics.MeleeExchanges;
        for (int i=0;i<30;i++)
        {
            b.Step();
            Assert.False(b.March(0)!.FollowingFugitives);
            Assert.Null(b.Unit(0)!.PursuitId);
        }
        Assert.Equal(before,b.Metrics.MeleeExchanges);
    }

    [Theory]
    [InlineData("rally")]
    [InlineData("escape")]
    [InlineData("fatigue")]
    [InlineData("cohesion")]
    public void ChaseRequiresABrokenEnemyAndFitPursuers(string change)
    {
        var b=BreakLine();
        b.Step();
        Assert.True(b.March(0)!.FollowingFugitives);
        switch (change)
        {
            case "rally": b.Unit(1)!.State=MoraleState.Steady; b.Unit(1)!.Morale=90; break;
            case "escape": b.Unit(1)!.Withdrawn=true; break;
            case "fatigue": b.Unit(0)!.Fatigue=b.Rules.PursuitMaxFatigue; break;
            case "cohesion": b.Unit(0)!.Cohesion=b.Rules.PursuitMinCohesion-1; break;
        }
        b.Step();
        Assert.False(b.March(0)!.FollowingFugitives);
        Assert.Null(b.Unit(0)!.PursuitId);
    }
}
