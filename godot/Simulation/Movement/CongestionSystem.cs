namespace Quiberon.Simulation;

public readonly record struct Overlap(Regiment A, Regiment B, double FractionA, double FractionB);
public static class CongestionSystem
{
    public static void Update(IReadOnlyList<Regiment> units, Rules rules, List<Overlap> overlaps, double dt = 0)
    {
        overlaps.Clear();
        foreach (var u in units)
        {
            u.Congestion = 0; u.Impedance = 0; u.Disruption = 0;
            if (u.CompanyFronts) foreach (var c in u.Companies!) c.Congestion = 0;
        }
        Span<double> left = stackalloc double[4];
        Span<double> right = stackalloc double[4];
        foreach (var (a, b) in SpatialIndex.Candidates(units))
        {
            // Intermingled riders already yield through the model-level separation pass.
            if (a.Army != b.Army || a.DispersedRiders || b.DispersedRiders) continue;
            if (a.CompanyFronts) left.Clear();
            if (b.CompanyFronts) right.Clear();
            double area = a.OverlapArea(b,a.CompanyFronts ? left : default,b.CompanyFronts ? right : default);
            if (area <= 1e-8) continue;
            var va = a.Velocity ?? Vec2.Direction(a.Facing) * a.Speed; var vb = b.Velocity ?? Vec2.Direction(b.Facing) * b.Speed;
            double sa = va.Length, sb = vb.Length; bool ma = sa > .1, mb = sb > .1; double alignment = 1;
            if (ma && mb)
            {
                double cosine = Math.Clamp(va.Dot(vb) / (sa * sb), -1, 1), same = (1 + cosine) / 2;
                double low = a.Archetype.Category == UnitCategory.Cavalry && b.Archetype.Category == UnitCategory.Cavalry ? rules.CongestionCavalrySameDirection : rules.CongestionSameDirection;
                if(a.Archetype.Category==UnitCategory.Cavalry && b.Archetype.Category==UnitCategory.Cavalry && a.PursuitId is not null && a.PursuitId==b.PursuitId && cosine>.8)low=rules.CongestionSharedPursuit;
                alignment = Math.Clamp(1 - same * (1 - low) + rules.CongestionOvertaking * same * Math.Abs(sa - sb) / Math.Max(sa, sb), 0, 1);
            }
            double fa = Math.Min(1, area / a.OccupiedArea()), fb = Math.Min(1, area / b.OccupiedArea());
            overlaps.Add(new(a, b, fa, fb));
            Apply(a, fa, ma, left); Apply(b, fb, mb, right);
            void Apply(Regiment u, double fraction, bool moving, ReadOnlySpan<double> areas)
            {
                u.Congestion = Math.Max(u.Congestion, fraction); u.Impedance = Math.Max(u.Impedance, fraction * alignment);
                double stationary = moving ? 1 : rules.CongestionStationaryLoss;
                double loss = !ma && !mb ? 0 : fraction * alignment * stationary;
                u.Disruption = Math.Max(u.Disruption, loss);
                if (u.CompanyFronts && loss > 0)
                    foreach (var c in u.Companies!)
                    {
                        if (c.Strength == 0) continue;
                        double overlap = Math.Min(1,areas[c.Index]/(c.Rect.Width*c.Rect.Depth));
                        c.Congestion = Math.Max(c.Congestion,overlap * alignment * stationary);
                    }
            }
        }
        foreach (var u in units)
        {
            var profile = Formations.Get(u.Formation);
            u.CongestionSpeed = Math.Max(rules.CongestionMinSpeed, 1 - profile.CongestionSpeed * u.Impedance);
            u.CongestionLoss = profile.CongestionLoss * u.Disruption * (u.CommandersEnabled?SpecialistSystem.Manoeuvre(u)*CommanderSystem.PursuitLoss(u):1);
            if (u.CompanyFronts && u.Disruption > 0)
            {
                double cost = u.CongestionLoss * dt / u.Disruption;
                foreach (var c in u.Companies!) c.AdjustCohesion(-c.Congestion*cost);
            }
            else u.AdjustCohesion(-u.CongestionLoss * dt);
        }
    }
}
