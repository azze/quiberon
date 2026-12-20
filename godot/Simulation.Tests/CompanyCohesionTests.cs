using Quiberon.Simulation;
using Xunit;

public class CompanyCohesionTests
{
    static ScenarioDefinition Trial(double distance=120, double offset=0) => new()
    {
        Width=900,Height=600,CombatEnabled=true,MoraleEnabled=true,FlexibleCustomMovement=true,
        BattalionCompanies=true, IndependentCompanies=true,Seed=17,
        Units=[
            new(){Id=0,Position=new(200,300),Formation=Formation.Line,Order=new(OrderKind.Hold,Facing:0)},
            new(){Id=1,Army=1,Position=new(200+distance,300+offset),Facing=Math.PI,
                Formation=Formation.Line,Order=new(OrderKind.Hold,Facing:Math.PI)}
        ]
    };

    [Fact]
    public void StartsFromScenarioAndOnlyLivingMembersCount()
    {
        var scenario=Trial();
        scenario.Units[0]=scenario.Units[0] with {Cohesion=72};
        var b=scenario.Create();
        var u=b.Unit(0)!;
        Assert.All(u.Companies!,c=>Assert.Equal(72,c.Cohesion));
        u.AdjustCohesion(-10,[1,0,0,0]);
        Assert.Equal(62,u.Cohesion);
        b.March(0)!.CompanyLosses(0,30);
        u.Strength-=30;
        Assert.Equal((30*32+180*72)/210.0,u.Cohesion,8);
        b.March(0)!.CompanyLosses(0,30);
        u.Strength-=30;
        Assert.Equal(72,u.Cohesion);
        u.AdjustCohesion(-1000);
        u.AdjustCohesion(2000);
        Assert.Equal(100,u.Cohesion);
    }

    [Fact]
    public void ACompanyVolleyDisruptsOnlyItsTargetButMoraleIsShared()
    {
        var b=(Trial() with {RandomDraws=Enumerable.Repeat(.999,512).ToArray()}).Create();
        var source=b.Unit(0)!;
        var target=b.Unit(1)!;
        target.HoldFire=true;
        foreach(var c in source.Companies!.Skip(1))c.ReloadLeft=5;
        double morale=target.Morale;
        b.Step();
        var parts=b.Snapshot().Units[1].Companies!;
        Assert.Equal(240,target.Strength);
        Assert.Equal(100-.9*.35,parts[3].Cohesion,8);
        Assert.All(parts.Take(3),c=>Assert.Equal(100,c.Cohesion));
        Assert.Equal(100-.9*.35/4,target.Cohesion,8);
        Assert.True(target.Morale<morale);
        Assert.Equal(MoraleState.Steady,target.State);
    }

    [Fact]
    public void OnlyTheFiringCompanyUsesItsCohesionForAccuracy()
    {
        static double Probability(int weak)
        {
            var b=Trial().Create();
            var u=b.Unit(0)!;
            u.Companies![weak].Cohesion=30;
            foreach(var c in u.Companies.Skip(1))c.ReloadLeft=20;
            b.Unit(1)!.HoldFire=true;
            b.Step();
            Assert.Equal(30,u.LastVolleyShots);
            return u.LastVolleyProbability;
        }
        Assert.True(Probability(0)<Probability(3));
    }

    [Fact]
    public void LocalMeleeCostsAndRecoveryStayOnTheirOwnFronts()
    {
        var b=Trial(2,-78).Create();
        var u=b.Unit(0)!;
        foreach(var unit in b.Units)unit.HoldFire=true;
        u.Cohesion=70;
        var parts=u.Companies!;
        for(int i=0;i<130;i++) b.Step();
        Assert.True(parts[0].Strength<60 && parts[0].Cohesion<70);
        Assert.All(parts.Skip(1),c=>Assert.True(c.Cohesion>70));
        var target=b.Unit(1)!;
        Assert.True(b.Combat.CalculateMelee(u,target,1).Power<b.Combat.CalculateMelee(u,target,8).Power);
        u.Morale=0;
        b.Step();
        Assert.Equal(MoraleState.Routing,u.State);
        double unaffected=parts[3].Cohesion;
        b.Step();
        Assert.True(parts[3].Cohesion<unaffected);
        Assert.Equal(1,u.RoutEvents);
    }

