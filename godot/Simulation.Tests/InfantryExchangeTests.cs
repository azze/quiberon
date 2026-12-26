using Quiberon.Simulation;
using Xunit;

public class InfantryExchangeTests
{
    const string Line = "line-test:infantry:0:60";

    static ScenarioDefinition Contact(double draw=.5, double gap=2)
    {
        var setup=CombatScenarios.Get(Line);
        return setup with
        {
            Units=[setup.Units[0] with {Position=new(300,200)},setup.Units[1] with {Position=new(300+gap,200)}],
            RandomDraws=Enumerable.Repeat(draw,20000).ToArray()
        };
    }

    static void Until(BattleSimulation b,int tick)
    {
        while (b.Tick<tick && b.Result==null) b.Step();
    }

    [Theory]
    [InlineData(0,1.6,2.2)]
    [InlineData(10,1.4,1.8)]
    [InlineData(20,1.2,1.4)]
    [InlineData(30,1,1)]
    [InlineData(100,1,1)]
    public void SurpriseFadesButPhysicalRearAndFlankRemain(int ticks,double side,double rear)
    {
        Assert.Equal((1-side)/.3,DuelRules.Position(Math.PI/2,0,ticks),8);
        Assert.Equal((1-rear)/.3,DuelRules.Position(Math.PI,0,ticks),8);
        Assert.Equal(-2,DuelRules.Position(0,Math.PI/2,ticks),8);
        Assert.Equal(-4,DuelRules.Position(Math.PI,Math.PI,ticks),8);
    }

