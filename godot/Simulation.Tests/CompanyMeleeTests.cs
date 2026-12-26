using Quiberon.Simulation;
using Xunit;

public class CompanyMeleeTests
{
    static UnitDefinition Line(int id, double x, double y, double angle = Math.PI) =>
        new() { Id=id, Army=id==0 ? 0 : 1, Position=new(x,y), Facing=angle, Order=new(OrderKind.Hold,Facing:angle) };

    static ScenarioDefinition Trial(params UnitDefinition[] enemies) => new()
    {
        Width=900, Height=600, CombatEnabled=true, MoraleEnabled=true, BattalionCompanies=true,
        FlexibleCustomMovement=true, IndependentCompanies=true, Seed=17,
        Units=[Line(0,200,300,0),..enemies]
    };

    [Fact]
    public void OneWingCanFightWhileTheOtherFiresAndRecoversAfterSeparation()
    {
        var b=Trial(Line(1,202,222),Line(2,315,340)).Create();
        var u=b.Unit(0)!;
        var companies=u.Companies!;
        b.Unit(1)!.HoldFire=b.Unit(2)!.HoldFire=true;
        b.Step();
        Assert.Equal(CombatState.Melee,u.CombatState);
        Assert.Equal(1,b.Snapshot().Units[0].Companies![0].MeleeTargetId);
        Assert.Equal(-1,companies[0].LastFireTick);
        Assert.Equal(2,companies[3].TargetId);
        Assert.Equal(1,u.TargetId);
        for(int i=0;i<130;i++) b.Step();
        Assert.True(companies[0].Strength<60);
        Assert.All(companies.Skip(1),c=>Assert.Equal(60,c.Strength));
        b.Issue(new(1,new(OrderKind.Disengage,new(250,222))));
        for(int i=0;i<450;i++) b.Step();
        Assert.True(b.Unit(1)!.Position.X>235);
        Assert.All(companies,c=>{Assert.Null(c.MeleeTargetId); Assert.True(c.Formed);});
    }

    static BattleSimulation Charge(ScenarioDefinition scenario)
    {
        var battle=scenario.Create();
        foreach (var u in battle.Units) u.HoldFire=true;
        battle.Issue(new(0,new(OrderKind.Charge,TargetId:1)));
        return battle;
    }

    [Theory]
    [InlineData(45)]
    [InlineData(75)]
    [InlineData(-75)]
    [InlineData(90)]
    [InlineData(-90)]
    public void CornerContactSpreadsWithoutDraggingTheHoldingWing(int degrees)
    {
        var b=Charge(Trial(Line(1,260,300,Math.PI-degrees*Math.PI/180)));
        var a=b.March(0)!;
        var d=b.March(1)!;
        var posts=Enumerable.Range(0,d.Count).ToDictionary(d.IdentityAt,d.PositionAt);
        var companies=new HashSet<int>();
        int first=-1, late=0;
        while (b.Tick<600 && (first<0 || b.Tick<first+200) && b.Result==null)
        {
            b.Step();
            if (b.Tick%5!=0) continue;
            for (int j=0;j<d.Count;j++)
                Assert.InRange((d.PositionAt(j)-posts[d.IdentityAt(j)]).Length,0,16);
            for (int i=0;i<a.Count;i++)
            for (int j=0;j<d.Count;j++)
            {
                if ((a.PositionAt(i)-d.PositionAt(j)).LengthSquared>1.65*1.65) continue;
                if (first<0) first=b.Tick;
                companies.Add(a.CompanyAt(i));
                if (b.Tick>first+150) late++;
                break;
            }
        }
        Assert.True(late>=200,$"Only {late/10.0} soldiers in reach on average in the last five seconds");
        Assert.True(companies.Count>=3);
        Assert.InRange(b.Metrics.ChargeImpacts,0,1);
    }

    [Fact]
    public void ClearWingClosesWhileTheOtherDetoursAroundAHouse()
    {
        var b=Charge(Trial(Line(1,260,300)) with
            {Terrain=new([],[],new(Buildings:[new("house",new(230,270),0,30,10,4,3)]))});
        var a=b.March(0)!;
        for (int t=0;t<650 && b.Result==null;t++)
        {
            b.Step();
            for (int i=0;i<a.Count;i++)
            {
                var p=a.PositionAt(i);
                Assert.False(p.X is >225 and <235 && p.Y is >255 and <285);
            }
        }
        Assert.True(b.Unit(1)!.MeleeLosses>0);
    }

