using System.Text.Json;
using Quiberon.Simulation;
using Xunit;

public class ArtilleryTests
{
    static Rules Ruleset()=>new(){CombatEnabled=true,MoraleEnabled=true,CavalryEnabled=true,ArtilleryEnabled=true,SpecialistsEnabled=true,Width=1400,Height=1000};
    static Regiment Unit(int id,string type,double x,double y=300,int army=0)=>new(id,army,type,Archetypes.Get(type),new(x,y),army==0?0:Math.PI);
    static BattleSimulation Battle(string type="artillery",TerrainMap? terrain=null)=>new([Unit(0,type,300),Unit(1,"infantry",620,army:1)],Ruleset(),terrain,17);
    [Theory]
    [InlineData(false, false, 1, 2)]
    [InlineData(false, true, 1, 0)]
    [InlineData(false, false, 2.5, 0)]
    [InlineData(true, false, 1, 2)]
    [InlineData(true, true, 1, 0)]
    [InlineData(true, false, 2.5, 0)]
    public void RoundShotRemovesOnlyTheSoldiersItIntersects(bool campaign, bool betweenFiles, double height, int losses)
    {
        var battle = campaign
            // Keep the campaign mission and roster. Use level ground to isolate the shot.
            ? (CampaignSession.New(1796).PrepareBattle() with { Terrain = null }).Create(useAiDeployment: false)
            : new ScenarioDefinition
        {
            Width = 1000, Height = 600, FlexibleCustomMovement = true, BattalionCompanies = true,
            CombatEnabled = true, ArtilleryEnabled = true, MoraleEnabled = true,
            Units = [new() { Id = 0, Archetype = "artillery", Position = new(200, 300) },
                new() { Id = 1, Position = new(500, 300) }]
        }.Create();
        var target = campaign ? battle.Units.First() : battle.Unit(1)!;
        var battery = battle.Units.First(u => u.Army == target.Army && u.Archetype.Category == UnitCategory.Artillery);
        var before = battle.Snapshot().Units.Single(u => u.Id == target.Id).MarchSoldiers!;
        double file = before[2].Position.Y + (betweenFiles ? .38 : 0);
        battle.Artillery.Add(new() { OwnerId = battery.Id, Position = new(target.Position.X - 40, file),
            Velocity = new(1000, 0), Height = height });
        battle.Artillery.Update();

        var after = battle.Snapshot().Units.Single(u => u.Id == target.Id).MarchSoldiers!;
        Assert.Equal(before.Length - losses, target.Strength);
        Assert.Equal(before.Where(s => losses == 0 || Math.Abs(s.Position.Y - file) > .001), after);
        Assert.Equal(losses, battle.Metrics.FriendlyFireHits);
        Assert.Equal(losses, battle.Metrics.ProjectileHits);
    }

    [Fact]
    public void GunTeamsTakeIndependentRoutesAndRegroupInTheirBatterySlots()
    {
        var building = new BuildingDefinition("barn", new(310, 325), 0, 18, 24, 4, 6);
        var battle = new ScenarioDefinition
        {
            Width = 900, Height = 650, FlexibleCustomMovement = true, ArtilleryEnabled = true,
            Terrain = new([], [], new(Buildings: [building])),
            Units = [new() { Id = 0, Archetype = "artillery", Position = new(220, 325) }]
        }.Create();
        var goal = new Vec2(415, 325);
        var unit = battle.Unit(0)!;
        var slots = battle.PreviewFlexibleMarch(0, goal, 0)!.Slots;
        battle.Issue(new(0, new(OrderKind.Move, goal, Facing: 0)));
        var routes = new int[6];
        RegimentSnapshot state = default;
        for (int tick = 0; tick < 2400; tick++)
        {
            battle.Step();
            state = battle.Snapshot().Units[0];
            var guns = state.MarchSoldiers!;
            foreach (var gun in guns)
                if (Math.Abs(gun.Position.X - 310) < 10) routes[gun.Identity] = Math.Sign(gun.Position.Y - 325);
            foreach (var crew in state.BatteryCrew!)
            {
                var gun = guns[crew.Identity % guns.Length];
                Assert.InRange((crew.Position - gun.Position).Length, 0, 5);
                Assert.False(battle.Terrain.Environment.Farm.BlocksFootpath(crew.Position, crew.Position, .27));
            }
            if (state.MarchDestination is null && (state.Position - goal).Length < .01) break;
        }
        Assert.Contains(-1, routes);
        Assert.Contains(1, routes);
        Assert.All(routes, direction => Assert.NotEqual(0, direction));
        Assert.InRange((state.Position - goal).Length, 0, .01);
        Assert.Null(state.MarchDestination);
        Assert.All(state.MarchSoldiers!, gun =>
            Assert.InRange((gun.Position - slots[gun.Identity]).Length, 0, .01));
        Assert.Equal(48, state.BatteryCrew!.Length);
    }

