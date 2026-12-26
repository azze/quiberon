namespace Quiberon.Simulation;

// The cap is the regiment's pace before acceleration, individual steering and local crossing limits.
public readonly record struct MarchPace(double BaseSpeed, double AdjustedCap, double FormationFactor,
    double FatigueFactor, double WoodlandFactor, double FriendlyContact);
public readonly record struct MarchSoldierSnapshot(Vec2 Position, double Facing, bool Yielding = false, int Identity = 0, CompanyPost Post = CompanyPost.Private);
public sealed record MarchDestinationSnapshot(Vec2 Position, double Facing, IReadOnlyList<Vec2> Slots)
{
    internal double[]? CompanyTurns { get; init; }
}

/// <summary>Live formation movement with shared routes and individual obstacle detours.</summary>
internal sealed partial class FlexibleMarch
{
    internal const int MaximumTrialSoldiers = 240;
    internal const double BuildingClearance = .55;
    internal const double SoldierSpacing = .72;
    internal static int AgentCount(Regiment unit) => unit.Archetype.Category == UnitCategory.Artillery
        ? Math.Max(1, unit.AvailableGuns) : unit.Strength;
    internal double AgentRadius => unit.Archetype.Category == UnitCategory.Artillery ? 1.2 :
        unit.Archetype.Category == UnitCategory.Cavalry ? .65 : .28;
    private const double AboutFaceTolerance = Math.PI / 18;
    private static readonly double[] SidestepAngles = [.35, -.35, .7, -.7, 1.15, -1.15];
    private const double CellSize = 2;
    private readonly Regiment unit;
    private readonly TerrainMap terrain;
    private readonly Rules rules;
    private readonly SharedMarchSpace? sharedSpace;
    private readonly BattleSimulation? battle;
    private Soldier[] soldiers;
    private Soldier[] marchOrder;
    private readonly Dictionary<(int X, int Y), Soldier> nearby = new();
    private readonly MarchNavigationGraph navigationGraph;
    private Order? planned;
    private Formation plannedFormation;
    private bool replan;
    private Vec2? destination;
    private double facing;
    private bool blocked;
    private bool triedAlternateRoute;
    private bool followingFormation;
    private bool turnIntoAttack;
    private bool formed = true;
    private double bestRemainingDistance;
    private double stalledSeconds;
    public MarchDestinationSnapshot? Destination { get; private set; }

    private sealed class Soldier(int id, Vec2 position, double facing, bool mounted)
    {
        public readonly int Identity = id;
        public readonly bool Rider = mounted;
        public double ChargeStride;
        public double Spacing => Rider ? 1.35 : .59;
        public int Id = id;
        public int Company;
        public Soldier? NextMeleeNeighbor, MeleeOpponent;
        public int OpponentRegiment = -1, LastFightStep = -100, NextSearch;
        public bool AtMeleeFront, RecoverMeleeFacing;
        public Vec2 MeleeOrigin, MeleeAxis, AssaultGoal;
        public Vec2 DefenceOffset, RideOffset;
        public int DefenceSide;
        public int ExchangeTick = -1, BlockedFightTick = -1;
        // Observation only. Store IDs, never a reference keeping a fallen opponent alive.
        public int ExchangeRegiment, ExchangeIdentity, ExchangeRank;
        public FighterAttack? LastAttack;
        public DuelOdds ExchangeOdds;
        public int ExchangeDue;
        public int TurnHeldTick = -1;
        public string? LastObstacle;
        public int LastFightContact = -100, FightStarted, CasualtyTick = -1;
        public double OpeningFacing;
        public AttackSlots Incoming;
        public int ClaimTick = -1, ClaimCount;
        public bool Supporting;
        public Vec2 Position = position;
        public Vec2 Start;
        public Vec2 SharedStart = position, LastStride;
        public Vec2 Rest = position, Displacement, Interval;
        public int StuckTicks, GhostTicks;
        public Vec2 PreviousPosition = position;
        public double Facing = facing;
        public Vec2[] Path = [];
        public int Next;
        public Soldier? NextInCell;
        public bool Moved;
        public int YieldTicks;
        public bool ReturningToPost;
        public double Remaining;
        public bool SlotClaimed;

    }

    public FlexibleMarch(Regiment unit, TerrainMap terrain, Rules rules, SharedMarchSpace? sharedSpace = null, BattleSimulation? battle = null)
    {
        this.unit = unit;
        this.terrain = terrain;
        this.rules = rules;
        this.sharedSpace = sharedSpace;
        this.battle = battle;
        plannedFormation = unit.Formation;
        if (unit.Archetype.RifleDetachment)
            posts = AssignPosts(unit.Strength, CompanyPost.Bugler, 1);
        else if (unit.UsesCompanies && ScenarioDefinition.IsCompanyInfantry(unit.Archetype))
        {
            var musician = unit.Archetype.Tags?.Contains("grenadier") == true
                ? CompanyPost.Fifer : CompanyPost.Drummer;
            posts = AssignPosts(unit.Strength, musician);
        }
        soldiers = Slots(unit.Position, unit.Facing).Select((p, id) =>
        {
            int company=CompanyOf(id,AgentCount(unit));
            double heading=unit.UsesCompanies ? CompanyHeading(company,unit.Facing) : unit.Facing;
            return new Soldier(id,p,heading,Mounted) { Company=company };
        }).ToArray();
        marchOrder = soldiers.ToArray();
        if (unit.Archetype.Category == UnitCategory.Artillery)
            crewIdentities = [.. Enumerable.Range(0, unit.Strength)];
        navigationGraph = sharedSpace?.NavigationGraph(terrain.Environment, rules, unit.Archetype.Category, AgentRadius)
            ?? new MarchNavigationGraph(terrain.Environment, rules, unit.Archetype.Category, AgentRadius);
        Plan();
    }

    public MarchSoldierSnapshot[] Snapshot() =>
        soldiers.Select(s => new MarchSoldierSnapshot(s.Position, s.Facing, s.YieldTicks > 0, s.Identity, Post(s.Id))).ToArray();

    internal void UpdateStrength()
    {
        if (crewIdentities is { } crew && crew.Count > unit.Strength)
        {
            crew.RemoveRange(unit.Strength, crew.Count - unit.Strength);
            crewSnapshot = null;
        }
        int count = AgentCount(unit);
        if (count >= soldiers.Length || count <= 0) return;
        // Keep surviving positions and paths, including soldiers already on a crossing.
        // Sample evenly across the previous ranks so losses do not erase a whole flank.
        var survivors = new Soldier[count];
        for (int i = 0; i < survivors.Length; i++)
        {
            var soldier = soldiers[(int)((i + .5) * soldiers.Length / survivors.Length)];
            soldier.Id = i;
            survivors[i] = soldier;
        }
        SetSurvivors(survivors);
    }

    internal int IdentityAt(int index) => soldiers[index].Identity;

