using Quiberon.Simulation;
using Xunit;

public class CompanyGeometryTests
{
    [Fact]
    public void SlowWoodedSlopeDoesNotTrapFilesAtTheirLastWaypoint()
    {
        // A 20% cross-slope under dense trees reproduces the Forest Road
        // jam without depending on a particular version of the campaign map.
        var heights = Enumerable.Range(0, 61 * 51).Select(i => Math.Clamp(37 - i / 61, 0, 6) * 40).ToArray();
        var battle = new ScenarioDefinition {
            Width = 1200, Height = 1000, BattalionCompanies = true, IndependentCompanies = true,
            FlexibleCustomMovement = true, CombatEnabled = true, MoraleEnabled = true, Seed = 1,
            Terrain = new([], [new Forest(650,690,300,150,.8)]) { HeightLayer = new(heights) },
            Units = [
                new() { Id = 0, Position = new(490,690), Formation = Formation.Line,
                    Order = new(OrderKind.Move, new(540,690), 0) },
                new() { Id = 1, Army = 1, Position = new(710,690), Facing = Math.PI, Formation = Formation.Line,
                    Order = new(OrderKind.Move, new(660,690), Math.PI) }
            ]
        }.Create();
        for (int tick = 0; tick < 900; tick++) battle.Step();
        foreach (var u in battle.Units)
        {
            Assert.Equal("arrived", battle.March(u.Id)!.State);
            Assert.All(u.Companies!, company => Assert.True(company.Formed));
        }
    }

    private static BattleSimulation Field(TerrainDefinition? terrain=null, bool column=false, bool enemy=false)
    {
        var battle=new ScenarioDefinition {
            Width=900,Height=600,CombatEnabled=true,BattalionCompanies=true,
            FlexibleCustomMovement=true,IndependentCompanies=true,Terrain=terrain,
            Units=[
                new(){Id=0,Position=new(180,column?288.5:300),Formation=column?Formation.Column:Formation.Line},
                new(){Id=1,Army=enemy?1:0,Position=new(column?260:600,300),Order=new(OrderKind.Hold,Facing:0)},
                new(){Id=2,Army=1,Position=new(820,300)}
            ]
        }.Create();
        foreach(var u in battle.Units) u.HoldFire=true;
        return battle;
    }

    [Theory]
    [InlineData(.55,0)]
    [InlineData(1.05,7.5)]
    public void HoldingLineRecoversEverySlotAndCanFireAfterDiagonalPass(double angle,double offset)
    {
        var centre=new Vec2(300,300);
        var crossing=centre+new Vec2(0,offset);
        var travel=Vec2.Direction(angle)*90;
        var b=new ScenarioDefinition {
            Width=900,Height=600,CombatEnabled=true,BattalionCompanies=true,
            FlexibleCustomMovement=true,IndependentCompanies=true,
            Units=[
                new(){Id=0,Position=crossing-travel,Facing=angle},
                new(){Id=1,Position=centre,Order=new(OrderKind.Hold,Facing:0)},
                new(){Id=2,Army=1,Position=new(420,300),Order=new(OrderKind.Hold,Facing:Math.PI)}
            ]
        }.Create();
        foreach(var u in b.Units) u.HoldFire=true;
        var line=b.Unit(1)!;
        var march=b.March(1)!;
        var original=march.Snapshot();
        b.Issue(new(0,new(OrderKind.Move,crossing+travel,angle)));
        bool disrupted=false;
        for(int i=0;i<1100;i++)
        {
            b.Step();
            disrupted |= line.Companies!.Any(c=>!c.Formed);
        }
        Assert.True(disrupted);
        Assert.Equal("arrived",b.March(0)!.State);
        Assert.All(line.Companies!,c=>Assert.True(c.Formed));
        Assert.Equal(original,march.Snapshot());
        // Clear the remaining firing lanes without giving the holding line
        // a new order that might reset its slots.
        b.Issue(new(0,new(OrderKind.Move,new(360,495),Math.PI/2)));
        for(int i=0;i<1100;i++) b.Step();
        line.HoldFire=false;
        b.Step();
        Assert.All(line.Companies!,c=>Assert.Equal(b.Tick-1,c.LastFireTick));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EmptyCompanySlotAllowsPassage(bool enemy)
    {
        var b=Field(column:true,enemy:enemy);
        var line=b.Unit(1)!;
        b.March(1)!.CompanyLosses(1,60);
        line.Strength-=60;
        Assert.Null(line.FirstIntersection(new(180,288.5),new(340,288.5)));
        Assert.NotNull(line.FirstIntersection(new(180,311.5),new(340,311.5)));
        b.Issue(new(0,new(OrderKind.Move,new(340,288.5),0)));
        for(int i=0;i<900;i++)
        {
            b.Step();
            Assert.Equal(0,b.Unit(0)!.Congestion);
            Assert.Equal(0,b.Combat.EngagementCount);
            if(b.March(0)!.State=="arrived") break;
        }
        Assert.Equal("arrived",b.March(0)!.State);
    }

    [Fact]
    public void OnlyTheObstructedCompanyWheelsAndItsPreviewMatches()
    {
        var b=Field(new([],[],new(Buildings:[new("house",new(304,254),0,8,8,4,3)])));
        var goal=new Vec2(300,300);
        var preview=b.PreviewFlexibleMarch(0,goal,0)!;
        b.Issue(new(0,new(OrderKind.Move,goal,0)));
        for(int i=0;i<900;i++) b.Step();
        var parts=b.Unit(0)!.Companies!;
        Assert.InRange(Math.Abs(parts[0].Facing),.27,.28);
        Assert.All(parts.Skip(1),c=>Assert.Equal(0,c.Facing));
        Assert.All(parts,c=>Assert.True(c.Formed && b.Terrain.Environment.Passable(c.Rect,UnitCategory.Infantry)));
        Assert.Equal(preview.Slots,b.March(0)!.Snapshot().Select(s=>s.Position));
        b.Issue(new(0,new(OrderKind.Move,new(400,300),0)));
        for(int i=0;i<1000;i++) b.Step();
        Assert.All(parts,c=>Assert.True(c.Formed && c.Facing==0));
    }

    [Fact]
    public void NarrowEarthworkOnlyProtectsTheCompanyBehindIt()
    {
        var b=Field(new([],[],new(Defences:[new("bank",new(190,265.5),0,26)])));
        b.Step();
        var u=b.Unit(0)!;
        var env=b.Terrain.Environment;
        Assert.Equal(.7,env.Defence(u,new(350,265.5),section:u.Companies![0]));
        Assert.Equal(1,env.Defence(u,new(350,265.5),section:u.Companies[1]));
        Assert.Equal(1,env.Defence(u,new(100,265.5),section:u.Companies[0]));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WoodlandSlowsOneWingAndFormedAdvanceWaitsForIt(bool formed)
    {
        var b=Field(new([],[new(250,266,65,21)]));
        var u=b.Unit(0)!;
        u.AdvanceInFormation=formed;
        b.Issue(new(0,new(OrderKind.Move,new(300,300),0)));
        var parts=u.Companies!;
        double lead=0;
        for(int i=0;i<1800;i++)
        {
            b.Step();
            lead=Math.Max(lead,parts[3].Position.X-parts[0].Position.X);
            if(i==300) Assert.True(b.Terrain.CompanyForest(parts[0])>b.Terrain.CompanyForest(parts[3]));
            if(b.March(0)!.State=="arrived") break;
        }
        Assert.Equal("arrived",b.March(0)!.State);
        Assert.InRange(lead,formed?0:5,formed?.01:12.1);
    }
}
