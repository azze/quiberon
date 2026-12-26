using System.Collections.ObjectModel;
namespace Quiberon.Simulation;

public sealed partial class BattleSimulation
{
    public MissionSystem? Mission {get;private set;}
    public void SetMission(MissionDefinition definition){if(Tick!=0 || Mission is not null)throw new ArgumentException("Mission must be assigned once before tick one.");Mission=new(this,definition);}
    public void FinishMission(int army,string reason){if(Result is not null)return;Result=new(army,Tick,Time,reason);Artillery.Clear();Emit("battle_complete",Units[0],null,new(Rules.Width/2,Rules.Height/2),5,0,reason);}
    public Rules Rules { get; }
    public TerrainMap Terrain { get; }
    public CrossingNavigation Navigation {get;}
    public long Seed { get; }
    public int Tick { get; private set; }
    public double Time => Tick * global::Quiberon.Simulation.Rules.Dt;
    public IReadOnlyList<Regiment> Units { get; }
    public ISimulationRandom Random { get; }
    public CombatMetrics Metrics { get; } = new();
    public VisibilityService Visibility { get; }
    public CombatSystem Combat { get; }
    public MoraleSystem MoraleSystem { get; }
    public CavalrySystem Cavalry { get; }
    public InfantryChargeSystem InfantryCharges { get; }
    internal Dictionary<int,double> InspirationNext { get; } = new();
    public IReadOnlyDictionary<int,int> InitialUnitStrength { get; }
    public ArtillerySystem Artillery { get; }
    public TacticalAi Ai { get; }
    public IReadOnlyList<ArmyCommanderAssignment> ArmyCommanders { get; private set; } = Array.Empty<ArmyCommanderAssignment>();
    public CommandSupportSystem CommandSupport { get; private set; } = null!;
    public BattleResult? Result { get; private set; }
    private readonly int[] combatArmies;
    public IReadOnlyDictionary<int,int> InitialStrength { get; }
    public Dictionary<int,double> DefeatSince { get; } = new();
    private readonly Queue<SimulationEvent> events = new();
    private long nextEvent;
    public IReadOnlyCollection<SimulationEvent> Events => events;
    private readonly Dictionary<int, Regiment> byId;
    private readonly List<Regiment> active = new();
    private readonly List<Overlap> overlaps = new();
    private readonly Dictionary<int, Vec2?> intents = new();
    private readonly Queue<Command> commands = new();
    private FlexibleMarch? flexibleMarch;
    private readonly Dictionary<int, FlexibleMarch> sharedMarches = new();
    private readonly SharedMarchSpace sharedMarchSpace;
    private readonly SeparationSystem separation = new();


    private readonly Dictionary<int, double> flexibleAim = new();

    internal bool TryFlexibleAim(Regiment u, double heading)
    {
        if (u.NonCombatant ||
            FlexibleMarch.AgentCount(u) < 1 || !u.Effective ||
            u.Order.Kind is not (OrderKind.Attack or OrderKind.FireAt or OrderKind.Advance or OrderKind.Hold or OrderKind.Defend or OrderKind.Skirmish))
            return false;
        bool canDress = Terrain.Environment.Passable(u.Rect, u.Archetype.Category, crossings: false);
        if (!canDress && !(UsesSharedMarch(u.Id) && u.Archetype.Category == UnitCategory.Infantry &&
            u.Order.Kind is (OrderKind.Attack or OrderKind.Advance or OrderKind.FireAt) && !Terrain.Environment.InWater(u.Position)))
            return UsesSharedMarch(u.Id);
        if (u.CombatState != CombatState.Melee) flexibleAim[u.Id] = heading;
        return true;
    }

    private void ReportBatteryTransit(Regiment u, string previous)
    {
        if (!Rules.ArtilleryEnabled || u.Archetype.Category != UnitCategory.Artillery || previous == u.BatteryState) return;
        if (u.BatteryState == "limbering") Emit("battery_redeploy",u,null,u.Position,1,0,$"{u.Name}: limbering");
        else if (!u.Limbered && u.SetupLeft == 0 && previous is "deploying" or "travelling")
            Emit("battery_deployed",u,null,u.Position,1,0,$"{u.Name}: deployed and ready");
    }

    private Vec2? FlexibleApproach(Regiment u)
    {
        if (!intents.TryGetValue(u.Id, out var intent) || intent is null) return null;
        if (u.State == MoraleState.Routing && u.RoutHeading is { } heading)
            return FlexibleMarch.RoutExit(u, heading, Rules);
        if (u.SettlingGoal!=null) return intent;
        if (u.Order.Kind==OrderKind.Defend && u.SettledPost is { } post && intent==u.Order.Destination) return post;
        return u.Order.Kind==OrderKind.Move ? null : intent;
    }

    // Mission arrival and removal are the only movement handoffs. Formation
    // transitions, routing and combat keep the existing models and identities.
    internal void RefreshMarches()
    {
        foreach (var u in Units)
        {
            if (!u.Active)
            {
                sharedMarches.Remove(u.Id);
                continue;
            }
            if (sharedMarches.TryGetValue(u.Id, out var current))
            {
                current.UpdateStrength();
                continue;
            }
            var march = new FlexibleMarch(u, Terrain, Rules, sharedMarchSpace, this);
            march.UpdateSharedExtent();
            sharedMarches.Add(u.Id, march);
        }
    }

