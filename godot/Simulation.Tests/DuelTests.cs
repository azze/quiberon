using Quiberon.Simulation;
using Xunit;

public class DuelTests
{
    private static DuelSkill Skill(int skill) => new(skill,0,0,0,0,0,0,0,0);

    [Theory]
    [InlineData(10,10,.06,.06)]
    [InlineData(14,10,.08,.04)]
    [InlineData(12,4,.10,.02)]
    [InlineData(20,1,.155,.01)]
    [InlineData(30,1,.20,.01)]
    public void RatingsDecideBothIntervals(int a,int b,double chance,double counter)
    {
        var odds=DuelRules.Compare(new(),Skill(a),Skill(b),true);
        Assert.Equal(chance,odds.Chance,9);
        Assert.Equal(counter,odds.CounterChance,9);
        Assert.Equal(odds.Reverse(),DuelRules.Compare(new(),Skill(b),Skill(a),true));
        Assert.Equal(0,DuelRules.Compare(new(),Skill(a),Skill(b),false).CounterChance);
    }

    [Fact]
    public void SkillIsBoundedAndIndependentOfCategoryAndHeadcount()
    {
        Assert.All(Archetypes.All,a=>Assert.InRange(a.MeleeSkill,1,20));
        var s=CombatScenarios.Get("line-test:commonwealth_national_cavalry:0:100");
        s.Units[1]=s.Units[1] with {Archetype="hanover_rocket_artillery",Strength=1};
        var b=s.Create();
        var rider=b.Unit(0)!;
        var crew=b.Unit(1)!;
        var own=DuelRules.Profile(b,rider,crew,0);
        var foe=DuelRules.Profile(b,crew,rider,0);
        Assert.Equal(12,own.Base);
        Assert.Equal(4,foe.Base);
        Assert.Equal(.10,DuelRules.Compare(b.Rules,own,foe,true).Chance,9);
        Assert.Equal(1,(foe with {Morale=-6,Position=-4}).Total);
        Assert.Throws<ArgumentException>(()=>new BattleSimulation([],new(){DuelMaximumChance=.51}));
    }

    [Theory]
    [InlineData(0,0)]
    [InlineData(25,-1)]
    [InlineData(50,-2)]
    [InlineData(75,-3)]
    public void FatigueChangesSkillWithoutDelayingEitherFighter(int fatigue,int penalty)
    {
        var s=CombatScenarios.Get("line-test:infantry:0:60");
        var b=(s with {RandomDraws=Enumerable.Repeat(.5,50000).ToArray(),
            Units=[s.Units[0] with {Position=new(328,200)},s.Units[1] with {Fatigue=fatigue}]}).Create();
        b.Step();
        var first=b.InspectFighters(0).First(x=>x.Odds is {Mutual:true});
        var second=b.InspectFighters(1).Single(x=>x.Identity==first.Model);
        Assert.Equal(penalty,first.Odds!.Value.Opponent.Fatigue);
        Assert.Equal(20,first.TicksUntilAttack);
        Assert.Equal(20,second.TicksUntilAttack);
        for (int i=0;i<20;i++) b.Step();
        var next=b.InspectFighters(0).Single(x=>x.Identity==first.Identity);
        Assert.Equal(20,next.LastAttack!.Value.Tick);
        Assert.Equal(20,next.TicksUntilAttack);
    }

    [Fact]
    public void IndividualTimersSpanOneToThreeSeconds()
    {
        Assert.Equal(10,DuelRules.Interval(0));
        Assert.Equal(30,DuelRules.Interval(Math.BitDecrement(1d)));
    }

    [Fact]
    public void ASharedDuelUsesOneClockAndOneDrawWithDisjointIntervals()
    {
        var s=CombatScenarios.Get("line-test:infantry:0:60");
        // Draws of .08 fall in the second fighter's interval in an even duel.
        var b=(s with {RandomDraws=Enumerable.Repeat(.08,50000).ToArray(),
            Units=[s.Units[0] with {Position=new(328,200)},s.Units[1]]}).Create();
        b.Step();
        var first=b.InspectFighters(0).First(x=>x.Odds is {Mutual:true});
        var second=b.InspectFighters(1).Single(x=>x.Identity==first.Model);
        Assert.Equal(first.Identity,second.Model);
        Assert.Equal(first.Odds!.Value.Reverse(),second.Odds);
        Assert.Equal(first.TicksUntilAttack,second.TicksUntilAttack);
        Assert.True(first.TicksUntilAttack>0);
        for (int i=1;i<first.TicksUntilAttack;i++) b.Step();
        Assert.Equal(0,b.Metrics.ExchangeLosses);
        Assert.Equal(1,b.InspectFighters(0).Single(x=>x.Identity==first.Identity).TicksUntilAttack);
        b.Step();
        Assert.True(b.Unit(0)!.MeleeLosses>0);
        Assert.Equal(0,b.Unit(1)!.MeleeLosses);
        var reply=b.InspectFighters(1).Single(x=>x.Identity==second.Identity).LastAttack!.Value;
        Assert.Equal(first.Identity,reply.Model);
        Assert.Equal(.08,reply.Roll);
        Assert.Equal(first.Odds.Value.Chance,reply.RollStart,9);
        Assert.Equal("Kill",reply.Outcome);
    }

