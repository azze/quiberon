using Quiberon.Simulation;
using Xunit;

public class CompanySquareTests
{
    static ScenarioDefinition Surrounded() => new()
    {
        Width=800, Height=600, CombatEnabled=true, CavalryEnabled=true,
        FlexibleCustomMovement=true, BattalionCompanies=true, IndependentCompanies=true,
        Units=[
            new(){Id=0,Position=new(400,300),Formation=Formation.Square,Order=new(OrderKind.Hold)},
            new(){Id=1,Army=1,Position=new(520,300),Facing=Math.PI},
            new(){Id=2,Army=1,Position=new(400,420),Facing=-Math.PI/2},
            new(){Id=3,Army=1,Position=new(280,300)},
            new(){Id=4,Army=1,Position=new(400,180),Facing=Math.PI/2}
        ]
    };

    static BattleSimulation Field(ScenarioDefinition scenario)
    {
        var b=scenario.Create();
        foreach(var enemy in b.Units.Where(u=>u.Army==1))enemy.HoldFire=true;
        return b;
    }

    [Fact]
    public void FourOutwardFacesFireAndReloadIndependently()
    {
        var b=Field(Surrounded());
        var u=b.Unit(0)!;
        var faces=u.Companies!;
        faces[1].ReloadLeft=1;
        b.Step();
        Assert.True(u.SquareIntact);
        Assert.Equal(60,u.LastVolleyShots);
        Assert.Equal(0,faces[1].LastShots);
        for(int i=0;i<12;i++)b.Step();
        Assert.Equal(20,u.LastVolleyShots);
        Assert.Null(u.LastVolleyRank);
        Assert.Equal(2,u.ShotsFired);
        foreach(var c in faces)
        {
            Assert.True(c.ClosedFace);
            Assert.Equal(20,c.LastShots);
            Assert.Equal(c.Index+1,c.TargetId);
            Assert.InRange(c.LastFireTick,c.Index==1?9:0,c.Index==1?11:0);
            Assert.True(c.ReloadLeft>0);
        }
        Assert.Equal(0,u.Facing);
    }

    [Fact]
    public void RearAttackOrderDoesNotRotateSquareOrSpendOtherLoads()
    {
        var b=Field(Surrounded());
        var u=b.Unit(0)!;
        var before=b.March(0)!.Snapshot();
        b.Issue(new(0,new(OrderKind.Attack,TargetId:3)));
        for(int i=0;i<30;i++)b.Step();
        Assert.Equal(20,u.LastVolleyShots);
        Assert.Equal(3,u.Companies![2].TargetId);
        Assert.All(u.Companies!.Where(c=>c.Index!=2),c=>Assert.Equal(0,c.ReloadLeft));
        Assert.Equal(before,b.March(0)!.Snapshot());
    }

    [Fact]
    public void PerimeterNeedsAllFourFacesAndStillDependsOnCohesion()
    {
        var b=Field(Surrounded());
        var u=b.Unit(0)!;
        b.Step();
        var rear=b.Unit(3)!;
        foreach(var enemy in b.Units.Skip(1))
        {
            Assert.True(CavalrySystem.Readiness(enemy,u)>.9);
            Assert.Equal(1,b.Combat.CalculateMelee(enemy,u).Flank);
        }
        u.Cohesion=40;
        Assert.Equal(0,CavalrySystem.Readiness(rear,u));
        u.Cohesion=100;
        b.March(0)!.CompanyLosses(2,60);
        u.Strength-=60;
        Assert.False(u.SquareIntact);
        Assert.Equal(0,CavalrySystem.Readiness(rear,u));
        Assert.True(b.Combat.CalculateMelee(rear,u).Flank>1);
        Assert.False(b.Combat.CanFire(u,rear));
        Assert.True(b.Combat.CanFire(u,b.Unit(1)!));
    }

    [Fact]
    public void SquareMustReformAfterMarchAndKeepsItsLoadsInColumn()
    {
        var b=Field(Surrounded());
        var u=b.Unit(0)!;
        u.HoldFire=true;
        b.Issue(new(0,new(OrderKind.Move,new(420,300),Math.PI/4)));
        for(int i=0;i<50;i++)b.Step();
        Assert.False(u.SquareIntact);
        for(int i=0;i<1200 && b.March(0)!.State!="arrived";i++)b.Step();
        Assert.Equal("arrived",b.March(0)!.State);
        Assert.True(u.SquareIntact);
        u.Companies![3].ReloadLeft=20;
        b.Issue(new(0,Formation:Formation.Column));
        for(int i=0;i<80;i++)b.Step();
        Assert.False(u.SquareIntact);
        Assert.Equal(Formation.Column,u.Formation);
        Assert.Null(b.Snapshot().Units[0].Companies);
        Assert.True(u.ReloadLeft>11);
    }

