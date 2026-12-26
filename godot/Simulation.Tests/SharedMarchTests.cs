using Quiberon.Simulation;
using Xunit;

public class SharedMarchTests
{
    [Fact]
    public void SoldierCanTurnAwayFromAPondAfterWalkingAlongItsBank()
    {
        var pond = new PondDefinition("pond",
            [new(275, 130), new(375, 130), new(375, 370), new(275, 370)], 0);
        var environment = new BattleEnvironment(new(Ponds: [pond]));
        var before = new Vec2(324, 129.70);
        var corner = new Vec2(325, 129.70);
        Assert.True(environment.FootpathWaterClear(before, corner, UnitCategory.Infantry, .28));
        Assert.True(environment.FootpathWaterClear(corner, new(326, 128.70), UnitCategory.Infantry, .28));
        Assert.False(environment.FootpathWaterClear(corner, new(326, 130), UnitCategory.Infantry, .28));
        Assert.False(environment.FootpathWaterClear(corner, new(325, 400), UnitCategory.Infantry, .28));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(-1)]
    public void CustomInfantryWalksAroundWidePondAndReforms(int redirect)
    {
        var goal = new Vec2(550, 250);
        var pond = new PondDefinition("pond", [new(275, 130), new(375, 130),
            new(375, 370), new(275, 370)], 0);
        var battle = new ScenarioDefinition
        {
            Width = 700, Height = 500, FlexibleCustomMovement = true,
            Terrain = new([], [], new(Ponds: [pond])),
            Units = [new() { Id = 0, Position = new(100, 250), Strength = 36 }]
        }.Create();
        battle.Issue(new(0, new(OrderKind.Move, goal, Facing: 0)));
        var state = battle.Snapshot().Units[0];
        bool redirected = false;
        for (int tick = 0; tick < 4500; tick++)
        {
            if (redirect != 0 && !redirected && battle.Terrain.Environment.InWater(state.Position))
            {
                goal = new Vec2(redirect > 0 ? 550 : 100, 170);
                battle.Issue(new(0, new(OrderKind.Move, goal)));
                redirected = true;
            }
            var before = state.MarchSoldiers!;
            battle.Step();
            state = battle.Snapshot().Units[0];
            var after = state.MarchSoldiers!;
            for (int i = 0; i < after.Length; i++)
            {
                // A tick can round a waypoint in two steps. The chord between
                // snapshots can graze the padded bank without entering water.
                Assert.True(battle.Terrain.Environment.FootpathWaterClear(
                    before[i].Position, after[i].Position, UnitCategory.Infantry, .01),
                    $"Tick {tick}, soldier {i}, {before[i].Position} to {after[i].Position}");
                Assert.True(battle.Terrain.Environment.FootpathWaterClear(
                    after[i].Position, after[i].Position, UnitCategory.Infantry, .28));
            }
            if ((state.Position - goal).Length < .01 && state.MarchDestination is null) break;
        }
        Assert.Equal(redirect != 0, redirected);
        Assert.True((state.Position - goal).Length < .01, $"{state.Position}: {battle.Unit(0)!.Navigation.Status}");
        Assert.Null(state.MarchDestination);
    }

    [Fact]
    public void CustomInfantryKeepsIndividualPositionsThroughMeleeAndWithdrawal()
    {
        var scenario = CombatScenarios.Get("flexible-cross-open");
        var attacker = scenario.Units[0] with { Position = new(250,250), Order = new(OrderKind.Hold) };
        var enemy = scenario.Units[1] with { Army = 1, Position = new(303,250), Facing = 0,
            Order = new(OrderKind.Hold, Facing: 0) };
        var battle = (scenario with { Units = [attacker,enemy], SharedMarchRegiments = null,
            FlexibleCustomMovement = true, CombatEnabled = true }).Create();
        battle.Issue(new(0,new(OrderKind.Charge,TargetId:1)));
        for (int tick = 0; tick < 400 && battle.Metrics.MeleeExchanges == 0; tick++)
        {
            battle.Step();
            Assert.True(battle.UsesFlexibleMarch(0));
            Assert.True(battle.UsesFlexibleMarch(1));
        }
        Assert.True(battle.Metrics.MeleeExchanges > 0);
        var unit = battle.Unit(0)!;
        double contact = unit.Position.X;
        battle.Issue(new(0,new(OrderKind.Disengage,new(210,250))));
        for (int tick = 0; tick < 400 && unit.Position.X >= contact-10; tick++)
        {
            battle.Step();
            Assert.True(battle.UsesFlexibleMarch(0));
        }
        Assert.True(unit.Position.X < contact-10);
    }

