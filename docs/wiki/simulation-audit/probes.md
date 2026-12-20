# Standalone probes for the [movement and combat audit](../simulation-audit.md)

These are diagnostic listings for the December 2026 working tree. They do
not belong to the game build. Run the setup in Bash from the repository root.
The temporary executable uses the runner assembly name to read internal
simulation counters. All battles and artificial placements live in memory.

```bash
bash tools/dotnet.sh build godot/Simulation.Runner -c Release
tmp=$(mktemp -d)
cat > "$tmp/audit.csproj" <<EOF
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <AssemblyName>Simulation.Runner</AssemblyName>
  </PropertyGroup>
  <ItemGroup>
    <Reference Include="Simulation">
      <HintPath>$PWD/godot/Simulation/bin/Release/net10.0/Simulation.dll</HintPath>
    </Reference>
  </ItemGroup>
</Project>
EOF
```

Save one C# block at a time as `$tmp/Program.cs`. Keep the working directory
at the repository root for content lookup.

```bash
bash tools/dotnet.sh run --project "$tmp/audit.csproj" -c Release > "$tmp/out" 2> "$tmp/log"
```

Read or copy both outputs before starting another probe. The combat probe
writes CSV to stdout and weapon counts to stderr. [damage.csv](damage.csv)
pivots the latter by casualty reason, filling absent reasons with zero. Verify
each row sums to both armies’ losses in [combat.csv](combat.csv) before using
these totals. The event buffer is bounded and polling can miss events in
larger battles. The allocation probe samples .NET 10 runtime events and
depends on that runtime’s payload layout. It should run separately from timings.

## Overlap and effective modes

```csharp
using Quiberon.Simulation;
foreach (var shared in new[] { false, true })
{
    var s = new ScenarioDefinition {
        Width = 900,
        Height = 600,
        FlexibleCustomMovement = shared,
        IndependentCompanies = shared,
        BattalionCompanies = shared,
        Units =
            [new() { Id = 0, Army = 0, Position = new(300, 300) }, new() { Id = 1, Army = 0, Position = new(301, 300) }]
    };
    var b = s.Create();
    var u = b.Unit(1)!;
    for (int k = 1; k <= 700; k++)
    {
        b.Step();
        if (k is 1 or 21 or 120 or 600 or 700)
            Console.WriteLine(
                $"{shared} {b.Tick} p={u.Position.X:F2}/{u.Position.Y:F2} goal={u.SettlingGoal} march={b.March(1)?.Destination?.Position} cong={u.Congestion:F2} state={u.MovementState}");
    }
}
foreach (int i in Enumerable.Range(1, 6))
{
    var c = CampaignSession.New(1796);
    c.State.Stage = i;
    c.State.Branch = "rescue";
    var s = c.PrepareBattle(true);
    var b = s.Create();
    Console.WriteLine(
        $"{i} {s.InfantryMelee} flexible {b.Units.Count(x=>b.UsesFlexibleMarch(x.Id))}/{b.Units.Count} noncombat {b.Units.Count(x=>x.NonCombatant)}");
}
foreach (var g in CombatScenarios.Available.Select(n => CombatScenarios.Get(n.Id))
             .GroupBy(s => (s.FlexibleInfantryTrial, s.SharedMarchRegiments != null, s.FlexibleCustomMovement,
                            s.BattalionCompanies, s.IndependentCompanies, s.InfantryMelee)))
    Console.WriteLine($"{g.Key} {g.Count()}");
foreach (var g in Directory.GetFiles("scenarios/presets", "*.json")
             .Select(n => BattleConfiguration.Load(n).Scenario())
             .GroupBy(s => (s.BattalionCompanies, s.IndependentCompanies, s.InfantryMelee)))
    Console.WriteLine($"presets {g.Key} {g.Count()}");
```

## Casualties and tick counters

