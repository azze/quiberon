namespace Quiberon.Simulation;

public enum MoraleState { Steady, Shaken, Wavering, Routing, Rallying }
public enum CavalryState { Approach, Charging, Melee, Pursuit, Recoil, Reforming }
public enum CavalryGait { Walk, Trot, Gallop }

/// <summary>Authoritative regiment state, including commander identity and transient ability timers. No scene nodes.</summary>
public sealed class Regiment
{
    public bool NonCombatant {get;internal set;}
    public int Id { get; }
    public int Army { get; }
    public string Name { get; }
    public RegimentArchetype Archetype { get; }
    public CommanderIdentity Commander { get; internal set; }
    public bool CommanderAssigned { get; internal set; }
    public bool CommandersEnabled { get; internal set; }
    public AutonomyMode Autonomy { get; internal set; }
    public string AiIntention { get; internal set; }="Manual orders";
    public double AiNextDecision { get; internal set; }
    public int? AiTarget { get; internal set; }
    public MoraleState AiObservedState;
    public double AiPositionUntil, AiCommitAt, AiRetreatUntil, AiNextRetreat, AiReformUntil, AiNextReform, AiTargetUntil, AiAvoidUntil, AiFormationUntil;
    public double? AiMeleeSince;
    public Vec2? AiWaypoint, AiRetreatGoal, AiPursuitOrigin;
    public int? AiAvoidTarget, AiPursuitTarget;
    public Vec2? AiCoverGoal;
    public double AiCoverUntil;
    public bool SkirmishRetreat;
    public double SkirmishUntil;
    public bool PlayerFormationPinned;
    public string AiArmyPlan {get;internal set;}="";
    public string AiArmyRole {get;internal set;}="";
    public string AiMountedIntent {get;internal set;}="";
    public Vec2? AiEscortGoal;
    public Vec2? AiArmyGoal {get;internal set;}
    public double AiMountedCommitUntil;
    public string AiAssignment { get; internal set; } = "";
    public double AiFriendlySupport { get; internal set; }
    public double AiEnemySupport { get; internal set; }
    public Vec2? AiFiringPosition { get; internal set; }
    public double AiFiringCommitUntil, AiFiringEvaluateAt;
    public string AiPositionReason { get; internal set; } = "";
    public double AiThreatRatio { get; internal set; }
    public double AiTargetScore { get; internal set; }
    public int Decisions { get; internal set; }
    public int TargetChanges { get; internal set; }
    public int FormationChanges { get; internal set; }
    internal int RangedLosses { get; set; }
    internal int MeleeLosses { get; set; }
    internal double? FirstRoutTime { get; set; }
    public int DamageInflicted { get; internal set; }
    public int ShotsFired { get; internal set; }
    public double MovingSeconds { get; internal set; }
    public double FiringSeconds { get; internal set; }
    public Vec2 Position { get; set; }
    public double Facing { get; set; }
    public Formation Formation { get; set; }
    public int Strength { get; set; }
    public int MaximumStrength => Archetype.Strength;
    public double Morale { get; set; }
    private double cohesion = 100;
    // Explicit assignments initialise the entire formation. Relative changes
    // must keep the differences between companies, including in Column.
    public double Cohesion
    {
        get
        {
            if (Companies == null) return cohesion;
            double sum = 0;
            int members = 0;
            foreach (var c in Companies)
            {
                sum += c.Strength * c.Cohesion;
                members += c.Strength;
            }
            return members > 0 ? sum / members : Active ? cohesion : 0;
        }
        set
        {
            cohesion = value;
            if (Companies != null)
                foreach (var c in Companies) c.Cohesion = Math.Clamp(value,0,100);
        }
    }

    // Local weights attribute one battalion-sized cost to the actual victims.
    // Four equal companies have a quarter of the battalion's nominal capacity.
    internal void AdjustCohesion(double change, ReadOnlySpan<double> weights = default)
    {
        if (Companies == null)
        {
            cohesion = Math.Clamp(cohesion + change,0,100);
            return;
        }
        if (change == 0) return;
        double total = 0;
        foreach (double weight in weights) total += weight;
        foreach (var c in Companies)
            c.AdjustCohesion(total > 0 ? change * Companies.Length * weights[c.Index] / total : change);
    }