    internal bool RemoveSoldier(int identity, Span<double> victims=default)
    {
        int index = Array.FindIndex(soldiers, s => s.Identity == identity);
        if (index < 0) return false;
        if (!victims.IsEmpty && unit.Companies != null) victims[soldiers[index].Company]++;
        var survivors = new Soldier[soldiers.Length - 1];
        Array.Copy(soldiers, 0, survivors, 0, index);
        Array.Copy(soldiers, index + 1, survivors, index, survivors.Length - index);
        for (int i = index; i < survivors.Length; i++) survivors[i].Id = i;
        SetSurvivors(survivors);
        return true;
    }

    private void SetSurvivors(Soldier[] survivors)
    {
        crewSnapshot = null;
        meleeGridTick = -1;
        soldiers = survivors;
        RefreshCompanies();
        marchOrder = soldiers.ToArray();
        if (Destination is { } preview)
            Destination = preview with { Slots = Array.AsReadOnly(soldiers.Select(s => s.Rest).ToArray()) };
    }

    private double? firingHeading;
    private bool dressingAtHalt;
    internal bool ReformingToFire =>
        (!blocked && !formed && (firingHeading.HasValue || dressingAtHalt)) ||
        (unit.Archetype.Category == UnitCategory.Infantry && plannedFormation != unit.Formation);

    private bool MarchFormationIntact(Vec2 goal)
    {
        var translation = unit.Position - goal;
        foreach (var soldier in soldiers)
        {
            double heading = unit.UsesCompanies ? DressHeading(soldier.Company, facing) : facing;
            if ((soldier.Position - soldier.Rest - translation).LengthSquared > .35 * .35 ||
                Math.Abs(Vec2.AngleDelta(soldier.Facing, heading)) >= Math.PI / 36)
                return false;
        }
        return true;
    }

    internal static Vec2 RoutExit(Regiment u, Vec2 direction, Rules rules)
    {
        double heading = Math.Atan2(direction.Y, direction.X);
        var footprint = new OrientedRect(u.Position, heading, u.Width, u.Depth);
        double x = footprint.Extent(new(1,0)) + .05;
        double y = footprint.Extent(new(0,1)) + .05;
        double alongX = Math.Abs(direction.X) < 1e-8 ? double.PositiveInfinity
            : ((direction.X > 0 ? rules.Width-x : x) - u.Position.X) / direction.X;
        double alongY = Math.Abs(direction.Y) < 1e-8 ? double.PositiveInfinity
            : ((direction.Y > 0 ? rules.Height-y : y) - u.Position.Y) / direction.Y;
        var edge = u.Position + direction * Math.Max(0, Math.Min(alongX, alongY));
        return new(Math.Clamp(edge.X, x, rules.Width-x), Math.Clamp(edge.Y, y, rules.Height-y));
    }

    private Vec2? approachGoal;
    private int? retryFiringPost;
    internal bool ClosingToFire => approachGoal.HasValue && destination.HasValue && !blocked && !formed &&
        planned==unit.Order && (destination.Value-unit.Position).LengthSquared>1;
    private MoraleState plannedMorale;
    public void BeginSharedTick(double? aim = null, Vec2? approach = null)
    {
        foreach (var soldier in soldiers)
        {
            soldier.LastStride=soldier.Position-soldier.SharedStart;
            soldier.SharedStart = soldier.Position;
            soldier.LastObstacle=null;
        }
        // Battery marchers are guns. Riders steer towards the crew, whose
        // positions must stay fixed for all movement queries in this tick.
        if (crewIdentities != null)
            foreach (var gunner in Fighters)
            {
                gunner.LastStride=gunner.Position-gunner.SharedStart;
                gunner.SharedStart=gunner.Position;
            }
        // Losing the end files can move the flank without moving the enemy
        // centre far enough to trigger the usual approach refresh.
        if (flankPlan is { } flank && assault == null && approach.HasValue &&
            battle?.Unit(flank.Target) is { Active: true } enemy &&
            (enemy.Strength != flank.Defenders || unit.Strength != flank.Attackers))
            replan = true;
        if (approach is { } goal && (approachGoal is null || (goal-approachGoal.Value).LengthSquared > 25))
        {
            approachGoal = goal;
            replan = true;
        }
        else if (approach is null && approachGoal.HasValue)
        {
            approachGoal = null;
            replan = true;
        }
        if (retryFiringPost is { } retryAt && battle?.Tick>=retryAt) replan=true;
        bool haltToFire = aim.HasValue && approachGoal is null && unit.Archetype.Category == UnitCategory.Infantry;
        bool formationChanged = plannedFormation != unit.Formation;
        // A dressed line can shoot within its arc without reshuffling the ranks.
        if (haltToFire && formed && inFormation && !formationChanged && aim is { } bearing &&
            Math.Abs(Vec2.AngleDelta(unit.Facing, bearing)) <= rules.FiringHalfArc)
            aim = unit.Facing;
        if (haltToFire && aim is { } stopHeading && !formationChanged &&
            followingFormation && destination is { } marchGoal &&
            Math.Abs(Vec2.AngleDelta(facing, stopHeading)) < Math.PI / 36 && MarchFormationIntact(marchGoal))
        {
            // The formation is already dressed around its current centre.
            // Freeze its translated slots instead of running a second march.
            inFormation = formed = true;
            replan = true;
        }
        if (!aim.HasValue && firingHeading.HasValue)
        {
            firingHeading = null;
            replan = true;
        }
        else if (aim is { } heading && (!firingHeading.HasValue || formed || blocked) &&
                 (Math.Abs(Vec2.AngleDelta(firingHeading ?? unit.Facing, heading)) >= Math.PI / 36 ||
                  haltToFire && !firingHeading.HasValue && (!inFormation || formationChanged)))
        {
            firingHeading = heading;
            replan = true;
        }
        if (reformAfterAssault)
        {
            bool finishHere = unit.Order.Kind is OrderKind.Hold or OrderKind.Charge ||
                Mounted && unit.Order.Kind is OrderKind.Attack or OrderKind.Pursue or OrderKind.Advance;
            if (!unit.CompanyLine || !unit.Effective || !finishHere || firingHeading.HasValue)
                reformAfterAssault=false;
            else if (!FollowingFugitives && approachGoal == null && !unit.Companies!.Any(c=>c.MeleeTargetId.HasValue))
                replan=true;
        }
        if (replan && aim.HasValue && firingHeading.HasValue) firingHeading = aim;
        if (unit.TransitionLeft == 0 && (replan || planned != unit.Order || plannedFormation != unit.Formation || plannedMorale != unit.State)) Plan();

    }

    public bool WouldEnter(OrientedRect before, OrientedRect after)
    {
        double reach = after.Radius + SoldierSpacing;
        if ((after.Position - unit.Position).LengthSquared > Math.Pow(reach + SharedExtent, 2)) return false;
        foreach (var soldier in soldiers)
            if ((soldier.Position - after.Position).LengthSquared <= reach * reach &&
                OrientedRect.Segment(soldier.Position, soldier.Position, after, SoldierSpacing) is not null &&
                OrientedRect.Segment(soldier.Position, soldier.Position, before, SoldierSpacing) is null)
                return true;
        return false;
    }

