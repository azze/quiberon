namespace Quiberon.Simulation;

/// <summary>Persistent infantry company or cavalry squadron. The parent owns orders and morale.</summary>
public sealed class InfantryCompany(int index)
{
    public int Index { get; } = index;
    public int Strength { get; internal set; }
    public double Cohesion { get; internal set; } = 100;
    internal bool Disrupted;
    internal int AimTicks;
    internal bool MarchLineReady, MovedOnFireMarch;
    internal Vec2 FirstSlotOffset;
    internal double Congestion;
    internal void AdjustCohesion(double change)
    {
        if (Strength == 0) return;
        Disrupted |= change < 0;
        Cohesion = Math.Clamp(Cohesion + change, 0, 100);
    }
    public Vec2 Position { get; internal set; }
    public double Facing { get; internal set; }
    public string? CrossingId { get; internal set; }
    public int OnCrossing { get; internal set; }
    public bool Formed { get; internal set; }
    internal int OccupiedFiles;
    internal int FaceFiles = Formations.SquareFiles;
    public bool ClosedFace
    {
        get
        {
            int all = (1 << FaceFiles) - 1;
            int empty = all & ~OccupiedFiles;
            return Formed && Strength >= FaceFiles && (empty & (empty >> 1)) == 0;
        }
    }
    public double ReloadLeft { get; internal set; }
    public VolleyRank NextRank { get; internal set; }
    public int? TargetId { get; internal set; }
    public int? MeleeTargetId { get; internal set; }
    internal int MeleeOpponents;
    public int LastShots { get; internal set; }
    public int LastFireTick { get; internal set; } = -1;
    internal TerrainEffect Ground;
    public OrientedRect Rect { get; internal set; }
}