    // Scenario tools that relocate an entire unit must also reposition its models.
    internal void PlaceMarch(Regiment unit, Vec2 point)
    {
        unit.Position=point;
        sharedMarches.Remove(unit.Id);
        RefreshMarches();
    }

    internal void ValidateSharedMarchTrial(int[] participants)
    {
        if (participants.Length > 4 || Terrain.Environment.Water.Count != 0 ||
            participants.Distinct().Count() != participants.Length)
            throw new ArgumentException("Shared march trials support up to four distinct infantry regiments on dry ground.");
        foreach (int id in participants.Order())
        {
            if (Unit(id) is not { Effective:true, NonCombatant:false } unit || unit.Archetype.Category != UnitCategory.Infantry ||
                unit.Strength > FlexibleMarch.MaximumTrialSoldiers || unit.Order.Kind is not (OrderKind.Hold or OrderKind.Move))
                throw new ArgumentException($"Regiment {id} cannot participate in the shared march trial.");
        }
    }

    internal FlexibleMarch? March(int id) => flexibleMarch is not null && Units[0].Id == id
        ? flexibleMarch : sharedMarches.GetValueOrDefault(id);
    public bool UsesFlexibleMarch(int id) => March(id) is not null;
    internal bool UsesSharedMarch(int id) => sharedMarches.ContainsKey(id);

