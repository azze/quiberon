using Quiberon.Simulation;
using Xunit;

public class BreakthroughTests
{
    private static BattleSimulation Charge(string attacker,int angle,string opponent="depleted")
    {
        var setup=CombatScenarios.Get($"line-test:{attacker}:{angle}:100:{opponent}");
        var b=(setup with { Seed=17 }).Create();
        b.Issue(new(0,new(attacker=="infantry" ? OrderKind.Charge : OrderKind.Attack,TargetId:1)));
        return b;
    }

    [Theory]
    [InlineData("cavalry",180)]
    [InlineData("infantry",0)]
    public void FilesCrossTheOccupiedFrontAndReengage(string type,int angle)
    {
        var b=Charge(type,angle);
        var red=b.Unit(1)!;
        Assert.Equal(144,red.Strength);
        var files=b.March(0)!;
        while (b.Tick<500 && b.Metrics.ChargeImpacts==0) b.Step();
        Assert.Equal(1,b.Metrics.ChargeImpacts);
        double line=red.Position.X;
        var seen=new HashSet<int>();
        var returnAttacks=new HashSet<int>();
        for (int tick=0;tick<150 && red.Effective;tick++)
        {
            b.Step();
            if (!red.Effective) break;
            for (int i=0;i<files.Count;i++)
            {
                var point=files.PositionAt(i);
                if (Math.Abs(point.Y-200)>29) continue; // Exclude the two ends of the line.
                if (point.X>line+2.5) seen.Add(files.IdentityAt(i));
                if (point.X>line && seen.Contains(files.IdentityAt(i)) && files.AttackingAt(i,b.Tick-1))
                    returnAttacks.Add(files.IdentityAt(i));
            }
        }
        Assert.True(seen.Count>=3);
        Assert.NotEmpty(returnAttacks);
        Assert.InRange(b.Metrics.FilesThrough,3,files.Count);
        Assert.Equal(1,b.Metrics.LinesPierced);
        var pierced=Assert.Single(b.Events,e=>e.Kind=="line_pierced");
        Assert.True(pierced.Position.X>line+2.5);
        Assert.Equal(0,pierced.Losses);
        Assert.Equal(1,b.Metrics.ChargeImpacts);
        Assert.Equal(b.Metrics.ImpactCasualties+b.Metrics.ExchangeLosses,b.Metrics.Casualties);
        Assert.Equal((double)b.Metrics.FilesThrough,BattleReport.Capture(b).Metrics["filesThrough"]);
    }

    [Theory]
    [InlineData(0,"depleted")]
    [InlineData(180,"square")]
    [InlineData(180,"column")]
    [InlineData(90,"depleted")]
    public void RecoilOtherFormationsAndEndRunsDoNotCountAsPenetration(int angle,string opponent)
    {
        var b=Charge("cavalry",angle,opponent);
        while (b.Tick<230 && b.Result==null) b.Step();
        Assert.Equal(1,b.Metrics.ChargeImpacts);
        if (angle==0) Assert.Equal(1,b.Metrics.FailedCharges);
        Assert.Equal(0,b.Metrics.FilesThrough);
        Assert.DoesNotContain(b.Events,e=>e.Kind=="line_pierced");
    }

    [Theory]
    [InlineData("infantry",0)]
    [InlineData("infantry",180)]
    [InlineData("cavalry",180)]
    public void AttackersStayBeyondTheLineAndSpreadOutUntilRecalled(string type,int angle)
    {
        var b=Charge(type,angle);
        var files=b.March(0)!;
        while (b.Tick<500 && b.Metrics.ChargeImpacts==0) b.Step();
        double line=b.Unit(1)!.Position.X;
        var exits=new Dictionary<int,double>();
        var engaged=new HashSet<int>();
        var spread=new HashSet<int>();
        for (int tick=0;tick<110 && b.Result==null;tick++)
        {
            b.Step();
            for (int i=0;i<files.Count;i++)
            {
                if (!files.PassedLineAt(i)) continue;
                int id=files.IdentityAt(i);
                var p=files.PositionAt(i);
                exits.TryAdd(id,p.Y);
                Assert.True(p.X>=line,"A file went back through the gap during the assault.");
                if (p.X<line+1 || !files.AttackingAt(i,b.Tick-1)) continue;
                engaged.Add(id);
                if (Math.Abs(p.Y-exits[id])>=1) spread.Add(id);
            }
        }
        Assert.True(engaged.Count>=5);
        Assert.True(spread.Count>=2);
        Assert.Null(b.Result);
        b.Issue(new(0,new(OrderKind.Move,new Vec2(170,200))));
        b.Step();
        Assert.Equal(OrderKind.Move,b.Unit(0)!.Order.Kind);
        Assert.DoesNotContain(Enumerable.Range(0,files.Count),files.PassedLineAt);
    }