    [Fact]
    public void CustomCavalryBuildsChargeMomentumWithIndividualRiders()
    {
        var scenario = CombatScenarios.Get("flexible-cross-open");
        var cavalry = scenario.Units[0] with { Position = new(250,250), Archetype = "cavalry",
            Formation = Formation.Line, Order = new(OrderKind.Hold) };
        var enemy = scenario.Units[1] with { Army = 1, Position = new(330,250), Facing = 0,
            Order = new(OrderKind.Hold, Facing: 0) };
        var battle = (scenario with { Units = [cavalry,enemy], SharedMarchRegiments = null,
            FlexibleCustomMovement = true, CombatEnabled = true, CavalryEnabled = true }).Create();
        battle.Issue(new(0,new(OrderKind.Charge,TargetId:1)));
        for (int tick = 0; tick < 35; tick++) battle.Step();
        var rider = battle.Unit(0)!;
        Assert.True(battle.UsesFlexibleMarch(0));
        Assert.Equal(CavalryState.Charging,rider.CavalryState);
        Assert.True(rider.ChargeMomentum > 0);
        Assert.Equal(rider.Strength,battle.Snapshot().Units[0].MarchSoldiers!.Length);
    }

    [Theory]
    [InlineData(WeatherType.Clear, 0)]
    [InlineData(WeatherType.Clear, 40)]
    [InlineData(WeatherType.Rain, 0)]
    public void CavalryCarriesApproachSpeedIntoACharge(WeatherType weather, double fatigue)
    {
        var battle = new ScenarioDefinition
        {
            Width = 900, Height = 650, FlexibleCustomMovement = true, BattalionCompanies = true,
            CombatEnabled = true, CavalryEnabled = true,
            Terrain = new([], [], new(Weather: new(weather))),
            Units =
            [
                new() { Id = 0, Position = new(250, 325), Archetype = "cavalry", Formation = Formation.Line, Fatigue = fatigue },
                new() { Id = 1, Army = 1, Position = new(440, 325), Facing = Math.PI }
            ]
        }.Create();
        var cavalry = battle.Unit(0)!;
        battle.Unit(1)!.HoldFire = true;
        battle.Issue(new(0, new(OrderKind.Charge, TargetId: 1)));
        double approachSpeed = 0;
        for (int tick = 0; tick < 600 && cavalry.CavalryState != CavalryState.Charging; tick++)
        {
            approachSpeed = cavalry.Speed;
            battle.Step();
        }
        Assert.Equal(CavalryState.Charging, cavalry.CavalryState);
        Assert.True(approachSpeed > 2);
        Assert.True(cavalry.Speed >= approachSpeed - .05, $"Approach {approachSpeed:F2}, first charge tick {cavalry.Speed:F2}");
        Assert.True(cavalry.Speed <= approachSpeed + battle.Rules.ChargeAcceleration * Rules.Dt + .05);
        for (int tick = 0; tick < 12; tick++) battle.Step();
        Assert.True(cavalry.Speed > approachSpeed + 1, $"Approach {approachSpeed:F2}, charge {cavalry.Speed:F2}");
    }

    [Theory]
    [InlineData(130, 90, 0)]
    [InlineData(180, -90, 0)]
    [InlineData(250, 90, 0)]
    [InlineData(225, 165, 1.57)]
    public void TiredSquadronsMaintainTheirRunUntilImpact(int distance, int angle, double startingFacing)
    {
        var setup = CombatScenarios.Get($"line-test:cavalry:{angle}:{distance}");
        setup.Units[0] = setup.Units[0] with {Fatigue=36, Facing=startingFacing};
        var battle = setup.Create();
        var cavalry = battle.Unit(0)!;
        Assert.Equal(78.4, battle.Cavalry.ChargeReach(cavalry), 5);
        battle.Issue(new(0,new(OrderKind.Attack,TargetId:1)));

        double peak = 0;
        while (battle.Tick < 550 && battle.Metrics.ChargeImpacts == 0)
        {
            battle.Step();
            if (cavalry.CavalryState != CavalryState.Charging) continue;
            peak = Math.Max(peak,cavalry.Speed);
            if (peak > 5)
                Assert.True(cavalry.Speed > 3, $"Charge stalled at tick {battle.Tick}, speed {cavalry.Speed:F2}");
        }
        Assert.True(peak > 8);
        Assert.Equal(1,battle.Metrics.ChargeStarts);
        Assert.Equal(1,battle.Metrics.ChargeImpacts);
        Assert.True(cavalry.ChargeLastMomentum > .35);
        if (Math.Abs(angle) == 90)
        {
            // Strike the near end, rather than passing up both sides of the line.
            Assert.True(battle.Unit(1)!.Position.X - cavalry.Position.X > 35);
        }
    }

