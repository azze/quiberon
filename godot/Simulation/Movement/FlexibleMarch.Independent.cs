namespace Quiberon.Simulation;

internal sealed partial class FlexibleMarch
{
    // Keep the four files of companies ordered. At each lateral offset, keep
    // the cheapest legal depth, then minimize total displacement across the
    // line. An outer company can make room for an inner one beside a house.
    private readonly record struct Placement(Vec2 Shift, double Cost, int Previous, double Turn);
    internal bool CanDeploySplitLine() =>
        unit.Companies != null && SplitLine(unit.Position,unit.Facing,preview:true) != null;

    private MarchDestinationSnapshot? SplitLine(Vec2 point, double heading, bool preview=false)
    {
        if ((!preview && !unit.CompanyLine) || !unit.Effective || soldiers.Length == 0 ||
            terrain.Environment.InWater(point) || !Inside(point, 0)) return null;
        var slots = CompanySlots(point, heading, Formation.Line);
        var forward = Vec2.Direction(heading);
        var side = new Vec2(-forward.Y,forward.X);
        var layouts = new List<Placement>[CompanyCount];
        int previous = -1;
        Span<Vec2> centres = stackalloc Vec2[CompanyCount];
        Span<int> sizes = stackalloc int[CompanyCount];
        centres.Clear();
        sizes.Clear();
        foreach (var s in soldiers)
        {
            centres[s.Company] += slots[s.Id];
            sizes[s.Company]++;
        }
        for (int c = 0; c < CompanyCount; c++)
        {
            if (sizes[c] == 0) continue;
            centres[c] /= sizes[c];
            var choices = layouts[c] = new();
            for (int offset = -30; offset <= 30; offset += 2)
            {
                double best = previous < 0 ? 0 : double.PositiveInfinity;
                int parent = -1;
                if (previous >= 0)
                {
                    for (int k = 0; k < layouts[previous].Count; k++)
                    {
                        var prior = layouts[previous][k];
                        if (prior.Cost >= best || (centres[c] + side * offset - centres[previous] - prior.Shift).Dot(side) < LinePitch - .1) continue;
                        best = prior.Cost;
                        parent = k;
                    }
                    if (parent < 0) continue;
                }
                for (int back = 0; back <= 16; back += 2)
                {
                    var shift = side * offset - forward * back;
                    // Reserve extra lateral clearance for rotated mounted ranks.
                    int countBefore = choices.Count;
                    for (int attempt=0;attempt<3;attempt++)
                    {
                        double turn = attempt == 0 ? 0 : (attempt == 1 ? 16 : -16)*Math.PI/180;
                        var rect = new OrientedRect(centres[c]+shift,heading+turn,LinePitch,LineDepth);
                        if (Mounted && turn != 0 && rect.Extent(side) > LinePitch/2) continue;
                        if (!Inside(rect.Corner(0)) || !Inside(rect.Corner(1)) ||
                            !Inside(rect.Corner(2)) || !Inside(rect.Corner(3)) ||
                            !terrain.Environment.Passable(rect,unit.Archetype.Category,crossings:false)) continue;
                        choices.Add(new(shift,best+offset*offset+4*back*back+(attempt==0?0:6),parent,turn));
                        break;
                    }
                    if (choices.Count>countBefore) break;
                }
            }
            if (choices.Count == 0) return null;
            previous = c;
        }
        var turns = new double[CompanyCount];
        var pick = layouts[previous].MinBy(p => p.Cost);
        for (int c = previous; c >= 0; c--)
        {
            if (sizes[c] == 0) continue;
            turns[c] = pick.Turn;
            var axis = Vec2.Direction(heading+pick.Turn);
            var tangent = new Vec2(-axis.Y,axis.X);
            foreach (var s in soldiers)
            {
                if (s.Company != c) continue;
                var local = slots[s.Id]-centres[c];
                slots[s.Id] = centres[c]+pick.Shift+axis*local.Dot(forward)+tangent*local.Dot(side);
            }
            if (pick.Previous < 0) break;
            int prior = c - 1;
            while (sizes[prior] == 0) prior--;
            pick = layouts[prior][pick.Previous];
        }
        return new(point, heading, Array.AsReadOnly(slots)) {CompanyTurns=turns};
    }