    internal Bounds2 SweptBounds { get; private set; }
    internal Bounds2 NextStepBounds { get; private set; }
    private double SharedExtent { get; set; }

    public void UpdateSharedExtent()
    {
        crewSnapshot = null;
        double radiusSquared = 0;
        double x0 = double.PositiveInfinity, x1 = double.NegativeInfinity;
        double y0 = x0, y1 = x1;
        foreach (var soldier in soldiers)
        {
            var p = soldier.Position;
            var q = soldier.SharedStart;
            radiusSquared = Math.Max(radiusSquared, (p - unit.Position).LengthSquared);
            x0 = Math.Min(x0, Math.Min(p.X, q.X)); x1 = Math.Max(x1, Math.Max(p.X, q.X));
            y0 = Math.Min(y0, Math.Min(p.Y, q.Y)); y1 = Math.Max(y1, Math.Max(p.Y, q.Y));
        }
        SweptBounds = new(x0, y0, x1, y1);
        // Leave the equipment sweep alone, but include the actual crew in
        // the search bounds. Rear files can stand several metres behind a gun.
        if (BatteryCrew() is { } crew)
            foreach (var gunner in crew)
            {
                var p = gunner.Position;
                x0 = Math.Min(x0, p.X); x1 = Math.Max(x1, p.X);
                y0 = Math.Min(y0, p.Y); y1 = Math.Max(y1, p.Y);
            }
        // All trial foot speeds, including column/road bonuses, fit this conservative tick bound.
        double pad = SoldierSpacing + Math.Max(2, unit.Archetype.Speed * Rules.Dt * 4);
        NextStepBounds = new(x0 - pad, y0 - pad, x1 + pad, y1 + pad);
        SharedExtent = Math.Sqrt(radiusSquared);
        RefreshCompanies();
    }

    internal void RegroupHere()
    {
        reformAfterAssault = unit.CompanyLine;
        replan = true;
    }

    public void Replan()
    {
        replan = true;
        if (unit.Companies is { } companies)
            foreach (var c in companies) c.AimTicks = 0;
    }

    private double friendlyContact;
    private double baseSpeed, adjustedCap, formationFactor = 1, fatigueFactor = 1;
    private bool waitingForPassage, onCrossing;

    internal void SetFriendlyContacts(int contacts) =>
        friendlyContact = Count == 0 ? 0 : (double)contacts / Count;

    internal MarchPace Pace => new(baseSpeed, adjustedCap, formationFactor, fatigueFactor,
        TerrainMap.WoodlandFactor(unit, unit.ForestCover), friendlyContact);

    private string FlowState()
    {
        if (waitingForPassage && unit.Speed <= .01) return "waiting for passage";
        if (onCrossing) return "crossing obstacle";
        if (unit.InfantryCharging || unit.CavalryState == CavalryState.Charging) return "charging";
        if (friendlyContact > 0) return "moving through friendly troops";
        if (followingFormation && unit.FormedAdvance) return "advancing in formation";
        return "marching";
    }

    public string State => unit.TransitionLeft > 0 ? "changing formation" :
        !Mounted && FollowingFugitives ? "pursuing" :
        blocked ? "blocked" : ReformingToFire ? (dressingAtHalt && firingHeading is null ? "reforming" : "reforming to fire") :
        destination is null ? "holding" : formed ? "arrived" :
        phase switch
        {
            Phase.Pivot => "about turn",
            Phase.Align => "settling",
            Phase.Flow => FlowState(),
            Phase.Detour => unit.Speed <= .01 ? "waiting" : "flexible march",
            _ => "walking to slots"
        };

    private Vec2[] Slots(Vec2 anchor, double heading, Formation? travel = null)
    {
        if (unit.UsesCompanies && travel is null) return CompanySlots(anchor, heading);
        double width = travel.HasValue ? Formations.Get(travel.Value).Width : unit.Width;
        double depth = travel.HasValue ? Formations.Get(travel.Value).Depth : unit.Depth;
        int count = AgentCount(unit);
        var side = Vec2.Direction(heading + Math.PI / 2);
        if (unit.Archetype.RifleDetachment && travel is null && unit.Formation != Formation.Skirmish)
        {
            var slots = new Vec2[count];
            var direction = Vec2.Direction(heading);
            if (unit.Formation == Formation.Line)
                DressLine(0, Enumerable.Range(0,count).ToArray(), slots, anchor, direction, side);
            else
            {
                int ranks = (count + 2) / 3;
                for (int i = 0; i < count; i++)
                {
                    int rank = i / 3;
                    int files = Math.Min(3, count - rank*3);
                    slots[i] = anchor + direction*((ranks-1)*.5-rank)*RankSpacing
                        + side*(i%3-(files-1)*.5)*FileSpacing;
                }
            }
            return slots;
        }
        if (unit.Archetype.Category == UnitCategory.Artillery)
            return Enumerable.Range(0, count)
                .Select(i => anchor + side * (((i + .5) / count - .5) * width * .88)).ToArray();
        int columns = Math.Clamp((int)Math.Round(Math.Sqrt(count * width / depth)), 1, count);
        int rows = (count + columns - 1) / columns;
        if (count % 2 != 0 && rows % 2 == 0) rows++;
        bool loose = unit.Archetype.Category == UnitCategory.Infantry && (travel ?? unit.Formation) == Formation.Skirmish;
        int extra = count % rows;
        var forward = Vec2.Direction(heading);
        var offsets = new Vec2[count];
        int index = 0;
        for (int row = 0; row < rows; row++)
        {
            // Balance the extra files across opposite ranks so a half turn has the same world slots.
            int mirroredRank = Math.Min(row, rows - 1 - row);
            bool largerRank = mirroredRank < extra / 2 || (extra % 2 != 0 && row == rows / 2);
            int inRank = count / rows + (largerRank ? 1 : 0);
            // Stagger opposite ranks in opposite directions, leaving room at either edge.
            double stagger = loose ? Math.Sign(rows - 1 - 2 * row) * (mirroredRank % 2 == 0 ? .30 : -.30) : 0;
            for (int col = 0; col < inRank; col++)
            {
                double rankOffset = (.5 - (row + .5) / rows) * depth * .8;
                double fileOffset = ((col + .5 + stagger) / inRank - .5) * width * .88;
                offsets[index++] = forward * rankOffset + side * fileOffset;
            }
        }
        if (loose)
        {
            // A local stream reproduces the same slots on every preview and redirect.
            // Opposite offsets preserve the formation centre and in-place about turns.
            var layout = new SimulationRandom(unit.Id);
            for (int i = 0; i < count / 2; i++)
            {
                double lateral = (layout.NextDouble() - .5) * .68 * width * .88 / columns;
                double longitudinal = (layout.NextDouble() - .5) * .70 * depth * .8 / rows;
                var scatter = side * lateral + forward * longitudinal;
                offsets[i] += scatter;
                offsets[count - 1 - i] -= scatter;
            }
        }
        var centre = offsets.Aggregate(Vec2.Zero, (sum, p) => sum + p) / count;
        return offsets.Select(p => anchor + (p - centre)).ToArray();
    }