    [Theory]
    [InlineData(130, 0, .8)]
    [InlineData(130, 90, .8)]
    [InlineData(250, 0, 0)]
    [InlineData(250, 180, 0)]
    public void KeepRanksTurnsIntoAnAttackAndCarriesSpeedThroughContact(int distance, int angle, double startingFacing)
    {
        var setup = CombatScenarios.Get($"line-test:cavalry:{angle}:{distance}");
        setup.Units[0] = setup.Units[0] with {Fatigue=36, Facing=startingFacing};
        var battle = setup.Create();
        var cavalry = battle.Unit(0)!;
        var march = battle.March(0)!;
        battle.Issue(new(0, new(OrderKind.Attack,TargetId:1), AdvanceInFormation:true));
        battle.Step();
        Assert.Equal("advancing in formation", march.State);
        Assert.Equal(Regiment.FormedAdvanceSpeed, march.Pace.FormationFactor);
        Assert.InRange(Math.Abs(Vec2.AngleDelta(startingFacing,cavalry.Facing)),0,cavalry.Archetype.TurnRate*Rules.Dt+.000001);
        while (battle.Tick < 650 && battle.Metrics.ChargeImpacts==0 && battle.Result is null)
        {
            battle.Step();
            if (cavalry.CavalryState!=CavalryState.Charging) continue;
            Assert.Equal(1, march.Pace.FormationFactor);
            Assert.True(cavalry.Speed>1, $"Speed dropped to {cavalry.Speed:F2} at tick {battle.Tick}");
        }
        Assert.Equal(1,battle.Metrics.ChargeImpacts);
        Assert.True(cavalry.ChargeLastMomentum>.2);
        Assert.True(cavalry.AdvanceInFormation);
    }

    [Fact]
    public void KeepRanksStillRequiresRoomForAChargeAfterTurning()
    {
        var setup = CombatScenarios.Get("line-test:cavalry:90:130");
        setup.Units[0] = setup.Units[0] with {Fatigue=36, Facing=1.57};
        var battle = setup.Create();
        var cavalry = battle.Unit(0)!;
        var enemy = battle.Unit(1)!;
        battle.Issue(new(0,new(OrderKind.Attack,TargetId:1), AdvanceInFormation:true));
        while (battle.Tick < 300 && (enemy.Position-cavalry.Position).Length > battle.Cavalry.ChargeReach(cavalry))
            battle.Step();
        Assert.True(battle.Tick<300);
        Assert.True(Math.Abs(Vec2.AngleDelta(cavalry.Facing,Vec2.AngleTo(cavalry.Position,enemy.Position)))<.55);
        Assert.True(CavalrySystem.Gap(cavalry,enemy)<battle.Rules.ChargeMinRun);
        while (battle.Tick < 300 && cavalry.CombatState!=CombatState.Melee) battle.Step();
        Assert.Equal(CombatState.Melee,cavalry.CombatState);
        Assert.Equal(0,battle.Metrics.ChargeStarts);
    }