    internal InfantryCompany? FacingCompany(Vec2 source)
    {
        if (!CompanyFronts) return null;
        InfantryCompany? best = null;
        double nearest = double.PositiveInfinity;
        foreach (var c in Companies!)
        {
            if (c.Strength == 0) continue;
            double distance = (source-c.Rect.Position).LengthSquared;
            if (distance >= nearest) continue;
            best = c;
            nearest = distance;
        }
        return best;
    }
    public double Fatigue { get; set; }
    public NavigationState Navigation {get;}=new();
    public bool TransitCompact {get;internal set;}
    public double WeatherReload {get;internal set;}=1;
    internal bool MoraleSupported { get; set; }
    public string RoadId {get;internal set;}="";
    public double CommandShock { get; internal set; } = 1;
    public double CommandRecovery { get; internal set; } = 1;
    public double CommandMovement { get; internal set; } = 1;
    public double CommandManoeuvre { get; internal set; } = 1;
    public double CommandMorale { get; internal set; }
    public bool CommandOutnumbered { get; internal set; }
    public string CommandSupport { get; internal set; } = "";
    public Order Order { get; internal set; } = new();
    public bool PlayerOrder { get; internal set; }
    public double Speed { get; internal set; }
    public Vec2? Velocity { get; set; }
    public int AboutTurnTicks { get; internal set; }
    public double TransitionLeft { get; internal set; }
    public Formation? NextFormation { get; internal set; }
    public bool Withdrawn { get; internal set; }
    public bool Active => Strength > 0 && !Withdrawn;
    public MoraleState State { get; set; }
    public bool Effective => Active && State is not (MoraleState.Routing or MoraleState.Rallying);
    public bool SpecialistsEnabled { get; internal set; }
    public bool ArtilleryEnabled { get; internal set; }
    public bool HoldFire { get; internal set; }
    public ArtilleryAmmunition Ammunition { get; internal set; }
    public bool CanSelectAmmunition => Archetype.Category==UnitCategory.Artillery && Archetype.Weapon?.Id is "round_shot" or "shell";
    public double CanisterRange => CanSelectAmmunition ? Archetype.CanisterRange>0 ? Archetype.CanisterRange : 95 : 0;
    public double FiringRange => Ammunition==ArtilleryAmmunition.Canister ? CanisterRange : Archetype.Weapon?.Range??0;
    internal HashSet<string> ActivatedAbilities = new();
    internal int DisabledGuns { get; set; }
    public int AvailableGuns => Archetype.Category == UnitCategory.Artillery && Active
        ? Math.Min(Archetype.Guns - DisabledGuns, (int)Math.Ceiling(Archetype.Guns * Strength / (double)MaximumStrength))
        : 0;
    public string BatteryState => !Active || AvailableGuns == 0 ? "unavailable" : LimberLeft>0 ? "limbering" : Speed>.1 || Limbered && SetupLeft<=0 ? "travelling" : SetupLeft>0 ? "deploying" : HoldFire ? "hold fire" : ReloadLeft>0 ? "reloading" : "deployed";
    public bool CombatCapable => Archetype.Weapon is not null && (Archetype.Category == UnitCategory.Artillery ? ArtilleryEnabled : Archetype.Id == "infantry" || SpecialistsEnabled);
    public CombatState CombatState { get; internal set; }
    public int? TargetId { get; internal set; }
    public double ReloadLeft { get; internal set; }
    internal RepeatingFire? RepeatingFire { get; set; }
    private int magazineRounds;
    public int MagazineRounds
    {
        get => RepeatingFire is null ? Strength * (Archetype.Weapon?.MagazineCapacity ?? 0) : magazineRounds;
        internal set => magazineRounds = value;
    }
    public int ReloadingRifles { get; internal set; }
    public bool MagazineReloading => MagazineRounds==0 && Archetype.Weapon is { MagazineCapacity: >0 };
    public double FireLaneFactor { get; internal set; } = 1;
    public string SightState { get; internal set; } = "none";
    public double SightTransmission { get; internal set; } = 1;
    public double LastVolleyProbability { get; internal set; }
    public int LastVolleyShots { get; internal set; }
    public VolleyRank? LastVolleyRank { get; internal set; }
    internal VolleyRank NextLineRank { get; set; }
    public Vec2? LastSeenTargetPosition { get; internal set; }
    public double SafeTime { get; set; }
    public Vec2? RoutHeading { get; internal set; }
    internal double RoutNextPlan;
    public int? LastAttackerId { get; internal set; }
    public string StateReason { get; internal set; } = "Standing orders";
    public CavalryState CavalryState { get; internal set; }
    public CavalryGait Gait { get; internal set; } = CavalryGait.Trot;
    internal int HitsToChargeSuccess { get; set; }
    internal double ChargeRunLimit { get; set; }
    public int? CavalryTargetId { get; internal set; }
    public int? PursuitId { get; internal set; }
    public double? PursuitSpeedLimit { get; internal set; }
    public int ChargeSequence { get; internal set; }
    public int ChargeImpactedSequence { get; internal set; } = -1;
    public int ChargeImpactTick { get; internal set; } = -1;
    public int? ChargeImpactTargetId { get; internal set; }
    public bool ChargeReady { get; internal set; } = true;
    public double? ChargeClearSince { get; internal set; }
    public double ChargeCooldown { get; internal set; }
    public double ChargeStarted { get; internal set; }
    public double ChargeDistance { get; internal set; }
    public double ChargeMomentum { get; internal set; }
    public double ChargeLastMomentum { get; internal set; }
    public double ChargeContactAt { get; internal set; } = -1e9;
    public double ChargeMeleeSince { get; internal set; }
    public double CavalryRetreatUntil { get; internal set; }
    public Vec2? RecoilGoal { get; internal set; }
    public string ChargeResult { get; internal set; } = "none";
    public bool InfantryCharging { get; internal set; }
    public int? InfantryChargeTargetId { get; internal set; }
    public double UpgradeStationary { get; internal set; }
    internal Vec2? AmbushPosition;
    internal double LastUpgradeAttack = -1e9;
    internal readonly HashSet<int> PursuitRouts = new();
    public int Charges { get; internal set; }
    public int RoutEvents { get; internal set; }
    public int RallyEvents { get; internal set; }
    public bool AdvanceInFormation { get; internal set; }
    internal bool CanAdvanceInFormation => !NonCombatant && Archetype.Category is UnitCategory.Infantry or UnitCategory.Cavalry;
    public bool AdvanceByFire { get; internal set; }
    internal bool CanAdvanceByFire => CompanyLine && Archetype.Category == UnitCategory.Infantry && CombatCapable;
    internal bool FireMarch => AdvanceByFire && CanAdvanceByFire && Effective && !InfantryCharging &&
        TransitionLeft == 0 && Order.Kind == OrderKind.Move && Order.Destination.HasValue;
    internal bool FormedAdvance => (AdvanceInFormation || FireMarch) && Effective && !InfantryCharging &&
        CavalryState == CavalryState.Approach &&
        Order.Kind is OrderKind.Move or OrderKind.Advance or OrderKind.Attack or OrderKind.Defend;
    internal const double FormedAdvanceSpeed = .65;
    public InfantryCompany[]? Companies { get; internal init; }
    internal int PartCount => CompanyFronts ? Companies!.Length : 1;
    internal OrientedRect Part(int i) => CompanyFronts ? Companies![i].Strength > 0 ? Companies[i].Rect : default : Rect;