    internal void EnableFlexibleInfantryTrial()
    {
        if (Units.Count != 1 || Units[0].NonCombatant || Units[0].Archetype.Category != UnitCategory.Infantry ||
            Units[0].Strength is < 1 or > FlexibleMarch.MaximumTrialSoldiers || Rules.CombatEnabled ||
            Rules.AiEnabled || Terrain.Environment.Water.Count != 0)
            throw new ArgumentException($"Flexible infantry trials require one infantry detachment of 1–{FlexibleMarch.MaximumTrialSoldiers} soldiers on dry ground, with combat and AI disabled.");
        flexibleMarch = new(Units[0], Terrain, Rules);
    }
    public MarchDestinationSnapshot? PreviewFlexibleMarch(int id, Vec2 position, double? facing) =>
        March(id)?.PreviewMove(position, facing);
    public MarchDestinationSnapshot? PreviewFlexibleAboutFace(int id) =>
        March(id)?.PreviewAboutFace();
    public BattleSimulation(IEnumerable<Regiment> units, Rules? rules = null, TerrainMap? terrain = null, long seed = 1, ISimulationRandom? random = null, bool deferMarches = false)
    {
        Rules = rules ?? new(); Terrain = terrain ?? new(); Seed = seed;
        if (!double.IsFinite(Rules.DuelBaseChance+Rules.DuelChancePerPoint+Rules.DuelMinimumChance+Rules.DuelMaximumChance) ||
            Rules.DuelChancePerPoint<0 || Rules.DuelMinimumChance<0 || Rules.DuelMaximumChance>.5 ||
            Rules.DuelMinimumChance>Rules.DuelBaseChance || Rules.DuelBaseChance>Rules.DuelMaximumChance)
            throw new ArgumentException("Duel chances require 0 <= minimum <= base <= maximum <= 0.5 and a nonnegative skill increment.");
        if(!double.IsFinite(Rules.MeleeDisengageDistance) || Rules.MeleeDisengageDistance<.75 || Rules.MeleeDisengageDistance>20)throw new ArgumentException("Melee disengagement distance must be .75–20 m");
        if(Rules.AiDecisionTicks<1)throw new ArgumentException("AI interval must be positive");
        if (!double.IsFinite(Rules.Width + Rules.Height) || Math.Min(Rules.Width, Rules.Height) < 100) throw new ArgumentException("Battlefield dimensions must be finite and at least 100 m");
        var list = units.OrderBy(u => u.Id).ToArray();
        if (list.Length == 0 || list.Length > 512 || list.Any(u => u.Id < 0 || !u.Position.Finite || !double.IsFinite(u.Facing + u.Cohesion + u.Fatigue + u.Morale + u.SafeTime))) throw new ArgumentException("Invalid regiment state");
        byId = list.ToDictionary(u => u.Id); Units = Array.AsReadOnly(list);
        Random = random ?? new SimulationRandom(seed); Visibility = new(Terrain,Metrics); Combat = new(this);MoraleSystem=new(this);Cavalry=new(this);InfantryCharges=new(this);Artillery=new(this);
        var officerRandom=new SimulationRandom(Rules.CommanderSeed);var names=new Dictionary<int,HashSet<string>>();var ids=new HashSet<string>();
        foreach(var u in Units.Where(u=>u.CommanderAssigned)){if(Rules.CommandersEnabled)CommanderSystem.Validate(u.Commander,u.Archetype.Category);if(!ids.Add(u.Commander.Id) && Rules.CommandersEnabled)throw new ArgumentException("Duplicate commander ID");if(!names.ContainsKey(u.Army))names[u.Army]=new();names[u.Army].Add(u.Commander.Name);}
        var reservedNames=Units.Where(u=>u.Commander.DefinitionId.Length>0).SelectMany(u=>HistoricalCommanders.Get(u.Commander.DefinitionId).AlternativeNames.Append(u.Commander.Name)).ToHashSet();
        foreach(var u in Units){u.SpecialistsEnabled=Rules.SpecialistsEnabled;u.ArtilleryEnabled=Rules.ArtilleryEnabled;u.CommandersEnabled=Rules.CommandersEnabled;
            if(Rules.CommandersEnabled && !u.CommanderAssigned){if(!names.ContainsKey(u.Army))names[u.Army]=new();names[u.Army].UnionWith(reservedNames);u.Commander=CommanderSystem.Generate(officerRandom,u.Archetype.Category,u.Archetype.Faction,names[u.Army],ids);u.CommanderAssigned=true;}}
        InitialStrength=new ReadOnlyDictionary<int,int>(list.GroupBy(u=>u.Army).OrderBy(g=>g.Key).ToDictionary(g=>g.Key,g=>g.Sum(u=>u.Strength)));
        combatArmies = list.Where(u=>u.CombatCapable || u.Archetype.MeleeOnly).Select(u=>u.Army).Distinct().Order().ToArray();
        InitialUnitStrength = new ReadOnlyDictionary<int,int>(list.ToDictionary(u=>u.Id,u=>u.Strength));
        foreach(var u in Units){UpgradeSystem.Validate(u.Commander,u.Archetype);u.Commander=UpgradeSystem.Freeze(u.Commander);}
        foreach (var u in Units){MovementSystem.ClampToField(u, Rules);u.WeatherReload=Terrain.Environment.Reload(u.Archetype.Category);if(!Terrain.Environment.Passable(u.Rect,u.Archetype.Category))throw new ArgumentException($"{u.Name}: initial footprint overlaps impassable terrain.");}
        Navigation=new(this);
        sharedMarchSpace = new(Units, Rules.MeasureAllocations ? Metrics : null);
        sharedMarchSpace.SetMarches(sharedMarches);
        HistoricalCommanders.ValidateAssignments(Units.Select(u=>u.Commander),ArmyCommanders,InitialStrength.Keys);
        Ai=new(this);CommandSupport=new(this);
        if (!deferMarches) RefreshMarches();
    }
    public void SetArmyCommanders(IEnumerable<ArmyCommanderAssignment> leaders)
    {
        if(Tick!=0)throw new ArgumentException("Army command may only change before the first tick.");
        var assignments=leaders.ToArray();
        HistoricalCommanders.ValidateAssignments(Units.Select(u=>u.Commander),assignments,InitialStrength.Keys);
        foreach(var a in assignments)if(a.Position is { } p && (p.X<0 || p.X>Rules.Width || p.Y<0 || p.Y>Rules.Height))throw new ArgumentException("Headquarters must be inside the battlefield.");
        ArmyCommanders=Array.AsReadOnly(assignments.Select(a=>a with{Position=a.Position??new Vec2(Units.Where(u=>u.Army==a.Army).Average(u=>u.Position.X),Units.Where(u=>u.Army==a.Army).Average(u=>u.Position.Y))}).ToArray());
        CommandSupport=new(this);
    }
    public bool AssignCommander(int id,CommanderIdentity commander)
    {if(Tick!=0 || !Rules.CommandersEnabled || Unit(id)is not { } unit || Units.Any(u=>u.Id!=id && u.Commander.Id==commander.Id))return false;CommanderSystem.Validate(commander,unit.Archetype.Category);UpgradeSystem.Validate(commander,unit.Archetype);HistoricalCommanders.ValidateAssignments(Units.Where(u=>u.Id!=id).Select(u=>u.Commander).Append(commander),ArmyCommanders,InitialStrength.Keys);unit.Commander=UpgradeSystem.Freeze(commander);CommandSupport=new(this);return true;}
    public Regiment? Unit(int id) => byId.GetValueOrDefault(id);
    public bool AssignSetupAutonomy(int id,bool autonomous)
    {
        if(Tick!=0 || !Rules.AiEnabled || Unit(id)is not {Effective:true} u)return false;
        if(autonomous)Ai.Release(u);
        else {u.Autonomy=AutonomyMode.Hold;u.PlayerOrder=true;u.Order=new();}
        return true;
    }
    public bool Perceives(Regiment observer,Regiment target)
    {
        if(!Terrain.Environment.InVisibility(observer.Position,target.Position))return false;
        if(Terrain.Empty || Combat.Sight(observer,target).Visible)return true;
        return observer.Archetype.Category==UnitCategory.Artillery && Units.Any(u=>u.Army==observer.Army && u.Effective && Combat.Sight(u,target).Visible);
    }
    internal int ObservingArmy { get; set; }
    public bool VisibleToArmy(Regiment unit,int army=0)=>unit.Army==army || Terrain.Environment.Weather.Type!=WeatherType.Fog || Units.Any(friend=>friend.Army==army && friend.Effective && Terrain.Environment.InVisibility(friend.Position,unit.Position) && Combat.Sight(friend,unit).Visible);
    internal void Emit(string kind,Regiment unit,Regiment? target,Vec2 position,double duration,int losses,string message,double? width=null,double? facing=null)
    {
        events.Enqueue(new(nextEvent++,Tick,Time,kind,unit.Id,target?.Id,position,facing??unit.Facing,width??unit.Width,duration,losses,message));
        while(events.Count>4096)events.Dequeue();
    }
    public void Issue(Command command)
    {
        if (command.Order?.Destination is { } p && !p.Finite || command.Order?.Facing is { } a && !double.IsFinite(a)) throw new ArgumentException("Order coordinates/facing must be finite");
        if(command.Order?.ViaCrossing is { } via && !Terrain.Environment.Crossings.Any(c=>c.Definition.Id==via))throw new ArgumentException("Unknown movement crossing.");
        commands.Enqueue(command);
    }
    private void ApplyCommands()
    {
        while (commands.TryDequeue(out var command))
        {
            var u = Unit(command.RegimentId);
            if (u is null || !u.Effective) continue;
            if(command.Autonomy is { } mode){if(mode==AutonomyMode.Autonomous){u.AboutTurnTicks=0;Ai.Release(u);continue;}u.Autonomy=mode;u.PlayerOrder=true;if(mode==AutonomyMode.Hold){u.AboutTurnTicks=0;u.Order=new();}}
            if (command.Gait is { } gait && CavalrySystem.UsesGaits(u, Rules) && Enum.IsDefined(gait))
                u.Gait = gait;
            if (command.Ammunition is { } ammunition && Rules.ArtilleryEnabled && u.CanSelectAmmunition && Enum.IsDefined(ammunition))
                u.Ammunition = ammunition;
            if (command.AdvanceInFormation is { } enabled && u.CanAdvanceInFormation && (u.AdvanceInFormation != enabled || u.AdvanceByFire))
            {
                u.AdvanceByFire = false;
                u.AdvanceInFormation = enabled;
                March(u.Id)?.Replan();
            }
            if (command.AdvanceByFire is { } fire && Rules.CombatEnabled && u.CanAdvanceByFire &&
                u.TransitionLeft == 0 && u.AdvanceByFire != fire)
            {
                u.AdvanceByFire = fire;
                u.AdvanceInFormation = false;
                March(u.Id)?.Replan();
            }
            if (command.Order is { } order)
            {
                if (flexibleMarch is not null && order.Kind is not (OrderKind.Move or OrderKind.Hold or OrderKind.AboutTurn)) continue;
                March(u.Id)?.Replan();
                if(order.Kind is OrderKind.HoldFire or OrderKind.ResumeFire){u.HoldFire=order.Kind==OrderKind.HoldFire;continue;}
                if(order.Kind==OrderKind.AboutTurn && !MovementSystem.CanAboutTurn(u))continue;
                if(order.Kind==OrderKind.Charge && !(Rules.CavalryEnabled && u.Archetype.Category==UnitCategory.Cavalry || Rules.InfantryChargesEnabled && u.Archetype.Category==UnitCategory.Infantry))continue;
                if(order.Kind==OrderKind.Pursue && (!Rules.CavalryEnabled || u.Archetype.Category!=UnitCategory.Cavalry))continue;
                if(order.Kind==OrderKind.Pursue && Unit(order.TargetId??-1) is not {State:MoraleState.Routing,Active:true})continue;
                if(order.Kind==OrderKind.Disengage && order.Destination is null)
                {
                    var threat=Unit(u.TargetId??-1)??Units.Where(e=>e.Army!=u.Army && e.Active).OrderBy(e=>(e.Position-u.Position).LengthSquared).ThenBy(e=>e.Id).FirstOrDefault();
                    var away=threat is null?new Vec2(u.Army==0?-1:1,0):(u.Position-threat.Position).Normalized;
                    if(away.Length<.1)away=Vec2.Direction(u.Facing+Math.PI);
                    var p=u.Position+away*Rules.ChargeRecoilDistance;double radius=u.Rect.Radius+1;
                    order=order with {Destination=new Vec2(Math.Clamp(p.X,radius,Rules.Width-radius),Math.Clamp(p.Y,radius,Rules.Height-radius))};
                }
                if(order.Kind!=OrderKind.Move && order.Kind!=OrderKind.AboutTurn)u.AboutTurnTicks=0;
                if(Rules.CavalryEnabled && u.Archetype.Category==UnitCategory.Cavalry)Cavalry.Cancel(u,"New player order");
                if(u.Archetype.Category==UnitCategory.Infantry)InfantryCharges.Cancel(u);
                u.AiIntention=$"Executing player {order.Kind.ToString().ToLowerInvariant()} order";u.Order = order; u.PlayerOrder = true;u.Autonomy=order.Kind is OrderKind.Hold or OrderKind.Defend?AutonomyMode.Hold:AutonomyMode.Ordered; SeparationSystem.Reset(u);
                if(order.Kind==OrderKind.Skirmish)SpecialistSystem.Activate(this,u,"Skirmish: bounded withdrawal and re-engagement");
                if (order.TargetId is { } id && Unit(id) is { } target && target.Army!=u.Army && target.Active)u.LastSeenTargetPosition=target.Position;
            }
            if (command.Formation is { } requested && Terrain.Environment.HasMovementObstacles)
            {
                var shape = u.Footprint(requested);
                if (!Terrain.Environment.Passable(new(u.Position,u.Facing,shape.Width,shape.Depth),u.Archetype.Category) &&
                    !(requested==Formation.Line && March(u.Id)?.CanDeploySplitLine()==true))
                {
                    u.Navigation.Status="Formation would overlap impassable terrain";
                    continue;
                }
            }
            if (command.Formation is { } formation && u.AboutTurnTicks==0 && (u.UsesCompanies || u.Archetype.Category == UnitCategory.Infantry) && u.Archetype.Formations.Contains(formation) && formation != u.Formation && u.TransitionLeft == 0)
            {
                u.PlayerFormationPinned=true;ChangeFormation(u,formation);
            }
        }
    }
    public void ChangeFormation(Regiment u,Formation formation)
    {u.AdvanceByFire=false;u.NextFormation=formation;u.TransitionLeft=SpecialistSystem.FormationTime(u,Rules.FormationSeconds);u.AdjustCohesion(-6);u.FormationChanges++;Metrics.AiFormationChanges++;}
    public void Step()
    {
        if(Result is not null)return;
        Mission?.BeforeTick();ApplyCommands();
        if (flexibleMarch is not null)
        {
            flexibleMarch.Step();
            Tick++;
            return;
        }
        foreach(var u in Units)
        {
            if (u.Companies != null)
                foreach (var c in u.Companies) c.Disrupted = false;
        }
        RefreshMarches();
        active.Clear(); intents.Clear(); flexibleAim.Clear();
        long allocationMark=Rules.MeasureAllocations?GC.GetAllocatedBytesForCurrentThread():0;
        foreach (var u in Units)
        {
            if (!u.Active) continue;
            active.Add(u); u.EnemyContact = false;
            intents[u.Id] = u.Order.Kind is OrderKind.Move or OrderKind.Defend or OrderKind.Advance ? u.Order.Destination : null;
        }
        if(Rules.CombatEnabled)
        {
            Combat.PreparePhase(active);CommandSupport.Update();Ai.Update();
            foreach(var u in active)intents[u.Id]=Combat.Intent(u);
            if(Rules.CavalryEnabled)
            {
                foreach (var u in active)
                {
                    if (u.Archetype.Category != UnitCategory.Cavalry) continue;
                    intents[u.Id] = Cavalry.Intent(u, intents[u.Id]);
                    Cavalry.SelectGait(u, intents[u.Id]);
                }
                CavalrySystem.PursuitLanes(this,active,intents);
            }
            if(Rules.InfantryChargesEnabled)foreach(var u in active)if(u.Archetype.Category==UnitCategory.Infantry && (u.Order.Kind==OrderKind.Charge || u.InfantryCharging || !u.ChargeReady))intents[u.Id]=InfantryCharges.Intent(u,intents[u.Id]);
        }
        if(Rules.MeasureAllocations){long now=GC.GetAllocatedBytesForCurrentThread();Metrics.IntentAllocatedBytes+=now-allocationMark;allocationMark=now;}
        long movementStamp = Rules.MeasureAllocations ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        CongestionSystem.Update(active, Rules, overlaps);
        separation.Settle(this, active, intents, overlaps);
        foreach (var march in sharedMarches.Values)
        {
            var u = Unit(march.Id)!;
            double? aim = u.SettlingGoal.HasValue ? u.SettlingFacing :
                flexibleAim.TryGetValue(march.Id, out double heading) ? heading : null;
            march.BeginSharedTick(aim, FlexibleApproach(u));
        }
        if (Rules.CombatEnabled)
            foreach (var march in sharedMarches.Values)
                march.PrepareAssault(Tick);
        if (Rules.MeasureAllocations)
        {
            Metrics.MovementPlanningMilliseconds += System.Diagnostics.Stopwatch.GetElapsedTime(movementStamp).TotalMilliseconds;
            movementStamp = System.Diagnostics.Stopwatch.GetTimestamp();
        }
        foreach (var u in active)
        {
            if(Rules.CombatEnabled){u.CombatState=CombatState.Idle;Combat.AdvanceReload(u);u.ChargeCooldown=Math.Max(0,u.ChargeCooldown-global::Quiberon.Simulation.Rules.Dt);}
            var march = sharedMarches[u.Id];
            sharedMarchSpace.Rebuild(active, march);
            var beforeMarch = u.Position;
            string batteryBeforeMarch = u.BatteryState;
            bool mounted = Rules.CavalryEnabled && u.Archetype.Category == UnitCategory.Cavalry;
            bool mountedRush = mounted && u.CavalryState == CavalryState.Charging;
            double? marchSpeed = mountedRush
                ? Rules.ChargeMaxSpeed * u.Archetype.ChargeSpeed
                : u.InfantryCharging
                    ? InfantryCharges.SpeedCap(u)
                    : mounted ? Cavalry.MarchSpeed(u) : null;
            if (mounted && !march.FollowingFugitives && u.PursuitSpeedLimit is { } limit)
                marchSpeed = Math.Min(limit, marchSpeed ?? u.Archetype.Speed * Formations.Get(u.Formation).Speed);
            double turn = mountedRush ? Rules.ChargeTurnMultiplier *
                (UpgradeSystem.Has(u,"controlled_charge") ? UpgradeSystem.T("controlled_turn") : 1) : 1;
            // Both charges accelerate towards the adjusted cap. The previous
            // measured speed already includes terrain and fatigue.
            double? acceleration = mountedRush ? Rules.ChargeAcceleration :
                u.InfantryCharging ? Rules.InfantryChargeAcceleration : null;
            march.Step(marchSpeed, turn, acceleration);
            if (mounted) Cavalry.AfterMove(u, beforeMarch);
            if (u.InfantryCharging) InfantryCharges.AfterMove(u, beforeMarch);
            if (mounted && Terrain.Environment.Fording(u))
            {
                u.ChargeMomentum = Math.Min(.15,u.ChargeMomentum);
                u.ChargeDistance = 0;
            }
            if (u.Commander.Upgrades is { Count: > 0 }) UpgradeSystem.UpdateStationary(u);
            ReportBatteryTransit(u, batteryBeforeMarch);
            march.UpdateSharedExtent();
            SeparationSystem.Complete(u);
        }
        if (Rules.MeasureAllocations)
        {
            Metrics.MovementSteeringMilliseconds += System.Diagnostics.Stopwatch.GetElapsedTime(movementStamp).TotalMilliseconds;
            movementStamp = System.Diagnostics.Stopwatch.GetTimestamp();
        }
        sharedMarchSpace.Resolve(active, sharedMarches);
        if (Rules.MeasureAllocations)
            Metrics.MovementContactMilliseconds += System.Diagnostics.Stopwatch.GetElapsedTime(movementStamp).TotalMilliseconds;
        CongestionSystem.Update(active, Rules, overlaps, global::Quiberon.Simulation.Rules.Dt);
        if(Rules.MeasureAllocations){long now=GC.GetAllocatedBytesForCurrentThread();Metrics.MovementAllocatedBytes+=now-allocationMark;allocationMark=now;}
        if(Rules.CombatEnabled)
        {
            Combat.PreparePhase(active);Combat.ResolveMelee(active);
            if(Rules.CavalryEnabled)Cavalry.Pursuits(active);
            foreach(var u in active)
            {
                if(!u.Effective || !u.CombatCapable || !u.CompanyFronts && u.CombatState==CombatState.Melee)continue;
                if (u.CompanyFronts) { Combat.FireCompanies(u, Combat.Designated(u)); continue; }
                if (March(u.Id)?.ReformingToFire == true)continue;
                var target=Combat.SelectFireTarget(u);
                if(target is not null){u.TargetId=target.Id;Combat.Fire(u,target);}
            }
            if(Rules.ArtilleryEnabled)Artillery.Update();
            if(Rules.AiEnabled)foreach(var u in active){if(u.Speed>.1)u.MovingSeconds+=global::Quiberon.Simulation.Rules.Dt;if(u.CombatState==CombatState.Firing)u.FiringSeconds+=global::Quiberon.Simulation.Rules.Dt;}
            Combat.Cleanup();
            // SpatialIndex keeps this list's stable ordinal positions. Removal
            // invalidates those ordinals before the new morale-query phase.
            if(active.RemoveAll(u=>!u.Active)>0 && Rules.MoraleEnabled)Combat.PreparePhase(active);
        }
        if(Rules.MeasureAllocations){long now=GC.GetAllocatedBytesForCurrentThread();Metrics.CombatAllocatedBytes+=now-allocationMark;allocationMark=now;}
        if(Rules.CombatEnabled && Rules.MoraleEnabled)MoraleSystem.Update();
        else foreach (var u in active)
        {
            if (u.Companies != null) MoraleSystem.RecoverCohesion(u,Rules);
            else if ((!Rules.CombatEnabled || u.CombatState==CombatState.Idle) && u.CongestionLoss < 1e-6 && u.TerrainLoss < 1e-6)
            {
                double rate = u.Speed < .1 ? Rules.CohesionRestRecovery : Rules.CohesionMoveRecovery;
                u.Cohesion = Math.Min(100, u.Cohesion + global::Quiberon.Simulation.Rules.Dt * rate * Math.Min(UpgradeSystem.Has(u,"swift_reform")?1.8:1.5, u.Archetype.Recovery*CommanderSystem.Recovery(u)));
            }
        }
        if(Rules.CavalryEnabled)Cavalry.Cleanup();
        foreach (var u in active)
        {
            Cavalry.RecoverFatigue(u);
            if(HistoricalCommanders.Has(u,"vorwarts") && u.CavalryState==CavalryState.Charging)u.Fatigue=Math.Min(100,u.Fatigue+global::Quiberon.Simulation.Rules.Dt*.1);
        }
        if(Rules.CombatEnabled && Rules.MoraleEnabled)Combat.Cleanup();
        if(Rules.MeasureAllocations){long now=GC.GetAllocatedBytesForCurrentThread();Metrics.MoraleAllocatedBytes+=now-allocationMark;}
        int finalRemoved=active.RemoveAll(u=>!u.Active);
        RefreshMarches();
        if(Mission is not null && finalRemoved>0)Combat.PreparePhase(active); // Mission queries cannot use stale spatial ordinals.
        Tick++;
        if(Mission is not null)Mission.AfterTick();
        else if(Rules.CombatEnabled && Rules.MoraleEnabled)CheckVictory();
        else if(Rules.CombatEnabled && combatArmies.Length>=2)
        {
            var alive=combatArmies.Where(army=>Units.Any(u=>u.Army==army && u.Active && (u.CombatCapable || u.Archetype.MeleeOnly))).ToArray();
            if(alive.Length<=1)
            {
                Result=new(alive.Length==1?alive[0]:null,Tick,Time);
                Emit("battle_complete",Units[0],null,new(Rules.Width/2,Rules.Height/2),3,0,$"Battle complete: {Result.Id} (temporary infantry annihilation)");
            }
        }
    }
    public void CheckVictory()
    {
        if(Mission is not null || InitialStrength.Count<2 || Result is not null)return;
        var defeated=new List<int>();
        foreach(var (army,initial) in InitialStrength)
        {
            int effective=Units.Where(u=>u.Army==army && u.Effective).Sum(u=>u.Strength);
            if(effective<initial*Rules.DefeatFraction)
            {
                DefeatSince.TryAdd(army,Time);
                if(Time-DefeatSince[army]>=Rules.DefeatGraceSeconds)defeated.Add(army);
            }
            else DefeatSince.Remove(army);
        }
        if(defeated.Count==0)return;
        var survivors=InitialStrength.Keys.Where(a=>!defeated.Contains(a)).ToArray();
        Result=new(survivors.Length==1?survivors[0]:null,Tick,Time,"fighting strength below 18% for 12 seconds");
        Artillery.Clear();
        Emit("battle_complete",Units[0],null,new(Rules.Width/2,Rules.Height/2),3,0,$"Battle complete: {Result.Id}; opposing fighting strength collapsed");
    }
    public BattleSnapshot Snapshot() => new(Tick, Time, Array.AsReadOnly(Units.Select(u =>
    {
        var march = March(u.Id);
        return new RegimentSnapshot(u.Id, u.Army, u.Position, u.Facing, u.Formation, u.Width, u.Depth, u.Strength, u.Morale, u.Cohesion, u.Fatigue, u.Speed, u.Velocity ?? Vec2.Zero, u.Order, march?.State ?? u.MovementState, u.TransitionLeft, u.NextFormation, u.SettlingGoal, u.PositionPreference, u.Congestion, u.CongestionSpeed, u.CongestionLoss, u.TerrainSpeed, u.TerrainLoss, u.ForestCover, u.GroundSlope, u.LimberLeft, u.SetupLeft, u.EnemyContact,
        u.CombatState,u.TargetId,u.ReloadLeft,u.FireLaneFactor,u.SightState,u.SightTransmission,u.FiringRange,u.CombatCapable,u.LastVolleyShots,u.LastVolleyProbability,
        Rules.MoraleEnabled||Rules.CavalryEnabled?new RegimentDynamics(u.State,u.Withdrawn,u.Effective,u.SafeTime,u.StateReason,
            u.CavalryState,u.CavalryTargetId,u.PursuitId,u.ChargeMomentum,u.ChargeLastMomentum,u.ChargeCooldown,u.ChargeReady,u.ChargeSequence,u.ChargeImpactedSequence,u.ChargeResult,
            Rules.MoraleEnabled,Rules.CavalryEnabled,Combat.CanMelee(u),u.ChargeDistance,u.ChargeImpactTargetId,u.InfantryCharging,
            CavalrySystem.UsesGaits(u, Rules) ? u.Gait : null, CavalrySystem.UsesGaits(u, Rules) ? Cavalry.ChargeReach(u) : null):null,
        Rules.ArtilleryEnabled||Rules.SpecialistsEnabled?new RegimentAbilities(u.AvailableGuns,u.BatteryState,u.Limbered,u.LimberLeft,u.SetupLeft,u.HoldFire,SpecialistSystem.Reload(u),u.SpecialistsEnabled?u.Archetype.Ability:"",SpecialistSystem.Drill(u),SpecialistSystem.Aimed(u,u.SightTransmission),u.Ammunition):null,
        Rules.AiEnabled||Rules.CommandersEnabled?new RegimentIntel(u.Commander,u.Autonomy,u.PlayerOrder,u.AiIntention,u.AiNextDecision,u.AiTarget,u.AiThreatRatio,u.AiTargetScore,CommanderSystem.Effects(u),Rules.AiEnabled,u.Decisions,u.TargetChanges,u.FormationChanges,u.AiAssignment,u.AiFriendlySupport,u.AiEnemySupport,u.AiPositionReason,u.AiArmyPlan,u.AiArmyRole,u.AiMountedIntent,u.AiArmyGoal):null,Terrain.Environment.Legacy?null:new EnvironmentUnitState(u.Navigation.Status,u.Navigation.CrossingId,u.Navigation.Waiting,u.TransitCompact,u.RoadId,VisibleToArmy(u,ObservingArmy),Navigation.Waypoints(u)),StatusOf(u),u.MagazineRounds,march?.Snapshot(),march?.Destination,u.AdvanceInFormation,u.NonCombatant?null:march?.BatteryCrew(),u.ReloadingRifles,u.LastVolleyRank,
        u.CompanyFronts ? u.Companies!.Select(c=>new CompanySnapshot(c.Strength,c.Position,c.Facing,c.Formed,c.ReloadLeft,c.TargetId,c.LastShots,c.MeleeTargetId,c.Rect.Position,c.Rect.Width,c.Rect.Depth,c.CrossingId,c.OnCrossing,c.ClosedFace,c.Cohesion,c.MarchLineReady,c.AimTicks>0)).ToArray() : null, u.AdvanceByFire, march?.Pace);
    }).ToArray()),Result?.Id,Rules.ArtilleryEnabled?Artillery.Snapshot():null);
}

