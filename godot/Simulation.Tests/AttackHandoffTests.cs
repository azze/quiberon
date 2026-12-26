using Quiberon.Simulation;
using Xunit;

public class AttackHandoffTests
{
    private static BattleSimulation Grenadiers(double distance, OrderKind order=OrderKind.Attack, bool screen=false)
    {
        var setup = new ScenarioDefinition
        {
            CombatEnabled=true, SpecialistsEnabled=true, BattalionCompanies=true, IndependentCompanies=true,
            FlexibleCustomMovement=true, ArtilleryEnabled=true,
            Units=[
                new(){Id=0,Archetype="royal_grenadiers",Position=new(300,300),Formation=Formation.Line,
                    Order=new(order,TargetId:1)},
                new(){Id=1,Army=1,Archetype="hanover_rocket_artillery",Position=new(300+distance,300),
                    Facing=Math.PI,HoldFire=true,Order=new(OrderKind.Hold,Facing:Math.PI)}
            ]
        };
        if (screen)
            setup=setup with {Units=[..setup.Units,new(){ Id=2,Position=new(390,300),HoldFire=true,
                Order=new(OrderKind.Hold,Facing:0)}]};
        return setup.Create();
    }

    [Theory]
    [InlineData(154.83)]
    [InlineData(205)]
    public void AttackClosesToAnActualCompanyVolley(double distance)
    {
        var b=Grenadiers(distance);
        var line=b.Unit(0)!;
        var target=b.Unit(1)!;
        Assert.All(line.Companies!,c=>Assert.True((c.Position-target.Position).Length>line.FiringRange));
        b.Step();
        var post=Assert.IsType<MarchDestinationSnapshot>(b.March(0)!.Destination);
        Assert.Equal(.95*line.FiringRange,(post.Position-target.Position).Length,5);
        while (b.Tick<600 && line.Companies!.Any(c=>c.LastFireTick<0)) b.Step();
        Assert.All(line.Companies!,c=>Assert.True(c.LastFireTick>=0));
        Assert.InRange((line.Position-target.Position).Length,.93*line.FiringRange,.96*line.FiringRange);
        Assert.Equal(OrderKind.Attack,line.Order.Kind);
    }

    [Fact]
    public void AlreadyInRangeCompaniesFireWithoutWaitingForTheOtherFlank()
    {
        var b=Grenadiers(153);
        var line=b.Unit(0)!;
        var start=line.Position;
        b.Step();
        Assert.Equal(start,line.Position);
        Assert.Equal(new[]{-1,0,0,-1},line.Companies!.Select(c=>c.LastFireTick));
    }

    [Fact]
    public void StationaryFireOrderDoesNotBecomeAnAttackMarch()
    {
        var b=Grenadiers(154.83,OrderKind.FireAt);
        var line=b.Unit(0)!;
        var start=line.Position;
        for(int i=0;i<50;i++) b.Step();
        Assert.Equal(start,line.Position);
        Assert.Equal(0,line.ShotsFired);
    }

    [Fact]
    public void BlockedLaneDoesNotSendGrenadiersIntoTheBatteryAndRetriesAfterScreenClears()
    {
        var b=Grenadiers(154.83,screen:true);
        var line=b.Unit(0)!;
        var start=line.Position;
        for(int i=0;i<25;i++) b.Step();
        Assert.Equal(start,line.Position);
        Assert.Equal(0,line.ShotsFired);
        Assert.Equal("blocked",b.March(0)!.State);
        b.Unit(2)!.Withdrawn=true;
        for(int i=0;i<150 && line.ShotsFired==0;i++) b.Step();
        Assert.True(line.ShotsFired>0);
    }

    private static BattleSimulation Riders(double distance)
    {
        var s=CombatScenarios.Get("line-test:cavalry:180:100");
        s.Units[0]=s.Units[0] with {Position=new(350-distance,200)};
        var b=(s with {CombatEnabled=false,RandomDraws=Enumerable.Repeat(.99,10000).ToArray()}).Create();
        b.Unit(1)!.State=MoraleState.Routing;
        var riders=b.Unit(0)!;
        riders.Order=new(OrderKind.Attack,TargetId:1);
        riders.TargetId=1;
        return b;
    }

    [Fact]
    public void PursuitGraceOnlyAppliesToAnEstablishedChaseOfTheSameTarget()
    {
        var b=Riders(4);
        var u=b.Unit(0)!;
        var enemy=b.Unit(1)!;
        u.Cohesion=24;
        Assert.False(b.Cavalry.CanPursue(u,enemy));
        u.Cohesion=25;
        Assert.NotNull(b.Cavalry.Intent(u,enemy.Position));
        Assert.Equal(CavalryState.Pursuit,u.CavalryState);
        u.Cohesion=20;
        u.Fatigue=89;
        Assert.True(b.Cavalry.CanPursue(u,enemy));
        u.CavalryTargetId=null;
        Assert.False(b.Cavalry.CanPursue(u,enemy));
        u.CavalryTargetId=enemy.Id;
        u.Fatigue=90;
        Assert.Null(b.Cavalry.Intent(u,enemy.Position));
        Assert.Equal(CavalryState.Reforming,u.CavalryState);
        Assert.Null(u.PursuitId);
        u.Fatigue=84;
        u.Cohesion=24;
        Assert.Null(b.Cavalry.Intent(u,enemy.Position));
        u.Cohesion=25;
        Assert.NotNull(b.Cavalry.Intent(u,enemy.Position));
        Assert.Equal(CavalryState.Pursuit,u.CavalryState);
    }

    [Fact]
    public void RegroupDoesNotTrackTheMovingCentreAndTheOrderResumesAfterRecovery()
    {
        var b=new ScenarioDefinition
        {
            CombatEnabled=true, CavalryEnabled=true, MoraleEnabled=true, IndependentCompanies=true,
            BattalionCompanies=true, FlexibleCustomMovement=true,
            Units=[
                new(){Id=0,Archetype="cavalry",Position=new(300,300),Cohesion=19,Formation=Formation.Line},
                new(){Id=1,Army=1,Position=new(370,300),State=MoraleState.Routing,Morale=5},
                new(){Id=2,Army=1,Position=new(900,500),Order=new(OrderKind.Hold)}
            ]
        }.Create();
        var u=b.Unit(0)!;
        var start=u.Position;
        b.Issue(new(0,new(OrderKind.Attack,TargetId:1)));
        for(int i=0;i<30;i++) b.Step();
        Assert.Equal(CavalryState.Reforming,u.CavalryState);
        Assert.True((u.Position-start).Length<1);
        Assert.True(b.Unit(1)!.Position.X>371);
        for(int i=0;i<200 && u.Position.X<305;i++) b.Step();
        Assert.True(u.Position.X>=305);
        Assert.Equal(1,u.PursuitId);
        Assert.Equal(OrderKind.Attack,u.Order.Kind);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(10)]
    public void LowCohesionAllowsContactBlowsButNoChase(int distance)
    {
        // Isolate the post-movement pass with fixed ranks and nonlethal draws.
        var b=Riders(distance);
        var u=b.Unit(0)!;
        var enemy=b.Unit(1)!;
        u.Cohesion=19;
        Assert.Null(b.Cavalry.Intent(u,enemy.Position));
        for (int i=0;i<50;i++)
        {
            b.Step();
            b.Cavalry.Pursuits(b.Units);
        }
        Assert.Equal(0,b.Metrics.PursuitSeconds);
        Assert.Equal(distance==4,b.Metrics.PursuitExchanges>0);
        Assert.Equal(OrderKind.Attack,u.Order.Kind);
        Assert.Null(u.PursuitId);
    }
}