    internal bool Touching(Regiment other,double margin=.75)
    {
        if (!CompanyFronts && !other.CompanyFronts) return OrientedRect.Touching(Rect,other.Rect,margin);
        for (int i=0;i<PartCount;i++)
        for (int j=0;j<other.PartCount;j++)
        {
            var a=Part(i); var b=other.Part(j);
            if (a.Width>0 && b.Width>0 && OrientedRect.Touching(a,b,margin)) return true;
        }
        return false;
    }

    internal bool Overlaps(OrientedRect box)
    {
        for(int i=0;i<PartCount;i++)
        {
            var part=Part(i);
            if (part.Width>0 && OrientedRect.Separation(box,part)!=null) return true;
        }
        return false;
    }

    internal double? FirstIntersection(Vec2 start,Vec2 end,double padding=0)
    {
        double? first=null;
        for (int i=0;i<PartCount;i++)
        {
            var part=Part(i);
            if (part.Width>0 && OrientedRect.Segment(start,end,part,padding) is { } hit && (first==null || hit<first))
                first=hit;
        }
        return first;
    }

    internal double OccupiedArea()
    {
        if (!CompanyFronts) return Width * Depth;
        double area = 0;
        foreach (var c in Companies!)
            if (c.Strength > 0) area += c.Rect.Width*c.Rect.Depth;
        return area;
    }

