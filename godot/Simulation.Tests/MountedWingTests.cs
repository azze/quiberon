using Quiberon.Simulation;
using Xunit;

public class MountedWingTests
{
    private static ScenarioDefinition Field()
    {
        var s=CombatScenarios.Get("line-test:commonwealth_national_cavalry:0:100");
        s.Units[1]=s.Units[1] with {Archetype="hanover_rocket_artillery"};
        return s with {Seed=17,MoraleEnabled=false};
    }

    private static BattleSimulation Charge(ScenarioDefinition scenario,bool moving=false)
    {
        var b=scenario.Create();
        b.Issue(new(0,new(OrderKind.Attack,TargetId:1)));
        while (b.Tick<180 && b.Metrics.ChargeImpacts==0 && b.Result==null)
        {
            if (moving && b.Tick==85) b.Issue(new(1,new(OrderKind.Move,new(548,200))));
            b.Step();
        }
        Assert.Equal(1,b.Metrics.ChargeImpacts);
        b.Step();
        return b;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BothWingsGetOpeningsAndFightWithoutFreshImpact(bool moving)
    {
        var b=Charge(Field(),moving);
        var riders=b.March(0)!;
        var crew=b.March(1)!;
        double start=b.Unit(1)!.Position.X;
        var assigned=new HashSet<int>();
        var engaged=new HashSet<int>();
        var wrapped=new HashSet<int>();
        var rear=new HashSet<int>();
        for (int tick=0;tick<150;tick++)
        {
            var rows=b.InspectFighters(0);
            double back=crew.BatteryCrew()!.Max(p=>p.Position.X);
            for (int i=0;i<rows.Length;i++)
            {
                var row=rows[i];
                if (row.Company is not (0 or 3)) continue;
                if (riders.WrappingAt(i))
                {
                    wrapped.Add(row.Identity);
                    if (tick<10 && row.Regiment==1) assigned.Add(row.Company.Value);
                }
                if (!wrapped.Contains(row.Identity)) continue;
                Assert.False(row.LastAttack is {Kind:"Charge impact"});
                if (row.Activity!=FighterActivity.Fighting || row.Regiment!=1) continue;
                engaged.Add(row.Company.Value);
                if (riders.PositionAt(i).X>back) rear.Add(row.Company.Value);
            }
            b.Step();
        }
        Assert.Equal(2,assigned.Count);
        Assert.Equal(2,engaged.Count);
        if (moving) Assert.True(b.Unit(1)!.Position.X>start+10);
        else Assert.Equal(2,rear.Count);
        Assert.Equal(1,b.Metrics.ChargeImpacts);
    }

    [Fact]
    public void AWallDeniesOnlyTheObstructedApproach()
    {
        var barn=new BuildingDefinition("barn",new(352,170),0,24,10,5,3);
        var rect=new OrientedRect(barn.Position,barn.Facing,barn.Width,barn.Length);
        var b=Charge(Field() with {Terrain=new([],[],new(Buildings:[barn]))});
        var riders=b.March(0)!;
        int clear=0;
        for (int i=0;i<riders.Count;i++)
        {
            if (!riders.WrappingAt(i)) continue;
            if (riders.PositionAt(i).Y>200) clear++;
            else Assert.True(riders.PositionAt(i).Y>=180);
        }
        Assert.True(clear>0);
        for (int tick=0;tick<130;tick++)
        {
            b.Step();
            for (int i=0;i<riders.Count;i++) Assert.False(rect.Contains(riders.PositionAt(i)));
        }
    }

    [Fact]
    public void AReserveInterceptsTheLocalWingWithoutRedirectingTheOrder()
    {
        var s=Field();
        var b=Charge(s with {Units=[..s.Units,new(){Id=2,Army=1,Archetype="artillery",
            Position=new(363,175),Formation=Formation.Line,Facing=Math.PI,
            Order=new(OrderKind.Hold,Facing:Math.PI),HoldFire=true}]});
        var riders=b.March(0)!;
        var flank=new HashSet<int>();
        for (int i=0;i<riders.Count;i++)
            if (riders.WrappingAt(i) && riders.PositionAt(i).Y<200) flank.Add(riders.IdentityAt(i));
        bool screened=false, opposite=false;
        for (int tick=0;tick<150;tick++)
        {
            b.Step();
            var rows=b.InspectFighters(0);
            for (int i=0;i<rows.Length;i++)
            {
                var row=rows[i];
                if (row.Activity!=FighterActivity.Fighting) continue;
                if (row.Regiment==2 && flank.Contains(row.Identity) && !riders.WrappingAt(i)) screened=true;
                if (row.Regiment==1 && riders.WrappingAt(i) && riders.PositionAt(i).Y>200) opposite=true;
            }
        }
        Assert.True(screened);
        Assert.True(opposite);
        Assert.Equal(1,b.Unit(0)!.Order.TargetId);
        Assert.Equal(1,b.Metrics.ChargeImpacts);
    }

    [Fact]
    public void LateBreakHandsTheEncirclementOverToPursuitInAnyDirection()
    {
        var s=CombatScenarios.Get("line-test:commonwealth_national_cavalry:90:100");
        s.Units[1]=s.Units[1] with {Archetype="artillery"};
        var b=Charge(s with {Seed=17,RandomDraws=Enumerable.Repeat(.99,50000).ToArray(),
            Units=[..s.Units,new() {Id=2,Army=1,Archetype="infantry",Position=new(490,90),
                Order=new(OrderKind.Hold),HoldFire=true}]});
        var riders=b.March(0)!;
        var guns=b.Unit(1)!;
        for (int i=1;i<160;i++) b.Step();
        Assert.Contains(Enumerable.Range(0,riders.Count),riders.WrappingAt);
        var start=guns.Position;
        guns.Morale=0;
        guns.State=MoraleState.Routing;
        int contact=0;
        for (int tick=0;tick<220 && b.Result==null;tick++)
        {
            b.Step();
            Assert.DoesNotContain(Enumerable.Range(0,riders.Count),riders.WrappingAt);
            if (tick>=150 && Enumerable.Range(0,riders.Count).Count(i=>riders.AttackingAt(i,b.Tick-1))>=5)
                contact++;
        }
        Assert.True((guns.Position-start).Length>10);
        Assert.True(contact>=35);
        Assert.Equal(1,b.Metrics.ChargeImpacts);
    }

    [Fact]
    public void DisengagingCancelsTheFlankPlan()
    {
        var b=Charge(Field());
        var riders=b.March(0)!;
        Assert.Contains(b.InspectFighters(0),r=>r.Motion=="Rounding flank");
        b.Issue(new(0,new(OrderKind.Disengage,new(130,200))));
        for (int t=0;t<45;t++)
        {
            b.Step();
            Assert.DoesNotContain(Enumerable.Range(0,riders.Count),riders.WrappingAt);
        }
        Assert.Equal(1,b.Metrics.ChargeImpacts);
    }
}
