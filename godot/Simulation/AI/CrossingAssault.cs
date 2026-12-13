namespace Quiberon.Simulation;

public sealed record CrossingAssaultRoute(string Crossing, Vec2 Assembly, Vec2 Landing);
public sealed record CrossingAssaultDefinition(int Army, string ObjectiveId, int[] Units, CrossingAssaultRoute[] Routes);

public sealed partial class TacticalAi
{
    private sealed record AssaultRoute(CrossingGeometry Geometry, Vec2 Assembly, Vec2 Landing, Vec2 Forward)
    {
        public string Id => Geometry.Definition.Id;
        public double Progress(Vec2 point) => (point - Geometry.Definition.Position).Dot(Forward);
        public bool Landed(Regiment unit) => Progress(unit.Position) >= Progress(Landing) - 18;
        public bool Across(Regiment unit) => Progress(unit.Position) > Geometry.Definition.Length / 2 + unit.Rect.Radius;
    }

    private sealed class CrossingPlan
    {
        public required ObjectiveDefinition Objective { get; init; }
        public required int Army { get; init; }
        public required Regiment[] Members { get; init; }
        public required AssaultRoute[] Routes { get; init; }
        public AssaultRoute? Route;
        public readonly Dictionary<int, AssaultRoute> Committed = new();
        public readonly HashSet<int> OnApproach = new();
        public readonly Dictionary<string, double> RetryAt = new(StringComparer.Ordinal);
        public double ReviewAt, BestProgressAt, BestProgress;
    }

    private CrossingPlan? crossingPlan;

    internal void SetCrossingAssault(CrossingAssaultDefinition definition, ObjectiveDefinition objective)
    {
        var units = definition.Units;
        if (objective.Type is not ("delay" or "hold" or "capture") || units.Length == 0 ||
            units.Distinct().Count() != units.Length || definition.Routes.Length == 0 ||
            definition.Routes.Select(r => r.Crossing).Distinct().Count() != definition.Routes.Length ||
            units.Any(id => battle.Unit(id) is not { } u || u.Army != definition.Army || u.NonCombatant ||
                u.Archetype.Category == UnitCategory.Artillery))
            throw new ArgumentException("Invalid crossing assault group.");

        var environment = battle.Terrain.Environment;
        var routes = definition.Routes.Select(r =>
        {
            var c = environment.Crossings.SingleOrDefault(c => c.Definition.Id == r.Crossing) ??
                throw new ArgumentException("Crossing assault references an unknown crossing.");
            var forward = (r.Landing - c.Definition.Position).Dot(c.Direction) >= 0 ? c.Direction : c.Direction * -1;
            bool InBounds(Vec2 p) => p.Finite && p.X > 0 && p.X < battle.Rules.Width && p.Y > 0 && p.Y < battle.Rules.Height;
            var route = new AssaultRoute(c, r.Assembly, r.Landing, forward);
            if (!InBounds(r.Assembly) || !InBounds(r.Landing) || route.Progress(r.Assembly) >= -c.Definition.Length / 2 ||
                route.Progress(r.Landing) <= c.Definition.Length / 2)
                throw new ArgumentException("Crossing assault assembly and landing must be on opposite approaches.");
            return route;
        }).OrderBy(r => r.Id, StringComparer.Ordinal).ToArray();
        if (routes.Any(r => r.Geometry.Definition.RiverId != routes[0].Geometry.Definition.RiverId ||
            r.Forward.Dot(routes[0].Forward) <= 0))
            throw new ArgumentException("Crossing assault routes must lead across the same river in the same general direction.");
        crossingPlan = new() { Objective = objective, Army = definition.Army,
            Members = units.Order().Select(id => battle.Unit(id)!).ToArray(), Routes = routes };
    }

    internal bool UsesMissionPlan(Regiment unit) => Autonomous(unit) &&
        (crossingPlan?.Members.Contains(unit) == true ||
            unit.Archetype.Category == UnitCategory.Artillery && assignments.Count > 0 && Assignment(unit)?.Kind == "bombard");

