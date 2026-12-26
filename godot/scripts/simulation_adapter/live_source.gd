extends RefCounted
## Native simulation and read-only replays share the frame-pair contract.
## Native Godot collections are copied into presentation DTOs only at tick changes.
const Frame=preload("res://scripts/battle_frame.gd")
class LiveMetadata extends RefCounted:
    var title: String="C# Movement Sandbox"
    var seed_text: String="17"
    var terrain: Frame.TerrainData
    var armies: Dictionary={0:Color("#508bd5"),1:Color("#d85950")}
    var times: Array=[0.,INF]
    var frame_cache: Dictionary={}
    var error: String=""
var source: LiveMetadata
var backend: Object
var time: float=0
var speed: float=1
var playing: bool=true
var current: Frame
var following: Frame
var alpha: float=0
var events: Array=[]
var tick: int=0
var backlog: float=0
var tick_ms: float=0
var error: String=""
var infos: Dictionary={}
var formations: Dictionary={}
var count: int=8
var with_terrain: bool=false
var preferred_crossing: String=""
var cached_tick: int=-1
var scenario: String="movement"
var combat_enabled: bool=false
var ai_enabled: bool=false
var result: String=""
var dynamics: bool=true
var morale_enabled: bool=false
var cavalry_enabled: bool=false
var choices: Array=[]
var rules: Dictionary={}
var completion_rule: String=""
var seed: int=17
var replay_end: int=-1
var bookmarks: Array=[]
var seek_target: int=-1
var pause_target: int=-1
func replay_finished() -> bool:
    return replay_end>=0 and (tick>=replay_end or source.error!="")
func attach(unit_count: int=8, terrain: bool=false, march: bool=false, scenario_id: String="movement",enable_dynamics: bool=true,battle_seed: int=17,custom_json: String="", draft: String="") -> bool:
    if not ClassDB.class_exists("CSharpScript"):
        error="Live mode needs Godot 4.7.2 .NET. Launch with: bash tools/godot.sh";return false
    var assembly: String="res://.godot/mono/temp/bin/Debug/Quiberon.dll"
    if not FileAccess.file_exists(assembly):
        error="Build C# first: bash tools/dotnet.sh build godot/Quiberon.csproj";return false
    var script: Script=load("res://scripts/simulation_adapter/LiveSimulationBridge.cs")
    if script==null or not script.can_instantiate():error="C# bridge unavailable; build godot/Quiberon.csproj.";return false
    backend=script.new();count=unit_count;with_terrain=terrain;scenario=scenario_id;dynamics=enable_dynamics;seed=battle_seed
    if scenario=="native-replay":
        if not backend.InitializeReplay(custom_json):error=backend.SetupError;return false
        replay_end=backend.ReplayEndTick()
        bookmarks=backend.ReplayBookmarks()
    elif scenario=="campaign":
        if not backend.InitializeCampaign():error="No prepared campaign encounter.";return false
    elif scenario=="custom":
        if not backend.InitializeCustom(custom_json):error=backend.SetupError;return false
    elif scenario=="movement":backend.InitializeScenario(count,with_terrain,seed)
    elif not backend.InitializeCombatScenario(scenario,seed,dynamics,draft):error="Unknown combat scenario: "+scenario;return false
    synchronize()
    if march and not combat_enabled:backend.StartBenchmarkMarch()
    return true