    internal double OverlapArea(Regiment other, Span<double> here = default, Span<double> there = default)
    {
        if (!CompanyFronts && !other.CompanyFronts)
        {
            double radius=Rect.Radius+other.Rect.Radius;
            return (Position-other.Position).LengthSquared<radius*radius ? OrientedRect.IntersectionArea(Rect,other.Rect) : 0;
        }
        double area = 0;
        for (int i=0;i<PartCount;i++)
        {
            var a = Part(i);
            if (a.Width == 0) continue;
            for (int j=0;j<other.PartCount;j++)
            {
                var b = other.Part(j);
                double range = a.Radius+b.Radius;
                if (b.Width>0 && (a.Position-b.Position).LengthSquared < range*range)
                {
                    double overlap = OrientedRect.IntersectionArea(a,b);
                    area += overlap;
                    if (!here.IsEmpty) here[i] += overlap;
                    if (!there.IsEmpty) there[j] += overlap;
                }
            }
        }
        return area;
    }

    // Keep the original file capacity after casualties so a depleted face
    // cannot shrink to restore its square defence.
    internal int SquareFiles => (MaximumStrength + 11) / 12;
    internal double SquareOffset => (SquareFiles + 3) * Formations.InfantryFileSpacing / 2;
    internal bool CompanyLine => Companies != null && Formation == Formation.Line;
    internal bool CompanySquare => Companies != null && Formation == Formation.Square;
    // A broad-phase envelope only. Keep the squadron membership and surviving files for reform.
    internal bool DispersedRiders => Archetype.Category==UnitCategory.Cavalry &&
        (CavalryState is CavalryState.Melee or CavalryState.Pursuit || CombatState==CombatState.Melee ||
         State==MoraleState.Routing);
    internal bool CompanyFronts => Companies != null && Formation is Formation.Line or Formation.Square;

    public bool SquareIntact
    {
        get
        {
            if (!CompanySquare || !Effective || TransitionLeft > 0 || AboutTurnTicks > 0) return false;
            foreach (var face in Companies!)
                if (!face.ClosedFace) return false;
            return true;
        }
    }