    [Fact]
    public void BatteryRoundShotSeparatelyHitsCrewsAndGuns()
    {
        var battle = new ScenarioDefinition
        {
            FlexibleCustomMovement = true, CombatEnabled = true, ArtilleryEnabled = true,
            Units =
            [
                new() { Id = 0, Position = new(200, 300), Archetype = "artillery" },
                new() { Id = 1, Army = 1, Position = new(500, 300), Archetype = "commonwealth_field_artillery" }
            ]
        }.Create();
        var battery = battle.Unit(1)!;
        var original = battle.Snapshot().Units[1];
        var guns = original.MarchSoldiers!;
        var crew = original.BatteryCrew!;
        Assert.Equal(6, guns.Length);
        Assert.Equal(48, crew.Length);
        Assert.Equal(48, crew.Select(soldier => soldier.Position).Distinct().Count());

        void Shoot(Vec2 start, double height, Vec2 velocity)
        {
            var shot = battle.Artillery.Add(new() { OwnerId = 0, Position = start, Height = height, Velocity = velocity });
            battle.Artillery.AdvancePiece(shot, .02, terrainEnabled: false);
        }

        var gun = guns[0];
        var gap = (gun.Position + guns[1].Position) / 2;
        Shoot(gap + new Vec2(2.2, 0), 1.0, new(-50, 0));
        Shoot(gun.Position + new Vec2(2.2, 0), 2.5, new(-50, 0));
        Assert.Equal(0, battle.Metrics.ProjectileHits);
        var victim = crew[0];
        Shoot(victim.Position + new Vec2(-.5, 0), 1.8, new(40, 0));
        Assert.Equal(47, battery.Strength);
        Assert.Equal(6, battery.AvailableGuns);
        Assert.Equal(crew.Skip(1), battle.Snapshot().Units[1].BatteryCrew!);

        foreach (var equipment in guns)
            Shoot(equipment.Position + new Vec2(2.2, 0), 1.2, new(-50, 0));
        Assert.Equal(0, battery.AvailableGuns);
        Assert.Equal(47, battery.Strength);
        Assert.False(battle.Combat.Fire(battery, battle.Unit(0)!));
        Assert.True(battle.UsesFlexibleMarch(1));
        Assert.Equal(47, battle.Snapshot().Units[1].BatteryCrew!.Length);
    }

    [Fact]
    public void HanoverBatteryFiresRocketsBeyondConventionalArtilleryRange()
    {
        var battle=new BattleSimulation([Unit(0,"hanover_rocket_artillery",300),Unit(1,"infantry",850,army:1)],Ruleset());
        var battery=battle.Units[0];
        var horse=Archetypes.Get("french_horse_artillery");
        Assert.Equal("Hanover",battery.Archetype.Faction);
        Assert.Equal(UnitCategory.Artillery,battery.Archetype.Category);
        Assert.True(battery.Archetype.Speed>horse.Speed);
        Assert.True(battery.MaximumStrength<horse.Strength);
        Assert.True(battle.Combat.Fire(battery,battle.Units[1]));
        Assert.All(battle.Artillery.Snapshot(),shot=>Assert.Equal("rocket",shot.Type));
        Assert.NotEmpty(battle.Artillery.Projectiles);
    }

