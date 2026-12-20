using Quiberon.Simulation;
using Xunit;

public class IndependentCompanyTests
{
    static ScenarioDefinition Trial(params BuildingDefinition[] structures) => new()
    {
        Width=900, Height=600, CombatEnabled=true, MoraleEnabled=true, BattalionCompanies=true,
        FlexibleCustomMovement=true, IndependentCompanies=true, Terrain=new([],[],new(Buildings:structures)),
        Units=[
            new(){Id=0,Position=new(200,300),Order=new(OrderKind.Hold,Facing:0)},
            new(){Id=1,Army=1,Position=new(325,300),Facing=Math.PI,Order=new(OrderKind.Hold,Facing:Math.PI)}
        ]
    };

    [Fact]
    public void CustomDefaultsToIndependentGroupsAndPreservesExplicitOptOut()
    {
        var config = BattleConfiguration.Parse(new BattleConfiguration().ToJson()).Prepare();
        Assert.True(config.Scenario().IndependentCompanies);
        Assert.True(BattleConfiguration.Parse("""{"blue":{},"red":{}}""").IndependentCompanies);
        var legacy=BattleConfiguration.Parse((config with {IndependentCompanies=false}).ToJson());
        Assert.All(legacy.Scenario().Create().Units,u=>Assert.Null(u.Companies));
        foreach (var u in config.Scenario().Create().Units)
            Assert.Equal(u.Archetype.Id=="infantry" || u.Archetype.Category==UnitCategory.Cavalry,u.Companies!=null);
        Assert.All((Trial() with {IndependentCompanies=false}).Create().Units,u=>Assert.Null(u.Companies));
    }

    [Theory]
    [InlineData("prussian_line",60)]
    [InlineData("commonwealth_regulars",60)]
    [InlineData("revolutionary_line",55)]
    [InlineData("russian_musketeers",60)]
    [InlineData("prussian_grenadiers",50)]
    [InlineData("commonwealth_national_cavalry",25)]
    public void BothCustomArmiesUseTheirFullRosterInFourGroups(string id,int members)
    {
        Dictionary<string,int> Army() => new(){["infantry"]=0,["artillery"]=0,["cavalry"]=0,[id]=1};
        var configuration=new BattleConfiguration{Blue=Army(),Red=Army()};
        var battle=BattleConfiguration.Parse(configuration.ToJson()).Prepare().Scenario().Create();
        Assert.Equal(2,battle.Units.Count);
        Assert.All(battle.Units,u=>
        {
            Assert.Equal(4,u.Companies!.Length);
            Assert.All(u.Companies,c=>Assert.Equal(members,c.Strength));
        });
    }

    [Theory]
    [InlineData(1,"rescue")]
    [InlineData(2,"rescue")]
    [InlineData(3,"rescue")]
    [InlineData(4,"rescue")]
    [InlineData(4,"intercept")]
    [InlineData(5,"rescue")]
    [InlineData(6,"rescue")]
    public void CampaignAndPreparedLegacySavesUseIndependentGroups(int stage,string branch)
    {
        var campaign=CampaignSession.New(31);
        campaign.State.Stage=stage;
        campaign.State.Branch=branch;
        var scenario=campaign.PrepareBattle();
        Assert.True(scenario.IndependentCompanies);
        campaign.State.Encounter=scenario with { IndependentCompanies=false };
        var restored=CampaignSession.Deserialize(campaign.Serialize()).State.Encounter!;
        Assert.True(restored.IndependentCompanies);
        var battle=restored.Create();
        Assert.Contains(battle.Units,u=>u.Army==0 && u.Companies!=null);
        Assert.Contains(battle.Units,u=>u.Army==1 && u.Companies!=null);
        foreach (var u in battle.Units)
            Assert.Equal(u.UsesCompanies ? 4 : 0,u.Companies?.Length ?? 0);
        battle.Step();
    }

