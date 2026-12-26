using Quiberon.Simulation;
using Xunit;

public class MountedExchangeTests
{
    private static BattleSimulation Ground(string name, Formation formation=Formation.Line)
    {
        var setup=CombatScenarios.Get("line-test:"+name);
        setup.Units[0]=setup.Units[0] with {Formation=formation};
        var battle=(setup with {Seed=17}).Create();
        battle.Issue(new(0,new(battle.Unit(0)!.Archetype.Category==UnitCategory.Cavalry ?
            OrderKind.Attack : OrderKind.Charge,TargetId:1)));
        return battle;
    }

    private static void Until(BattleSimulation b,int tick)
    {
        while (b.Tick<tick && b.Result==null) b.Step();
    }

    [Theory]
    [InlineData(90)]
    [InlineData(-90)]
    public void BatteryFlankChargeReachesGunnersBeforeSwitchingToMelee(int angle)
    {
        var setup=CombatScenarios.Get($"line-test:commonwealth_national_cavalry:{angle}:100");
        setup.Units[1]=setup.Units[1] with {Archetype="artillery"};
        var b=(setup with {Seed=17}).Create();
        var riders=b.Unit(0)!;
        var battery=b.March(1)!;
        b.Issue(new(0,new(OrderKind.Attack,TargetId:1)));
        while (b.Tick<180 && b.Metrics.ChargeImpacts==0)
        {
            var crew=battery.BatteryCrew()!;
            b.Step();
            if (b.Metrics.ChargeImpacts==0)
                Assert.NotEqual(CavalryState.Melee,riders.CavalryState);
            else
                Assert.Contains(b.March(0)!.Snapshot(),horse=>
                    crew.Any(gunner=>(horse.Position-gunner.Position).Length<=2.4));
        }
        Assert.Equal(1,b.Metrics.ChargeImpacts);
        Assert.True(riders.ChargeLastMomentum>0);
        Assert.Equal(0,b.Metrics.MeleeExchanges);
        Until(b,b.Tick+70);
        Assert.Equal(1,b.Metrics.ChargeImpacts);
    }

    [Fact]
    public void MountedFilesSpreadAroundAnAngledBatteryAndEngageTheRearCrew()
    {
        // Isolate the Vistula flank approach from terrain and campaign map edits.
        // The near rear corner of the crew lies beyond the gun carriage bounds.
        var setup=CombatScenarios.Get("line-test:commonwealth_national_cavalry:90:100");
        const double facing=46*Math.PI/180;
        var centre=new Vec2(350,200);
        var forward=Vec2.Direction(facing);
        var flank=new Vec2(-forward.Y,forward.X);
        setup.Units[0]=setup.Units[0] with {Position=centre+flank*100,Facing=facing-Math.PI/2,
            Order=new(OrderKind.Hold,Facing:facing-Math.PI/2)};
        setup.Units[1]=setup.Units[1] with {Archetype="artillery",Position=centre,Facing=facing,
            Order=new(OrderKind.Hold,Facing:facing)};
        var b=(setup with {Seed=17}).Create();
        b.Issue(new(0,new(OrderKind.Attack,TargetId:1)));
        while (b.Tick<180 && b.Metrics.ChargeImpacts==0) b.Step();
        Assert.Equal(1,b.Metrics.ChargeImpacts);
        var riders=b.March(0)!;
        int broadFront=0, rearContact=0;
        for (int tick=0;tick<180 && b.Result==null;tick++)
        {
            b.Step();
            int attacking=0, rear=0;
            for (int i=0;i<riders.Count;i++)
            {
                if (!riders.AttackingAt(i,b.Tick-1)) continue;
                attacking++;
                var offset=riders.PositionAt(i)-centre;
                if (offset.Dot(flank)>10 && offset.Dot(forward)<-2) rear++;
            }
            if (attacking>=12) broadFront++;
            if (rear>=2) rearContact++;
        }
        Assert.True(broadFront>=50,$"Only {broadFront} ticks with files fighting around the battery");
        Assert.True(rearContact>=50,$"Only {rearContact} ticks engaging the rear corner");
        Assert.Equal(1,b.Metrics.ChargeImpacts);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(70)]
    public void RidersKeepContactAfterImpactOnAMovingBattery(int distance)
    {
        var setup=CombatScenarios.Get("line-test:commonwealth_national_cavalry:180:100");
        // A disordered charge leaves enough survivors to test continued contact.
        setup.Units[0]=setup.Units[0] with {Position=new(320-distance,200),Cohesion=65};
        setup.Units[1]=setup.Units[1] with {Position=new(320,200),Archetype="artillery"};
        var b=(setup with {Seed=17}).Create();
        b.Issue(new(0,new(OrderKind.Attack,TargetId:1)));
        b.Issue(new(1,new(OrderKind.Move,new(550,200))));
        while (b.Tick<160 && b.Metrics.ChargeImpacts==0) b.Step();
        Assert.Equal(1,b.Metrics.ChargeImpacts);
        var guns=b.Unit(1)!;
        double start=guns.Position.X;
        Until(b,b.Tick+35);
        long first=b.Metrics.MeleeExchanges;
        Assert.True(first>0);
        var riders=b.March(0)!;
        for (int tick=0;tick<40;tick++)
        {
            b.Step();
            Assert.Equal(CavalryState.Melee,b.Unit(0)!.CavalryState);
            Assert.Contains(Enumerable.Range(0,riders.Count),i=>riders.AttackingAt(i,b.Tick-1));
        }
        Assert.True(guns.Position.X>start+6);
        Assert.True(b.Metrics.MeleeExchanges>first);
        Assert.Equal(1,b.Metrics.ChargeImpacts);
    }

