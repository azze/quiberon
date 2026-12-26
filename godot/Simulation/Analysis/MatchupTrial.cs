namespace Quiberon.Simulation;

public enum MatchupBehaviour { Melee, StandGround, Skirmish }
public sealed record MatchupSide(string Archetype, MatchupBehaviour Behaviour);
public sealed record MatchupLosses(int Ranged, int Melee, double? FirstRout);
public sealed record MatchupResult(long Seed, double Seconds, string Outcome, MatchupLosses Blue, MatchupLosses Red);

public static class MatchupTrial
{
    public const int MaximumRuns = 100;
    public const int TimeoutSeconds = 240;

    public static MatchupResult[] Run(MatchupSide blue, MatchupSide red, double distance,
        string terrain, int runs, Action<int>? progress = null, InfantryMeleeMode melee = InfantryMeleeMode.Exchanges,
        RegimentArchetype[]? templates=null)
    {
        if (runs is < 1 or > MaximumRuns) throw new ArgumentException("Choose 1–100 runs.");
        if (!double.IsFinite(distance) || distance is < 20 or > 1200)
            throw new ArgumentException("Choose a starting distance of 20–1200 m.");
        const double height = 600;
        double width = Math.Max(1000, distance + 500);
        const long firstSeed = 17;
        var definition = new ScenarioDefinition
        {
            Templates=templates, Width = width, Height = height, InfantryMelee = melee, Terrain = BattleConfiguration.GenerateTerrain(terrain, width, height, firstSeed),
            FlexibleCustomMovement = true, BattalionCompanies = true, IndependentCompanies = true, CombatEnabled = true, MoraleEnabled = true,
            CavalryEnabled = true, ArtilleryEnabled = true, SpecialistsEnabled = true, AiEnabled = true,
            Units = [Unit(0, blue), Unit(1, red)]
        };
        var results = new MatchupResult[runs];
        for (int i = 0; i < runs; i++)
        {
            long seed = firstSeed + i;
            var battle = (definition with { Seed = seed }).Create();
            battle.Units[0].HoldFire = blue.Behaviour == MatchupBehaviour.Melee;
            battle.Units[1].HoldFire = red.Behaviour == MatchupBehaviour.Melee;
            while (battle.Result == null && battle.Tick < TimeoutSeconds / Rules.Dt) battle.Step();
            string outcome = battle.Result == null ? "Timeout" : battle.Result.WinnerArmy switch
            {
                0 => "Blue", 1 => "Red", _ => "Draw"
            };
            results[i] = new(seed, battle.Time, outcome, Losses(battle.Units[0]), Losses(battle.Units[1]));
            progress?.Invoke(i + 1);
        }
        return results;

        UnitDefinition Unit(int army, MatchupSide side)
        {
            var archetype = UnitTemplates.Resolve(side.Archetype,templates);
            if (side.Behaviour == MatchupBehaviour.Melee && archetype.Category == UnitCategory.Artillery)
                throw new ArgumentException("Artillery can use Stand ground.");
            if (side.Behaviour == MatchupBehaviour.Skirmish &&
                (archetype.Category != UnitCategory.Infantry || archetype.Weapon == null))
                throw new ArgumentException("Skirmish requires infantry with a ranged weapon.");
            var order = side.Behaviour switch
            {
                MatchupBehaviour.Melee => OrderKind.Charge,
                MatchupBehaviour.StandGround => OrderKind.Hold,
                MatchupBehaviour.Skirmish => OrderKind.Skirmish,
                _ => throw new ArgumentException("Unknown matchup behaviour.")
            };
            return new()
            {
                Id = army, Army = army, Archetype = side.Archetype, Name = archetype.DisplayName,
                Position = new((width + distance * (army == 0 ? -1 : 1)) / 2, height / 2),
                Facing = army == 0 ? 0 : Math.PI,
                Formation = side.Behaviour == MatchupBehaviour.Skirmish && archetype.Formations.Contains(Formation.Skirmish)
                    ? Formation.Skirmish : null,
                Order = new(order, TargetId: 1 - army)
            };
        }
    }

    private static MatchupLosses Losses(Regiment unit) => new(unit.RangedLosses, unit.MeleeLosses, unit.FirstRoutTime);
}
