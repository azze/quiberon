using System.Text.Json;
using Quiberon.Simulation;
using Xunit;
public class EnvironmentTests
{
    // Soft passage allows brushing past one another. Guard against stacking
    // whole files at the same model positions even if the centres differ.
    static void CheckPassingFiles(BattleSimulation battle,Regiment a,Regiment b)
    {
        if(battle.Tick%30!=0) return;
        var left=battle.March(a.Id)!;
        var right=battle.March(b.Id)!;
        int stacked=0;
        for(int i=0;i<left.Count;i++)
        for(int j=0;j<right.Count;j++)
            if((left.PositionAt(i)-right.PositionAt(j)).LengthSquared<.12*.12){ stacked++; break; }
        Assert.True(stacked<left.Count/4,$"{stacked} nearly coincident models at tick {battle.Tick}");
    }

    [Fact]
    public void TheTwoEaglesHasPlayableRidgesRoadsAndSmallholding()
    {
        var campaign=CampaignSession.New(1796);campaign.State.Stage=5;
        var battle=campaign.PrepareBattle().Create();
        var terrain=battle.Terrain;
        var env=terrain.Environment;
        double summit=(from x in Enumerable.Range(0,61) from y in Enumerable.Range(0,51)
                       select terrain.Elevation(new(x*20,y*20))).Max();
        Assert.InRange(summit,105,145);
        Assert.Equal(14,terrain.Forests.Count);
        Assert.All(terrain.Forests,f=>Assert.True(f.RadiusX<100 && f.RadiusY<100));
        Assert.Equal(6,env.Roads.Count);
        var postRoad=env.Roads.Single(r=>r.Id=="eagles-post-road");
        Assert.Contains(new Vec2(500,470),postRoad.Points);
        Assert.Contains(new Vec2(250,470),postRoad.Points);
        Assert.Equal(2,env.Buildings.Count);
        var cottage=env.Buildings.Single(b=>b.Kind==FarmBuildingKind.Cottage);
        Assert.Equal("building",terrain.Visibility(cottage.Position-new Vec2(24,0),cottage.Position+new Vec2(24,0)).Reason);

        var unit=battle.Unit(1)!;
        unit.Position=env.WheatFields.First().Position;
        var covered=battle.Snapshot().Units.Single(u=>u.Id==unit.Id).Status;
        Assert.True(covered.HasFlag(RegimentStatus.TerrainCover));
        Assert.True(covered.HasFlag(RegimentStatus.Rain));
        unit.Position=new(930,40);
        unit.Fatigue=75;unit.Cohesion=38;unit.State=MoraleState.Shaken;
        var exposed=battle.Snapshot().Units.Single(u=>u.Id==unit.Id).Status;
        Assert.False(exposed.HasFlag(RegimentStatus.TerrainCover));
        Assert.True(exposed.HasFlag(RegimentStatus.Fatigued|RegimentStatus.Disordered|RegimentStatus.Shaken));
    }
    // These fixtures exercise specific hand-authored banks, buildings and
    // coordinates. User map overrides have their own integration tests.
    private static TerrainMap BuiltInTerrain(string id)
    {
        var scenario=CampaignContent.BuiltIn(id).Scenario;
        return scenario.Terrain!.CreateMap(scenario.Width,scenario.Height);
    }

    [Fact]
    public void VistulaValleyHasVariableBanksAndAUsableWideFord()
    {
        var terrain=BuiltInTerrain("vistula");
        var environment=terrain.Environment;
        var river=Assert.Single(environment.Rivers);
        Assert.Equal(river.Points.Count,river.Widths!.Count);
        Assert.True(river.Widths.Max()>river.Widths.Min()*1.5);
        Assert.True(environment.InRiver(new(616,193)));
        Assert.False(environment.InRiver(new(651,650)));
        Assert.True(terrain.Elevation(river.Points[2])<terrain.Elevation(new(800,900)));
        var ford=environment.Crossings.Single(c=>c.Definition.Kind==CrossingKind.Ford);
        var unit=Unit(x:454,y:620);
        unit.PlayerFormationPinned=true;
        var battle=Battle(terrain,unit);
        Move(battle,unit.Id,new(745,667),ford.Definition.Id);
        Steps(battle,3600);
        Assert.True(unit.Position.X>735,$"{unit.Position}: {unit.Navigation.Status}");
        Assert.Equal(Formation.Line,unit.Formation);
    }

    [Fact]
    public void VistulaLandmarksUsePlayableTerrainFeatures()
    {
        var terrain=BuiltInTerrain("vistula");
        var environment = terrain.Environment;
        var village = environment.Buildings.Where(b => b.Id.StartsWith("vistula-house-",StringComparison.Ordinal)).ToArray();
        Assert.Equal(18, village.Length);
        Assert.Equal(5, village.Select(b => b.Kind).Distinct().Count());
        Assert.True(village.Count(b => b.Position.Y < 400) > village.Length / 2);
        Assert.Contains(environment.Buildings, b => b.Id == "vistula-east-farmhouse" && b.Position.X > 850);
        var mill = Assert.Single(environment.Buildings, b => b.Kind == FarmBuildingKind.Windmill);
        Assert.False(environment.Passable(new(mill.Position,mill.Facing,4,4),UnitCategory.Infantry));
        Assert.Equal("building", terrain.Visibility(mill.Position-new Vec2(20,0),mill.Position+new Vec2(20,0)).Reason);
        Assert.Equal(4, environment.WheatFields.Count(f => (f.Position - mill.Position).Length < 100));
        Assert.True(terrain.ForestDensity(new(143,825)) > .4 && terrain.ForestDensity(new(762,224)) > .4);
        Assert.Contains(environment.Hedgerows, h => h.Id == "vistula-east-bank-hedge");
        Assert.Equal("bridge_road", environment.Road(Unit(x:600,y:400), new(1,0)).Id);
        Assert.Equal("ford_track", environment.Road(Unit(x:600,y:650), new(1,0)).Id);
    }

