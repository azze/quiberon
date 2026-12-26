using Quiberon.Simulation;
using Xunit;

public class MountedCrowdTests
{
    // Crossing diagonal orders. The first enemy encountered is often not the ordered target.
    private static ScenarioDefinition Scenario(int seed=17) => new()
    {
        Width=1100, Height=900, Seed=seed, CombatEnabled=true, MoraleEnabled=true,
        CavalryEnabled=true, BattalionCompanies=true, IndependentCompanies=true, FlexibleCustomMovement=true,
        Units=[Horse(0,0,350,400,1), Horse(1,1,500,490,2), Horse(2,0,350,490,3), Horse(3,1,500,400,0)]
    };

    private static UnitDefinition Horse(int id,int army,double x,double y,int target) => new()
    {
        Id=id, Army=army, Archetype="cavalry", Position=new(x,y), Facing=army*Math.PI,
        Formation=Formation.Line, Order=new(OrderKind.Attack,TargetId:target)
    };

    [Fact]
    public void FilesFindBothFrontsWithoutChangingAttackOrders()
    {
        var b=Scenario().Create();
        int shared=0;
        var seen=new HashSet<byte>();
        while (b.Tick<320)
        {
            b.Step();
            var march=b.March(0)!;
            var activity=b.MeleeActivity(0);
            bool primary=false, secondary=false;
            for (int i=0;i<march.Count;i++)
            {
                var state=activity[march.IdentityAt(i)];
                Assert.Equal(march.AttackingAt(i,b.Tick-1),state==(byte)FighterActivity.Fighting);
                seen.Add(state);
                if (march.AssaultOpponentAt(i)==null) continue;
                primary|=march.AssignedRegimentAt(i)==1;
                secondary|=march.AssignedRegimentAt(i)==3;
            }
            if (primary && secondary) shared++;
            Assert.Equal(1,b.Unit(0)!.Order.TargetId);
        }
        Assert.True(shared>50);
        Assert.Contains((byte)FighterActivity.Closing,seen);
        Assert.Contains((byte)FighterActivity.Blocked,seen);
        Assert.Equal(4,b.Metrics.ChargeImpacts);
    }

    [Theory]
    [InlineData(17)]
    [InlineData(53)]
    [InlineData(99)]
    public void SimultaneousRoutsDoNotCancelTheOtherPursuit(int seed)
    {
        var b=Scenario(seed).Create();
        int pursuing=0;
        while (b.Result==null && b.Tick<1200)
        {
            if (b.Units.Any(u=>u.State==MoraleState.Routing))
                foreach (var u in b.Units.Where(u=>u.Effective)) u.Gait=CavalryGait.Gallop;
            b.Step();
            if (b.Units.Count(u=>u.State==MoraleState.Routing)<2) continue;
            foreach (var u in b.Units.Where(u=>u.Effective))
            {
                if (u.CavalryState!=CavalryState.Pursuit) continue;
                Assert.Equal(CombatState.Pursuit,u.CombatState);
                pursuing++;
            }
        }
        Assert.NotNull(b.Result);
        Assert.True(pursuing>20);
        Assert.True(b.Metrics.PursuitExchanges>0);
    }

    [Fact]
    public void DisengageWalksBackIntoRanksWhileTheDefenderStays()
    {
        var b=CombatScenarios.Get("line-test:cavalry:0:100:cavalry").Create();
        b.Issue(new(0,new(OrderKind.Attack,TargetId:1)));
        while(b.Tick<175 && b.Result==null) b.Step();
        var u=b.Unit(0)!;
        Assert.True(u.DispersedRiders);
        var goal=new Vec2(130,200);
        b.Issue(new(0,new(OrderKind.Disengage,goal)));
        bool returning=false;
        while(b.Tick<800 && b.Result==null)
        {
            b.Step();
            var states=b.MeleeActivity(0);
            Assert.DoesNotContain((byte)FighterActivity.Fighting,states);
            returning |= states.Contains((byte)FighterActivity.Reforming);
            if ((u.Position-goal).Length<1 && u.Companies!.All(c=>c.Formed || c.Strength==0)) break;
        }
        Assert.True(returning);
        Assert.True((u.Position-goal).Length<1,$"{b.Tick} {u.Position} {b.March(0)!.State}");
        Assert.False(u.DispersedRiders);
        Assert.All(u.Companies!,c=>Assert.True(c.Formed || c.Strength==0));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ScatteredRidersReformAfterTheFight(bool disengage)
    {
        var setup=Scenario();
        var reserve=Horse(4,1,1000,700,0) with {Order=new(OrderKind.Hold)};
        // Exercise return orders with real casualties but no forced rout.
        var b=(setup with {MoraleEnabled=false,Units=[..setup.Units,reserve]}).Create();
        while (b.Tick<250) b.Step();
        var u=b.Unit(0)!;
        var march=b.March(0)!;
        Assert.True(u.DispersedRiders);
        var survivors=Enumerable.Range(0,march.Count).ToDictionary(march.IdentityAt,march.CompanyAt);
        if (disengage) b.Issue(new(0,new(OrderKind.Disengage,new(210,400))));
        // The extra regiment keeps victory from interrupting the return march.
        b.Unit(1)!.Withdrawn=true;
        b.Unit(3)!.Withdrawn=true;
        b.Unit(2)!.Withdrawn=true;
        bool reformed=false;
        for (int t=0;t<500 && b.Result==null;t++)
        {
            b.Step();
            if (u.DispersedRiders || u.Companies!.Any(c=>c.Strength>0 && !c.Formed)) continue;
            reformed=true;
            break;
        }
        Assert.True(reformed,$"{b.Tick} {march.State} {u.Position}");
        for(int i=0;i<march.Count;i++) Assert.Equal(survivors[march.IdentityAt(i)],march.CompanyAt(i));
    }
}