    [Theory]
    [InlineData(0, WeatherType.Clear, 0)]
    [InlineData(.25, WeatherType.Clear, 0)]
    [InlineData(.6, WeatherType.Clear, 0)]
    [InlineData(1, WeatherType.Clear, 0)]
    [InlineData(0, WeatherType.Clear, 40)]
    [InlineData(.25, WeatherType.Rain, 20)]
    public void ChargeAcceleratesToTheTerrainAdjustedCapOnce(double density, WeatherType weather, double fatigue)
    {
        var scenario = CombatScenarios.Get("line-test:infantry:0:90");
        var battle = (scenario with {
            Terrain = new([], [new Forest(300,200,500,500,density)], new(Weather:new(weather))),
            Units = [scenario.Units[0] with {Fatigue=fatigue},scenario.Units[1]]
        }).Create();
        battle.Issue(new(0,new(OrderKind.Charge,TargetId:1)));
        var attacker = battle.Unit(0)!;
        var march = battle.March(0)!;
        battle.Step();
        Assert.Equal("marching", march.State);
        double approach = 0;
        while (!attacker.InfantryCharging && battle.Tick < 400)
        {
            approach = attacker.Speed;
            battle.Step();
        }
        Assert.Equal("charging", march.State);
        Assert.InRange(attacker.Speed, approach, approach + battle.Rules.InfantryChargeAcceleration * Rules.Dt + .001);
        for (int i=0; i<40; i++) battle.Step();
        var frame = battle.Snapshot().Units[0];
        var pace = Assert.IsType<MarchPace>(frame.Pace);
        Assert.Equal("charging", frame.MovementState);
        Assert.Equal(0, pace.FriendlyContact);
        Assert.Equal(0, frame.Congestion);
        Assert.Equal(battle.InfantryCharges.SpeedCap(attacker), pace.BaseSpeed);
        Assert.Equal(1-.35*density, pace.WoodlandFactor, 5);
        Assert.Equal(pace.BaseSpeed * frame.TerrainSpeed * pace.FatigueFactor, pace.AdjustedCap, 5);
        Assert.InRange(frame.Speed, approach*1.15, approach*1.21);
        Assert.Equal(pace.AdjustedCap, frame.Speed, 3);
    }

    [Fact]
    public void CustomInfantryChargesWithIndividualMovementBeforeImpact()
    {
        var scenario = CombatScenarios.Get("flexible-cross-open");
        var attacker = scenario.Units[0] with { Position = new(250,250), Order = new(OrderKind.Hold) };
        var enemy = scenario.Units[1] with { Army = 1, Position = new(303,250), Facing = 0,
            Order = new(OrderKind.Hold, Facing: 0) };
        var battle = (scenario with { Units = [attacker,enemy], SharedMarchRegiments = null,
            FlexibleCustomMovement = true, CombatEnabled = true }).Create();
        battle.Issue(new(0,new(OrderKind.Charge,TargetId:1)));
        battle.Step();
        Assert.True(battle.Unit(0)!.InfantryCharging);
        Assert.True(battle.UsesFlexibleMarch(0));
        Assert.True(battle.Unit(0)!.Position.X > 250);
        for (int tick = 0; tick < 400 && battle.Metrics.ChargeImpacts == 0; tick++) battle.Step();
        Assert.Equal(1,battle.Metrics.ChargeImpacts);
    }

    [Fact]
    public void InRangeAttackReformsSoldiersBeforeFiring()
    {
        var scenario = CombatScenarios.Get("flexible-cross-open");
        var shooter = scenario.Units[0] with { Position = new(250,250), Formation = Formation.Line,
            Order = new(OrderKind.Hold, Facing: 0) };
        var enemy = scenario.Units[1] with { Army = 1, Position = new(250,330), Facing = Math.PI / 2,
            Order = new(OrderKind.Hold, Facing: Math.PI / 2) };
        var battle = (scenario with { Units = [shooter,enemy], SharedMarchRegiments = null,
            FlexibleCustomMovement = true, CombatEnabled = true }).Create();
        var start = battle.Snapshot().Units[0];
        battle.Issue(new(0,new(OrderKind.Attack,TargetId:1)));
        battle.Step();
        var turning = battle.Snapshot().Units[0];
        Assert.NotNull(turning.MarchDestination);
        Assert.Contains(turning.MarchSoldiers!.Zip(start.MarchSoldiers!), pair => pair.First.Position != pair.Second.Position);
        Assert.Equal(0,battle.Unit(0)!.ShotsFired);
        for (int tick = 0; tick < 650 && battle.Unit(0)!.ShotsFired == 0; tick++) battle.Step();
        var end = battle.Snapshot().Units[0];
        Assert.InRange(Math.Abs(end.Facing - Math.PI / 2),0,.01);
        Assert.InRange((end.Position-start.Position).Length,0,.01);
        Assert.True(battle.Unit(0)!.ShotsFired > 0);
    }