    private bool CrossingFit(Regiment unit, AssaultRoute route) => CrossingNavigation.Fits(unit,route.Geometry) ||
        unit.Archetype.LightDetachment && battle.UsesSharedMarch(unit.Id) &&
        route.Geometry.Permits(unit.Archetype.Category) && route.Geometry.Definition.Width > FlexibleMarch.SoldierSpacing;

    private void ReviewCrossing(CrossingPlan plan)
    {
        plan.ReviewAt = battle.Time + 5;
        var members = plan.Members.Where(u => u.Effective && Autonomous(u)).ToArray();
        if (members.Length == 0) return;
        var environment = battle.Terrain.Environment;
        var observers = battle.Units.Where(u => u.Army == plan.Army && u.Effective && !u.NonCombatant).ToArray();
        var contacts = battle.Units.Where(e => e.Army != plan.Army && e.Effective && !e.NonCombatant &&
            (plan.Routes.Any(r => (e.Position-r.Landing).LengthSquared <= 180*180) ||
                (e.Position-plan.Objective.Position).LengthSquared <= plan.Objective.Radius*plan.Objective.Radius) &&
            observers.Any(u => battle.Perceives(u,e))).ToArray();
        double deadline = plan.Objective.Type == "delay" ? plan.Objective.Duration : battle.Mission!.Definition.Timeout;
        bool objectiveContested = contacts.Any(e => (e.Position-plan.Objective.Position).Length <= plan.Objective.Radius);

        foreach (var (id,route) in plan.Committed.ToArray())
        {
            var unit = battle.Unit(id)!;
            if (!unit.Active || !Autonomous(unit) ||
                unit.Effective && route.Landed(unit) ||
                !unit.Effective && environment.Passable(unit.Rect, unit.Archetype.Category, false))
            {
                plan.Committed.Remove(id);
                plan.OnApproach.Remove(id);
            }
        }

        int Threats(AssaultRoute route) => contacts.Count(e => (e.Position-route.Landing).Length <= 160);
        if (plan.Route is { } current)
        {
            // Preserve the course of anyone physically on the crossing when the commander changes plans.
            var wave = members.Where(u => plan.Committed.GetValueOrDefault(u.Id) == current).ToArray();
            bool hasLanded = members.Any(current.Landed);
            double progress = wave.Select(u => current.Progress(u.Position)).DefaultIfEmpty(double.NegativeInfinity).Max();
            if (progress > plan.BestProgress + 12 || hasLanded && !objectiveContested)
            {
                plan.BestProgress = progress;
                plan.BestProgressAt = battle.Time;
            }
            bool waitingForAssembly = double.IsNegativeInfinity(plan.BestProgress);
            bool stalled = !waitingForAssembly && battle.Time-plan.BestProgressAt >= 55;
            bool tooDisordered = wave.Length > 0 && wave.All(u => Vulnerable(u));
            bool canSwitch = Mode(plan.Army)!=ArmyAiMode.Review || plan.Routes.Any(r => r!=current &&
                members.Any(u => CrossingFit(u,r) && !current.Across(u) && deadline-battle.Time >
                    ((u.Position-r.Assembly).Length + (r.Landing-r.Assembly).Length/r.Geometry.Speed +
                     Math.Max(0,(r.Landing-plan.Objective.Position).Length-plan.Objective.Radius))/u.Archetype.Speed+10));
            if (canSwitch && (stalled || tooDisordered && battle.Time-plan.BestProgressAt >= 20))
            {
                plan.RetryAt[current.Id] = battle.Time + 55;
                foreach (var unit in wave)
                    if (current.Progress(unit.Position) < 0 &&
                        environment.Passable(unit.Rect, unit.Archetype.Category, false) &&
                        !OrientedRect.Touching(unit.Rect, current.Geometry.Rect, 0))
                    {
                        plan.Committed.Remove(unit.Id);
                        plan.OnApproach.Remove(unit.Id);
                    }
                plan.Route = null;
            }
        }

        var available = members.Where(u => !plan.Committed.ContainsKey(u.Id) && !plan.Routes.Any(r => r.Across(u))).ToArray();
        if (available.Length == 0) return;
        if (plan.Route is null)
        {
            plan.Route = plan.Routes.Where(r => battle.Time >= plan.RetryAt.GetValueOrDefault(r.Id) &&
                    available.Any(u => CrossingFit(u,r)))
                .OrderBy(r => Threats(r)*70 + (r.Landing-plan.Objective.Position).Length +
                    available.Where(u => CrossingFit(u,r)).Min(u => (u.Position-r.Assembly).Length)*.65 +
                    r.Geometry.Definition.Length/r.Geometry.Speed)
                .ThenBy(r => r.Id, StringComparer.Ordinal).FirstOrDefault();
            plan.BestProgress = double.NegativeInfinity;
            plan.BestProgressAt = battle.Time;
        }
        if (plan.Route is not { } routeToUse) return;
        // Estimate how much simulated time is left for assembly using the group's slowest march speed.
        double travelTime = ((routeToUse.Assembly-routeToUse.Landing).Length / routeToUse.Geometry.Speed +
            (routeToUse.Landing-plan.Objective.Position).Length) / members.Min(u => u.Archetype.Speed);
        bool urgent = deadline-battle.Time < travelTime+50;
        bool supported = members.Any(routeToUse.Landed);
        bool hasInfantry = members.Any(u => u.Archetype.Category == UnitCategory.Infantry);
        var ready = available.Where(u => CrossingFit(u,routeToUse) && u.Cohesion >= (urgent ? 30 : 45) &&
            (u.Position-AssemblySlot(plan,u,routeToUse)).Length <= 55 &&
            (u.Archetype.Category != UnitCategory.Cavalry || supported || !hasInfantry))
            .OrderBy(u => (u.Position-routeToUse.Geometry.Definition.Position).LengthSquared).ThenBy(u => u.Id).ToArray();
        bool clear = !objectiveContested && Threats(routeToUse) == 0 &&
            ready.Any(u => battle.Visibility.Query(u.Position,routeToUse.Landing).Visible);
        int engaged = plan.Committed.Count(p => p.Value == routeToUse);
        // A ready unit can take a clear route immediately. Under contact, check that
        // another regiment is ready before leading the first group through.
        int infantryAvailable = available.Count(u => u.Archetype.Category == UnitCategory.Infantry);
        if (!clear && !urgent && !supported && engaged == 0 &&
            ready.Length < Math.Clamp(infantryAvailable,1,2)) return;
        int slots = Math.Max(0, 3-engaged);
        // Meter the merge on the dry road. Bridge navigation still admits any physically
        // compatible traffic, including several regiments already on the deck.
        if (routeToUse.Geometry.Definition.Kind == CrossingKind.Bridge)
        {
            if (members.Any(u => plan.Committed.GetValueOrDefault(u.Id) == routeToUse &&
                routeToUse.Progress(u.Position) < routeToUse.Progress(routeToUse.Assembly)+55)) return;
            slots = Math.Min(slots,1);
        }
        foreach (var unit in ready.Take(slots))
        {
            if (engaged++ == 0)
            {
                plan.BestProgress = routeToUse.Progress(unit.Position);
                plan.BestProgressAt = battle.Time;
            }
            plan.Committed.Add(unit.Id,routeToUse);
            unit.AiNextDecision = 0;
        }
    }