```csharp
using Quiberon.Simulation;
using System.Diagnostics;
using System.Globalization;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var stages = new List<(string, ScenarioDefinition, int)>();
foreach (var n in new[] { "company_river_crossing", "balanced_engagement", "squadron_rear_charges" })
{
    var s = BattleConfiguration.Load("scenarios/presets/" + n + ".json").Scenario() with { Seed = 17 };
    stages.Add((n, s, 1800));
}
foreach (var index in new[] { 1, 3, 6 })
{
    var session = CampaignSession.New(1796);
    session.State.Stage = index;
    session.State.Branch = "rescue";
    if (index > 1)
        session.State.Flags.UnionWith(["british", "haudenosaunee"]);
    var s = session.PrepareBattle(true);
    foreach (var mode in new[] { InfantryMeleeMode.Exchanges })
        stages.Add((session.Current.Id, s with { InfantryMelee = mode }, (int)(s.Mission!.Timeout * 10)));
}
Console.WriteLine("case,seed,mode,seconds,result,first_engagement,blue_lost,red_lost,ranged,melee,charge_impacts,charge_" +
                  "successes,impact_losses,pursuit_kills,resistance_kills,routs,rallies,melee_strikes," +
                  "volley_count,artillery_shots,pursuit_strikes,settle_ticks,marchless_ticks,elapsed_ms,plans_ms," +
                  "steer_ms,contact_ms,ai_ms,intent_bytes,move_bytes,combat_bytes,morale_bytes");
foreach (var (name, def, limit) in stages)
{
    var b = def.Create(true);
    var m = b.Metrics;
    int settling = 0, fallback = 0;
    double wall = 0;
    long seq = -1;
    var byWeapon = new Dictionary<string, int>();
    for (int k = 0; k < limit && b.Result == null; k++)
    {
        long start = Stopwatch.GetTimestamp();
        def.IssueScheduled(b);
        b.Step();
        wall += Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        foreach (var u in b.Units.Where(u => u.Active && !u.NonCombatant))
        {
            if (!b.UsesFlexibleMarch(u.Id))
                fallback++;
            else if (u.SettlingGoal != null)
                settling++;
        }
        if ((k % 50) == 0 || k == limit - 1 || b.Result != null)
        {
            foreach (var e in b.Events)
            {
                if (e.Sequence <= seq)
                    continue;
                seq = e.Sequence;
                if (e.Kind != "casualties")
                    continue;
                string key = e.Message.Split(" lost to ").Last();
                byWeapon[key] = byWeapon.GetValueOrDefault(key) + e.Losses;
            }
        }
        if (name == "company_river_crossing" && k % 100 == 99)
            Console.Error.WriteLine($"t={b.Time} x={b.Unit(0)!.Position.X:F1} state={b.Unit(0)!.MovementState}");
    }
    var u0 = b.Units.Where(u => u.Army == 0).Sum(u => u.RangedLosses + u.MeleeLosses);
    var u1 = b.Units.Where(u => u.Army == 1).Sum(u => u.RangedLosses + u.MeleeLosses);
    Console.WriteLine(
        $"{name},{def.Seed},{b.Rules.InfantryMelee},{b.Time:F1},{b.Result?.Id??"window"},{m.FirstEngagement:F1},{u0},{u1},{b.Units.Sum(u=>u.RangedLosses)},{b.Units.Sum(u=>u.MeleeLosses)},{m.ChargeImpacts},{m.ChargeSuccesses},{m.ImpactCasualties},{m.PursuitCasualties},{m.PursuitLosses},{m.Routs},{m.Rallies},{m.MeleeExchanges},{m.Volleys},{m.ArtilleryShots},{m.PursuitExchanges},{settling},{fallback},{wall:F2},{m.MovementPlanningMilliseconds:F2},{m.MovementSteeringMilliseconds:F2},{m.MovementContactMilliseconds:F2},{m.AiMilliseconds:F2},{m.IntentAllocatedBytes},{m.MovementAllocatedBytes},{m.CombatAllocatedBytes},{m.MoraleAllocatedBytes}");
    Console.Error.WriteLine($"{name} {b.Rules.InfantryMelee} {b.Result?.Rule ?? "window"} {m.Casualties} " +
                            string.Join(" ", byWeapon.Select(pair => $"{pair.Key}={pair.Value}")));
}
```

## Projectile gap and allocations

Historical probe for the pre-cleanup build. The current [integration tests](../../../godot/Simulation.Tests/MovementCombatIntegrationTests.cs) construct the new per-gun cone and compare survivors by identity.

