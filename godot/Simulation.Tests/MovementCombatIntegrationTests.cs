using System.Text.Json;
using Quiberon.Simulation;
using Xunit;

public class MovementCombatIntegrationTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SettlingReachesTheMarchAndClearsWithoutReplacingOrders(bool companies)
    {
        var b=new ScenarioDefinition {
            Width=900, Height=600, Seed=17, BattalionCompanies=companies, IndependentCompanies=companies,
            Units=[new(){Id=0,Position=new(300,300)},new(){Id=1,Position=new(301,300)}]
        }.Create();
        b.Issue(new(0,new(OrderKind.Hold)));
        var anchor=b.Unit(0)!;
        var other=b.Unit(1)!;
        bool received=false;
        for(int i=0;i<700;i++)
        {
            b.Step();
            if(other.SettlingGoal is { } goal && b.March(1)!.Destination is { } dest)
                received|=(goal-dest.Position).Length<1;
        }
        Assert.True(received);
        Assert.True((anchor.Position-new Vec2(300,300)).Length<2);
        Assert.Equal(OrderKind.Hold,anchor.Order.Kind);
        Assert.Null(other.SettlingGoal);
        Assert.InRange(other.Congestion,0,.001);
        Assert.False(other.Overlaps(anchor.Rect));
        Assert.All(b.Units,u=>Assert.Equal(u.Strength,b.March(u.Id)!.Count));
    }

    [Fact]
    public void MoveThroughHoldingFriendAndStopWithoutLosingTheOriginalDestination()
    {
        var b=new ScenarioDefinition {Width=900,Height=600,Seed=17,BattalionCompanies=true,IndependentCompanies=true,
            Units=[new(){Id=0,Position=new(300,300)},new(){Id=1,Position=new(210,300)}]}.Create();
        var goal=new Vec2(390,300);
        b.Issue(new(0,new(OrderKind.Hold)));
        b.Issue(new(1,new(OrderKind.Move,goal,0)));
        bool passedThrough=false;
        for(int i=0;i<1400;i++){ b.Step(); passedThrough|=b.Unit(1)!.Congestion>.1; }
        Assert.True(passedThrough);
        Assert.Equal(goal,b.Unit(1)!.Order.Destination);
        Assert.True((b.Unit(1)!.Position-goal).Length<2);
        Assert.True((b.Unit(0)!.Position-new Vec2(300,300)).Length<2);
        Assert.All(b.Units,u=>{Assert.Null(u.SettlingGoal);Assert.Equal(0,u.Congestion);});
    }

    [Fact]
    public void OldScenariosAndRecipesLoadIntoTheModelResolver()
    {
        var old=JsonSerializer.Deserialize<ScenarioDefinition>("""{"infantryMelee":"pulse"}""",ScenarioJson.Options)!;
        Assert.Equal(InfantryMeleeMode.Exchanges,old.InfantryMelee);
        var json=new BattleConfiguration().ToJson().Replace("exchanges","pulse");
        Assert.Contains("pulse",json);
        var config=BattleConfiguration.Parse(json);
        Assert.Equal(InfantryMeleeMode.Exchanges,config.Scenario().InfantryMelee);
        Assert.DoesNotContain("pulse",config.ToJson());
    }

    [Fact]
    public void ArrivalsHaveModelsEvenDuringFirstFormationTransition()
    {
        var first=new Regiment(0,0,"Post",Archetypes.Get("infantry"),new(100,300),0);
        var second=new Regiment(1,0,"Arrival",Archetypes.Get("infantry"),new(500,300),0);
        var b=new BattleSimulation([first,second],new(){Width=900,Height=600});
        b.SetMission(new([new("delay","hold","Hold",new(100,300),30,90)],[new(1,[],Arrival:1)]));
        b.Step();
        Assert.Null(b.March(1));
        while(!second.Active && b.Tick<30)b.Step();
        Assert.True(second.Active);
        var march=b.March(1)!;
        b.Issue(new(1,Formation:Formation.Column));
        b.Step();
        Assert.True(second.TransitionLeft>0);
        Assert.Same(march,b.March(1));
        Assert.Equal(second.Strength,march.Count);
        for(int i=0;i<90;i++)b.Step();
        Assert.Same(march,b.March(1));
        Assert.Equal(Formation.Column,second.Formation);
    }

    [Fact]
    public void RiverClipAgreesWithPolygonReferenceOnBothBanksAndAcrossCells()
    {
        var env=new TerrainMap(environment:new(
            Rivers:[new("r","River",[new(400,0),new(390,600)],60)],
            Crossings:[new("b","r",new(395,300),0,100,26)])).Environment;
        foreach(double y in new[]{275,287,288,300,312,313,327})
        for(int x=353;x<440;x++)
        foreach(double angle in new[]{0,.37,Math.PI/2,Math.PI})
        {
            var a=new Vec2(x,y);
            var z=a+Vec2.Direction(angle)*.35;
            var step=new OrientedRect((a+z)*.5,Vec2.AngleTo(a,z),.6,(z-a).Length+.6);
            bool expected=env.PolygonPassable(EnvironmentGeometry.Corners(step),UnitCategory.Infantry);
            Assert.Equal(expected,env.FootpathWaterClear(a,z,UnitCategory.Infantry,.3));
        }
    }

    static BattleSimulation FireAt(double distance,double draw,string type="infantry",bool gap=false)
    {
        var gun=new Regiment(0,0,"Field",Archetypes.Get("commonwealth_field_artillery"),new(300,300),0);
        var target=new Regiment(1,1,"Target",Archetypes.Get(type),new(300+distance,300),Math.PI);
        var b=new BattleSimulation([gun,target],new(){Width=900,Height=600,CombatEnabled=true,ArtilleryEnabled=true},
            random:new TapeRandom(Enumerable.Repeat(draw,1000)));
        var march=b.March(1)!;
        if(gap)
        {
            foreach(var s in march.Snapshot().Where(s=>Math.Abs(s.Position.Y-300)<6))
            {
                Assert.True(march.RemoveSoldier(s.Identity));
                target.Strength--;
            }
            march.UpdateSharedExtent();
        }
        b.Artillery.Add(new(){OwnerId=0,Type="canister",Position=gun.Position,Velocity=new(100,0),Height=1.2});
        for(int i=0;i<10;i++)b.Artillery.Update();
        Assert.Empty(b.Artillery.Projectiles);
        return b;
    }

    [Fact]
    public void CanisterThroughEmptyFilesCannotDamageTheBoundingRectangle()
    {
        var b=FireAt(14,0,gap:true);
        Assert.Equal(0,b.Metrics.ProjectileHits);
        Assert.Equal(0,b.Unit(1)!.RangedLosses);
        Assert.Equal(0,b.Random.Draws);
        Assert.True(FireAt(14,0).Metrics.ProjectileHits>0);
    }

    [Fact]
    public void EachGunOnlyTestsThePeopleInsideItsConeOnceAndRangeReducesChance()
    {
        var near=FireAt(35,.1);
        var far=FireAt(80,.1);
        Assert.True(near.Metrics.ProjectileHits>0);
        Assert.Equal(near.Metrics.ProjectileHits,near.Random.Draws);
        Assert.True(far.Random.Draws>near.Random.Draws);
        Assert.Equal(0,far.Metrics.ProjectileHits);
        var full=far.March(1)!.Snapshot();
        var killed=full.Where(s=>Math.Abs(s.Position.Y-300)<Math.Tan(.12)*(s.Position.X-300)).Select(s=>s.Identity);
        var survivors=FireAt(80,0).March(1)!.Snapshot();
        Assert.Equal(full.Select(s=>s.Identity).Except(killed),survivors.Select(s=>s.Identity));
    }

    [Fact]
    public void CanisterKillsBatteryCrewWithoutDeletingGunAnchors()
    {
        var b=FireAt(45,0,"artillery");
        var target=b.Unit(1)!;
        Assert.True(target.RangedLosses>0);
        Assert.Equal(0,target.DisabledGuns);
        Assert.Equal(target.Strength,b.March(1)!.BatteryCrew()!.Length);
    }
}