    private double[]? companyTurns;
    private bool wrapping;
    private (int Target, int Defenders, int Attackers)? flankPlan;
    private double DressHeading(int company, double heading) =>
        wrapping && unit.CompanyLine ? heading + (company == 0 ? Math.PI/2 : company == 3 ? -Math.PI/2 : 0)
            : CompanyHeading(company,heading) + (unit.CompanyLine ? companyTurns?[company] ?? 0 : 0);

    // Against the thin end of a line, riding to the centre leaves the
    // defending files in the gap between the two middle squadrons. Aim
    // just through the occupied tip so the files spread before reaching it.
    private MarchDestinationSnapshot? MountedFlank(Vec2 target)
    {
        if (!unit.CompanyLine || !unit.Effective || unit.Order.Kind is not (OrderKind.Attack or OrderKind.Charge or OrderKind.Advance) ||
            unit.CavalryState is not (CavalryState.Approach or CavalryState.Charging) ||
            battle?.Unit(unit.CavalryTargetId ?? -1) is not { Effective:true, CompanyLine:true } enemy ||
            (target-enemy.Position).LengthSquared>25 || battle.March(enemy.Id) is not { Count: > 0 } defenders)
            return null;
        var axis=(target-unit.Position).Normalized;
        if (Math.Abs(axis.Dot(enemy.Rect.Forward))>.35) return null;
        var tip=target;
        double depth=0;
        foreach (var defender in defenders.soldiers)
        {
            double along=(target-defender.Position).Dot(axis);
            if (along<=depth) continue;
            depth=along;
            tip=defender.Position;
        }
        if (depth < 2*RankSpacing || (tip-unit.Position).Dot(axis)<=0) return null;
        var front=Fit(tip+axis*(2*RankSpacing),Math.Atan2(axis.Y,axis.X));
        if (front != null) flankPlan = (enemy.Id, enemy.Strength, unit.Strength);
        return front;
    }