    [Theory]
    [InlineData(Formation.Line)]
    [InlineData(Formation.Column)]
    public void FormingSquareRequiresActualArrival(Formation from)
    {
        var scenario=Surrounded();
        scenario.Units[0]=scenario.Units[0] with {Formation=from};
        var b=Field(scenario);
        var u=b.Unit(0)!;
        u.HoldFire=true;
        b.Issue(new(0,Formation:Formation.Square));
        b.Step();
        Assert.True(u.TransitionLeft>0);
        while(u.TransitionLeft>0 && b.Tick<200)b.Step();
        Assert.Equal(Formation.Square,u.Formation);
        Assert.False(u.SquareIntact);
        Assert.Equal(0,CavalrySystem.Readiness(b.Unit(1)!,u));
        for(int i=0;i<1200 && !u.SquareIntact;i++)b.Step();
        Assert.True(u.SquareIntact);
        Assert.Equal(4,b.Snapshot().Units[0].Companies!.Count(c=>c.ClosedFace));
    }

    [Fact]
    public void RearChargeRecoilsOnlyAgainstAnIntactSquare()
    {
        static BattleSimulation Run(bool breach)
        {
            var scenario=Surrounded();
            var b=Field(scenario with {Units=[scenario.Units[0],new(){Id=1,Army=1,
                Archetype="cavalry",Position=new(310,300),Order=new(OrderKind.Charge,TargetId:0)}]});
            var u=b.Unit(0)!;
            u.HoldFire=true;
            if(breach)
            {
                b.March(0)!.CompanyLosses(2,60);
                u.Strength-=60;
            }
            for(int i=0;i<400 && b.Metrics.ChargeImpacts==0;i++)b.Step();
            Assert.Equal(1,b.Metrics.ChargeImpacts);
            return b;
        }
        var closed=Run(false);
        var open=Run(true);
        Assert.Equal(CavalryState.Recoil,closed.Unit(1)!.CavalryState);
        Assert.Equal(0,open.Metrics.FailedCharges);
        Assert.True(open.Metrics.ImpactCasualties>closed.Metrics.ImpactCasualties);
    }

    [Fact]
    public void HoldDuringMarchClosesSquareWhereItStopped()
    {
        var b=Field(Surrounded());
        var u=b.Unit(0)!;
        u.HoldFire=true;
        b.Issue(new(0,new(OrderKind.Move,new(480,300),0)));
        for(int i=0;i<200;i++)b.Step();
        var halt=u.Position;
        Assert.False(u.SquareIntact);
        b.Issue(new(0,new(OrderKind.Hold,Facing:0)));
        for(int i=0;i<600;i++){b.Step();if(u.SquareIntact)break;}
        Assert.True(u.SquareIntact);
        Assert.True((u.Position-halt).Length<1);
    }

    [Fact]
    public void RearRanksCoverHolesUntilAdjacentFilesAreEmpty()
    {
        var b=Field(Surrounded());
        var u=b.Unit(0)!;
        var march=b.March(0)!;
        foreach(int id in new[]{8,9,28,29,48,49})
        {
            Assert.True(march.RemoveSoldier(id));
            u.Strength--;
            Assert.Equal(id!=49,u.SquareIntact);
        }
        Assert.Equal(54,u.Companies![0].Strength);
        Assert.True(u.Companies![0].Formed);
        b.Issue(new(0,new(OrderKind.Move,new(425,300),0)));
        for(int i=0;i<800;i++){ b.Step(); if(march.State=="arrived")break; }
        Assert.Equal("arrived",march.State);
        Assert.True(u.SquareIntact);
    }

    [Fact]
    public void ABlockedFaceRetainsItsLoad()
    {
        var b=Field(Surrounded() with {Terrain=new([],[],new(Buildings:[new("house",new(400,350),0,30,30,6,3)]))});
        b.Step();
        var faces=b.Unit(0)!.Companies!;
        Assert.Equal(0,faces[1].ReloadLeft);
        Assert.All(faces.Where(c=>c.Index!=1),c=>Assert.Equal(20,c.LastShots));
    }

    [Fact]
    public void DefaultSquareStillUsesSharedFire()
    {
        var b=Field(Surrounded() with {IndependentCompanies=false});
        b.Step();
        var u=b.Unit(0)!;
        Assert.Null(u.Companies);
        Assert.False(u.SquareIntact);
        Assert.Equal(52,u.LastVolleyShots);
        Assert.Equal(0,CavalrySystem.Readiness(b.Unit(3)!,u));
    }

    [Fact]
    public void PresetEngagesBothWingsWithoutWheeling()
    {
        using var stream=typeof(BattleSimulation).Assembly.GetManifestResourceStream("battle_presets.company_square.json")!;
        var b=BattleConfiguration.Parse(new StreamReader(stream).ReadToEnd()).Prepare().Scenario().Create();
        var u=b.Unit(0)!;
        for(int i=0;i<1300 && b.Result==null;i++)
        {
            b.Step();
            if(u.Companies!.Count(c=>c.LastFireTick>=0)>=3)break;
        }
        Assert.Equal(3,u.Companies!.Count(c=>c.LastFireTick>=0));
        Assert.Equal(-1,u.Companies![2].LastFireTick);
        Assert.Equal(0,u.Facing);
    }
}