    // A closed square has no flank. A breach restores normal directional
    // exposure, but the square cannot brace again until every face closes.
    internal double DefenceAngle(Vec2 source) =>
        SquareIntact ? 0 : Math.Abs(Vec2.AngleDelta(Facing,Vec2.AngleTo(Position,source)));
    internal bool UsesCompanies { get; set; }
    public FormationProfile Footprint(Formation formation) => Archetype.RifleDetachment && formation == Formation.Line
        ? Formations.Get(formation) with { Width = Math.Max(24, Math.Ceiling(MaximumStrength / 2.0) * Formations.InfantryFileSpacing + 1), Depth = 8 }
        : Archetype.RifleDetachment && formation == Formation.Column
        ? Formations.Get(formation) with { Width = 6, Depth = Math.Ceiling(MaximumStrength / 3.0) * Formations.InfantryRankSpacing + 2 }
        : !UsesCompanies ? Formations.Get(formation)
        : Archetype.Category == UnitCategory.Cavalry
            ? Formations.Get(formation) with { Width = formation == Formation.Column ? 8 : Companies != null && MaximumStrength > 96 ? 76 : 74, Depth = formation == Formation.Column ? 82 : 10 }
            : Formations.Battalion(formation);
    public double Width => TransitCompact?12:(UsesCompanies || Archetype.Category == UnitCategory.Infantry) ? Footprint(Formation).Width : Archetype.Category == UnitCategory.Cavalry ? 40 : 28;
    public double Depth => TransitCompact?(Archetype.Category==UnitCategory.Cavalry?60:42):(UsesCompanies || Archetype.Category == UnitCategory.Infantry) ? Footprint(Formation).Depth : 18;
    public double Congestion { get; internal set; }
    public double CongestionSpeed { get; internal set; } = 1;
    public double CongestionLoss { get; internal set; }
    internal double Impedance, Disruption;
    public bool Limbered { get; internal set; }
    public double LimberLeft { get; internal set; }
    public double SetupLeft { get; internal set; }
    internal int LastExchangeTick = -2;
    internal Vec2 LastExchangePoint;
    internal double IsolationPressure;
    internal int ReviewIsolation;
    public bool EnemyContact { get; internal set; }
    public double TerrainSpeed { get; internal set; } = 1;
    public double TerrainLoss { get; internal set; }
    public double ForestCover { get; internal set; }
    public double GroundSlope { get; internal set; }
    internal Vec2? SettledPost;
    internal bool TerrainRouteUsed;
    internal double TerrainRouteLeft;
    public Vec2? SettlingGoal { get; internal set; }
    public double? SettlingFacing { get; internal set; }
    public Vec2? PositionPreference { get; internal set; }
    internal (OrderKind Kind, Vec2? Destination, double? Facing)? PositionKey;
    public double RestTime { get; internal set; }
    public double StationaryOverlap { get; internal set; }
    internal double SettlingRetryAt, SettlingStarted;
    private OrientedRect cachedRect;
    private bool hasRect;
    public OrientedRect Rect
    {
        get
        {
            if (!hasRect || cachedRect.Position != Position || cachedRect.Facing != Facing || cachedRect.Width != Width || cachedRect.Depth != Depth)
            { cachedRect = new(Position, Facing, Width, Depth); hasRect = true; }
            return cachedRect;
        }
    }
    public string MovementState => AboutTurnTicks > 0 ? "about turn" : TransitionLeft > 0 ? "changing formation" : LimberLeft > 0 ? "limbering" : SetupLeft > 0 && Speed < .1 ? "deploying" : EnemyContact ? "enemy contact" : Speed > .1 && (Velocity?.Length ?? 0) > .1 ? "moving" : SettlingGoal is not null && (SettlingGoal.Value - Position).Length > 1 ? "separating" : Order.Destination is { } goal && (goal - Position).Length < 1 && (Order.Facing is null || Math.Abs(Vec2.AngleDelta(Facing, Order.Facing.Value)) < .001) ? "arrived" : "holding";
    public Regiment(int id, int army, string name, RegimentArchetype archetype, Vec2 position, double facing = 0, Formation? formation = null, CommanderIdentity? commander = null)
    {
        Id = id; Army = army; Name = name; Archetype = archetype; Position = position; Facing = facing;
        Formation = formation ?? archetype.DefaultFormation; Strength = archetype.Strength; Morale = archetype.InitialMorale;
        CommanderAssigned=commander is not null;Commander = commander ?? new($"live-{id}", $"Commander {id + 1}");
        if (!archetype.Formations.Contains(Formation)) throw new ArgumentException("Unsupported initial formation");
    }
}
