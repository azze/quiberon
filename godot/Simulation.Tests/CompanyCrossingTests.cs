using Quiberon.Simulation;
using Xunit;

public class CompanyCrossingTests
{
    static BattleSimulation Field(double width=13, bool both=false, bool house=false,
        Formation formation=Formation.Line, bool fordOnly=false)
    {
        var river=new RiverDefinition("river","River",[new(400,0),new(400,650)],42);
        var bridge=new CrossingDefinition("bridge","river",new(400,both?285:325),0,65,width);
        var ford=bridge with {Id="ford",Kind=CrossingKind.Ford,Width=60,Position=new(400,both?365:325)};
        return new ScenarioDefinition {
            Width=900,Height=650,CombatEnabled=true,BattalionCompanies=true,FlexibleCustomMovement=true,
            IndependentCompanies=true,Terrain=new([],[],new(Rivers:[river],
                Crossings:both?[bridge,ford]:fordOnly?[ford]:[bridge],
                Buildings:house?[new("cottage",new(450,325),0,12,10,4,3),new("barn",new(500,350),0,12,10,4,3)]:[])),
            Units=[new(){Id=0,Position=new(300,325),Formation=formation},
                new(){Id=1,Army=1,Position=new(820,325),Facing=Math.PI,Order=new(OrderKind.Hold,Facing:Math.PI)}]
        }.Create(measureAllocations:true);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("bridge")]
    [InlineData("ford")]
    public void CompanyRoutesUseLegalOpeningsAndRespectNamedOrders(string? via)
    {
        var b=Field(both:true);
        var m=b.March(0)!;
        var seen=new HashSet<string>();
        var u=b.Unit(0)!;
        var peak=0;
        b.Issue(new(0,new(OrderKind.Move,new(500,325),0,ViaCrossing:via)));
        for(int tick=0;tick<2300;tick++)
        {
            b.Step();
            peak=Math.Max(peak,u.Companies!.Count(c=>c.OnCrossing>0));
            for(int j=0;j<m.Count;j++)
            {
                var point=m.PositionAt(j);
                if (point.X is <379 or >421) continue;
                var opening=b.Terrain.Environment.CrossingAt(point);
                if (opening==null) Assert.Fail($"Off crossing at tick {tick}, soldier {j}, {point}");
                seen.Add(opening.Definition.Id);
            }
            if(m.State=="arrived") break;
        }
        Assert.Equal("arrived",m.State);
        Assert.True(peak>=2);
        Assert.Equal(via==null?new[]{"bridge","ford"}:[via],seen.Order());
        Assert.All(u.Companies!,c=>{Assert.True(c.Formed);Assert.Null(c.CrossingId);});
        Assert.Equal(0,b.Metrics.CompanyFallbacks);
    }

    [Theory]
    [InlineData(660,false,false)]
    [InlineData(750,false,false)]
    [InlineData(660,true,false)]
    [InlineData(950,false,true)]
    public void RedirectDoesNotRestartCrossing(int change,bool reverse,bool ford)
    {
        var b=Field(fordOnly:ford);
        var m=b.March(0)!;
        var goal=reverse?new Vec2(300,320):new Vec2(510,330);
        b.Issue(new(0,new(OrderKind.Move,new(500,325),0)));
        for(int i=0;i<change;i++) b.Step();
        Assert.Contains(b.Unit(0)!.Companies!,c=>c.OnCrossing>0);
        if(change==750) Assert.Contains(b.Unit(0)!.Companies!,c=>c.CrossingId==null);
        var start=m.Snapshot();
        b.Issue(new(0,new(OrderKind.Move,goal,0,ViaCrossing:ford?"ford":"bridge")));
        for(int tick=0;tick<1250;tick++)
        {
            b.Step();
            for(int j=0;j<m.Count;j++)
            {
                var point=m.PositionAt(j);
                double x=start[j].Position.X;
                if(x is >=367.5 and <=432.5 && (reverse?point.X-x:x-point.X)>2)
                    Assert.Fail($"Soldier {j} returned toward the wrong bank from {x} to {point.X}");
            }
            if(m.State=="arrived") break;
        }
        Assert.Equal("arrived",m.State);
        Assert.True((b.Unit(0)!.Position-goal).Length<.01);
        Assert.Equal(0,b.Metrics.CompanyFallbacks);
    }