    [Fact]
    public void CustomInfantryKeepsSurvivorPositionsWhenTakingCasualties()
    {
        var battle = (new BattleConfiguration { Terrain = new TerrainDefinition() }).Prepare().Scenario().Create();
        var infantry = battle.Units.First(u => u.Army == 0 && u.Archetype.Category == UnitCategory.Infantry);
        var original = battle.Snapshot().Units.Single(u => u.Id == infantry.Id).MarchSoldiers!;
        infantry.Strength -= 12;
        battle.Step();
        Assert.True(battle.UsesFlexibleMarch(infantry.Id));
        var survivors = battle.Snapshot().Units.Single(u => u.Id == infantry.Id).MarchSoldiers!;
        Assert.Equal(infantry.Strength, survivors.Length);
        Assert.All(survivors, soldier => Assert.Contains(soldier, original));
    }

    [Fact]
    public void CustomInfantryKeepsFlexibleMovementWhileClosingToFire()
    {
        var scenario = CombatScenarios.Get("flexible-cross-open");
        var shooter = scenario.Units[0] with { Position = new(250,250), Order = new(OrderKind.Hold) };
        var enemy = scenario.Units[1] with { Army = 1, Position = new(450,250), Facing = 0,
            Order = new(OrderKind.Hold, Facing: 0) };
        var battle = (scenario with { Units = [shooter,enemy], SharedMarchRegiments = null,
            FlexibleCustomMovement = true, CombatEnabled = true }).Create();
        battle.Issue(new(0,new(OrderKind.Attack,TargetId:1)));
        for (int tick = 0; tick < 1000 && battle.Unit(0)!.ShotsFired == 0; tick++)
        {
            battle.Step();
            Assert.True(battle.UsesFlexibleMarch(0));
        }
        Assert.True(battle.Unit(0)!.ShotsFired > 0);
        battle.Step();
        Assert.Equal(0,battle.Unit(0)!.Speed);
    }

    [Theory]
    [InlineData("flexible-cross-open")]
    [InlineData("flexible-cross-head-on")]
    [InlineData("flexible-cross-off-axis")]
    [InlineData("flexible-cross-farm")]
    [InlineData("flexible-shared-battle")]
    [InlineData("mid-march-redirect")]
    [InlineData("head-on-building")]
    public void FullColumnsPassThroughTrafficAndRestoreTheOrderedSlots(string id)
    {
        var scenario = CombatScenarios.Get(id switch
        {
            "mid-march-redirect" => "flexible-cross-head-on",
            "head-on-building" => "flexible-cross-off-axis",
            _ => id
        });
        if (id == "head-on-building")
            scenario = scenario with { Terrain = CombatScenarios.Get("flexible-cross-farm").Terrain };
        if (id == "mid-march-redirect")
        {
            var units = scenario.Units.ToArray();
            units[1] = units[1] with { Order = new(OrderKind.Move, new(330, 232), Facing: Math.PI) };
            scenario = scenario with { Units = units, Commands = [new(50, 1, new(OrderKind.Move, new(80, 175)))] };
        }
        var battle = scenario.Create();
        var initial = battle.Snapshot().Units.Take(2).ToArray();
        var previous = initial;
        var destinations = initial.Select(u => u.MarchDestination!).ToArray();
        var buildings = battle.Terrain.Environment.Buildings.Select(b =>
            new OrientedRect(b.Position, b.Facing, b.Width, b.Length)).ToArray();
        int contactTicks = 0, finished = 0;
        for (int tick = 1; tick <= 1400; tick++)
        {
            scenario.IssueScheduled(battle);
            battle.Step();
            var units = battle.Snapshot().Units.Take(2).ToArray();
            if (id == "mid-march-redirect" && tick == 51) destinations[1] = units[1].MarchDestination!;
            if (units[1].MarchSoldiers!.Any(s => s.Yielding))
            {
                contactTicks++;
                if (id == "flexible-cross-head-on")
                {
                    Assert.DoesNotContain(units[0].MarchSoldiers!, s => s.Yielding);
                    Assert.All(units, u => Assert.True(u.Speed > 1, "The columns must keep advancing during contact."));
                    Assert.InRange(Math.Abs(units[1].Position.Y - initial[1].Position.Y), 0, 1.5);
                }
            }
            for (int group = 0; group < 2; group++)
            {
                var poses = units[group].MarchSoldiers!;
                Assert.Equal(240, poses.Length);
                for (int j = 0; j < poses.Length; j++)
                {
                    var before = previous[group].MarchSoldiers![j].Position;
                    Assert.InRange((poses[j].Position - before).Length, 0, .45);
                    foreach (var wall in buildings) Assert.Null(OrientedRect.Segment(before, poses[j].Position, wall, .54));
                }
            }
            previous = units;
            if (!units.All(u => u.MovementState == "arrived")) continue;
            for (int group = 0; group < 2; group++)
                foreach (var slot in destinations[group].Slots)
                    Assert.Single(units[group].MarchSoldiers!, s => (s.Position - slot).Length < .001);
            finished = tick;
            break;
        }
        Assert.InRange(finished, 1, 1400);
        Assert.True(contactTicks > 0, "The two regiments should use a shared passage.");
        if (id == "flexible-shared-battle")
        {
            Assert.True(battle.Metrics.ArtilleryShots > 0);
            Assert.True(battle.Metrics.Casualties > 0);
        }
    }