    [Fact]
    public void ThreeSpacedAttackersAndNoFourth()
    {
        var slots=new FlexibleMarch.AttackSlots();
        Assert.Equal(1,slots.Claim(new(1,0),0));
        Assert.Equal(0,slots.Claim(new(1,.2),0));
        Assert.Equal(2,slots.Claim(new(0,1),0));
        Assert.Equal(3,slots.Claim(new(-1,0),0));
        Assert.Equal(0,slots.Claim(new(0,-1),0));
        Assert.Equal(1,slots.Claim(new(0,-1),1));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    public void OneDefenderCanStrikeOnceAgainstThreeIndependentTimers(int fatigue)
    {
        var setup=Contact(.9,1.54);
        // Four blue front files can reach the same red soldier. Schedule the
        // three strikes at ticks 10, 12 and 14. Red shares one of those timers.
        var tape=setup.RandomDraws!;
        tape[0]=0; tape[1]=.1; tape[2]=.2; tape[3]=.3;
        var b=(setup with {Units=[setup.Units[0] with {Fatigue=fatigue},setup.Units[1] with {Strength=1}]}).Create();
        int mutual=0,oneWay=0;
        b.Metrics.ObserveStrike=(_,odds)=>{if (odds.Mutual) mutual++; else oneWay++;};
        Until(b,10);
        Assert.Equal(0,b.Metrics.MeleeExchanges);
        Assert.Equal(40,b.Metrics.MeleeFighterTicks);
        Until(b,11);
        Assert.InRange(b.Metrics.MeleeExchanges,1,2);
        Assert.Equal(0,b.Metrics.SecondaryAttacks);
        Until(b,13);
        Assert.Equal(1,b.Metrics.SecondaryAttacks);
        Assert.Equal(0,b.Metrics.ThirdAttacks);
        Until(b,15);
        Assert.Equal(1,b.Metrics.ThirdAttacks);
        Assert.Equal(4,b.Metrics.MeleeExchanges);
        Until(b,20);
        Assert.Equal(4,b.Metrics.MeleeExchanges);
        Assert.Equal(2,mutual);
        Assert.Equal(2,oneWay);
        Assert.Equal(0,b.Metrics.Casualties);
    }

    [Fact]
    public void ThirdAttackerCanDeliverTheOnlyLethalStrike()
    {
        var setup=Contact(.9,1.54);
        var tape=setup.RandomDraws!;
        tape[0]=0; tape[1]=.1; tape[2]=.2; tape[3]=.3;
        // The first two miss and draw new delays. Only the third rolls zero.
        tape[7]=0;
        var b=(setup with {Units=[setup.Units[0],setup.Units[1] with {Strength=1}]}).Create();
        Until(b,14);
        Assert.Equal(0,b.Metrics.ExchangeLosses);
        Until(b,20);
        Assert.Equal(1,b.Metrics.ThirdAttacks);
        Assert.Equal(4,b.Metrics.MeleeExchanges);
        Assert.Equal(1,b.Unit(0)!.DamageInflicted);
        Assert.Equal(0,b.Unit(1)!.Strength);
    }

    [Fact]
    public void SimultaneousHitsRemoveOneVictimWithoutAFreeReturnKill()
    {
        var setup=Contact(0,1.54);
        var b=(setup with {Units=[setup.Units[0],setup.Units[1] with {Strength=1}]}).Create();
        Until(b,11);
        Assert.Equal(4,b.Metrics.MeleeExchanges);
        Assert.Equal(1,b.Metrics.ExchangeLosses);
        Assert.Equal(1,b.Unit(0)!.DamageInflicted);
        Assert.Equal(0,b.Unit(1)!.DamageInflicted);
        Assert.Equal(0,b.Unit(1)!.Strength);
        Assert.Equal(240,b.Unit(0)!.Strength);
    }

    [Fact]
    public void TrialIsOptInOutsideInfantryPractice()
    {
        Assert.Equal(InfantryMeleeMode.Exchanges,new ScenarioDefinition().InfantryMelee);
        Assert.Equal(InfantryMeleeMode.Exchanges,CombatScenarios.Get(Line).InfantryMelee);
        Assert.Equal(InfantryMeleeMode.Exchanges,CombatScenarios.Get("scythemen-test:infantry").InfantryMelee);
        Assert.Equal(InfantryMeleeMode.Exchanges,CombatScenarios.Get("scythemen-test:artillery").InfantryMelee);
        Assert.Equal(InfantryMeleeMode.Exchanges,CombatScenarios.Get(Line+":pulse").InfantryMelee);
        Assert.Equal(InfantryMeleeMode.Grouped,CombatScenarios.Get(Line+":grouped").InfantryMelee);
        Assert.Throws<ArgumentException>(()=>CombatScenarios.Get(Line+":invalid"));
    }

    [Fact]
    public void ScythemenCanExchangeWithLooseInfantry()
    {
        var b=CombatScenarios.Get("scythemen-test:austrian_girardoni_jagers").Create();
        b.Issue(new(0,new(OrderKind.HoldFire)));
        Until(b,1200);
        Assert.True(b.Metrics.MeleeExchanges>0);
        Assert.True(b.Metrics.ExchangeLosses>0);
    }

    [Fact]
    public void SameContactUntilFirstRollAndNoGuaranteedDeaths()
    {
        // Constant 0.5 schedules all individual opportunities at 2 s and
        // selects the no-loss outcome. Compare the exact same contact window.
        var setup=Contact();
        var b=setup.Create();
        var grouped=(setup with {InfantryMelee=InfantryMeleeMode.Grouped}).Create();
        for (int i=0;i<20;i++)
        {
            b.Step(); grouped.Step();
            Assert.Equal(b.Metrics.MeleeFighterTicks,grouped.Metrics.MeleeFighterTicks);
            Assert.Equal(0,b.Metrics.MeleeExchanges+grouped.Metrics.MeleeExchanges);
        }
        double morale=b.Unit(0)!.Morale;
        b.Step(); grouped.Step();
        Assert.True(b.Metrics.MeleeExchanges>0);
        Assert.Equal(b.Metrics.MeleeFighterTicks,grouped.Metrics.MeleeFighterTicks);
        Assert.Equal(0,b.Metrics.Casualties);
        Assert.True(b.Unit(0)!.Morale<morale);
        Assert.InRange(morale-b.Unit(0)!.Morale,0,4);
        Assert.True(grouped.Metrics.ExchangeLosses>0);
    }

    [Fact]
    public void DueOpportunitiesRemoveOnlyExposedIdentitiesAfterExternalLoss()
    {
        var b=Contact(0).Create();
        var a=b.March(0)!;
        var d=b.March(1)!;
        Until(b,10);
        Assert.True(b.Metrics.MeleeFighterTicks>0);
        Assert.Equal(0,b.Metrics.Casualties);
        // A separate weapon takes the first man from the closest file.
        int front=Enumerable.Range(0,d.Count).MinBy(i=>d.PositionAt(i).X);
        Assert.True(d.RemoveSoldier(d.IdentityAt(front)));
        b.Unit(1)!.Strength--;
        var attackingPositions=Enumerable.Range(0,a.Count).Select(a.PositionAt).ToArray();
        var before=Enumerable.Range(0,d.Count).ToDictionary(d.IdentityAt,d.PositionAt);
        b.Step();
        var survivors=Enumerable.Range(0,d.Count).Select(d.IdentityAt).ToHashSet();
        Assert.Equal(d.Count,survivors.Count);
        Assert.Equal(d.Count,b.Unit(1)!.Strength);
        Assert.True(b.Metrics.ExchangeLosses>0);
        Assert.Equal(before.Count-d.Count,b.Unit(0)!.DamageInflicted);
        Assert.Equal(240-a.Count,b.Unit(1)!.DamageInflicted);
        Assert.Equal(before.Count-d.Count+240-a.Count,b.Metrics.ExchangeLosses);
        Assert.InRange(b.Metrics.ExchangeLosses,1,b.Metrics.MeleeExchanges);
        foreach (var (id,p) in before)
            if (!survivors.Contains(id))
                Assert.Contains(attackingPositions,q=>(q-p).Length<=1.65+.24);
    }

    [Theory]
    [InlineData(InfantryMeleeMode.Grouped)]
    [InlineData(InfantryMeleeMode.Exchanges)]
    public void DisengagementCancelsOnlyOutgoingAttacksAndSeparationEndsIncomingOnes(InfantryMeleeMode mode)
    {
        var b=(Contact(0) with {InfantryMelee=mode}).Create();
        Until(b,9);
        Assert.True(b.Metrics.MeleeFighterTicks>0);
        b.Issue(new(0,new(OrderKind.Disengage,new(210,200))));
        Until(b,11);
        // The individual attacks fall due while the withdrawing files are
        // still in reach. The grouped attack is due after they get clear.
        Assert.Equal(mode==InfantryMeleeMode.Exchanges,b.Unit(0)!.MeleeLosses>0);
        var attacks=b.Metrics.MeleeExchanges;
        Until(b,50);
        Assert.Equal(attacks,b.Metrics.MeleeExchanges);
        Assert.Equal(0,b.Unit(1)!.MeleeLosses);
    }

    [Fact]
    public void MoveDoesNotCancelTheOpponentsPendingStrike()
    {
        var b=Contact(0,1.54).Create();
        Until(b,9);
        var mover=b.Unit(1)!;
        b.Issue(new(1,new(OrderKind.Move,mover.Position)));
        Until(b,11);
        Assert.Equal(OrderKind.Move,mover.Order.Kind);
        Assert.True(mover.MeleeLosses>0);
        Assert.Equal(0,b.Unit(0)!.MeleeLosses);
    }

    [Fact]
    public void ClosingDistanceAloneCannotStartAnExchange()
    {
        var b=Contact(0,5.9).Create();
        Until(b,5);
        Assert.Equal(1,b.Combat.EngagementCount);
        Assert.Equal(0,b.Metrics.MeleeFighterTicks);
        Assert.Equal(0,b.Metrics.Casualties);
    }

    [Fact]
    public void TwoFrontsCannotDoubleSpendTheSameFiles()
    {
        var setup=Contact();
        var other=setup.Units[1] with {Id=2,Position=new(298,200),Facing=0,Order=new(OrderKind.Hold,Facing:0)};
        var b=(setup with {Units=[..setup.Units,other]}).Create();
        Until(b,20);
        double morale=b.Unit(0)!.Morale;
        b.Step();
        Assert.Equal(2,b.Combat.EngagementCount);
        Assert.InRange(b.Metrics.MeleeExchanges,242,720);
        Assert.InRange(b.Metrics.MeleeFighterTicks,242*21,720*21);
        Assert.InRange(morale-b.Unit(0)!.Morale,2,6);
        Assert.Equal(0,b.Metrics.Casualties);
    }

    [Fact]
    public void RoutBeforeDueTickInvalidatesBothAttacks()
    {
        var b=Contact(0).Create();
        Until(b,9);
        Assert.True(b.Metrics.MeleeFighterTicks>0);
        b.Unit(1)!.Morale=0;
        b.Unit(1)!.State=MoraleState.Routing;
        Until(b,12);
        Assert.Equal(0,b.Metrics.MeleeExchanges);
        Assert.Equal(0,b.Metrics.Casualties);
    }

    [Fact]
    public void DefendersRoundTheEndOfANarrowAttackAndReturnAfterItLeaves()
    {
        var setup=Contact(.9,2.4);
        var b=(setup with {Units=[..setup.Units, setup.Units[0] with {Id=2,Position=new(100,200)}]}).Create();
        var attack=b.March(0)!;
        var defence=b.March(1)!;
        // Leave four files, two deep, on one wing. The middle of the
        // holding line should stay put while the nearby files come round.
        var keep=Enumerable.Range(0,attack.Count)
            .Where(i=>Math.Abs(attack.PositionAt(i).Y-234.5)<1.5).Select(attack.IdentityAt).ToHashSet();
        Assert.Equal(8,keep.Count);
        foreach (var id in Enumerable.Range(0,attack.Count).Select(attack.IdentityAt).Except(keep).ToArray())
            Assert.True(attack.RemoveSoldier(id));
        b.Unit(0)!.Strength=attack.Count;
        attack.UpdateSharedExtent();
        var posts=Enumerable.Range(0,defence.Count).Select(defence.PositionAt).ToArray();
        b.Issue(new(0,new(OrderKind.Charge,TargetId:1)));
        int wrapped=0;
        double farthest=0;
        for (int tick=0;tick<120;tick++)
        {
            b.Step();
            int current=0;
            double edge=Enumerable.Range(0,attack.Count).Min(i=>attack.PositionAt(i).X);
            for (int i=0;i<defence.Count;i++)
            {
                var p=defence.PositionAt(i);
                var home=posts[defence.IdentityAt(i)];
                if (home.Y<210) Assert.Equal(home,p);
                farthest=Math.Max(farthest,(p-home).Length);
                if (defence.AttackingAt(i,b.Tick-1) && p.X<edge) current++;
            }
            wrapped=Math.Max(wrapped,current);
        }
        Assert.InRange(farthest,6,15.3);
        Assert.True(wrapped>=2,$"Only {wrapped} soldiers engaged behind the attack");
        Assert.Equal(0,b.Metrics.Casualties);
        b.Unit(0)!.Withdrawn=true;
        Until(b,400);
        Assert.Equal(OrderKind.Hold,b.Unit(1)!.Order.Kind);
        Assert.All(b.Unit(1)!.Companies!,c=>Assert.True(c.Formed));
    }

    [Fact]
    public void WallBetweenCloseFilesBlocksExchanges()
    {
        var b=(Contact(0,11) with {Terrain=new([],[],new(Buildings:
            [new("north",new(305.5,170),0,60,2,4,3),new("south",new(305.5,230),0,60,2,4,3)]))}).Create();
        Until(b,50);
        Assert.Equal(0,b.Metrics.MeleeFighterTicks);
        Assert.Equal(0,b.Metrics.Casualties);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    public void ChargeHasOneImpactAndReproducibleStaggeredExchanges(int angle)
    {
        var setup=CombatScenarios.Get($"line-test:infantry:{angle}:60");
        static (int[],long) Run(ScenarioDefinition setup)
        {
            var b=setup.Create();
            b.Issue(new(0,new(OrderKind.Charge,TargetId:1)));
            var cadence=new List<int>();
            while (b.Tick<430 && b.Result==null)
            {
                long n=b.Metrics.MeleeExchanges;
                b.Step();
                if (b.Metrics.MeleeExchanges>n) cadence.Add(b.Tick);
            }
            var m=b.Metrics;
            Assert.True(cadence.Count>30);
            Assert.True(m.SecondaryAttacks>0 && m.ThirdAttacks>0);
            Assert.True(m.SecondaryAttacks+m.ThirdAttacks<m.MeleeExchanges);
            Assert.InRange(m.ChargeImpacts,0,1);
            Assert.Equal(m.Casualties,m.ImpactCasualties+m.ExchangeLosses);
            foreach (var u in b.Units)
            {
                Assert.Equal(u.Strength,b.March(u.Id)!.Count);
                Assert.Equal(u.Strength,u.Companies!.Sum(c=>c.Strength));
            }
            return (cadence.ToArray(),m.ExchangeLosses);
        }
        var a=Run(setup);
        var b=Run(setup);
        Assert.Equal(a.Item1,b.Item1);
        Assert.Equal(a.Item2,b.Item2);
    }
}