    // Approach the nearest face. Keep A–D ordered across it, following gaps
    // in a split enemy line. At a narrow end the outer companies turn inward.
    private MarchDestinationSnapshot? AssaultFront(Vec2 target)
    {
        if (Mounted) return MountedFlank(target);
        if (!unit.CompanyLine || !unit.Effective || unit.Order.Kind != OrderKind.Charge ||
            battle?.Unit(unit.TargetId ?? -1) is not { Active:true } enemy ||
            enemy.Archetype.Category != UnitCategory.Infantry || (target-enemy.Position).LengthSquared>25) return null;
        // A morale change can trigger a replan while the approach anchor
        // still trails the visible enemy by less than the 5 m refresh distance.
        target = enemy.Position;
        var delta = target - unit.Position;
        var axis = Vec2.Direction(enemy.Facing);
        var lateral = new Vec2(-axis.Y,axis.X);
        // A depleted line keeps its nominal width. Its last occupied file
        // can be an entire company farther away than the end of that box.
        // Measure the facing end along the enemy line, including both ranks.
        var along = delta.Dot(lateral) < 0 ? lateral * -1 : lateral;
        double extent = enemy.Width / 2;
        bool nearAxis = Math.Abs(delta.Dot(axis)) < 24;
        if (nearAxis && enemy.CompanyLine && battle.March(enemy.Id) is { Count: > 0 } defenders)
        {
            double tip = double.NegativeInfinity;
            foreach (var soldier in defenders.soldiers)
                tip = Math.Max(tip, (target - soldier.Position).Dot(along));
            extent = tip + FileSpacing * .5;
        }
        bool flank = nearAxis && delta.Dot(along) > extent;
        var forward = flank ? along : axis;
        if (forward.Dot(delta) < 0) forward *= -1;
        var side = new Vec2(-forward.Y,forward.X);
        double heading = Math.Atan2(forward.Y,forward.X);
        var front = target - forward * ((flank ? extent : enemy.Rect.Extent(forward))+1.5);
        if (flank && enemy.CompanyLine)
            flankPlan = (enemy.Id, enemy.Strength, unit.Strength);
        // Adjacent battalions attacking the same face keep their own half
        // of the approach instead of converging on identical slots.
        double shift = 0;
        if (!flank && enemy.Rect.Extent(side) >= 40)
        {
            foreach (var other in battle.Units)
                if (other != unit && other.Army == unit.Army && other.CompanyLine && other.Archetype.Category == UnitCategory.Infantry && other.Effective &&
                    other.Order.Kind == OrderKind.Charge && other.Order.TargetId == enemy.Id &&
                    (target-other.Position).Dot(forward) > 0 && (other.Position-unit.Position).LengthSquared < 160*160)
                {
                    double separation = (unit.Position-other.Position).Dot(side);
                    shift = 2 * LinePitch * (Math.Abs(separation)<.01 ? Math.Sign(unit.Id-other.Id) : Math.Sign(separation));
                    break;
                }
        }
        front += side*shift;
        var slots = CompanySlots(front,heading);
        var sections = shift == 0 && !flank && enemy.CompanyLine && enemy.Companies!.All(c=>c.Strength>0 && c.Formed)
            ? enemy.Companies!.OrderBy(c=>c.Position.Dot(side)).ToArray() : null;
        for (int i=0;i<CompanyCount;i++)
        {
            var from = front + side*((i-1.5)*LinePitch);
            var centre = sections == null ? from : sections[i].Position-forward*3;
            var direction = forward;
            if (flank && i is 1 or 2 && unit.Companies![i].Strength > 0)
            {
                // Close the centre seam even when the attacking companies
                // themselves have lost files. Keep the two ranks intact.
                int files = (unit.Companies[i].Strength + 1) / 2;
                centre = front + side * ((i - 1.5) * files * FileSpacing);
            }
            if (enemy.Rect.Extent(side)<20 && i is 0 or 3)
            {
                double sign = i==0 ? -1 : 1;
                centre = front + forward*14 + side*(sign*(enemy.Rect.Extent(side)+3));
                direction = side*(-sign);
            }
            var tangent = new Vec2(-direction.Y,direction.X);
            var box = new OrientedRect(centre,Math.Atan2(direction.Y,direction.X),LinePitch,LineDepth);
            if (!terrain.Environment.Passable(box,UnitCategory.Infantry,crossings:false) ||
                !Inside(box.Corner(0)) || !Inside(box.Corner(1)) || !Inside(box.Corner(2)) || !Inside(box.Corner(3)))
                return Fit(front,heading);
            foreach (var s in soldiers)
            {
                if (s.Company != i) continue;
                var offset = slots[s.Id]-from;
                slots[s.Id] = centre + direction*offset.Dot(forward) + tangent*offset.Dot(side);
            }
        }
        wrapping = enemy.Rect.Extent(side)<20;
        return new(front,heading,Array.AsReadOnly(slots));
    }

