using Quiberon.Simulation;
using Xunit;

public class BattalionCompanyTests
{
    [Fact]
    public void CompanyMovementDefaultsToOnAndAppliesToAllLineArchetypes()
    {
        Assert.True(new BattleConfiguration().BattalionCompanies);
        Assert.True(BattleConfiguration.Parse("""{"blue":{},"red":{}}""").BattalionCompanies);
        var archetypes = Archetypes.All.Where(a => a.Category == UnitCategory.Infantry).ToArray();
        var scenario = Scenario(Formation.Line) with
        {
            Height = 1600,
            FlexibleCustomMovement = false,
            Units = archetypes.Select((a, i) => new UnitDefinition
            {
                Id = i, Archetype = a.Id, Position = new(250, 90 + 110 * i)
            }).ToArray()
        };
        var battle = scenario.Create();
        foreach (var unit in battle.Units)
        {
            bool usesCompanies = unit.Archetype.Role == "line" ||
                unit.Archetype.Id is "royal_grenadiers" or "prussian_grenadiers" or "russian_grenadiers";
            Assert.Equal(usesCompanies,unit.UsesCompanies);
            Assert.True(battle.UsesFlexibleMarch(unit.Id));
            Assert.Equal(usesCompanies, unit.Archetype.Formations.Contains(Formation.Square));
        }
    }

    [Theory]
    [InlineData("royal_grenadiers")]
    [InlineData("prussian_grenadiers")]
    [InlineData("russian_grenadiers")]
    public void GrenadiersUseFourFiftySoldierCompanies(string archetype)
    {
        var scenario = Scenario(Formation.Line);
        var battle = (scenario with { Units = [scenario.Units[0] with { Archetype = archetype }] }).Create();
        var unit = battle.Unit(0)!;
        var soldiers = battle.Snapshot().Units[0].MarchSoldiers!;
        Assert.True(unit.UsesCompanies);
        Assert.Equal(200, unit.Strength);
        Assert.Equal(new[] { Formation.Line, Formation.Column, Formation.Square }, unit.Archetype.Formations);
        Assert.Equal(200, soldiers.Length);
        var companies = soldiers.Chunk(50).ToArray();
        Assert.Equal(4, companies.Length);
        Assert.All(companies, company =>
        {
            var rows = company.GroupBy(s => Math.Round(s.Position.X, 5)).OrderByDescending(g => g.Key);
            Assert.Equal(new[] {23,22,5}, rows.Select(row => row.Count()));
        });
        Assert.Equal(4, companies.Select(company => company.Average(soldier => soldier.Position.Y)).Distinct().Count());
    }

    [Theory]
    [InlineData("revolutionary_rifles")]
    [InlineData("austrian_girardoni_jagers")]
    public void RifleDetachmentChangesDrillAsOneCompany(string archetype)
    {
        var scenario = Scenario(Formation.Skirmish);
        var battle = (scenario with {Units=[scenario.Units[0] with {Archetype=archetype}]}).Create();
        var unit = battle.Unit(0)!;
        Assert.False(unit.UsesCompanies);
        var initial = battle.March(0)!.Snapshot();
        Assert.Equal(60,initial.Length);
        Assert.Single(initial,s=>s.Post==CompanyPost.Bugler);
        Assert.Equal(54,initial.Count(s=>s.Post==CompanyPost.Private));
        foreach (var form in new[]{Formation.Line, Formation.Column, Formation.Skirmish})
        {
            battle.Issue(new(0,Formation:form));
            for (int tick=0;tick<600;tick++) battle.Step();
            Assert.Equal(form,unit.Formation);
            var models=battle.March(0)!.Snapshot();
            Assert.All(models,s=>Assert.Equal(initial[s.Identity].Post,s.Post));
            var rows=models.GroupBy(s=>Math.Round(s.Position.X,4)).OrderByDescending(g=>g.Key).ToArray();
            if (form==Formation.Line)
            {
                Assert.Equal(new[]{28,28,4},rows.Select(row=>row.Count()));
                Assert.Contains(rows[2],s=>s.Post==CompanyPost.Bugler);
                Assert.Equal(CompanyPost.LeftSergeant,rows[0].MinBy(s=>s.Position.Y).Post);
            }
            if (form==Formation.Column) Assert.Equal(Enumerable.Repeat(3,20),rows.Select(row=>row.Count()));
        }
    }

