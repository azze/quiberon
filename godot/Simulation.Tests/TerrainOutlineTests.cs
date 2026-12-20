using Quiberon.Simulation;
using Xunit;

public class TerrainOutlineTests
{
    [Fact]
    public void ForestDensityAndWheatCoverFollowTheOutline()
    {
        Vec2[] triangle=[new(300,300),new(460,300),new(300,460)];
        var field=new WheatFieldDefinition("field",new(380,380),0,160,160,Points:triangle);
        var map=new TerrainMap(forests:[new(380,380,80,80,.8,triangle)],environment:new(WheatFields:[field]));
        Assert.Equal(.8,map.ForestDensity(new(320,320)));
        Assert.Equal(0,map.ForestDensity(new(430,430)));
        Assert.Equal(.96,map.Environment.Farm.MusketExposure(new(new(320,320),0,10,10)),8);
        Assert.Equal(1,map.Environment.Farm.MusketExposure(new(new(430,430),0,10,10)));
    }
    [Fact]
    public void ConcaveOutlinesKeepTheirCutoutInEitherWinding()
    {
        Vec2[] points=[new(300,300),new(460,300),new(460,460),new(420,460),new(420,340),new(340,340),new(340,460),new(300,460)];
        foreach(var outline in new[]{points,points.Reverse().ToArray()})
        {
            var field=new WheatFieldDefinition("field",new(380,380),0,160,160,Points:outline);
            var map=new TerrainMap(forests:[new(380,380,80,80,.8,outline)],environment:new(WheatFields:[field]));
            Assert.Equal(.8,map.ForestDensity(new(320,400)));
            Assert.Equal(0,map.ForestDensity(new(380,400)));
            Assert.Equal(1,map.Environment.Farm.MusketExposure(new(new(380,400),0,10,10)));
            // Width runs across the facing. Facing east, only 20 of 160 m
            // intersect the base. Facing north, each arm contributes 40 m.
            var farm=map.Environment.Farm;
            Assert.Equal(.995,farm.MusketExposure(new(new(380,400),0,160,10)),8);
            Assert.Equal(.98,farm.MusketExposure(new(new(380,400),Math.PI/2,160,10)),8);
        }
    }

    [Fact]
    public void CrossingEdgesAreRejected()
    {
        Vec2[] crossing=[new(300,300),new(460,460),new(300,460),new(410,300)];
        Assert.Throws<ArgumentException>(()=>new TerrainMap(forests:[new(380,380,80,80,.8,crossing)]));
    }
}