    private bool Inside(Vec2 p, double margin = BuildingClearance) =>
        p.X >= margin && p.X <= rules.Width - margin && p.Y >= margin && p.Y <= rules.Height - margin;

    private bool Clear(Vec2 from, Vec2 to) => navigationGraph.Clear(from, to);

    public MarchDestinationSnapshot? Preview(Vec2 target, double? heading)
    {
        if (!target.Finite || heading is { } angle && !double.IsFinite(angle)) return null;
        var targetFacing = heading ?? ((unit.AdvanceInFormation || unit.AdvanceByFire) && unit.Effective || (target - unit.Position).Length < .01
            ? unit.Facing : Vec2.AngleTo(unit.Position, target));
        return Fit(target, targetFacing);
    }

    private MarchDestinationSnapshot? Fit(Vec2 point, double heading)
    {
        if (!Fits(point, heading)) return SplitLine(point, heading);
        return new(point, heading, Array.AsReadOnly(Slots(point, heading)));
    }

    private bool Fits(Vec2 point, double heading)
    {
        var footprint = new OrientedRect(point, heading, unit.Width, unit.Depth);
        for (int i = 0; i < 4; i++)
            if (!Inside(footprint.Corner(i), 0)) return false;
        return terrain.Environment.Passable(footprint, unit.Archetype.Category);
    }

    internal MarchDestinationSnapshot? PreviewMove(Vec2 point, double? heading)
    {
        var exact = Preview(point, heading);
        if (exact != null || battle == null || !Inside(point, 0) || !point.Finite ||
            heading is { } angle && !double.IsFinite(angle) || terrain.Environment.InWater(point)) return exact;
        return NearbyFit(point, heading ?? (unit.AdvanceInFormation || unit.AdvanceByFire ? unit.Facing : Vec2.AngleTo(unit.Position, point)));
    }

    // Test the footprint before allocating any soldier slots. Search in a stable
    // order, preferring the near side of the obstruction at each distance.
    private MarchDestinationSnapshot? NearbyFit(Vec2 centre, double heading, Vec2? contact = null, Regiment? enemy = null, int minimumRadius = 0)
    {
        bool project = enemy!=null && battle!.Combat.CompanyAttack(unit);
        // Prefer a margin, but allow a legal post closer to the range limit
        // when a building or water blocks the ideal line.
        double range = enemy == null || project ? unit.FiringRange : battle!.Combat.EngagementRange(unit);
        int living = project ? unit.Companies!.Count(c=>c.Strength>0) : 0;
        int bestCount=0, budget=16;
        Vec2 bestPoint=default;
        double bestAngle=0;
        var approach = (centre - unit.Position).LengthSquared < .01 ? heading : Vec2.AngleTo(unit.Position, centre);
        for (int radius = minimumRadius; radius <= 32; radius += 2)
        for (int i = 0; i < (radius == 0 ? 1 : 16); i++)
        {
            var point = centre - Vec2.Direction(approach + i * Math.PI / 8) * radius;
            if (contact is { } location && (location - point).LengthSquared > range * range) continue;
            var angle = contact is { } aim ? Vec2.AngleTo(point, aim) : heading;
            if (!Fits(point, angle) || !terrain.Environment.FootpathWaterClear(centre, point,
                unit.Archetype.Category, AgentRadius, crossings: false)) continue;
            if (contact is { } mark)
            {
                if (centre == unit.Position && !Clear(centre, point)) continue;
                if (enemy == null)
                {
                    // A building cut sight. Only the last observed point is known.
                    if (!battle!.Visibility.Query(point, mark).Visible) continue;
                }
                else if (project)
                {
                    if (OrientedRect.Touching(new(point, angle, unit.Width, unit.Depth), enemy.Rect, 2)) continue;
                    int count=battle!.Combat.FiringCompaniesAt(unit,enemy,point,angle,LinePitch);
                    if (count>bestCount) (bestCount,bestPoint,bestAngle)=(count,point,angle);
                    // Bound expensive lane checks after finding a usable post.
                    if (bestCount==living || bestCount>0 && --budget==0)
                        return new(bestPoint,bestAngle,Array.AsReadOnly(Slots(bestPoint,bestAngle)));
                    continue;
                }
                else if (OrientedRect.Touching(new(point, angle, unit.Width, unit.Depth), enemy.Rect, 2) ||
                    !battle!.Combat.SightFrom(unit, enemy, point).Visible ||
                    battle.Combat.FiringBlocker(unit, enemy, point) != null) continue;
            }
            return new(point, angle, Array.AsReadOnly(Slots(point, angle)));
        }
        return bestCount==0 ? null : new(bestPoint,bestAngle,Array.AsReadOnly(Slots(bestPoint,bestAngle)));
    }

    private MarchDestinationSnapshot? FiringPosition(Vec2 target, bool turning, Vec2? retryFrom = null)
    {
        if (battle == null || unit.Archetype.Category != UnitCategory.Infantry || unit.FiringRange <= 0 ||
            unit.Order.Kind is not (OrderKind.Attack or OrderKind.Advance or OrderKind.FireAt)) return null;

        var enemy = unit.TargetId is { } id && unit.SightState != "building" ? battle.Unit(id) : null;
        var known = enemy?.Position ?? (unit.SightState == "building" ? unit.LastSeenTargetPosition : null);
        if (known is not { } mark || !turning && retryFrom == null && target != mark) return null;
        var delta = mark - unit.Position;
        var range = battle.Combat.EngagementRange(unit);
        var centre = turning || delta.Length <= range ? unit.Position :
            mark - delta.Normalized * (battle.Combat.CompanyAttack(unit) ? range : Math.Min(range * .97, unit.FiringRange * .85));
        return NearbyFit(retryFrom ?? centre, Vec2.AngleTo(centre, mark), mark, enemy, retryFrom == null ? 0 : 4);
    }

    private Vec2[]? FindPath(Vec2 start, Vec2 goal) => navigationGraph.FindPath(start, goal);

    private string? RequiredCrossing { get; set; }

    private void PlanEscapeAlternative()
    {
        if (unit.State != MoraleState.Routing || unit.RoutHeading is not { } direction) return;
        var heading = Math.Atan2(direction.Y, direction.X);
        ReadOnlySpan<double> offsets = [Math.PI / 4, -Math.PI / 4, Math.PI / 2, -Math.PI / 2];
        foreach (double offset in offsets)
        {
            unit.RoutHeading = Vec2.Direction(heading + offset);
            approachGoal = RoutExit(unit, unit.RoutHeading.Value, rules);
            Plan(allowEscapeAlternative: false);
            if (!blocked) return;
        }
        unit.RoutHeading = direction;
        approachGoal = RoutExit(unit, direction, rules);
    }

    private void RetryBlockedRoute()
    {
        if (triedAlternateRoute || battle == null || !unit.Effective || unit.Order.ViaCrossing != null ||
            destination is not { } goal || terrain.Environment.InWater(goal)) return;
        triedAlternateRoute = true;
        var alternate = FiringPosition(goal, firingHeading.HasValue, goal);
        if (alternate == null && unit.Order.Kind is OrderKind.Move or OrderKind.Disengage or OrderKind.Defend)
            alternate = NearbyFit(goal, facing, minimumRadius: 4);
        if (alternate != null) Plan(retry: alternate);
    }