    [Fact]
    public void NewOrderStopsCommittedFiles()
    {
        var b=Charge("cavalry",180);
        while (b.Tick<150 && b.Metrics.PassageAttempts==0) b.Step();
        Assert.True(b.Metrics.PassageAttempts>0);
        long attempts=b.Metrics.PassageAttempts;
        b.Issue(new(0,new(OrderKind.Move,new Vec2(170,200))));
        for (int i=0;i<60;i++) b.Step();
        Assert.Equal(OrderKind.Move,b.Unit(0)!.Order.Kind);
        Assert.Equal(attempts,b.Metrics.PassageAttempts);
        Assert.Equal(0,b.Metrics.FilesThrough);
    }

    [Fact]
    public void HoleInOneRankStillHasDefendersBehindIt()
    {
        var setup=CombatScenarios.Get("line-test:cavalry:180:100");
        var b=(setup with {RandomDraws=Enumerable.Repeat(.99,30000).ToArray()}).Create();
        var red=b.Unit(1)!;
        var defence=b.March(1)!;
        var gap=defence.Snapshot().Where(s=>Math.Abs(s.Position.Y-200)<6 && s.Position.X<350).ToArray();
        Assert.NotEmpty(gap);
        foreach (var s in gap) Assert.True(defence.RemoveSoldier(s.Identity));
        red.Strength-=gap.Length;
        defence.UpdateSharedExtent();
        b.Issue(new(0,new(OrderKind.Attack,TargetId:1)));
        while (b.Tick<160 && b.Result==null) b.Step();
        Assert.Equal(1,b.Metrics.ChargeImpacts);
        Assert.Equal(0,b.Metrics.FilesThrough);
    }

    [Fact]
    public void CasualtiesCanOpenANewLaneAfterImpact()
    {
        var s=CombatScenarios.Get("line-test:cavalry:180:100");
        var b=(s with {RandomDraws=Enumerable.Repeat(.99,30000).ToArray()}).Create();
        b.Issue(new(0,new(OrderKind.Attack,TargetId:1)));
        while (b.Tick<160 && b.Metrics.ChargeImpacts==0) b.Step();
        Assert.Equal(1,b.Metrics.ChargeImpacts);
        for (int i=0;i<5;i++) b.Step();
        Assert.Equal(0,b.Metrics.PassageAttempts);
        var defence=b.March(1)!;
        var casualties=defence.Snapshot().Where(s=>Math.Abs(s.Position.Y-200)<6).ToArray();
        foreach (var s1 in casualties) Assert.True(defence.RemoveSoldier(s1.Identity));
        b.Unit(1)!.Strength-=casualties.Length;
        defence.UpdateSharedExtent();
        for (int i=0;i<4;i++) b.Step();
        Assert.Equal(0,b.Metrics.PassageAttempts);
        for (int i=0;i<70;i++) b.Step();
        Assert.True(b.Metrics.FilesThrough>0);
        Assert.Equal(1,b.Metrics.ChargeImpacts);
        Assert.Equal(0,b.Metrics.Casualties);
    }

    [Fact]
    public void RidersPiercingTheLineCannotPassThroughBuildings()
    {
        var s=CombatScenarios.Get("line-test:cavalry:180:100:depleted");
        var map=new EnvironmentDefinition(Buildings:
            [new("north",new(355.2,175),0,50,2,4,3),new("south",new(355.2,225),0,50,2,4,3)]);
        var b=(s with {Terrain=new([],[],map)}).Create();
        b.Issue(new(0,new(OrderKind.Attack,TargetId:1)));
        // The wall starts 4.2 m behind the centre. There is room to cross
        // the two ranks, but no file can finish a longer run through the wall.
        var blue=b.March(0)!;
        for (int i=0;i<180 && b.Result==null;i++)
        {
            b.Step();
            for (int j=0;j<blue.Count;j++)
                Assert.True(blue.PositionAt(j).X<354.2);
        }
        Assert.Equal(1,b.Metrics.ChargeImpacts);
        Assert.True(b.Metrics.FilesThrough>0);
    }
}