public sealed record BattleSnapshot(int Tick, double Time, ReadOnlyCollection<RegimentSnapshot> Units,string? Result=null,ProjectileSnapshot[]? Projectiles=null);
public readonly record struct RegimentSnapshot(int Id, int Army, Vec2 Position, double Facing, Formation Formation, double Width, double Depth, int Strength, double Morale, double Cohesion, double Fatigue, double Speed, Vec2 Velocity, Order Order, string MovementState, double TransitionLeft, Formation? NextFormation, Vec2? SettlingGoal, Vec2? PositionPreference, double Congestion, double CongestionSpeed, double CongestionLoss, double TerrainSpeed, double TerrainLoss, double ForestCover, double GroundSlope, double LimberLeft, double SetupLeft, bool EnemyContact,
    CombatState CombatState=CombatState.Idle,int? TargetId=null,double ReloadLeft=0,double FireLaneFactor=1,string SightState="none",double SightTransmission=1,double WeaponRange=0,bool CombatCapable=false,int LastVolleyShots=0,double LastVolleyProbability=0,RegimentDynamics? Dynamics=null,RegimentAbilities? Abilities=null,RegimentIntel? Intel=null,EnvironmentUnitState? Environment=null,RegimentStatus Status=RegimentStatus.None,int MagazineRounds=0,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] MarchSoldierSnapshot[]? MarchSoldiers=null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] MarchDestinationSnapshot? MarchDestination=null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool AdvanceInFormation=false,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] MarchSoldierSnapshot[]? BatteryCrew=null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] int ReloadingRifles=0,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] VolleyRank? LastVolleyRank=null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] CompanySnapshot[]? Companies=null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool AdvanceByFire=false,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] MarchPace? Pace=null);
