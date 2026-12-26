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
        if ((haltToFire || unit.FormedAdvance || !Mounted && unit.CompanyLine && unit.Order.Kind == OrderKind.Charge && unit.Effective) && RequiredCrossing is null &&
            TryPlanSharedDirect(target, slots, keepFacing: !haltToFire && unit.FormedAdvance)) return;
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
        unit.Navigation.Status = keepFacing ? "Advancing in formation" :
            unit.Order.Kind == OrderKind.Charge && !ReformingToFire ? "Closing on target" :
            dressingAtHalt ? "Reforming" : "Dressing ranks to fire";
        return true;
    }

    private bool HardClear(Vec2 from, Vec2 to) => Clear(from, to) && sharedSpace!.Clear(from, to);

    // Let companies fall behind on difficult ground. Ease the leaders
    // towards the slowest pace without ever stopping for a blocked file.
    private void CompanyStrides(Span<double> strides, double stride)
    {
        double slowest = double.PositiveInfinity;
        double rear = double.PositiveInfinity;
        var companies = unit.Companies!;
        foreach (var c in companies)
        {
            if (c.Strength == 0) continue;
            slowest = Math.Min(slowest,c.Ground.Speed);
            rear = Math.Min(rear,c.Position.Dot(MarchDirection));
        }
        foreach (var c in companies)
        {
            if (c.Strength == 0) continue;
            double lead = c.Position.Dot(MarchDirection)-rear;
            double ease = FollowingFugitives ? 0 : unit.FormedAdvance ? 1 :
                HasCrossing || unit.Order.Kind == OrderKind.Charge ? 0 : Math.Clamp((lead-6)/6,0,1);
            strides[c.Index] = stride * (c.Ground.Speed+(slowest-c.Ground.Speed)*ease)/unit.TerrainSpeed;
        }
    }

    private int acceleratingSequence = -1;

    private void StepSharedMarch(double stride, double loss, double? riderAcceleration, double previousSpeed)
    {
        var before = unit.Position;
        bool arrived = true;
        bool dressing = unit.Archetype.Category == UnitCategory.Infantry && ReformingToFire && approachGoal is null;
        bool stalledWhileDressing = false;
        double crossingLoss = 0, terrainLoss = 0;
        Span<double> companyCost = stackalloc double[CompanyCount];
        companyCost.Clear();
        bool local = unit.CompanyLine && !terrain.Empty;
        Span<double> strides = stackalloc double[CompanyCount];
        if (local) CompanyStrides(strides,stride);
        bool fireMarch = unit.FireMarch && followingFormation;
        // Ease the whole leading company, never individual files. A delayed wing
        // must not prevent the others reaching their destination.
        Span<double> remaining = stackalloc double[CompanyCount];
        double rear = double.NegativeInfinity;
        if (fireMarch)
        {
            remaining.Clear();
            foreach (var s in soldiers)
                remaining[s.Company] += (s.Rest - s.Position).Dot(MarchDirection);
            foreach (var c in unit.Companies!)
            {
                if (c.Strength == 0) continue;
                remaining[c.Index] /= c.Strength;
                rear = Math.Max(rear, remaining[c.Index]);
            }
        }
        UpdateCompanyAdmission();
        // Stopped files and riders spreading laterally reduce centroid speed.
        // They should not brake every other horse on the following tick.
        bool startRun = riderAcceleration.HasValue && acceleratingSequence != unit.ChargeSequence;
        acceleratingSequence = riderAcceleration.HasValue ? unit.ChargeSequence : -1;
        foreach (var s in MovementOrder())
        {
            if (s.YieldTicks > 0 && --s.YieldTicks == 0) s.Interval = Vec2.Zero;
            if (s.GhostTicks > 0 && (--s.GhostTicks == 0 || s.YieldTicks == 0)) s.GhostTicks = 0;
            s.Displacement *= s.YieldTicks > 0 ? .98 : .75;
            double pace=local ? strides[s.Company] : stride;
            if (FollowingFugitives && SteerPursuit(s,pace) ||
                assaultEnemy != null && SteerAssault(s,pace) ||
                sharedSpace!.ApproachTarget is { } target && CloseApproach(s,target,pace))
            {
                arrived=false;
                if (local)
                {
                    double cost=(s.Position-s.SharedStart).Length*unit.Companies![s.Company].Ground.LossPerMetre;
                    terrainLoss+=cost;
                    companyCost[s.Company]+=cost;
                }
                continue;
            }
            if (unit.CompanyLine && s.AtMeleeFront && unit.Effective && unit.Order.Kind == OrderKind.Charge)
            {
                s.AtMeleeFront = false;
                arrived = false;
                continue;
            }
            // Spend the unused part of a stride on the next waypoint too.
            var surface = RouteFor(s) is { } route && route.Rect.Contains(s.Position) ? route : null;
            if (surface != null) onCrossing = true;
            double budget = pace * (surface?.Speed ?? 1);
            if (riderAcceleration is { } gain)
            {
                double previous = startRun ? previousSpeed * Rules.Dt : s.ChargeStride;
                budget = Math.Min(budget, previous + gain * Rules.Dt * Rules.Dt);
            }
            if (fireMarch)
            {
                var company = unit.Companies![s.Company];
                if (company.AimTicks > 0 && !unit.HoldFire && company.MeleeTargetId == null)
                    budget = 0;
                else if (rear - remaining[s.Company] >= 10)
                    budget *= .25;
            }
            var startingPosition = s.Position;
            int startingWaypoint = s.Next;
            while (s.Next < s.Path.Length && budget > .00001)
            {
                bool final = s.Next == s.Path.Length - 1;
                // The last file waypoint is a guide, not a slot. In slow terrain
                // separation can shift it back and forth between two ranks.
                // Release the file once within the 1.2 m steering allowance,
                // but only with a certified dry route to the actual slot.
                if (unit.CompanyLine && !HasCrossing && s.Next == s.Path.Length - 2 &&
                    (s.Path[s.Next] - s.Position).LengthSquared <= 1.2 * 1.2 &&
                    DryStep(s.Position, s.Rest) && Clear(s.Position, s.Rest))
                {
                    s.Next++;
                    continue;
                }
                var goal = s.Path[s.Next] + (final || HasCrossing ? Vec2.Zero : s.Displacement);
                // Width-aware crossing tracks were certified at plan time.
                // Keep sweeping each attempted step, including after contact.
                if (companyLanes.Length == 0 && !Clear(goal, goal)) goal = s.Path[s.Next];
                var delta = goal - s.Position;
                double length = delta.Length;
                if (length < .00001) { s.Next++; continue; }
                var step = delta * (Math.Min(budget, length) / length);
                var from = s.Position;
                if (!AdmitCompanyStep(s, from + step) || !AdmitCrossingStep(s, from + step))
                {
                    waitingForPassage = true;
                    break;
                }
                if (!HardClear(from, from + step))
                {
                    // A full stride into the defending line would otherwise
                    // send whole ranks sideways and erase impact momentum.
                    step = riderAcceleration.HasValue && !HasCrossing && Clear(from,from + step)
                        ? sharedSpace!.ChargeStep(from,step)
                        : AlignToCrossingFile(s, goal, step.Length) ?? SlideStep(s, step);
                    if (step.LengthSquared < 1e-12 || !AdmitCompanyStep(s, from + step) || !AdmitCrossingStep(s, from + step))
                    {
                        waitingForPassage = true;
                        break;
                    }
                    TakeStep(s, from + step);
                    break;
                }
                TakeStep(s, from + step);
                budget -= step.Length;
                if (length <= step.Length + 1e-8) s.Next++;
                else break;
            }
            if (s.Next == s.Path.Length) RestoreSlot(s, budget);
            if (riderAcceleration.HasValue) s.ChargeStride = (s.Position - startingPosition).Length;
            if (local || surface != null)
            {
                double travelled = (s.Position-startingPosition).Length;
                double ground = local ? travelled*unit.Companies![s.Company].Ground.LossPerMetre : 0;
                double water = travelled*(surface?.Definition.CohesionPerMetre ?? 0);
                terrainLoss += ground;
                crossingLoss += water;
                if (unit.Companies != null) companyCost[s.Company] += ground+water;
            }
            bool done = s.Next == s.Path.Length && (s.Rest - s.Position).LengthSquared < 1e-10;
            // Early arrivals finish facing without waiting for the slowest wing.
            if (done && unit.CompanyFronts) TurnSoldier(s, DressHeading(s.Company,facing));
            arrived &= done;
            var nextGoal = s.Next < s.Path.Length ? s.Path[s.Next] : s.Rest;
            if (done || s.Next != startingWaypoint || (nextGoal - s.SharedStart).Length -
                (nextGoal - s.Position).Length >= stride * .08) s.StuckTicks = 0;
            else if (++s.StuckTicks == 8) { s.GhostTicks = 16; s.Displacement = Vec2.Zero; }
            else if (s.StuckTicks >= 24 && s.StuckTicks % 24 == 0 && !Clear(s.Position, nextGoal))
            {
                if (!HasCrossing && FindPath(s.Position, s.Rest) is { } repaired)
                { s.Path = repaired; s.Next = 0; }
                else if (unit.UsesCompanies && HasCrossing)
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
        if (unit.Speed > .001)
        {
            double travel = unit.Speed*Rules.Dt;
            ApplyMarchCost(travel,local ? terrainLoss/(soldiers.Length*travel) : loss,0,localLoss:local);
        }
        if (unit.Companies is { } companies)
        {
            foreach (var c in companies)
                if (c.Strength > 0) c.AdjustCohesion(-companyCost[c.Index]/c.Strength);
        }
        else unit.AdjustCohesion(-crossingLoss/soldiers.Length);
        if (arrived) ReachFinalSlots();
        else if (stalledWhileDressing)
        {
            Block("Firing formation blocked; holding current positions");
            RetryBlockedRoute();
        }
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
        foreach (var s in MovementOrder())
        {
            if (s.YieldTicks > 0 && --s.YieldTicks == 0) s.Interval = Vec2.Zero;
            if (FollowingFugitives && SteerPursuit(s,adjustedCap*Rules.Dt)) continue;
            if (assaultEnemy != null && SteerAssault(s,unit.Archetype.Speed*Rules.Dt*unit.TerrainSpeed)) continue;
            if (s.AtMeleeFront)
            {
                // After a local defence, preserve some homeward progress
                // through the rear rank just as we do after friendly traffic.
                s.ReturningToPost = true;
                s.AtMeleeFront = false;
                continue;
            }
            if (s.RecoverMeleeFacing)
            {
                double heading = unit.UsesCompanies ? DressHeading(s.Company, unit.Facing) : unit.Facing;
                double turn = Vec2.AngleDelta(s.Facing, heading);
                s.Facing += Math.Clamp(turn, -.16, .16);
                s.RecoverMeleeFacing = Math.Abs(turn) > .16;
            }
            if (s.YieldTicks > 0) s.ReturningToPost = true;
            else if ((s.Rest - s.Position).LengthSquared < 1e-16) s.ReturningToPost = false;
            RestoreSlot(s, s.YieldTicks > 0 ? PushLimit * .15 : PushLimit);
        }
        UpdateCentre();
    }

    private void UpdateCentre()
    {
        var sum = Vec2.Zero;
        foreach (var s in soldiers) sum += s.Position;
        var centre = sum / soldiers.Length;
        if ((centre-unit.Position).LengthSquared > 1e-18) unit.Position = centre;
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
        double limit = PushLimit;
        // A restoring soldier can be wedged between two ranks. Once traffic
        // clears, keep at least a quarter of the step back to the assigned
        // slot even if the soldier's own neighbours push directly against it.
        bool dressingLine = unit.CompanyLine && Marching && s.Next >= s.Path.Length - 1 && !HasCrossing;
        if ((s.ReturningToPost || dressingLine) && s.YieldTicks == 0 && s.Position != s.SharedStart)
            limit = Math.Min(limit, .75 * (s.Position - s.SharedStart).Length);
        var step = correction * Math.Min(1, limit / length);
        // A sidestepping rider can meet another rider moving into the same
        // gap. Keep the separation correction inside the melee walk budget.
        if (s.Rider && assaultEnemy != null && s.MeleeOpponent != null)
        {
            var walked = s.Position - s.SharedStart;
            var combined = walked + step;
            // A rider completing the initial impact may already have travelled farther.
            double budgetSquared = Math.Max(MountedMeleeStep * MountedMeleeStep, walked.LengthSquared);
            if (combined.LengthSquared > budgetSquared)
                step = combined * Math.Sqrt(budgetSquared / combined.LengthSquared) - walked;
        }
        if (!AdmitCompanyStep(s, s.Position + step) || !AdmitCrossingStep(s, s.Position + step) || !HardClear(s.Position, s.Position + step)) return;
        s.Position += step;
        var offset = s.Displacement + step;
        s.Displacement = offset * Math.Min(1, 1.2 / Math.Max(.001, offset.Length));
    }

    internal void FinishPushes()
    {
        meleeGridTick=-1;
        UpdateCentre();
        UpdateSharedExtent();
        UpdateCrossingState();
        if (returningFromCombat && (formed || !unit.Effective || assaultEnemy!=null || FollowingFugitives))
            returningFromCombat=false;
    }
}