func synchronize() -> void:
    seed=backend.GetSeed()
    ai_enabled=backend.IsAiEnabled();playing=not ai_enabled
    combat_enabled=backend.IsCombatEnabled();result="";events.clear()
    morale_enabled=backend.IsMoraleEnabled();cavalry_enabled=backend.IsCavalryEnabled();rules=backend.GetRuleInfo();choices=backend.GetScenarioChoices()
    source=LiveMetadata.new();source.title="C# · "+backend.GetScenarioName()
    if replay_end>=0:
        source.times=[0.,replay_end*.1]
        playing=false
    source.seed_text=str(seed)
    var data: Dictionary=backend.GetTerrainDefinition()
    source.terrain=Frame.TerrainData.new();source.terrain.size=data.size;source.terrain.hills=data.hills;source.terrain.forests=data.forests;source.terrain.environment=data.get("environment",{});source.terrain.canonical_grid=data.get("canonical_grid",{})
    infos.clear();formations.clear()
    for row in backend.GetRegimentDefinitions():
        var info:=Frame.RegimentInfo.new()
        info.id=row.id;info.army=row.army;info.name=row.name;info.archetype=row.archetype;info.visual_profile=row.visual_profile;info.category=row.category
        info.commander=row.commander;info.maximum=row.maximum;info.symbol=row.symbol;info.faction=row.faction;info.guns=row.guns;info.accent=Color.WHITE
        info.charge_max_speed=row.charge_max_speed
        info.weapon_id=row.weapon_id;info.canister_range=row.canister_range;info.magazine_capacity=row.magazine_capacity
        infos[info.id]=info;formations[info.id]=row.formations
    cached_tick=-1;refresh()
func frame(data: Dictionary) -> Frame:
    var result:=Frame.new();result.tick=data.tick;result.time=data.time;result.result=data.result
    for row in data.units:
        var u:=Frame.UnitState.new();u.info=infos[row.id];u.position=row.position;u.facing=row.facing
        u.width=row.width;u.depth=row.depth;u.formation=row.formation;u.strength=row.strength;u.morale=row.morale;u.cohesion=row.cohesion
        u.state=row.morale_state if morale_enabled else row.movement_state;u.combat_state=row.combat_state if combat_enabled else "movement only";u.withdrawn=row.withdrawn;u.active=u.strength>0 and not u.withdrawn;u.speed=row.speed;u.order=row.order
        u.charge_state=row.cavalry_state;u.fatigue=row.fatigue;u.transition_left=row.transition_left;u.next_formation=row.next_formation
        u.destination=row.destination;u.arrival_facing=row.arrival_facing;u.settling_goal=row.settling_goal
        if row.has("base_speed"):
            u.base_speed=row.base_speed
            u.adjusted_cap=row.adjusted_cap
            u.formation_factor=row.formation_factor
            u.fatigue_factor=row.fatigue_factor
            u.woodland_factor=row.woodland_factor
            u.friendly_contact=row.friendly_contact
        u.congestion=row.congestion;u.congestion_speed=row.congestion_speed;u.terrain_speed=row.terrain_speed
        u.morale_simulated=morale_enabled;u.combat_enabled=combat_enabled;u.ranged_capable=row.combat_capable;u.combat_capable=row.get("attack_capable",u.ranged_capable or cavalry_enabled and u.info.category=="cavalry")
        u.target=row.target;u.reload_left=row.reload_left;u.magazine_rounds=row.magazine_rounds;u.weapon_range=row.weapon_range
        u.reloading_rifles=row.get("reloading_rifles",0)
        u.fire_lane=row.fire_lane;u.sight_state=row.sight_state;u.sight_transmission=row.sight_transmission
        u.forest_cover=row.forest_cover;u.slope=row.slope;u.last_volley_shots=row.last_volley_shots;u.last_volley_probability=row.last_volley_probability
        u.last_volley_rank=row.get("last_volley_rank","")
        u.status_flags=row.get("status_flags",0)
        u.effective=row.effective;u.cavalry_simulated=row.cavalry_simulated;u.melee_capable=row.melee_capable;u.movement_state=row.movement_state
        u.safe_time=row.safe_time;u.state_reason=row.state_reason;u.cavalry_target=row.cavalry_target;u.pursuit=row.pursuit;u.momentum=row.momentum
        u.last_momentum=row.last_momentum;u.charge_cooldown=row.charge_cooldown;u.charge_ready=row.charge_ready;u.charge_result=row.charge_result;u.charge_distance=row.charge_distance
        u.transport=row.get("transport",false);u.observed=row.get("observed",true);u.environment_state=row.get("environment_state","");u.crossing=row.get("crossing","");u.road=row.get("road","");u.route_points=row.get("route_points",[])
        u.companies=row.get("companies",[])
        u.square_intact=row.get("square_intact",false)
        u.local_melee=row.get("local_melee",false)
        u.march_positions=row.get("march_positions",PackedVector2Array())
        u.shared_march=row.get("shared_march",false)
        u.march_footprint_clear=row.get("march_footprint_clear",true)
        u.full_strength_models=row.get("full_strength_models",false)
        u.march_facings=row.get("march_facings",PackedFloat32Array())
        u.march_identities=row.get("march_identities",PackedInt32Array())
        u.march_posts=row.get("march_posts",PackedByteArray())
        u.crew_positions=row.get("crew_positions",PackedVector2Array())
        u.crew_facings=row.get("crew_facings",PackedFloat32Array())
        u.crew_identities=row.get("crew_identities",PackedInt32Array())
        u.march_target=row.get("march_target")
        u.march_target_facing=row.get("march_target_facing",0.0)
        u.march_slots=row.get("march_slots",PackedVector2Array())
        u.advance_by_fire=row.get("advance_by_fire",false)
        u.advance_in_formation=row.get("advance_in_formation",false)
        u.cavalry_gait=row.get("cavalry_gait","")
        u.charge_reach=row.get("charge_reach",0.0)
        u.upgrades=row.get("upgrades",[]);u.upgrade_effects=row.get("upgrade_effects","");u.infantry_charging=row.get("infantry_charging",false)
        u.guns=row.guns;u.battery_state=row.battery_state;u.setup_left=row.setup_left;u.limber_left=row.limber_left;u.hold_fire=row.hold_fire;u.reload_seconds=row.reload_seconds;u.ability=row.ability;u.drill=row.drill;u.aimed=row.aimed
        u.ammunition=row.get("ammunition","automatic")
        u.ai_enabled=row.ai_enabled;u.personality=row.personality;u.specialization=row.specialization;u.specialization_name=row.get("specialization_name",row.specialization);u.commander_effects=row.commander_effects;u.autonomy=row.autonomy;u.order_owner=row.order_owner;u.intention=row.intention;u.next_decision=row.next_decision;u.army_plan=row.get("army_plan","");u.army_role=row.get("army_role","");u.mounted_intent=row.get("mounted_intent","");u.tactical_assignment=row.get("tactical_assignment","");u.friendly_support=row.get("friendly_support",0);u.enemy_support=row.get("enemy_support",0);u.position_reason=row.get("position_reason","");u.threat_ratio=row.threat_ratio;u.target_score=row.target_score
        if row.commander_name!="":u.info.commander=row.commander_name
        result.units[u.info.id]=u
    for row in data.get("projectiles",[]):
        var p:=Frame.ShotState.new();p.id=row.id;p.position=row.position;p.velocity=row.velocity;p.height=row.height;p.ground=source.terrain.elevation(p.position);p.energy=row.energy;p.bounces=row.bounces;p.type=row.get("type","round_shot");result.shots[p.id]=p
        if p.type=="canister":
            p.muzzle=row.muzzle
            p.half_angle=row.half_angle
            p.canister_range=row.canister_range
    return result
