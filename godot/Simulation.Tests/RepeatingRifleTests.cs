using Quiberon.Simulation;
using Xunit;

public class RepeatingRifleTests
{
    private const string Jagers = "austrian_girardoni_jagers";

    [Fact]
    public void FullDetachmentFiresTwentyRoundsPerRifleThenReloadsInTheSameStagger()
    {
        var scenario=CombatScenarios.Get("girardoni-drill") with { MoraleEnabled=false };
        var battle=scenario.Create();
        var jagers=battle.Units[0];
        Assert.Equal(1200,jagers.MagazineRounds);
        for(int tick=0;tick<400;tick++)
        {
            scenario.IssueScheduled(battle);
            battle.Step();
            Assert.Equal(3*(tick+1),jagers.RepeatingFire!.RoundsFired);
            Assert.Equal(1200-3*(tick+1),jagers.MagazineRounds);
            Assert.Equal(Math.Max(0,3*(tick-379)),jagers.ReloadingRifles);
        }
        Assert.Equal(0,battle.Snapshot().Units[0].MagazineRounds);
        Assert.Equal(60,battle.Snapshot().Units[0].ReloadingRifles);
        battle.Issue(new(jagers.Id,new(OrderKind.HoldFire)));
        while(battle.Tick<780 && battle.Result is null)battle.Step();
        Assert.Equal(780,battle.Tick);
        Assert.Equal(0,jagers.MagazineRounds);
        battle.Step();
        Assert.Equal(60,jagers.MagazineRounds);
        Assert.Equal(57,jagers.ReloadingRifles);
        Assert.Equal(1200,jagers.RepeatingFire!.RoundsFired);
        battle.Issue(new(jagers.Id,new(OrderKind.ResumeFire)));
        battle.Step();
        Assert.Equal(1203,jagers.RepeatingFire.RoundsFired);
        Assert.Equal(117,jagers.MagazineRounds);
    }

    [Fact]
    public void PausingFirePreservesEachMagazineAndDoesNotSynchronizeTheRifles()
    {
        var battle=CombatScenarios.Get("girardoni-drill").Create();
        var jagers=battle.Units[0];
        battle.Issue(new(jagers.Id,new(OrderKind.FireAt,TargetId:1)));
        battle.Issue(new(1,new(OrderKind.HoldFire)));
        for(int i=0;i<25;i++)battle.Step();
        Assert.Equal(1125,jagers.MagazineRounds);
        battle.Issue(new(jagers.Id,new(OrderKind.HoldFire)));
        for(int i=0;i<60;i++)battle.Step();
        Assert.Equal(1125,jagers.MagazineRounds);
        battle.Issue(new(jagers.Id,new(OrderKind.ResumeFire)));
        battle.Step();
        Assert.Equal(1122,jagers.MagazineRounds);
    }

    [Fact]
    public void NearbyScythemenCanRoutUnsupportedJagersWithoutAttacking()
    {
        var jagers=new Regiment(0,0,"Jägers",Archetypes.Get(Jagers),new(350,350));
        var scythemen=new Regiment(1,1,"Scythemen",Archetypes.Get("commonwealth_scythemen"),new(455,350),Math.PI);
        var battle=new BattleSimulation([jagers,scythemen],new(){CombatEnabled=true,MoraleEnabled=true,SpecialistsEnabled=true});
        battle.Issue(new(jagers.Id,new(OrderKind.HoldFire)));
        while(jagers.State!=MoraleState.Routing && battle.Tick<2300)battle.Step();
        Assert.Equal(MoraleState.Routing,jagers.State);
        Assert.Equal(60,jagers.Strength);
        Assert.Null(jagers.LastAttackerId);
        Assert.Equal(0,scythemen.DamageInflicted);
        Assert.Contains("outnumbered nearby",jagers.StateReason);
        Assert.InRange(battle.Time,174,175);
    }

    [Fact]
    public void GirardoniIsMoreAccurateInsideItsShorterRange()
    {
        var a=new Regiment(0,0,"Jägers",Archetypes.Get(Jagers),new(350,350));
        var b=new Regiment(1,1,"Musket infantry",Archetypes.Get("infantry"),new(465,350),Math.PI);
        var battle=new BattleSimulation([a,b],new(){CombatEnabled=true,SpecialistsEnabled=true});
        Assert.Equal("Austria",a.Archetype.Faction);
        Assert.Equal(Formation.Skirmish,a.Formation);
        var musket=new Regiment(0,0,"Musket infantry",Archetypes.Get("infantry"),a.Position);
        var comparison=new BattleSimulation([musket,new Regiment(1,1,"Same target",b.Archetype,b.Position,Math.PI)],
            new(){CombatEnabled=true,SpecialistsEnabled=true});
        var rifleVolley=battle.Combat.CalculateVolley(a,b);
        var musketVolley=comparison.Combat.CalculateVolley(musket,comparison.Units[1]);
        Assert.True(rifleVolley.Probability>musketVolley.Probability);
        Assert.True(rifleVolley.Shots<musketVolley.Shots);
        Assert.True(battle.Combat.CanFire(a,b));
        Assert.True(battle.Combat.Fire(a,b));
        Assert.Equal(rifleVolley.Probability,a.LastVolleyProbability,10);
        Assert.InRange(a.LastVolleyProbability / musketVolley.Probability,1,1.65);
        b.Position=new(466,350);
        Assert.False(battle.Combat.CanFire(a,b));
        Assert.True(battle.Combat.CanFire(b,a));
    }

    [Fact]
    public void AutonomousJagersDoNotCloseWhileReloading()
    {
        var a=new Regiment(0,0,"Jägers",Archetypes.Get(Jagers),new(350,350));
        var b=new Regiment(1,1,"Musket infantry",Archetypes.Get("infantry"),new(450,350),Math.PI);
        var battle=new BattleSimulation([a,b],new(){CombatEnabled=true,SpecialistsEnabled=true,AiEnabled=true});
        battle.Ai.ConfigureArmy(0,"balanced");
        Assert.NotNull(battle.Ai.Skirmish(a,b));
        var weapon=a.Archetype.Weapon!;
        a.RepeatingFire=new(weapon,a.Strength,0,20);
        for(int tick=0;tick<400;tick++)a.RepeatingFire.Fire(a.Strength,tick,20,400);
        Assert.Equal(0,a.RepeatingFire.Advance(a.Strength,400).Rounds);
        battle.Combat.AdvanceReload(a);
        Assert.Null(battle.Ai.Skirmish(a,b));
        b.Position=new(405,350);
        Assert.True(battle.Ai.Skirmish(a,b)!.Value.X<a.Position.X);
    }
}