    [InlineData("haudenosaunee_skirmishers")]
    [Theory]
    public void WarPartyHasSixtySoldiersAndOnlyLooseFormation(string archetype)
    {
        var scenario = Scenario(Formation.Column);
        var battle = (scenario with { Units = [scenario.Units[0] with { Archetype = archetype }] }).Create();
        var unit = battle.Unit(0)!;
        Assert.False(unit.UsesCompanies);
        Assert.Equal(60, unit.Strength);
        Assert.Equal(60, battle.Snapshot().Units[0].MarchSoldiers!.Length);
        Assert.Equal(Formation.Skirmish, unit.Formation);
        Assert.Equal(Formation.Skirmish, Assert.Single(unit.Archetype.Formations));
        battle.Issue(new(0, Formation: Formation.Line));
        battle.Step();
        Assert.Equal(Formation.Skirmish, unit.Formation);
        Assert.Equal(0, unit.TransitionLeft);
    }

    [Theory]
    [InlineData(60)]
    [InlineData(43)]
    [InlineData(1)]
    public void LooseSlotsScatterWithClearanceAndKeepTheirLayoutOnNewOrders(int strength)
    {
        var scenario = Scenario(Formation.Skirmish);
        var battle = (scenario with { Units = [scenario.Units[0] with
            { Archetype = "austrian_girardoni_jagers", Strength = strength }] }).Create();
        var unit = battle.Unit(0)!;
        var positions = battle.Snapshot().Units[0].MarchSoldiers!.Select(s => s.Position).ToArray();
        var destination = unit.Position + new Vec2(90, 12);
        var translated = battle.PreviewFlexibleMarch(0, destination, 0)!.Slots;
        var reversed = battle.PreviewFlexibleMarch(0, unit.Position, Math.PI)!.Slots;
        Assert.Equal(strength, positions.Length);
        Assert.Equal(strength, positions.Select(p => Math.Round(p.Y, 5)).Distinct().Count());
        Assert.Equal(strength, positions.Select(p => Math.Round(p.X, 5)).Distinct().Count());
        for (int i = 0; i < strength; i++)
        {
            Assert.True(unit.Rect.Contains(positions[i]));
            Assert.True((translated[i] - destination - (positions[i] - unit.Position)).Length < 1e-8);
            Assert.True((reversed[strength-1-i] - positions[i]).Length < 1e-8);
            for (int j = 0; j < i; j++) Assert.True((positions[i]-positions[j]).Length > 1);
        }
    }

    [Fact]
    public void StandardCavalryReformsFromTwoRanksIntoFourFiles()
    {
        var scenario = Scenario(Formation.Line);
        var battle = (scenario with { Units = [scenario.Units[0] with { Archetype = "cavalry" }] }).Create();
        var line = battle.Snapshot().Units[0].MarchSoldiers!;
        Assert.Equal(96, line.Length);
        Assert.Equal(2, line.Select(s => Math.Round(s.Position.X, 4)).Distinct().Count());
        Assert.Equal(48, line.Select(s => Math.Round(s.Position.Y, 4)).Distinct().Count());
        battle.Issue(new(0, Formation: Formation.Column));
        for (int tick = 0; tick < 650; tick++) battle.Step();
        var state = battle.Snapshot().Units[0];
        Assert.Equal(Formation.Column, state.Formation);
        Assert.Null(state.MarchDestination);
        Assert.Equal(4, state.MarchSoldiers!.Select(s => Math.Round(s.Position.Y, 4)).Distinct().Count());
        Assert.Equal(24, state.MarchSoldiers!.Select(s => Math.Round(s.Position.X, 4)).Distinct().Count());
    }

    [Theory]
    [InlineData("infantry")]
    [InlineData("cavalry")]
    public void FormedAdvanceKeepsRanksAndReducesPace(string archetype)
    {
        var scenario = Scenario(Formation.Line);
        var battle = (scenario with { Units = [scenario.Units[0] with { Archetype = archetype }] }).Create();
        var initial = battle.Snapshot().Units[0];
        battle.Issue(new(0, new(OrderKind.Move, new(500, 325)), AdvanceInFormation: true));
        for (int tick = 0; tick < 30; tick++) battle.Step();
        var moving = battle.Snapshot().Units[0];

        Assert.True(moving.AdvanceInFormation);
        Assert.Equal("advancing in formation", moving.MovementState);
        Assert.Equal(Regiment.FormedAdvanceSpeed, moving.Pace!.Value.FormationFactor);
        Assert.Equal("Advancing in formation", battle.Unit(0)!.Navigation.Status);
        Assert.InRange(moving.Speed, .63 * Archetypes.Get(archetype).Speed * Formations.Get(Formation.Line).Speed,
            .66 * Archetypes.Get(archetype).Speed * Formations.Get(Formation.Line).Speed);
        for (int i = 0; i < initial.MarchSoldiers!.Length; i++)
            Assert.True((initial.MarchSoldiers[i].Position - initial.Position -
                (moving.MarchSoldiers![i].Position - moving.Position)).Length < .001);

        battle.Issue(new(0, AdvanceInFormation: false));
        battle.Step();
        Assert.False(battle.Snapshot().Units[0].AdvanceInFormation);
    }

