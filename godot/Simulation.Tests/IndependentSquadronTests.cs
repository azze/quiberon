using Quiberon.Simulation;
using Xunit;

public class IndependentSquadronTests
{
    static BattleSimulation Field(string id, Formation formation = Formation.Line, bool trial = true,
        double distance = 130, EnvironmentDefinition? environment = null, double offset = 0)
    {
        var b = new ScenarioDefinition {
            Width=900, Height=600, CombatEnabled=true, SpecialistsEnabled=true, CavalryEnabled=true, MoraleEnabled=true,
            BattalionCompanies=true, IndependentCompanies=trial, FlexibleCustomMovement=true,
            Terrain=new([],[],environment),
            Units=[
                new(){Id=0, Archetype=id, Position=new(200,300), Formation=formation},
                new(){Id=1, Army=1, Position=new(200+distance,300+offset), Facing=Math.PI,
                    Formation=Formation.Line, Order=new(OrderKind.Hold,Facing:Math.PI)}
            ]
        }.Create();
        b.Unit(1)!.HoldFire=true;
        return b;
    }

    [Theory]
    [InlineData("royal_grenadiers")]
    [InlineData("prussian_grenadiers")]
    [InlineData("russian_grenadiers")]
    public void GrenadierCompaniesFireOnTheMarchAndCloseSquare(string id)
    {
        var b=Field(id);
        var u=b.Unit(0)!;
        Assert.All(u.Companies!,c=>Assert.Equal(50,c.Strength));
        b.Issue(new(0,new(OrderKind.Move,new(265,300)),AdvanceByFire:true));
        for (int i=0;i<15;i++) b.Step();
        Assert.True(u.AdvanceByFire);
        Assert.All(u.Companies!,c=>Assert.Equal(25,c.LastShots));
        var square=Field(id,Formation.Square);
        square.Step();
        Assert.True(square.Unit(0)!.SquareIntact);
        Assert.Single(square.Unit(0)!.Companies!,c=>c.LastShots>0);
        Assert.Null(Field(id,trial:false).Unit(0)!.Companies);
    }

    [Theory]
    [InlineData("cavalry",24)]
    [InlineData("commonwealth_uhlans",20)]
    [InlineData("commonwealth_national_cavalry",25)]
    [InlineData("prussian_cuirassiers",25)]
    [InlineData("russian_cossacks",20)]
    public void SquadronsKeepMembershipAndCannotUseFireMarch(string id,int size)
    {
        var b=Field(id,distance:520);
        var u=b.Unit(0)!;
        Assert.Equal(4,u.Companies!.Length);
        Assert.All(u.Companies!,c=>Assert.Equal(size,c.Strength));
        b.Issue(new(0,AdvanceByFire:true));
        b.Step();
        Assert.False(u.AdvanceByFire);
        Assert.False(b.Snapshot().Units[0].AdvanceByFire);
        b.March(0)!.CompanyLosses(2,3);
        u.Strength-=3;
        foreach(var formation in new[]{Formation.Column,Formation.Line})
        {
            b.Issue(new(0,Formation:formation));
            for(int i=0;i<650;i++) b.Step();
            Assert.Equal(formation,u.Formation);
            Assert.Equal(new[]{size,size,size-3,size},u.Companies!.Select(c=>c.Strength));
        }
        Assert.All(u.Companies!,c=>Assert.True(c.Formed));
        Assert.Equal(0,u.ShotsFired);
        Assert.Null(Field(id,trial:false).Unit(0)!.Companies);
    }

    [Theory]
    [InlineData("cavalry")]
    [InlineData("prussian_cuirassiers")]
    [InlineData("prussian_grenadiers")]
    public void SplitAroundHouseAndRejoin(string id)
    {
        var b=Field(id,distance:540,environment:new(Buildings:[new("farm",new(290,300),0,16,16,4,3)]));
        var u=b.Unit(0)!;
        foreach(var goal in new[]{new Vec2(290,300),new Vec2(420,300)})
        {
            Assert.Equal(goal,b.PreviewFlexibleMarch(0,goal,0)!.Position);
            b.Issue(new(0,new(OrderKind.Move,goal,0)));
            b.Step();
            for(int i=0;i<1500 && b.March(0)!.State!="arrived";i++) b.Step();
            Assert.Equal("arrived",b.March(0)!.State);
            Assert.All(u.Companies!,c=>Assert.True(c.Formed && b.Terrain.Environment.Passable(c.Rect,u.Archetype.Category)));
            Assert.Equal(goal.X==290,!b.Terrain.Environment.Passable(u.Rect,u.Archetype.Category));
        }
    }

    [Fact]
    public void SquadronsRespectNamedBridge()
    {
        var b=Field("cavalry",distance:540,environment:new(
            Rivers:[new("river","River",[new(400,0),new(400,600)],42)],
            Crossings:[new("bridge","river",new(400,300),0,65,16)]));
        var seen=new HashSet<int>();
        b.Issue(new(0,new(OrderKind.Move,new(540,300),0,ViaCrossing:"bridge")));
        for(int i=0;i<2000;i++)
        {
            b.Step();
            foreach(var c in b.Unit(0)!.Companies!)
                if(c.OnCrossing>0) { Assert.Equal("bridge",c.CrossingId); seen.Add(c.Index); }
            if(b.March(0)!.State=="arrived")break;
        }
        Assert.Equal(4,seen.Count);
        Assert.Equal("arrived",b.March(0)!.State);
    }

    [Fact]
    public void FlankContactCommitsOnlyTheEngagedSquadron()
    {
        var b=Field("cavalry",distance:3,offset:-76);
        var u=b.Unit(0)!;
        b.Step();
        Assert.Equal(1,u.Companies![0].MeleeTargetId);
        Assert.All(u.Companies.Skip(1),c=>Assert.Null(c.MeleeTargetId));
        Assert.InRange(b.Combat.FrontShare(u,1),.2,.25);
        for(int i=0;i<130;i++) b.Step();
        Assert.True(u.Companies[0].Strength<24);
        Assert.All(u.Companies.Skip(1),c=>Assert.Equal(24,c.Strength));
    }

    [Fact]
    public void OneChargePerRegiment()
    {
        var b=Field("cavalry",distance:95);
        b.Issue(new(0,new(OrderKind.Charge,TargetId:1)));
        for(int i=0;i<350 && b.Metrics.ChargeImpacts==0;i++) b.Step();
        Assert.Equal(1,b.Metrics.ChargeImpacts);
        for(int i=0;i<20;i++) b.Step();
        Assert.Equal(1,b.Metrics.ChargeImpacts);
    }
}
