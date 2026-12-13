namespace Quiberon.Simulation;

internal sealed class FarmTerrain(BuildingDefinition[] buildings, WheatFieldDefinition[] fields, HedgerowDefinition[] hedgerows)
{
    private const double HedgeCoverDistance = 16;
    private sealed record Building(BuildingDefinition Definition, OrientedRect Rect, Vec2[] Corners)
    {
        public static Building Create(BuildingDefinition definition)
        {
            var rect = new OrientedRect(definition.Position, definition.Facing, definition.Width, definition.Length);
            return new(definition, rect, EnvironmentGeometry.Corners(rect));
        }
    }
    private readonly FeatureGrid<Building> structures = new(buildings.Select(Building.Create).ToArray(),
        b => Bounds2.Of(b.Corners));
    private readonly FeatureGrid<(Vec2[] Points, OrientedRect? Rect, double Exposure)> wheat = new(fields.Select(f =>
        (f.Points?.ToArray() ?? EnvironmentGeometry.Corners(new(f.Position, f.Facing, f.Width, f.Length)), f.Points is null?(OrientedRect?)new OrientedRect(f.Position,f.Facing,f.Width,f.Length):null, f.MusketExposure)).ToArray(),
        f => Bounds2.Of(f.Points));
    private readonly FeatureGrid<(OrientedRect Rect, double Exposure)> hedges = new(
        (from hedge in hedgerows
         from segment in hedge.Points.Zip(hedge.Points.Skip(1))
         let a = segment.First
         let b = segment.Second
         select (new OrientedRect((a + b) * .5, Vec2.AngleTo(a, b), hedge.Width, (b - a).Length), hedge.MusketExposure)).ToArray(),
        h => Bounds2.Of(EnvironmentGeometry.Corners(h.Rect)));

    private static Bounds2 Bounds(Vec2 a, Vec2 b, double margin = 0) =>
        new(Math.Min(a.X, b.X) - margin, Math.Min(a.Y, b.Y) - margin,
            Math.Max(a.X, b.X) + margin, Math.Max(a.Y, b.Y) + margin);

    public bool Near(Bounds2 bounds) => buildings.Length > 0 && structures.Intersects(bounds);
    public bool NearSegment(Vec2 from, Vec2 to) => Near(Bounds(from, to));

    public bool BlocksFootpath(Vec2 from, Vec2 to, double clearance)
    {
        // The narrow phase pads in the building's axes, so a rotated corner can extend farther.
        var bounds = Bounds(from, to, clearance * Math.Sqrt(2));
        if (!Near(bounds)) return false;
        foreach (var building in structures.Query(bounds))
            if (OrientedRect.Segment(from, to, building.Rect, clearance) is not null) return true;
        return false;
    }

    public Vec2? FootpathTangent(Vec2 from, Vec2 to, double clearance)
    {
        var bounds = Bounds(from, to, clearance * Math.Sqrt(2));
        if (!Near(bounds)) return null;
        foreach (var building in structures.Query(bounds))
            if (OrientedRect.Segment(from, to, building.Rect, clearance) is { } t)
                return building.Rect.ContactTangent(from + (to - from) * t);
        return null;
    }

    public bool Blocks(OrientedRect footprint)
    {
        var bounds = Bounds(footprint.Position, footprint.Position, footprint.Radius + .05);
        if (!Near(bounds)) return false;
        foreach (var b in structures.Query(bounds))
            if (OrientedRect.Touching(footprint, b.Rect, .05)) return true;
        return false;
    }

    public bool Blocks(IReadOnlyList<Vec2> footprint, Bounds2 bounds)
    {
        if (!Near(bounds)) return false;
        foreach (var b in structures.Query(bounds))
            if (EnvironmentGeometry.Clip(footprint, b.Corners).Length >= 3) return true;
        return false;
    }

    public Vec2? ClearanceDirection(OrientedRect footprint)
    {
        Vec2? away = null;
        double best = double.PositiveInfinity;
        foreach (var b in structures.Query(Bounds(footprint.Position, footprint.Position, footprint.Radius + 3)))
        {
            var offset = footprint.Position - b.Rect.Position;
            var nearest = b.Rect.Forward * Math.Clamp(offset.Dot(b.Rect.Forward), -b.Rect.Depth / 2, b.Rect.Depth / 2) +
                b.Rect.Side * Math.Clamp(offset.Dot(b.Rect.Side), -b.Rect.Width / 2, b.Rect.Width / 2);
            var delta = offset - nearest;
            if (delta.LengthSquared >= best) continue;
            best = delta.LengthSquared;
            away = delta.Normalized;
        }
        return away;
    }