    [Fact]
    public void RocketGroundBurstShocksBothSidesWithoutRicocheting()
    {
        var battle=new BattleSimulation(
            [Unit(0,"hanover_rocket_artillery",300),Unit(1,"infantry",500,267,1),
             Unit(2,"infantry",500,333),Unit(3,"infantry",720,300,1)],Ruleset(),seed:17);
        var rocket=battle.Artillery.Add(new(){Type="rocket",OwnerId=0,Position=new(490,300),
            Velocity=new(100,0),Height=1,VerticalSpeed=-10});
        var initialMorale=battle.Units[1].Morale;
        battle.Artillery.Update();
        Assert.Empty(battle.Artillery.Projectiles);
        Assert.Equal(0,rocket.Bounces);
        Assert.Single(battle.Events,e=>e.Kind=="rocket_burst");
        foreach(var unit in battle.Units.Skip(1).Take(2))
        {
            Assert.InRange(unit.MaximumStrength-unit.Strength,1,4);
            Assert.True(initialMorale-unit.Morale>=8);
        }
        Assert.Equal(battle.Units[3].MaximumStrength,battle.Units[3].Strength);
        Assert.Equal(initialMorale,battle.Units[3].Morale);
        Assert.Equal(1,battle.Metrics.FriendlyFireHits);
    }

    [Fact]
    public void LicorneShellClearsRidgeThatStopsAFieldGunRound()
    {
        var terrain=new TerrainMap(hills:[new(430,350,42,190,24,true)]);
        BattleSimulation Battery(string type)=>new(
            [Unit(0,type,280,350),Unit(1,"infantry",620,350,1)],Ruleset(),terrain,
            random:new TapeRandom(Enumerable.Repeat(.5,100).ToArray()));
        var licorne=Battery("russian_licorne");
        var field=Battery("artillery");
        licorne.Artillery.Launch(licorne.Units[0],licorne.Units[1]);
        field.Artillery.Launch(field.Units[0],field.Units[1]);
        for(int tick=0;tick<100;tick++)
        {
            licorne.Artillery.Update();
            field.Artillery.Update();
        }
        var burst=Assert.Single(licorne.Events,e=>e.Kind=="shell_burst");
        Assert.InRange(burst.Position.X,600,625);
        Assert.InRange(licorne.Units[1].MaximumStrength-licorne.Units[1].Strength,1,8);
        Assert.Equal(0,licorne.Metrics.ProjectileBounces);
        Assert.Contains(field.Events,e=>e.Kind=="projectile_bounce" && e.Position.X<430);
    }

    [Theory]
    [InlineData(95,"canister")]
    [InlineData(96,"shell")]
    [InlineData(400,"shell")]
    [InlineData(401,null)]
    public void LicorneUsesCanisterUpCloseAndHasShorterReachThanFieldArtillery(double range,string? ammunition)
    {
        var battle=new BattleSimulation(
            [Unit(0,"russian_licorne",280),Unit(1,"infantry",280+range,army:1)],Ruleset());
        var battery=battle.Units[0];
        var field=Archetypes.Get("artillery");
        Assert.Equal("Russia",battery.Archetype.Faction);
        Assert.Equal(UnitCategory.Artillery,battery.Archetype.Category);
        Assert.True(battery.Archetype.Speed>field.Speed);
        Assert.True(battery.Archetype.SetupSeconds<field.SetupSeconds);
        Assert.True(battery.Archetype.Weapon!.Range<field.Weapon!.Range);
        Assert.Equal(ammunition is not null,battle.Combat.Fire(battery,battle.Units[1]));
        if(ammunition is null)Assert.Empty(battle.Artillery.Projectiles);
        else
        {
            Assert.NotEmpty(battle.Artillery.Projectiles);
            Assert.All(battle.Artillery.Projectiles,shot=>Assert.Equal(ammunition,shot.Type));
        }
    }