    [Fact]
    public void SplitAtFarmAndRejoinInOpenGround()
    {
        var scenario=Trial(new BuildingDefinition("farm",new(290,300),0,16,16,4,3));
        var b=(scenario with {Units=[scenario.Units[0],scenario.Units[1] with {Position=new(750,300)}]}).Create();
        var u=b.Unit(0)!;
        var companies=u.Companies!;
        void March(Vec2 goal)
        {
            var preview=Assert.IsType<MarchDestinationSnapshot>(b.PreviewFlexibleMarch(0,goal,0));
            Assert.Equal(goal,preview.Position);
            b.Issue(new(0,new(OrderKind.Move,goal,0)));
            b.Step();
            for(int i=0;i<1500 && b.March(0)!.State!="arrived";i++) b.Step();
            Assert.True(b.March(0)!.State=="arrived",$"{u.Navigation.Status} {u.Position}");
            Assert.All(companies,c=>{
                Assert.True(c.Formed);
                Assert.Equal(60,c.Strength);
                Assert.True(b.Terrain.Environment.Passable(c.Rect,UnitCategory.Infantry));
            });
            Assert.All(b.Snapshot().Units[0].MarchSoldiers!,s=>Assert.Contains(s.Position,preview.Slots));
        }
        March(new(290,300));
        Assert.True(companies[1].Position.Y<281 && companies[2].Position.Y>319);
        Assert.False(b.Terrain.Environment.Passable(u.Rect,UnitCategory.Infantry));
        March(new(400,300));
        Assert.Equal(23,companies[2].Position.Y-companies[1].Position.Y,5);
    }

    [Fact]
    public void CoordinatedVolleyDoesNotMultiplyShock()
    {
        var scenario=Trial() with {RandomDraws=Enumerable.Repeat(.999,1024).ToArray()};
        var b=scenario.Create();
        var control=(scenario with {IndependentCompanies=false}).Create();
        b.Step();control.Step();
        var u=b.Unit(0)!;
        Assert.Equal(120,u.LastVolleyShots);
        Assert.Equal(control.Unit(1)!.Morale,b.Unit(1)!.Morale,7);
        Assert.Equal(control.Unit(1)!.Cohesion,b.Unit(1)!.Cohesion,7);
        Assert.All(u.Companies!,c=>{Assert.Equal(30,c.LastShots);Assert.Equal(VolleyRank.Rear,c.NextRank);});
        Assert.Equal(4,b.Events.Count(e=>e.Kind=="volley" && e.UnitId==0 && e.Width<24));
    }

    [Fact]
    public void ScreenedCompanyHoldsItsRankAndLoadedWeapons()
    {
        var b=Trial(new BuildingDefinition("shed",new(210,288.5),0,22,6,4,3)).Create();
        var u=b.Unit(0)!;
        b.Unit(1)!.HoldFire=true;
        b.Step();
        Assert.Equal(90,u.LastVolleyShots);
        var screened=u.Companies![1];
        Assert.Equal(0,screened.ReloadLeft);
        Assert.Equal(VolleyRank.Front,screened.NextRank);
        Assert.True(u.Companies![0].ReloadLeft>0);
        Assert.Equal(240-b.Unit(1)!.Strength, b.Unit(1)!.Companies!.Sum(c=>60-c.Strength));
        Assert.Equal(60,b.Unit(1)!.Companies![2].Strength);
    }

    [Fact]
    public void ReloadAndRankFollowEachCompanyAcrossTicks()
    {
        var b=Trial().Create();
        var u=b.Unit(0)!;
        b.Unit(1)!.HoldFire=true;
        u.Companies![2].ReloadLeft=.3;
        b.Step();
        Assert.Equal(90,u.LastVolleyShots);
        b.Step();b.Step();
        Assert.Equal(30,u.LastVolleyShots);
        Assert.True(u.Companies[2].ReloadLeft>u.Companies[1].ReloadLeft);
        Assert.True(u.Companies[2].LastFireTick>u.Companies[1].LastFireTick);
    }