    [Fact]
    public void LowerPriorityHoldingLineOpensIntervalsAndReformsWhileMoverUsesAColumn()
    {
        var battle = CombatScenarios.Get("flexible-cross-held-line").Create();
        var start = battle.Snapshot().Units;
        double maxYield = 0, minMarchWidth = double.PositiveInfinity;
        for (int tick = 0; tick < 1400; tick++)
        {
            battle.Step();
            var units = battle.Snapshot().Units;
            var hold = units[0].MarchSoldiers!;
            for (int i = 0; i < hold.Length; i++)
                maxYield = Math.Max(maxYield, (hold[i].Position - start[0].MarchSoldiers![i].Position).Length);
            if (Math.Abs(units[1].Position.X - units[0].Position.X) < 15)
            {
                var movers = units[1].MarchSoldiers!;
                minMarchWidth = Math.Min(minMarchWidth, movers.Max(s => s.Position.Y) - movers.Min(s => s.Position.Y));
                Assert.DoesNotContain(movers, s => s.Yielding);
            }
        }
        var end = battle.Snapshot().Units;
        Assert.InRange(maxYield, .2, 4);
        Assert.InRange(minMarchWidth, 10, 24);
        Assert.Equal("holding", end[0].MovementState);
        Assert.Equal("arrived", end[1].MovementState);
        Assert.Equal(start[0].MarchSoldiers, end[0].MarchSoldiers);
        foreach (var slot in start[1].MarchDestination!.Slots)
            Assert.Single(end[1].MarchSoldiers!, s => (s.Position - slot).Length < .001);
    }

    [Fact]
    public void FourCrossingRegimentsKeepMovingAndFinishWith960Soldiers()
    {
        var scenario = CombatScenarios.Get("flexible-cross-head-on");
        var a = scenario.Units[0];
        var b = scenario.Units[1];
        var north = a with { Id = 2, Position = new(198, 57), Facing = Math.PI / 2,
            Order = new(OrderKind.Move, new(198, 292), Facing: Math.PI / 2) };
        var south = b with { Id = 3, Position = new(198, 292), Facing = -Math.PI / 2,
            Order = new(OrderKind.Move, new(198, 57), Facing: -Math.PI / 2) };
        var battle = (scenario with { Units = [a, b, north, south], SharedMarchRegiments = [3,0,2,1] }).Create();
        bool allAtCrossing = false;
        for (int tick = 0; tick < 1100; tick++)
        {
            battle.Step();
            if (tick % 5 == 0 && battle.Units.All(u => (u.Position - new Vec2(198,175)).Length < 10))
            {
                allAtCrossing = true;
                Assert.All(battle.Units, u => Assert.True(u.Speed > 1));
            }
        }
        Assert.True(allAtCrossing);
        Assert.All(battle.Snapshot().Units, u => {
            Assert.Equal(240, u.MarchSoldiers!.Length);
            Assert.Equal("arrived", u.MovementState);
        });
    }