    public double MusketExposure(OrientedRect target)
    {
        if (fields.Length == 0) return 1;
        double exposure = 1;
        foreach (var f in wheat.Query(Bounds(target.Position, target.Position, target.Radius)))
        {
            double area=f.Rect is { } rect?OrientedRect.IntersectionArea(target,rect):EnvironmentGeometry.Area(EnvironmentGeometry.Clip(f.Points, EnvironmentGeometry.Corners(target)));
            double portion = Math.Clamp(area / (target.Width * target.Depth), 0, 1);
            exposure = Math.Min(exposure, 1 - (1 - f.Exposure) * portion);
        }
        return exposure;
    }

    public double HedgerowExposure(Vec2 attacker, Vec2 defender)
    {
        if (hedgerows.Length == 0) return 1;
        var offset = attacker - defender;
        double distance = offset.Length;
        if (distance <= 1e-6) return 1;
        var start = distance <= HedgeCoverDistance ? attacker : defender + offset * (HedgeCoverDistance / distance);
        var bounds = Bounds(start, defender);
        if (!hedges.Intersects(bounds)) return 1;
        double exposure = 1;
        foreach (var hedge in hedges.Query(bounds))
        {
            var rect = hedge.Rect;
            double nearSide = (defender - rect.Position).Dot(rect.Side);
            double farSide = (attacker - rect.Position).Dot(rect.Side);
            if (Math.Abs(nearSide) < rect.Width / 2 || Math.Abs(farSide) < rect.Width / 2 || nearSide * farSide >= 0)
                continue;
            if (OrientedRect.Segment(defender, start, rect) is not null)
                exposure = Math.Min(exposure, hedge.Exposure);
        }
        return exposure;
    }

    public (string Id, double Fraction)? Hit(TerrainMap terrain, Vec2 from, double fromHeight, Vec2 to, double toHeight)
    {
        var bounds = Bounds(from, to);
        if (!Near(bounds)) return null;
        (string Id, double Fraction)? hit = null;
        var motion = to - from;
        foreach (var b in structures.Query(bounds))
        {
            var offset = from - b.Rect.Position;
            double ground = terrain.Elevation(b.Rect.Position);
            double x = offset.Dot(b.Rect.Forward), dx = motion.Dot(b.Rect.Forward);
            double z = offset.Dot(b.Rect.Side), dz = motion.Dot(b.Rect.Side);
            double y = fromHeight - ground, dy = toHeight - fromHeight;
            double hx = b.Rect.Depth / 2, hz = b.Rect.Width / 2;
            double slope = b.Definition.RoofHeight / hz, ridge = b.Definition.WallHeight + b.Definition.RoofHeight;
            double entry = 0, exit = 1;
            // Clip against the walls, the foundation and both planes of the gabled roof.
            if (!ClipPlane(x, dx, hx, ref entry, ref exit) || !ClipPlane(-x, -dx, hx, ref entry, ref exit) ||
                !ClipPlane(z, dz, hz, ref entry, ref exit) || !ClipPlane(-z, -dz, hz, ref entry, ref exit) ||
                !ClipPlane(-y, -dy, .5, ref entry, ref exit) ||
                !ClipPlane(y + z * slope, dy + dz * slope, ridge, ref entry, ref exit) ||
                !ClipPlane(y - z * slope, dy - dz * slope, ridge, ref entry, ref exit)) continue;
            if (hit is null || entry < hit.Value.Fraction)
                hit = (b.Definition.Id, entry);
        }
        return hit;
    }

    private static bool ClipPlane(double start, double change, double limit, ref double entry, ref double exit)
    {
        if (Math.Abs(change) < 1e-9) return start <= limit;
        double crossing = (limit - start) / change;
        if (change > 0) exit = Math.Min(exit, crossing);
        else entry = Math.Max(entry, crossing);
        return entry <= exit;
    }
}