    [Fact]
    public void FarmhousePresetRunsWithBothSidesFiringAndIsRepeatable()
    {
        static string Run()
        {
            using var stream=typeof(BattleSimulation).Assembly.GetManifestResourceStream("battle_presets.company_farmhouse.json")!;
            var config=BattleConfiguration.Parse(new StreamReader(stream).ReadToEnd()).Prepare();
            var b=config.Scenario().Create();
            bool split=false;
            for(int i=0;i<1400 && b.Result==null;i++)
            {
                b.Step();
                var parts=b.Unit(0)!.Companies!;
                split |= parts.All(c=>c.Formed) && parts[1].Position.Y<161 && parts[2].Position.Y>199;
                foreach(var unit in b.Units.Where(u=>u.Active))
                    Assert.Equal(unit.Strength,unit.Companies!.Sum(c=>c.Strength));
            }
            Assert.True(split,$"{b.Unit(0)!.Position} {b.Unit(0)!.Navigation.Status}");
            Assert.All(b.Units,u=>Assert.True(u.ShotsFired>0));
            return System.Text.Json.JsonSerializer.Serialize(b.Snapshot(),ScenarioJson.Options);
        }
        Assert.Equal(Run(),Run());
    }

    [Fact]
    public void FreeFireCanSplitTargetsButExplicitAttackBindsAllCompanies()
    {
        var scenario=Trial();
        scenario=scenario with {Units=[scenario.Units[0],scenario.Units[1] with {Position=new(320,246)},
            scenario.Units[1] with {Id=2,Position=new(320,354)}]};
        var b=scenario.Create();
        b.Step();
        Assert.Equal(new int?[]{1,1,2,2},b.Unit(0)!.Companies!.Select(c=>c.TargetId));
        b=scenario.Create();
        b.Issue(new(0,new(OrderKind.Attack,TargetId:1)));
        b.Step();
        Assert.All(b.Unit(0)!.Companies!,c=>Assert.True(c.TargetId is null or 1));
        Assert.True(b.Unit(0)!.LastVolleyShots>0);
    }

    [Fact]
    public void CompanyLossesStayOnThatFlankAfterAnotherMove()
    {
        var b=Trial().Create();
        var u=b.Unit(0)!;
        var march=b.March(0)!;
        var otherIds=march.Snapshot().Skip(60).Select(s=>s.Identity).ToArray();
        march.CompanyLosses(0,60);
        u.Strength-=60;
        u.HoldFire=b.Unit(1)!.HoldFire=true;
        b.Issue(new(0,new(OrderKind.Move,new(120,300),0)));
        for(int i=0;i<1000;i++) b.Step();
        Assert.Equal("arrived",march.State);
        Assert.Equal(new[]{0,60,60,60},u.Companies!.Select(c=>c.Strength));
        Assert.Equal(otherIds,march.Snapshot().Select(s=>s.Identity));
    }

    [Fact]
    public void FriendlyLinePreventsCompanyFire()
    {
        var scenario=Trial();
        var b=(scenario with {Units=[..scenario.Units,scenario.Units[0] with {Id=2,Position=new(260,300)}]}).Create();
        b.Unit(2)!.HoldFire=true;
        b.Unit(1)!.HoldFire=true;
        b.Step();
        Assert.Equal(0,b.Unit(0)!.ShotsFired);
    }

    [Fact]
    public void SwitchingToColumnCannotBypassACompanyReload()
    {
        var b=Trial().Create();
        var u=b.Unit(0)!;
        b.Unit(1)!.HoldFire=true;
        b.Step();
        b.Issue(new(0,Formation:Formation.Column));
        for(int i=0;i<80;i++) b.Step();
        Assert.Equal(Formation.Column,u.Formation);
        Assert.Equal(1,u.ShotsFired);
        Assert.True(u.ReloadLeft>0);
        Assert.Null(b.Snapshot().Units[0].Companies);
    }

    [Fact]
    public void InnerCompaniesCanFireWhileOuterWingsAreStillTurning()
    {
        var scenario=Trial();
        var b=(scenario with {Units=[scenario.Units[0] with {Facing=Math.PI/2,
            Order=new(OrderKind.Attack,TargetId:1)},scenario.Units[1]]}).Create();
        b.Unit(1)!.HoldFire=true;
        var blue=b.Unit(0)!;
        for(int i=0;i<800 && blue.ShotsFired==0;i++) b.Step();
        Assert.InRange(blue.LastVolleyShots,1,90);
        Assert.Contains(blue.Companies!,c=>!c.Formed && c.LastFireTick<0);
        for(int i=0;i<600 && blue.Companies!.Any(c=>c.LastFireTick<0);i++) b.Step();
        Assert.All(blue.Companies!,c=>Assert.True(c.LastFireTick>=0));
    }
}
