namespace Quiberon.Simulation;

public sealed class NavigationState
{
    internal bool InTransit { get; set; }
    internal CrossingGeometry? PlannedCrossing;
    internal int Direction;
    public string CrossingId { get; internal set; }="";
    public string Status { get; internal set; }="";
    public bool Waiting { get; internal set; }
    public IReadOnlyList<Vec2> Waypoints => PlannedCrossing is not { } c ? [] :
        Direction>0 ? [c.Entry,c.Exit] : [c.Exit,c.Entry];
}
/// <summary>Read-only route inspection and AI placement checks. Marches own traversal.</summary>
public sealed class CrossingNavigation(BattleSimulation battle)
{
    private BattleEnvironment Environment=>battle.Terrain.Environment;
    public IReadOnlyDictionary<string,int[]> Occupants => Environment.Crossings
        .Select(c=>(c.Definition.Id, Units:battle.Units.Where(u=>u.Active && battle.March(u.Id)?.OccupiesBridge(c)==true).Select(u=>u.Id).ToArray()))
        .Where(c=>c.Units.Length>0).ToDictionary(c=>c.Id,c=>c.Units,StringComparer.Ordinal);
    internal IReadOnlyList<Vec2> Waypoints(Regiment unit) => unit.Navigation.Waypoints;
    public long Plans { get; internal set; }
    internal CrossingGeometry? OnBridge(Regiment unit) =>
        Environment.CrossingAt(unit.Position) is { Definition.Kind: CrossingKind.Bridge } bridge ? bridge : null;
    private static double CompactWidth(Regiment u)=>u.Archetype.Category==UnitCategory.Infantry?Formations.Get(Formation.Column).Width:12;
    internal static bool Fits(Regiment u,CrossingGeometry c)=>c.Permits(u.Archetype.Category) &&
        (u.Width+.5<=c.Definition.Width || CompactWidth(u)+.5<=c.Definition.Width &&
            (u.Archetype.Category!=UnitCategory.Infantry || u.Archetype.Formations.Contains(Formation.Column)));
}