    private static Vec2 AssemblySlot(CrossingPlan plan, Regiment unit, AssaultRoute route)
    {
        int index = Array.IndexOf(plan.Members,unit);
        return CrossingAssemblySlot(route.Assembly,route.Forward,index);
    }
    internal static Vec2 CrossingAssemblySlot(Vec2 assembly,Vec2 forward,int index) =>
        assembly + new Vec2(-forward.Y,forward.X)*((index%3-1)*40) - forward*(index/3*42);

    private bool ExecuteCrossingAssault(Regiment unit)
    {
        if (crossingPlan is not { } plan || plan.Army != unit.Army || !plan.Members.Contains(unit) ||
            battle.Mission?.Objectives.Any(o => o.Id == plan.Objective.Id && o.Status == "active") != true) return false;
        if (battle.Time >= plan.ReviewAt) ReviewCrossing(plan);
        var committed = plan.Committed.GetValueOrDefault(unit.Id);
        if (committed is null && plan.Routes.Any(r => r.Across(unit)))
        {
            // Far-bank regiments may fight normally. If no local opponent is keeping
            // them busy, use the actual control circle instead of a general army anchor.
            if ((unit.Position-plan.Objective.Position).Length > plan.Objective.Radius*.8 &&
                !battle.Combat.Nearby(unit.Position,130).Any(e => e.Army != unit.Army && e.Effective &&
                    (e.Position-unit.Position).LengthSquared <= 130*130 && battle.Perceives(unit,e)))
            {
                unit.AiArmyPlan = "Advance towards the objective from the far bank";
                var axis = plan.Routes[0].Forward;
                var offset = new Vec2(-axis.Y,axis.X) * ((Array.IndexOf(plan.Members,unit)%3-1)*32);
                var position = Clamp(unit,plan.Objective.Position+offset-axis*30);
                Note(unit,"Move into the objective area",new(OrderKind.Move,position));
                return true;
            }
            return false;
        }

        unit.AiAssignment = "crossing assault " + plan.Objective.Id;
        unit.AiArmyGoal = plan.Objective.Position;
        unit.AiTarget = null;
        if (committed is { } crossing)
        {
            unit.AiArmyPlan = "Advance through " + crossing.Id;
            if (crossing.Geometry.Definition.Kind == CrossingKind.Bridge && unit.Formation == Formation.Line)
                ChooseFormation(unit,Formation.Column);
            bool bridge = crossing.Geometry.Definition.Kind == CrossingKind.Bridge;
            if (!bridge || (unit.Position-crossing.Assembly).Length <= 8) plan.OnApproach.Add(unit.Id);
            bool crossingNow = plan.OnApproach.Contains(unit.Id);
            Vec2 goal = crossingNow ? crossing.Landing : crossing.Assembly;
            Note(unit,"Cross with the committed group",new(OrderKind.Move,goal,ViaCrossing:crossingNow ? crossing.Id : null));
        }
        else if (plan.Route is { } route && CrossingFit(unit,route))
        {
            var slot = AssemblySlot(plan,unit,route);
            if (route.Geometry.Definition.Kind == CrossingKind.Bridge && unit.Formation == Formation.Line)
                ChooseFormation(unit,Formation.Column);
            unit.AiArmyPlan = "Assemble outside " + route.Id;
            Note(unit,"Wait for a route or a supporting regiment",(unit.Position-slot).Length > 9
                ? new(OrderKind.Move,slot) : new(OrderKind.Hold));
        }
        else
        {
            unit.AiArmyPlan = "Review crossing after stalled advance";
            Note(unit,"Hold on this bank",new(OrderKind.Hold));
        }
        return true;
    }