func refresh() -> void:
    tick=backend.GetTick();alpha=backend.GetAlpha();backlog=backend.GetBacklogSeconds();tick_ms=backend.GetTickMilliseconds()
    if tick!=cached_tick:
        current=frame(backend.GetFrame(true));following=frame(backend.GetFrame(false));cached_tick=tick
        events.clear()
        for row in backend.GetRecentEvents():
            var e:=Frame.BattleEvent.new();e.sequence=row.sequence;e.time=row.time;e.tick=row.tick;e.kind=row.kind;e.message=row.message
            e.has_position=true;e.position=row.position;e.facing=row.facing;e.width=row.width;e.duration=row.duration
            e.unit_id=row.unit_id;e.target_id=row.target_id;e.losses=row.losses;events.append(e)
    result=backend.GetResult();completion_rule=backend.GetCompletionRule()
    if replay_end>=0:source.error=backend.ReplayError
    if result!="" or replay_finished():playing=false;current=following;alpha=0
    time=lerpf(current.time,following.time,alpha)
func advance(delta: float) -> bool:
    backend.Advance(maxf(0,delta),speed,playing);refresh()
    if pause_target>=0 and tick>=pause_target:
        playing=false;pause_target=-1;current=following;alpha=0;time=current.time
    return source.error==""