    [Theory]
    [InlineData("infantry")]
    [InlineData("cavalry")]
    public void FormedAdvanceWithNewFacingWalksDirectlyToSlots(string archetype)
    {
        var scenario = Scenario(Formation.Line);
        var battle = (scenario with { Units = [scenario.Units[0] with { Archetype = archetype }] }).Create();
        var initial = battle.Snapshot().Units[0];
        battle.Issue(new(0, new(OrderKind.Move, new(400, 390), Facing: .5), AdvanceInFormation: true));
        for (int tick = 0; tick < 30; tick++) battle.Step();
        var moving = battle.Snapshot().Units[0];

        Assert.Equal("Advancing in formation", battle.Unit(0)!.Navigation.Status);
        var destination = Assert.IsType<MarchDestinationSnapshot>(moving.MarchDestination);
        Assert.Equal(.5, destination.Facing, 8);
        for (int i = 0; i < initial.MarchSoldiers!.Length; i++)
        {
            var start = initial.MarchSoldiers[i].Position;
            var direction = (destination.Slots[i] - start).Normalized;
            var movement = moving.MarchSoldiers![i].Position - start;
            Assert.True(movement.Dot(direction) > 0);
            Assert.InRange((movement - direction * movement.Dot(direction)).Length, 0, .001);
        }
    }

    [Theory]
    [InlineData(OrderKind.Attack)]
    [InlineData(OrderKind.FireAt)]
    public void InfantryDressesRanksBeforeFiringEvenWhenAlreadyFacingTheTarget(OrderKind order)
    {
        int TimeToFire(bool keepFormation)
        {
            var scenario = Scenario(Formation.Line);
            var battle = (scenario with
            {
                CombatEnabled = true,
                Units = [scenario.Units[0], new() { Id = 1, Army = 1, Position = new(420, 325), Facing = Math.PI }]
            }).Create();
            var infantry = battle.Unit(0)!;
            infantry.HoldFire = battle.Unit(1)!.HoldFire = true;
            battle.Issue(new(0, new(OrderKind.Move, new(390, 325), Facing: 0), AdvanceInFormation: keepFormation));
            for (int tick = 0; tick < 1400 && infantry.Position.X < 275; tick++) battle.Step();
            Assert.InRange(infantry.Position.X, 275, 276);
            Assert.Equal(0, infantry.Facing, 8);

            infantry.HoldFire = false;
            battle.Issue(new(0, new(order, TargetId: 1)));
            battle.Step();
            if (!keepFormation)
            {
                Assert.Equal(0, infantry.ShotsFired);
                Assert.Equal("reforming to fire", battle.Snapshot().Units[0].MovementState);
            }
            int elapsed = 1;
            for (; elapsed < 750 && infantry.ShotsFired == 0; elapsed++) battle.Step();
            Assert.True(infantry.ShotsFired > 0, infantry.Navigation.Status);
            var firing = battle.Snapshot().Units[0];
            Assert.Null(firing.MarchDestination);
            var forward = Vec2.Direction(firing.Facing);
            var depths = firing.MarchSoldiers!.GroupBy(s=>Math.Round((s.Position-firing.Position).Dot(forward),4))
                .OrderBy(g=>g.Key).ToArray();
            Assert.Equal(new[]{20,108,112},depths.Select(g=>g.Count()));
            Assert.Equal(.76,depths[2].Key-depths[1].Key,4);
            Assert.Equal(1.90,depths[1].Key-depths[0].Key,4);
            return elapsed;
        }

        Assert.Equal(1, TimeToFire(true));
        Assert.InRange(TimeToFire(false), 2, 749);
    }

