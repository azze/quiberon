using Quiberon.Simulation;

internal sealed class VistulaComparison
{
    private readonly BattleSimulation battle;
    private readonly Regiment[] prussians;
    private readonly Regiment battery;
    private readonly Vec2 batteryStart;
    private readonly ObjectiveDefinition objective;
    private readonly CrossingGeometry[] crossings;
    private readonly List<Entry> firstEntries = new();
    private readonly Dictionary<int, double> firstRouts = new();
    private readonly record struct Entry(int UnitId,string Crossing,double Seconds,bool AfterRout);
    private double? firstSalvoTime;
    private Vec2? firstSalvoPosition;
    private double objectivePresence, contestedTime;
    private int maxBridgehead;

    public VistulaComparison(BattleSimulation battle)
    {
        this.battle = battle;
        prussians = battle.Units.Where(u => u.Army == 1).ToArray();
        battery = prussians.Single(u => u.Archetype.Category == UnitCategory.Artillery);
        batteryStart = battery.Position;
        objective = battle.Mission!.Definition.Objectives.Single(o => o.Id == "primary");
        crossings = battle.Terrain.Environment.Crossings.ToArray();
    }

    internal static ScenarioDefinition Configure(ScenarioDefinition definition,string ai,string defence)
    {
        var mission = definition.Mission!;
        if (ai != "coordinated") mission = mission with { CrossingAssault = null };
        if (ai == "scripted") mission = mission with
        {
            Assignments = mission.Assignments?.Where(a => a.Kind != "bombard").ToArray()
        };
        if (defence == "open") definition = definition with
        {
            // Keep the same roster at the eastern edge, beyond the objective and both approaches.
            Units = definition.Units.Select(u => u.Army != 0 ? u : u with
            {
                Position = new(1060 + 85 * (u.Id % 2), 105 + 160 * (u.Id / 2)),
                Autonomy = AutonomyMode.Hold
            }).ToArray(),
            AiArmies = [1]
        };
        if (defence == "open") mission = mission with
        {
            Directives = mission.Directives?.Select(p => definition.Units.Any(u => u.Id == p.UnitId && u.Army == 0)
                ? p with { Waypoints = [] } : p).ToArray()
        };
        return definition with { Mission = mission };
    }

    internal void Sample()
    {
        if (firstSalvoTime is null && battery.ShotsFired > 0)
        {
            firstSalvoTime = battle.Time;
            firstSalvoPosition = battery.Position;
        }
        foreach (var u in prussians)
        {
            if (u.State == MoraleState.Routing) firstRouts.TryAdd(u.Id,battle.Time);
            if (!u.Effective || firstEntries.Any(e => e.UnitId == u.Id)) continue;
            var crossing = crossings.FirstOrDefault(c => c.Rect.Contains(u.Position));
            if (crossing is null) continue;
            string id = crossing.Definition.Id;
            bool afterRout = firstEntries.Any(e => e.Crossing == id &&
                firstRouts.TryGetValue(e.UnitId,out var routedAt) && routedAt > e.Seconds && routedAt < battle.Time);
            firstEntries.Add(new(u.Id,id,battle.Time,afterRout));
        }
        int inZone = prussians.Count(ControlsObjective);
        if (inZone == 0) return;
        maxBridgehead = Math.Max(maxBridgehead,inZone);
        objectivePresence += Rules.Dt;
        if (battle.Units.Any(u => u.Army != 1 && ControlsObjective(u))) contestedTime += Rules.Dt;
    }

    private bool ControlsObjective(Regiment u) => u.Effective && !u.NonCombatant &&
        u.Strength >= Math.Max(5,u.MaximumStrength*.05) && (u.Position-objective.Position).Length <= objective.Radius;

    internal object Report(string ai,string defence,string deployment) => new
    {
        ai, defence, deployment, batteryStart, firstSalvoTime, firstSalvoPosition,
        batterySalvos = battery.ShotsFired, batteryDamage = battery.DamageInflicted,
        batteryLosses = battle.InitialUnitStrength[battery.Id]-battery.Strength, batteryMovement = battery.MovingSeconds,
        objectivePresence, contestedTime, maxBridgehead, entriesAfterRout = firstEntries.Count(e => e.AfterRout), firstEntries,
        final = prussians.Select(u => new {u.Id,u.Position,u.Strength,u.State,u.AiArmyPlan,u.AiIntention,u.Navigation.Status})
    };
}