public readonly record struct CompanySnapshot(int Strength,Vec2 Position,double Facing,bool Formed,double ReloadLeft,int? TargetId,int LastShots,int? MeleeTargetId=null,Vec2 Centre=default,double Width=23,double Depth=3,string? CrossingId=null,int OnCrossing=0,bool ClosedFace=false,double Cohesion=100,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool MarchLineReady=false,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool Aiming=false);
public sealed record EnvironmentUnitState(string Status,string Crossing,bool Waiting,bool Compact,string Road,bool Observed,IReadOnlyList<Vec2> Waypoints);
public sealed record RegimentIntel(CommanderIdentity Commander,AutonomyMode Autonomy,bool PlayerOrder,string Intention,double NextDecision,int? AiTarget,double ThreatRatio,double TargetScore,string Effects,bool AiEnabled,int Decisions,int TargetChanges,int FormationChanges,string Assignment="",double FriendlySupport=0,double EnemySupport=0,string PositionReason="",string ArmyPlan="",string ArmyRole="",string MountedIntent="",Vec2? ArmyGoal=null);
public sealed record RegimentAbilities(int Guns,string BatteryState,bool Limbered,double LimberLeft,double SetupLeft,bool HoldFire,double ReloadSeconds,string Ability,double Drill,double Aimed,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] ArtilleryAmmunition Ammunition=ArtilleryAmmunition.Automatic);
public sealed record RegimentDynamics(MoraleState State,bool Withdrawn,bool Effective,double SafeTime,string Reason,CavalryState CavalryState,
    int? CavalryTargetId,int? PursuitId,double Momentum,double LastMomentum,double ChargeCooldown,bool ChargeReady,int ChargeSequence,int ImpactedSequence,
    string ChargeResult,bool MoraleEnabled,bool CavalryEnabled,bool MeleeCapable,double ChargeDistance,int? LastImpactTargetId,bool InfantryCharging=false,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] CavalryGait? Gait=null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] double? ChargeReach=null);