func begin_seek(target: int,stop: int=-1) -> void:
    playing=false
    seek_target=clampi(target,0,replay_end)
    pause_target=stop

func pump_seek(cancel: bool=false) -> bool:
    if cancel:
        backend.CancelReplaySeek()
        pause_target=-1
    elif not backend.SeekReplay(seek_target,pause_target) and backend.IsSeeking():
        return false
    seek_target=-1
    cached_tick=-1
    refresh()
    current=following;alpha=0;time=current.time
    playing=pause_target>tick and not replay_finished()
    if not playing:pause_target=-1
    return true
func single_step() -> void:
    playing=false;pause_target=-1;backend.SingleStep();refresh()
    # Debug stepping displays the completed tick, including discrete orders and
    # formations, rather than leaving the inspector one interpolation tick back.
    current=following;alpha=0;time=current.time
func warm_start(ticks: int) -> void:
    backend.WarmStart(ticks);cached_tick=-1;refresh();current=following;alpha=0;time=current.time
func restart() -> bool:
    seek_target=-1;pause_target=-1
    var was_playing: bool=playing or result!="" or replay_finished()
    backend.ResetBattle();cached_tick=-1;refresh();playing=was_playing;return true
func start_deployed_battle() -> bool:
    if not backend.StartDeployedBattle():return false
    cached_tick=-1
    refresh()
    return true
func issue_move(id: int, point: Vector2, facing: Variant=null) -> bool:
    var accepted: bool=backend.IssueMoveVia(id,point,0.0 if facing==null else facing,facing!=null,preferred_crossing)
    if accepted:refresh_march_order(id)
    return accepted
func issue_about_turn(id: int) -> bool:
    var accepted: bool=backend.IssueAboutTurn(id)
    if accepted:refresh_march_order(id)
    return accepted
func issue_hold(id: int) -> bool:
    var accepted: bool=backend.IssueHold(id)
    if accepted:refresh_march_order(id)
    return accepted
func refresh_march_order(id: int) -> void:
    var u: Frame.UnitState=current.units.get(id)
    if u!=null and not u.march_positions.is_empty():
        cached_tick=-1
        refresh()
func issue_advance(id: int) -> bool:return backend.IssueAdvance(id)
func issue_attack(id: int,target: int) -> bool:return backend.IssueAttack(id,target)
func issue_charge(id: int,target: int=-1) -> bool:return backend.IssueCavalryOrder(id,target,false)
func issue_pursue(id: int,target: int=-1) -> bool:return backend.IssueCavalryOrder(id,target,true)
func issue_disengage(id: int) -> bool:return backend.IssueRecoveryOrder(id,true)
func issue_reform(id: int) -> bool:return backend.IssueRecoveryOrder(id,false)
func issue_formation(id: int, formation: String) -> bool:return backend.IssueFormation(id,formation)

func issue_fire_control(id: int,hold: bool) -> bool:return backend.IssueFireControl(id,hold)
func issue_skirmish(id: int) -> bool:return backend.IssueSkirmish(id)

func configure_army(army: int,strategy: String) -> bool:
    var ok: bool=backend.ConfigureArmy(army,strategy);cached_tick=-1;refresh();return ok
func issue_autonomy(id: int,enabled: bool) -> bool:
    var ok: bool=backend.IssueAutonomy(id,enabled)
    if ok and backend.IsDeployment():cached_tick=-1;refresh()
    return ok
func edit_commander(id: int,personality: String="",specialization: String="") -> bool:
    var ok: bool=backend.RerollCommander(id) if personality=="" else backend.AssignCommander(id,personality,specialization)
    cached_tick=-1;refresh();return ok

func edit_deployment(id: int,point: Vector2,facing: float,formation: String) -> bool:
    var ok: bool=backend.EditDeployment(id,point,facing,formation)
    if ok:synchronize();playing=false
    return ok
func set_upgrades(id: int,keys: Array) -> bool:
    var ok: bool=backend.SetCommanderUpgrades(id,keys)
    cached_tick=-1;refresh();return ok