    [Theory]
    [InlineData("artillery")]
    [InlineData("french_horse_artillery")]
    [InlineData("commonwealth_field_artillery")]
    [InlineData("russian_licorne")]
    public void CannonBatteriesCanSelectEitherProjectileType(string archetype)
    {
        var battery=Unit(0,archetype,280);
        var target=Unit(1,"infantry",350,army:1);
        var battle=new BattleSimulation([battery,target],Ruleset());
        int guns=battery.AvailableGuns;
        battle.Issue(new(target.Id,new(OrderKind.HoldFire)));
        battle.Issue(new(0,Ammunition:ArtilleryAmmunition.RoundShot));
        battle.Step();
        Assert.Equal(guns,battle.Artillery.Projectiles.Count);
        Assert.All(battle.Artillery.Projectiles,p=>Assert.Equal("round_shot",p.Type));
        double reload=battery.ReloadLeft;

        battle.Issue(new(0,Ammunition:ArtilleryAmmunition.Canister));
        battle.Step();
        Assert.Equal(ArtilleryAmmunition.Canister,battle.Snapshot().Units[0].Abilities!.Ammunition);
        Assert.Equal(95,battle.Snapshot().Units[0].WeaponRange);
        Assert.Equal(reload-Rules.Dt,battery.ReloadLeft,8);
        Assert.All(battle.Artillery.Projectiles,p=>Assert.Equal("round_shot",p.Type));
        battery.ReloadLeft=0;
        Assert.True(battle.Combat.Fire(battery,target));
        Assert.Equal(guns*8,battle.Artillery.Projectiles.Count(p=>p.Type=="canister"));
    }

    [Fact]
    public void CanisterCannotFireBeyondItsRangeAndRocketAmmunitionIsFixed()
    {
        var battery=Unit(0,"artillery",280);
        var target=Unit(1,"infantry",390,army:1);
        var rockets=Unit(2,"hanover_rocket_artillery",280,500);
        var battle=new BattleSimulation([battery,target,rockets],Ruleset());
        int? targetBefore=battery.Order.TargetId;
        battle.Issue(new(0,Ammunition:ArtilleryAmmunition.Canister));
        battle.Issue(new(2,Ammunition:ArtilleryAmmunition.Canister));
        battle.Step();
        Assert.Equal(targetBefore,battery.Order.TargetId);
        Assert.False(battle.Combat.CanFire(battery,target));
        Assert.Equal(0,battery.ReloadLeft);
        Assert.Equal(ArtilleryAmmunition.Automatic,rockets.Ammunition);
        Assert.False(rockets.CanSelectAmmunition);
        battle.Issue(new(0,Ammunition:ArtilleryAmmunition.RoundShot));
        battle.Step();
        Assert.Contains(battle.Artillery.Projectiles,p=>p.OwnerId==battery.Id && p.Type=="round_shot");
    }

    [Fact]
    public void LicorneShellSplashCanHitAlliesAndAiAvoidsAnOccupiedImpactArea()
    {
        var battle=new BattleSimulation(
            [Unit(0,"russian_licorne",280),Unit(1,"infantry",510,290,1),
             Unit(2,"infantry",515,331),Unit(3,"infantry",700,300,1)],Ruleset(),
            random:new TapeRandom(Enumerable.Repeat(.5,100).ToArray()));
        Assert.True(battle.Ai.UnsafeShot(battle.Units[0],battle.Units[1]));
        var shell=battle.Artillery.Add(new(){Type="shell",OwnerId=0,Position=new(490,300),
            Velocity=new(60,0),Height=1,VerticalSpeed=-6});
        for(int tick=0;tick<5;tick++)battle.Artillery.Update();
        Assert.Single(battle.Events,e=>e.Kind=="shell_burst");
        Assert.Equal(0,shell.Bounces);
        Assert.Equal(1,battle.Metrics.FriendlyFireHits);
        Assert.True(battle.Units[2].Strength<battle.Units[2].MaximumStrength);
        Assert.Equal(battle.Units[3].MaximumStrength,battle.Units[3].Strength);
    }

