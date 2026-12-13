namespace Quiberon.Simulation;

/// <summary>The same deterministic 15 m tree grid used by the live 3D forest.</summary>
internal static class WoodlandTrees
{
    private const double Spacing = TerrainMap.ForestTreeSpacing;
    private const double Jitter = .2 * Spacing;
    private const double MaxRadius = .26 * 1.25;

    public static double? FirstTrunk(TerrainMap terrain, double width, double height,
        Vec2 from, double fromZ, Vec2 to, double toZ)
    {
        double margin = Jitter + MaxRadius;
        int minX = (int)Math.Ceiling((Math.Min(from.X,to.X)-margin)/Spacing);
        int maxX = (int)Math.Floor((Math.Max(from.X,to.X)+margin)/Spacing);
        int minY = (int)Math.Ceiling((Math.Min(from.Y,to.Y)-margin)/Spacing);
        int maxY = (int)Math.Floor((Math.Max(from.Y,to.Y)+margin)/Spacing);
        var delta = to - from;
        double dz = toZ - fromZ;
        double first = double.PositiveInfinity;
        for (int x = minX; x <= maxX; x++)
            for (int y = minY; y <= maxY; y++)
            {
                var point = new Vec2(x * Spacing + Math.Sin(y * 4.1) * Jitter,
                    y * Spacing + Math.Cos(x * 3.7) * Jitter);
                if (point.X < 0 || point.Y < 0 || point.X >= width || point.Y >= height) continue;
                double noise = Math.Sin(x * 127.1 + y * 311.7) * 43758.5453;
                noise -= Math.Floor(noise);
                double scale = .8 + noise * .45;
                double radius = .26 * scale;
                var offset = from - point;
                double a = delta.LengthSquared, b = offset.Dot(delta), c = offset.LengthSquared - radius * radius;
                double enter = 0, exit = Math.Min(1, first);
                if (a < 1e-12)
                {
                    if (c > 0) continue;
                }
                else
                {
                    double discriminant = b*b - a*c;
                    if (discriminant < 0) continue;
                    double root = Math.Sqrt(discriminant);
                    enter = Math.Max(enter, (-b-root)/a);
                    exit = Math.Min(exit, (-b+root)/a);
                    if (enter > exit) continue;
                }

                double density = terrain.ForestDensity(point);
                if (density <= .05 || noise >= density || terrain.Environment.InWater(point)) continue;
                double baseZ = terrain.Elevation(point), topZ = baseZ + 3.8 * scale;
                if (Math.Abs(dz) < 1e-9)
                {
                    if (fromZ < baseZ || fromZ > topZ) continue;
                }
                else
                {
                    double low = (baseZ-fromZ)/dz, high = (topZ-fromZ)/dz;
                    enter = Math.Max(enter, Math.Min(low,high));
                    exit = Math.Min(exit, Math.Max(low,high));
                }
                if (enter <= exit) first = enter;
            }
        return double.IsFinite(first) ? first : null;
    }
}
