using Quiberon.Simulation;
using Xunit;

public class MountedClosingTests
{
    [Theory]
    [InlineData(90, 38)] // The loose flank can have over six metres of empty ground.
    [InlineData(90, 96)]
    [InlineData(20, 38)]
    [InlineData(0, 38)]
    public void TiredRidersReachARiflemanBeforeSwitchingToMelee(int angle,int strength)
    {
        var setup=CombatScenarios.Get($"line-test:commonwealth_national_cavalry:{angle}:60");
        setup.Units[0]=setup.Units[0] with { Strength=strength, Fatigue=87.5, Cohesion=37.5 };
        setup.Units[1]=setup.Units[1] with { Archetype="revolutionary_rifles", Formation=Formation.Skirmish };
        var b=(setup with { Seed=17, MoraleEnabled=false }).Create();
        b.Issue(new(0,new(OrderKind.Attack,TargetId:1)));
        while (b.Tick<150 && b.Unit(0)!.CavalryState!=CavalryState.Melee) b.Step();

        Assert.Equal(CavalryState.Melee,b.Unit(0)!.CavalryState);
        var riflemen=b.March(1)!.Snapshot();
        Assert.Contains(b.March(0)!.Snapshot(),r=>riflemen.Any(f=>(r.Position-f.Position).Length<=2.4));
        Assert.Equal(0,b.Metrics.ChargeStarts);
        Assert.Equal(0,b.Metrics.ChargeImpacts);
    }

    private static BattleSimulation Charge(string target, Formation formation, int seed=17)
    {
        var setup=CombatScenarios.Get("line-test:commonwealth_uhlans:180:100");
        setup.Units[1]=setup.Units[1] with { Archetype=target, Formation=formation };
        // Isolate normal closing from the separate pursuit controller.
        var b=(setup with { Seed=seed, MoraleEnabled=false }).Create();
        b.Issue(new(0,new(OrderKind.Attack,TargetId:1)));
        return b;
    }

    [Theory]
    [InlineData("austrian_girardoni_jagers",Formation.Skirmish)]
    [InlineData("infantry",Formation.Line)]
    [InlineData("infantry",Formation.Square)]
    [InlineData("infantry",Formation.Column)]
    [InlineData("cavalry",Formation.Line)]
    [InlineData("hanover_rocket_artillery",Formation.Line)]
    public void NoImpactBeforeReachingAnActualModel(string target,Formation formation)
    {
        var b=Charge(target,formation);
        var riders=b.March(0)!;
        var enemy=b.March(1)!;
        // Hold positions include any models removed in the first impact.
        var posts=enemy.BatteryCrew()??enemy.Snapshot();
        double reach=target=="cavalry" ? 3 : 2.4;
        while (b.Tick<160 && b.Metrics.ChargeImpacts==0)
        {
            b.Step();
            if (b.Metrics.ChargeImpacts==0) Assert.NotEqual(CavalryState.Melee,b.Unit(0)!.CavalryState);
        }
        Assert.Equal(1,b.Metrics.ChargeImpacts);
        Assert.Contains(riders.Snapshot(),r=>posts.Any(p=>(p.Position-r.Position).Length<=reach));
    }

    [Fact]
    public void LooseScreenAllowsFollowingFilesToKeepSpeedWithoutRepeatedImpacts()
    {
        var b=Charge("austrian_girardoni_jagers",Formation.Skirmish);
        var riders=b.March(0)!;
        while (b.Tick<160 && b.Metrics.ChargeImpacts==0) b.Step();
        Assert.Equal(1,b.Metrics.ChargeImpacts);
        var initial=riders.Snapshot();
        var rolls=new HashSet<int>();
        int following=0;
        for (int step=0;step<40;step++)
        {
            var rows=b.InspectFighters(0);
            foreach (var row in rows)
                if (row.LastAttack is { Kind:"Charge impact" } a && a.Tick==b.Tick-1)
                    Assert.True(rolls.Add(row.Identity));
            if (step==1)
            {
                var after=riders.Snapshot();
                for (int i=0;i<initial.Length;i++)
                {
                    if (rows[i].Speed<8) continue;
                    // The rear rank advances into ground its leader vacated.
                    if (initial.Any(p=>p.Position.X>initial[i].Position.X &&
                        (p.Position-after[i].Position).Length<2.1 &&
                        (after[p.Identity].Position-after[i].Position).Length>=1.35)) following++;
                }
            }
            b.Step();
        }
        Assert.True(following>=5,$"Only {following} following riders kept pace");
        Assert.NotEmpty(rolls);
        Assert.Equal(1,b.Metrics.ChargeImpacts);
    }

    [Theory]
    [InlineData(17)]
    [InlineData(42)]
    public void RidersCatchSkirmishersWhoMoveAwayDuringTheFight(int seed)
    {
        var b=Charge("austrian_girardoni_jagers",Formation.Skirmish,seed);
        while (b.Tick<160 && b.Metrics.ChargeImpacts==0) b.Step();
        Assert.Equal(1,b.Metrics.ChargeImpacts);
        for (int i=0;i<50;i++) b.Step();
        double start=b.Unit(1)!.Position.X;
        b.Issue(new(1,new(OrderKind.Move,new(545,200))));
        var riders=b.March(0)!;
        var closing=new HashSet<int>();
        var attackers=new HashSet<int>();
        for (int tick=0;tick<70;tick++)
        {
            var before=riders.Snapshot().ToDictionary(s=>s.Identity,s=>s.Position);
            var foes=b.March(1)!.Snapshot();
            b.Step();
            Assert.NotEqual(CavalryState.Pursuit,b.Unit(0)!.CavalryState);
            foreach (var row in b.InspectFighters(0))
            {
                if (row.Speed>2.81 && row.Model>=0 && foes.Any(p=>(p.Position-before[row.Identity]).Length<=6))
                    closing.Add(row.Identity);
                if (row.Activity==FighterActivity.Fighting && closing.Contains(row.Identity))
                    attackers.Add(row.Identity);
            }
        }
        Assert.True(b.Unit(1)!.Position.X>start+15);
        Assert.True(attackers.Count>=10,$"Only {attackers.Count} riders could close and fight");
        Assert.Equal(1,b.Metrics.ChargeImpacts);
    }
}
