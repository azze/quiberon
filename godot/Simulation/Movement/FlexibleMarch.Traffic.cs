namespace Quiberon.Simulation;

internal sealed partial class FlexibleMarch
{
    // A tangent first preserves travel along a wall. After three poor ticks, try
    // both handednesses and wider angles before accepting another short stride.
    private Vec2 SlideStep(Soldier s, Vec2 step)
    {
        var from = s.Position;
        double length = step.Length;
        var tangent = sharedSpace!.BlockerTangent(from, from + step) ??
            terrain.Environment.Farm.FootpathTangent(from, from + step, BuildingClearance);
        if (tangent is { } axis)
        {
            double along = axis.Dot(step);
            double sign = Math.Abs(along) > .001 ? Math.Sign(along) : ((s.Id % 2 == 0) ? 1 : -1);
            var slide = axis * (sign * length);
            if (HardClear(from, from + slide)) return slide;
            if (s.StuckTicks >= 3 && HardClear(from, from - slide)) return slide * -1;
        }
        double heading = Math.Atan2(step.Y, step.X);
        int hand = s.Id % 2 == 0 ? 1 : -1;
        ReadOnlySpan<int> offsets = [30, -30, 60, -60];
        foreach (int angle in offsets)
        {
            var alternative = Vec2.Direction(heading + angle * hand * Math.PI / 180) * length;
            if (HardClear(from, from + alternative)) return alternative;
        }
        return HardClear(from, from + step * .5) ? step * .5 : Vec2.Zero;
    }
}