    [Theory]
    [InlineData(0,0,.06)]
    [InlineData(1,0,.06)]
    [InlineData(2,-.5,.0625)]
    [InlineData(3,-1,.065)]
    public void OutnumberingCostsHalfAPointPerExtraOpponent(int attackers,double penalty,double chance)
    {
        var defender=Skill(10) with {Outnumbered=DuelRules.Outnumbered(attackers)};
        Assert.Equal(penalty,defender.Outnumbered);
        var odds=DuelRules.Compare(new(),Skill(10),defender,true);
        Assert.Equal(chance,odds.Chance,9);
        Assert.Equal(.12-chance,odds.CounterChance,9);
    }

    [Fact]
    public void OneDefenderHasOneReplyAndAllThreeThreatsCount()
    {
        var s=CombatScenarios.Get("line-test:infantry:0:60");
        var b=(s with {Units=[s.Units[0] with {Position=new(328.46,200)},s.Units[1] with {Strength=1}]}).Create();
        b.Step();
        var attackers=b.InspectFighters(0).Where(x=>x.Odds!=null).ToArray();
        Assert.Equal(3,attackers.Length);
        Assert.Single(attackers,x=>x.Odds!.Value.Mutual);
        Assert.All(attackers,x=>{
            var odds=x.Odds!.Value;
            Assert.Equal(-1,odds.Opponent.Outnumbered);
            Assert.Equal(.065,odds.Chance,9);
            if (!odds.Mutual) Assert.Equal(0,odds.CounterChance);
        });
    }

    [Fact]
    public void DefencesAndDefensiveCommandRequireARealFrontalApproach()
    {
        var defender=new Regiment(0,0,"Blue",Archetypes.Get("infantry"),new(415,400),
            commander:new("defender","Officer","","Prussia","stalwart","defensive_tactician"));
        var attacker=new Regiment(1,1,"Red",Archetypes.Get("infantry"),new(550,400),Math.PI);
        var map=new TerrainMap(environment:new(Defences:[new("work",new(430,400),0)]));
        var b=new BattleSimulation([defender,attacker],new(){CommandersEnabled=true},map);
        var front=DuelRules.Profile(b,defender,attacker,0);
        Assert.Equal(2,front.Terrain);
        Assert.Equal(1,front.Commander);
        attacker.Position=new(300,400);
        var rear=DuelRules.Profile(b,defender,attacker,0);
        Assert.Equal(0,rear.Terrain);
        Assert.Equal(0,rear.Commander);
    }

    [Fact]
    public void PursuitBonusesApplyOnlyAgainstABrokenTarget()
    {
        var s=CombatScenarios.Get("line-test:russian_cossacks:0:100");
        var b=s.Create();
        var riders=b.Unit(0)!;
        var foot=b.Unit(1)!;
        Assert.Equal(0,DuelRules.Profile(b,riders,foot,0).Pursuit);
        foot.State=MoraleState.Routing;
        Assert.Equal(2,DuelRules.Profile(b,riders,foot,0).Pursuit);
        Assert.Equal(-6,DuelRules.Profile(b,foot,riders,0).Morale);
    }

    [Fact]
    public void IsolatedCrewCannotRestInCombatOrRelyOnDistantFriends()
    {
        var s=CombatScenarios.Get("line-test:commonwealth_national_cavalry:0:100");
        var b=(s with {RandomDraws=Enumerable.Repeat(.9,50000).ToArray(),Units=[
            s.Units[0] with {Position=new(344,200),Cohesion=40,Fatigue=58,Morale=52,State=MoraleState.Shaken},
            s.Units[1] with {Archetype="hanover_rocket_artillery",Strength=1,Cohesion=88,Morale=65},
            s.Units[1] with {Id=2,Position=new(455,200)}]}).Create();
        b.Issue(new(0,new(OrderKind.Attack,TargetId:1)));
        var t=b.Unit(1)!;
        while (b.Tick<80 && t.IsolationPressure==0) b.Step();
        Assert.InRange(t.IsolationPressure,1,4);
        double start=t.Cohesion;
        while (b.Tick<220 && t.State!=MoraleState.Routing)
        {
            b.Step();
            Assert.True(t.Cohesion<=start);
        }
        Assert.Equal(MoraleState.Routing,t.State);
        Assert.Equal(1,t.Strength);
        Assert.Equal(0,b.Metrics.ChargeImpacts);
    }
}
