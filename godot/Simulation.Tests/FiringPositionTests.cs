using Quiberon.Simulation;
using Xunit;

public class FiringPositionTests
{
    static BattleSimulation Farm(double facing, BuildingDefinition obstacle, double x = 350, double enemyFacing = 0)
    {
        var battle = new ScenarioDefinition
        {
            Width=900, Height=650, CombatEnabled=true, FlexibleCustomMovement=true, BattalionCompanies=true,
            Terrain=new([],[],new(Buildings:[
                new("north",new(450,243),0,12,14,4,3),
                new("south",new(450,357),0,12,14,4,3), obstacle])),
            Units=[
                new(){Id=0,Position=new(x,300),Facing=facing,Order=new(OrderKind.Attack,TargetId:1)},
                new(){Id=1,Army=1,Position=new(450,300),Facing=enemyFacing,Order=new(OrderKind.Hold,Facing:enemyFacing)}
            ]
        }.Create();
        battle.Unit(1)!.HoldFire=true;
        return battle;
    }

    [Theory]
    [InlineData(OrderKind.Attack)]
    [InlineData(OrderKind.FireAt)]
    public void BlockedTurnFindsANearbyFiringPositionAndShoots(OrderKind order)
    {
        var battle=Farm(Math.PI/2,new("house",new(350,331),0,12,14,4,3));
        var blue=battle.Unit(0)!;
        battle.Issue(new(0,new(order,TargetId:1)));
        var start=blue.Position;
        battle.Step();
        var goal=Assert.IsType<MarchDestinationSnapshot>(battle.Snapshot().Units[0].MarchDestination);
        Assert.InRange((goal.Position-start).Length,1,32);
        Assert.Equal(0,blue.ShotsFired);
        for(int i=0;i<800 && blue.ShotsFired==0;i++) battle.Step();
        Assert.True(blue.ShotsFired>0, $"{blue.Position} {blue.Navigation.Status} {blue.SightState}");
        Assert.True(battle.Terrain.Environment.Passable(blue.Rect,UnitCategory.Infantry));
        Assert.Equal(order,blue.Order.Kind);
    }

    [Fact]
    public void ReadyLineFiresInsideArcWithoutRotating()
    {
        var battle=Farm(.25,new("shed",new(530,250),0,12,14,4,3));
        battle.Step();
        Assert.Equal(.25,battle.Unit(0)!.Facing);
        Assert.Equal(120,battle.Unit(0)!.LastVolleyShots);
    }

    [Theory]
    [InlineData(12,96)]
    [InlineData(75,0)]
    public void HouseMasksOnlyBlockedFiles(double width,int shots)
    {
        var battle=Farm(0,new("house",new(400,300),.14,width,14,4,3));
        battle.Step();
        Assert.Equal(shots,battle.Unit(0)!.LastVolleyShots);
        Assert.Equal(shots==0?"building":"partial building cover",battle.Unit(0)!.SightState);
    }

    [Fact]
    public void ApproachStopsShortOfEnemyWhoseGapCannotFitTheAttacker()
    {
        var battle=Farm(0,new("house",new(450,330),0,12,14,4,3),x:165,enemyFacing:Math.PI/2);
        var blue=battle.Unit(0)!;
        var red=battle.Unit(1)!;
        Assert.False(battle.Terrain.Environment.Passable(new(red.Position,0,blue.Width,blue.Depth),UnitCategory.Infantry));
        battle.Step();
        var goal=Assert.IsType<MarchDestinationSnapshot>(battle.Snapshot().Units[0].MarchDestination);
        Assert.InRange((goal.Position-red.Position).Length,blue.FiringRange*.7,blue.FiringRange);
        for(int i=0;i<1400 && blue.ShotsFired==0;i++) battle.Step();
        Assert.True(blue.ShotsFired>0,$"{blue.Position} {blue.Navigation.Status} {blue.SightState}");
    }

    [Fact]
    public void UndesignatedAdvanceDoesNotStopOutsideItsEngagementDistance()
    {
        double range=Archetypes.Get("infantry").Weapon!.Range;
        var battle=Farm(0,new("house",new(520,260),0,12,14,4,3),x:450-range*.94);
        battle.Issue(new(0,new(OrderKind.Advance)));
        battle.Step();
        var goal=Assert.IsType<MarchDestinationSnapshot>(battle.Snapshot().Units[0].MarchDestination);
        Assert.True((goal.Position-battle.Unit(1)!.Position).Length<=range*.85);
    }

    [Fact]
    public void HoldDoesNotRelocateToTurn()
    {
        var battle=Farm(1.4,new("house",new(350,331),0,12,14,4,3));
        battle.Issue(new(0,new(OrderKind.Hold)));
        for(int i=0;i<40;i++) battle.Step();
        Assert.True((new Vec2(350,300)-battle.Unit(0)!.Position).Length<1e-6);
        Assert.Null(battle.Snapshot().Units[0].MarchDestination);
    }

    [Fact]
    public void MovePreviewAndOrderUseSameLegalFallback()
    {
        var battle=Farm(0,new("house",new(250,331),0,12,14,4,3));
        Vec2 desired=new(250,300);
        var fit=Assert.IsType<MarchDestinationSnapshot>(battle.PreviewFlexibleMarch(0,desired,0));
        Assert.InRange((fit.Position-desired).Length,1,32);
        battle.Issue(new(0,new(OrderKind.Move,desired,0)));
        battle.Step();
        Assert.Equal(fit.Position,battle.Snapshot().Units[0].MarchDestination!.Position);
    }
}
