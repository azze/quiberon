namespace Quiberon.Simulation;

internal sealed partial class FlexibleMarch
{
    internal int Id => unit.Id;
    internal int Army => unit.Army;
    internal bool Marching => phase == Phase.Flow && !formed && !blocked && destination.HasValue;
    internal Vec2 MarchDirection { get; private set; }
    internal int Count => soldiers.Length;
    internal Vec2 PositionAt(int i) => soldiers[i].Position;
    internal bool OpeningIntervals(int i) => soldiers[i].GhostTicks == 0;
    internal double PushLimit => Math.Min(.10, unit.Archetype.Speed * Rules.Dt * .3);

    private void PlanSharedMarch(Vec2 target, Vec2[] slots)
    {
        if (sharedSpace?.Profile is not { } profile)
        {
            BuildSharedRoute(target,slots);
            return;
        }
        long stamp = System.Diagnostics.Stopwatch.GetTimestamp();
        double previousAssignment = profile.FlexibleSlotAssignmentMilliseconds;
        BuildSharedRoute(target,slots);
        profile.FlexibleRouteMilliseconds += System.Diagnostics.Stopwatch.GetElapsedTime(stamp).TotalMilliseconds
            - (profile.FlexibleSlotAssignmentMilliseconds - previousAssignment);
    }

    private void BuildSharedRoute(Vec2 target, Vec2[] slots)
    {
        RequiredCrossing = unit.Effective ? unit.Order.ViaCrossing : null;
        // A named crossing applies to the water leg, including when a mission
        // uses the same crossing preference on dry approach waypoints.
        if (RequiredCrossing is not null && soldiers.All(s => terrain.Environment.FootpathWaterClear(
            s.Position, slots[s.Id], unit.Archetype.Category, AgentRadius, crossings: false)))
            RequiredCrossing = null;
        bool haltToFire = unit.Archetype.Category == UnitCategory.Infantry &&
            target == unit.Position && (firingHeading.HasValue || dressingAtHalt);
        if ((haltToFire || unit.FormedAdvance) && RequiredCrossing is null &&
            TryPlanSharedDirect(target, slots, keepFacing: !haltToFire)) return;
        if (unit.UsesCompanies && TryPlanCompanies(target, slots)) return;
        if (terrain.Environment.Water.Count > 0 && TryPlanCrossing(target, slots)) return;
        if (RequiredCrossing is not null)
        {
            Block("No safe soldier route via the requested crossing");
            return;
        }
        if (unit.Archetype.Category == UnitCategory.Artillery)
        {
            PlanGunTeams(target, slots);
            return;
        }
        var start = unit.Position;
        double distance = (target - start).Length;
        MarchDirection = (target - start).Normalized;
        double heading = Vec2.AngleTo(start, target);
        // Soldiers may be on opposite banks of a pond while their average
        // position is in the water. Start each route at the actual soldier.
        bool centreClear = terrain.Environment.Ponds.Count == 0 || Clear(start, start);
        var field = centreClear && distance >= 4 ? MarchFlowField.Create(start, target, Clear,
            point => sharedSpace!.TrafficCost(unit, point)) : null;
        bool column = !unit.UsesCompanies && centreClear && unit.Archetype.Category == UnitCategory.Infantry && unit.Order.Kind != OrderKind.Charge && distance >= 75 && unit.Archetype.Formations.Contains(Formation.Column);
        var middle = column ? AssignFinalSlots(Slots(start, heading, Formation.Column), start) : null;
        double length = field?.Length ?? distance;
        int stations = centreClear ? Math.Max(1, (int)Math.Ceiling(length / 8)) : 1;
        // Sample the regiment route once. A file whose offset clips a building
        // gets an individual, certified corner path between its reachable stations.
        var centres = new Vec2[stations + 1];
        int segment = 0;
        for (int j = 1; j <= stations; j++)
            centres[j] = field?.Sample(length * j / stations, ref segment) ?? start + (target - start) * ((double)j / stations);
        foreach (var s in soldiers)
        {
            var path = new List<Vec2>();
            var from = s.Position;
            var first = from - start;
            var last = slots[s.Id] - target;
            for (int j = 1; j <= stations; j++)
            {
                double t = (double)j / stations;
                var offset = first * (1 - t) + last * t;
                if (middle is not null)
                {
                    double blend = Math.Clamp(Math.Min(t, 1 - t) * 4, 0, 1);
                    offset = offset * (1 - blend) + (middle[s.Id] - start) * blend;
                }
                var goal = j == stations ? slots[s.Id] : centres[j] + offset;
                if (j != stations && !Clear(goal, goal)) continue;
                if (Clear(from, goal)) path.Add(goal);
                else if (FindPath(from, goal) is { } detour) path.AddRange(detour);
                else if (j != stations) continue;
                else if (stations > 1 && FindPath(s.Position, goal) is { } directDetour)
                {
                    // Offset stations are optional. A soldier redirected near
                    // an obstacle can take a different route to the final slot.
                    path.Clear();
                    path.AddRange(directDetour);
                }
                else { Block("No clear path to the ordered slots"); return; }
                from = goal;
            }
            s.Path = path.ToArray();
            s.Next = 0;
            s.Rest = slots[s.Id];
        }
        phase = Phase.Flow;
        inFormation = false;
        unit.Navigation.Status = column ? "March column, then reform at destination" : "Walking to ordered slots";
    }

