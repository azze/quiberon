using System.Text.Json;
using Quiberon.Simulation;
using Xunit;

public class CustomTerrainTests
{
    private static string Json(TerrainDefinition terrain) => JsonSerializer.Serialize(terrain, ScenarioJson.Options);

    [Theory]
    [InlineData(600,400,17)]
    [InlineData(1000,600,0)]
    [InlineData(2400,1500,-17)]
    public void CustomRiverBanksBlendIntoGeneratedGroundAndKeepCrossings(double width,double height,long seed)
    {
        double x = width / 2, y = height / 2;
        var source = BattleConfiguration.GenerateTerrain("Rolling Hills",width,height,seed);
        var river = new RiverDefinition("river","River",[new(x,0), new(x,y), new(x,height)],50,
            BankHeight:2, BankWidth:32);
        var bridge = new CrossingDefinition("bridge","river",new(x,y+100),0,80,16);
        var ford = bridge with { Id="ford",Position=new(x,y-100),Kind=CrossingKind.Ford };
        var terrain = source with { Environment=new(Rivers:[river],Crossings:[bridge,ford]) };
        var config = new BattleConfiguration { Width=width,Height=height,Terrain=terrain };
        var map = config.ResolveTerrain().CreateMap(width,height);
        var plain = source.CreateMap(width,height);
        // Sample on the join between two channel segments as well as either side.
        foreach (double along in new[]{y-10,y,y+10})
        {
            double shore = x+25;
            double At(double offset) => map.Elevation(new(shore+offset,along));
            Assert.Equal(river.WaterHeight-river.Depth, At(-15), 8);
            Assert.InRange(At(-4), At(-15)+.01, river.WaterHeight-.01);
            Assert.Equal(river.WaterHeight, At(0), 8);
            Assert.InRange(Math.Abs(At(.1)-At(-.1)),0,.02);
            Assert.Equal(plain.Elevation(new(shore+32,along)), At(32), 8);
            Assert.True(map.Environment.InRiver(new(shore-.1,along)));
            Assert.False(map.Environment.InRiver(new(shore+.1,along)));
        }
        foreach (var crossing in map.Environment.Crossings)
        {
            Assert.Equal(crossing.SurfaceHeight, map.Elevation(crossing.Rect.Position), 8);
            Assert.False(map.Environment.InWater(crossing.Entry));
            Assert.False(map.Environment.InWater(crossing.Exit));
        }
        Assert.Equal(Json(config.ResolveTerrain()),Json(BattleConfiguration.Parse(config.ToJson()).ResolveTerrain()));
    }

    [Fact]
    public void HugeCentralHillHasOneSummitAndMixedTerrainUsesBothScales()
    {
        const double width=2400, height=1500;
        var central=BattleConfiguration.GenerateTerrain("Central Hill",width,height,17);
        var summit=Assert.Single(central.Hills,h=>h.Height>10);
        Assert.InRange(summit.X,width*.47,width*.53);
        Assert.InRange(summit.Y,height*.42,height*.58);

        var mixed=BattleConfiguration.GenerateTerrain("Mixed Terrain",width,height,-17);
        Assert.Contains(mixed.Hills,h=>h.Height>15 && h.RadiusX>150);
        Assert.Contains(mixed.Hills,h=>h.Height<0);
        Assert.Contains(mixed.Forests,f=>f.X<width/3);
        Assert.Contains(mixed.Forests,f=>f.X>width*2/3);
        Assert.Equal(Json(mixed),Json(BattleConfiguration.GenerateTerrain("Mixed Terrain",width,height,-17)));
        Assert.NotEqual(Json(mixed),Json(BattleConfiguration.GenerateTerrain("Mixed Terrain",width,height,17)));
    }

    [Theory]
    [InlineData(600,400,17)]
    [InlineData(1000,600,0)]
    [InlineData(2400,1500,-17)]
    [InlineData(4800,3000,long.MinValue)]
    public void CountrysideConnectsHabitableFarmsAndSurvivesSaving(double width,double height,long seed)
    {
        var config=new BattleConfiguration
        {
            Width=width,Height=height,TerrainSeed=seed,TerrainPreset="Farming Countryside",
            Blue=new(){["infantry"]=2,["artillery"]=1},Red=new(){["infantry"]=2,["artillery"]=1}
        };
        var prepared=config.Prepare();
        var terrain=prepared.Terrain!;
        var env=terrain.Environment!;
        Assert.NotEmpty(env.Buildings!);
        Assert.NotEmpty(env.WheatFields!);
        Assert.NotEmpty(env.Hedgerows!);
        var road=Assert.Single(env.Roads!,r=>r.Surface==RoadSurface.MainRoad);
        Assert.Equal(0,road.Points[0].X);
        Assert.Equal(width,road.Points[^1].X);
        Assert.True(road.Points.Max(p=>p.Y)-road.Points.Min(p=>p.Y)>height*.15);
        Assert.Equal(env.WheatFields!.Length,env.Roads!.Length-1);
        Assert.All(env.Roads!.Where(r=>r.Surface==RoadSurface.Track),track=>Assert.Contains(track.Points[0],road.Points));

        var map=new TerrainMap(terrain.Hills,terrain.Forests,env);
        Assert.All(prepared.Scenario().Create().Units,u=>Assert.True(map.Environment.Passable(u.Rect,u.Archetype.Category)));
        Assert.All(env.Buildings!,b=>
        {
            Assert.False(map.Environment.Passable(new(b.Position,b.Facing,5,5),UnitCategory.Infantry));
            Assert.InRange(b.Position.X,0,width);
            Assert.InRange(b.Position.Y,0,height);
        });
        var loaded=BattleConfiguration.Parse(prepared.ToJson()).Prepare();
        Assert.Equal(Json(terrain),Json(loaded.Terrain!));
        Assert.Equal(Json(terrain),Json(BattleConfiguration.GenerateTerrain(config.TerrainPreset,width,height,seed)));
    }

    [Theory]
    [InlineData(300,240)]
    [InlineData(5000,240)]
    [InlineData(300,3000)]
    public void CountrysideHasAtLeastOneFarmAtDimensionLimits(double width,double height)
    {
        for(long seed=-8;seed<=8;seed++)
        {
            var generated=BattleConfiguration.GenerateTerrain("Farming Countryside",width,height,seed);
            Assert.NotEmpty(generated.Environment!.Buildings!);
            _=new BattleEnvironment(generated.Environment);
        }
    }

    [Fact]
    public void ImportedRecipeWithoutVersionUsesTheLegacyTerrainUntilRegenerated()
    {
        var original=new BattleConfiguration { Width=2400, Height=1500, TerrainPreset="Central Hill" };
        string oldJson=original.ToJson().Replace("\"terrain_generator\": 2,", "");
        var legacy=BattleConfiguration.Parse(oldJson).Prepare();
        Assert.Equal(1,legacy.TerrainGeneratorVersion);
        Assert.Equal(9,legacy.Terrain!.Hills.Length);

        var frozen=legacy with { TerrainGeneratorVersion=BattleConfiguration.CurrentTerrainGenerator };
        Assert.Equal(Json(legacy.Terrain),Json(frozen.Prepare().Terrain!));
        var rebuilt=(frozen with { Terrain=null,Placements=[] }).Prepare();
        Assert.Single(rebuilt.Terrain!.Hills,h=>h.Height>10);
    }
}
