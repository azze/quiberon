using System.Text.Json;
namespace Quiberon.Simulation;
public sealed record CampaignRules(int Capacity=10,int UpgradeLimit=3,double AutoReplenish=.20,double RewardReplenish=.60,double DecisiveSurvival=.55,double ReserveRecoveryBonus=.25)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public double ReserveReplenish => Math.Min(1,AutoReplenish+ReserveRecoveryBonus);
}
public sealed record PersistentRegiment(int Id,string Name,string Archetype,string Faction,int Strength,int Maximum,string CommanderId,int Battles=0,int Inflicted=0,int ArrivalStage=0);
public sealed record CampaignReward(string Id,string Kind,string Label,string Value="",string? CommanderId=null,string[]? Upgrades=null);
public sealed record CampaignBattleRecord(int Stage,string Encounter,int Winner,double Duration,int Lost,int Remaining,string[] Objectives);
public sealed record CampaignState
{
    public int Version {get;init;}=1;
    public string CampaignId {get;init;}="defence-commonwealth-1796";
    public long Seed {get;init;}
    public CampaignRules Rules {get;init;}=new();
    public int Stage {get;set;}=1;
    public string Phase {get;set;}="overview";
    public string Branch {get;set;}="";
    public string Ending {get;set;}="";
    public int NextRegiment {get;set;}=1;
    public List<PersistentRegiment> Roster {get;set;}=new();
    public HashSet<int> RestingRegiments {get;set;}=new();
    public List<CommanderIdentity> Commanders {get;set;}=new();
    public List<CampaignReward> Rewards {get;set;}=new();
    public List<CampaignBattleRecord> History {get;set;}=new();
    public HashSet<string> Flags {get;set;}=new();
    public string PendingEvent {get;set;}="";
    public ScenarioDefinition? Encounter {get;set;}
}
public sealed record CampaignEventChoice(string Id,string Label,string Description,string[] Flags,string? Unit=null,string? Commander=null);
public sealed record CampaignEvent(string Id,string Title,string Text,CampaignEventChoice[] Choices);
public sealed record CampaignEncounter(string Id,int Stage,string Title,string Date,string Briefing,string KnownEnemy,string[] StartingUnits,Vec2[] Deployment,ScenarioDefinition Scenario,Vec2[]? DefensiveSlots=null);
public static class CampaignContent
{
    static readonly JsonDocument data=JsonDocument.Parse(typeof(CampaignContent).Assembly.GetManifestResourceStream("campaign.json")!);
    public static readonly CampaignRules Rules=data.RootElement.GetProperty("rules").Deserialize<CampaignRules>(ScenarioJson.Options)!;
    public static readonly Dictionary<int,string> StartingCommanders=data.RootElement.GetProperty("startingCommanders").Deserialize<Dictionary<int,string>>(ScenarioJson.Options)!;
    public static readonly string[] StartingUnits=data.RootElement.GetProperty("startingUnits").Deserialize<string[]>()!;
    public static readonly CampaignEvent[] Events=data.RootElement.GetProperty("events").Deserialize<CampaignEvent[]>(ScenarioJson.Options)!;
    private static readonly CampaignEncounter[] authored=data.RootElement.GetProperty("encounters")
        .Deserialize<CampaignEncounter[]>(ScenarioJson.Options)!;
    public static readonly CampaignEncounter[] Encounters=authored.Select(LoadMap).ToArray();

    internal static CampaignEncounter BuiltIn(string id) => authored.Single(e=>e.Id==id);

    private static CampaignEncounter LoadMap(CampaignEncounter encounter)
    {
        using var stream=typeof(CampaignContent).Assembly.GetManifestResourceStream($"campaign.maps.{encounter.Id}.json");
        if(stream is null)return encounter;
        using var reader=new StreamReader(stream);
        return WithMap(encounter,BattleMapDocument.Parse(reader.ReadToEnd()));
    }

    internal static CampaignEncounter WithMap(CampaignEncounter encounter,BattleMapDocument map)
    {
        var scenario=encounter.Scenario;
        if(map.Width!=scenario.Width || map.Height!=scenario.Height)
            throw new ArgumentException($"Campaign map {encounter.Id} must be {scenario.Width} × {scenario.Height} m.");
        return encounter with { Scenario=BindCrossings(scenario with { Terrain=map.Terrain }, scenario.Terrain) };
    }

