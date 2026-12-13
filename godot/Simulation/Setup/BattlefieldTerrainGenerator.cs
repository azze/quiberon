namespace Quiberon.Simulation;

/// <summary>Samples landforms across the full battlefield, with no repeating terrain sectors.</summary>
internal sealed class BattlefieldTerrainGenerator(double width, double height, long seed)
{
    internal const string Countryside = "Farming Countryside";
    private readonly SimulationRandom random = new(seed);
    private double Area => width * height;
    private double Scale => Math.Clamp(Math.Min(width, height) / 650, .55, 1.4);
    private double Range(double low, double high) => low + (high - low) * random.NextDouble();
    private Vec2 Point(double margin) => new(Range(width * margin, width * (1 - margin)),
        Range(height * margin, height * (1 - margin)));

    public TerrainDefinition Generate(string preset)
    {
        if (preset == "Open Field") return new([], []);
        var hills = new List<Hill>();
        switch (preset)
        {
            case "Central Hill":
                var summit = new Vec2(width * Range(.47, .53), height * Range(.42, .58));
                hills.Add(new(summit.X, summit.Y, 160 * Scale, 138 * Scale, 27, true));
                AddRelief(hills, 520_000, 3, 5);
                break;
            case "Ridge Defence":
                Ridge(hills);
                break;
            case "Rolling Hills":
            case "Mixed Terrain":
                AddRelief(hills, 440_000, 4, 25);
                break;
            case "Wooded Battlefield":
            case Countryside:
                AddRelief(hills, 560_000, 4, 11);
                break;
        }

        var environment = preset == Countryside ? Farms(new TerrainMap(hills.ToArray())) : null;
        var forests = preset is "Wooded Battlefield" or "Mixed Terrain" or Countryside
            ? Woodland(preset, environment)
            : [];
        return new(hills.ToArray(), forests, environment);
    }

    private void AddRelief(List<Hill> hills, double areaPerRise, int minimum, double relief)
    {
        int count = Math.Max(minimum, (int)Math.Round(Area / areaPerRise));
        var centres = Spread(count, 155 * Scale, .04);
        foreach (var centre in centres)
            hills.Add(new(centre.X, centre.Y, Range(120, 245) * Scale, Range(115, 255) * Scale,
                Range(.6, 1.3) * relief, true));
        // Smaller asymmetric folds interrupt broad slopes and leave swales between rises.
        foreach (var centre in Spread(count + 2, 90 * Scale, .02))
            hills.Add(new(centre.X, centre.Y, Range(45, 98) * Scale, Range(55, 120) * Scale,
                Range(-.30, .30) * relief, true));
    }

    private void Ridge(List<Hill> hills)
    {
        int count = Math.Max(3, (int)Math.Ceiling(height / 180));
        double phase = Range(0, Math.Tau);
        for (int i = 0; i < count; i++)
        {
            double t = (i + Range(.32, .68)) / count;
            double x = width * .65 + Math.Min(width * .09, 130) * Math.Sin(t * Math.Tau + phase);
            hills.Add(new(x, height * t, Range(55, 105) * Scale, height / count * Range(.7, 1.05), Range(14, 23), true));
        }
        AddRelief(hills, 750_000, 2, 5);
    }

    private List<Vec2> Spread(int count, double spacing, double margin)
    {
        var centres = new List<Vec2>();
        for (int attempt = 0; attempt < count * 30 && centres.Count < count; attempt++)
        {
            var point = Point(margin);
            if (centres.All(other => (other - point).LengthSquared >= spacing * spacing))
                centres.Add(point);
        }
        return centres;
    }

    private Forest[] Woodland(string preset, EnvironmentDefinition? environment)
    {
        bool wooded = preset == "Wooded Battlefield";
        double forestScale = Scale * (preset == Countryside ? .76 : 1);
        var forests = new List<Forest>();
        int count = Math.Max(wooded ? 5 : 3, (int)Math.Round(Area / (wooded ? 150_000 : 310_000)));
        var centres = Spread(count, (wooded ? 145 : 190) * forestScale, .05);
        foreach (var centre in centres)
        {
            int lobes = (int)Range(2, 5);
            for (int i = 0; i < lobes; i++)
            {
                var point = centre + Vec2.Direction(Range(0, Math.Tau)) * (i == 0 ? 0 : Range(40, 100) * forestScale);
                double rx = Range(60, 130) * forestScale, ry = Range(50, 115) * forestScale;
                if (Inside(point, 0) && ClearOfFarms(point, Math.Max(rx, ry), environment))
                    forests.Add(new(point.X, point.Y, rx, ry, Range(.55, 1)));
                if (forests.Count == 256) return forests.ToArray();
            }
        }
        return forests.ToArray();
    }