    [Theory]
    [InlineData(InfantryMeleeMode.Exchanges)]
    [InlineData(InfantryMeleeMode.Grouped)]
    public void BatteryWithOutstandingMoveOrderRemainsVulnerableToNewStrikes(InfantryMeleeMode mode)
    {
        var setup=CombatScenarios.Get("line-test:commonwealth_national_cavalry:90:100");
        setup.Units[1]=setup.Units[1] with {Archetype="artillery"};
        var b=(setup with {Seed=17,InfantryMelee=mode}).Create();
        var battery=b.Unit(1)!;
        b.Issue(new(0,new(OrderKind.Attack,TargetId:1)));
        Until(b,155);
        Assert.True(b.Combat.IsEngaged(b.Unit(0)!,battery));
        // Isolate order eligibility from any distance gained by retreating.
        b.Issue(new(1,new(OrderKind.Move,battery.Position)));
        Until(b,190); // All pre-order strike timers have now expired.
        var previous=b.Metrics.MeleeExchanges;
        Until(b,240);
        Assert.Equal(OrderKind.Move,battery.Order.Kind);
        Assert.True(b.Metrics.MeleeExchanges>previous);
        Assert.Equal(1,b.Metrics.ChargeImpacts);
    }

    [Theory]
    [InlineData(0, 48)]
    [InlineData(.999,0)]
    public void OnlyTheContactedRankCanFallAndAMissIsSpent(double roll,int expected)
    {
        var setup=CombatScenarios.Get("line-test:cavalry:180:100");
        var b=(setup with {RandomDraws=Enumerable.Repeat(roll,10000).ToArray()}).Create();
        b.Issue(new(0,new(OrderKind.Attack,TargetId:1)));
        var home=b.March(1)!.Snapshot();
        while (b.Tick<180 && b.Metrics.ChargeImpacts==0) b.Step();
        Assert.Equal(1,b.Metrics.ChargeImpacts);
        // A rear charge reaches the staff before the two fighting ranks.
        // Test contact at the actual impact tick of each incoming file.
        var before=home;
        int first=b.Tick;
        for (int tick=0;tick<10;tick++)
        {
            var after=b.March(1)!.Snapshot();
            var survivors=after.Select(s=>s.Identity).ToHashSet();
            var fallen=before.Where(s=>!survivors.Contains(s.Identity)).ToArray();
            var riders=b.March(0)!.Snapshot();
            foreach (var victim in fallen)
            {
                Assert.True(home[victim.Identity].Position.X<350);
                if (b.Tick==first) Assert.NotEqual(CompanyPost.Private,victim.Post);
                Assert.Contains(riders,horse=>
                {
                    var delta=victim.Position-horse.Position;
                    // The defender can take a final contact step of up to .12 m.
                    return delta.X>0 && Math.Abs(delta.Y)<=1.05 && delta.Length<=2.52;
                });
            }
            if (tick==0 && expected>0) Assert.NotEmpty(fallen);
            before=after;
            if (tick<9) b.Step();
        }
        Assert.Equal(expected,home.Length-before.Length);
        Assert.Equal(expected,b.Metrics.ImpactCasualties);
        Assert.Equal(1,b.Metrics.ChargeImpacts);
    }

    [Theory]
    [InlineData(178)]
    [InlineData(170)]
    [InlineData(165)]
    [InlineData(-165)]
    [InlineData(155)]
    [InlineData(-155)]
    public void TrailingSquadronsFinishTheSameChargeAtAnAngle(int angle)
    {
        var b=Ground($"cavalry:{angle}:100");
        var riders=b.March(0)!;
        var fighters=Enumerable.Range(0,4).Select(_=>new HashSet<int>()).ToArray();
        while (b.Tick<180 && b.Metrics.ChargeImpacts==0) b.Step();
        long first=b.Metrics.ImpactCasualties;
        Assert.InRange(first,0,14);
        int start=b.Tick;
        while (b.Tick<start+40 && b.Result==null)
        {
            b.Step();
            for (int i=0;i<riders.Count;i++)
                if (riders.AttackingAt(i,b.Tick-1))
                    fighters[riders.CompanyAt(i)].Add(riders.IdentityAt(i));
        }
        Assert.All(fighters,group=>Assert.True(group.Count>=8,$"Only {group.Count} riders reached the fight"));
        Assert.True(b.Metrics.ImpactCasualties>first);
        Assert.Equal(1,b.Metrics.ChargeImpacts);
        Assert.Equal(1,b.Metrics.ChargeSuccesses);
        Assert.Single(b.Events,e=>e.Kind=="charge_impact");
        Assert.Single(b.Events,e=>e.Kind=="breakthrough");
    }