    // Older prepared saves stored the edited terrain with the original mission IDs.
    // Use their saved terrain and directives, never a newer map or a fresh encounter.
    internal static ScenarioDefinition RepairSavedRoutes(ScenarioDefinition scenario,int stage)
    {
        if (scenario.Mission?.CrossingAssault is not { } assault ||
            assault.Routes.All(r=>scenario.Terrain?.Environment?.Crossings?.Any(c=>c.Id==r.Crossing)==true))
            return scenario;
        var source=authored.FirstOrDefault(e=>e.Stage==stage && e.Scenario.Mission?.CrossingAssault!=null);
        return BindCrossings(scenario,source?.Scenario.Terrain);
    }

    private static ScenarioDefinition BindCrossings(ScenarioDefinition scenario,TerrainDefinition? original)
    {
        if (scenario.Mission is not { CrossingAssault: { } assault } mission ||
            original?.Environment?.Crossings is not { } old) return scenario;
        var sites=scenario.Terrain?.Environment?.Crossings ?? [];
        var bindings=new Dictionary<string,(CrossingDefinition From,CrossingDefinition To)>();
        // Anchor the river on a surviving ID first, then prefer bridges. The nearest
        // ford in map space may be on a different branch of the river network.
        var sources=old.Where(c=>assault.Routes.Any(r=>r.Crossing==c.Id))
            .OrderByDescending(c=>sites.Any(s=>s.Id==c.Id && s.Kind==c.Kind))
            .ThenBy(c=>c.Kind).ThenBy(c=>c.Id,StringComparer.Ordinal);
        string? river=null;
        foreach(var from in sources)
        {
            var to=sites.Where(s=>s.Kind==from.Kind && (river==null || s.RiverId==river) &&
                    !bindings.Values.Any(b=>b.To.Id==s.Id))
                .OrderByDescending(s=>s.Id==from.Id)
                .ThenBy(s=>(s.Position-from.Position).LengthSquared)
                .ThenBy(s=>s.Id,StringComparer.Ordinal).FirstOrDefault();
            if(to==null) continue;
            river=to.RiverId;
            bindings.Add(from.Id,(from,to));
        }

        Vec2 Relocate(string id,Vec2 point)
        {
            var (from,to)=bindings[id];
            if(from.Position==to.Position && from.Facing==to.Facing && from.Length==to.Length) return point;
            var axis=Vec2.Direction(from.Facing);
            var forward=Vec2.Direction(to.Facing);
            if(axis.Dot(forward)<0) forward *= -1;
            var offset=point-from.Position;
            double along=offset.Dot(axis);
            double clearance=Math.Max(0,to.Length-from.Length)/2;
            return to.Position + forward*(along+Math.Sign(along)*clearance) +
                new Vec2(-forward.Y,forward.X)*Vec2.Cross(axis,offset);
        }

        var routes=assault.Routes.Where(r=>bindings.ContainsKey(r.Crossing)).Select(r=>
            new CrossingAssaultRoute(bindings[r.Crossing].To.Id,Relocate(r.Crossing,r.Assembly),
                Relocate(r.Crossing,r.Landing))).ToArray();
        var directives=mission.Directives?.Select(d=>
        {
            if(d.Crossing is not { } id || !assault.Routes.Any(r=>r.Crossing==id)) return d;
            if(!bindings.ContainsKey(id)) return d with { Crossing=null,Waypoints=[] };
            return d with { Crossing=bindings[id].To.Id,Waypoints=d.Waypoints.Select(p=>Relocate(id,p)).ToArray() };
        }).ToArray();
        // A bridgehead that covered an authored landing must still cover it.
        // Leave objectives elsewhere on the battlefield at their authored positions.
        var objectives=mission.Objectives.Select(o=>
        {
            if(o.Id!=assault.ObjectiveId) return o;
            var anchor=assault.Routes.FirstOrDefault(r=>bindings.ContainsKey(r.Crossing) &&
                (r.Landing-o.Position).Length<=o.Radius);
            if(anchor==null) return o;
            var point=Relocate(anchor.Crossing,o.Position);
            return point.X>0 && point.X<scenario.Width && point.Y>0 && point.Y<scenario.Height
                ? o with { Position=point } : o;
        }).ToArray();
        return scenario with { Mission=mission with { Directives=directives,Objectives=objectives,
            CrossingAssault=routes.Length==0 ? null : assault with { Routes=routes } } };
    }
    public static CampaignEncounter Encounter(int stage,string branch)=>Encounters.Single(e=>e.Stage==stage && (stage!=4 || e.Id.EndsWith(branch,StringComparison.Ordinal)));
}
