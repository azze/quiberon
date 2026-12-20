using Quiberon.Simulation;
using Xunit;

public class FlexibleMarchTests
{
    private static ScenarioDefinition Trial() => CombatScenarios.Get("flexible-farm-march");

    [Theory]
    [InlineData("flexible-farm-march", 36, 1000)]
    [InlineData("flexible-farm-march-240", 240, 1500)]
    public void DetachmentSplitsAroundRotatedHouseAndReformsAtOrderedFacing(string id, int count, int deadline)
    {
        var scenario = CombatScenarios.Get(id);
        var battle = scenario.Create();
        var repeat = scenario.Create();
        var house = Assert.Single(battle.Terrain.Environment.Buildings);
        var walls = new OrientedRect(house.Position, house.Facing, house.Width, house.Length);
        var start = Assert.Single(battle.Snapshot().Units);
        var previous = start.MarchSoldiers!;
        var usedNorth = new HashSet<int>();
        var usedSouth = new HashSet<int>();
        double lowestCohesion = start.Cohesion;
        int arrival = -1;
        bool yielded = false;
        var destination = Assert.IsType<MarchDestinationSnapshot>(start.MarchDestination);
        Assert.Equal(count, previous.Length);
        Assert.Equal(count, destination.Slots.Count);
        for (int tick = 0; tick < deadline + 200; tick++)
        {
            battle.Step();
            repeat.Step();
            var frame = Assert.Single(battle.Snapshot().Units);
            var positions = frame.MarchSoldiers!;
            Assert.NotEqual("about turn", frame.MovementState);
            if (frame.MovementState == "settling")
                Assert.All(destination.Slots, slot => Assert.Single(positions,
                    soldier => (soldier.Position - slot).LengthSquared < 1e-12));
            yielded |= positions.Any(p => p.Yielding);
            Assert.Equal(positions, Assert.Single(repeat.Snapshot().Units).MarchSoldiers!);
            for (int i = 0; i < positions.Length; i++)
            {
                var point = positions[i].Position;
                Assert.Null(OrientedRect.Segment(previous[i].Position, point, walls, .54));
                for (int j = 0; j < i; j++)
                {
                    var startOffset = previous[i].Position - previous[j].Position;
                    if (startOffset.LengthSquared > 2.25) continue;
                    var endOffset = point - positions[j].Position;
                    var change = endOffset - startOffset;
                    double phase = change.LengthSquared > 1e-16
                        ? Math.Clamp(-startOffset.Dot(change) / change.LengthSquared, 0, 1) : 0;
                    Assert.True((startOffset + change * phase).Length >= .7199, $"Soldiers {i} and {j} at tick {tick}");
                }
                if (Math.Abs(point.X - house.Position.X) >= 1) continue;
                if (point.Y < house.Position.Y - house.Width / 2) usedNorth.Add(i);
                if (point.Y > house.Position.Y + house.Width / 2) usedSouth.Add(i);
            }
            previous = positions;
            lowestCohesion = Math.Min(lowestCohesion, frame.Cohesion);
            if (arrival < 0 && frame.MovementState == "arrived") arrival = battle.Tick;
        }

        Assert.InRange(arrival, 1, deadline);
        Assert.True(yielded);
        Assert.NotEmpty(usedNorth.Except(usedSouth));
        Assert.NotEmpty(usedSouth.Except(usedNorth));
        var end = Assert.Single(battle.Snapshot().Units);
        Assert.Null(end.MarchDestination);
        AssertAtDestination(start, end, new(235, 120), .45);
        Assert.True(lowestCohesion < start.Cohesion - 1);
        Assert.True(end.Cohesion > lowestCohesion + 1);
        Assert.Equal(0, battle.Random.Draws);
    }

    [Fact]
    public void DestinationShowsNewFacingAndSlotsBeforeSoldiersArrive()
    {
        var battle = Trial().Create();
        var start = Assert.Single(battle.Snapshot().Units);
        var destination = new Vec2(238, 120);
        const double facing = 1.2;
        var preview = Assert.IsType<MarchDestinationSnapshot>(battle.PreviewFlexibleMarch(0, destination, facing));
        Assert.Null(battle.PreviewFlexibleMarch(0, new(160, 120), 0));
        Assert.Equal(start.MarchSoldiers, Assert.Single(battle.Snapshot().Units).MarchSoldiers);
        battle.Issue(new(0, new(OrderKind.Move, destination, facing)));
        battle.Step();
        var moving = Assert.Single(battle.Snapshot().Units);
        var applied = Assert.IsType<MarchDestinationSnapshot>(moving.MarchDestination);
        Assert.Equal(destination, applied.Position);
        Assert.Equal(facing, applied.Facing);
        Assert.Equal(preview.Slots, applied.Slots);
        Assert.NotEqual(destination, moving.Position);
        battle.Issue(new(0, new(OrderKind.Hold)));
        battle.Step();
        Assert.Null(Assert.Single(battle.Snapshot().Units).MarchDestination);
    }