    [Theory]
    [InlineData(165,60,OrderKind.Charge)]
    [InlineData(-165,100,OrderKind.Attack)]
    public void ObliqueHitsOnlyRemovePeopleReachedOnThatTick(int angle,int distance,OrderKind order)
    {
        // Delay ordinary attacks so the whole charge can be inspected.
        var setup=CombatScenarios.Get($"line-test:cavalry:{angle}:{distance}");
        var b=(setup with {RandomDraws=Enumerable.Repeat(.5,10000).ToArray()}).Create();
        var red=b.March(1)!;
        var riders=b.March(0)!;
        b.Issue(new(0,new(order,TargetId:1)));
        int batches=0;
        while (b.Tick<180 && b.Result==null)
        {
            var before=red.Snapshot();
            long losses=b.Metrics.ImpactCasualties;
            b.Step();
            if (losses!=b.Metrics.ImpactCasualties)
            {
                batches++;
                var alive=red.Snapshot().Select(s=>s.Identity).ToHashSet();
                var fallen=before.Where(s=>!alive.Contains(s.Identity)).ToArray();
                Assert.Equal(b.Metrics.ImpactCasualties-losses,fallen.Length);
                var horses=riders.Snapshot();
                foreach (var victim in fallen)
                    Assert.Contains(horses,h=>(victim.Position-h.Position).Length<=2.4+.12);
            }
            if (b.Metrics.ChargeImpacts>0 && !riders.FinishingCharge(1)) break;
        }
        Assert.True(batches>=4);
        Assert.Equal(1,b.Metrics.ChargeImpacts);
        Assert.Equal(0,b.Metrics.MeleeExchanges);
        Assert.Equal(b.Metrics.ImpactCasualties,240-red.Count);
    }

    [Fact]
    public void RedirectCancelsTheUnfinishedFiles()
    {
        var b=Ground("cavalry:155:100");
        while (b.Tick<180 && b.Metrics.ChargeImpacts==0) b.Step();
        var m=b.March(0)!;
        Assert.True(m.FinishingCharge(1));
        long first=b.Metrics.ImpactCasualties;
        b.Issue(new(0,new(OrderKind.Disengage,new(130,200))));
        Until(b,b.Tick+50);
        Assert.False(m.FinishingCharge(1));
        Assert.Equal(first,b.Metrics.ImpactCasualties);
    }

    [Fact]
    public void MixedAttackersNeedRoomForBothBodies()
    {
        var slots=new FlexibleMarch.AttackSlots();
        Assert.Equal(1,slots.Claim(new(0,0),1,1.35));
        Assert.Equal(0,slots.Claim(new(0,.9),1));
        Assert.Equal(2,slots.Claim(new(0,1),1));
        Assert.Equal(0,slots.Claim(new(1.3,0),1,1.35));
        Assert.Equal(3,slots.Claim(new(1.36,0),1,1.35));
    }

