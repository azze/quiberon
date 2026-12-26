using Godot;
using Quiberon.Simulation;
using System;
using System.Linq;
using System.IO;
using System.Text.Json;
using System.Collections.Generic;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;

/// <summary>Godot-only adapter. The referenced Simulation assembly has no Godot dependency.</summary>
public partial class LiveSimulationBridge : RefCounted
{
    private bool campaignMode;
    private bool campaignCommitted;
    public bool IsCampaign()=>campaignMode;
    public string GetScenarioDefinitionJson()=>JsonSerializer.Serialize(definition,ScenarioJson.Options);
    public bool InitializeCampaign()
    {
        if(CampaignBridge.Current?.State.Encounter is not { } encounter)return false;
        campaignMode=true;custom=null;Deployment=true;Initialize(encounter);return true;
    }
    public bool CompleteCampaign()
    {
        if(!campaignMode || battle.Result is null)return false;
        try{if(!campaignCommitted){CampaignBridge.Current!.Complete(battle);campaignCommitted=true;}if(!CampaignBridge.Laboratory)CampaignBridge.Current!.Save(ProjectSettings.GlobalizePath("user://commonwealth-campaign-v1.json"));return true;}catch(Exception e) when(e is ArgumentException or System.IO.IOException or UnauthorizedAccessException){SetupError=e.Message;return false;}
    }
    public string GetMissionJson()=>battle.Mission is null?"":JsonSerializer.Serialize(new{definitions=battle.Mission.Definition.Objectives,states=battle.Mission.Objectives,pending=(battle.Mission.Definition.Directives??[]).Where(d=>!battle.Mission.Arrived(d.UnitId)).Select(d=>d.UnitId),time=battle.Time,result=battle.Result},ScenarioJson.Options);
    private BattleSimulation battle = null!;
    private SimulationClock clock = null!;
    private GDictionary previous = new(), current = new();
    private readonly Dictionary<int, (int Tick, MarchDestinationSnapshot? Destination)> queuedMarch = new();
    private ScenarioDefinition definition = null!;
    private int rerolls;
    private BattleConfiguration? custom;
    public string SetupError { get; private set; } = "";
    public bool Deployment { get; private set; }
    public bool InitializeCustom(string json)
    {
        try { var next=BattleConfiguration.Parse(json).Prepare();campaignMode=false;Deployment=true;Initialize(next.Scenario(),planArmyDeployment:false);custom=next;SetupError="";return true; }
        catch(Exception e) when(e is ArgumentException or InvalidDataException or JsonException){SetupError=e.Message;return false;}
    }
    public string ConfigurationWeather(string json,string type)
    {
        try{if(!Enum.TryParse<WeatherType>(type,true,out var weather))throw new ArgumentException("Unknown weather preset.");var c=BattleConfiguration.Parse(json).Prepare();var terrain=c.Terrain!;c=c with{Terrain=terrain with{Environment=(terrain.Environment??new()) with{Weather=terrain.Environment?.Weather is { } existing && existing.Type==weather?existing:new(weather)}}};c.Validate();SetupError="";return c.ToJson();}
        catch(ArgumentException e){SetupError=e.Message;return "";}
    }
    public string GetDefaultConfiguration()=>new BattleConfiguration().ToJson();
    public string NormalizeConfiguration(string json)
    {try{SetupError="";return BattleConfiguration.Parse(json).Prepare().ToJson();}catch(Exception e) when(e is ArgumentException or InvalidDataException or JsonException){SetupError=e.Message;return "";}}
    public string NormalizeMapConfiguration(string json)
    {
        try
        {
            var configuration=BattleConfiguration.Parse(json);
            configuration=configuration with { Terrain=configuration.ResolveTerrain() };
            configuration.Validate(false);
            SetupError="";
            return configuration.ToJson();
        }
        catch(ArgumentException e){SetupError=e.Message;return "";}
    }
    public string ExportMapDocument(string json)
    {
        try
        {
            var c=BattleConfiguration.Parse(json);
            var map=new BattleMapDocument(c.Width,c.Height,c.ResolveTerrain());
            map.Validate();
            SetupError="";
            return map.ToJson();
        }
        catch(ArgumentException e){SetupError=e.Message;return "";}
    }

    public string ImportMapDocument(string json)
    {
        try
        {
            var map=BattleMapDocument.Parse(json);
            SetupError="";
            return MapDraft(map.Width,map.Height,map.Terrain);
        }
        catch(Exception e) when(e is ArgumentException or JsonException){SetupError=e.Message;return "";}
    }

    public GArray GetCampaignMapChoices()=>new(CampaignContent.Encounters.Select(e=>Variant.From(new GDictionary{
        ["id"]=e.Id,["title"]=e.Title
    })).ToArray());

    public string GetCampaignMapDraft(string id)
    {
        var encounter=CampaignContent.Encounters.FirstOrDefault(e=>e.Id==id);
        if(encounter is null){SetupError="Unknown campaign battlefield.";return "";}
        var map=encounter.Scenario;
        SetupError="";
        return MapDraft(map.Width,map.Height,map.Terrain??new());
    }

    private static string MapDraft(double width,double height,TerrainDefinition terrain)=>
        new BattleConfiguration{Width=width,Height=height,Terrain=terrain}.ToJson();

