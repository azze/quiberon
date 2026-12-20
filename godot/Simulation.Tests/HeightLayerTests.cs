using Quiberon.Simulation;
using Xunit;

public class HeightLayerTests
{
    private const int Columns = 16;
    private const int Rows = 13;
    private static int[] Offsets(Func<int, int, int> value) =>
        (from y in Enumerable.Range(0, Rows) from x in Enumerable.Range(0, Columns) select value(x,y)).ToArray();

    [Fact]
    public void HeightmapOffsetsAreInterpolatedAndAddedToExistingHills()
    {
        Hill hill = new(100, 100, 50, 50, 12, true);
        var original = new TerrainMap([hill]);
        var sculpted = new TerrainMap([hill], heightLayer: new(Offsets((x,y) => 10*x - 4*y)), width: 300, height: 240);
        var point = new Vec2(35, 29);
        Assert.Equal(1.17, sculpted.Elevation(point) - original.Elevation(point), 9);
        var gradient = sculpted.Gradient(point) - original.Gradient(point);
        Assert.Equal(.05, gradient.X, 9);
        Assert.Equal(-.02, gradient.Y, 9);
        Assert.Equal(10.2, sculpted.Elevation(new(300,240)) - original.Elevation(new(300,240)), 9);
    }

    [Fact]
    public void SculptedRidgeAffectsSightAndUphillMovementAndSurvivesSaving()
    {
        var terrain = new TerrainDefinition
        {
            HeightLayer = new(Offsets((x,_) => x==7 ? 160 : 0))
        };
        var original = new BattleConfiguration
        {
            Width=300, Height=240, Terrain=terrain, MaxTotal=2,
            Blue=new(){["infantry"]=1}, Red=new(){["infantry"]=1}
        };
        var restored = BattleConfiguration.Parse(original.Prepare().ToJson()).Prepare();
        // Spawn the whole line on the slope so each company's footprint is sampled there.
        var scenario = restored.Scenario();
        var units = scenario.Units.ToArray();
        units[0] = units[0] with { Position = new(129,120) };
        var battle = (scenario with { Units = units }).Create(planArmyDeployment:false);
        var map = battle.Terrain;
        Assert.False(map.Empty);
        Assert.Equal(16, map.Elevation(new(140,120)));
        Assert.False(map.Visibility(new(90,120),new(190,120)).Visible);
        var unit = battle.Units[0];
        Assert.All(unit.Companies!, c => Assert.Equal(129, c.Position.X, 6));
        var uphill = map.MovementEffect(unit, new(1,0));
        Assert.True(uphill.Grade>0);
        Assert.True(uphill.Speed<1);
        Assert.Equal(terrain.HeightLayer.Offsets, restored.Terrain!.HeightLayer!.Offsets);
    }

    [Fact]
    public void HeightmapValidatesGridSizeAndOffsetRange()
    {
        Assert.Throws<ArgumentException>(()=>new TerrainMap(heightLayer:new([0]),width:300,height:240));
        Assert.Throws<ArgumentException>(()=>new TerrainMap(heightLayer:new(Offsets((_,_)=>2001)),width:300,height:240));
    }
}