    [Theory]
    [InlineData("cavalry:90:100")]
    [InlineData("cavalry:0:100:cavalry")]
    [InlineData("cavalry:90:100:grouped")]
    public void OneImpactThenOnlyLocalAttacks(string scenario)
    {
        var b=Ground(scenario);
        var footOrHorse=b.Unit(1)!;
        var riders=b.March(0)!;
        var seen=new HashSet<int>();
        var moving=new HashSet<int>();
        var strides=new double[b.Unit(0)!.MaximumStrength];
        var lastDefenders=b.March(1)!.Snapshot().ToDictionary(s=>s.Identity,s=>s.Position);
        while (b.Tick<330 && b.Result==null)
        {
            var before=riders.Snapshot().ToDictionary(s=>s.Identity);
            var defenders=b.March(1)!.Snapshot();
            b.Step();
            var other=b.March(1)!;
            for (int i=0;i<riders.Count;i++)
            {
                int id=riders.IdentityAt(i);
                var previous=before[id];
                double travelled=(riders.PositionAt(i)-previous.Position).Length;
                if (riders.AssaultOpponentAt(i) is int opponent)
                {
                    if (travelled>.001) moving.Add(riders.CompanyAt(i));
                    // A moving target can draw the horse out of a walk.
                    // Above a trot only existing forward momentum can be spent.
                    bool local=defenders.Any(d=>(d.Position-previous.Position).LengthSquared<=36);
                    var target=defenders.First(d=>d.Identity==opponent);
                    bool retreating=(target.Position-lastDefenders[opponent]).Dot(target.Position-previous.Position)>0;
                    double limit=local && !retreating ? .28 : .55;
                    if (!local && b.Tick-1-b.Unit(0)!.ChargeImpactTick<=35)
                        limit=Math.Max(limit,strides[id]-.06);
                    Assert.InRange(travelled,0,limit+.000001);
                    Assert.InRange(Math.Abs(Vec2.AngleDelta(previous.Facing,riders.FacingAt(i))),0,.110001);
                }
                strides[id]=travelled;
                if (!riders.AttackingAt(i,b.Tick-1)) continue;
                seen.Add(riders.CompanyAt(i));
                // A just-killed victim has already left the grid.
                if (b.Tick<=b.Unit(0)!.ChargeImpactTick+9)
                {
                    double reach=footOrHorse.Archetype.Category==UnitCategory.Cavalry ? 3 : 2.4;
                    Assert.Contains(Enumerable.Range(0,other.Count),j=>(riders.PositionAt(i)-other.PositionAt(j)).Length<=reach);
                }
            }
            foreach (var d in defenders) lastDefenders[d.Identity]=d.Position;
        }
        Assert.Equal(4,seen.Count);
        Assert.True(moving.Count>0);
        Assert.Equal(1,b.Metrics.ChargeImpacts);
        Assert.True(b.Metrics.MeleeExchanges>0);
        // A faster rout can bring the first pursuit strikes into this window.
        Assert.Equal(b.Metrics.Casualties,b.Metrics.ImpactCasualties+b.Metrics.ExchangeLosses+
            b.Metrics.PursuitCasualties+b.Metrics.PursuitLosses);
        var repeat=Ground(scenario);
        Until(repeat,b.Tick);
        Assert.Equal(riders.Snapshot(),repeat.March(0)!.Snapshot());
        Assert.Equal(b.Metrics.MeleeExchanges,repeat.Metrics.MeleeExchanges);
    }