    [Theory]
    [InlineData(Formation.Line, 2, 112)]
    [InlineData(Formation.Column, 80, 3)]
    public void FullBattalionHasTheRequestedRanksAndFiles(Formation formation, int ranks, int files)
    {
        var battle = Scenario(formation).Create();
        var soldiers = battle.Snapshot().Units[0].MarchSoldiers!;
        Assert.Equal(240, soldiers.Length);
        if (formation==Formation.Line)
        {
            soldiers=soldiers.Where(s=>s.Post is CompanyPost.Private or CompanyPost.LeftSergeant or CompanyPost.CentreSergeant or CompanyPost.FactionEnsign or CompanyPost.BattalionEnsign or CompanyPost.ColourSergeant).ToArray();
            Assert.Equal(220,soldiers.Length);
        }
        Assert.Equal(ranks, soldiers.Select(s => Math.Round(s.Position.X, 4)).Distinct().Count());
        Assert.Equal(files, soldiers.Select(s => Math.Round(s.Position.Y, 4)).Distinct().Count());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(81)]
    public void InfantryCloseTheGapAndLoseOnlyExposedSoldiers(double lateralOffset)
    {
        var scenario = Scenario(Formation.Line);
        var battle = (scenario with
        {
            CombatEnabled = true,
            Units =
            [
                scenario.Units[0] with { Order = new(OrderKind.Hold, Facing: 0) },
                scenario.Units[0] with
                {
                    Id = 1, Army = 1, Position = new(154, 325 + lateralOffset), Facing = Math.PI,
                    Order = new(OrderKind.Hold, Facing: Math.PI)
                },
                scenario.Units[0] with { Id = 2, Army = 1, Position = new(800, 500) }
            ]
        }).Create();
        foreach (var u in battle.Units) u.HoldFire=true;
        battle.Step();
        Assert.Equal(0, battle.Metrics.Casualties);
        var initial = battle.Snapshot().Units[0].MarchSoldiers!.ToDictionary(s => s.Identity);
        var before = battle.Snapshot();
        int localizedLosses = 0;
        for (int tick = 0; tick < 100; tick++)
        {
            battle.Step();
            var after = battle.Snapshot();
            var survivors = after.Units[0].MarchSoldiers!.Select(s => s.Identity).ToHashSet();
            foreach (var victim in before.Units[0].MarchSoldiers!.Where(s => !survivors.Contains(s.Identity)))
            {
                // Both fighters may have taken their final 0.12 m contact step.
                Assert.Contains(before.Units[1].MarchSoldiers!, e => (e.Position-victim.Position).Length < 1.91);
                if (lateralOffset > 0) Assert.True(victim.Position.Y > 345);
                localizedLosses++;
            }
            before = after;
        }
        Assert.True(localizedLosses > 0);
        Assert.Single(battle.Events, e => e.Kind == "melee_enter");
        var fighters = before.Units[0].MarchSoldiers!;
        var displaced = fighters.MaxBy(s => (s.Position - initial[s.Identity].Position).LengthSquared);
        double DistanceHome(MarchSoldierSnapshot s) => (s.Position - initial[s.Identity].Position).Length;
        Assert.True(DistanceHome(displaced) > 1);
        battle.Unit(1)!.Strength = 0;
        battle.Step();
        var returning = battle.Snapshot().Units[0].MarchSoldiers!.Single(s => s.Identity == displaced.Identity);
        Assert.True((returning.Position - displaced.Position).Length < .2);
        for (int tick = 0; tick < 170; tick++) battle.Step();
        var returned = battle.Snapshot().Units[0].MarchSoldiers!.Single(s => s.Identity == displaced.Identity);
        Assert.True(DistanceHome(returned) < .2);
    }

    [Fact]
    public void RearRankStepsIntoAFrontRankCasualtysFile()
    {
        var scenario = Scenario(Formation.Line);
        var battle = (scenario with { CombatEnabled = true, Units = [
            scenario.Units[0] with { Order = new(OrderKind.Hold, Facing: 0) },
            scenario.Units[0] with { Id = 1, Army = 1, Position = new(152.2,325),
                Facing = Math.PI, Order = new(OrderKind.Hold, Facing: Math.PI) }
        ] }).Create();
        var original = battle.Snapshot().Units[0].MarchSoldiers!;
        for (int tick=0;tick<100 && battle.Unit(0)!.MeleeLosses==0;tick++) battle.Step();
        var afterImpact = battle.Snapshot().Units[0].MarchSoldiers!;
        var alive = afterImpact.Select(s => s.Identity).ToHashSet();
        var gaps = original.Where(s => !alive.Contains(s.Identity)).ToArray();
        Assert.NotEmpty(gaps);
        for (int tick = 0; tick < 14; tick++) battle.Step();
        var current = battle.Snapshot().Units[0].MarchSoldiers!.ToDictionary(s => s.Identity);
        Assert.Contains(gaps, gap => original.Any(reserve =>
            reserve.Position.X < gap.Position.X && Math.Abs(reserve.Position.Y-gap.Position.Y) < .01 &&
            current.TryGetValue(reserve.Identity, out var fighter) &&
            (fighter.Position-gap.Position).Length < .55));
    }