    private bool TryPlanSharedDirect(Vec2 target, Vec2[] slots, bool keepFacing)
    {
        var arrival = new OrientedRect(target, facing, unit.Width, unit.Depth);
        if (!terrain.Environment.Swept(unit.Rect, arrival, unit.Archetype.Category, crossings: false))
            return false;
        foreach (var soldier in soldiers)
            if (!Clear(soldier.Position, slots[soldier.Id])) return false;

        foreach (var soldier in soldiers)
        {
            soldier.Rest = slots[soldier.Id];
            soldier.Path = [soldier.Rest];
            soldier.Next = 0;
        }
        followingFormation = keepFacing;
        pivotOnArrival = false;
        MarchDirection = (target - unit.Position).Normalized;
        phase = Phase.Flow;
        inFormation = false;
        unit.Navigation.Status = keepFacing ? "Advancing in formation" : "Dressing ranks to fire";
        return true;
    }

    private bool HardClear(Vec2 from, Vec2 to) => Clear(from, to) && sharedSpace!.Clear(from, to);

    private void StepSharedMarch(double stride, double loss)
    {
        var before = unit.Position;
        bool arrived = true;
        bool dressing = unit.Archetype.Category == UnitCategory.Infantry && ReformingToFire && approachGoal is null;
        bool stalledWhileDressing = false;
        double crossingTravel = 0;
        UpdateCompanyAdmission();
        foreach (var s in soldiers)
        {
            if (s.YieldTicks > 0 && --s.YieldTicks == 0) s.Interval = Vec2.Zero;
            if (s.GhostTicks > 0 && (--s.GhostTicks == 0 || s.YieldTicks == 0)) s.GhostTicks = 0;
            s.Displacement *= s.YieldTicks > 0 ? .98 : .75;
            // Spend the unused part of a stride on the next waypoint too.
            var surface = CurrentCrossing(s.Position);
            double budget = stride * (surface?.Speed ?? 1);
            var startingPosition = s.Position;
            int startingWaypoint = s.Next;
            while (s.Next < s.Path.Length && budget > .00001)
            {
                bool final = s.Next == s.Path.Length - 1;
                var goal = s.Path[s.Next] + (final || crossingRoute is not null ? Vec2.Zero : s.Displacement);
                // Width-aware crossing tracks were certified at plan time.
                // Keep sweeping each attempted step, including after contact.
                if (companyLanes.Length == 0 && !Clear(goal, goal)) goal = s.Path[s.Next];
                var delta = goal - s.Position;
                double length = delta.Length;
                if (length < .00001) { s.Next++; continue; }
                var step = delta * (Math.Min(budget, length) / length);
                var from = s.Position;
                if (!AdmitCompanyStep(s, from + step) || !AdmitCrossingStep(from, from + step)) break;
                if (!HardClear(from, from + step))
                {
                    step = AlignToCrossingFile(from, goal, step.Length) ?? SlideStep(s, step);
                    if (step.LengthSquared < 1e-12 || !AdmitCompanyStep(s, from + step)) break;
                    TakeStep(s, from + step);
                    break;
                }
                TakeStep(s, from + step);
                budget -= step.Length;
                if (length <= step.Length + 1e-8) s.Next++;
                else break;
            }
            if (s.Next == s.Path.Length) RestoreSlot(s, budget);
            if (surface is not null) crossingTravel += (s.Position - startingPosition).Length;
            bool done = s.Next == s.Path.Length && (s.Rest - s.Position).LengthSquared < 1e-10;
            arrived &= done;
            var nextGoal = s.Next < s.Path.Length ? s.Path[s.Next] : s.Rest;
            if (done || s.Next != startingWaypoint || (nextGoal - s.SharedStart).Length -
                (nextGoal - s.Position).Length >= stride * .08) s.StuckTicks = 0;
            else if (++s.StuckTicks == 8) { s.GhostTicks = 16; s.Displacement = Vec2.Zero; }
            else if (s.StuckTicks >= 24 && s.StuckTicks % 24 == 0 && !Clear(s.Position, nextGoal))
            {
                if (crossingRoute is null && FindPath(s.Position, s.Rest) is { } repaired)
                { s.Path = repaired; s.Next = 0; }
                else if (unit.UsesCompanies && crossingRoute is not null)
                {
                    // Rejoin a later point on the same lane after local
                    // steering has displaced a soldier near the bank.
                    for (int j = s.Next + 1; j < s.Path.Length; j++)
                        if (Clear(s.Position, s.Path[j]))
                        { s.Next = j; break; }
                }
            }
            if (dressing && s.StuckTicks * Rules.Dt >= 12) stalledWhileDressing = true;
        }
        UpdateCentre();
        unit.Velocity = (unit.Position - before) / Rules.Dt;
        unit.Speed = unit.Velocity.Value.Length;
        if (unit.Speed > .001) ApplyMarchCost(unit.Speed * Rules.Dt, loss, 0);
        double crossingLoss = crossingTravel / soldiers.Length * (crossingRoute?.Definition.CohesionPerMetre ?? 0);
        unit.Cohesion = Math.Max(0, unit.Cohesion - crossingLoss);
        if (arrived) ReachFinalSlots();
        else if (stalledWhileDressing) Block("Firing formation blocked; holding current positions");
    }

