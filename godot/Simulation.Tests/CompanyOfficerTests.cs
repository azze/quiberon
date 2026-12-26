using Quiberon.Simulation;
using Xunit;

public class CompanyOfficerTests
{
    private static BattleSimulation Line(string archetype="infantry", double facing=0, int? strength=null) =>
        new ScenarioDefinition
        {
            BattalionCompanies=true, IndependentCompanies=true, FlexibleCustomMovement=true,
            Units=[new(){Id=0,Archetype=archetype,Strength=strength,Formation=Formation.Line,
                Position=new(350,300),Facing=facing}]
        }.Create();

    [Theory]
    [InlineData("infantry",0)]
    [InlineData("commonwealth_regulars",1.3)]
    [InlineData("revolutionary_line",-2.2)]
    [InlineData("prussian_line",Math.PI)]
    [InlineData("russian_musketeers",Math.PI/2)]
    [InlineData("royal_grenadiers",0)]
    [InlineData("prussian_grenadiers",1.3)]
    [InlineData("russian_grenadiers",-2.2)]
    public void EachLineCompanyHasItsOwnStaffAndTwoFrontSergeants(string id,double heading)
    {
        var b=Line(id,heading);
        var u=b.Unit(0)!;
        var march=b.March(0)!;
        var models=march.Snapshot();
        Assert.Equal(u.MaximumStrength,models.Length);
        var forward=Vec2.Direction(heading);
        var side=new Vec2(-forward.Y,forward.X);
        foreach (var c in u.Companies!)
        {
            var members=models.Where(s=>march.CompanyAt(s.Identity)==c.Index).ToArray();
            Assert.Equal(c.Strength,members.Length);
            var musician = Assert.Single(members, s => s.Post is CompanyPost.Drummer or CompanyPost.Fifer);
            Assert.Equal(id.EndsWith("_grenadiers") ? CompanyPost.Fifer : CompanyPost.Drummer, musician.Post);
            Assert.Single(members, s => s.Post == CompanyPost.Captain);
            Assert.Single(members, s => s.Post == CompanyPost.Lieutenant);
            Assert.Single(members, s => s.Post == CompanyPost.RearSergeant);
            var rows=members.GroupBy(s=>Math.Round(s.Position.Dot(forward),5)).OrderByDescending(g=>g.Key).ToArray();
            Assert.Equal(3,rows.Length);
            var front=rows[0].OrderBy(s=>s.Position.Dot(side)).ToArray();
            Assert.Equal(CompanyPost.LeftSergeant,front[c.Index==2 ? 1 : 0].Post);
            Assert.Equal(CompanyPost.CentreSergeant,front[(front.Length+1)/2].Post);
            Assert.Equal(5,rows[2].Count());
            var rear=rows[2].OrderBy(s=>s.Position.Dot(side)).ToArray();
            Assert.Contains(musician, rear);
            if (c.Index is 1 or 2)
            {
                var flag=c.Index==1 ? front[^1] : front[0];
                Assert.Equal(c.Index==1 ? CompanyPost.FactionEnsign : CompanyPost.BattalionEnsign,flag.Post);
                var guard=Assert.Single(rows[1],s=>s.Post==CompanyPost.ColourSergeant);
                Assert.Equal(flag.Position.Dot(side),guard.Position.Dot(side),5);
                Assert.Equal(c.Index==1 ? CompanyPost.LieutenantColonel : CompanyPost.Adjutant,
                    (c.Index==1 ? rear[^1] : rear[0]).Post);
            }
            else Assert.Equal(CompanyPost.Major,(c.Index==0 ? rear[0] : rear[^1]).Post);
            Assert.Equal(1.90,rows[1].Key-rows[2].Key,4);
            Assert.All(members,s=>Assert.True(c.Rect.Contains(s.Position) && u.Rect.Contains(s.Position)));
        }
        b.Step();
        Assert.InRange((u.Position-new Vec2(350,300)).Length,0,1e-8);
    }

    [Fact]
    public void CompanyPostsFollowTheLineThroughAMarchAndQuarterTurn()
    {
        var b=Line();
        var march=b.March(0)!;
        var before=march.Snapshot();
        var start=b.Unit(0)!.Position;
        var end=new Vec2(430,360);
        b.Issue(new(0,new(OrderKind.Move,end,Facing:Math.PI/2)));
        for (int i=0;i<1200;i++) b.Step();
        Assert.All(b.Unit(0)!.Companies!,c=>Assert.True(c.Formed));
        foreach (var s in march.Snapshot().Where(s=>s.Post!=CompanyPost.Private))
        {
            var home=before[s.Identity];
            var offset=home.Position-start;
            Assert.Equal(home.Post,s.Post);
            Assert.InRange((s.Position-end-new Vec2(-offset.Y,offset.X)).Length,0,.1);
        }
    }

    [Fact]
    public void CasualtiesDoNotPromoteOtherSoldiersOnRedirectOrReform()
    {
        var b=Line();
        var m=b.March(0)!;
        var original=m.Snapshot();
        int fallen=original.First(s=>s.Post==CompanyPost.Captain).Identity;
        Assert.True(m.RemoveSoldier(fallen));
        b.Unit(0)!.Strength--;
        foreach (var formation in new[]{Formation.Column,Formation.Square,Formation.Line})
        {
            b.Issue(new(0,Formation:formation));
            for(int i=0;i<1000;i++) b.Step();
            Assert.Equal(formation,b.Unit(0)!.Formation);
            var survivors=m.Snapshot();
            Assert.Equal(239,survivors.Length);
            Assert.Equal(3,survivors.Count(s=>s.Post==CompanyPost.Captain));
            Assert.All(survivors,s=>Assert.Equal(original[s.Identity].Post,s.Post));
        }
        Assert.All(b.Unit(0)!.Companies!,c=>Assert.True(c.Formed));
    }

    [Theory]
    [InlineData("cavalry")]
    [InlineData("commonwealth_militia")]
    public void OtherRegimentsKeepTheirExistingModels(string id) =>
        Assert.All(Line(id).March(0)!.Snapshot(),s=>Assert.Equal(CompanyPost.Private,s.Post));
}