    [Fact]
    public void HoldFreezesLoosePositionsAndNewOrdersCanRedirectThem()
    {
        var scenario = Trial();
        var battle = scenario.Create();
        var start = Assert.Single(battle.Snapshot().Units);
        Step(battle, 390);
        var moving = Assert.Single(battle.Snapshot().Units);
        Assert.True(moving.Speed > .1);

        battle.Issue(new(0, new(OrderKind.Hold)));
        Step(battle, 50);
        AssertSamePoses(moving, Assert.Single(battle.Snapshot().Units));

        battle.Issue(new(0, new(OrderKind.Move, new(160, 120), 0)));
        Step(battle, 1);
        var invalid = Assert.Single(battle.Snapshot().Units);
        Assert.Equal("blocked", invalid.MovementState);
        AssertSamePoses(moving, invalid);

        battle.Issue(new(0, new(OrderKind.Move, new(85, 120), -.3)));
        Step(battle, 850);
        AssertAtDestination(start, Assert.Single(battle.Snapshot().Units), new(85, 120), -.3);
    }

    [Fact]
    public void TrialIsOptInAndRejectsCombatScenarios()
    {
        var scenario = Trial();
        var ordinary = (scenario with { FlexibleInfantryTrial = false }).Create();
        Assert.NotNull(Assert.Single(ordinary.Snapshot().Units).MarchSoldiers);
        Assert.Throws<ArgumentException>(() => (scenario with { CombatEnabled = true }).Create());
    }

    [Theory]
    [InlineData(Formation.Line)]
    [InlineData(Formation.Column)]
    public void FullStrengthRegimentCanAboutFaceInPlace(Formation formation)
    {
        var trial = CombatScenarios.Get("flexible-farm-march-240");
        var unit = Assert.Single(trial.Units);
        var battle = (trial with { Units = [unit with { Formation = formation, Order = null }] }).Create();
        var start = Assert.Single(battle.Snapshot().Units);
        var goal = Assert.IsType<MarchDestinationSnapshot>(battle.PreviewFlexibleMarch(unit.Id, unit.Position, Math.PI));
        battle.Issue(new(unit.Id, new(OrderKind.AboutTurn)));
        for (int tick = 0; tick < 35; tick++)
        {
            battle.Step();
            var turning = Assert.Single(battle.Snapshot().Units);
            Assert.Equal(start.MarchSoldiers!.Select(s => s.Position), turning.MarchSoldiers!.Select(s => s.Position));
        }
        var end = Assert.Single(battle.Snapshot().Units);
        Assert.Equal("holding", end.MovementState);
        Assert.Equal(0, Vec2.AngleDelta(end.Facing, Math.PI), 7);
        Assert.All(goal.Slots, slot => Assert.Single(end.MarchSoldiers!,
            soldier => (soldier.Position - slot).LengthSquared < 1e-14));
    }

    [Fact]
    public void AboutFaceDuringTheFarmDetourPivotsTheLooseSoldiersWithoutDrawingAFormedBox()
    {
        var battle = CombatScenarios.Get("flexible-farm-march-240").Create();
        Step(battle, 390);
        var loose = Assert.Single(battle.Snapshot().Units);
        Assert.Equal("flexible march", loose.MovementState);
        Assert.Null(battle.PreviewFlexibleAboutFace(0));
        battle.Issue(new(0, new(OrderKind.AboutTurn)));
        Step(battle, 35);
        var reversed = Assert.Single(battle.Snapshot().Units);
        Assert.Equal("holding", reversed.MovementState);
        Assert.Equal(Math.PI, Math.Abs(Vec2.AngleDelta(loose.Facing, reversed.Facing)), 7);
        Assert.Equal(loose.MarchSoldiers!.Select(s => s.Position), reversed.MarchSoldiers!.Select(s => s.Position));
        Assert.Null(reversed.MarchDestination);
    }