    private void RestoreSlot(Soldier s, double stride)
    {
        var delta = s.Rest - s.Position;
        if (delta.LengthSquared < 1e-16) return;
        var step = delta.Length <= stride ? delta : delta.Normalized * stride;
        if (HardClear(s.Position, s.Position + step)) s.Position += step;
    }

    private void RestoreRestSlots()
    {
        foreach (var s in soldiers)
        {
            if (s.YieldTicks > 0 && --s.YieldTicks == 0) s.Interval = Vec2.Zero;
            if (s.AtMeleeFront)
            {
                s.AtMeleeFront = false;
                continue;
            }
            if (s.RecoverMeleeFacing)
            {
                double heading = unit.UsesCompanies ? CompanyHeading(s.Company, unit.Facing) : unit.Facing;
                double turn = Vec2.AngleDelta(s.Facing, heading);
                s.Facing += Math.Clamp(turn, -.16, .16);
                s.RecoverMeleeFacing = Math.Abs(turn) > .16;
            }
            RestoreSlot(s, s.YieldTicks > 0 ? PushLimit * .15 : PushLimit);
        }
        UpdateCentre();
    }

    private void UpdateCentre()
    {
        var sum = Vec2.Zero;
        foreach (var s in soldiers) sum += s.Position;
        unit.Position = sum / soldiers.Length;
    }

    internal void ApplyPush(int i, Vec2 correction, bool yielding, Vec2 interval)
    {
        var s = soldiers[i];
        if (yielding)
        {
            s.YieldTicks = 7;
            if (s.Interval == Vec2.Zero) s.Interval = interval;
            if (s.GhostTicks == 0 && interval != Vec2.Zero) correction += (s.Interval - s.Displacement) * .32;
        }
        double length = correction.Length;
        if (length < 1e-8) return;
        var step = correction * Math.Min(1, PushLimit / length);
        if (!AdmitCompanyStep(s, s.Position + step) || !AdmitCrossingStep(s.Position, s.Position + step) || !HardClear(s.Position, s.Position + step)) return;
        s.Position += step;
        var offset = s.Displacement + step;
        s.Displacement = offset * Math.Min(1, 1.2 / Math.Max(.001, offset.Length));
    }

    internal void FinishPushes()
    {
        UpdateCentre();
        UpdateSharedExtent();
    }
}