    public GArray GetTerrainPresets()=>new(BattleConfiguration.TerrainPresets.Select(name=>Variant.From(name)).ToArray());
    public int GetTerrainGeneratorVersion()=>BattleConfiguration.CurrentTerrainGenerator;
    public GArray GetBattlePresets()=>new(typeof(BattleSimulation).Assembly.GetManifestResourceNames().Where(n=>n.StartsWith("battle_presets.",StringComparison.Ordinal)).Order().Select(n=>Variant.From(n["battle_presets.".Length..^5])).ToArray());
    public string GetBattlePreset(string id)
    {using var stream=typeof(BattleSimulation).Assembly.GetManifestResourceStream($"battle_presets.{id}.json");return stream is null?"":new StreamReader(stream).ReadToEnd();}
    public string GetConfiguration()=>custom?.ToJson()??new BattleConfiguration().ToJson();
    public GDictionary GetConfigurationSeeds(string json)
    {try{var c=BattleConfiguration.Parse(json);return new(){["battle"]=c.Seed.ToString(System.Globalization.CultureInfo.InvariantCulture),["commander"]=c.CommanderSeed.ToString(System.Globalization.CultureInfo.InvariantCulture),["terrain"]=c.TerrainSeed.ToString(System.Globalization.CultureInfo.InvariantCulture)};}catch(ArgumentException){return new(){["battle"]="17",["commander"]="1729",["terrain"]="17"};}}
    public bool IsDeployment()=>Deployment;
    public int GetPlayerArmy()=>definition.PlayerArmy;
    public bool IsCustom()=>custom is not null;
    public bool StartDeployedBattle()
    {
        if (!Deployment) return false;
        try
        {
            if (campaignMode) CampaignBridge.Current!.Begin();
            else if (custom is null) return false;
            else
            {
                custom.Validate();
                // Finalize the plan from the saved recipe and current army strategies at tick zero.
                Initialize(custom.Scenario(), recordCustom:true);
            }
            Deployment=false;
            RefreshFrames();
            SetupError="";
            return true;
        }
        catch(ArgumentException e) { SetupError=e.Message;return false; }
    }
    private bool HiddenDuringDeployment(int army) => Deployment && army != GetPlayerArmy() &&
        (campaignMode || battle.Ai.Armies.ContainsKey(army));
    private Rect2 CampaignZone()
    {
        if (definition.PlayerDeploymentArea is { } area)
            return new(Position(area.Min),Position(area.Max-area.Min));
        return definition.Mission?.PlayerZone=="east"?new(800,20,(float)battle.Rules.Width-820,(float)battle.Rules.Height-40):new(20,20,530,(float)battle.Rules.Height-40);
    }
    public GArray GetDeploymentZones()
    {
        if (campaignMode) return new() { CampaignZone() };
        if (custom is null) return new();
        int army = GetPlayerArmy();
        return new() { new Rect2((float)custom.ZoneLeft(army), 20,
            (float)(custom.ZoneRight(army)-custom.ZoneLeft(army)), (float)custom.Height-40) };
    }
    private string CampaignPlacementError(int id,Vector2 position,double facing,string formation)
    {
        if(!Deployment || battle.Unit(id)is not {Army:0,Active:true} unit || id>=800 || !Enum.TryParse<Formation>(formation,true,out var f))return "Only your persistent active regiments can be deployed; scenario allies have fixed starting positions.";
        if(!float.IsFinite(position.X) || !float.IsFinite(position.Y) || !double.IsFinite(facing) || !unit.Archetype.Formations.Contains(f))return "Invalid formation or facing.";
        var shape=unit.Footprint(f);
        var candidate=new OrientedRect(new(position.X,position.Y),facing,shape.Width,shape.Depth);var zone=CampaignZone();
        for(int i=0;i<4;i++){var point=candidate.Corner(i);if(!zone.HasPoint(new((float)point.X,(float)point.Y)))return "Whole formation must fit the blue deployment area.";}
        if(!battle.Terrain.Environment.Passable(candidate,unit.Archetype.Category) || battle.Units.Any(other=>other.Id!=id && other.Active && OrientedRect.Touching(candidate,other.Rect,3)))return "Formation overlaps impassable terrain or another regiment.";
        return "";
    }
    public bool EditDeployment(int id,Vector2 position,double facing,string formation)
    {
        if(campaignMode){
            SetupError=CampaignPlacementError(id,position,facing,formation);if(SetupError!="")return false;
            var pos=new Vec2(position.X,position.Y);var shape=Enum.Parse<Formation>(formation,true);
            definition=definition with{Units=definition.Units.Select(d=>d.Id==id?d with{Position=pos,Facing=facing,Formation=shape}:d).ToArray()};Initialize(definition);return true;
        }
        if(!Deployment || custom is null || battle.Unit(id) is not { } unit ||
            unit.Army!=GetPlayerArmy() || !Enum.TryParse<Formation>(formation,true,out var f))return false;
        try {var next=custom.EditPlacement(id,new(position.X,position.Y),facing,f);Initialize(next.Scenario(),planArmyDeployment:false);custom=next;SetupError="";return true;}
        catch(ArgumentException e){SetupError=e.Message;return false;}
    }
    public bool ResetDeployment()
    {if(campaignMode && Deployment){Initialize(CampaignBridge.Current!.State.Encounter!);return true;}if(!Deployment || custom is null)return false;try{var next=custom.ResetDeployment();Initialize(next.Scenario(),planArmyDeployment:false);custom=next;SetupError="";return true;}catch(ArgumentException e){SetupError=e.Message;return false;}}
    public bool LoadConfiguration(string path)
    {try{return InitializeCustom(BattleConfiguration.Load(path).ToJson());}catch(Exception e) when(e is IOException or UnauthorizedAccessException or ArgumentException){SetupError=e.Message;return false;}}
    public bool SaveConfiguration(string path)
    {if(custom is null)return false;try{custom.Save(path);SetupError="";return true;}catch(Exception e) when(e is IOException or UnauthorizedAccessException or ArgumentException){SetupError=e.Message;return false;}}
    public string GetBattleReportJson(){if(Deployment)return "";var node=JsonSerializer.SerializeToNode(BattleReport.Capture(battle),ScenarioJson.Options)!;node["seedText"]=battle.Seed.ToString(System.Globalization.CultureInfo.InvariantCulture);return node.ToJsonString(ScenarioJson.Options);}
    public bool Rematch(long seed)
    {if(campaignMode || IsReplay())return false;if(custom is not null)custom=custom with{Seed=seed};definition=definition with{Seed=seed};Deployment=false;Initialize(definition, recordCustom:custom is not null);return true;}
    public GArray GetArchetypes() => GetSetupArchetypes("",false);
    public GArray GetSetupArchetypes(string configuration,bool preferLibrary)
    {
        var saved=configuration.Length==0 ? null : BattleConfiguration.Parse(configuration).Templates;
        var library=UnitDesignerBridge.ReadLibrary();
        var templates=(preferLibrary ? library.Concat(saved??[]) : (saved??[]).Concat(library)).DistinctBy(a=>a.Id);
        var result=new GArray();
        foreach(var a in Archetypes.All.Concat(templates))
            result.Add(CatalogueEntry(a));
        return result;
    }