    private void ExecuteBombardment(Regiment unit, TacticalAssignmentDefinition assignment)
    {
        var post = AssignmentSlot(unit,assignment);
        unit.AiArmyGoal = post;
        unit.AiArmyPlan = "Provide artillery support from the assigned bank";
        if ((unit.Position-post).Length > 12)
        {
            unit.AiTarget = null;
            Note(unit,"Move to the battery position",new(OrderKind.Move,post));
            return;
        }

        var focus = battle.Mission?.Definition.Objectives.FirstOrDefault(o => o.Id == assignment.ObjectiveId)?.Position ?? post;
        double range = unit.Archetype.Weapon?.Range ?? 0;
        var target = battle.Combat.Nearby(unit.Position,range)
            .Where(e => e.Army != unit.Army && e.Effective && !e.NonCombatant &&
                (e.Position-unit.Position).LengthSquared <= range*range)
            .OrderBy(e => (e.Position-focus).LengthSquared).ThenBy(e => e.Id)
            .FirstOrDefault(e => battle.Perceives(unit,e) && !UnsafeShot(unit,e));
        if (target is null)
        {
            unit.AiTarget = null;
            Note(unit,"Deploy and wait for a visible target and clear firing lane",
                new(OrderKind.Hold,Facing:Vec2.AngleTo(unit.Position,focus)));
        }
        else
        {
            RecordTarget(unit,target);
            Note(unit,"Bombard a visible regiment from the assigned position",new(OrderKind.FireAt,TargetId:target.Id));
        }
    }
}