    static string Fixture(string name)=>Path.Combine(AppContext.BaseDirectory,"artillery_fixtures",name+".json");
    public static IEnumerable<object[]> Physics=>JsonDocument.Parse(File.ReadAllText(Fixture("physics"))).RootElement.EnumerateArray().Select(r=>new object[]{r.GetProperty("name").GetString()!,r.GetRawText()});
    public static IEnumerable<object[]> Stress=>JsonDocument.Parse(File.ReadAllText(Fixture("stress"))).RootElement.EnumerateArray().Select(r=>new object[]{r.GetProperty("name").GetString()!,r.GetRawText()});
    // Python stress references retain the legacy .75 m contact/release rule.
    [Theory,MemberData(nameof(Stress))]public void PythonCombinedArmsStressStatesAndRandomStreamMatch(string name,string json){using var d=JsonDocument.Parse(json);var definition=d.RootElement.GetProperty("input").Deserialize<ScenarioDefinition>(ScenarioJson.Options)!;var b=(definition with {MeleeDisengageDistance=.75}).CreatePythonArtilleryReference();for(int i=0;i<700;i++){definition.IssueScheduled(b);b.Step();}using var actual=JsonDocument.Parse(JsonSerializer.Serialize(new{finalStates=b.Units.Select(u=>new{id=u.Id,position=u.Position,strength=u.Strength,morale=u.Morale,cohesion=u.Cohesion,state=u.State.ToString().ToLowerInvariant(),withdrawn=u.Withdrawn}),draws=b.Random.Draws},ScenarioJson.Options));CombatReferenceTests.Compare(d.RootElement.GetProperty("expected"),actual.RootElement,name);Assert.True(b.Metrics.ArtilleryShots>0 && b.Metrics.ProjectileHits>0);}
    [Fact]public void BallisticNormKeepsPythonIntegerSubstepBoundaries(){using var d=JsonDocument.Parse(File.ReadAllText(Fixture("norms")));foreach(var row in d.RootElement.EnumerateArray()){double length=ArtillerySystem.Length(new(row.GetProperty("x").GetDouble(),row.GetProperty("y").GetDouble()));Assert.Equal(row.GetProperty("length").GetDouble(),length);Assert.Equal(row.GetProperty("pieces").GetInt32(),(int)Math.Ceiling(length*.1/2));}}
    [Theory,MemberData(nameof(Physics))] public void UnchangedPythonProjectileTraceMatches(string name,string json)
    {
        using var d=JsonDocument.Parse(json);var root=d.RootElement;
        var def=JsonSerializer.Deserialize<ScenarioDefinition>(root.GetProperty("input").GetRawText(),ScenarioJson.Options)!;var b=def.CreatePythonArtilleryReference();
        var initial=root.GetProperty("initial");var p=b.Artillery.Add(new(){OwnerId=0,Position=initial.GetProperty("position").Deserialize<Vec2>(ScenarioJson.Options),Velocity=initial.GetProperty("velocity").Deserialize<Vec2>(ScenarioJson.Options),Height=initial.GetProperty("height").GetDouble(),VerticalSpeed=initial.GetProperty("verticalSpeed").GetDouble()});
        foreach(var expected in root.GetProperty("frames").EnumerateArray())
        {
            b.Artillery.Update();
            var result=new{tick=expected.GetProperty("tick").GetInt32(),projectile=new{position=p.Position,velocity=p.Velocity,height=p.Height,verticalSpeed=p.VerticalSpeed,energy=p.Energy,age=p.Age,bounces=p.Bounces,hitIds=p.HitIds.Order().ToArray()},active=b.Artillery.Projectiles.Contains(p),strengths=b.Units.Select(u=>u.Strength),morale=b.Units.Select(u=>u.Morale),cohesion=b.Units.Select(u=>u.Cohesion),draws=b.Random.Draws};
            using var actual=JsonDocument.Parse(JsonSerializer.Serialize(result,ScenarioJson.Options));CombatReferenceTests.Compare(expected,actual.RootElement,name);
        }
    }
    [Theory][InlineData("open-shot")][InlineData("prussian-drill")][InlineData("rifle-engagement")][InlineData("woodland-specialists")][InlineData("grenadier-support")]
    public void CompletePythonBattleTraceMatches(string name)
    {
        using var document=JsonDocument.Parse(File.ReadAllText(Fixture(name+"-trace")));var root=document.RootElement;
        var data=root.GetProperty("input").Deserialize<ScenarioDefinition>(ScenarioJson.Options)!;var b=data.CreatePythonArtilleryReference();var frames=new List<object>();
        while(true){if(data.SampleTicks.Contains(b.Tick))frames.Add(new{tick=b.Tick,units=b.Units.Select(u=>new{id=u.Id,position=u.Position,facing=u.Facing,strength=u.Strength,morale=u.Morale,cohesion=u.Cohesion,reloadLeft=u.ReloadLeft}).ToArray(),projectiles=b.Artillery.Snapshot()});if(b.Tick>=200)break;data.IssueScheduled(b);b.Step();}
        using var actual=JsonDocument.Parse(JsonSerializer.Serialize(new{frames,draws=b.Random.Draws},ScenarioJson.Options));CombatReferenceTests.Compare(root.GetProperty("frames"),actual.RootElement.GetProperty("frames"),name);Assert.Equal(root.GetProperty("draws").GetInt64(),b.Random.Draws);
    }
    [Theory][InlineData(48,6)][InlineData(24,3)][InlineData(1,1)][InlineData(0,0)]
    public void OperationalGunsFollowCrewStrength(int strength,int expected){var b=Battle();b.Units[0].Strength=strength;Assert.Equal(expected,b.Units[0].AvailableGuns);}
    [Fact]public void FiringIsPhysicalNotInstantDamageAndSnapshotsAreCopies(){var b=Battle();var target=b.Units[1];Assert.True(b.Combat.Fire(b.Units[0],target));Assert.Equal(240,target.Strength);var snapshot=b.Snapshot();var first=snapshot.Projectiles![0];var original=b.Artillery.Projectiles[0].Position;b.Artillery.Update();Assert.Equal(original,first.Position);Assert.NotEqual(first.Position,b.Artillery.Projectiles[0].Position);Assert.All(b.Events,e=>Assert.Equal(e.Tick*Rules.Dt,e.Time,8));}
    [Fact]public void SalvoHasStableIndependentIdsAndCrewSupportedGuns(){var b=Battle();b.Units[0].Strength=24;b.Artillery.Salvo(b.Units[0],b.Units[1]);Assert.Equal(3,b.Artillery.Projectiles.Count);Assert.Equal(new long[]{0,1,2},b.Artillery.Projectiles.Select(p=>p.Id));Assert.Equal(3,b.Artillery.Projectiles.Select(p=>p.Position).Distinct().Count());Assert.All(b.Artillery.Projectiles,p=>Assert.Equal(100,p.Velocity.Length,9));}
    [Fact]public void BallOverheadCannotDamageAndSweptShotCannotTunnel(){var b=Battle();var u=b.Units[1];var p=b.Artillery.Add(new(){OwnerId=0,Position=new(560,300),Velocity=new(1000,0),Height=30});b.Artillery.AdvancePiece(p,.1,false);Assert.Equal(240,u.Strength);p.Position=new(560,300);p.Height=1;p.HitIds.Clear();b.Artillery.AdvancePiece(p,.1,false);Assert.True(u.Strength<240);}
    [Fact]public void PenetratesMultipleFormationsButNeverDamagesSameFormationTwice(){var b=new BattleSimulation([Unit(0,"artillery",300),Unit(1,"infantry",430,army:1),Unit(2,"infantry",470,army:1)],Ruleset(),random:new TapeRandom(Enumerable.Repeat(.5,100).ToArray()));var p=b.Artillery.Add(new(){OwnerId=0,Position=new(400,300),Velocity=new(1000,0),Height=1});b.Artillery.AdvancePiece(p,.1,false);Assert.Equal(2,p.HitIds.Count);Assert.Equal(.5625,p.Energy,10);Assert.True(b.Units[1].Strength< b.Units[2].Strength);var old=b.Units[1].Strength;p.Position=new(400,300);p.Height=1;b.Artillery.AdvancePiece(p,.1,false);Assert.Equal(old,b.Units[1].Strength);}
    [Fact]public void FriendlyFireUsesSameDamageAndMoralePath(){var b=new BattleSimulation([Unit(0,"artillery",300),Unit(1,"infantry",430)],Ruleset());var p=b.Artillery.Add(new(){OwnerId=0,Position=new(400,300),Velocity=new(100,0),Height=1});b.Artillery.AdvancePiece(p,.3,false);Assert.True(b.Units[1].Strength<240);Assert.True(b.Units[1].Morale<85);Assert.Equal(1,b.Metrics.FriendlyFireHits);Assert.Contains(b.Events,e=>e.Kind=="friendly_fire");}
    [Fact]public void ReloadAndDeploymentBlockFiringWithoutResettingReload(){var b=Battle();var u=b.Units[0];Assert.True(b.Combat.Fire(u,b.Units[1]));Assert.False(b.Combat.Fire(u,b.Units[1]));Assert.Equal(19,u.ReloadLeft);u.ReloadLeft=0;u.Limbered=true;Assert.False(b.Combat.Fire(u,b.Units[1]));u.Limbered=false;u.SetupLeft=1;Assert.False(b.Combat.Fire(u,b.Units[1]));}
    [Fact]public void ExplicitTargetCanFireOverRidgeButAutomaticTargetNeedsPerception(){var b=Battle(terrain:new([new(450,300,20,100,40,true)]));Assert.False(b.Combat.Sight(b.Units[0],b.Units[1]).Visible);Assert.True(b.Combat.CanFire(b.Units[0],b.Units[1]));Assert.Null(b.Combat.SelectFireTarget(b.Units[0]));b.Issue(new(0,new(OrderKind.Attack,TargetId:1)));b.Step();Assert.True(b.Metrics.ArtilleryShots>0);}
    [Fact]public void HoldFireRetainsTargetAndResumeFires(){var b=Battle();b.Issue(new(0,new(OrderKind.Attack,TargetId:1)));b.Issue(new(0,new(OrderKind.HoldFire)));b.Step();Assert.Empty(b.Artillery.Projectiles);Assert.Equal(1,b.Units[0].Order.TargetId);b.Issue(new(0,new(OrderKind.ResumeFire)));b.Step();Assert.NotEmpty(b.Artillery.Projectiles);}
    [Fact]public void SlowShotsTerminateAndNoStaleShotsRemainAfterVictory(){var b=Battle();var p=b.Artillery.Add(new(){OwnerId=0,Position=new(320,300),Height=.01,VerticalSpeed=-1,Velocity=new(5,0)});for(int i=0;i<150;i++)b.Artillery.Update();Assert.Empty(b.Artillery.Projectiles);b.Artillery.Launch(b.Units[0],b.Units[1]);b.Units[1].State=MoraleState.Routing;for(int i=0;i<140;i++)b.Step();Assert.NotNull(b.Result);Assert.Empty(b.Artillery.Projectiles);}
    [Fact]
    public void RoundShotIsRemovedOnItsSecondBounce()
    {
        var battle=Battle();
        var shot=battle.Artillery.Add(new(){OwnerId=0,Position=new(320,300),Height=.01,VerticalSpeed=-8,Velocity=new(35,0)});
        for(int i=0;i<100 && battle.Artillery.Projectiles.Count>0;i++)battle.Artillery.Update();
        Assert.Equal(2,shot.Bounces);
        Assert.True(shot.Energy>.15);
        Assert.Empty(battle.Artillery.Projectiles);
        Assert.Equal(2,battle.Metrics.ProjectileBounces);
    }

