using Quiberon.Simulation;
using System.Text.Json;
using Xunit;

public class FighterInspectionTests
{
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "replays", name);

    [Fact]
    public void LiveInspectionMatchesDisplacementAndReconstructsAfterRewind()
    {
        var recorder = new ReplayRecorder(ScenarioDefinition.Load(Fixture("crossing-riders.json")), checkInterval: 1);
        var inputs = JsonSerializer.Deserialize<ReplayInput[]>(File.ReadAllBytes(Fixture("crossing-riders.inputs.json")), ScenarioJson.Options)!;
        var battle = recorder.Battle;
        var seen = new HashSet<FighterActivity>();
        var kinds = new HashSet<string>();
        var march = battle.March(0)!;
        while (battle.Tick < 320)
        {
            foreach (var input in inputs.Where(i => i.Tick == battle.Tick)) recorder.Submit(input);
            var positions = Enumerable.Range(0, march.Count).ToDictionary(march.IdentityAt, march.PositionAt);
            recorder.Step();
            var rows = battle.InspectFighters(0);
            Assert.Equal(battle.Unit(0)!.Strength, rows.Length);
            for (int i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                seen.Add(row.Activity);
                Assert.Equal(march.IdentityAt(i), row.Identity);
                Assert.Equal((march.PositionAt(i) - positions[row.Identity]).Length / .1, row.Speed, 6);
                if (row.Activity == FighterActivity.Fighting)
                {
                    Assert.True(row.Regiment is 1 or 3 && row.Model >= 0);
                    Assert.InRange(row.Rank, 1, 3);
                }
                if (row.LastAttack is not { } a || a.Tick != battle.Tick - 1) continue;
                kinds.Add(a.Kind);
                Assert.InRange(a.Chance, 0, 1);
                Assert.InRange(a.Roll, 0, 1);
                Assert.Equal(a.Roll < a.RollStart || a.Roll >= a.RollStart+a.Chance, a.Outcome == "Miss");
                if (a.Kind == "Melee")
                    Assert.Equal((row.Regiment, row.Model, row.Rank), (a.Regiment, a.Model, a.Rank));
            }
        }
        Assert.Contains(FighterActivity.Turning, seen);
        Assert.Contains(FighterActivity.Blocked, seen);
        Assert.Contains("Melee", kinds);
        // Replay with inspection disabled until the seek completes. Every tick is checked.
        var player = new ReplayPlayer(recorder.Export());
        Assert.True(player.SeekTowards(320));
        Assert.Equal(battle.InspectFighters(0), player.Battle.InspectFighters(0));
        Assert.True(player.SeekTowards(0));
        Assert.All(player.Battle.InspectFighters(0), row => Assert.Null(row.LastAttack));
        Assert.True(player.SeekTowards(320));
        Assert.Equal(battle.InspectFighters(0), player.Battle.InspectFighters(0));
    }

    [Fact]
    public void ChargeReportsTheRiderAndRollOncePerImpact()
    {
        var b = (CombatScenarios.Get("line-test:cavalry:180:100:depleted") with { Seed = 17 }).Create();
        b.Issue(new(0, new(OrderKind.Attack, TargetId: 1)));
        var horses = new HashSet<int>();
        while (b.Tick < 170 && b.Result == null)
        {
            b.Step();
            foreach (var row in b.InspectFighters(0))
            {
                if (row.LastAttack is not { Kind: "Charge impact" } a || a.Tick != b.Tick - 1) continue;
                Assert.True(horses.Add(row.Identity));
                Assert.Equal(1, a.Regiment);
                Assert.Equal(0, a.Rank);
                Assert.Equal(a.Roll < a.Chance ? "Kill" : "Miss", a.Outcome);
            }
        }
        Assert.NotEmpty(horses);
    }

    [Fact]
    public void CrewIdentitiesSurviveLossesAndExcludeGunAnchors()
    {
        var scenario = new ScenarioDefinition
        {
            Width = 1100, Height = 900, CombatEnabled = true, ArtilleryEnabled = true, FlexibleCustomMovement = true,
            Units = [
                new() { Id=0, Army=0, Archetype="hanover_rocket_artillery", Position=new(350,400) },
                new() { Id=1, Army=1, Archetype="infantry", Position=new(850,400) }
            ]
        };
        var b = scenario.Create();
        var crew = b.Unit(0)!;
        int original = crew.Strength;
        Assert.Equal(original, b.InspectFighters(0).Length);
        Assert.True(b.March(0)!.RemoveCrew(3));
        crew.Strength--;
        b.Step();
        Assert.Equal(Enumerable.Range(0, original).Where(i => i != 3), b.InspectFighters(0).Select(r => r.Identity));
    }
}