    [Theory]
    [InlineData("cavalry:0:100")]
    [InlineData("cavalry:0:100:square")]
    public void RecoilPreservesApproachAndImpactButSuspendsLocalFighting(string scenario)
    {
        var b=Ground(scenario);
        var previous=Ground(scenario+":grouped");
        while (b.Tick<180 && b.Metrics.ChargeImpacts==0)
        {
            b.Step();
            previous.Step();
            Assert.Equal(previous.Unit(0)!.Position,b.Unit(0)!.Position);
            Assert.Equal(previous.Unit(0)!.Fatigue,b.Unit(0)!.Fatigue);
        }
        Assert.Equal(1,b.Metrics.ChargeImpacts);
        // Both timing options share rider impacts and recoil.
        Assert.Equal(previous.Metrics.ImpactMomentum,b.Metrics.ImpactMomentum);
        Assert.Equal(previous.Metrics.ImpactMoraleShock,b.Metrics.ImpactMoraleShock);
        Assert.Equal(b.Metrics.ImpactCasualties,b.Unit(1)!.MeleeLosses);
        Assert.Equal(CavalryState.Recoil,b.Unit(0)!.CavalryState);
        Until(b,b.Tick+30);
        Assert.Equal(0,b.Metrics.MeleeFighterTicks);
        Until(b,400);
        Assert.Equal(1,b.Metrics.ChargeImpacts);
        Assert.True(b.Metrics.MeleeExchanges>0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RoutOrExplicitWithdrawalEndsMountedAssault(bool rout)
    {
        var b=Ground("cavalry:90:100");
        Until(b,115);
        Assert.True(b.Metrics.MeleeFighterTicks>0);
        var count=b.Metrics.MeleeExchanges;
        if (rout)
        {
            b.Unit(1)!.Morale=0;
            b.Unit(1)!.State=MoraleState.Routing;
        }
        else
        {
            b.Issue(new(0,new(OrderKind.Disengage,new(130,200))));
            // Defenders can finish a strike while a withdrawing horse is
            // still in reach. Only the riders must stop attacking at once.
            var riders=b.March(0)!;
            while (b.Tick<130 && b.Result==null)
            {
                b.Step();
                Assert.DoesNotContain(Enumerable.Range(0,riders.Count),i=>riders.AttackingAt(i,b.Tick-1));
            }
            count=b.Metrics.MeleeExchanges;
        }
        Until(b,145);
        Assert.Equal(count,b.Metrics.MeleeExchanges);
        Assert.Equal(1,b.Metrics.ChargeImpacts);
        Assert.DoesNotContain(Enumerable.Range(0,b.March(0)!.Count),i=>b.March(0)!.AssaultOpponentAt(i)!=null);
        if (rout) Assert.Contains(b.Events,e=>e.Kind=="pursuit_start");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(-90)]
    public void SquareFightsOnTheApproachedFaceAndKeepsItsPosts(int angle)
    {
        var b=Ground($"infantry:{angle}:100:square");
        var square=b.March(1)!;
        var home=square.Snapshot();
        var face=(angle/90+4)%4;
        var defenders=new HashSet<int>();
        while (b.Tick<590 && b.Result==null)
        {
            b.Step();
            for (int i=0;i<square.Count;i++)
            {
                if (square.AttackingAt(i,b.Tick-1)) defenders.Add(square.CompanyAt(i));
                Assert.True((home[square.IdentityAt(i)].Position-square.PositionAt(i)).Length<.01);
            }
        }
        Assert.Contains(face,defenders);
        Assert.True(b.Metrics.MeleeExchanges>0);
    }

    [Theory]
    [InlineData("infantry:0:100",14)]
    [InlineData("cavalry:90:100",8)]
    public void ColumnFeedsFromItsHead(string scenario,int upper)
    {
        var b=Ground(scenario,Formation.Column);
        var files=b.March(0)!;
        var first=new HashSet<int>();
        var later=new HashSet<int>();
        int peak=0;
        while (b.Tick<540 && b.Result==null && b.Metrics.MeleeFighterTicks==0) b.Step();
        int start=b.Tick;
        while (b.Tick-start<250 && b.Result==null)
        {
            int active=0;
            for (int i=0;i<files.Count;i++)
            {
                if (!files.AttackingAt(i,b.Tick-1)) continue;
                Assert.Equal(0,files.CompanyAt(i));
                (b.Tick==start?first:later).Add(files.IdentityAt(i));
                active++;
            }
            peak=Math.Max(peak,active);
            if (b.Tick==start)
            {
                // Make a vacancy explicitly instead of relying on the
                // defender happening to win a duel for this seed.
                Assert.NotEmpty(first);
                foreach (int id in first)
                {
                    Assert.True(files.RemoveSoldier(id));
                    b.Unit(0)!.Strength--;
                }
            }
            b.Step();
        }
        Assert.InRange(peak,1,upper);
        Assert.True(b.Metrics.MeleeExchanges>0);
        Assert.NotEmpty(later.Except(first));
    }

    [Fact]
    public void MountedAssaultKeepsTheBridgeLane()
    {
        var setup=CombatScenarios.Get("line-test:cavalry:0:200");
        var map=new EnvironmentDefinition(
            Rivers:[new("river","River",[new(300,0),new(300,400)],42)],
            Crossings:[new("bridge","river",new(300,200),0,65,16)]);
        setup.Units[1]=setup.Units[1] with { Position=new(337,200) };
        var b=(setup with { Terrain=new([],[],map) }).Create();
        b.Issue(new(0,new(OrderKind.Attack,TargetId:1,ViaCrossing:"bridge")));
        var riders=b.March(0)!;
        bool onDeck=false,contact=false;
        double far=0;
        while (b.Tick<1600 && b.Result==null)
        {
            b.Step();
            for (int i=0;i<riders.Count;i++)
            {
                var point=riders.PositionAt(i);
                far=Math.Max(far,point.X);
                if (point.X is <279 or >321) continue;
                onDeck=true;
                Assert.NotNull(b.Terrain.Environment.CrossingAt(point));
                Assert.Null(riders.AssaultOpponentAt(i));
            }
            contact|=b.Combat.EngagementCount>0;
        }
        Assert.True(onDeck);
        Assert.True(contact,$"farthest {far} {b.Unit(0)!.Navigation.Status} {riders.State} {b.Unit(0)!.CavalryState}");
    }

    [Fact]
    public void FilesClosePromptlyAgainstANarrowDefender()
    {
        var b=Ground("infantry:0:100:column");
        while (b.Tick<400 && b.Combat.EngagementCount==0) b.Step();
        Until(b,b.Tick+40);
        Assert.True(b.Metrics.MeleeFighterTicks>0);
    }

    [Fact]
    public void HoldingRidersCanCloseOnAnInfantryAttackAndReturnToTheirPosts()
    {
        var setup=CombatScenarios.Get("line-test:infantry:90:100:cavalry");
        // Isolate the return to individual posts from deaths in those files.
        var b=(setup with {RandomDraws=Enumerable.Repeat(.9,50000).ToArray(),
            Units=[..setup.Units,setup.Units[0] with {Id=2,Position=new(90,200)}]}).Create();
        b.Issue(new(0,new(OrderKind.Charge,TargetId:1)));
        var horses=b.March(1)!;
        var posts=horses.Snapshot().ToDictionary(s=>s.Identity,s=>s.Position);
        bool closed=false;
        while (b.Tick<500 && b.Result==null && !closed)
        {
            b.Step();
            for (int i=0;i<horses.Count;i++)
                if (horses.AttackingAt(i,b.Tick-1) &&
                    (horses.PositionAt(i)-posts[horses.IdentityAt(i)]).Length>5.5) closed=true;
        }
        Assert.True(closed);
        Assert.Equal(OrderKind.Hold,b.Unit(1)!.Order.Kind);
        Assert.Equal(0,b.Unit(1)!.Charges);
        b.Unit(0)!.Withdrawn=true;
        Until(b,b.Tick+250);
        Assert.All(horses.Snapshot(),s=>Assert.InRange((s.Position-posts[s.Identity]).Length,0,.1));
    }

    [Theory]
    [InlineData("infantry")]
    [InlineData("cavalry")]
    public void DistantAttackersSeekOpeningsThenCloseToStrike(string type)
    {
        var b=Ground($"{type}:90:100");
        var attackers=b.March(0)!;
        var defenders=b.March(1)!;
        var distant=new HashSet<int>();
        var joined=new HashSet<int>();
        while (b.Tick<450 && b.Result==null && joined.Count<5)
        {
            b.Step();
            if (b.Combat.EngagementCount==0) continue;
            var targets=defenders.Snapshot().ToDictionary(s=>s.Identity,s=>s.Position);
            for (int i=0;i<attackers.Count;i++)
            {
                var id=attackers.IdentityAt(i);
                if (attackers.AttackingAt(i,b.Tick-1))
                {
                    if (distant.Contains(id)) joined.Add(id);
                    continue;
                }
                if (!distant.Contains(id) && attackers.AssaultOpponentAt(i) is { } opponent &&
                    targets.TryGetValue(opponent,out var goal) && (goal-attackers.PositionAt(i)).Length>7 &&
                    targets.Values.All(p=>(p-attackers.PositionAt(i)).LengthSquared>36))
                    distant.Add(id);
            }
        }
        Assert.True(joined.Count>=5,$"{joined.Count} of {distant.Count} distant {type} joined the fight");
    }

    [Fact]
    public void ReserveFilesWrapBothFacesOfAnInfantryLine()
    {
        var b=Ground("commonwealth_national_cavalry:90:100");
        var riders=b.March(0)!;
        var engaged=new HashSet<int>();
        int bothSides=0;
        while (b.Tick<180 && b.Metrics.ChargeImpacts==0) b.Step();
        for (int tick=0;tick<400 && b.Result==null;tick++)
        {
            b.Step();
            int left=0,right=0;
            for (int i=0;i<riders.Count;i++)
            {
                if (!riders.AttackingAt(i,b.Tick-1)) continue;
                engaged.Add(riders.IdentityAt(i));
                var p=riders.PositionAt(i);
                // Beyond the initial end of the line, on either side of it.
                if (p.X<315) continue;
                if (p.Y<199) left++;
                if (p.Y>201) right++;
            }
            if (left>=6 && right>=6) bothSides++;
        }
        Assert.True(engaged.Count>=60,$"Only {engaged.Count} distinct riders joined");
        Assert.True(bothSides>=50,$"Only {bothSides} ticks engaging both faces");
        Assert.Equal(1,b.Metrics.ChargeImpacts);
    }

    [Fact]
    public void PursueGunnersOnDryGroundUntilTheyReachTheirPlannedBridge()
    {
        var s=CombatScenarios.Get("line-test:commonwealth_national_cavalry:90:100");
        var map=new EnvironmentDefinition(
            Rivers:[new("river","River",[new(415,0),new(415,400)],42)],
            Crossings:[new("bridge","river",new(415,200),0,65,16)]);
        // Keep the gun teams alive long enough to reach the bridge.
        var b=(s with {Seed=17,Terrain=new([],[],map),RandomDraws=Enumerable.Repeat(.99,50000).ToArray(),
            Units=[s.Units[0],s.Units[1] with {Archetype="artillery"},
                new() {Id=2,Army=1,Archetype="infantry",Position=new(90,90),
                    Order=new(OrderKind.Hold),HoldFire=true}]}).Create();
        var riders=b.March(0)!;
        var guns=b.Unit(1)!;
        b.Issue(new(0,new(OrderKind.Attack,TargetId:1)));
        while (b.Tick<180 && b.Metrics.ChargeImpacts==0) b.Step();
        Assert.Equal(1,b.Metrics.ChargeImpacts);
        Until(b,b.Tick+10);
        guns.Morale=0;
        guns.State=MoraleState.Routing;

        int engagedTicks=0;
        for (int tick=0;tick<120;tick++)
        {
            b.Step();
            Assert.NotNull(guns.Navigation.PlannedCrossing);
            Assert.Empty(guns.Navigation.CrossingId);
            Assert.True(riders.FollowingFugitives);
            if (Enumerable.Range(0,riders.Count).Count(i=>riders.AttackingAt(i,b.Tick-1))>=15)
                engagedTicks++;
        }
        Assert.True(engagedTicks>=60,$"Only {engagedTicks} ticks with riders in contact");

        while (b.Tick<600 && guns.Navigation.CrossingId.Length==0 && b.Result==null) b.Step();
        Assert.Equal("bridge",guns.Navigation.CrossingId);
        Assert.False(riders.FollowingFugitives);
        Assert.Equal(1,b.Metrics.ChargeImpacts);
    }

    [Fact]
    public void PursuitSplitsBetweenStrandedAndEscapingGunTeams()
    {
        var s=CombatScenarios.Get("line-test:commonwealth_national_cavalry:90:100");
        s.Units[1]=s.Units[1] with {Archetype="artillery"};
        // Keep the battle running after the battery breaks. Suppress deaths
        // so the same six teams can be followed throughout the pursuit.
        var b=(s with {Seed=17,RandomDraws=Enumerable.Repeat(.99,50000).ToArray(),
            Units=[..s.Units,new() {Id=2,Army=1,Archetype="infantry",Position=new(490,90),
                Order=new(OrderKind.Hold),HoldFire=true}]}).Create();
        var riders=b.March(0)!;
        var guns=b.Unit(1)!;
        b.Issue(new(0,new(OrderKind.Attack,TargetId:1)));
        while (b.Tick<180 && b.Metrics.ChargeImpacts==0) b.Step();
        // Break before the far flank is encircled and fix the escape
        // direction measured by the two X bands below. After a long
        // encirclement the whole battery can now escape to the west.
        Until(b,b.Tick+20);
        guns.Morale=0;
        guns.State=MoraleState.Routing;
        guns.RoutHeading=new(1,0);
        guns.RoutNextPlan=b.Time+23;
        int shared=0;
        for (int tick=0;tick<220 && b.Result==null;tick++)
        {
            b.Step();
            if (tick<150) continue;
            int escaped=0,pinned=0;
            for (int i=0;i<riders.Count;i++)
            {
                if (!riders.AttackingAt(i,b.Tick-1)) continue;
                if (riders.PositionAt(i).X>365) escaped++;
                if (riders.PositionAt(i).X<345) pinned++;
            }
            if (escaped>=5 && pinned>=1) shared++;
        }
        Assert.True(shared>=35,$"Only {shared} ticks covering both groups");
        Assert.Equal(1,b.Metrics.ChargeImpacts);
        Assert.Equal(0,b.Metrics.PursuitCasualties);
    }

    [Fact]
    public void EngagedWingsWrapBeforeTheLineBreaks()
    {
        // With lethal duels this rear charge can break Red in three seconds.
        // Keep both wings alive long enough to exercise their movement.
        var setup=CombatScenarios.Get("line-test:cavalry:180:100");
        var b=(setup with {Seed=17,RandomDraws=Enumerable.Repeat(.9,100000).ToArray()}).Create();
        b.Issue(new(0,new(OrderKind.Attack,TargetId:1)));
        var foot=b.March(1)!;
        var home=foot.Snapshot().ToDictionary(s=>s.Identity,s=>s.Position);
        var wings=new HashSet<int>();
        while (b.Tick<310 && b.Result==null)
        {
            b.Step();
            if (b.Unit(0)!.CavalryState==CavalryState.Melee)
            {
                for (int i=0;i<foot.Count;i++)
                {
                    if (!foot.AttackingAt(i,b.Tick-1)) continue;
                    var post=home[foot.IdentityAt(i)];
                    if (Math.Abs(post.Y-200)>40 && (foot.PositionAt(i)-post).Length>5.5)
                        wings.Add(Math.Sign(post.Y-200));
                }
            }
        }
        Assert.Equal(2,wings.Count);
    }

    [Fact]
    public void AllSquadronsChaseTheBrokenLine()
    {
        var b=Ground("cavalry:180:100");
        var horses=b.March(0)!;
        int chaseTicks=0,allFour=0;
        while (b.Tick<450 && b.Result==null)
        {
            b.Step();
            if (b.Unit(0)!.CombatState!=CombatState.Pursuit) continue;
            chaseTicks++;
            int engaged=0;
            for (int i=0;i<horses.Count;i++)
                if (horses.AttackingAt(i,b.Tick-1)) engaged|=1<<horses.CompanyAt(i);
            if (chaseTicks>40 && engaged==15) allFour++;
        }
        Assert.True(allFour>20);
        Assert.True(b.Metrics.PursuitCasualties>0);
        Assert.Equal(1,b.Metrics.ChargeImpacts);
    }

    [Theory]
    [InlineData(InfantryMeleeMode.Exchanges)]
    [InlineData(InfantryMeleeMode.Grouped)]
    public void HoldCancelsPendingPursuitStrikes(InfantryMeleeMode mode)
    {
        var setup=CombatScenarios.Get("line-test:cavalry:180:100");
        var b=(setup with {InfantryMelee=mode}).Create();
        b.Issue(new(0,new(OrderKind.Attack,TargetId:1)));
        while (b.Tick<450 && b.Result==null && b.Metrics.PursuitExchanges==0) b.Step();
        Assert.True(b.Metrics.PursuitExchanges>0);
        Assert.True(b.March(0)!.FollowingFugitives);
        long strikes=b.Metrics.PursuitExchanges;
        int tick=b.Tick;
        b.Issue(new(0,new(OrderKind.Hold)));
        Until(b,tick+40);
        Assert.Equal(tick+40,b.Tick);
        Assert.False(b.March(0)!.FollowingFugitives);
        Assert.Equal(strikes,b.Metrics.PursuitExchanges);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(10)]
    public void PursuitAndResistanceRemoveOnlyEnemiesWithinReach(int distance)
    {
        // Isolate the post-movement pursuit pass. Both separations qualify
        // by squadron geometry, only the closer ranks can physically strike.
        var setup=CombatScenarios.Get("line-test:cavalry:180:100");
        setup.Units[0]=setup.Units[0] with {Position=new(350-distance,200)};
        var b=(setup with {CombatEnabled=false,RandomDraws=new double[10000]}).Create();
        var riders=b.Unit(0)!;
        var foot=b.Unit(1)!;
        var horses=b.March(0)!;
        var line=b.March(1)!;
        for (int tick=0;tick<32;tick++)
        {
            b.Step();
            var beforeHorses=horses.Snapshot();
            var beforeFoot=line.Snapshot();
            riders.Order=new(OrderKind.Pursue,TargetId:1);
            riders.CavalryTargetId=1;
            riders.CavalryState=CavalryState.Pursuit;
            foot.State=MoraleState.Routing;
            b.Cavalry.Pursuits(b.Units);
            riders.Order=new(OrderKind.Hold);
            riders.CavalryState=CavalryState.Approach;
            foot.State=MoraleState.Steady;
            CheckLosses(beforeFoot,line,beforeHorses);
            CheckLosses(beforeHorses,horses,beforeFoot);
        }
        Assert.True(b.Metrics.PursuitSeconds>=3);
        Assert.Equal(distance==4,b.Metrics.PursuitExchanges>0);
        Assert.Equal(distance==4,b.Metrics.PursuitCasualties>0);
        Assert.Equal(distance==4,b.Metrics.PursuitLosses>0);
        Assert.Equal(240-b.Metrics.PursuitCasualties,line.Count);
        Assert.Equal(96-b.Metrics.PursuitLosses,horses.Count);

        static void CheckLosses(MarchSoldierSnapshot[] before,FlexibleMarch after,MarchSoldierSnapshot[] opponents)
        {
            var survivors=after.Snapshot().Select(s=>s.Identity).ToHashSet();
            foreach (var victim in before.Where(s=>!survivors.Contains(s.Identity)))
                Assert.Contains(opponents,other=>(victim.Position-other.Position).Length<=2.4);
        }
    }

    [Fact]
    public void RearImpactThatBreaksMilitiaHandsOffToPursuit()
    {
        var setup=CombatScenarios.Get("line-test:cavalry:180:100");
        setup.Units[1]=setup.Units[1] with {Archetype="commonwealth_militia"};
        var b=setup.Create();
        b.Issue(new(0,new(OrderKind.Attack,TargetId:1)));
        Until(b,300);
        Assert.Equal(1,b.Metrics.ChargeImpacts);
        Assert.Contains(b.Events,e=>e.Kind=="pursuit_start");
        Assert.Equal(0,b.Metrics.MeleeExchanges);
        Assert.False(b.March(0)!.FinishingCharge(1));
    }

    [Theory]
    [InlineData("revolutionary_rifles")]
    [InlineData("commonwealth_militia")]
    [InlineData("commonwealth_scythemen")]
    [InlineData("artillery")]
    public void MountedAssaultUsesModelContactIncludingGunners(string opponent)
    {
        var setup=CombatScenarios.Get("line-test:cavalry:180:100");
        setup.Units[1]=setup.Units[1] with {Archetype=opponent, Formation=Archetypes.Get(opponent).DefaultFormation};
        var b=setup.Create();
        // Isolate sustained combat. A fresh rear charge can rout these
        // defenders before the first individual exchange falls due.
        b.Unit(0)!.ChargeCooldown=60;
        b.Issue(new(0,new(OrderKind.Attack,TargetId:1)));
        Until(b,480);
        Assert.Equal(0,b.Metrics.ChargeImpacts);
        Assert.True(b.Metrics.MeleeExchanges>0);
    }
}