    private void Plan(bool allowEscapeAlternative = true, MarchDestinationSnapshot? retry = null)
    {
        wrapping = false;
        flankPlan = null;
        triedAlternateRoute = retry != null;
        if (sharedSpace?.Profile is { } profile)
        {
            profile.FlexiblePlans++;
            if (planned != unit.Order) profile.FlexibleChangedOrderPlans++;
        }
        // A morale-only replan must not move a holding defender's post.
        bool keepPosts = unit.Archetype.Category!=UnitCategory.Artillery &&
            unit.Effective && planned == unit.Order && unit.Order.Kind is OrderKind.Hold or OrderKind.Defend &&
            plannedFormation == unit.Formation && destination == null;
        foreach (var s in soldiers)
        {
            if (!keepPosts) s.Rest = s.Position;
            s.ReturningToPost = false;
            s.StuckTicks = s.GhostTicks = 0;
            s.Interval = s.Displacement = Vec2.Zero;
        }
        bool formationChanged = plannedFormation != unit.Formation;
        inFormation &= !formationChanged;
        plannedFormation = unit.Formation;
        planned = unit.Order;
        replan = false;
        plannedMorale = unit.State;
        destination = unit.State is MoraleState.Routing or MoraleState.Rallying
            ? approachGoal : approachGoal ?? (unit.Order.Kind switch
            {
                OrderKind.Move => unit.SettledPost ?? unit.Order.Destination,
                OrderKind.AboutTurn => unit.Position,
                _ => firingHeading.HasValue ? unit.Position : null
            });
        // A halt in mid-march must rebuild the perimeter even when no
        // visible enemy prompts an aim order. Keep a halt on a bridge legal.
        bool closeSquare = unit.CompanySquare && !formed && unit.Effective && unit.Order.Kind == OrderKind.Hold &&
            terrain.Environment.Passable(unit.Rect,unit.Archetype.Category,crossings:false);
        bool closeLine = reformAfterAssault && !FollowingFugitives && destination == null &&
            !unit.Companies!.Any(c=>c.MeleeTargetId.HasValue);
        if (closeLine) reformAfterAssault=false;
        dressingAtHalt = (formationChanged || closeSquare || closeLine) && unit.Archetype.Category == UnitCategory.Infantry && destination is null;
        if (destination is null && (formationChanged || closeSquare || closeLine)) destination = unit.Position;
        blocked = false;
        retryFiringPost = null;
        followingFormation = false;
        turnIntoAttack = false;
        Destination = null;
        stalledSeconds = 0;
        foreach (var soldier in soldiers) soldier.YieldTicks = 0;
        companyLanes = [];
        crossingRoute = null;
        crossingDirection = 0;
        if (destination is not { } target)
        {
            unit.Navigation.Status = "Holding current soldier positions";
            return;
        }
        if (unit.Effective && unit.Order.Kind == OrderKind.AboutTurn && (!unit.UsesCompanies || terrain.Environment.CrossingAt(unit.Position)!=null))
        {
            facing = Vec2.AngleDelta(0, unit.Facing + Math.PI);
            Destination = PreviewAboutFace();
            formed = false;
            BeginPivot();
            return;
        }
        double? arrival = unit.State == MoraleState.Routing && unit.RoutHeading is { } escape
            ? Math.Atan2(escape.Y, escape.X)
            : unit.Order.Kind == OrderKind.AboutTurn ? unit.Facing + Math.PI
            : closeLine ? unit.Order.Facing ?? unit.Facing
            : unit.SettlingFacing ?? firingHeading ?? (approachGoal.HasValue && target != unit.Order.Destination ? null : unit.Order.Facing);
        // Keep ranks preserves the facing on a ground move. An attack needs
        // a line facing the enemy, or an oblique approach can never charge.
        turnIntoAttack = Mounted && unit.AdvanceInFormation && unit.Effective &&
            unit.Order.Kind is OrderKind.Attack or OrderKind.Charge or OrderKind.Advance &&
            battle?.Unit(unit.CavalryTargetId ?? -1) is { Active:true } enemy &&
            (target-enemy.Position).LengthSquared <= 25;
        if (turnIntoAttack && (target-unit.Position).LengthSquared > 1)
            arrival = Vec2.AngleTo(unit.Position,target);
        bool aiming = firingHeading.HasValue && approachGoal == null;
        // On an approach, try a firing line short of the contact before
        // testing whether the attacker could fit over the enemy itself.
        var firingPosition = retry == null && !aiming && approachGoal.HasValue && unit.Effective &&
            (battle?.Combat.CompanyAttack(unit)==true || terrain.Environment.HasMovementObstacles || (target - unit.Position).Length <= unit.FiringRange)
            ? FiringPosition(target, false) : null;
        if (firingPosition==null && retry==null && !aiming && approachGoal.HasValue &&
            unit.Effective && battle?.Combat.CompanyAttack(unit)==true &&
            unit.TargetId is { } id && battle.Unit(id)?.Position==target)
        {
            // A screened target is not a movement destination. A moving screen
            // can clear the lane even when the target itself hasn't moved.
            Block("No clear company firing position nearby");
            retryFiringPost=battle.Tick+20;
            return;
        }
        bool canAdjust = unit.Effective && !aiming && unit.Order.Kind is
            OrderKind.Move or OrderKind.Advance or OrderKind.Attack or OrderKind.Defend or OrderKind.Disengage or OrderKind.Skirmish;
        var preview = retry ?? firingPosition ?? AssaultFront(target) ?? (canAdjust ? PreviewMove(target, arrival) : Preview(target, arrival));
        if (preview == null && aiming && unit.Effective)
            preview = firingPosition = FiringPosition(target, true);
        if (preview == null)
        {
            Block(aiming ? "No room to face target or form a firing line" : "Destination has no room to reform");
            if (allowEscapeAlternative) PlanEscapeAlternative();
            return;
        }

        bool adjusted = target != preview.Position;
        destination = target = preview.Position;
        companyTurns = preview.CompanyTurns;
        facing = preview.Facing;
        Destination = preview;
        formed = false;
        double turn = Math.Abs(Vec2.AngleDelta(unit.Facing, facing));
        pivotOnArrival = !unit.UsesCompanies && !firingHeading.HasValue && inFormation && turn >= Math.PI - AboutFaceTolerance;
        bool straightMarch = inFormation && turn < 1e-8;
        var slots = unit.UsesCompanies || unit.Archetype.Category == UnitCategory.Artillery ||
            (unit.Archetype.RifleDetachment && unit.Formation == Formation.Line)
            ? preview.Slots.ToArray() : straightMarch && sharedSpace is null ? soldiers.Select(s => target + (s.Position - unit.Position)).ToArray()
            : AssignFinalSlots(preview.Slots, target);
        inFormation = straightMarch;
        if (sharedSpace is not null)
        {
            PlanSharedMarch(target, slots);
            if (!blocked && battle!=null) battle.Navigation.Plans++;
            if (!blocked && unit.Effective && unit.Order.Kind==OrderKind.Move &&
                plannedMorale == MoraleState.Steady && !unit.UsesCompanies && unit.AboutTurnTicks==0 &&
                unit.Archetype.Category!=UnitCategory.Artillery && (target-unit.Position).LengthSquared>25)
            {
                double wheel=Math.Abs(Vec2.AngleDelta(unit.Facing,Vec2.AngleTo(unit.Position,target)));
                double step=unit.Archetype.TurnRate*Formations.Get(unit.Formation).Turn*Rules.Dt;
                if (wheel > (Math.PI + MovementSystem.AboutTurnDuration(unit)*step)*.5)
                {
                    unit.AboutTurnTicks=MovementSystem.AboutTurnDuration(unit);
                    pivotHeading=Vec2.AngleDelta(0,unit.Facing+Math.PI);
                    pivotOnArrival=false;
                }
            }
            if (adjusted && !blocked)
                unit.Navigation.Status = firingPosition != null
                    ? "Moving to a clear firing position" : "Forming near the requested destination";
            if (blocked && allowEscapeAlternative) PlanEscapeAlternative();
            if (blocked) RetryBlockedRoute();
            return;
        }
        if (TryPlanDirect(slots)) return;
        PlanLocalPaths(slots);
    }