    [Fact]
    public void RedirectKeepsCompaniesOnTheirOccupiedCrossings()
    {
        var b=Field(both:true);
        var m=b.March(0)!;
        var companies=b.Unit(0)!.Companies!;
        b.Issue(new(0,new(OrderKind.Move,new(500,325),0)));
        for(int i=0;i<1100;i++)
        {
            b.Step();
            if(companies.All(c=>c.OnCrossing>0)) break;
        }
        Assert.All(companies,c=>Assert.True(c.OnCrossing>0));
        var sites=companies.Select(c=>c.CrossingId).ToArray();
        Assert.Equal(2,sites.Distinct().Count());
        b.Issue(new(0,new(OrderKind.Move,new(530,305),0)));
        for(int i=0;i<1600;i++)
        {
            b.Step();
            foreach(var c in companies)
                if(c.CrossingId!=null) Assert.Equal(sites[c.Index],c.CrossingId);
            if(m.State=="arrived")break;
        }
        Assert.Equal("arrived",m.State);
        Assert.Equal(0,b.Metrics.CompanyFallbacks);
        Assert.All(companies,c=>Assert.True(c.Formed));
    }

    [Fact]
    public void ColumnCanFormLineBetweenBuildingsAfterCrossing()
    {
        var b=Field(house:true,formation:Formation.Column);
        var u=b.Unit(0)!;
        var m=b.March(0)!;
        b.Issue(new(0,new(OrderKind.Move,new(500,325),0,ViaCrossing:"bridge")));
        for(int i=0;i<2000;i++){ b.Step(); if(m.State=="arrived")break; }
        Assert.Equal("arrived",m.State);
        Assert.Equal(0,b.Metrics.CompanyFallbacks);
        b.Issue(new(0,Formation:Formation.Line));
        b.Step();
        Assert.True(u.TransitionLeft>0);
        for(int i=0;i<1300;i++){ b.Step(); if(u.Formation==Formation.Line && m.State=="arrived")break; }
        Assert.Equal(Formation.Line,u.Formation);
        Assert.All(u.Companies!,c=>{
            Assert.True(c.Formed);
            Assert.True(b.Terrain.Environment.Passable(c.Rect,UnitCategory.Infantry,false));
        });
    }

    [Fact]
    public void EliminatedCompanyCannotHoldTheNarrowLane()
    {
        var b=Field(width:5);
        var u=b.Unit(0)!;
        var m=b.March(0)!;
        b.Issue(new(0,new(OrderKind.Move,new(500,325),0)));
        for(int i=0;i<600;i++) b.Step();
        var lead=u.Companies!.First(c=>c.OnCrossing>0);
        m.CompanyLosses(lead.Index,60);
        u.Strength-=60;
        for(int i=0;i<1400;i++){ b.Step(); if(m.State=="arrived")break; }
        Assert.Equal("arrived",m.State);
        Assert.Equal(180,m.Count);
        Assert.All(u.Companies!.Where(c=>c.Strength>0),c=>Assert.True(c.Formed));
    }

    [Fact]
    public void RiverPresetFiresFromFarBankWhileOtherCompaniesCross()
    {
        using var stream=typeof(BattleSimulation).Assembly.GetManifestResourceStream("battle_presets.company_river_crossing.json")!;
        var b=BattleConfiguration.Parse(new StreamReader(stream).ReadToEnd()).Prepare().Scenario().Create();
        var u=b.Unit(0)!;
        var fired=false;
        for(int i=0;i<2400 && b.Result==null;i++)
        {
            b.Step();
            if(u.Companies!.Any(c=>c.OnCrossing>0) && u.Companies!.Any(c=>c.Position.X>400 && c.LastFireTick==b.Tick-1))
                fired=true;
            if(b.March(0)!.State=="arrived")break;
        }
        Assert.True(fired);
        Assert.Equal("arrived",b.March(0)!.State);
    }
}