    [Fact]
    public void BattalionReformsIntoAnOutwardFacingSquare()
    {
        var battle = Scenario(Formation.Line).Create();
        battle.Issue(new(0, Formation: Formation.Square));
        for (int i = 0; i < 1200; i++) battle.Step();
        var battalion = battle.Snapshot().Units[0];
        Assert.Equal(Formation.Square, battalion.Formation);
        Assert.Null(battalion.MarchDestination);
        Assert.Contains("restored", battle.Unit(0)!.Navigation.Status);
        Assert.Equal(240, battalion.MarchSoldiers!.Length);
        for (int company = 0; company < 4; company++)
        {
            var forward = Vec2.Direction(company * Math.PI / 2);
            var positions = battalion.MarchSoldiers.Skip(company * 60).Take(60).ToArray();
            Assert.Equal(3, positions.Select(s => Math.Round((s.Position - battalion.Position).Dot(forward), 4)).Distinct().Count());
            Assert.All(positions, s => Assert.True(Math.Abs(Vec2.AngleDelta(s.Facing, company * Math.PI / 2)) < .001));
        }
    }

    [Theory]
    [InlineData("infantry")]
    [InlineData("haudenosaunee_skirmishers")]
    public void CrossingPreferenceAllowsDryApproachWaypoint(string archetype)
    {
        var river = new RiverDefinition("river", "River", [new(400, 0), new(400, 650)], 42);
        var bridge = new CrossingDefinition("bridge", "river", new(400, 325), 0, 65, 12);
        var scenario = Scenario(Formation.Column);
        var battle = (scenario with
        {
            Terrain = new([], [], new(Rivers: [river], Crossings: [bridge])),
            Units = [scenario.Units[0] with { Archetype = archetype }]
        }).Create();
        var approach = new Vec2(295, 325);
        battle.Issue(new(0, new(OrderKind.Move, approach, Facing: 0, ViaCrossing: "bridge")));
        for (int tick = 0; tick < 1600; tick++)
        {
            battle.Step();
            if ((battle.Unit(0)!.Position - approach).Length < .01) break;
        }
        Assert.True((battle.Unit(0)!.Position - approach).Length < .01, battle.Unit(0)!.Navigation.Status);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(5, false)]
    [InlineData(13, false)]
    [InlineData(5, true)]
    public void BattalionCrossesOrDetoursAndReformsAfterRedirect(double bridgeWidth, bool formedAdvance)
    {
        bool bridge = bridgeWidth > 0;
        var river = new RiverDefinition("river","River",[new(400,0),new(400,650)],42);
        var crossing = new CrossingDefinition("bridge","river",new(400,325),0,65,bridgeWidth);
        var pond = new PondDefinition("pond",[new(370,270),new(450,270),new(450,380),new(370,380)],0);
        var scenario = Scenario(Formation.Column) with { Terrain = new([],[],bridge
            ? new(Rivers:[river],Crossings:[crossing]) : new(Ponds:[pond])) };
        var battle = scenario.Create(measureAllocations: true);
        var goal = new Vec2(680,325);
        battle.Issue(new(0,new(OrderKind.Move,goal,Facing:0,ViaCrossing:bridge?"bridge":null), AdvanceInFormation: formedAdvance));
        for (int i = 0; i < 5500; i++)
        {
            if (i == 350)
            {
                goal = new(700,315);
                battle.Issue(new(0,new(OrderKind.Move,goal,Facing:0,ViaCrossing:bridge?"bridge":null)));
            }
            battle.Step();
            if (i > 350 && (battle.Unit(0)!.Position-goal).Length < .01 && battle.Snapshot().Units[0].MarchDestination is null) break;
        }
        var state = battle.Snapshot().Units[0];
        Assert.True((state.Position-goal).Length < .01, $"{state.Position} {battle.Unit(0)!.Navigation.Status}");
        Assert.Null(state.MarchDestination);
        Assert.True(battle.Metrics.CompanyPlans >= 2, $"{battle.Metrics.CompanyPlans} company plans, {battle.Metrics.CompanyFallbacks} fallbacks");
    }

    private static ScenarioDefinition Scenario(Formation formation) => new()
    {
        Width=900, Height=650, FlexibleCustomMovement=true, BattalionCompanies=true,
        Units=[new(){Id=0,Position=new(150,325),Formation=formation}]
    };
}