    [Theory]
    [InlineData(90,40,0,false)]
    [InlineData(-90,60,0,false)]
    [InlineData(90,20,25,false)]
    [InlineData(90,0,25,true)]
    [InlineData(-90,40,25,true)]
    public void CentreCompaniesReachTheSurvivingEndBeforeTheWings(int degrees,int losses,int lossTick,bool weakCentre)
    {
        var b=Charge(Trial(Line(1,260,300,Math.PI-degrees*Math.PI/180)));
        var a=b.March(0)!;
        var d=b.March(1)!;
        int centre=0;
        while (b.Tick<250 && centre!=0b0110)
        {
            if (b.Tick==lossTick)
            {
                if (weakCentre)
                {
                    a.CompanyLosses(1,34);
                    a.CompanyLosses(2,34);
                    b.Unit(0)!.Strength-=68;
                    a.UpdateSharedExtent();
                }
                // Remove the nearest whole files without redressing the survivors.
                var ids=Enumerable.Range(0,d.Count).OrderBy(i=>d.PositionAt(i).X)
                    .Take(losses).Select(d.IdentityAt).ToArray();
                foreach (int id in ids) Assert.True(d.RemoveSoldier(id));
                b.Unit(1)!.Strength-=losses;
                d.UpdateSharedExtent();
            }
            b.Step();
            int reached=a.ContactMask(d,b.Tick,1.65);
            Assert.Equal(0,reached & 0b1001);
            centre|=reached;
        }
        Assert.Equal(0b0110,centre);
        Assert.InRange(b.Metrics.ChargeImpacts,0,1);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SurvivorsReformOnFootAfterTargetLoss(bool explicitHold)
    {
        var b=Charge(Trial(Line(1,260,300,Math.PI/2),Line(2,700,300)));
        for (int i=0;i<230;i++) b.Step();
        var a=b.March(0)!;
        Assert.True(b.Unit(1)!.MeleeLosses>0);
        b.Unit(1)!.Withdrawn=true;
        if (explicitHold) b.Issue(new(0,new(OrderKind.Hold,Facing:0)));
        var previous=Enumerable.Range(0,a.Count).ToDictionary(a.IdentityAt,a.PositionAt);
        for (int t=0;t<700;t++)
        {
            b.Step();
            for (int i=0;i<a.Count;i++)
            {
                int id=a.IdentityAt(i);
                Assert.InRange((a.PositionAt(i)-previous[id]).Length,0,.65);
                previous[id]=a.PositionAt(i);
            }
        }
        var u=b.Unit(0)!;
        Assert.Equal(OrderKind.Hold,u.Order.Kind);
        Assert.InRange(u.Position.X,215,255);
        foreach (var s in a.Snapshot())
        {
            double depth=(s.Position-u.Position).Dot(Vec2.Direction(u.Facing));
            if (s.Post is CompanyPost.Private or CompanyPost.CentreSergeant or CompanyPost.LeftSergeant or CompanyPost.FactionEnsign or CompanyPost.BattalionEnsign or CompanyPost.ColourSergeant)
                Assert.InRange(depth,-1,1);
            else Assert.InRange(depth,-3,-2);
        }
        Assert.All(b.Unit(0)!.Companies!,c=>{Assert.Null(c.MeleeTargetId); Assert.True(c.Formed);});
    }

    [Fact]
    public void DisengageReleasesTheAssaultWhileTheEnemyIsStillPresent()
    {
        var b=Charge(Trial(Line(1,260,300,Math.PI/2)));
        for (int i=0;i<200;i++) b.Step();
        Assert.True(b.Combat.IsEngaged(b.Unit(0)!,b.Unit(1)!));
        b.Issue(new(0,new(OrderKind.Disengage,new(150,300))));
        for (int i=0;i<900;i++) b.Step();
        Assert.InRange(b.Unit(0)!.Position.X,145,160);
        Assert.Equal(0,b.Combat.EngagementCount);
        Assert.True(b.Unit(1)!.Effective);
    }

    [Fact]
    public void NoFiringIntoEngagedUnitsOrThroughFriendlyRanks()
    {
        var b=Trial(Line(1,202,222),Line(2,310,300),Line(3,260,300,0) with {Army=0}).Create();
        foreach(var u in b.Units) u.HoldFire=u.Id!=0;
        b.Step();
        Assert.Equal(0,b.Unit(0)!.ShotsFired);
    }

    [Fact]
    public void WallSeparatesReachableFronts()
    {
        var scenario=Trial(Line(1,211,300));
        var b=(scenario with {Terrain=new([],[],new(Buildings:[new("north",new(205.5,270),0,60,2,4,3),new("south",new(205.5,330),0,60,2,4,3)]))}).Create();
        for(int i=0;i<50;i++) b.Step();
        Assert.Equal(0,b.March(0)!.ContactMask(b.March(1)!,b.Tick,12));
        Assert.Equal(0,b.Combat.EngagementCount);
        Assert.Equal(0,b.Metrics.Casualties);
    }

    [Fact]
    public void SameCompanyCannotSpendItsFullShareTwice()
    {
        var b=Trial(Line(1,203,222),Line(2,197,222,0)).Create();
        var u=b.Unit(0)!;
        foreach(var unit in b.Units) unit.HoldFire=true;
        b.Step();
        Assert.Equal(2,u.Companies![0].MeleeOpponents);
        Assert.Equal(.125,b.Combat.FrontShare(u,1),5);
    }

    [Fact]
    public void WingPresetDemonstratesSimultaneousFireAndContact()
    {
        using var stream=typeof(BattleSimulation).Assembly.GetManifestResourceStream("battle_presets.company_wing_contact.json")!;
        var b=BattleConfiguration.Parse(new StreamReader(stream).ReadToEnd()).Prepare().Scenario().Create();
        var u=b.Unit(0)!;
        for(int i=0;i<1800 && b.Result==null;i++)
        {
            b.Step();
            if (u.CombatState==CombatState.Melee && u.Companies!.Any(c=>c.LastFireTick==b.Tick-1 && c.TargetId==2)) return;
        }
        Assert.Fail($"No simultaneous fire by tick {b.Tick}, {b.Metrics.MeleeExchanges} exchanges, {u.ShotsFired} volleys");
    }

    [Fact]
    public void AdjacentAttackersUseSeparateApproaches()
    {
        var order = new Order(OrderKind.Charge,TargetId:1);
        var b=Trial(Line(1,245,350),Line(2,200,400,0) with {Army=0,Order=order}).Create();
        b.Issue(new(0,order));
        foreach (var u in b.Units) u.HoldFire=true;
        b.Step();
        var a=b.March(0)!.Destination!;
        var c=b.March(2)!.Destination!;
        Assert.True(a.Slots.Max(p=>p.Y)<c.Slots.Min(p=>p.Y));
        int maxClaims=0;
        for (int i=0;i<400 && b.Result==null;i++)
        {
            b.Step();
            if (i%10!=0) continue;
            var defenders=b.March(1)!;
            var living=Enumerable.Range(0,defenders.Count).Select(defenders.IdentityAt).ToHashSet();
            var claims=new Dictionary<int,int>();
            foreach (var attacker in new[]{b.March(0)!,b.March(2)!})
            for (int j=0;j<attacker.Count;j++)
            {
                if (attacker.AssaultOpponentAt(j) is not { } id) continue;
                Assert.Contains(id,living);
                claims[id]=claims.GetValueOrDefault(id)+1;
                maxClaims=Math.Max(maxClaims,claims[id]);
            }
        }
        Assert.InRange(maxClaims,2,3);
        Assert.All(b.Units,u=>Assert.True(u.DamageInflicted>0));
    }

    [Fact]
    public void ExplicitTargetDoesNotRedirectFreeCompaniesToAnotherLine()
    {
        var b=Trial(Line(1,202,222),Line(2,315,340)).Create();
        b.Unit(1)!.HoldFire=b.Unit(2)!.HoldFire=true;
        b.Issue(new(0,new(OrderKind.Attack,TargetId:1)));
        for(int i=0;i<80;i++) b.Step();
        Assert.Equal(0,b.Unit(0)!.ShotsFired);
        Assert.Equal(1,b.Unit(0)!.Order.TargetId);
    }

    [Theory]
    [InlineData(245,300,Math.PI,"infantry")]
    [InlineData(245,365,Math.PI,"infantry")]
    [InlineData(291,300,Math.PI/2,"infantry")]
    [InlineData(245,300,Math.PI,"commonwealth_scythemen")]
    public void AssaultClosesAndTradesLossesDeterministically(int x,int y,double angle,string attacker)
    {
        var scenario=Trial(Line(1,x,y,angle));
        var setup=scenario with {Units=[scenario.Units[0] with {Archetype=attacker,
            Order=new(OrderKind.Charge,TargetId:1)},scenario.Units[1]]};
        (int,int,int) Run()
        {
            var b=setup.Create();
            foreach(var u in b.Units) u.HoldFire=true;
            bool frontal=attacker=="infantry" && x==245 && y==300;
            for(int i=0;i<600 && b.Result==null;i++)
            {
                b.Step();
                // Check the whole frontal assault. Once either line breaks,
                // the troops must be free to turn to flee or pursue.
                if (frontal && b.Unit(0)!.Effective && b.Unit(1)!.Effective)
                    Assert.InRange(Math.Abs(b.Unit(0)!.Facing),0,.2);
            }
            Assert.InRange(b.Metrics.ChargeImpacts,0,1);
            if (frontal) Assert.Equal(1,b.Metrics.ChargeImpacts);
            Assert.All(b.Units,u=>Assert.True(u.MeleeLosses>0));
            return (b.Unit(0)!.Strength,b.Unit(1)!.Strength,b.Tick);
        }
        Assert.Equal(Run(),Run());
    }
}