    private void PlanLocalPaths(Vec2[] slots)
    {
        phase = Phase.Detour;
        inFormation = false;
        for (int i = 0; i < soldiers.Length; i++)
        {
            var soldier = soldiers[i];
            if (FindPath(soldier.Position, slots[i]) is not { } path)
            {
                Block("No clear path for the full detachment");
                return;
            }
            soldier.Path = path;
            soldier.Next = 0;
            soldier.SlotClaimed = false;
        }
        bestRemainingDistance = RemainingDistance();
        unit.Navigation.Status = "Taking local paths to the ordered slots";
    }

    private Vec2[] AssignFinalSlots(IReadOnlyList<Vec2> slots, Vec2 target)
    {
        if (sharedSpace?.Profile is not { } profile) return MatchSlots(slots,target);
        long stamp = System.Diagnostics.Stopwatch.GetTimestamp();
        var result = MatchSlots(slots,target);
        profile.FlexibleSlotAssignmentMilliseconds += System.Diagnostics.Stopwatch.GetElapsedTime(stamp).TotalMilliseconds;
        return result;
    }

    private Vec2[] MatchSlots(IReadOnlyList<Vec2> slots, Vec2 target)
    {
        int count = soldiers.Length;
        bool sameSlots = true;
        for (int i = 0; i < count && sameSlots; i++)
            sameSlots = ((soldiers[i].Position - unit.Position) - (slots[i] - target)).LengthSquared < 1e-12;
        if (sameSlots) return slots.ToArray();
        var costs = new double[count, count];
        for (int soldier = 0; soldier < count; soldier++)
        for (int slot = 0; slot < count; slot++)
        {
            var difference = (soldiers[soldier].Position - unit.Position) - (slots[slot] - target);
            costs[soldier, slot] = difference.LengthSquared;
        }

        // Hungarian assignment minimizes squared travel distance. Exchanging two soldiers
        // with crossing straight paths lowers this cost, so the optimum favours uncrossed slots.
        // Index zero is the temporary unassigned slot used to grow each augmenting path.
        var owner = new int[count + 1];
        var predecessor = new int[count + 1];
        var soldierCost = new double[count + 1];
        var slotCost = new double[count + 1];
        var minimum = new double[count + 1];
        var visited = new bool[count + 1];
        for (int soldier = 1; soldier <= count; soldier++)
        {
            owner[0] = soldier;
            Array.Fill(minimum, double.PositiveInfinity);
            Array.Clear(visited);
            int current = 0;
            do
            {
                visited[current] = true;
                int candidate = owner[current];
                int next = 0;
                double adjustment = double.PositiveInfinity;
                for (int slot = 1; slot <= count; slot++)
                {
                    if (visited[slot]) continue;
                    double cost = costs[candidate - 1, slot - 1] - soldierCost[candidate] - slotCost[slot];
                    if (cost < minimum[slot])
                    {
                        minimum[slot] = cost;
                        predecessor[slot] = current;
                    }
                    if (minimum[slot] >= adjustment) continue;
                    adjustment = minimum[slot];
                    next = slot;
                }
                for (int slot = 0; slot <= count; slot++)
                {
                    if (visited[slot])
                    {
                        soldierCost[owner[slot]] += adjustment;
                        slotCost[slot] -= adjustment;
                    }
                    else minimum[slot] -= adjustment;
                }
                current = next;
            } while (owner[current] != 0);

            while (current != 0)
            {
                int previous = predecessor[current];
                owner[current] = owner[previous];
                current = previous;
            }
        }
        var result = new Vec2[count];
        for (int slot = 1; slot <= count; slot++) result[owner[slot] - 1] = slots[slot - 1];
        return result;
    }

    private void Block(string reason)
    {
        foreach (var s in soldiers) s.Rest = s.Position;
        blocked = true;
        Destination = null;
        unit.Navigation.Status = reason;
    }

    private static (int X, int Y) Cell(Vec2 point) =>
        ((int)Math.Floor(point.X / CellSize), (int)Math.Floor(point.Y / CellSize));

    private Soldier? FindBlocker(Soldier soldier, Vec2 position, double stride)
    {
        // All buckets contain the tick's starting positions; a soldier can move by at most one stride.
        double margin = SoldierSpacing + stride;
        var min = Cell(new(Math.Min(position.X, soldier.Position.X) - margin, Math.Min(position.Y, soldier.Position.Y) - margin));
        var max = Cell(new(Math.Max(position.X, soldier.Position.X) + margin, Math.Max(position.Y, soldier.Position.Y) + margin));
        Soldier? blocker = null;
        double nearest = SoldierSpacing * SoldierSpacing;
        for (int y = min.Y; y <= max.Y; y++)
        for (int x = min.X; x <= max.X; x++)
        {
            for (var other = nearby.GetValueOrDefault((x, y)); other is not null; other = other.NextInCell)
            {
                if (other == soldier) continue;
                var start = soldier.Position - other.PreviousPosition;
                var change = (position - other.Position) - start;
                double gap = DistanceToSegmentSquared(Vec2.Zero, start, change);
                if (gap >= nearest) continue;
                nearest = gap;
                blocker = other;
            }
        }
        return blocker;
    }

    private static double DistanceToSegmentSquared(Vec2 point, Vec2 start, Vec2 segment)
    {
        double length = segment.LengthSquared;
        double fraction = length > 1e-16 ? Math.Clamp((point - start).Dot(segment) / length, 0, 1) : 0;
        return (point - start - segment * fraction).LengthSquared;
    }