    [Fact]
    public void ALocalStepAcrossAFriendlyFootprintHasAFiniteCostWhileAnEnemyBlocksIt()
    {
        var scenario = CombatScenarios.Get("flexible-cross-open");
        var units = scenario.Units.ToArray();
        units[1] = units[1] with { Position = units[0].Position + new Vec2(24, 0), Facing = 0 };
        foreach (bool enemy in new[] { false, true })
        {
            units[1] = units[1] with { Army = enemy ? 1 : 0 };
            var battle = (scenario with { Units = units, SharedMarchRegiments = null }).Create();
            var mover = battle.Units[0];
            var other = battle.Units[1];
            var space = new SharedMarchSpace(battle.Units);
            var march = new FlexibleMarch(mover, battle.Terrain, battle.Rules, space);
            march.UpdateSharedExtent();
            space.Rebuild(battle.Units, march);
            var edge = other.Position - other.Rect.Forward * (other.Depth / 2);
            var before = edge - other.Rect.Forward;
            var after = edge + other.Rect.Forward;
            Assert.Equal(!enemy, space.Clear(before, after));
            if (enemy) Assert.True(Math.Abs(space.BlockerTangent(before, after)!.Value.Dot(other.Rect.Side)) > .999);
            else Assert.InRange(space.TrafficCost(mover, other.Position), .01, 1);
        }
    }

    [Fact]
    public void SkirmishUsesFlexiblePassageOnBothSidesWhileSupportFights()
    {
        var scenario = CombatScenarios.Get("flexible-skirmish");
        var battle = scenario.Create();
        var control = CombatScenarios.Get("flexible-skirmish-standard").Create();
        Assert.Equal(12, battle.Units.Count);
        Assert.Equal(battle.Units.Select(u => u.Position), control.Units.Select(u => u.Position));
        Assert.All(control.Units, u => Assert.True(control.UsesFlexibleMarch(u.Id)));

        var yielding = new HashSet<int>();
        for (int tick = 0; tick < 1100 && battle.Result is null; tick++)
        {
            battle.Step();
            if (tick % 5 == 0)
                foreach (var u in battle.Snapshot().Units)
                    if (u.MarchSoldiers?.Any(s => s.Yielding) == true) yielding.Add(u.Id);
        }
        Assert.Contains(0, yielding);
        Assert.Contains(6, yielding);
        Assert.True(battle.Unit(1)!.Position.X > battle.Unit(0)!.Position.X + 20);
        Assert.True(battle.Unit(7)!.Position.X < battle.Unit(6)!.Position.X - 20);
        while (battle.Tick < 1700 && battle.Result is null) battle.Step();
        Assert.True(battle.Metrics.ArtilleryShots > 0);
        Assert.True(battle.Metrics.Casualties > 0);
    }

    [Fact]
    public void ParticipantOrderCannotChangeThePass()
    {
        var scenario = CombatScenarios.Get("flexible-cross-head-on");
        var first = scenario.Create();
        var second = (scenario with { SharedMarchRegiments = [1, 0] }).Create();
        for (int i = 0; i < 900; i++)
        {
            first.Step();
            second.Step();
            if (i % 20 != 0) continue;
            Assert.Equal(first.Snapshot().Units.SelectMany(u => u.MarchSoldiers!),
                second.Snapshot().Units.SelectMany(u => u.MarchSoldiers!));
        }
    }

    [Fact]
    public void HaltDuringPassingLeavesOneColumnStillAndTheOtherClearToFinish()
    {
        var battle = CombatScenarios.Get("flexible-cross-off-axis").Create();
        for (int i = 0; i < 410; i++) battle.Step();
        var stopped = battle.Snapshot().Units[1].MarchSoldiers!;
        battle.Issue(new(1, new(OrderKind.Hold)));
        for (int i = 0; i < 900; i++) battle.Step();
        var end = battle.Snapshot().Units;
        Assert.Equal("arrived", end[0].MovementState);
        Assert.Equal("holding", end[1].MovementState);
        for (int i = 0; i < stopped.Length; i++)
            Assert.InRange((stopped[i].Position - end[1].MarchSoldiers![i].Position).Length, 0, .13);
    }

    [Fact]
    public void CasualtiesRetainTheMarchAndRemoveOneModel()
    {
        var battle = CombatScenarios.Get("flexible-shared-battle").Create();
        battle.Unit(0)!.Strength--;
        battle.Step();
        Assert.Equal(239,battle.Snapshot().Units[0].MarchSoldiers!.Length);
        Assert.Equal(240, battle.Snapshot().Units[1].MarchSoldiers!.Length);
    }
}
