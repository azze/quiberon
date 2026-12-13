namespace Quiberon.Simulation;

/// <summary>A destination-directed vector field on a strip of ground. Each edge moves
/// one station towards the goal. Integrate costs backwards once, then trace one
/// common path for all the files. Coordinates and costs are in battlefield metres.</summary>
internal sealed class MarchFlowField
{
    private readonly Vec2[] points;
    private readonly double[] distance;
    internal double Length => distance[^1];

    private MarchFlowField(Vec2[] points)
    {
        this.points = points;
        distance = new double[points.Length];
        for (int i = 1; i < points.Length; i++)
            distance[i] = distance[i - 1] + (points[i] - points[i - 1]).Length;
    }

    internal Vec2 Sample(double travel, ref int segment)
    {
        while (segment + 2 < points.Length && distance[segment + 1] <= travel) segment++;
        double f = (travel - distance[segment]) / (distance[segment + 1] - distance[segment]);
        return points[segment] + (points[segment + 1] - points[segment]) * Math.Clamp(f, 0, 1);
    }

    internal static MarchFlowField? Create(Vec2 from, Vec2 to, Func<Vec2, Vec2, bool> clear, Func<Vec2,double> trafficCost)
    {
        var line = to - from;
        double length = line.Length;
        var forward = line / length;
        var side = new Vec2(-forward.Y, forward.X);
        int rows = Math.Clamp((int)Math.Ceiling(length / 4) + 1, 3, 512);
        const int centre = 14, columns = centre * 2 + 1;
        var cells = new Vec2[rows, columns];
        var congestion = new double[rows, columns];
        var allowed = new bool[rows, columns];
        for (int row = 0; row < rows; row++)
        {
            double station = length * row / (rows - 1);
            var basePoint = from + forward * station;
            for (int col = 0; col < columns; col++)
            {
                var point = basePoint + side * ((col - centre) * 4);
                cells[row, col] = point;
                allowed[row, col] = clear(point, point);
                congestion[row, col] = trafficCost(point);
            }
        }

        // Potential is the least remaining travel cost. Store its downhill
        // direction at every reachable cell; edges cannot cut through a building.
        var downstream = new double[columns];
        var potential = new double[columns];
        var direction = new sbyte[rows - 1, columns];
        Array.Fill(downstream, double.PositiveInfinity);
        if (!allowed[rows - 1, centre]) return null;
        downstream[centre] = 0;
        for (int row = rows - 2; row >= 0; row--)
        {
            for (int col = 0; col < columns; col++)
            {
                double best = double.PositiveInfinity;
                if (allowed[row, col])
                for (int next = Math.Max(0, col - 1); next <= Math.Min(columns - 1, col + 1); next++)
                {
                    if (!double.IsFinite(downstream[next])) continue;
                    var a = cells[row, col];
                    var b = cells[row + 1, next];
                    double cost = downstream[next] + (b - a).Length + .15 * Math.Abs(next - centre) + congestion[row + 1, next];
                    if (cost >= best || !clear(a, b)) continue;
                    best = cost;
                    direction[row, col] = (sbyte)(next - col);
                }
                potential[col] = best;
            }
            (potential, downstream) = (downstream, potential);
        }
        if (!double.IsFinite(downstream[centre])) return null;
        var path = new Vec2[rows];
        int column = centre;
        for (int row = 0; row < rows; row++)
        {
            path[row] = cells[row, column];
            if (row + 1 < rows) column += direction[row, column];
        }
        // Relax the quantised detour into a curve. Check both edges after each
        // change so smoothing cannot cut a farmhouse corner.
        for (int pass = 0; pass < 6; pass++)
        for (int row = 1; row < rows - 1; row++)
        {
            var point = path[row] * .5 + (path[row - 1] + path[row + 1]) * .25;
            if (clear(path[row - 1], point) && clear(point, path[row + 1])) path[row] = point;
        }
        return new(path);
    }
}