    private void TakeStep(Soldier soldier, Vec2 next)
    {
        double remaining = soldier.Next == soldier.Path.Length - 1
            ? (soldier.Path[^1] - soldier.Position).Length : double.PositiveInfinity;
        if (followingFormation && unit.FormedAdvance)
            TurnSoldier(soldier, unit.UsesCompanies ? CompanyHeading(soldier.Company, facing) : facing);
        else
            FaceWhileWalking(soldier, next, remaining);
        soldier.Position = next;
        soldier.Moved = true;
    }

    private bool TryStep(Soldier soldier, Vec2 next, double stride)
    {
        if ((next - soldier.Position).LengthSquared < 1e-16 ||
            !Clear(soldier.Position, next) ||
            FindBlocker(soldier, next, stride) is not null) return false;
        TakeStep(soldier, next);
        return true;
    }

    private bool Yield(Soldier blocker, Soldier requester, Vec2 heading, double stride)
    {
        if (blocker.Moved || stride < .001) return false;
        var side = new Vec2(-heading.Y, heading.X);
        var lookAhead = heading * (SoldierSpacing * 2);
        var origin = blocker.Position;
        var goal = blocker.Path[Math.Min(blocker.Next, blocker.Path.Length - 1)];
        var best = origin;
        double clearance = DistanceToSegmentSquared(origin, requester.Position, lookAhead);
        Span<Vec2> directions = [side, side * -1, (side + heading).Normalized, (heading - side).Normalized];
        foreach (var direction in directions)
        {
            var candidate = origin + direction * stride;
            double gap = DistanceToSegmentSquared(candidate, requester.Position, lookAhead);
            if (gap <= clearance + .005 || !Clear(origin, candidate) || !Clear(candidate, goal) ||
                FindBlocker(blocker, candidate, stride) is not null) continue;
            best = candidate;
            clearance = gap;
        }
        if (best == origin) return false;
        TakeStep(blocker, best);
        blocker.Next = Math.Min(blocker.Next, blocker.Path.Length - 1);
        blocker.YieldTicks = 5;
        return true;
    }

    private void MoveSoldier(Soldier soldier, double stride)
    {
        if (soldier.Moved || soldier.YieldTicks > 0) return;
        if (soldier.Next == soldier.Path.Length)
        {
            if (!pivotOnArrival) TurnSoldier(soldier, facing);
            return;
        }
        ReserveArrivalSlot(soldier);
        Vec2 waypoint = soldier.Path[soldier.Next];
        var offset = waypoint - soldier.Position;
        double distance = offset.Length;
        if (distance <= stride && (distance < 1e-8 || TryStep(soldier, waypoint, stride)))
        {
            soldier.Next++;
            return;
        }
        // A shared corner need only be passed, so a clear onward link can release the queue.
        if (soldier.Next + 1 < soldier.Path.Length && distance < 4 && Clear(soldier.Position, soldier.Path[soldier.Next + 1]))
        {
            soldier.Next++;
            return;
        }
        var heading = Vec2.AngleTo(soldier.Position, waypoint);
        double length = Math.Min(stride, distance);
        var forward = Vec2.Direction(heading);
        var next = soldier.Position + forward * length;
        if (distance > stride && TryStep(soldier, next, stride)) return;
        if (Clear(soldier.Position, next) && FindBlocker(soldier, next, stride) is { } blocker &&
            Yield(blocker, soldier, forward, stride) && TryStep(soldier, next, stride))
        {
            if (distance <= stride) soldier.Next++;
            return;
        }
        foreach (double angle in SidestepAngles)
        {
            var sidestep = soldier.Position + Vec2.Direction(heading + angle) * length;
            if (Clear(sidestep, waypoint) && TryStep(soldier, sidestep, stride)) return;
        }
    }

    private void ReserveArrivalSlot(Soldier soldier)
    {
        if (soldier.SlotClaimed || soldier.Next != soldier.Path.Length - 1 || soldier.Remaining > 6) return;
        soldier.SlotClaimed = true;
        var goal = soldier.Path[^1];
        var entry = (goal - soldier.Position).Normalized;
        if (entry.LengthSquared == 0) return;

        // Let the first soldier entering a file take a deeper free slot, so the file stays open.
        // Only exchange with someone approaching the same file from behind.
        Soldier? deeper = null;
        double depth = .8;
        foreach (var other in soldiers)
        {
            if (other.SlotClaimed || other.Moved || other.Remaining < soldier.Remaining + 3) continue;
            var delta = other.Path[^1] - goal;
            double along = delta.Dot(entry);
            if (along <= depth || Math.Abs(Vec2.Cross(entry, delta)) > SoldierSpacing * .65 ||
                (other.Position - soldier.Position).Dot(entry) > 0 ||
                !Clear(soldier.Position, other.Path[^1])) continue;
            depth = along;
            deeper = other;
        }
        if (deeper is null || FindPath(deeper.Position, goal) is not { } redirected) return;
        soldier.Path[^1] = deeper.Path[^1];
        deeper.Path = redirected;
        deeper.Next = 0;
        deeper.Remaining = 0;
        var from = deeper.Position;
        foreach (var waypoint in redirected)
        {
            deeper.Remaining += (waypoint - from).Length;
            from = waypoint;
        }
    }

    private void Recover()
    {
        if (!unit.Effective || unit.Companies != null || unit.LastExchangeTick==battle?.Tick-1 || unit.CombatState==CombatState.Melee) return;
        double rate = unit.Speed < .1 ? rules.CohesionRestRecovery : rules.CohesionMoveRecovery;
        unit.Cohesion = Math.Min(100, unit.Cohesion + Rules.Dt * rate *
            Math.Min(1.5, unit.Archetype.Recovery * CommanderSystem.Recovery(unit)));
    }

    private double RemainingDistance()
    {
        double remaining = 0;
        foreach (var soldier in soldiers)
        {
            double distance = 0;
            var from = soldier.Position;
            for (int i = soldier.Next; i < soldier.Path.Length; i++)
            {
                distance += (soldier.Path[i] - from).Length;
                from = soldier.Path[i];
            }
            soldier.Remaining = distance;
            remaining += distance;
        }
        return remaining;
    }

    private void IndexSoldiers()
    {
        nearby.Clear();
        foreach (var soldier in soldiers)
        {
            soldier.PreviousPosition = soldier.Position;
            soldier.Moved = false;
            if (soldier.YieldTicks > 0) soldier.YieldTicks--;
            var cell = Cell(soldier.Position);
            soldier.NextInCell = nearby.GetValueOrDefault(cell);
            nearby[cell] = soldier;
        }
    }