```csharp
using Quiberon.Simulation;
using System.Diagnostics.Tracing;
foreach (string name in Directory.GetFiles("scenarios/presets", "*.json").Order())
{
    var cfg = BattleConfiguration.Load(name);
    if (!cfg.BattalionCompanies)
        Console.WriteLine($"{name} legacy flag present: {File.ReadAllText(name).Contains("battalion_companies")}");
}
foreach (var type in new[] { "round_shot", "canister" })
{
    var s = CombatScenarios.Get("line-test:infantry:180:100");
    var b = s.Create();
    var red = b.March(1)!;
    foreach (var h in red.Snapshot().Where(h => Math.Abs(h.Position.Y - 200) < 6))
    {
        red.RemoveSoldier(h.Identity);
        b.Unit(1)!.Strength--;
    }
    red.UpdateSharedExtent();
    b.Artillery.Add(new() { Type = type, OwnerId = 0, Position = new(338, 200), Velocity = new(150, 0), Height = 1.1 });
    b.Step();
    Console.WriteLine(
        $"{type} {b.Metrics.ProjectileHits} hits {b.Metrics.Casualties} losses. Nearest file y offset {red.Snapshot().Min(h=>Math.Abs(h.Position.Y-200))}");
}
var env =
    BattleConfiguration.Load("scenarios/presets/company_river_crossing.json").Scenario().Create().Terrain.Environment;
var center = env.Crossings.First().Definition.Position;
foreach (var origin in new[] { new Vec2(120, 250), center, center + new Vec2(0, 40) })
{
    long start = GC.GetAllocatedBytesForCurrentThread();
    int open = 0;
    for (int i = 0; i < 20000; i++)
    {
        if (i == 1000)
        {
            open = 0;
            start = GC.GetAllocatedBytesForCurrentThread();
        }
        if (env.FootpathWaterClear(origin, origin + new Vec2(.2, 0), UnitCategory.Infantry, .3))
            open++;
    }
    long end = GC.GetAllocatedBytesForCurrentThread();
    Console.WriteLine($"{origin} passes {open}/19000 {(end-start)/19000d:F2} B");
}
using var sample = new AllocationListener();
foreach (var level in new[] { "company_river_crossing", "balanced_engagement", "vistula" })
{
    ScenarioDefinition s;
    if (level == "vistula")
    {
        var c = CampaignSession.New(1796);
        c.State.Stage = 3;
        c.State.Branch = "rescue";
        c.State.Flags.UnionWith(["british", "haudenosaunee"]);
        s = c.PrepareBattle(true);
    }
    else
        s = BattleConfiguration.Load($"scenarios/presets/{level}.json").Scenario() with { Seed = 17 };
    var b = s.Create(true);
    for (int k = 0; k < 1800 && b.Result == null; k++)
    {
        s.IssueScheduled(b);
        b.Step();
    }
    Thread.Sleep(250);
    lock (sample.Counts)
    {
        Console.WriteLine($"{level}, samples {sample.Counts.Values.Sum()}");
        foreach (var p in sample.Counts.OrderByDescending(x => x.Value).Take(9))
            Console.WriteLine($"{p.Value} {p.Key}");
        sample.Counts.Clear();
    }
}
class AllocationListener : EventListener
{
    public Dictionary<string, int> Counts = new();
    protected override void OnEventSourceCreated(EventSource s)
    {
        if (s.Name == "Microsoft-Windows-DotNETRuntime")
            EnableEvents(s, EventLevel.Verbose, (EventKeywords)1);
    }
    protected override void OnEventWritten(EventWrittenEventArgs e)
    {
        if (e.EventId != 10 || e.Payload == null || Counts == null)
            return;
        var type = e.Payload[5]?.ToString() ?? "?";
        lock (Counts) Counts[type] = Counts.GetValueOrDefault(type) + 1;
    }
}
```

## Controller transitions at reinforcement entry

```csharp
using Quiberon.Simulation;
foreach (var i in new[] { 3, 4, 5 })
{
    var session = CampaignSession.New(1796);
    session.State.Stage = i;
    session.State.Branch = "intercept";
    session.State.Flags.UnionWith(["british", "haudenosaunee"]);
    var s = session.PrepareBattle(true);
    var b = s.Create();
    Console.WriteLine($"{i} {session.Current.Id} {s.InfantryMelee}");
    var prev = new Dictionary<int, string>();
    while (b.Tick < 2200 && b.Result == null)
    {
        b.Step();
        foreach (var u in b.Units)
        {
            var state = !u.Active                   ? "inactive"
                        : u.NonCombatant            ? "convoy"
                        : b.UsesFlexibleMarch(u.Id) ? "march"
                                                    : "no march";
            if ((prev.GetValueOrDefault(u.Id) ?? "march") != state)
                Console.WriteLine(
                    $"{b.Tick} {u.Name} {u.Id} {state} {u.Formation} {u.TransitionLeft} {u.AboutTurnTicks} {u.Navigation.Status} {u.Position} pass={b.Terrain.Environment.Passable(u.Rect,u.Archetype.Category)}");
            prev[u.Id] = state;
        }
    }
}
```