    public GDictionary DraftEntry(string draft)
    {
        var entry=CatalogueEntry(UnitTemplates.Import(draft));
        entry["name"]=entry["name"].AsString()+" (draft)";
        return entry;
    }
    private static GDictionary CatalogueEntry(RegimentArchetype a) =>
        new GDictionary{["template_json"]=UnitTemplates.Custom(a.Id)?UnitTemplates.Export(a):"",["id"]=a.Id,["name"]=a.DisplayName,["category"]=Text(a.Category),["maximum"]=a.Strength,["faction"]=a.Faction,["role"]=a.Role,["campaign_core"]=a.CampaignCore,["speed"]=a.Speed,["melee_skill"]=a.MeleeSkill,["range"]=a.Weapon?.Range??0,["reload"]=a.Weapon?.ReloadSeconds??0,["cycle"]=a.Weapon?.CycleSeconds??0,["magazine_capacity"]=a.Weapon?.MagazineCapacity??0,["formations"]=new GArray(a.Formations.Select(f=>Variant.From(Text(f))).ToArray()),["ability"]=a.Ability};
    public GArray GetHistoricalCommanders(int id)
    {
        var result=new GArray();if(battle.Unit(id)is not { } u)return result;
        foreach(var d in HistoricalCommanders.All.Where(d=>!d.ArmyLevel && d.Categories.Contains(Text(u.Archetype.Category))))result.Add(new GDictionary{
            ["id"]=d.Id,["name"]=d.Name,["faction"]=d.Faction,["personality"]=d.Personality,["specialization"]=d.SpecializationName,
            ["description"]=d.Description,["role"]=d.CampaignRole,["alternative_names"]=string.Join(", ",d.AlternativeNames),
            ["assigned"]=battle.Units.Any(v=>v.Id!=id && v.Commander.DefinitionId==d.Id) || battle.ArmyCommanders.Any(a=>a.CommanderId==d.Id)});
        return result;
    }
    public string GetCommanderRosterKey()=>string.Join("|",battle.Units.Select(u=>u.Commander.Id+":"+u.Commander.DefinitionId))+string.Join("|",battle.ArmyCommanders.Select(a=>a.Army+":"+a.CommanderId));
    public string GetHistoricalDefinition(int id)=>battle.Unit(id)?.Commander.DefinitionId??"";
    public GArray GetArmyCommanders()=>new(HistoricalCommanders.All.Where(d=>d.ArmyLevel).Select(d=>Variant.From(new GDictionary{["id"]=d.Id,["name"]=d.Name,["description"]=d.Description})).ToArray());
    public string GetArmyCommander(int army)=>battle.ArmyCommanders.FirstOrDefault(a=>a.Army==army)?.CommanderId??"";
    public bool AssignHistoricalCommander(int id,string definitionId)
    {
        try{if(IsReplay() || campaignMode || battle.Tick!=0 || !AssignOfficer(id,HistoricalCommanders.Get(definitionId).Create())){SetupError="Historical officer is already assigned, incompatible, or setup has ended.";return false;}SaveOfficers();SetupError="";return true;}
        catch(ArgumentException e){SetupError=e.Message;return false;}
    }
    public bool AssignArmyCommander(int army,string definitionId)
    {
        if(IsReplay() || campaignMode || battle.Tick!=0 || !battle.Rules.CommandersEnabled)return false;
        try{
            var leaders=battle.ArmyCommanders.Where(a=>a.Army!=army).ToList();
            if(definitionId!="")leaders.Add(new(army,definitionId));
            if(recorder!=null)recorder.SetArmyCommanders(leaders);else battle.SetArmyCommanders(leaders);
            definition=definition with{ArmyCommanders=battle.ArmyCommanders.ToArray()};
            if(custom is not null)custom=custom with{ArmyCommanders=definition.ArmyCommanders};
            if(battle.Ai.Armies.TryGetValue(army,out var strategy))SetStrategy(army,definitionId!="" && HistoricalCommanders.Get(definitionId).Specialization=="speed_and_shock" && strategy=="balanced"?"all_out_attack":strategy);
            definition=definition with{AiStrategies=new(battle.Ai.Armies)};if(custom is not null)custom=custom with{AiStrategies=[definition.AiStrategies.GetValueOrDefault(0,"balanced"),definition.AiStrategies.GetValueOrDefault(1,"balanced")]};
            SaveOfficers();SetupError="";return true;
        }catch(ArgumentException e){SetupError=e.Message;return false;}
    }
    public GArray GetUpgrades(int id)
    {var result=new GArray();if(battle.Unit(id)is not { } u)return result;foreach(var d in UpgradeSystem.Definitions.Where(d=>UpgradeSystem.Eligible(u.Archetype,d.Id)))result.Add(new GDictionary{["id"]=d.Id,["name"]=d.Name,["description"]=d.Description,["selected"]=u.Commander.Upgrades?.Contains(d.Id)==true});return result;}
    public bool SetCommanderUpgrades(int id,GArray upgrades)
    {
        if(IsReplay() || campaignMode || battle.Tick!=0 || battle.Unit(id)is not { } u)return false;
        try{if(!AssignOfficer(id,u.Commander with{Upgrades=upgrades.Select(v=>v.AsString()).ToArray()}))return false;SaveOfficers();SetupError="";return true;}
        catch(ArgumentException e){SetupError=e.Message;return false;}
    }
    public bool InitializeCombatScenario(string id, long seed, bool dynamics=true,string draft="")
    {
        custom=null;Deployment=false;
        try {
            RegimentArchetype[]? templates=null;
            if (id.StartsWith(CombatScenarios.LineTestPrefix) || id.StartsWith(CombatScenarios.ScythemenTestPrefix))
                templates=draft.Length>0 ? [UnitTemplates.Import(draft)] : UnitDesignerBridge.ReadLibrary();
            var scenario = CombatScenarios.Get(id,templates);
            Initialize(scenario.FlexibleInfantryTrial ? scenario with { Seed = seed } :
                scenario with { Seed = seed, MoraleEnabled = dynamics, CavalryEnabled = dynamics, ArtilleryEnabled = dynamics, SpecialistsEnabled = dynamics });
            return true;
        }
        catch(Exception e) when(e is ArgumentException or JsonException){SetupError=e.Message;return false;}
    }
    public void InitializeScenario(int count, bool withTerrain, long seed)
    { custom=null;Deployment=false;Initialize(ScenarioDefinition.Sandbox(count, withTerrain) with { Seed = seed }); }
    private ReplayRecorder? recorder;
    private ReplayPlayer? replay;
    private ReplayFile? recording;
    public bool IsReplay() => replay != null;
    public bool CanSaveReplay() => recorder != null && !Deployment;
    public int ReplayEndTick() => recording?.EndTick ?? 0;
    public int ReplayVerifiedTick() => replay?.LastMatchingTick ?? -1;
    public string ReplayError { get; private set; } = "";
    private (int Tick, int Marks)? lastSaved;
    private bool seeking;
    public bool IsSeeking() => seeking;
    public int ReplaySeekProgress() => replay?.Battle.Tick ?? 0;
    public string ReplayDescription() => recording is { } file
        ? $"Build {file.Build.ToString("N")[..8]}\n{file.Result?.Id ?? "Partial battle"}"
        : "";
    public int ReplayPauseTick() => clock.ReplayPauseTick ?? -1;
    public GArray ReplayBookmarks() => new((recording?.Markers ?? []).Select(m => Variant.From(new GDictionary
        { ["tick"] = m.Tick, ["regiment"] = m.RegimentId ?? -1, ["note"] = m.Note })).ToArray());
    public bool MarkMoment(int regiment, string note)
    {
        if (!CanSaveReplay()) return false;
        try
        {
            recorder!.Mark(regiment < 0 ? null : regiment, note);
            SetupError = "";
            return true;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        { SetupError = e.Message; return false; }
    }

    // Keep the rolling slot separate from user-named exports in user://replays.
    private static string LastPath => ProjectSettings.GlobalizePath("user://last-battle.qbr");
    public bool SaveLastBattle()
    {
        if (!CanSaveReplay() || battle.Tick == 0) return true;
        var state = (battle.Tick, recorder!.MarkerCount);
        if (lastSaved == state) return true;
        if (!WriteReplay(LastPath)) return false;
        lastSaved = state;
        return true;
    }

    private void Initialize(ScenarioDefinition scenario, bool planArmyDeployment=true, bool recordCustom=false)
    {
        var next = recordCustom ? new ReplayRecorder(scenario, planArmyDeployment:planArmyDeployment) : null;
        battle = next?.Battle ?? scenario.Create(planArmyDeployment:planArmyDeployment);
        recorder = next;
        replay = null;
        recording = null;
        lastSaved = null;
        seeking = false;
        ReplayError = "";
        definition = scenario;
        queuedMarch.Clear();
        if (battle.Rules.CommandersEnabled)
            definition = definition with { Units = definition.Units.Select(d => d with { Commander = battle.Unit(d.Id)!.Commander }).ToArray() };
        clock = next == null ? new SimulationClock(battle, definition.IssueScheduled) : SimulationClock.ForRecording(next);
        RefreshFrames();
    }

    private void SubmitOrder(Command command)
    {
        if (recorder != null) recorder.Issue(command);
        else if (!IsReplay()) battle.Issue(command);
    }

    private bool AssignOfficer(int id, CommanderIdentity commander) =>
        recorder?.AssignCommander(id, commander) ?? battle.AssignCommander(id, commander);

    private void SetStrategy(int army, string? strategy)
    {
        if (recorder != null) recorder.ConfigureArmy(army, strategy);
        else battle.Ai.ConfigureArmy(army, strategy);
    }

    public bool SaveReplay(string path)
    {
        if (!CanSaveReplay()) { SetupError = "Start a custom battle before saving a replay."; return false; }
        string full = ProjectSettings.GlobalizePath(path);
        if (full == LastPath) { SetupError = "Choose a name outside the automatic last-battle slot."; return false; }
        return WriteReplay(full);
    }

    private bool WriteReplay(string path)
    {
        try
        {
            recorder!.Export().Save(path);
            SetupError = "";
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException or JsonException or NotSupportedException)
        { SetupError = e.Message; return false; }
    }

    public bool InitializeReplay(string path)
    {
        try
        {
            OpenReplay(ReplayFile.Load(ProjectSettings.GlobalizePath(path)));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException or JsonException or InvalidOperationException or NotSupportedException or OverflowException or KeyNotFoundException)
        { SetupError = e.Message; return false; }
    }

    private void OpenReplay(ReplayFile file)
    {
        var player = new ReplayPlayer(file);
        recording = file;
        seeking = false;
        replay = player;
        battle = player.Battle;
        clock = SimulationClock.ForPlayback(player);
        definition = file.Start.Scenario;
        custom = null;
        recorder = null;
        Deployment = campaignMode = false;
        ReplayError = SetupError = "";
        queuedMarch.Clear();
        RefreshFrames();
    }

    // Called once per frame until done. Only the destination needs model snapshots.
    public bool SeekReplay(int tick, int pauseTick)
    {
        if (replay == null || ReplayError != "") return false;
        seeking = true;
        try
        {
            if (!replay.SeekTowards(tick, TimeSpan.FromMilliseconds(8))) return false;
            EndSeek(pauseTick);
            return true;
        }
        catch (Exception e) when (e is InvalidDataException or ArgumentException or InvalidOperationException)
        {
            EndSeek(-1);
            ReplayError = e.Message;
            return false;
        }
    }

    public void CancelReplaySeek()
    {
        if (seeking) EndSeek(-1);
        else if (replay != null) clock.ReplayPauseTick = null;
    }

    private void EndSeek(int pauseTick)
    {
        seeking = false;
        battle = replay!.Battle;
        clock = SimulationClock.ForPlayback(replay);
        clock.Playing = false;
        if (pauseTick > battle.Tick && pauseTick <= ReplayEndTick()) clock.ReplayPauseTick = pauseTick;
        RefreshFrames();
    }

    public bool IsAiEnabled()=>battle.Rules.AiEnabled;
    public void ResetBattle()
    {
        if (recording != null) OpenReplay(recording);
        else if (!campaignMode) Initialize(definition, planArmyDeployment:!Deployment, recordCustom:custom != null && !Deployment);
    }
    public bool ConfigureArmy(int army,string strategy)
    {if(IsReplay() || campaignMode && army!=0)return false;if(!battle.Rules.AiEnabled || battle.Result is not null || !battle.Units.Any(u=>u.Army==army) || strategy!="manual" && !TacticalAi.Strategies.Contains(strategy))return false;SetStrategy(army,strategy=="manual"?null:strategy);definition=definition with{AiArmies=battle.Ai.Armies.Keys.ToArray(),AiStrategies=new(battle.Ai.Armies)};if(custom is not null){definition=definition with{Units=definition.Units.Select(d=>d with{Autonomy=battle.Unit(d.Id)!.Autonomy}).ToArray()};custom=custom with{Placements=definition.Units,AiArmies=definition.AiArmies,AiStrategies=[definition.AiStrategies.GetValueOrDefault(0,"balanced"),definition.AiStrategies.GetValueOrDefault(1,"balanced")]};}clock.RefreshState();RefreshFrames();return true;}
    public string GetArmyStrategy(int army)=>battle.Ai.Armies.TryGetValue(army,out var strategy)?strategy:"manual";
    public bool IssueAutonomy(int id,bool enabled)
    {
        if(Deployment && custom is not null && battle.Unit(id)is {Effective:true} u && u.Army==GetPlayerArmy()) {
            if(!battle.AssignSetupAutonomy(id,enabled))return false;
            definition=definition with {Units=definition.Units.Select(d=>d with{Autonomy=battle.Unit(d.Id)!.Autonomy}).ToArray(),AiArmies=battle.Ai.Armies.Keys.ToArray(),AiStrategies=new(battle.Ai.Armies)};
            custom=custom with{Placements=definition.Units,AiArmies=definition.AiArmies,AiStrategies=[definition.AiStrategies.GetValueOrDefault(0,"balanced"),definition.AiStrategies.GetValueOrDefault(1,"balanced")]};clock.RefreshState();RefreshFrames();return true;
        }
        if(!battle.Rules.AiEnabled || Controlled(id)is null)return false;SubmitOrder(new(id,Autonomy:enabled?AutonomyMode.Autonomous:AutonomyMode.Hold));return true;
    }
    public string GetCommanderDescription(string personality,string specialization)=>CommanderSystem.Description(personality,specialization);
    public GArray GetPersonalities()=>new(CommanderSystem.Personalities.Select(p=>Variant.From(p)).ToArray());
    public GArray GetSpecializations(int id)=>battle.Unit(id)is { } u?new(CommanderSystem.Usable(u.Archetype.Category).Append(u.Commander.Specialization).Distinct().Select(p=>Variant.From(p)).ToArray()):new();
    public bool AssignCommander(int id,string personality,string specialization)
    {if(IsReplay() || campaignMode || battle.Tick!=0 || !battle.Rules.CommandersEnabled || battle.Unit(id)is not { } u)return false;var next=u.Commander with {Personality=personality,Specialization=specialization};try{CommanderSystem.Validate(next,u.Archetype.Category);}catch(ArgumentException){return false;}if(!AssignOfficer(id,next))return false;SaveOfficers();return true;}
    public bool RerollCommander(int id)
    {if(IsReplay() || campaignMode || battle.Tick!=0 || !battle.Rules.CommandersEnabled || battle.Unit(id)is not { } u)return false;var rng=new SimulationRandom(definition.CommanderSeed+(++rerolls)*49999);var names=battle.Units.Where(v=>v.Army==u.Army && v.Id!=id).Select(v=>v.Commander.Name).ToHashSet();var ids=battle.Units.Select(v=>v.Commander.Id).ToHashSet();AssignOfficer(id,CommanderSystem.Generate(rng,u.Archetype.Category,u.Archetype.Faction,names,ids));SaveOfficers();return true;}
    private void SaveOfficers(){definition=definition with{Units=definition.Units.Select(d=>d with{Commander=battle.Unit(d.Id)!.Commander}).ToArray()};if(custom is not null)custom=custom with{Placements=definition.Units};clock.RefreshState();RefreshFrames();}
    public string GetScenarioName() => definition.Name;
    public long GetSeed() => battle.Seed;
    public bool IsCombatEnabled() => battle.Rules.CombatEnabled;
    public bool IsMoraleEnabled() => battle.Rules.MoraleEnabled;
    public bool IsCavalryEnabled() => battle.Rules.CavalryEnabled;
    public string GetCompletionRule() => battle.Result?.Rule ?? (battle.Rules.MoraleEnabled?"Fighting-strength collapse":"Temporary infantry annihilation");
    public GArray GetScenarioChoices()
    {var choices=new GArray();foreach(var(id,name) in CombatScenarios.Available)choices.Add(new GDictionary{["id"]=id,["name"]=name});return choices;}
    public GDictionary GetRuleInfo()=>new(){["rally_safe_seconds"]=battle.Rules.RallySafeSeconds,["rout_threshold"]=battle.Rules.RoutThreshold,
        ["charge_min_cohesion"]=battle.Rules.ChargeMinCohesion,["charge_range"]=battle.Rules.ChargeRange,["charge_max_speed"]=battle.Rules.ChargeMaxSpeed};
    public string GetResult() => battle.Result?.Id ?? "";
    public int Advance(double seconds, double speed, bool playing)
    {
        if(Deployment || seeking || ReplayError != "")return 0;
        clock.Playing = playing; clock.Speed = speed;
        int steps;
        try { steps = clock.Advance(seconds); }
        catch (Exception e) when (IsReplay() && e is InvalidDataException or ArgumentException or InvalidOperationException)
        { StopReplay(e); return 0; }
        if (steps > 0) RefreshFrames();
        return steps;
    }
    public bool SingleStep()
    {
        if(Deployment || seeking || ReplayError != "")return false;
        clock.Playing = false;
        clock.ReplayPauseTick = null;
        bool changed;
        try { changed = clock.SingleStep(); }
        catch (Exception e) when (IsReplay() && e is InvalidDataException or ArgumentException or InvalidOperationException)
        { StopReplay(e); return false; }
        if (changed) RefreshFrames();
        return changed;
    }
    private void StopReplay(Exception error)
    {
        ReplayError = error.Message;
        clock.Playing = false;
        clock.RefreshState();
        RefreshFrames();
    }
    public int WarmStart(int ticks)
    {
        if(Deployment || IsReplay())return 0;
        if(ticks<0 || ticks>100000)throw new ArgumentOutOfRangeException(nameof(ticks));
        clock.Playing=false;int before=battle.Tick;
        for(int i=0;i<ticks && battle.Result is null;i++)clock.SingleStep();
        RefreshFrames();return battle.Tick-before;
    }
    public byte[] GetMeleeActivity(int id) => battle.Unit(id) is { } u && !HiddenDuringDeployment(u.Army)
        ? battle.MeleeActivity(id) : [];
    // Called only for a selected regiment with F4 enabled. Use the same
    // observation boundary as the rendered snapshot, including deployment.
    private static double[] SkillRow(DuelSkill s) =>
        [s.Base,s.Cohesion,s.Fatigue,s.Morale,s.Position,s.Outnumbered,s.Terrain,s.Commander,s.Pursuit,s.Total];

    private static GDictionary DuelDetails(DuelOdds odds) => new()
    {
        ["self"]=SkillRow(odds.Self), ["enemy"]=SkillRow(odds.Opponent),
        ["chance"]=odds.Chance, ["counter"]=odds.CounterChance, ["mutual"]=odds.Mutual
    };

    public GDictionary GetFighterDetails(int id)
    {
        var result=new GDictionary();
        if (seeking) return result;
        var visible=new HashSet<int>();
        foreach (var u in clock.Current.Units)
            if (!HiddenDuringDeployment(u.Army) && u.Environment?.Observed!=false) visible.Add(u.Id);
        if (!visible.Contains(id)) return result;
        foreach (var f in battle.InspectFighters(id))
        {
            var row=new GDictionary
            {
                ["activity"]=(int)f.Activity, ["motion"]=f.Motion, ["speed"]=f.Speed,
                ["company"]=f.Company ?? -1
            };
            if (visible.Contains(f.Regiment))
            {
                row["regiment"]=f.Regiment;
                row["model"]=f.Model;
                row["rank"]=f.Rank;
                if (f.Odds is { } current)
                {
                    row["duel"]=DuelDetails(current);
                    row["seconds"]=f.TicksUntilAttack*Rules.Dt;
                }
            }
            if (f.LastAttack is { } a && visible.Contains(a.Regiment))
            {
                var last=new GDictionary
                {
                    ["tick"]=a.Tick, ["kind"]=a.Kind, ["regiment"]=a.Regiment, ["model"]=a.Model,
                    ["rank"]=a.Rank, ["chance"]=a.Chance, ["roll"]=a.Roll,
                    ["outcome"]=a.Outcome, ["grouped"]=a.Grouped, ["start"]=a.RollStart
                };
                if (a.Odds is { } previous) last["duel"]=DuelDetails(previous);
                row["last"]=last;
            }
            result[f.Identity]=row;
        }
        return result;
    }
    public int GetTick() => battle.Tick;
    public double GetTime() => battle.Time;
    public double GetAlpha() => clock.Alpha;
    public double GetBacklogSeconds() => clock.Accumulator;
    public double GetTickMilliseconds() => clock.LastTickMilliseconds;
    public GDictionary GetFrame(bool before) => before ? previous : current;
    private void RefreshFrames()
    {
        foreach (var id in queuedMarch.Keys.ToArray())
            if (battle.Tick > queuedMarch[id].Tick) queuedMarch.Remove(id);
        previous = Frame(clock.Previous);
        current = Frame(clock.Current);
    }
    private GDictionary Frame(BattleSnapshot snapshot)
    {
        var units = new GArray();var projectiles=new GArray();
        foreach (var u in snapshot.Units)
        {
            if (HiddenDuringDeployment(u.Army)) continue;
            var row = new GDictionary
            {
                ["id"] = u.Id, ["army"] = u.Army, ["position"] = Position(u.Position), ["facing"] = u.Facing,
                ["formation"] = Text(u.Formation), ["width"] = u.Width, ["depth"] = u.Depth,
                ["strength"] = u.Strength, ["morale"] = u.Morale, ["cohesion"] = u.Cohesion,
                ["fatigue"] = u.Fatigue, ["speed"] = u.Speed, ["order"] = Text(u.Order.Kind),
                ["movement_state"] = u.MovementState, ["transition_left"] = u.TransitionLeft,
                ["next_formation"] = u.NextFormation is { } formation ? Text(formation) : "",
                ["congestion"] = u.Congestion, ["congestion_speed"] = u.CongestionSpeed,
                ["terrain_speed"] = u.TerrainSpeed, ["forest_cover"] = u.ForestCover, ["slope"] = u.GroundSlope
            };
            if (u.Pace is { } pace)
            {
                row["base_speed"] = pace.BaseSpeed;
                row["adjusted_cap"] = pace.AdjustedCap;
                row["formation_factor"] = pace.FormationFactor;
                row["fatigue_factor"] = pace.FatigueFactor;
                row["woodland_factor"] = pace.WoodlandFactor;
                row["friendly_contact"] = pace.FriendlyContact;
            }
            row["full_strength_models"] = u.MarchSoldiers != null;
            row["status_flags"]=(int)u.Status;
            if (u.Companies is { } companies)
            {
                var parts = new GArray();
                foreach (var c in companies)
                    parts.Add(new GDictionary {
                        ["strength"]=c.Strength, ["cohesion"]=c.Cohesion, ["position"]=Position(c.Position), ["facing"]=c.Facing,
                        ["crossing"]=c.CrossingId ?? "", ["on_crossing"]=c.OnCrossing, ["closed_face"]=c.ClosedFace,
                        ["centre"]=Position(c.Centre), ["width"]=c.Width, ["depth"]=c.Depth,
                        ["march_line_ready"]=c.MarchLineReady, ["aiming"]=c.Aiming, ["formed"]=c.Formed, ["reload_left"]=c.ReloadLeft, ["target"]=c.TargetId ?? -1, ["shots"]=c.LastShots, ["melee_target"]=c.MeleeTargetId ?? -1
                    });
                row["companies"]=parts;
                row["square_intact"]=battle.Unit(u.Id)!.SquareIntact;
            }
            if (u.MarchSoldiers is { } soldiers)
            {
                row["local_melee"] = battle.UsesFlexibleMarch(u.Id);
                row["march_positions"] = soldiers.Select(s => Position(s.Position)).ToArray();
                row["march_facings"] = soldiers.Select(s => (float)s.Facing).ToArray();
                row["march_identities"] = soldiers.Select(s => s.Identity).ToArray();
                if (soldiers.Any(s=>s.Post!=CompanyPost.Private))
                    row["march_posts"] = soldiers.Select(s=>(byte)s.Post).ToArray();
                row["shared_march"] = !definition.FlexibleInfantryTrial;
                row["march_footprint_clear"] = battle.Terrain.Environment.Passable(
                    new(u.Position, u.Facing, u.Width, u.Depth), battle.Unit(u.Id)!.Archetype.Category);
                var destination = queuedMarch.TryGetValue(u.Id, out var queued) ? queued.Destination : u.MarchDestination;
                if (destination is not null)
                {
                    row["march_target"] = Position(destination.Position);
                    row["march_target_facing"] = destination.Facing;
                    row["march_slots"] = destination.Slots.Select(Position).ToArray();
                }
            }
            if (u.BatteryCrew is { } crew)
            {
                row["crew_positions"] = crew.Select(s => Position(s.Position)).ToArray();
                row["crew_facings"] = crew.Select(s => (float)s.Facing).ToArray();
                row["crew_identities"] = crew.Select(s => s.Identity).ToArray();
            }
            row["transport"]=battle.Unit(u.Id)!.NonCombatant;row["attack_capable"]=CanAttack(battle.Unit(u.Id)!);row["combat_state"]=Text(u.CombatState);row["target"]=u.TargetId??-1;
            row["reload_left"]=u.ReloadLeft;row["magazine_rounds"]=u.MagazineRounds;row["weapon_range"]=u.WeaponRange;row["combat_capable"]=u.CombatCapable;
            if(u.ReloadingRifles>0)row["reloading_rifles"]=u.ReloadingRifles;
            row["fire_lane"]=u.FireLaneFactor;row["sight_state"]=u.SightState;row["sight_transmission"]=u.SightTransmission;
            row["last_volley_shots"]=u.LastVolleyShots;row["last_volley_probability"]=u.LastVolleyProbability;
            if(u.LastVolleyRank is { } rank)row["last_volley_rank"]=Text(rank);
            var d=u.Dynamics;
            row["morale_simulated"]=d?.MoraleEnabled??false;row["cavalry_simulated"]=d?.CavalryEnabled??false;
            row["morale_state"]=d is null?"":Text(d.State);row["withdrawn"]=d?.Withdrawn??false;row["effective"]=d?.Effective??u.Strength>0;
            row["safe_time"]=d?.SafeTime??0;row["state_reason"]=d?.Reason??"";
            row["cavalry_state"]=d?.InfantryCharging==true?"bayonet charge":d?.CavalryEnabled==true?Text(d.CavalryState):"not ported";
            row["advance_in_formation"]=u.AdvanceInFormation;
            row["advance_by_fire"]=u.AdvanceByFire;
            row["cavalry_gait"] = d?.Gait is { } gait ? Text(gait) : "";
            row["charge_reach"] = d?.ChargeReach ?? 0;
            row["infantry_charging"]=d?.InfantryCharging??false;
            row["cavalry_target"]=d?.CavalryTargetId??-1;row["pursuit"]=d?.PursuitId??-1;
            row["momentum"]=d?.Momentum??0;row["last_momentum"]=d?.LastMomentum??0;row["charge_cooldown"]=d?.ChargeCooldown??0;
            row["charge_ready"]=d?.ChargeReady??false;row["charge_result"]=d?.ChargeResult??"none";row["charge_distance"]=d?.ChargeDistance??0;
            row["melee_capable"]=d?.MeleeCapable??u.CombatCapable;
            row["destination"] = u.Order.Destination is { } goal ? Variant.From(Position(goal)) : default;
            row["arrival_facing"] = u.Order.Facing is { } facing ? Variant.From(facing) : default;
            row["settling_goal"] = u.SettlingGoal is { } adjusted ? Variant.From(Position(adjusted)) : default;
            var a=u.Abilities;row["guns"]=a?.Guns??0;row["battery_state"]=a?.BatteryState??"not ported";row["setup_left"]=a?.SetupLeft??0;row["limber_left"]=a?.LimberLeft??0;row["hold_fire"]=a?.HoldFire??false;row["reload_seconds"]=a?.ReloadSeconds??0;row["ability"]=a?.Ability??"";row["drill"]=a?.Drill??0;row["aimed"]=a?.Aimed??1;
            if(a?.Ammunition is { } ammunition && ammunition!=ArtilleryAmmunition.Automatic)
                row["ammunition"]=ammunition==ArtilleryAmmunition.RoundShot?"round_shot":"canister";
            var intel=u.Intel;row["ai_enabled"]=intel?.AiEnabled??false;row["commander_name"]=intel?.Commander.DisplayName??"";row["personality"]=intel?.Commander.Personality??"";row["specialization"]=intel?.Commander.Specialization??"";row["commander_effects"]=intel?.Effects??"";row["autonomy"]=intel is null?"ordered":Text(intel.Autonomy);row["order_owner"]=intel?.PlayerOrder==true?"player":"army/standing orders";row["intention"]=intel?.Intention??"";row["next_decision"]=intel?.NextDecision??0;row["ai_target"]=intel?.AiTarget??-1;row["army_plan"]=intel?.ArmyPlan??"";row["army_role"]=intel?.ArmyRole??"";row["mounted_intent"]=intel?.MountedIntent??"";row["tactical_assignment"]=intel?.Assignment??"";row["friendly_support"]=intel?.FriendlySupport??0;row["enemy_support"]=intel?.EnemySupport??0;row["position_reason"]=intel?.PositionReason??"";row["threat_ratio"]=intel?.ThreatRatio??0;row["target_score"]=intel?.TargetScore??0;
            row["specialization_name"]=intel?.Commander.DefinitionId is {Length:>0} historicalId?HistoricalCommanders.Get(historicalId).SpecializationName:(intel?.Commander.Specialization??"").Replace("_"," ");
            row["upgrades"]=new GArray((intel?.Commander.Upgrades??[]).Select(v=>Variant.From(v)).ToArray());
            row["upgrade_effects"]=UpgradeSystem.Describe(battle.Unit(u.Id)!);
            var environment=u.Environment;
            row["observed"]=environment?.Observed??true;row["environment_state"]=environment?.Status??"";row["crossing"]=environment?.Crossing??"";row["crossing_waiting"]=environment?.Waiting??false;row["transit_compact"]=environment?.Compact??false;row["road"]=environment?.Road??"";
            row["route_points"]=new GArray((environment?.Waypoints??[]).Select(p=>Variant.From(Position(p))).ToArray());
            units.Add(row);
        }
        foreach(var p in snapshot.Projectiles??[])
        {
            var row=new GDictionary{["id"]=p.Id,["owner"]=p.OwnerId,["army"]=p.Army,["position"]=Position(p.Position),["velocity"]=Position(p.Velocity),["height"]=p.Height,["type"]=p.Type,["bounces"]=p.Bounces,["energy"]=p.Energy};
            if (p.Type=="canister")
            {
                row["muzzle"]=Position(p.Origin);
                row["half_angle"]=ArtillerySystem.CanisterHalfAngle;
                row["canister_range"]=battle.Unit(p.OwnerId)!.CanisterRange;
            }
            projectiles.Add(row);
        }
        return new() { ["projectiles"]=projectiles,["tick"] = snapshot.Tick, ["time"] = snapshot.Time, ["units"] = units, ["result"] = snapshot.Result??"" };
    }
    public GArray GetRecentEvents()
    {
        var result=new GArray();
        foreach(var e in battle.Events)
            if(e.Time+Math.Max(3,e.Duration)>=clock.Previous.Time && (battle.Unit(e.UnitId) is not { } eventUnit || battle.VisibleToArmy(eventUnit,GetPlayerArmy())))
                result.Add(new GDictionary { ["sequence"]=e.Sequence,["time"]=e.Time,["tick"]=e.Tick,["kind"]=e.Kind,
                    ["unit_id"]=e.UnitId,["target_id"]=e.TargetId??-1,["position"]=Position(e.Position),
                    ["facing"]=e.Facing,["width"]=e.Width,["duration"]=e.Duration,["losses"]=e.Losses,["message"]=e.Message });
        return result;
    }
    public GDictionary GetMetrics() => new() { ["movement"]="model", ["melee_mode"]=battle.Rules.InfantryMelee.ToString().ToLowerInvariant(), ["ai_decisions"]=battle.Metrics.AiDecisions,["ai_milliseconds"]=battle.Metrics.AiMilliseconds,["ai_target_evaluations"]=battle.Metrics.AiTargetEvaluations,["target_changes"]=battle.Metrics.AiTargetChanges,["formation_changes"]=battle.Metrics.AiFormationChanges,["artillery_shots"]=battle.Metrics.ArtilleryShots,["projectile_collision_checks"]=battle.Metrics.ProjectileCollisionChecks,["projectile_hits"]=battle.Metrics.ProjectileHits,["projectile_bounces"]=battle.Metrics.ProjectileBounces,["projectile_tree_hits"]=battle.Metrics.ProjectileTreeHits,["peak_projectiles"]=battle.Metrics.PeakProjectiles,["friendly_fire"]=battle.Metrics.FriendlyFireHits,["active_projectiles"]=battle.Artillery.Projectiles.Count,["volleys"]=battle.Metrics.Volleys,["casualties"]=battle.Metrics.Casualties,
        ["visibility_queries"]=battle.Metrics.VisibilityQueries,
        ["melee_exchanges"]=battle.Metrics.MeleeExchanges,["exchange_losses"]=battle.Metrics.ExchangeLosses,
        ["melee_secondary"]=battle.Metrics.SecondaryAttacks,["melee_third"]=battle.Metrics.ThirdAttacks,
        ["melee_fighter_ticks"]=battle.Metrics.MeleeFighterTicks,
        ["visibility_calculations"]=battle.Metrics.VisibilityCalculations,["visibility_samples"]=battle.Metrics.VisibilitySamples,
        ["firing_blocker_checks"]=battle.Metrics.FiringBlockerChecks,["random_draws"]=battle.Random.Draws,
        ["routs"]=battle.Metrics.Routs,["rallies"]=battle.Metrics.Rallies,["cascade_shocks"]=battle.Metrics.CascadeShocks,["escapes"]=battle.Metrics.Escapes,
        ["lines_pierced"]=battle.Metrics.LinesPierced,["files_through"]=battle.Metrics.FilesThrough,
        ["charge_starts"]=battle.Metrics.ChargeStarts,["charge_impacts"]=battle.Metrics.ChargeImpacts,["failed_charges"]=battle.Metrics.FailedCharges,
        ["aborted_charges"]=battle.Metrics.AbortedCharges,["impact_casualties"]=battle.Metrics.ImpactCasualties,["impact_momentum"]=battle.Metrics.ImpactMomentum,
        ["pursuit_seconds"]=battle.Metrics.PursuitSeconds,["pursuit_casualties"]=battle.Metrics.PursuitCasualties,["pursuit_losses"]=battle.Metrics.PursuitLosses };
    public GArray GetRegimentDefinitions()
    {
        var result = new GArray();
        foreach (var u in battle.Units)
        {
            result.Add(new GDictionary
            {
                ["id"] = u.Id, ["army"] = u.Army, ["name"] = u.Name, ["archetype"] = u.Archetype.Id, ["visual_profile"]=u.Archetype.VisualProfile??u.Archetype.Id,
                ["category"] = Text(u.Archetype.Category), ["commander"] = u.Commander.DisplayName+(u.Commander.DefinitionId.Length>0 && HistoricalCommanders.Get(u.Commander.DefinitionId).AlternativeNames.Count>0?" ("+string.Join(", ",HistoricalCommanders.Get(u.Commander.DefinitionId).AlternativeNames)+")":""),
                ["commander_id"] = u.Commander.Id, ["maximum"] = definition.FlexibleInfantryTrial ? battle.InitialUnitStrength[u.Id] : u.MaximumStrength,
                ["symbol"] = u.Archetype.Symbol, ["faction"] = u.Archetype.Faction,
                ["guns"] = u.Archetype.Guns, ["weapon_id"] = u.Archetype.Weapon?.Id ?? "",
                ["canister_range"] = u.CanisterRange, ["magazine_capacity"] = u.Archetype.Weapon?.MagazineCapacity ?? 0,
                ["charge_max_speed"]=u.Archetype.Category==UnitCategory.Cavalry?battle.Rules.ChargeMaxSpeed*u.Archetype.ChargeSpeed:0,
                ["formations"] = new GArray(u.Archetype.Formations.Select(f => Variant.From(Text(f))).ToArray())
            });
        }
        return result;
    }
    public GDictionary GetTerrainDefinition()=>TerrainData(battle.Terrain,battle.Rules.Width,battle.Rules.Height);

    public GDictionary GetMapPreview(string json)
    {
        try
        {
            var c=BattleConfiguration.Parse(json);
            var terrain=c.ResolveTerrain().CreateMap(c.Width,c.Height);
            SetupError="";
            return TerrainData(terrain,c.Width,c.Height);
        }
        catch(ArgumentException e){SetupError=e.Message;return new();}
    }

    private GDictionary TerrainData(TerrainMap terrain,double width,double height)
    {
        var hills = new GArray(); var forests = new GArray();
        foreach (var h in terrain.Hills) hills.Add(new GDictionary { ["center"] = new Vector2((float)h.X, (float)h.Y), ["radius"] = new Vector2((float)h.RadiusX, (float)h.RadiusY), ["height"] = h.Height, ["compact"] = h.Compact });
        foreach (var f in terrain.Forests)
        {
            var row=new GDictionary { ["center"] = Position(new(f.X,f.Y)), ["radius"] = Position(new(f.RadiusX,f.RadiusY)), ["density"] = f.Density, ["orchard"] = f.Orchard };
            if(f.Points is { } outline)row["points"]=new GArray(outline.Select(p=>Variant.From(Position(p))).ToArray());
            forests.Add(row);
        }
        return new() { ["size"] = new Vector2((float)width, (float)height), ["hills"] = hills, ["forests"] = forests,["environment"]=EnvironmentData(terrain,width,height),["canonical_grid"]=CanonicalGrid(terrain,width,height) };
    }
    private GDictionary CanonicalGrid(TerrainMap terrain,double width,double height)
    {
        if(terrain.Environment.Rivers.Count==0 && !terrain.HasHeightLayer)return new();
        double spacing=Math.Max(5,Math.Sqrt(width*height/196000));int nx=(int)Math.Ceiling(width/spacing),nz=(int)Math.Ceiling(height/spacing);var heights=new float[(nx+1)*(nz+1)];
        for(int z=0;z<=nz;z++)for(int x=0;x<=nx;x++)heights[z*(nx+1)+x]=(float)terrain.Elevation(new(x*width/nx,z*height/nz));
        return new(){["nx"]=nx,["nz"]=nz,["heights"]=heights};
    }
    private GDictionary EnvironmentData(TerrainMap terrain,double width,double height)
    {
        var e=terrain.Environment;var water=new GArray();var crossings=new GArray();var roads=new GArray();var defences=new GArray();
        GArray Points(System.Collections.Generic.IEnumerable<Vec2> points)=>new(points.Select(p=>Variant.From(Position(p))).ToArray());
        var bounds=new Vec2[]{new(0,0),new(width,0),new(width,height),new(0,height)};
        foreach(var p in e.Water){var clipped=EnvironmentGeometry.Clip(p.Points,bounds);if(clipped.Length>=3)water.Add(new GDictionary{["id"]=p.RiverId,["points"]=Points(clipped),["height"]=p.Height});}
        foreach(var c in e.Crossings)
        {
            var shallows=new GArray();
            if(c.Definition.Kind==CrossingKind.Ford)
            {
                var edges=EnvironmentGeometry.Corners(c.Rect);
                foreach(var piece in e.Water.Where(w=>w.RiverId==c.Definition.RiverId))
                {
                    var polygon=EnvironmentGeometry.Clip(EnvironmentGeometry.Clip(piece.Points,edges),bounds);
                    if(polygon.Length>=3)shallows.Add(new GDictionary{["points"]=Points(polygon),["height"]=piece.Height});
                }
            }
            crossings.Add(new GDictionary{["id"]=c.Definition.Id,["kind"]=Text(c.Definition.Kind),["position"]=Position(c.Definition.Position),["facing"]=c.Definition.Facing,["length"]=c.Definition.Length,["width"]=c.Definition.Width,["entry"]=Position(c.Entry),["exit"]=Position(c.Exit),["height"]=c.SurfaceHeight,["speed"]=c.Speed,["shallows"]=shallows});
        }
        foreach(var r in e.Roads)roads.Add(new GDictionary{["id"]=r.Id,["points"]=Points(r.Points),["width"]=r.Width,["surface"]=Text(r.Surface)});
        foreach(var f in e.Defences)defences.Add(new GDictionary{["id"]=f.Id,["position"]=Position(f.Position),["facing"]=f.Facing,["width"]=f.Width,["depth"]=f.Depth,["kind"]=Text(f.Kind),["cover"]=f.MusketExposure,["charge"]=f.ChargeResistance});
        var flows = new GArray();
        foreach (var river in e.Rivers.Where(r => r.FlowSpeed > 0))
            flows.Add(new GDictionary { ["points"]=Points(river.Points), ["height"]=river.WaterHeight,
                ["widths"]=new GArray(river.Points.Select((_,i)=>Variant.From(river.Widths?[i]??river.Width)).ToArray()),
                ["speed"]=river.FlowSpeed });
        var buildings = new GArray();
        foreach (var b in e.Buildings)
            buildings.Add(new GDictionary { ["id"]=b.Id, ["kind"]=Text(b.Kind), ["position"]=Position(b.Position),
                ["facing"]=b.Facing, ["width"]=b.Width, ["length"]=b.Length, ["wall_height"]=b.WallHeight,
                ["roof_height"]=b.RoofHeight, ["base_height"]=terrain.Elevation(b.Position),
                ["points"]=Points(EnvironmentGeometry.Corners(new(b.Position,b.Facing,b.Width,b.Length))) });
        var fields = new GArray();
        foreach (var f in e.WheatFields)
            fields.Add(new GDictionary { ["id"]=f.Id, ["position"]=Position(f.Position), ["facing"]=f.Facing,
                ["width"]=f.Width, ["length"]=f.Length, ["cover"]=f.MusketExposure,
                ["outline"]=f.Points is not null, ["points"]=Points(f.Points??EnvironmentGeometry.Corners(new(f.Position,f.Facing,f.Width,f.Length))) });
        var hedgerows = new GArray();
        foreach (var hedge in e.Hedgerows)
            hedgerows.Add(new GDictionary { ["id"]=hedge.Id, ["points"]=Points(hedge.Points),
                ["width"]=hedge.Width, ["height"]=hedge.Height, ["cover"]=hedge.MusketExposure });
        return new(){["version"]=1,["water"]=water,["crossings"]=crossings,["roads"]=roads,["defences"]=defences,
            ["river_flows"]=flows,["buildings"]=buildings,["wheat_fields"]=fields,["hedgerows"]=hedgerows,["tree_spacing"]=TerrainMap.ForestTreeSpacing,["weather"]=Text(e.Weather.Type),["visibility_limit"]=e.Weather.VisibilityLimit};
    }
    public GArray GetCrossings()=>new(battle.Terrain.Environment.Crossings.Select(c=>Variant.From(new GDictionary{["id"]=c.Definition.Id,["kind"]=Text(c.Definition.Kind)})).ToArray());
    public GDictionary GetEnvironmentMetrics()
    {var occupants=new GDictionary();foreach(var pair in battle.Navigation.Occupants)occupants[pair.Key]=pair.Value;return new(){["geometry_queries"]=battle.Terrain.Environment.GeometryQueries,["route_plans"]=battle.Navigation.Plans,["occupants"]=occupants};}
    public bool IssueMoveVia(int id,Vector2 point,double facing,bool oriented,string via)=>MoveOrder(id,point,oriented?facing:null,via==""?null:via);
    private Regiment? Controlled(int id) => !IsReplay() && !Deployment && battle.Result is null && battle.Unit(id) is { Effective: true } unit && unit.Army==GetPlayerArmy() ? unit : null;
    private bool CanAttack(Regiment u)=>u.CombatCapable || u.Archetype.MeleeOnly || battle.Rules.CavalryEnabled && u.Archetype.Category==UnitCategory.Cavalry;
    public Vector2 GetMoveDestination(int id,Vector2 destination)
    {
        var u=battle.Unit(id);if(u is null)return destination;
        double radius=u.Rect.Radius;
        if(u.Archetype.Category!=UnitCategory.Artillery)foreach(var f in u.Archetype.Formations){var p=u.Footprint(f);radius=Math.Max(radius,Math.Sqrt(p.Width*p.Width+p.Depth*p.Depth)/2);}
        radius+=1;return new((float)Math.Clamp(destination.X,radius,battle.Rules.Width-radius),(float)Math.Clamp(destination.Y,radius,battle.Rules.Height-radius));
    }
    public bool IssueMove(int id, Vector2 destination)=>MoveOrder(id,destination,null);
    public bool IssueMoveOriented(int id,Vector2 destination,double facing)=>double.IsFinite(facing) && MoveOrder(id,destination,facing);
    public GDictionary GetFlexibleMarchPreview(int id, Vector2 point, double facing)
    {
        var preview = battle.PreviewFlexibleMarch(id, new(point.X, point.Y), facing);
        return new()
        {
            ["position"] = preview == null ? point : Position(preview.Position),
            ["slots"] = preview?.Slots.Select(Position).ToArray() ?? Array.Empty<Vector2>()
        };
    }
    private bool MoveOrder(int id,Vector2 destination,double? facing,string? via=null)
    {
        if(Controlled(id)is null || !float.IsFinite(destination.X) || !float.IsFinite(destination.Y))return false;
        var p=GetMoveDestination(id,destination);var point=new Vec2(p.X,p.Y);var e=battle.Terrain.Environment;
        if(via is not null && !e.Crossings.Any(c=>c.Definition.Id==via)){SetupError="Unknown crossing.";return false;}
        if(e.InWater(point) && e.CrossingAt(point) is null){SetupError="Destination is deep water; choose a crossing or dry ground.";return false;}
        MarchDestinationSnapshot? march = null;
        if (battle.UsesFlexibleMarch(id) && (march = battle.PreviewFlexibleMarch(id, point, facing)) is null)
        {
            SetupError = "Destination has no room to reform.";
            return false;
        }
        SubmitOrder(new(id,new(OrderKind.Move,march?.Position ?? point,march?.Facing ?? facing,ViaCrossing:via)));
        if (march is not null)
        {
            queuedMarch[id] = (battle.Tick, march);
            RefreshFrames();
        }
        SetupError="";return true;
    }
    public string CheckMoveDestination(int id,Vector2 destination)
    {
        if(battle.Unit(id)is not { } u)return "Unknown regiment.";
        var e=battle.Terrain.Environment;var p=new Vec2(destination.X,destination.Y);
        if(e.InWater(p) && e.CrossingAt(p) is null)return "Deep water is impassable.";
        if(e.CrossingAt(p) is { } crossing && !crossing.Permits(u.Archetype.Category))return "This crossing does not permit this unit category.";
        return "";
    }
    public string CheckDeployment(int id,Vector2 position,double facing,string formation)
    {
        if(campaignMode)return CampaignPlacementError(id,position,facing,formation);
        if(!Deployment || custom is null || battle.Unit(id) is not { } unit ||
            unit.Army!=GetPlayerArmy() || !Enum.TryParse<Formation>(formation,true,out var f))return "Deployment is unavailable.";
        try{_ = custom.EditPlacement(id,new(position.X,position.Y),facing,f);return "";}catch(ArgumentException e){return e.Message;}
    }
    public bool IssueFireControl(int id,bool hold)
    {if(Controlled(id)is null)return false;SubmitOrder(new(id,new(hold?OrderKind.HoldFire:OrderKind.ResumeFire)));return true;}
    public bool IssueArtilleryAmmunition(int id,string selection)
    {
        if(Controlled(id) is not { CombatCapable:true,CanSelectAmmunition:true })return false;
        ArtilleryAmmunition? ammunition=selection switch
        {
            "automatic"=>ArtilleryAmmunition.Automatic,
            "round_shot"=>ArtilleryAmmunition.RoundShot,
            "canister"=>ArtilleryAmmunition.Canister,
            _=>null
        };
        if(ammunition is null)return false;
        SubmitOrder(new(id,Ammunition:ammunition));
        return true;
    }
    public bool IssueSkirmish(int id)
    {if(Controlled(id)is not { } u || !u.Archetype.Formations.Contains(Formation.Skirmish))return false;SubmitOrder(new(id,new(OrderKind.Skirmish),Formation.Skirmish));return true;}
    public bool IssueHold(int id)
    {
        if (Controlled(id) is null) return false;
        SubmitOrder(new(id, new(OrderKind.Hold)));
        if (battle.UsesFlexibleMarch(id))
        {
            queuedMarch[id] = (battle.Tick, null);
            RefreshFrames();
        }
        return true;
    }
    public bool IssueAboutTurn(int id)
    {
        if(Controlled(id) is not { } unit || !MovementSystem.CanAboutTurn(unit))return false;
        SubmitOrder(new(id,new(OrderKind.AboutTurn)));
        if (battle.UsesFlexibleMarch(id))
        {
            queuedMarch[id] = (battle.Tick, battle.PreviewFlexibleAboutFace(id));
            RefreshFrames();
        }
        return true;
    }
    public bool IssueAdvanceInFormation(int id, bool enabled)
    {
        if (Controlled(id) is not { NonCombatant: false } unit ||
            unit.Archetype.Category is not (UnitCategory.Infantry or UnitCategory.Cavalry)) return false;
        SubmitOrder(new(id, AdvanceInFormation: enabled));
        return true;
    }
    public bool IssueAdvanceByFire(int id, bool enabled)
    {
        if (!battle.Rules.CombatEnabled || Controlled(id) is not { Companies: not null, Formation: Formation.Line, TransitionLeft: 0, CombatCapable: true, Archetype.Category: UnitCategory.Infantry })
            return false;
        SubmitOrder(new(id, AdvanceByFire: enabled));
        return true;
    }
    public bool IssueAdvance(int id)
    { if(!battle.Rules.CombatEnabled || Controlled(id) is not { } u || !CanAttack(u))return false; SubmitOrder(new(id,new(OrderKind.Advance)));return true; }
    public bool IssueCavalryGait(int id, string name)
    {
        if (Controlled(id) is not { } unit || !CavalrySystem.UsesGaits(unit, battle.Rules) ||
            !Enum.TryParse<CavalryGait>(name, true, out var gait) || !Enum.IsDefined(gait)) return false;
        SubmitOrder(new(id, Gait: gait));
        return true;
    }
    public bool IssueAttack(int id,int targetId)
    {
        if(!battle.Rules.CombatEnabled || Controlled(id) is not { } unit || !CanAttack(unit) || battle.Unit(targetId) is not { Active:true } target || target.Army==unit.Army)return false;
        if(!battle.Terrain.Environment.InVisibility(unit.Position,target.Position))return false;
        SubmitOrder(new(id,new(OrderKind.Attack,TargetId:targetId)));return true;
    }
    public bool IssueCavalryOrder(int id,int targetId,bool pursue)
    {
        if(!battle.Rules.CombatEnabled || Controlled(id) is not { } u || (pursue ? !battle.Rules.CavalryEnabled || u.Archetype.Category!=UnitCategory.Cavalry : !(battle.Rules.CavalryEnabled && u.Archetype.Category==UnitCategory.Cavalry || battle.Rules.InfantryChargesEnabled && u.Archetype.Category==UnitCategory.Infantry)))return false;
        if (!pursue && CavalrySystem.UsesGaits(u, battle.Rules)) return false;
        var target=battle.Unit(targetId>=0?targetId:u.TargetId??u.Order.TargetId??-1);
        target??=battle.Units.Where(t=>t.Active && t.Army!=u.Army && battle.Perceives(u,t)).OrderBy(t=>(t.Position-u.Position).LengthSquared).ThenBy(t=>t.Id).FirstOrDefault();
        if(target is null || !target.Active || target.Army==u.Army || !battle.Terrain.Environment.InVisibility(u.Position,target.Position) || pursue && target.State!=MoraleState.Routing)return false;
        SubmitOrder(new(id,new(pursue?OrderKind.Pursue:OrderKind.Charge,TargetId:target.Id)));return true;
    }
    public bool IssueRecoveryOrder(int id,bool disengage)
    {if(Controlled(id) is null || !battle.Rules.MoraleEnabled)return false;SubmitOrder(new(id,new(disengage?OrderKind.Disengage:OrderKind.Reform)));return true;}
    public bool IssueFormation(int id, string formation)
    {
        var unit = Controlled(id);
        if (unit is null || unit.TransitionLeft > 0 || !Enum.TryParse<Formation>(formation, true, out var value) || !unit.Archetype.Formations.Contains(value)) return false;
        SubmitOrder(new(id, Formation: value)); return true;
    }
    public void StartBenchmarkMarch()
    {
        if(IsReplay())return;
        foreach (var u in battle.Units.Where(u => u.Army == 0))
            SubmitOrder(new(u.Id, new(OrderKind.Move, new(800, 75 + u.Id / 6 * 75))));
    }
    private static Vector2 Position(Vec2 p) => new((float)p.X, (float)p.Y);
    private static string Text<T>(T value) where T : Enum => value.ToString().ToLowerInvariant();
}
