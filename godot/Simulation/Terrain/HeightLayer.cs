namespace Quiberon.Simulation;

/// <summary>Row-major elevation offsets in decimetres, including the four battlefield edges.</summary>
public sealed record HeightLayerDefinition(int[] Offsets);

internal sealed class HeightLayer
{
    internal const double Spacing = 20;
    private const int MaximumNodes = 40_000;
    private readonly double width, height, stepX, stepY;
    private readonly int columns, rows;
    private readonly int[] offsets;
    public double Step => Math.Min(stepX, stepY);

    public HeightLayer(HeightLayerDefinition definition, double width, double height)
    {
        if (!double.IsFinite(width + height) || width < 1 || height < 1 || width > 5000 || height > 3000)
            throw new ArgumentException("Invalid battlefield dimensions for a heightmap.");
        this.width = width;
        this.height = height;
        columns = (int)Math.Ceiling(width / Spacing) + 1;
        rows = (int)Math.Ceiling(height / Spacing) + 1;
        stepX = width / (columns - 1);
        stepY = height / (rows - 1);
        if (definition.Offsets is null || definition.Offsets.Length != columns * rows ||
            definition.Offsets.Length > MaximumNodes || definition.Offsets.Any(v => v is < -2000 or > 2000))
            throw new ArgumentException("Heightmap offsets must match the battlefield grid and stay within ±200 m.");
        offsets = definition.Offsets.ToArray();
    }

    private (int X, int Y, double U, double V) Cell(Vec2 point)
    {
        double x = Math.Clamp(point.X, 0, width) / stepX;
        double y = Math.Clamp(point.Y, 0, height) / stepY;
        int column = Math.Min((int)x, columns - 2);
        int row = Math.Min((int)y, rows - 2);
        return (column, row, x - column, y - row);
    }

    private double Offset(int x, int y) => offsets[y * columns + x] * .1;
    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    public double Elevation(Vec2 point)
    {
        var (x, y, u, v) = Cell(point);
        return Lerp(Lerp(Offset(x,y), Offset(x+1,y), u), Lerp(Offset(x,y+1), Offset(x+1,y+1), u), v);
    }

    public Vec2 Gradient(Vec2 point)
    {
        var (x, y, u, v) = Cell(point);
        double a = Offset(x,y), b = Offset(x+1,y), c = Offset(x,y+1), d = Offset(x+1,y+1);
        return new(Lerp(b-a, d-c, v) / stepX, Lerp(c-a, d-b, u) / stepY);
    }
}