    [Fact]
    public void SweptTreeTrunkStopsLowRoundShotBeforeItHitsARegiment()
    {
        var tree=new Vec2(450+Math.Sin(20*4.1)*3,300+Math.Cos(30*3.7)*3);
        var terrain=new TerrainMap(forests:[new(tree.X,tree.Y,22,22)]);
        var target=Unit(1,"infantry",tree.X+15,tree.Y,1);
        var battle=new BattleSimulation([Unit(0,"artillery",300),target],Ruleset(),terrain);
        var shot=battle.Artillery.Add(new(){OwnerId=0,Position=tree-new Vec2(8,0),Height=1.2,Velocity=new(100,0)});
        battle.Artillery.AdvancePiece(shot,.24,true);
        Assert.Equal(0,shot.Energy);
        Assert.InRange(shot.Position.X,tree.X-.33,tree.X);
        Assert.Equal(target.MaximumStrength,target.Strength);
        Assert.Equal(1,battle.Metrics.ProjectileTreeHits);
        Assert.Contains(battle.Events,e=>e.Kind=="projectile_tree");
        var high=battle.Artillery.Add(new(){OwnerId=0,Position=tree-new Vec2(8,0),Height=15,Velocity=new(100,0)});
        battle.Artillery.AdvancePiece(high,.24,true);
        Assert.Equal(1,high.Energy);
        Assert.True(high.Position.X>tree.X);
    }