    private static bool ClearOfFarms(Vec2 point, double radius, EnvironmentDefinition? environment)
    {
        if (environment is null) return true;
        return environment.Buildings!.All(b => (b.Position - point).Length >= radius + 24) &&
            environment.WheatFields!.All(f => (f.Position - point).Length >= radius + Math.Max(f.Width, f.Length) * .67);
    }

    private EnvironmentDefinition Farms(TerrainMap terrain)
    {
        int segments = Math.Max(12, (int)Math.Ceiling(width / 55));
        double phase = Range(0, Math.Tau);
        double sweep = Range(.85, 1.35);
        var main = Enumerable.Range(0, segments + 1).Select(i =>
        {
            double t = i / (double)segments;
            return new Vec2(width * t, height * (.5 + .13 * Math.Sin(Math.Tau * sweep * t + phase) +
                .045 * Math.Sin(Math.Tau * 2.4 * t - phase)));
        }).ToArray();
        var roads = new List<RoadDefinition> { new("country-road", "Country road", main, 9) };
        var buildings = new List<BuildingDefinition>();
        var fields = new List<WheatFieldDefinition>();
        var hedges = new List<HedgerowDefinition>();
        int count = Math.Clamp((int)Math.Round(2 + Area / 1_300_000), 2, 10);
        double size = Math.Clamp(Math.Min(width, height) / 600, .55, 1);
        for (int i = 0; i < count; i++)
        {
            double fraction = .16 + .68 * (i + Range(.24, .76)) / count;
            int index = Math.Clamp((int)Math.Round(fraction * segments), 1, segments - 1);
            var junction = main[index];
            var tangent = (main[index + 1] - main[index - 1]).Normalized;
            var normal = new Vec2(-tangent.Y, tangent.X) * (Range(0, 1) < .5 ? 1 : -1);
            double distance = Range(52, 79) * size;
            var yard = junction + normal * distance;
            var alternate = junction - normal * distance;
            double margin = 105 * size;
            if (Inside(alternate, margin) && (!Inside(yard, margin) ||
                terrain.Gradient(alternate).Length + .025 < terrain.Gradient(yard).Length))
            {
                normal *= -1;
                yard = alternate;
            }
            if (!Inside(yard, margin) || fields.Any(f => (f.Position - yard).Length < 100 * size)) continue;

            string id = $"farm-{i + 1}";
            double facing = Math.Atan2(tangent.Y, tangent.X) + Range(-.19, .19);
            var house = yard - tangent * (17 * size);
            var barn = yard + tangent * (18 * size) + normal * (5 * size);
            buildings.Add(new(id + "-house", house, facing, Range(8, 11), Range(12, 17), 3.4, 2.4));
            buildings.Add(new(id + "-barn", barn, facing + Range(-.25, .25), 10, Range(15, 21), 3.7, 2.8,
                Range(0, 1) < .24 ? FarmBuildingKind.Storehouse : FarmBuildingKind.Barn));
            roads.Add(new(id + "-lane", "Farm track", [junction, junction + normal * (distance * .52) - tangent * 5, yard], 4, RoadSurface.Track));

            var plot = yard + normal * (50 * size) - tangent * (12 * size);
            double fieldWidth = Range(38, 63) * size, fieldLength = Range(55, 95) * size;
            fields.Add(new(id + "-wheat", plot, facing, fieldWidth, fieldLength));
            var fieldEdge = plot + normal * (fieldWidth * .5 + 2);
            hedges.Add(new(id + "-hedge",
                [fieldEdge - tangent * (fieldLength * .5), fieldEdge + normal * 2, fieldEdge + tangent * (fieldLength * .5)]));
        }

        return new(Roads: roads.ToArray(), Buildings: buildings.ToArray(), WheatFields: fields.ToArray(), Hedgerows: hedges.ToArray());
    }

    private bool Inside(Vec2 point, double margin) =>
        point.X >= margin && point.X <= width - margin && point.Y >= margin && point.Y <= height - margin;
}
