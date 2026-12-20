using Quiberon.Simulation;
using Xunit;

public class CompanyFireMarchTests
{
    private static BattleSimulation Field(double distance = 130, double offset = 0, bool trial = true)
    {
        var b = new ScenarioDefinition {
            Width=900, Height=600, CombatEnabled=true, FlexibleCustomMovement=true,
            BattalionCompanies=true, IndependentCompanies=trial,
            Units=[
                new(){Id=0, Position=new(200,300), Formation=Formation.Line},
                new(){Id=1, Army=1, Position=new(200+distance,300+offset), Facing=Math.PI,
                    Formation=Formation.Line, Order=new(OrderKind.Hold,Facing:Math.PI)}
            ]
        }.Create();
        b.Unit(1)!.HoldFire = true;
        b.Issue(new(0, new(OrderKind.Move, new(270,300)), AdvanceByFire:true));
        return b;
    }

    [Fact]
    public void LoadedCompaniesStopWhileOthersReloadThenResumeAndRepeat()
    {
        var b = Field();
        var u = b.Unit(0)!;
        var a = u.Companies![0];
        var d = u.Companies![3];
        d.ReloadLeft = 4;
        b.Step();
        double x = a.Position.X, y = d.Position.X;
        for (int i=0;i<9;i++) b.Step();
        Assert.Equal(0,u.ShotsFired);
        Assert.Equal(x,a.Position.X,6);
        Assert.True(d.Position.X > y);
        Assert.Equal(4-.1-9*.065,d.ReloadLeft,5);
        b.Step();
        Assert.True(a.LastShots>0);
        Assert.Equal(0,d.LastShots);
        double reload = a.ReloadLeft;
        b.Step();
        Assert.True(a.Position.X>x);
        Assert.True(a.ReloadLeft<reload);
        int first = a.LastFireTick;
        for (int i=0;i<300;i++) b.Step();
        Assert.True(a.LastFireTick>first);
        Assert.True(d.LastFireTick>first);
        Assert.NotEqual(a.LastFireTick,d.LastFireTick);
        Assert.Equal(new Vec2(270,300),u.Order.Destination);
        for (int i=0;i<800;i++) b.Step();
        Assert.InRange(u.Position.X,269,271);
        Assert.All(u.Companies,c=>Assert.True(c.Formed));
    }

    [Fact]
    public void OffsetOpponentCreatesIndependentHaltsWithoutArtificialOffsets()
    {
        var b = Field(153,80);
        for (int i=0;i<15;i++) b.Step();
        var companies = b.Unit(0)!.Companies!;
        Assert.Contains(companies,c=>c.LastShots>0);
        Assert.Contains(companies,c=>c.LastShots==0 && c.Position.X>201);
    }

    [Fact]
    public void HoldFireReleasesAimAndKeepRanksReplacesFireMarch()
    {
        var b=Field();
        var u=b.Unit(0)!;
        for (int i=0;i<4;i++) b.Step();
        Assert.Contains(u.Companies!,c=>c.AimTicks>0);
        var x=u.Position.X;
        b.Issue(new(0,new(OrderKind.HoldFire)));
        for(int i=0;i<20;i++) b.Step();
        Assert.True(u.Position.X>x+1);
        Assert.Equal(0,u.ShotsFired);
        b.Issue(new(0,AdvanceInFormation:true));
        b.Step();
        Assert.False(u.AdvanceByFire);
        Assert.True(u.AdvanceInFormation);
        b.Issue(new(0,AdvanceByFire:true));
        b.Step();
        Assert.False(u.AdvanceInFormation);
        Assert.True(b.Snapshot().Units[0].AdvanceByFire);
        b.Issue(new(0,Formation:Formation.Column));
        b.Step();
        Assert.False(u.AdvanceByFire);
    }

    [Fact]
    public void TrialRequiredAndNoPauseOutsideRange()
    {
        var control=Field(trial:false);
        control.Step();
        Assert.False(control.Unit(0)!.AdvanceByFire);
        var b=Field(400);
        for(int i=0;i<100;i++) b.Step();
        Assert.True(b.Unit(0)!.Position.X>208);
        Assert.All(b.Unit(0)!.Companies!,c=>Assert.Equal(0,c.AimTicks));
    }
}
