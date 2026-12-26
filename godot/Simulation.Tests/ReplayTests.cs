using Quiberon.Simulation;
using System.Text.Json;
using Xunit;

public class ReplayTests
{
    // MountedCrowdTests geometry, but submit the diagonal attacks through the external input gateway.
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "replays", name);
    private static ScenarioDefinition Crossing() => ScenarioDefinition.Load(Fixture("crossing-riders.json"));

    private static ReplayFile RoundTrip(ReplayFile file)
    {
        string path = Path.GetTempFileName();
        try { file.Save(path); return ReplayFile.Load(path); }
        finally { File.Delete(path); }
    }

    private static ReplayPlayer Verify(ReplayFile file)
    {
        var player = new ReplayPlayer(file);
        while (player.Step()) { }
        Assert.Equal(file.EndTick, player.LastMatchingTick);
        Assert.Equal(file.Result, player.Battle.Result);
        return player;
    }

    [Fact]
    public void CrossingRidersMatchEveryTickIncludingActivityAndOpponents()
    {
        var recorder = new ReplayRecorder(Crossing(), checkInterval: 1);
        var inputs = JsonSerializer.Deserialize<ReplayInput[]>(File.ReadAllBytes(Fixture("crossing-riders.inputs.json")), ScenarioJson.Options)!;
        while (recorder.Battle.Tick < 320)
        {
            foreach (var input in inputs.Where(a => a.Tick == recorder.Battle.Tick)) recorder.Submit(input);
            recorder.Step();
        }
        var file = RoundTrip(recorder.Export());
        Assert.Equal(321, file.Checks.Length);
        Assert.Equal(6, file.Inputs.Length);
        var player = new ReplayPlayer(file);
        bool fought = false, assigned = false;
        while (player.Step())
        {
            var view = player.Inspect(0);
            Assert.Equal(view.Strength, view.Activity.Values.Sum());
            fought |= view.Activity.GetValueOrDefault("Fighting") > 0;
            assigned |= view.OpponentAssignments.Count > 0;
        }
        Assert.True(fought && assigned);
        Assert.Equal(320, player.LastMatchingTick);
        Assert.Equal(1, player.Inspect(0).LastPlayerOrder?.Command?.Order?.TargetId);
        Assert.Equal(recorder.Battle.Units.Select(u=>u.Strength), player.Battle.Units.Select(u=>u.Strength));

        file.Inputs[^1] = file.Inputs[^1] with { Tick = 9 };
        var error = Assert.Throws<InvalidDataException>(() => Verify(file));
        Assert.Contains("check 9, last matching check 8", error.Message);
        Assert.Contains("Changed regiments [0]", error.Message);
    }

    [Fact]
    public void ClockStopsMidBatchOnPartialEndAndRestoresOfficerEdits()
    {
        var recorder = new ReplayRecorder(Crossing() with { CommandersEnabled = true });
        var live = SimulationClock.ForRecording(recorder);
        var first = recorder.Battle.Unit(0)!.Commander;
        Assert.True(recorder.AssignCommander(0, first with { Personality = "aggressive" }));
        Assert.False(recorder.AssignCommander(1, first));
        recorder.SetArmyCommanders([new(0, "tadeusz_kosciuszko")]);
        Assert.Empty(recorder.Export().Inputs);
        Assert.Equal(3, live.Advance(.3));
        var file = RoundTrip(recorder.Export());
        Assert.Equal(2, file.Inputs.Length);
        var player = new ReplayPlayer(file);
        var clock = SimulationClock.ForPlayback(player);
        clock.Speed = 10;
        Assert.Equal(3, clock.Advance(1));
        Assert.False(clock.Playing);
        Assert.False(clock.SingleStep());
        Assert.Equal(1, clock.Alpha);
        Assert.Equal(3, clock.Current.Tick);
        Assert.Equal(3, player.LastMatchingTick);
        Assert.Equal("aggressive", player.Battle.Unit(0)!.Commander.Personality);
        Assert.Equal("tadeusz_kosciuszko", Assert.Single(player.Battle.ArmyCommanders).CommanderId);
    }

    [Fact]
    public void PausedInputsStayLiveButOutsideCompletedPrefix()
    {
        var recorder = new ReplayRecorder(Crossing() with { AiEnabled = true });
        recorder.Step();
        var before = recorder.Export();
        recorder.Issue(new(0, Gait: CavalryGait.Gallop));
        recorder.ConfigureArmy(1, "all_out_attack");
        recorder.Issue(new(0, Gait: CavalryGait.Walk, AdvanceInFormation: true));
        var paused = RoundTrip(recorder.Export());
        Assert.Empty(paused.Inputs);
        Assert.Equal(before.Checks[^1].Hash, paused.Checks[^1].Hash);
        Assert.Empty(Verify(paused).Battle.Ai.Armies);
        recorder.Step();
        var after = Verify(RoundTrip(recorder.Export())).Battle;
        Assert.Equal(CavalryGait.Walk, after.Unit(0)!.Gait);
        Assert.True(after.Unit(0)!.AdvanceInFormation);
        Assert.Equal("all_out_attack", after.Ai.Armies[1]);
        recorder.ConfigureArmy(1, null);
        recorder.Step();
        Assert.Empty(Verify(RoundTrip(recorder.Export())).Battle.Ai.Armies);
    }

    [Fact]
    public void ClockAndReplayAgreeWithSameTickScheduleAfterExternalInputs()
    {
        var scene = Crossing() with { Seed = long.MaxValue - 7,
            Commands = [new(0, 0, new(OrderKind.Hold)), new(3, 0, new(OrderKind.Move, new(480,350), .2))] };
        var live = scene.Create();
        var clock = new SimulationClock(live, scene.IssueScheduled) { Playing = false };
        var recorder = new ReplayRecorder(scene, checkInterval: 1);
        Command attack = new(0, new(OrderKind.Attack, TargetId: 1));
        recorder.Issue(attack);
        live.Issue(attack);
        for (int i = 0; i < 12; i++)
        {
            Assert.True(clock.SingleStep());
            recorder.Step();
            Assert.Equal(ReplayCheck.Capture(live).Hash, ReplayCheck.Capture(recorder.Battle).Hash);
        }
        var file = RoundTrip(recorder.Export());
        Assert.Single(file.Inputs);
        Assert.Equal(scene.Seed, file.Start.Scenario.Seed);
        Assert.Equal(OrderKind.Move, Verify(file).Battle.Unit(0)!.Order.Kind);
    }

    [Theory]
    [InlineData("environment-vistula")]
    [InlineData("ai-combined")]
    public void CheckSamplingDoesNotChangeTheBattle(string id)
    {
        var scene = CombatScenarios.Get(id);
        var ordinary = scene.Create();
        var recorder = new ReplayRecorder(scene);
        for (int i = 0; i < 153; i++)
        {
            scene.IssueScheduled(ordinary);
            ordinary.Step();
            recorder.Step();
        }
        var replay = RoundTrip(recorder.Export());
        Assert.Equal(new[]{0,50,100,150,153}, replay.Checks.Select(c => c.Tick));
        Assert.Equal(ReplayCheck.Capture(ordinary).Hash, ReplayCheck.Capture(Verify(replay).Battle).Hash);
    }

    [Fact]
    public void CrossingAndBatteryCommandsKeepAllOptionalFields()
    {
        var scene = CombatScenarios.Get("environment-vistula") with { BattalionCompanies = true, IndependentCompanies = true };
        var recorder = new ReplayRecorder(scene);
        var bridge = scene.Terrain!.Environment!.Crossings!.First().Id;
        Command[] commands = [
            new(0, AdvanceByFire: true),
            new(0, new(OrderKind.Move, new(910.25, 300.125), .123, ViaCrossing: bridge), Formation.Column),
            new(2, new(OrderKind.HoldFire), Ammunition: ArtilleryAmmunition.Canister),
            new(1, Autonomy: AutonomyMode.Hold, Gait: CavalryGait.Walk, AdvanceInFormation: false)
        ];
        foreach (var command in commands) recorder.Issue(command);
        recorder.Step();
        var file = RoundTrip(recorder.Export());
        Assert.Equal(commands, file.Inputs.Select(i => i.Command));
        var battery = Verify(file).Battle.Unit(2)!;
        Assert.True(battery.HoldFire);
        Assert.Equal(ArtilleryAmmunition.Canister, battery.Ammunition);
    }

    [Fact]
    public void FrozenStartAndZeroDurationSurviveCallerEdits()
    {
        var scene = Crossing();
        var recorder = new ReplayRecorder(scene, useAiDeployment: false, planArmyDeployment: false);
        scene.Units[0] = scene.Units[0] with { Position = new(650,600) };
        recorder.Issue(new(0, Gait: CavalryGait.Gallop));
        var file = RoundTrip(recorder.Export());
        Assert.Empty(file.Inputs);
        Assert.False(file.Start.UseAiDeployment);
        Assert.False(file.Start.PlanArmyDeployment);
        Assert.Equal(new Vec2(350,400), Verify(file).Battle.Unit(0)!.Position);
    }

    [Fact]
    public void MarkersVerifyCompletedTicksAndExcludePausedPolicyChanges()
    {
        var recorder = new ReplayRecorder(Crossing() with { AiEnabled = true });
        recorder.Mark();
        recorder.Issue(new(0, new(OrderKind.Attack, TargetId: 1)));
        for (int i = 0; i < 13; i++) recorder.Step();
        recorder.ConfigureArmy(1, "all_out_attack");
        recorder.Mark(0, "Watch the flank");
        recorder.Mark(1, "Other side");
        var partial = RoundTrip(recorder.Export());
        Assert.Empty(Verify(partial).Battle.Ai.Armies);
        Assert.Equal(3, partial.Markers.Length);
        Assert.Equal(new ReplayMarker(13, 0, "Watch the flank"), partial.Markers[1]);
        Assert.Throws<ArgumentException>(() => recorder.Mark(900));
        Assert.Throws<ArgumentException>(() => recorder.Mark(null, new string('x', 161)));
        while (recorder.Battle.Tick < 50) recorder.Step();
        recorder.Mark(2);
        recorder.Step();
        var file = RoundTrip(recorder.Export());
        Assert.Equal(new[] { 0, 13, 50, 51 }, file.Checks.Select(c => c.Tick));
        Assert.Equal("all_out_attack", Verify(file).Battle.Ai.Armies[1]);
        Assert.Throws<InvalidDataException>(() => new ReplayPlayer(file with { Markers = [new(52)] }));
        Assert.Throws<InvalidDataException>(() => new ReplayPlayer(file with { Markers = [new(13, 99)] }));
        Assert.Throws<InvalidDataException>(() => new ReplayPlayer(file with { Markers = [new(14)] }));
        Assert.Throws<InvalidDataException>(() => new ReplayPlayer(file with { Checks = file.Checks.Skip(1).ToArray() }));
    }

    [Fact]
    public void SeekingReplaysInputsAndStopsExactlyAtBookmarkAcrossFrameRates()
    {
        var recorder = new ReplayRecorder(Crossing());
        var expected = new Dictionary<int,string>();
        while (recorder.Battle.Tick <= 240)
        {
            int tick = recorder.Battle.Tick;
            if (tick is 0 or 70 or 101 or 186 or 236 or 240) expected[tick] = ReplayCheck.Capture(recorder.Battle).Hash;
            if (tick == 0) for (int i=0; i<4; i++) recorder.Issue(new(i, new(OrderKind.Attack, TargetId:(i+1)%4)));
            if (tick == 70) recorder.Issue(new(0, Gait:CavalryGait.Gallop));
            if (tick == 236) recorder.Mark(0, "Melee");
            recorder.Step();
        }
        var file = RoundTrip(recorder.Export());
        var player = new ReplayPlayer(file);
        foreach (int tick in new[]{240, 101, 0, 70, 236, 70, 240})
        {
            while (!player.SeekTowards(tick, TimeSpan.Zero)) { }
            Assert.Equal(expected[tick], ReplayCheck.Capture(player.Battle).Hash);
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => player.SeekTowards(242));
        foreach (double speed in new[] { .25, 1, 10 })
        {
            Assert.True(player.SeekTowards(186));
            var clock = SimulationClock.ForPlayback(player);
            clock.Speed = speed;
            clock.ReplayPauseTick = 236;
            for (int frame = 0; clock.Playing && frame < 1000; frame++) clock.Advance(.37);
            Assert.False(clock.Playing);
            Assert.Equal(236, clock.Previous.Tick);
            Assert.Equal(236, player.LastMatchingTick);
            Assert.Equal(0, clock.Accumulator);
            Assert.Equal(expected[236], ReplayCheck.Capture(player.Battle).Hash);
        }
        file.Inputs[4] = file.Inputs[4] with { Command = new(0, Gait:CavalryGait.Walk) };
        player.SeekTowards(0);
        Assert.Throws<InvalidDataException>(() => player.SeekTowards(240));
    }

    [Fact]
    public void FinishedOutcomeAndEarlyResultAreChecked()
    {
        var scene = Crossing() with { Mission = new([new("delay","delay","Delay",new(200,200),Duration:.4)]) };
        var recorder = new ReplayRecorder(scene);
        while (recorder.Battle.Tick < 10 && recorder.Battle.Result == null) recorder.Step();
        var file = RoundTrip(recorder.Export());
        Assert.Equal(0, file.Result?.WinnerArmy);
        Assert.False(Verify(file).Step());
        Assert.Throws<InvalidDataException>(() => Verify(file with { Result = null }));
        var longer = file with { EndTick = 10, Result = null, Checks = [file.Checks[0], file.Checks[^1] with { Tick = 10 }] };
        Assert.Contains("early result", Assert.Throws<InvalidDataException>(() => Verify(longer)).Message);
    }

    [Fact]
    public void BadTimelineVersionInputsAndBuildFailClosed()
    {
        var recorder = new ReplayRecorder(Crossing());
        recorder.Issue(new(0, Gait: CavalryGait.Walk));
        recorder.Step();
        var file = recorder.Export();
        Assert.Throws<InvalidDataException>(() => new ReplayPlayer(file with { Version = 42 }, false));
        Assert.Throws<InvalidDataException>(() => new ReplayPlayer(file with { Checks = [] }));
        Assert.Throws<InvalidDataException>(() => new ReplayPlayer(file with { Inputs = [new(0,1,new(0))] }));
        Assert.Throws<InvalidDataException>(() => new ReplayPlayer(file with { Inputs = [new(1,0,new(0))] }));
        Assert.Throws<InvalidDataException>(() => new ReplayPlayer(file with { Inputs = [new(0,0,new(99))] }));
        Assert.Throws<InvalidDataException>(() => new ReplayPlayer(file with { Inputs = [new(0,0,new(0),0,"balanced")] }));
        var otherBuild = file with { Build = Guid.Empty };
        Assert.Throws<InvalidDataException>(() => new ReplayPlayer(otherBuild));
        var experiment = new ReplayPlayer(otherBuild, verify: false);
        Assert.True(experiment.Step());
        Assert.Null(experiment.LastMatchingTick);
    }

    [Fact]
    public void BrokenExportsCannotOverwriteGoodFileAndTruncationIsDetected()
    {
        var file = new ReplayRecorder(Crossing()).Export();
        string path = Path.GetTempFileName();
        try
        {
            file.Save(path);
            Assert.Throws<InvalidDataException>(() => (file with { EndTick = -1 }).Save(path));
            Verify(ReplayFile.Load(path));
            var bytes = File.ReadAllBytes(path);
            File.WriteAllBytes(path, bytes[..^8]);
            var error = Record.Exception(() => ReplayFile.Load(path));
            Assert.True(error is InvalidDataException or EndOfStreamException);
        }
        finally { File.Delete(path); }
    }
}
