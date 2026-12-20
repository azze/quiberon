namespace Quiberon.Simulation;

public enum UnitCategory { Infantry, Cavalry, Artillery }
public enum Formation { Line, Column, Skirmish, Square }
public readonly record struct FormationProfile(double Width, double Depth, double Speed, double Turn, double CongestionSpeed, double CongestionLoss);
public static class Formations
{
    internal const double InfantryFileSpacing = .76;
    internal const double InfantryRankSpacing = .76;
    internal const int SquareFiles = 20;
    // The inside rank ends one spacing from its neighbour at each corner.
    internal const double SquareOffset = (SquareFiles + 3) * InfantryFileSpacing / 2;
    internal static FormationProfile Battalion(Formation value) => value switch
    {
        Formation.Line => Get(value) with { Width = 94, Depth = 8 },
        Formation.Column => Get(value) with { Width = 6, Depth = 76 },
        _ => Get(value)
    };

    public static FormationProfile Get(Formation value) => value switch
    {
        Formation.Line => new(64, 12, .75, .65, .45, 2.4),
        Formation.Column => new(22, 34, 1, 1, .25, .9),
        Formation.Skirmish => new(78, 28, .94, 1.15, .30, 1.1),
        Formation.Square => new(26, 26, .55, .55, .45, 2.4),
        _ => throw new ArgumentOutOfRangeException(nameof(value))
    };
}