    [Theory]
    [InlineData(Formation.Line, 240, 2.1, 180)]
    [InlineData(Formation.Line, 240, 8, 177)]
    [InlineData(Formation.Column, 240, 4, 185)]
    [InlineData(Formation.Column, 239, 8, 180)]
    public void ShortMoveAndAboutFaceKeepsRanksTogether(Formation formation, int count, double metres, double degrees)
    {
        var trial = CombatScenarios.Get("flexible-farm-march-240");
        var unit = Assert.Single(trial.Units);
        var battle = (trial with { Units = [unit with { Formation = formation, Strength = count, Order = null }] }).Create();
        for (int order = 0; order < 3; order++)
        {
            var start = Assert.Single(battle.Snapshot().Units);
            var target = unit.Position + new Vec2(order % 2 == 0 ? metres : 0, 0);
            double facing = start.Facing + degrees * Math.PI / 180;
            var goal = Assert.IsType<MarchDestinationSnapshot>(battle.PreviewFlexibleMarch(unit.Id, target, facing));
            battle.Issue(new(unit.Id, new(OrderKind.Move, target, facing)));
            bool pivoted = false;
            for (int tick = 0; tick < 150; tick++)
            {
                battle.Step();
                var frame = Assert.Single(battle.Snapshot().Units);
                Assert.NotEqual("blocked", frame.MovementState);
                if (frame.MovementState == "about turn")
                {
                    pivoted = true;
                    Assert.Equal(target, frame.Position);
                    Assert.All(goal.Slots, slot => Assert.Single(frame.MarchSoldiers!,
                        soldier => (soldier.Position - slot).LengthSquared < 1e-12));
                }
                if (frame.MovementState == "arrived") break;
            }
            Assert.True(pivoted);
            AssertArrivalAtSlots(Assert.Single(battle.Snapshot().Units), goal);
        }
    }

    [Fact]
    public void OffCentreAboutFaceBesideHouseKeepsEverySoldierClear()
    {
        var trial = CombatScenarios.Get("flexible-farm-march-240");
        var unit = Assert.Single(trial.Units) with { Position = new(136, 120), Order = null };
        var battle = (trial with { Units = [unit] }).Create();
        var house = Assert.Single(battle.Terrain.Environment.Buildings);
        var walls = new OrientedRect(house.Position, house.Facing, house.Width, house.Length);
        var target = new Vec2(138.5, 120);
        var goal = Assert.IsType<MarchDestinationSnapshot>(battle.PreviewFlexibleMarch(unit.Id, target, Math.PI));
        var previous = Assert.Single(battle.Snapshot().Units).MarchSoldiers!;
        battle.Issue(new(unit.Id, new(OrderKind.Move, target, Math.PI)));
        for (int tick = 0; tick < 95; tick++)
        {
            battle.Step();
            var frame = Assert.Single(battle.Snapshot().Units);
            var soldiers = frame.MarchSoldiers!;
            for (int i = 0; i < soldiers.Length; i++)
                Assert.Null(OrientedRect.Segment(previous[i].Position, soldiers[i].Position, walls, .54));
            previous = soldiers;
        }
        AssertArrivalAtSlots(Assert.Single(battle.Snapshot().Units), goal);
    }