    [Fact]
    public void WoodlandReducesDamageEvenWhenTheShotPassesBetweenTrunks()
    {
        int Losses(TerrainMap? terrain)
        {
            var target=Unit(1,"infantry",520,305,1);
            var battle=new BattleSimulation([Unit(0,"artillery",300),target],Ruleset(),terrain,
                random:new TapeRandom([.5]));
            var shot=battle.Artillery.Add(new(){OwnerId=0,Position=new(455,305),Height=1.2,Velocity=new(1000,0)});
            battle.Artillery.AdvancePiece(shot,.08,true);
            Assert.Equal(0,battle.Metrics.ProjectileTreeHits);
            return target.MaximumStrength-target.Strength;
        }
        int open=Losses(null);
        Assert.Equal(9,open);
        Assert.InRange(Losses(new(forests:[new(480,305,100,40,.7)])),1,open/2);
    }
    [Fact]public void HorseBatteryMovesAndRedeploysFaster(){var b=new BattleSimulation([Unit(0,"artillery",300,200),Unit(1,"french_horse_artillery",300,500)],Ruleset());b.Issue(new(0,new(OrderKind.Move,new(340,200))));b.Issue(new(1,new(OrderKind.Move,new(340,500))));int[] ready=[0,0];for(int i=1;i<500;i++){b.Step();for(int j=0;j<2;j++)if(ready[j]==0 && b.Units[j].Position.X>=339 && !b.Units[j].Limbered)ready[j]=i;}Assert.True(ready[1]>0 && ready[0]>ready[1]+50);Assert.Contains(b.Events,e=>e.Kind=="battery_deployed");}
    [Fact]public void ProjectileImpactCanCauseRoutAndCascade(){var b=new BattleSimulation([Unit(0,"artillery",300),Unit(1,"infantry",430,army:1),Unit(2,"infantry",430,370,1)],Ruleset());b.Units[1].Morale=24;var p=b.Artillery.Add(new(){OwnerId=0,Position=new(400,300),Velocity=new(100,0),Height=1});b.Artillery.AdvancePiece(p,.3,false);b.MoraleSystem.Update();Assert.Equal(MoraleState.Routing,b.Units[1].State);Assert.True(b.Metrics.CascadeShocks>0);}
    [Theory][InlineData("open-shot")][InlineData("ricochet")][InlineData("artillery-hills")][InlineData("friendly-fire")][InlineData("enfilade")][InlineData("battery-under-attack")][InlineData("prussian-drill")][InlineData("woodland-specialists")][InlineData("grenadier-support")][InlineData("uhlan-charge")][InlineData("rifle-engagement")][InlineData("horse-redeployment")][InlineData("combined-arms")]
    public void EveryNewScenarioIsDeterministicAndFinite(string id){string Run(){var d=CombatScenarios.Get(id);var b=d.Create();for(int i=0;i<700 && b.Result is null;i++){d.IssueScheduled(b);b.Step();}Assert.All(b.Units,u=>{Assert.True(u.Position.Finite);Assert.InRange(u.Strength,0,u.MaximumStrength);Assert.InRange(u.Morale,0,100);Assert.InRange(u.Cohesion,0,100);});return JsonSerializer.Serialize(new{state=b.Snapshot(),metrics=b.Metrics,draws=b.Random.Draws,events=b.Events},ScenarioJson.Options);}Assert.Equal(Run(),Run());}
}