    private void RefreshCompanies()
    {
        if (unit.Companies is not { } companies) return;
        double angle = Destination?.Facing ?? unit.Facing;
        Span<Vec2> low = stackalloc Vec2[CompanyCount];
        Span<Vec2> high = stackalloc Vec2[CompanyCount];
        foreach (var c in companies)
        {
            low[c.Index] = new(double.PositiveInfinity,double.PositiveInfinity);
            high[c.Index] = new(double.NegativeInfinity,double.NegativeInfinity);
            c.Position = Vec2.Zero;
            c.Strength = 0;
            c.CrossingId = null;
            c.OnCrossing = 0;
            c.Facing = DressHeading(c.Index,angle);
            if (c.Rect.Facing != c.Facing || c.Rect.Width == 0) c.Rect = new(Vec2.Zero,c.Facing,LinePitch,LineDepth);
            c.OccupiedFiles = 0;
            c.MovedOnFireMarch = false;
            c.MarchLineReady = unit.FireMarch && followingFormation && Marching;
            c.Formed = unit.CompanyFronts && unit.TransitionLeft == 0 && plannedFormation == unit.Formation && !blocked;
        }
        foreach (var s in soldiers)
        {
            var c = companies[s.Company];
            double x=s.Position.Dot(c.Rect.Forward), y=s.Position.Dot(c.Rect.Side);
            var min=low[s.Company]; var max=high[s.Company];
            low[s.Company]=new(Math.Min(min.X,x),Math.Min(min.Y,y));
            high[s.Company]=new(Math.Max(max.X,x),Math.Max(max.Y,y));
            c.Position += s.Position;
            // Check the translated line, without treating it as arrived or braced.
            if (unit.FireMarch && Marching)
            {
                c.MovedOnFireMarch |= (s.Position - s.SharedStart).LengthSquared > 1e-8;
                if (c.Strength == 0) c.FirstSlotOffset = s.Position - s.Rest;
                if ((s.Position - s.Rest - c.FirstSlotOffset).LengthSquared > .5 ||
                    Math.Abs(Vec2.AngleDelta(s.Facing,c.Facing)) > .15) c.MarchLineReady = false;
            }
            c.Strength++;
            if (unit.CompanySquare)
            {
                // Check occupied files across all three ranks. A depleted
                // face still works when soldiers behind the gaps cover them.
                var offset = s.Position - (Destination?.Position ?? unit.Position);
                c.FaceFiles = unit.SquareFiles;
                double depth = offset.Dot(c.Rect.Forward) - unit.SquareOffset;
                double lateral = offset.Dot(c.Rect.Side);
                int file = (int)Math.Floor(lateral / Formations.InfantryFileSpacing + c.FaceFiles * .5);
                if (Math.Abs(depth) <= 2 * Formations.InfantryRankSpacing && file >= 0 && file < c.FaceFiles)
                    c.OccupiedFiles |= 1 << file;
            }
            if (Marching && companyLanes.Length>0 && companyLanes[s.Company] is { } lane)
            {
                if (lane.Crossing.Rect.Contains(s.Position))
                {
                    c.OnCrossing++;
                    c.CrossingId = lane.Crossing.Definition.Id;
                }
                else if ((s.Position-lane.Exit).Dot(lane.Forward)<0)
                    c.CrossingId = lane.Crossing.Definition.Id;
            }
            if ((s.Position - s.Rest).LengthSquared > .5 || Math.Abs(Vec2.AngleDelta(s.Facing, c.Facing)) > .15)
                c.Formed = false;
        }
        foreach (var c in companies)
        {
            if (c.Strength == 0) { c.Formed = false; continue; }
            c.Position /= c.Strength;
            // The centroid drives orders. Collision uses the occupied span,
            // including trailing files and asymmetric losses.
            var mid = (low[c.Index]+high[c.Index])*.5;
            var span = high[c.Index]-low[c.Index];
            c.Rect = new(c.Rect.Forward*mid.X+c.Rect.Side*mid.Y,c.Facing,
                span.Y+FileSpacing,Math.Max(c.Formed ? 3 : RankSpacing,span.X+RankSpacing));
        }
    }

    internal int CompanyAt(int index) => soldiers[index].Company;

    // Remove only members of the struck company. Keep identity, rest slots
    // and current paths of every survivor, including after a redirect.
    internal void CompanyLosses(int company, int losses)
    {
        if (losses == 0) return;
        int count = unit.Companies![company].Strength;
        var survivors = new Soldier[soldiers.Length - losses];
        int member = 0, removed = 0, next = 0;
        foreach (var s in soldiers)
        {
            if (s.Company == company && ++member * losses / count > removed)
            {
                removed++;
                s.Id = -1;
                continue;
            }
            s.Id = next;
            survivors[next++] = s;
        }
        SetSurvivors(survivors);
    }
}