    [Fact]
    public void VistulaFordCanCarryTwoColumnsAtOnce()
    {
        var terrain=BuiltInTerrain("vistula");
        var first=Unit(x:454,y:620);
        var second=Unit(1,x:454,y:685);
        first.Formation=second.Formation=Formation.Column;
        var battle=Battle(terrain,first,second);
        Move(battle,first.Id,new(745,620),"south_ford");
        Move(battle,second.Id,new(745,685),"south_ford");
        bool shared=false;
        for(int i=0;i<3600 && (first.Position.X<735 || second.Position.X<735);i++)
        {
            Steps(battle,1);
            if(!terrain.Environment.InRiver(first.Position) || !terrain.Environment.InRiver(second.Position))continue;
            shared=true;
            CheckPassingFiles(battle,first,second);
        }
        Assert.True(shared && first.Position.X>735 && second.Position.X>735,
            $"Shared ford: {shared}. {first.Position}: {first.Navigation.Status} / {second.Position}: {second.Navigation.Status}");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void VistulaAttackersCanClearTheBridgeInAnAutonomousBattle(bool useAiDeployment)
    {
        var campaign=CampaignSession.New(31);
        campaign.State.Stage=3;
        campaign.State.Branch="rescue";
        campaign.State.Flags.UnionWith(["haudenosaunee","british"]);
        var battle=campaign.PrepareBattle(true).Create(useAiDeployment:useAiDeployment);
        var deck=battle.Terrain.Environment.Crossings.Single(c=>c.Definition.Kind==CrossingKind.Bridge);
        var battery=Assert.Single(battle.Units,u=>u.Army==1 && u.Archetype.Category==UnitCategory.Artillery);
        var horse=Assert.Single(battle.Units,u=>u.Army==1 && u.Archetype.Category==UnitCategory.Cavalry);
        var forward=deck.Direction.X<0 ? deck.Direction * -1 : deck.Direction;
        double Along(Vec2 p)=>(p-deck.Definition.Position).Dot(forward);
        var entered=new HashSet<int>();
        var cleared=new HashSet<int>();
        while(battle.Result is null && battle.Time<480 && (cleared.Count<2 || battery.ShotsFired==0))
        {
            battle.Step();
            Assert.True(Along(battery.Position)<-deck.Definition.Length/2,$"Support battery moved onto the crossing at {battle.Time:F1}s.");
            foreach(var u in battle.Units.Where(u=>u.Active && u.Army==1))
            {
                if(deck.Rect.Contains(u.Position))
                {
                    if(entered.Count==0) Assert.NotEqual(horse.Id,u.Id);
                    entered.Add(u.Id);
                }
                if(entered.Contains(u.Id) && Along(u.Position)>deck.Definition.Length/2+u.Rect.Radius)
                    cleared.Add(u.Id);
            }
        }
        // Either deployment can secure the bridgehead before a second regiment needs to cross.
        bool securedBridgehead = cleared.Count > 0 && battle.Result?.WinnerArmy == 1 &&
            battle.Mission!.Objectives.Single(o => o.Id=="primary") is { Status: "failure", Progress: >= 10 };
        Assert.True(cleared.Count>=2 || securedBridgehead,$"Entered {string.Join(",",entered)}, cleared {string.Join(",",cleared)}, winner {battle.Result?.WinnerArmy} at {battle.Time}");
        Assert.True(battery.ShotsFired>0,"The support battery must fire from its own bank.");
    }

    [Fact]
    public void VistulaCrossesAnOpenBridgeWithoutWaitingForArtillery()
    {
        var campaign=CampaignSession.New(31);
        campaign.State.Stage=3;
        var scenario=campaign.PrepareBattle();
        var battle= (scenario with
        {
            Units=scenario.Units.Select(u=>u.Army==1 ? u : u with
            {
                Position=new(1140,420+105*u.Id), Autonomy=AutonomyMode.Hold
            }).ToArray()
        }).Create();
        var battery=Assert.Single(battle.Units,u=>u.Army==1 && u.Archetype.Category==UnitCategory.Artillery);
        battery.HoldFire=true;
        for(int i=0;i<3000 && battle.Result is null;i++)battle.Step();
        Assert.Equal(1,battle.Result?.WinnerArmy);
        Assert.Equal(0,battery.ShotsFired);
    }

    static RiverDefinition River()=>new("river","Test river",[new(500,-100),new(500,900)],60);
    static CrossingDefinition Bridge(string id="bridge",double y=400,double width=26)=>new(id,"river",new(500,y),0,100,width);
    static CrossingDefinition Ford(bool guns=false)=>new("ford","river",new(500,600),0,100,36,CrossingKind.Ford,FordDepth:guns?FordDepth.Shallow:FordDepth.Moderate);
    static TerrainMap Map(CrossingDefinition[]? crossings=null,WeatherType weather=WeatherType.Clear)=>new(environment:new(Rivers:[River()],Crossings:crossings,Weather:new(weather)));
    static Regiment Unit(int id=0,string type="infantry",double x=250,double y=400,int army=0,double facing=0)=>new(id,army,$"Unit {id}",Archetypes.Get(type),new(x,y),facing);
    static BattleSimulation Battle(TerrainMap map,params Regiment[] units)=>new(units,new(){Width=1000,Height=800},map);
    static void Move(BattleSimulation b,int id,Vec2 goal,string? crossing=null)=>b.Issue(new(id,new(OrderKind.Move,goal,ViaCrossing:crossing)));
    [Theory]
    [InlineData(CrossingKind.Bridge)]
    [InlineData(CrossingKind.Ford)]
    public void FlexibleInfantryFunnelsAcrossTheOpening(CrossingKind kind)
    {
        var crossing = Bridge(width: 8) with { Kind = kind };
        var battle = Battle(Map([crossing]), Unit());
        battle.RefreshMarches();
        Move(battle, 0, new(650,400), crossing.Id);
        bool entered = false;
        bool tookLosses = false;
        for (int tick = 0; tick < 4400; tick++)
        {
            battle.Step();
            if (tick % 10 != 0) continue;
            var unit = battle.Snapshot().Units[0];
            foreach (var soldier in unit.MarchSoldiers!)
            {
                if (!battle.Terrain.Environment.InRiver(soldier.Position)) continue;
                entered = true;
                Assert.True(battle.Terrain.Environment.Crossings[0].Rect.Contains(soldier.Position));
            }
            if (entered && !tookLosses)
            {
                battle.Unit(0)!.Strength -= 12;
                tookLosses = true;
            }
            if (unit.MovementState == "arrived") break;
        }
        Assert.True(entered);
        var final = battle.Snapshot().Units[0];
        Assert.Equal(228, final.MarchSoldiers!.Length);
        Assert.True(final.MovementState == "arrived", $"{final.MovementState} at {final.Position}; stragglers {string.Join(", ", final.MarchSoldiers!.OrderBy(s=>s.Position.X).Take(4).Select(s=>s.Position))}");
    }

    [Fact]
    public void SoldiersNearBridgeApproachWithoutBackingUpToFormRanks()
    {
        var battle = Battle(Map([Bridge(width: 8)]), Unit(x: 440));
        battle.RefreshMarches();
        var start = battle.Snapshot().Units[0];
        Move(battle, 0, new(650,400));
        for (int tick = 0; tick < 25; tick++) battle.Step();
        var moving = battle.Snapshot().Units[0];
        Assert.Equal(start.Formation, moving.Formation);
        Assert.All(start.MarchSoldiers!.Zip(moving.MarchSoldiers!),
            pair => Assert.True(pair.Second.Position.X >= pair.First.Position.X - .35,
                $"Soldier backed away from the bridge from {pair.First.Position} to {pair.Second.Position}"));
    }

    [Theory]
    [InlineData("cavalry")]
    [InlineData("artillery")]
    public void FlexibleMountedAndGunAgentsCrossABridge(string archetype)
    {
        var unit = Unit(type: archetype,x:380);
        var battle = Battle(Map([Bridge(width:8)]), unit);
        battle.RefreshMarches();
        Move(battle, 0, new(620,400), "bridge");
        battle.Step();
        Assert.True(battle.UsesFlexibleMarch(0));
        if (archetype == "artillery")
        {
            Assert.True(unit.Limbered);
            Assert.Equal(0,unit.Speed);
        }
        bool entered = false;
        for (int tick = 0; tick < 3300; tick++)
        {
            battle.Step();
            if (tick % 10 != 0) continue;
            var snapshot = battle.Snapshot().Units[0];
            Assert.Equal(archetype == "artillery" ? unit.AvailableGuns : unit.Strength, snapshot.MarchSoldiers!.Length);
            foreach (var agent in snapshot.MarchSoldiers)
            {
                if (!battle.Terrain.Environment.InRiver(agent.Position)) continue;
                entered = true;
                Assert.True(battle.Terrain.Environment.Crossings[0].Rect.Contains(agent.Position));
                if (archetype == "artillery") Assert.True(unit.Limbered);
            }
            if (snapshot.MovementState == "arrived" && !unit.Limbered) break;
        }
        Assert.True(entered);
        Assert.InRange(unit.Position.X,619.9,620.1);
        Assert.False(unit.Limbered);
    }

    [Fact]
    public void FlexibleArtilleryRespectsFordPermissions()
    {
        var battle = Battle(Map([Ford()]), Unit(type:"artillery",x:380,y:600));
        battle.RefreshMarches();
        Move(battle, 0, new(650,600),"ford");
        battle.Step();
        Assert.True(battle.UsesFlexibleMarch(0));
        Assert.Equal("blocked",battle.Snapshot().Units[0].MovementState);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FlexibleRoutCanEscapeWithOrWithoutARiverCrossing(bool bridge)
    {
        var unit = Unit(x:620);
        var battle = new BattleSimulation([unit], new Rules { Width=1000, Height=800,
            CombatEnabled=true, MoraleEnabled=true, RallySafeSeconds=2000 }, Map(bridge ? [Bridge(width:8)] : []));
        battle.RefreshMarches();
        unit.State = MoraleState.Routing;
        unit.Morale = 10;

        bool entered = false;
        for (int tick = 0; tick < 6500 && unit.Active; tick++)
        {
            battle.Step();
            if (!unit.Active) break;
            Assert.True(battle.UsesFlexibleMarch(unit.Id));
            if (tick % 20 != 0) continue;
            foreach (var soldier in battle.Snapshot().Units[0].MarchSoldiers!)
            {
                if (!battle.Terrain.Environment.InRiver(soldier.Position)) continue;
                entered = true;
                Assert.Contains(battle.Terrain.Environment.Crossings, c => c.Rect.Contains(soldier.Position));
            }
        }
        Assert.True(unit.Withdrawn, $"{unit.Position}: {unit.Navigation.Status}");
        Assert.Equal(bridge,entered);
    }

    [Fact]
    public void FlexibleInfantryCanTakeTurnsAcrossANarrowBridge()
    {
        var first = Unit(x:380); first.Strength = 48;
        var second = Unit(1,x:620,facing:Math.PI); second.Strength = 48;
        var battle = Battle(Map([Bridge(width:8)]), first, second);
        battle.RefreshMarches();
        Move(battle, 0, new(680,400));
        Move(battle, 1, new(320,400));
        for (int tick = 0; tick < 3000; tick++) battle.Step();
        Assert.All(battle.Snapshot().Units, u => Assert.Equal("arrived",u.MovementState));
    }

    [Fact]
    public void FlexibleInfantryCannotMarchAcrossDeepWater()
    {
        var battle = Battle(Map(), Unit());
        battle.RefreshMarches();
        Move(battle, 0, new(650,400));
        battle.Step();
        Assert.Equal("blocked",battle.Snapshot().Units[0].MovementState);
    }

    static void Steps(BattleSimulation b,int n)
    {
        for(int i=0;i<n && b.Result is null;i++)
        {
            b.Step();
            foreach(var u in b.Units)
            {
                if (!u.Active) continue;
                var m=b.March(u.Id)!;
                // The rectangle may now span dry banks, empty water and buildings.
                // Validate actual feet, horses and gun anchors along their paths.
                var env=b.Terrain.Environment;
                if(!env.HasMovementObstacles) continue;
                for(int j=0;j<m.Count;j++)
                {
                    var p=m.PositionAt(j);
                    if(!env.FootpathWaterClear(p,p,u.Archetype.Category,0.01) ||
                        env.Farm.BlocksFootpath(p,p,.01))
                        Assert.Fail($"Blocked model tick {b.Tick}: {u.Id}/{j} {p} {u.Navigation.Status}");
                }
            }
        }
    }
    [Fact] public void RiverGeometryHasActualBanksAndFootprintContainment()
    {
        var e=Map().Environment;Assert.True(e.InRiver(new(500,400)));Assert.False(e.InRiver(new(469,400)));Assert.True(e.InRiver(new(470.01,400)));
        Assert.False(e.Passable(new(new(465,400),0,64,12),UnitCategory.Infantry));Assert.True(e.Passable(new(new(460,400),0,64,12),UnitCategory.Infantry));
        Assert.False(e.Swept(new(new(400,400),0,22,34),new(new(600,400),0,22,34),UnitCategory.Infantry));
    }
    [Fact] public void CrossingsMustSpanTheirRiverAndIdsAreUnique()
    {
        Assert.Throws<ArgumentException>(()=>Map([Bridge() with{Length=20}]));Assert.Throws<ArgumentException>(()=>Map([Bridge(),Bridge()]));
        Assert.Throws<ArgumentException>(()=>Map([Bridge() with{RiverId="unknown"}]));Assert.Throws<ArgumentException>(()=>new BattleEnvironment(new(Version:2)));
    }
    [Fact] public void BridgeGeometryDoesNotPermitCrossingBesideItsVisibleDeck()
    {
        var e=Map([Bridge()]).Environment;Assert.True(e.Passable(new(new(500,400),0,22,34),UnitCategory.Infantry));Assert.False(e.Passable(new(new(500,414),0,22,34),UnitCategory.Infantry));Assert.False(e.Passable(new(new(500,400),0,64,12),UnitCategory.Infantry));
        Assert.False(e.Passable(new(new(500,400),Math.PI/2,22,34),UnitCategory.Infantry));
    }
    [Theory][InlineData("infantry")][InlineData("cavalry")][InlineData("artillery")]
    public void DeepWaterStopsEveryUnitCategoryWithoutTunnelling(string type)
    {var u=Unit(type:type);var b=Battle(Map(),u);Move(b,0,new(750,400));Steps(b,1000);Assert.True(u.Position.X<470);Assert.Equal("blocked",b.March(u.Id)!.State);}
    [Fact] public void InitialFootprintsInDeepWaterAreRejected()=>Assert.Throws<ArgumentException>(()=>Battle(Map(),Unit(x:500)));
    [Theory][InlineData("infantry",3100)][InlineData("cavalry",1400)][InlineData("artillery",4000) ]
    public void TimedApproachAndCompactFormationsCanCrossNarrowBridge(string type,int ticks)
    {
        var u=Unit(type:type);var b=Battle(Map([Bridge()]),u);Move(b,0,new(750,400));Steps(b,ticks);
        Assert.True(u.Position.X>720,$"{type} stuck at {u.Position}; {u.Navigation.Status}; {u.Formation}; compact {u.TransitCompact}; transition {u.TransitionLeft}");
        if(type=="infantry")Assert.Equal(Formation.Line,u.Formation);
    }
    [Fact] public void ExplicitWideLineFiltersAcrossAndRestoresItsFormation()
    {
        var u=Unit();var b=Battle(Map([Bridge()]),u);u.PlayerFormationPinned=true;
        Move(b,0,new(750,400));Steps(b,3000);
        Assert.Equal(Formation.Line,u.Formation);
        Assert.All(b.March(0)!.Snapshot(),s=>Assert.True(s.Position.X>735));
    }
    [Fact] public void FriendlyOppositeTrafficDoesNotPermanentlyDeadlock()
    {
        var a=Unit();var z=Unit(1,x:750,facing:Math.PI);var b=Battle(Map([Bridge()]),a,z);Move(b,0,new(750,400));Move(b,1,new(250,400));Steps(b,4000);
        Assert.True(a.Position.X>700 && z.Position.X<300,$"Traffic stalled {a.Position}/{z.Position}: {a.Navigation.Status}; {z.Navigation.Status}");
    }
    [Theory]
    [InlineData(false,false)]
    [InlineData(true,false)]
    [InlineData(true,true)]
    public void FriendlyRegimentsCanShareACrossingWithoutOverlapping(bool wideFord,bool mixedWidths)
    {
        var first=Unit(x:mixedWidths?390:340,y:wideFord?565:400);
        var second=Unit(1,x:wideFord?340:290,y:wideFord?635:400);
        first.Formation=mixedWidths?Formation.Line:Formation.Column;second.Formation=Formation.Column;
        var crossing=wideFord?Ford() with {Width=94}:Bridge();
        var battle=Battle(Map([crossing]),first,second);
        Move(battle,first.Id,new(745,wideFord?565:400));
        Move(battle,second.Id,new(780,wideFord?635:400));
        bool simultaneous=false,sideBySide=false;
        double closest=double.PositiveInfinity;
        for(int i=0;i<3700 && (first.Position.X<735 || second.Position.X<770);i++)
        {
            Steps(battle,1);
            var environment=battle.Terrain.Environment;
            if(!environment.InRiver(first.Position) || !environment.InRiver(second.Position))continue;
            simultaneous=true;
            double longitudinalGap=Math.Abs(first.Position.X-second.Position.X);
            closest=Math.Min(closest,longitudinalGap);
            sideBySide|=longitudinalGap<(first.Depth+second.Depth)/2;
            CheckPassingFiles(battle,first,second);
        }
        Assert.True(simultaneous,$"{first.Position}: {first.Navigation.Status} / {second.Position}: {second.Navigation.Status}");
        if(wideFord)Assert.True(sideBySide,$"Closest centre-to-centre distance along the crossing was {closest:F1} m");
        Assert.True(first.Position.X>735 && second.Position.X>770,
            $"{first.Position}: {first.Navigation.Status} / {second.Position}: {second.Navigation.Status}");
    }
    [Theory]
    [InlineData(true,0)]
    [InlineData(true,1)]
    [InlineData(false,0)]
    [InlineData(false,1)]
    public void LosingARegimentInTheCrossingDoesNotBlockSurvivors(bool ford,int casualty)
    {
        var crossing=ford ? Ford() with {Width=94} : Bridge();
        var column=Enumerable.Range(0,3).Select(i=>Unit(i,x:445-i*43,y:crossing.Position.Y)).ToArray();
        foreach(var u in column)u.Formation=Formation.Column;
        var battle=Battle(Map([crossing]),column);
        foreach(var u in column)Move(battle,u.Id,new(850-u.Id*48,crossing.Position.Y));
        var victim=column[casualty];
        for(int i=0;i<1400 && victim.Position.X<498;i++)Steps(battle,1);
        Assert.True(battle.Terrain.Environment.InRiver(victim.Position));
        Assert.Contains(victim.Id,battle.Navigation.Occupants[crossing.Id]);
        victim.Strength=0;
        Assert.DoesNotContain(victim.Id,battle.Navigation.Occupants.GetValueOrDefault(crossing.Id,[]));
        Steps(battle,2800);
        Assert.All(column.Where(u=>u.Active),u=>Assert.True(u.Position.X>740,$"{u.Id} {u.Position} {u.Navigation.Status}"));
        Assert.Empty(battle.Navigation.Occupants);
    }

    [Fact]
    public void AReadyColumnCanCrossBeforeAnEarlierDistantGunOrder()
    {
        var gun=Unit(type:"artillery",x:120);
        var foot=Unit(1,x:590,facing:Math.PI);
        foot.Formation=Formation.Column;
        var battle=Battle(Map([Bridge()]),gun,foot);
        Move(battle,gun.Id,new(790,400));
        Steps(battle,100);
        Move(battle,foot.Id,new(245,400));
        for(int i=0;i<750 && foot.Position.X>465;i++)Steps(battle,1);
        Assert.True(foot.Position.X<465 && gun.Position.X<450,$"{foot.Position} / {gun.Position}");
    }

    [Fact]
    public void ANewOrderInShallowGroundCanTurnAndStopInsideTheFord()
    {
        var ford=Ford() with {Width=110};
        var unit=Unit(x:375,y:590);
        unit.Formation=Formation.Column;
        var battle=Battle(Map([ford]),unit);
        Move(battle,unit.Id,new(730,609));
        for(int i=0;i<1400 && unit.Position.X<495;i++)Steps(battle,1);
        Assert.True(battle.Terrain.Environment.InRiver(unit.Position));
        var patrol=new Vec2(494,623);
        Move(battle,unit.Id,patrol);
        Steps(battle,550);
        Assert.True((unit.Position-patrol).Length<2,$"{unit.Position} {unit.Navigation.Status}");
        Assert.True(battle.Terrain.Environment.InRiver(unit.Position));
    }

    [Fact]
    public void AColumnCanPassAParkedFriendInWideShallows()
    {
        var ford=Ford() with {Width=120};
        var parked=Unit(x:500,y:600);
        var column=Unit(1,x:355,y:600);
        parked.Formation=column.Formation=Formation.Column;
        var battle=Battle(Map([ford]),parked,column);
        Move(battle,column.Id,new(740,600));
        for(int i=0;i<2800 && column.Position.X<730;i++)
        {
            Steps(battle,1);
            CheckPassingFiles(battle,parked,column);
        }
        Assert.True(column.Position.X>730,$"{column.Position} {column.Navigation.Status}");
    }

    [Fact]
    public void OppositeTrafficCanClearBothLandingsWithAWaitingColumnBehindIt()
    {
        var west=Unit(x:410);
        var westTail=Unit(1,x:348);
        var east=Unit(2,x:600,facing:Math.PI);
        var eastTail=Unit(3,x:662,facing:Math.PI);
        var troops=new[]{west,westTail,east,eastTail};
        foreach(var u in troops)u.Formation=Formation.Column;
        var battle=Battle(Map([Bridge()]),troops);
        Move(battle,0,new(805,360));Move(battle,1,new(765,440));
        Move(battle,2,new(205,360));Move(battle,3,new(245,440));
        for(int i=0;i<4000;i++)Steps(battle,1);
        Assert.True(west.Position.X>745 && westTail.Position.X>745 && east.Position.X<270 && eastTail.Position.X<270,
            string.Join(" / ",troops.Select(u=>$"{u.Id} {u.Position} {u.Navigation.Status}")));
    }

    [Fact]
    public void ABridgeLandingParkedAfterTheApproachCanBePassedIfThereIsRoom()
    {
        var column=Unit(x:365,y:433);
        var parked=Unit(1,x:625,y:434);
        column.Formation=parked.Formation=Formation.Column;
        var battle=Battle(Map([Bridge(width:92)]),column,parked);
        Move(battle,0,new(765,433));
        Steps(battle,100); // The crossing course has already been chosen.
        Move(battle,1,new(565,433));
        for(int i=0;i<2700 && column.Position.X<745;i++)
        {
            Steps(battle,1);
            if(battle.Terrain.Environment.InRiver(column.Position))
                Assert.True(OrientedRect.IntersectionArea(column.Rect,parked.Rect)<1e-5);
        }
        Assert.True(column.Position.X>745,$"{column.Position} {column.Navigation.Status}");
    }

    [Fact] public void CancellingAWaitingOrderDoesNotLeaveAStaleQueue()
    {
        var a=Unit();var z=Unit(1,x:200);var b=Battle(Map([Bridge()]),a,z);Move(b,0,new(750,400));Move(b,1,new(750,400));Steps(b,700);Move(b,0,new(200,250));Steps(b,2500);Assert.True(z.Position.X>700,$"{z.Position}: {z.Navigation.Status}");
    }
    [Fact] public void ManualFordChoiceOverridesTheNearestBridge()
    {
        var u=Unit(type:"cavalry",y:570);var b=Battle(Map([Bridge(),Ford()]),u);Move(b,0,new(750,570),"ford");bool ford=false;for(int i=0;i<1800;i++){b.Step();ford|=u.Navigation.CrossingId=="ford";}Assert.True(ford);Assert.True(u.Position.X>700,$"{u.Position} {u.Navigation.Status}");
    }
    [Fact] public void FordPermissionsAndMovementDisorderAreMeaningful()
    {
        var e=Map([Ford()]).Environment;Assert.True(e.Crossings[0].Permits(UnitCategory.Infantry));Assert.True(e.Crossings[0].Permits(UnitCategory.Cavalry));Assert.False(e.Crossings[0].Permits(UnitCategory.Artillery));Assert.True(Map([Ford(true)]).Environment.Crossings[0].Permits(UnitCategory.Artillery));
        var u=Unit(type:"cavalry",x:500,y:600);var map=Map([Ford()]);u.TransitCompact=true;var b=Battle(map,u);var effect=map.MovementEffect(u,new(1,0));Assert.InRange(effect.Speed,.1,.5);Assert.True(effect.LossPerMetre>=.1);
    }
    [Fact] public void RainIsModestAndGoodRoadsProtectArtilleryMobility()
    {
        var road=new RoadDefinition("road","Main road",[new(100,400),new(900,400)],10);var u=Unit(type:"artillery");
        var rain=new TerrainMap(environment:new(Roads:[road],Weather:new(WeatherType.Rain)));var off=new TerrainMap(environment:new(Weather:new(WeatherType.Rain)));
        Assert.True(rain.MovementEffect(u,new(1,0)).Speed>off.MovementEffect(u,new(1,0)).Speed);Assert.Equal(.8,off.MovementEffect(u,new(1,0)).Speed,8);
        var b=Battle(rain,u);Assert.Equal(19*1.03,SpecialistSystem.Reload(u),8);Assert.Equal(1,new BattleEnvironment().Reload(UnitCategory.Infantry));
    }
    [Fact] public void RoadsFavourColumnsAndGunsNotWideFiringLines()
    {
        var map=new TerrainMap(environment:new(Roads:[new("r","Road",[new(100,400),new(900,400)],10)]));var line=Unit();var column=Unit();column.Formation=Formation.Column;
        Assert.Equal(1,map.MovementEffect(line,new(1,0)).Speed);Assert.Equal(1.08,map.MovementEffect(column,new(1,0)).Speed,8);Assert.Equal(1.2,map.MovementEffect(Unit(type:"artillery"),new(1,0)).Speed,8);Assert.Equal(1,map.MovementEffect(column,new(0,1)).Speed,8);
    }
    [Fact] public void DirectionalWorksProtectCorrectlyPositionedTroopsOnly()
    {
        var map=new TerrainMap(environment:new(Defences:[new("work",new(430,400),0)]));var u=Unit(x:415);Assert.Equal(.7,map.Environment.Defence(u,new(550,400)));Assert.Equal(1,map.Environment.Defence(u,new(300,400)));Assert.Equal(.65,map.Environment.Defence(u,new(550,400),true));
        u.Facing=Math.PI;Assert.Equal(1,map.Environment.Defence(u,new(550,400)));u.Facing=0;u.Position=new(429,400);Assert.Equal(1,map.Environment.Defence(u,new(550,400)));
    }
    static BuildingDefinition Farmhouse() => new("farmhouse", new(500,400), 0, 16, 26, 4, 3);

    [Fact]
    public void FarmBuildingsBlockLineOfSightAndDirectFireOnlyAlongTheActualFootprint()
    {
        var map = new TerrainMap(environment: new(Buildings: [Farmhouse()]));
        var shooter = Unit(x:440);
        var target = Unit(1, army:1, x:560);
        var battle = new BattleSimulation([shooter,target], new(){ CombatEnabled=true }, map);
        Assert.Equal("building",map.Visibility(shooter.Position,target.Position).Reason);
        Assert.Equal("partial building cover",battle.Combat.Sight(shooter,target).Reason);
        Assert.True(battle.Combat.CanFire(shooter,target));
        Assert.True(map.Visibility(new(440,409),new(560,409)).Visible);
        Assert.True(map.Visibility(new(560,409),new(440,409)).Visible);
        Assert.False(map.Environment.Swept(shooter.Rect,target.Rect,UnitCategory.Infantry));
        Assert.Equal(0, map.Elevation(Farmhouse().Position));
    }

    [Fact]
    public void MovementOrdersDetourAroundBuildingsWithoutCrossingTheFootprint()
    {
        var unit = Unit();
        var battle = Battle(new TerrainMap(environment:new(Buildings:[Farmhouse() with{ Facing=.42 }])),unit);
        Move(battle, unit.Id, new(750,400));
        Steps(battle, 3100);
        Assert.InRange((unit.Position-new Vec2(750,400)).Length,0,3);
        Assert.True(battle.Navigation.Plans>0);
    }

    [Fact]
    public void WheatCoverIsLightAndScalesWithFormationOverlap()
    {
        var field = new WheatFieldDefinition("wheat",new(560,400),0,140,80);
        var shooter = Unit(x:440);
        var defender = Unit(1,army:1,x:560);
        var plain = new BattleSimulation([shooter,defender], new(){CombatEnabled=true});
        var expected = plain.Combat.CalculateVolley(shooter,defender).Probability;
        var wheat = new BattleSimulation([shooter,defender], new(){CombatEnabled=true},
            new TerrainMap(environment:new(WheatFields:[field])));
        Assert.Equal(expected * .96, wheat.Combat.CalculateVolley(shooter,defender).Probability, 10);
        Assert.Equal(1, wheat.Terrain.Environment.Defence(defender,shooter.Position,charge:true));
        Assert.True(wheat.Combat.Sight(shooter,defender).Visible);
        defender.Position = new(600,400);
        Assert.Equal(.98, wheat.Terrain.Environment.Defence(defender,shooter.Position), 8);
        defender.Position = new(650,400);
        Assert.Equal(1, wheat.Terrain.Environment.Defence(defender,shooter.Position));
    }

    [Fact]
    public void LowHedgesGiveDirectionalInfantryCoverWhileLeavingPassageAndSightOpen()
    {
        var row = new HedgerowDefinition("hedge",[new(500,365),new(500,435)]);
        var field = new WheatFieldDefinition("wheat",new(550,400),0,160,120);
        var map = new TerrainMap(environment:new(WheatFields:[field],Hedgerows:[row]));
        var defender = Unit(1,army:1,x:510);
        var attacker = new Vec2(450,400);
        Assert.Equal(.94, map.Environment.Defence(defender,attacker), 8);
        Assert.Equal(.96, map.Environment.Defence(defender,new(545,400)), 8);
        Assert.Equal(1, map.Environment.Defence(defender,attacker,charge:true));
        Assert.Equal(.96, map.Environment.Defence(Unit(type:"cavalry",x:510),attacker), 8);
        Assert.True(map.Visibility(attacker,defender.Position).Visible);
        Assert.True(map.Environment.Swept(new(attacker,0,64,12),defender.Rect,UnitCategory.Infantry));
        defender.Position = new(518,400);
        Assert.Equal(.96, map.Environment.Defence(defender,attacker), 8);
        defender.Position = new(510,520);
        Assert.Equal(1, map.Environment.Defence(defender,new(450,520)), 8);
    }

    [Fact]
    public void HedgerowsRoundTripAndRejectInvalidHeightAndDuplicateIds()
    {
        var hedge = new HedgerowDefinition("row",[new(500,365),new(500,435)]);
        var environment = new BattleEnvironment(new(Hedgerows:[hedge]));
        var json = JsonSerializer.Serialize(environment.Definition,ScenarioJson.Options);
        var restored = new BattleEnvironment(JsonSerializer.Deserialize<EnvironmentDefinition>(json,ScenarioJson.Options));
        Assert.Equal(hedge.Points, restored.Hedgerows.Single().Points);
        Assert.Throws<ArgumentException>(()=>new BattleEnvironment(new(Hedgerows:[hedge with{ Height=2.5 }])));
        Assert.Throws<ArgumentException>(()=>new BattleEnvironment(new(Hedgerows:[hedge,hedge])));
    }

    [Fact]
    public void SweptArtilleryShotHitsTheFarmButClearsItAboveTheRoof()
    {
        var gun = Unit(type:"artillery");
        var map = new TerrainMap(environment:new(Buildings:[Farmhouse()]));
        var battle = new BattleSimulation([gun],new(){ Width=1000,Height=800,CombatEnabled=true,ArtilleryEnabled=true },map);
        var low = new Projectile { OwnerId=gun.Id, Position=new(480,400), Height=1.2, Velocity=new(100,0) };
        var high = new Projectile { OwnerId=gun.Id, Position=new(480,400), Height=9, Velocity=new(100,0) };
        battle.Artillery.AdvancePiece(low,.1,true);
        battle.Artillery.AdvancePiece(high,.4,true);
        Assert.Equal(0, low.Energy);
        Assert.Equal(487, low.Position.X, 6);
        Assert.True(high.Position.X > 513 && high.Energy > 0);
        Assert.Contains(battle.Events, e => e.Kind == "projectile_building");
    }

    [Fact]
    public void CurrentFrontierHasUsableDeploymentOnTheLoadedMap()
    {
        var campaign=CampaignSession.New(1796);
        var battle=campaign.PrepareBattle(true).Create();
        var terrain=battle.Terrain;
        Assert.NotEmpty(terrain.Environment.Buildings);
        Assert.NotEmpty(terrain.Environment.WheatFields);
        Assert.All(battle.Units.Where(u=>u.Active),u=>
            Assert.True(terrain.Environment.Passable(u.Rect,u.Archetype.Category,false),u.Name));
    }

    [Fact]
    public void BuiltInFrontierFarmsteadsHaveGentleGroundReliefAndAnOpenCentralApproach()
    {
        var terrain = BuiltInTerrain("frontier");
        Assert.Equal(9, terrain.Environment.Buildings.Count);
        Assert.Equal(6, terrain.Environment.WheatFields.Count);
        Assert.Equal(8, terrain.Environment.Hedgerows.Count);
        Assert.Equal(3, terrain.Environment.Roads.Count);
        Assert.Equal(3, terrain.Forests.Count);
        var pond = Assert.Single(terrain.Environment.Ponds);
        var lowPoint = new Vec2(45,845);
        Assert.Equal(pond.WaterHeight, terrain.Environment.WaterHeight(lowPoint));
        Assert.True(terrain.Elevation(lowPoint) < pond.WaterHeight);
        Assert.False(terrain.Environment.InRiver(lowPoint));
        Assert.False(terrain.Environment.Passable(new(lowPoint,0,22,34),UnitCategory.Infantry));
        var samples = from x in Enumerable.Range(0,25) from y in Enumerable.Range(0,21)
            select new Vec2(x*50,y*50);
        var heights = samples.Select(terrain.Elevation);
        Assert.InRange(heights.Max()-heights.Min(), 8.0, 10);
        Assert.All(samples, point=>Assert.InRange(terrain.Gradient(point).Length,0,.032));
        Assert.True(terrain.Visibility(new(325,450),new(775,450)).Visible);
        var regiment = Unit(x:545,y:154);
        var battle = Battle(terrain,regiment);
        Move(battle,regiment.Id,new(812,154));
        Steps(battle,2100);
        Assert.True((regiment.Position-new Vec2(812,154)).Length<3,
            $"Farm approach stalled at {regiment.Position}: {regiment.Navigation.Status}");
    }

    [Fact] public void FogComposesWithForestAndRidgeVisibility()
    {
        var clear=new TerrainMap();var fog=new TerrainMap(environment:new(Weather:new(WeatherType.Fog,VisibilityLimit:180)));
        Assert.True(clear.Visibility(new(100,400),new(400,400)).Visible);Assert.False(fog.Visibility(new(100,400),new(400,400)).Visible);Assert.Equal("fog",fog.Visibility(new(100,400),new(400,400)).Reason);Assert.True(fog.Visibility(new(100,400),new(250,400)).Transmission<1);
        var ridge=new TerrainMap([new(200,400,15,100,20,true)],environment:new(Weather:new(WeatherType.Fog,VisibilityLimit:300)));Assert.False(ridge.Visibility(new(100,400),new(280,400)).Visible);
    }
    [Fact] public void FogRestrictsManualAndAiArtilleryAcquisitionButNotPhysicalFlight()
    {
        var map=new TerrainMap(environment:new(Weather:new(WeatherType.Fog,VisibilityLimit:180)));var gun=Unit(type:"artillery");var enemy=Unit(1,army:1,x:650);var b=new BattleSimulation([gun,enemy],new(){Width=1000,Height=800,CombatEnabled=true,ArtilleryEnabled=true},map);
        Assert.False(b.Perceives(gun,enemy));Assert.False(b.Combat.CanFire(gun,enemy));b.Artillery.Add(new(){OwnerId=0,Position=new(400,100),Height=25,Velocity=new(100,0),VerticalSpeed=5});for(int i=0;i<25;i++)b.Artillery.Update();Assert.Contains(b.Artillery.Projectiles,p=>p.Position.X>600);
    }
    [Fact] public void ClearWithoutFeaturesPreservesTheLegacyExactPaths()
    {
        var a=new ScenarioDefinition{Units=[new(){Id=0,Position=new(200,300),Order=new(OrderKind.Move,new(450,300))},new(){Id=1,Army=1,Position=new(800,600)}]};var first=a.Create();var second=(a with{Terrain=new([],[],new(Weather:new(WeatherType.Clear)))}).Create();for(int i=0;i<100;i++){a.IssueScheduled(first);a.IssueScheduled(second);first.Step();second.Step();}Assert.Equal(JsonSerializer.Serialize(first.Snapshot(),ScenarioJson.Options),JsonSerializer.Serialize(second.Snapshot(),ScenarioJson.Options));
    }

    [Fact] public void RainReloadUsesExistingWeaponTimingAndDoesNotDisorderStationaryTroops()
    {
        BattleSimulation Shoot(WeatherType weather){var a=Unit(x:250);var z=Unit(1,x:390,army:1,facing:Math.PI);return new([a,z],new(){Width=1000,Height=800,CombatEnabled=true},new(environment:new(Weather:new(weather))));}
        var clear=Shoot(WeatherType.Clear);var rain=Shoot(WeatherType.Rain);
        Assert.True(clear.Combat.Fire(clear.Units[0],clear.Units[1]));Assert.True(rain.Combat.Fire(rain.Units[0],rain.Units[1]));
        Assert.Equal(clear.Units[0].ReloadLeft*1.08,rain.Units[0].ReloadLeft,10);
        var resting=Unit();resting.Cohesion=60;var b=Battle(new(environment:new(Weather:new(WeatherType.Rain))),resting);Steps(b,100);
        Assert.True(resting.Cohesion>=60);Assert.Equal(0,resting.TerrainLoss);
    }
    [Fact] public void FireCrossesWaterAndCoverModifiesActualVolleyProbability()
    {
        var a=Unit(x:430);var z=Unit(1,x:580,army:1,facing:Math.PI);var b=new BattleSimulation([a,z],new(){Width=1000,Height=800,CombatEnabled=true},Map());
        Assert.True(b.Combat.CanFire(a,z));Assert.True(b.Combat.Fire(a,z));
        var work=new DefenceDefinition("wall",new(560,400),Math.PI,100,ProtectionDepth:36);
        var defended=new BattleSimulation([Unit(x:430),Unit(1,x:580,army:1,facing:Math.PI)],new(){Width=1000,Height=800,CombatEnabled=true},new(environment:new(Defences:[work])));
        Assert.True(defended.Combat.Fire(defended.Units[0],defended.Units[1]));
        Assert.Equal(a.LastVolleyProbability*.7,defended.Units[0].LastVolleyProbability,10);
        Assert.Equal(.65,defended.Terrain.Environment.Defence(defended.Units[1],new(420,400),true));
        Assert.Equal(1,defended.Terrain.Environment.Defence(defended.Units[1],new(800,400),true));
    }
    [Fact] public void WaterTerminatesLowCannonballsButDoesNotStopAirborneFlight()
    {
        var gun=Unit(type:"artillery");var b=new BattleSimulation([gun],new(){Width=1000,Height=800,CombatEnabled=true,ArtilleryEnabled=true},Map());
        var p=b.Artillery.Add(new(){OwnerId=0,Position=new(480,300),Velocity=new(100,0),Height=.2,VerticalSpeed=-5});
        b.Artillery.AdvancePiece(p,.2,true);Assert.Equal(0,p.Energy);Assert.Contains(b.Events,e=>e.Kind=="projectile_water");
        var high=b.Artillery.Add(new(){OwnerId=0,Position=new(450,300),Velocity=new(1000,0),Height=30});
        b.Artillery.AdvancePiece(high,.1,true);Assert.True(high.Position.X>540 && high.Energy>0);
    }
    [Fact] public void FordPreventsStoredChargeMomentumAndArtilleryCannotUseModerateFord()
    {
        var u=Unit(type:"cavalry",x:500,y:600);u.TransitCompact=true;u.ChargeMomentum=1;u.ChargeDistance=130;
        var b=new BattleSimulation([u],new(){Width=1000,Height=800,CavalryEnabled=true},Map([Ford()]));b.Step();Assert.True(u.ChargeMomentum<=.15);Assert.Equal(0,u.ChargeDistance);
        var gun=Unit(type:"artillery",y:600);var blocked=Battle(Map([Ford()]),gun);Move(blocked,0,new(750,600));Steps(blocked,1000);Assert.True(gun.Position.X<470);Assert.True(blocked.Navigation.Plans<40);
    }
    [Fact] public void RoutingFindsARealBankEscapeAndCannotOverrideWaterWithOrdinaryOrders()
    {
        var fleeing=Unit(x:430);fleeing.State=MoraleState.Routing;fleeing.Morale=5;fleeing.LastAttackerId=1;
        var enemy=Unit(1,x:150,army:1);enemy.HoldFire=true;var support=Unit(2,x:150,y:740);support.HoldFire=true;
        var b=new BattleSimulation([fleeing,enemy,support],new(){Width=1000,Height=800,CombatEnabled=true,MoraleEnabled=true},Map());
        var start=fleeing.Position;Move(b,0,new(700,400));Steps(b,300);
        Assert.True(fleeing.Position.X<470);Assert.True((fleeing.Position-start).Length>15,$"Fleeing unit stuck at {fleeing.Position}");
    }
    [Fact] public void EnvironmentCustomRecipesRoundTripAndOldScenariosDefaultToClear()
    {
        var c=BattleConfiguration.Parse("{\"version\":1,\"name\":\"Old test\",\"blue\":{\"infantry\":1},\"red\":{\"infantry\":1}}").Prepare();
        Assert.True(c.Scenario().Create().Terrain.Environment.Legacy);
        var environmental=c with{Terrain=new([],[],new(Rivers:[River()],Crossings:[Bridge()],Roads:[new("road","Road",[new(100,400),new(900,400)])],Weather:new(WeatherType.Rain)))};
        var loaded=BattleConfiguration.Parse(environmental.ToJson());Assert.Equal(WeatherType.Rain,loaded.Terrain!.Environment!.Weather!.Type);Assert.Single(loaded.Terrain.Environment.Crossings!);
    }
    [Fact] public void TwoRiversAndAPreferredCrossingRemainConnected()
    {
        var r1=River() with{Points=[new(350,-100),new(350,900)]};var r2=River() with{Id="second",Points=[new(650,-100),new(650,900)]};
        var c1=Bridge() with{Position=new(350,400)};var c2=Bridge("second-bridge") with{RiverId="second",Position=new(650,400)};
        var u=Unit(x:180);var b=Battle(new(environment:new(Rivers:[r1,r2],Crossings:[c1,c2])),u);Move(b,0,new(820,400),"bridge");Steps(b,3800);Assert.True(u.Position.X>790,$"{u.Position}: {u.Navigation.Status}");
        Assert.Throws<ArgumentException>(()=>Move(b,0,new(100,400),"missing"));
    }

    [Fact]
    public void NarrowObliqueBridgeCanBeEnteredFromAnOffsetApproach()
    {
        var bridge=Bridge(width:23) with {Facing=.62};
        var unit=Unit(x:310,y:525,facing:-1);
        var battle=Battle(Map([bridge]),unit);
        Move(battle,unit.Id,new(730,390));
        Steps(battle,3400);
        Assert.True(unit.Position.X>710,$"{unit.Position}: {unit.Navigation.Status}");
    }

    [Fact]
    public void CloselySpacedBridgesUseTheActualRegimentFootprintBetweenRivers()
    {
        var first=River() with {Points=[new(350,-100),new(350,900)]};
        var second=first with {Id="second",Points=[new(485,-100),new(485,900)]};
        var left=Bridge() with {Position=new(350,400)};
        var right=Bridge("second-bridge") with {RiverId="second",Position=new(485,400)};
        var unit=Unit(x:150);
        var battle=Battle(new TerrainMap(environment:new(Rivers:[first,second],Crossings:[left,right])),unit);
        Move(battle,unit.Id,new(730,400));
        Steps(battle,4400);
        Assert.True(unit.Position.X>710,$"{unit.Position}: {unit.Navigation.Status}");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARegimentCanStopOnTheBridgeAndReturnOverTheSameBank(bool stopWithMove)
    {
        var unit=Unit(x:370);
        unit.Formation=Formation.Column;
        var battle=Battle(Map([Bridge(width:23)]),unit);
        var firstGoal=new Vec2(stopWithMove ? 500 : 710,400);
        Move(battle,unit.Id,firstGoal);
        for(int i=0;i<1500 && unit.Position.X<498;i++)Steps(battle,1);
        Assert.InRange(unit.Position.X,498,503);
        if(!stopWithMove)battle.Issue(new(unit.Id,new(OrderKind.Hold)));
        Steps(battle,100);
        Assert.InRange(unit.Position.X,498,501);
        Assert.Contains(unit.Id,battle.Navigation.Occupants["bridge"]);
        Assert.Equal("Holding on bridge",unit.Navigation.Status);

        var stopped=unit.Position;
        var facing=unit.Facing;
        battle.Issue(new(unit.Id,new(OrderKind.AboutTurn)));
        Steps(battle,5);
        Assert.Equal(stopped,unit.Position);
        Assert.Equal(facing,unit.Facing);
        Assert.True(unit.AboutTurnTicks>0);
        Move(battle,unit.Id,new(275,410));
        int ticks=5;
        for(;ticks<35 && unit.AboutTurnTicks>0;ticks++)Steps(battle,1);
        var wheelTicks=Math.PI/(unit.Archetype.TurnRate*Formations.Get(unit.Formation).Turn*Rules.Dt);
        Assert.True(ticks<wheelTicks);
        Assert.Equal(Math.PI,Math.Abs(Vec2.AngleDelta(facing,unit.Facing)),5);
        for(int i=0;i<1900 && unit.Position.X>280;i++)
        {
            Steps(battle,1);
            Assert.True(unit.Position.X<503);
        }
        Assert.True(unit.Position.X<280,$"{unit.Position} {unit.Navigation.Status}");
        Assert.Empty(battle.Navigation.Occupants);
    }

    [Fact]
    public void AStoppedBatteryCanReverseWhileLimberedOnTheBridge()
    {
        var gun=Unit(type:"artillery",x:378);
        var battle=Battle(Map([Bridge(width:23)]),gun);
        Move(battle,gun.Id,new(710,400));
        for(int i=0;i<2000 && gun.Position.X<498;i++)Steps(battle,1);
        Assert.True(gun.TransitCompact && gun.Limbered);
        Assert.InRange(gun.Position.X,498,501);
        battle.Issue(new(gun.Id,new(OrderKind.Hold)));
        Steps(battle,250);
        Assert.True(gun.TransitCompact && gun.Limbered);
        Assert.InRange(gun.Position.X,498,501);

        battle.Issue(new(gun.Id,new(OrderKind.AboutTurn)));
        Move(battle,gun.Id,new(350,400));
        Steps(battle,1600);
        Assert.True(gun.Position.X<355,$"{gun.Position} {gun.Navigation.Status}");
        Assert.False(gun.TransitCompact);
    }

    [Fact]
    public void VistulaRaisedBanksLeaveTheBridgeAndFordApproachesGraded()
    {
        var terrain=BuiltInTerrain("vistula");
        var env=terrain.Environment.Definition;
        var former=new TerrainMap(terrain.Hills.ToArray(),terrain.Forests.ToArray(),
            env with {Rivers=env.Rivers!.Select(r=>r with {BankHeight=0}).ToArray()});
        foreach(var point in new Vec2[]{new(500,193),new(634,193)})
            Assert.InRange(terrain.Elevation(point)-former.Elevation(point),2.5,3.2);
        foreach(var point in new Vec2[]{new(600,193),new(528,400),new(672,400),new(550,650),new(650,650)})
            Assert.Equal(former.Elevation(point),terrain.Elevation(point),6);
    }

    [Fact]
    public void ANewOrderOnTheBridgeAutomaticallyReversesTowardsTheEntryBank()
    {
        var unit=Unit(x:300);
        var battle=Battle(Map([Bridge(width:23)]),unit);
        Move(battle,unit.Id,new(700,400));
        for(int i=0;i<1400 && unit.Position.X<498;i++)Steps(battle,1);
        Assert.True(battle.Terrain.Environment.InRiver(unit.Position));
        double furthest=unit.Position.X;
        Move(battle,unit.Id,new(270,415));
        Steps(battle,1);
        Assert.True(unit.AboutTurnTicks>0);
        for(int i=0;i<2700 && unit.Position.X>280;i++)
        {
            Steps(battle,1);
            Assert.True(unit.Position.X<=furthest+.1,$"{unit.Position}: {unit.Navigation.Status}");
        }
        Assert.True(unit.Position.X<280,$"{unit.Position}: {unit.Navigation.Status}");
        Assert.Empty(battle.Navigation.Occupants);
    }

    [Fact]
    public void AnAboutTurnLetsAColumnReverseInAFordTooNarrowToWheel()
    {
        var unit=Unit(x:500,y:600);
        unit.Formation=Formation.Column;
        var battle=Battle(Map([Ford() with {Width=23}]),unit);
        Move(battle,unit.Id,new(320,600));
        Steps(battle,1);
        Assert.True(unit.AboutTurnTicks>0);
        for(int i=0;i<1900 && unit.Position.X>330;i++)
        {
            Steps(battle,1);
            Assert.True(unit.Position.X<=500.1);
        }
        Assert.True(unit.Position.X<330,$"{unit.Position}: {unit.Navigation.Status}");
    }

    [Fact]
    public void AColumnAlreadyOnTheDeckCanFindTheFarBank()
    {
        var unit=Unit(x:500);
        unit.Formation=Formation.Column;
        var battle=Battle(Map([Bridge(width:23)]),unit);
        Move(battle,unit.Id,new(710,400));
        Steps(battle,2000);
        Assert.True(unit.Position.X>700,$"{unit.Position}: {unit.Navigation.Status}");
    }

    [Fact]
    public void ChangingThePreferredBridgeReplansEvenWithTheSameDestination()
    {
        var unit=Unit(x:300);
        var battle=Battle(Map([Bridge("north",300),Bridge("south",500)]),unit);
        Move(battle,unit.Id,new(700,400),"north");
        Steps(battle,10);
        Move(battle,unit.Id,new(700,400),"south");
        Steps(battle,10);
        Assert.Equal(2,unit.Navigation.Waypoints.Count);
        Assert.All(unit.Navigation.Waypoints.Take(2),p=>Assert.Equal(500,p.Y,8));
        Steps(battle,3000);
        Assert.True(unit.Position.X>690,$"{unit.Position}: {unit.Navigation.Status}");
    }
    [Theory][InlineData("river")][InlineData("bridge")][InlineData("ford")][InlineData("roads")][InlineData("defences")][InlineData("rain")][InlineData("fog")][InlineData("vistula")]
    public void EveryEnvironmentLaboratoryIsDeterministicAndFootprintSafe(string name)
    {
        string Run(){var d=CombatScenarios.Get("environment-"+name);var b=d.Create();for(int n=0;n<1200 && b.Result is null;n++){d.IssueScheduled(b);Steps(b,1);}return JsonSerializer.Serialize(new{snapshot=b.Snapshot(),events=b.Events,draws=b.Random.Draws},ScenarioJson.Options);}
        Assert.Equal(Run(),Run());
    }

    [Fact] public void EarthworksReduceRealChargeImpactWithoutBecomingProjectileShields()
    {
        BattleSimulation Encounter(bool works){var a=Unit(type:"cavalry",x:540);var target=Unit(1,x:580,army:1,facing:Math.PI);var map=new TerrainMap(environment:works?new(Defences:[new("work",new(560,400),Math.PI,100,ProtectionDepth:36)]):null);var b=new BattleSimulation([a,target],new(){Width=1000,Height=800,CombatEnabled=true,MoraleEnabled=true,CavalryEnabled=true,ArtilleryEnabled=true},map);a.CavalryState=CavalryState.Charging;a.ChargeMomentum=1;a.Velocity=new(12,0);b.Cavalry.Impact(a,target);return b;}
        var open=Encounter(false);var behind=Encounter(true);Assert.True(behind.Metrics.ImpactMoraleShock<open.Metrics.ImpactMoraleShock);Assert.True(behind.Metrics.ImpactCasualties<=open.Metrics.ImpactCasualties);
        var old=behind.Units[1].Strength;var p=behind.Artillery.Add(new(){OwnerId=0,Position=new(550,400),Velocity=new(1000,0),Height=1});behind.Artillery.AdvancePiece(p,.05,true);Assert.True(behind.Units[1].Strength<old);
        behind.Units[1].State=MoraleState.Shaken;behind.Units[1].Cohesion=80;Assert.Equal(.7,behind.Terrain.Environment.Defence(behind.Units[1],new(400,400)));Assert.Equal(1,behind.Terrain.Environment.Defence(behind.Units[1],new(400,400),true));
    }
    [Fact] public void OpposingCrossingTrafficRemainsOrdinaryCombat()
    {
        var a=Unit(x:250);var enemy=Unit(1,x:750,army:1,facing:Math.PI);var b=new BattleSimulation([a,enemy],new(){Width=1000,Height=800,CombatEnabled=true},Map([Bridge()]));Move(b,0,new(750,400));Move(b,1,new(250,400));Steps(b,2200);
        Assert.True(b.Metrics.Casualties>0);Assert.True(b.Metrics.MeleeExchanges>0 || !a.Active || !enemy.Active,"Enemy formations must fight or be destroyed; crossing access never makes them harmless.");
    }
    [Fact] public void FogAcquisitionUsesTheSameRestrictionsForAutonomousRegiments()
    {
        var def=new ScenarioDefinition{Width=1000,Height=800,CombatEnabled=true,AiEnabled=true,AiArmies=[0,1],Terrain=new([],[],new(Weather:new(WeatherType.Fog,VisibilityLimit:180))),Units=[new(){Id=0,Position=new(200,300)},new(){Id=1,Army=1,Position=new(800,300),Facing=Math.PI}]};var b=def.Create();Steps(b,30);
        Assert.All(b.Units,u=>Assert.Null(u.AiTarget));Assert.Equal(0,b.Metrics.Volleys);Assert.All(b.Units,u=>Assert.Contains("No detected enemy",u.AiIntention));
    }
}
