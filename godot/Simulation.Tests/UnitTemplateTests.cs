using Quiberon.Simulation;
using Xunit;

public class UnitTemplateTests
{
    static RegimentArchetype Example(string source="infantry") =>
        UnitTemplates.Copy(Archetypes.Get(source),UnitTemplates.NewId(),"Żółty "+source);

    [Fact]
    public void AllOfficialStartingPointsCanBeCopiedPreviewedAndDeployed()
    {
        foreach(var original in Archetypes.All)
        {
            var a=Example(original.Id);
            var copy=UnitTemplates.Import(UnitTemplates.Export(a));
            Assert.Equal(original.Id,copy.VisualProfile);
            Assert.Equal(a.Name,copy.DisplayName);
            Assert.False(copy.CampaignCore);
            var scenario=CombatScenarios.Get("scythemen-test:"+copy.Id,[copy]);
            foreach(var formation in copy.Formations)
            {
                scenario.Units[0]=scenario.Units[0] with {Formation=formation};
                var battle=scenario.Create();
                Assert.Equal(a.Strength,battle.Units[0].Strength);
                battle.Step();
            }
        }
    }

    [Fact]
    public void InvalidOrConflictingUnitsCannotShadowOfficials()
    {
        var a=Example();
        foreach(var bad in new[]{a with{Id="infantry"},a with{Id="custom_../escape"}, a with{CampaignCore=true},
            a with{Strength=0},a with{Trait="rapid"},a with{Weapon=Example("austrian_girardoni_jagers").Weapon},a with{VisualProfile="cavalry"},a with{Weapon=null},
            a with{Weapon=a.Weapon! with{ReloadSeconds=0}},a with{Formations=[Formation.Skirmish]},
            Example("artillery") with{Guns=0},Example("hanover_rocket_artillery") with{CanisterRange=20}})
            Assert.Throws<ArgumentException>(()=>UnitTemplates.Validate(bad));
        Assert.Throws<ArgumentException>(()=>UnitTemplates.CheckSet([a,a]));
        Assert.Throws<ArgumentException>(()=>UnitTemplates.Import("{\"version\":2}"));
        Assert.Throws<ArgumentException>(()=>Archetypes.Get(a.Id));
    }

    [Fact]
    public void SavedBattleAndNativeReplayOwnTheirTemplates()
    {
        var dir=Directory.CreateTempSubdirectory();
        try
        {
            var library=new UnitLibrary(dir.FullName);
            var a=Example() with {Strength=180,MeleeSkill=12};
            library.Save(a);
            File.WriteAllText(Path.Combine(dir.FullName,"custom_bad.json"),"oops");
            var warnings=new List<string>();
            var config=new BattleConfiguration{Templates=library.Read(warnings.Add),Blue=new(){[a.Id]=1},
                Red=new(){["infantry"]=1},Symmetric=false}.Prepare();
            Assert.Single(warnings);
            var file=config.ToJson();
            library.Save(a with {Strength=64});
            Assert.Equal(64,Assert.Single(library.Read()).Strength);
            library.Delete(a.Id);
            Assert.Empty(library.Read());
            var recorder=new ReplayRecorder(BattleConfiguration.Parse(file).Prepare().Scenario(),1);
            for(int i=0;i<12;i++) recorder.Step();
            var replay=Path.Combine(dir.FullName,"test.qbr");
            recorder.Export().Save(replay);
            var player=new ReplayPlayer(ReplayFile.Load(replay));
            while(player.Step()){}
            Assert.Equal(12,player.LastMatchingTick);
            Assert.Equal(180,player.Battle.Units[0].Strength);
            Assert.Equal(12,player.Battle.Units[0].Archetype.MeleeSkill);
        }
        finally{dir.Delete(true);}
    }

    [Theory]
    [InlineData("infantry",4)]
    [InlineData("infantry",193)]
    [InlineData("cavalry",101)]
    [InlineData("artillery",36)]
    [InlineData("austrian_girardoni_jagers",40)]
    public void CustomStrengthAndStartingFormationReachTheSimulation(string source,int strength)
    {
        var a=Example(source) with {Strength=strength};
        if(a.Formations.Contains(Formation.Column)) a=a with {DefaultFormation=Formation.Column};
        var configuration=new BattleConfiguration{Templates=[a],Blue=new(){[a.Id]=1},
            Red=new(){[a.Id]=1}}.Prepare();
        var scenario=BattleConfiguration.Parse(configuration.ToJson()).Scenario();
        var battle=scenario.Create();
        for(int tick=0;tick<20;tick++) battle.Step();
        Assert.Equal(strength,battle.InspectFighters(0).Length);
        Assert.Equal(a.DefaultFormation,battle.Units[0].Formation);
    }

    [Fact]
    public void DraftCanFaceOriginalInLabAndUsesActualDuelRules()
    {
        var a=Example() with {MeleeSkill=13};
        var enemy=Archetypes.Get("infantry");
        var fresh=UnitTemplates.PreviewDuel(a,enemy,100,0,MoraleState.Steady,100,0,MoraleState.Steady);
        var tired=UnitTemplates.PreviewDuel(a,enemy,40,80,MoraleState.Shaken,100,0,MoraleState.Steady);
        Assert.True(fresh.Chance>fresh.CounterChance && tired.Chance<fresh.Chance);
        Assert.Single(MatchupTrial.Run(new(a.Id,MatchupBehaviour.Melee),new(enemy.Id,MatchupBehaviour.Melee),30,"Open Field",1,templates:[a]));
    }
}