    [Theory]
    [InlineData(0, 90)]
    [InlineData(70, 90)]
    [InlineData(30, 135)]
    public void NormalTurnWalksDirectlyToSlotsWithoutASeparateWheel(double distance, double degrees)
    {
        var trial = CombatScenarios.Get("flexible-farm-march-240");
        var unit = Assert.Single(trial.Units) with { Order = null };
        var battle = (trial with { Units = [unit] }).Create();
        var target = unit.Position + new Vec2(0, distance);
        var angle = degrees * Math.PI / 180;
        var goal = Assert.IsType<MarchDestinationSnapshot>(battle.PreviewFlexibleMarch(unit.Id, target, angle));
        var initial = Assert.Single(battle.Snapshot().Units).MarchSoldiers!;
        battle.Issue(new(unit.Id, new(OrderKind.Move, target, angle)));
        var samples = new List<MarchSoldierSnapshot[]>();
        RegimentSnapshot end = default;
        for (int tick = 0; tick < 900; tick++)
        {
            battle.Step();
            end = Assert.Single(battle.Snapshot().Units);
            Assert.NotEqual("about turn", end.MovementState);
            if (tick == 0)
            {
                Assert.False(initial.Select(s => s.Position).SequenceEqual(end.MarchSoldiers!.Select(s => s.Position)));
                if (distance > 0) Assert.NotEqual(unit.Position, end.Position);
            }
            if (tick % 20 == 0) samples.Add(end.MarchSoldiers!);
            if (end.MovementState == "arrived") break;
        }
        AssertArrivalAtSlots(end, goal);
        foreach (var sample in samples)
        for (int i = 0; i < sample.Length; i++)
        {
            var start = initial[i].Position;
            var segment = end.MarchSoldiers![i].Position - start;
            double fraction = segment.LengthSquared > 1e-16
                ? Math.Clamp((sample[i].Position - start).Dot(segment) / segment.LengthSquared, 0, 1) : 0;
            Assert.InRange((sample[i].Position - (start + segment * fraction)).Length, 0, 1e-8);
        }
    }

    [Theory]
    [InlineData(120, Formation.Column, false)]
    [InlineData(240, Formation.Line, true)]
    public void LargerGroupsCanClearTheFarmInColumnOrReverseDuringTheDetour(int count, Formation formation, bool reverse)
    {
        var trial = CombatScenarios.Get("flexible-farm-march-240");
        var unit = Assert.Single(trial.Units);
        var battle = (trial with { Units = [unit with { Formation = formation, Strength = count }] }).Create();
        if (reverse)
        {
            Step(battle, 390);
            battle.Issue(new(unit.Id, new(OrderKind.Move, unit.Position, Math.PI)));
        }
        bool yielded = false;
        RegimentSnapshot end = default;
        for (int tick = 0; tick < 1400; tick++)
        {
            battle.Step();
            end = Assert.Single(battle.Snapshot().Units);
            yielded |= end.MarchSoldiers!.Any(s => s.Yielding);
            if (end.MovementState == "arrived") break;
            Assert.NotEqual("blocked", end.MovementState);
        }
        Assert.True(yielded);
        Assert.Equal("arrived", end.MovementState);
        Assert.Equal(reverse ? unit.Position : unit.Order!.Destination!.Value, end.Position);
        Assert.Equal(0, Vec2.AngleDelta(end.Facing, reverse ? Math.PI : unit.Order!.Facing!.Value), 7);
    }

    private static void AssertAtDestination(RegimentSnapshot start, RegimentSnapshot end, Vec2 destination, double facing)
    {
        Assert.Equal("arrived", end.MovementState);
        Assert.Equal(destination, end.Position);
        Assert.InRange(Math.Abs(Vec2.AngleDelta(end.Facing, facing)), 0, 1e-8);
        var (forward, side) = (Vec2.Direction(facing), Vec2.Direction(facing + Math.PI / 2));
        for (int i = 0; i < start.MarchSoldiers!.Length; i++)
        {
            Vec2 original = start.MarchSoldiers[i].Position - start.Position;
            var expected = destination + forward * original.X + side * original.Y;
            Assert.Single(end.MarchSoldiers!, soldier => (soldier.Position - expected).LengthSquared < 1e-14);
            Assert.InRange(Math.Abs(Vec2.AngleDelta(end.MarchSoldiers![i].Facing, facing)), 0, 1e-8);
        }
    }

    private static void Step(BattleSimulation battle, int ticks)
    {
        for (int i = 0; i < ticks; i++) battle.Step();
    }

    private static void AssertSamePoses(RegimentSnapshot before, RegimentSnapshot after) =>
        Assert.Equal(before.MarchSoldiers!.Select(s => (s.Position, s.Facing)),
            after.MarchSoldiers!.Select(s => (s.Position, s.Facing)));

    private static void AssertArrivalAtSlots(RegimentSnapshot frame, MarchDestinationSnapshot goal)
    {
        Assert.Equal("arrived", frame.MovementState);
        Assert.Equal(goal.Position, frame.Position);
        Assert.InRange(Math.Abs(Vec2.AngleDelta(frame.Facing, goal.Facing)), 0, 1e-8);
        Assert.All(goal.Slots, slot => Assert.Single(frame.MarchSoldiers!,
            soldier => (soldier.Position - slot).LengthSquared < 1e-12));
    }
}