    public void Step(double? rushSpeed = null, double turnMultiplier = 1, double? acceleration = null)
    {
        if (sharedSpace==null)
            foreach (var s in soldiers) s.SharedStart=s.Position;
        waitingForPassage = onCrossing = false;
        baseSpeed = adjustedCap = 0;
        formationFactor = fatigueFactor = 1;
        double previousSpeed = unit.Speed;
        unit.Speed = 0;
        unit.Velocity = Vec2.Zero;
        unit.TerrainLoss = 0;
        if (unit.TransitionLeft > 0)
        {
            var stationary = terrain.MovementEffect(unit, Vec2.Zero);
            unit.ForestCover = stationary.Forest;
            unit.GroundSlope = stationary.Slope;
            unit.TerrainSpeed = stationary.Speed;
            MovementSystem.AdvanceFormationTransition(unit);
            return;
        }
        if (replan || planned != unit.Order || plannedFormation != unit.Formation) Plan();
        if (unit.Archetype.Category == UnitCategory.Artillery &&
            !MovementSystem.AdvanceBatteryTransit(unit, terrain,
                !blocked && !formed && !firingHeading.HasValue && phase is not (Phase.Pivot or Phase.Align) && destination.HasValue))
            return;
        if (unit.AboutTurnTicks > 0 && phase != Phase.Pivot)
        {
            foreach (var s in soldiers) TurnSoldier(s, pivotHeading, Math.PI / MovementSystem.AboutTurnDuration(unit));
            if (--unit.AboutTurnTicks == 0) unit.Facing=pivotHeading;
            return;
        }
        // A scatter of pursuers has no formation to wheel or dress. Keep
        // company ground costs, fatigue and collision checks in the shared step.
        if (!Mounted && pursuitEnemy is { } runners)
        {
            Destination=null;
            inFormation=formed=false;
            unit.Navigation.Status="Pursuing fleeing soldiers";
            var heading=runners.unit.RoutHeading ?? (pursuitCentre-unit.Position).Normalized;
            var ground=terrain.MovementEffect(unit,heading);
            unit.TerrainSpeed=ground.Speed;
            unit.ForestCover=ground.Forest;
            unit.GroundSlope=ground.Slope;
            baseSpeed=unit.Archetype.Speed;
            fatigueFactor=1-unit.Fatigue*.003;
            adjustedCap=baseSpeed*ground.Speed*fatigueFactor;
            StepSharedMarch(adjustedCap*Rules.Dt,ground.LossPerMetre,null,previousSpeed);
            return;
        }
        if (blocked || destination is not { } target || formed)
        {
            if (!terrain.Empty)
            {
                var stationary = terrain.MovementEffect(unit, Vec2.Zero);
                unit.ForestCover = stationary.Forest;
                unit.GroundSlope = stationary.Slope;
                unit.TerrainSpeed = stationary.Speed;
            }
            var start=unit.Position;
            if (FollowingFugitives)
            {
                baseSpeed=rushSpeed ?? unit.Archetype.Speed*Formations.Get(unit.Formation).Speed;
                fatigueFactor=1-unit.Fatigue*.003;
                adjustedCap=baseSpeed*unit.TerrainSpeed*fatigueFactor;
            }
            if (sharedSpace is not null) RestoreRestSlots();
            if (FollowingFugitives)
            {
                unit.Velocity=(unit.Position-start)/Rules.Dt;
                unit.Speed=unit.Velocity.Value.Length;
                if (unit.Speed>.001)
                    ApplyMarchCost(unit.Speed*Rules.Dt,terrain.MovementEffect(unit,unit.Velocity.Value.Normalized).LossPerMetre,0);
            }
            else if (formed) Recover();
            return;
        }

        var before = unit.Position;
        if (phase == Phase.Pivot)
        {
            StepPivot();
            return;
        }
        var direction = (target - before).Normalized;
        var effect = terrain.MovementEffect(unit, direction, applyCrossing: !unit.UsesCompanies || !HasCrossing);
        unit.TerrainSpeed = effect.Speed;
        unit.ForestCover = effect.Forest;
        unit.GroundSlope = effect.Slope;
        if ((!followingFormation || turnIntoAttack) && (approachGoal.HasValue || !unit.UsesCompanies && !firingHeading.HasValue || unit.Archetype.Category != UnitCategory.Infantry && !firingHeading.HasValue) &&
            (target-before).LengthSquared > 1)
        {
            // The local fighting front can move past its approach point.
            // Keep the battalion facing the assault instead of wheeling back.
            double desired = !Mounted && unit.CompanyLine && unit.Order.Kind == OrderKind.Charge && unit.Effective
                ? facing : Vec2.AngleTo(before, target);
            double turn = Vec2.AngleDelta(unit.Facing, desired);
            double limit = unit.Archetype.TurnRate * Rules.Dt * turnMultiplier;
            unit.Facing += Math.Clamp(turn, -limit, limit);
        }
        baseSpeed = rushSpeed ?? (unit.Archetype.Speed * Formations.Get(unit.Formation).Speed);
        fatigueFactor = 1 - unit.Fatigue * .003;
        if (unit.FormedAdvance) formationFactor = unit.FireMarch ? .45 : Regiment.FormedAdvanceSpeed;
        adjustedCap = baseSpeed * effect.Speed * fatigueFactor * formationFactor;
        double speed = adjustedCap;
        // The previous measured speed already includes terrain and fatigue.
        bool riderAcceleration = phase == Phase.Flow && Mounted && unit.CavalryState == CavalryState.Charging;
        if (acceleration is { } gain && !riderAcceleration) speed = Math.Min(speed, previousSpeed + gain * Rules.Dt);
        double stride = speed * Rules.Dt;
        if (phase == Phase.Direct)
        {
            StepDirect(target, stride, effect.LossPerMetre);
            return;
        }
        if (phase == Phase.Align)
        {
            StepAlign();
            return;
        }
        if (phase == Phase.Flow)
        {
            StepSharedMarch(stride, effect.LossPerMetre, riderAcceleration ? acceleration : null, previousSpeed);
            return;
        }
        IndexSoldiers();
        Array.Sort(marchOrder, static (a, b) =>
        {
            int closer = a.Remaining.CompareTo(b.Remaining);
            return closer != 0 ? closer : a.Id.CompareTo(b.Id);
        });
        foreach (var soldier in marchOrder)
        {
            MoveSoldier(soldier, stride);
        }

        unit.Position = soldiers.Aggregate(Vec2.Zero, (sum, soldier) => sum + soldier.Position) / soldiers.Length;
        unit.Velocity = (unit.Position - before) / Rules.Dt;
        unit.Speed = unit.Velocity.Value.Length;
        bool atSlots = soldiers.All(s => s.Next == s.Path.Length);
        if (atSlots)
        {
            unit.Position = target;
            ReachFinalSlots();
            return;
        }

        double travel = (unit.Position - before).Length;
        // Measure the detachment's shape relative to its assembly slots.
        double drift = 0;
        foreach (var soldier in soldiers)
        {
            double offset = ((soldier.Position - unit.Position) - (soldier.Path[^1] - target)).Length;
            drift += offset;
        }
        inFormation = false;
        double meanDrift = drift / soldiers.Length;
        double disorder = Math.Clamp((meanDrift - 4) / 10, 0, 1);
        ApplyMarchCost(travel, effect.LossPerMetre, disorder);

        double remaining = RemainingDistance();
        if (remaining < bestRemainingDistance - .5)
        {
            bestRemainingDistance = remaining;
            stalledSeconds = 0;
        }
        else if ((stalledSeconds += Rules.Dt) >= 12)
        {
            Block("Soldiers could not clear their paths; issue a new move order");
        }
    }
}