    [Fact]
    public void OneWingInWoodsAndTheOtherInOpenGround()
    {
        var b=(Trial(600) with {Terrain=new([],[new(250,266,65,21)])}).Create();
        var u=b.Unit(0)!;
        b.Issue(new(0,new(OrderKind.Move,new(320,300),0)));
        for(int i=0;i<300;i++) b.Step();
        var parts=u.Companies!;
        Assert.True(parts[0].Cohesion<99);
        Assert.Equal(100,parts[3].Cohesion);
        Assert.True(u.Cohesion>parts[0].Cohesion);
    }

    [Fact]
    public void CongestionUsesTheOverlappedWing()
    {
        var scenario=Trial(0,-80);
        scenario.Units[1]=scenario.Units[1] with {Army=0};
        var b=scenario.Create();
        var u=b.Unit(0)!;
        b.Unit(1)!.Velocity=new(2,0);
        CongestionSystem.Update(b.Units,b.Rules,[],Rules.Dt);
        Assert.True(u.Companies![0].Cohesion<100);
        Assert.All(u.Companies.Skip(1),c=>Assert.Equal(100,c.Cohesion));
    }

    [Fact]
    public void DifferentCrossingsChargeDifferentCostsAndRepeat()
    {
        static double[] Run()
        {
            using var stream=typeof(BattleSimulation).Assembly.GetManifestResourceStream("battle_presets.company_river_crossing.json")!;
            var scenario=BattleConfiguration.Parse(new StreamReader(stream).ReadToEnd()).Prepare().Scenario();
            var terrain=scenario.Terrain!;
            var env=terrain.Environment!;
            var routes=env.Crossings!.Select(c=>c with {CohesionPerMetre=c.Id=="ford"?.25:0}).ToArray();
            var b=(scenario with {Terrain=terrain with {Environment=env with {Crossings=routes}}}).Create();
            for(int i=0;i<740;i++) b.Step();
            var parts=b.Unit(0)!.Companies!;
            Assert.Contains(parts,c=>c.CrossingId=="ford" && c.Cohesion<99);
            Assert.Contains(parts,c=>c.CrossingId=="bridge" && c.Cohesion==100);
            return parts.Select(c=>c.Cohesion).ToArray();
        }
        Assert.Equal(Run(),Run());
    }

    [Fact]
    public void DirectProjectileLossesAffectTheStruckCompany()
    {
        var scenario=Trial(400) with {ArtilleryEnabled=true};
        scenario.Units[1]=scenario.Units[1] with {Archetype="artillery",Formation=null};
        var b=scenario.Create();
        var target=b.Unit(0)!;
        double file=b.March(0)!.PositionAt(2).Y;
        b.Artillery.Add(new(){OwnerId=1,Position=new(240,file),Velocity=new(-1000,0),Height=1});
        b.Artillery.Update();
        Assert.Equal(58,target.Companies![0].Strength);
        Assert.True(target.Companies[0].Cohesion<96);
        Assert.All(target.Companies.Skip(1),c=>Assert.Equal(100,c.Cohesion));
    }

    [Fact]
    public void BracingUsesTheThreatenedFace()
    {
        var scenario=Trial();
        scenario.Units[0]=scenario.Units[0] with {Formation=Formation.Square};
        var b=scenario.Create();
        var u=b.Unit(0)!;
        u.Companies![0].Cohesion=40;
        var enemy=b.Unit(1)!;
        Assert.True(u.SquareIntact);
        Assert.Equal(0,CavalrySystem.Readiness(enemy,u));
        enemy.Position=new(80,300);
        Assert.Equal(1,CavalrySystem.Readiness(enemy,u));
    }

    [Fact]
    public void RestIsAppliedOnceAndColumnDoesNotEraseDifferences()
    {
        var b=Trial(600).Create();
        var u=b.Unit(0)!;
        u.Cohesion=80;
        var parts=u.Companies!;
        parts[0].Cohesion=45;
        b.Step();
        Assert.Equal(45+Rules.Dt*b.Rules.CohesionRestRecovery,parts[0].Cohesion,7);
        b.Issue(new(0,Formation:Formation.Column));
        for(int i=0;i<100;i++) b.Step();
        Assert.Equal(Formation.Column,u.Formation);
        Assert.Equal(35,parts[1].Cohesion-parts[0].Cohesion,7);
        Assert.Null(b.Snapshot().Units[0].Companies);
        b.Issue(new(0,Formation:Formation.Line));
        for(int i=0;i<100;i++) b.Step();
        Assert.Equal(Formation.Line,u.Formation);
        Assert.True(b.Snapshot().Units[0].Companies![0].Cohesion<parts[1].Cohesion);
    }
}
