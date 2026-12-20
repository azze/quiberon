namespace Quiberon.Simulation;

public enum VolleyRank { Front, Rear }
public readonly record struct VolleyCalculation(int Shots,double Probability,double LaneFactor,double Distance,VolleyRank? Rank=null);
public readonly record struct MeleeCalculation(double Power,double Shock,double Flank,double Terrain);

/// <summary>Shared musket, damage and sustained-melee rules from combat.py; no army AI planner.</summary>
public sealed partial class CombatSystem(BattleSimulation battle)
{
    private SpatialIndex? index;
    private readonly Dictionary<int,int> groups=new();
    private bool groupsDirty=true;
    private HashSet<(int,int)> engaged=new(),contacts=new();
    public int EngagementCount=>engaged.Count;
    public bool IsEngaged(Regiment a,Regiment b)=>a.Active && b.Active && engaged.Contains(Key(a,b)) && (fronts.ContainsKey(Key(a,b)) || a.Touching(b,battle.Rules.MeleeDisengageDistance));
    public void PreparePhase(IReadOnlyList<Regiment> active)
    { index=active.Count>=12?new SpatialIndex(active):null;groupsDirty=true; }
    public Visibility Sight(Regiment a,Regiment b)
    =>SightFrom(a,b,a.Position);
    public Visibility SightFrom(Regiment a, Regiment b, Vec2 origin) =>
        InfantrySight(a, b, origin, out _);

    private Visibility InfantrySight(Regiment a, Regiment b, Vec2 origin, out double openShare)
    {
        double opacity = HistoricalCommanders.Has(a, "cossack_screen") ? .9 : 1;
        if (battle.Rules.SpecialistsEnabled && battle.Terrain.Forests.Count > 0)
        {
            opacity *= 1 + (b.Archetype.Concealment - 1) * battle.Terrain.ForestDensity(b.Position);
            opacity *= 1 - (1 - a.Archetype.ForestVision) * battle.Terrain.ForestDensity(origin);
        }
        var centre = battle.Visibility.Query(origin, b.Position, opacity);
        openShare = 1;
        if (battle.Terrain.Environment.Buildings.Count == 0 || !battle.UsesSharedMarch(a.Id) ||
            a.Archetype.Category != UnitCategory.Infantry || a.FiringRange <= 0 ||
            (!centre.Visible && centre.Reason != "building")) return centre;

        // Pair corresponding files across the two frontages. Reverse one side
        // for opposing lines so every ray doesn't cross the same central point.
        var side = origin == a.Position ? a.Rect.Side : Vec2.Direction(Vec2.AngleTo(origin, b.Position) + Math.PI / 2);
        var endSide = b.Rect.Side;
        if (side.Dot(endSide) < 0) endSide *= -1;
        double pad = .4 * Math.Max(a.Width, b.Width);
        if (!battle.Terrain.Environment.Farm.Near(new(Math.Min(origin.X,b.Position.X)-pad,
            Math.Min(origin.Y,b.Position.Y)-pad, Math.Max(origin.X,b.Position.X)+pad,
            Math.Max(origin.Y,b.Position.Y)+pad))) return centre;
        int open = centre.Visible ? 1 : 0;
        bool building = centre.Reason == "building";
        double transmission = centre.Transmission, vegetation = centre.Vegetation;
        for (int i = -2; i <= 2; i++)
        {
            if (i == 0) continue;
            var ray = battle.Visibility.Query(origin + side * (.2 * i * a.Width),
                b.Position + endSide * (.2 * i * b.Width), opacity);
            building |= ray.Reason == "building";
            if (!ray.Visible) continue;
            open++;
            transmission += ray.Transmission;
            vegetation += ray.Vegetation;
        }
        if (!building) return centre;
        openShare = open / 5.0;
        if (open == 0) return centre with { Transmission = 0 };
        return new(true, transmission / open, vegetation / open, "partial building cover");
    }
    private static bool Enemy(Regiment a,Regiment? b)=>b is {Active:true} && a.Id!=b.Id && a.Army!=b.Army;
    public Regiment? Designated(Regiment u)=>u.Order.Kind is OrderKind.Attack or OrderKind.Charge or OrderKind.Pursue or OrderKind.FireAt && Enemy(u,battle.Unit(u.Order.TargetId??-1))?battle.Unit(u.Order.TargetId!.Value):null;
    public IEnumerable<Regiment> Nearby(Vec2 point,double radius)=>Candidates(point,point,radius);
    public bool CanMelee(Regiment u)=>!u.NonCombatant && (u.Archetype.MeleeOnly || u.CombatCapable || battle.Rules.CavalryEnabled && u.Archetype.Category==UnitCategory.Cavalry || battle.Rules.MoraleEnabled && u.Archetype.Category!=UnitCategory.Cavalry);
    private Regiment? NearestVisible(Regiment u)
    {
        var preferred=battle.Unit(u.Order.TargetId??-1);
        if(Enemy(u,preferred) && Sight(u,preferred!).Visible)return preferred;
        return battle.Units.Where(e=>Enemy(u,e)).OrderBy(e=>(e.Position-u.Position).LengthSquared).ThenBy(e=>e.Id).FirstOrDefault(e=>Sight(u,e).Visible);
    }
    public void FaceThreat(Regiment u,Vec2 point)
    {
        if(u.AboutTurnTicks>0 || battle.Navigation.OnBridge(u) is not null || u.Navigation.InTransit || u.InfantryCharging || u.TransitionLeft>0 || u.SettlingFacing is not null || battle.Rules.CavalryEnabled && u.Archetype.Category==UnitCategory.Cavalry && u.CavalryState is CavalryState.Charging or CavalryState.Recoil or CavalryState.Reforming)return;
        // Dress the existing four faces on a halt. Never wheel the whole
        // square to follow a target already covered by another face.
        double heading=u.CompanySquare ? u.Facing : Vec2.AngleTo(u.Position,point);
        battle.TryFlexibleAim(u,heading);
    }
    internal double EngagementRange(Regiment u) => u.FiringRange *
        (Designated(u) != null ? 1 : battle.Ai.Autonomous(u) ? CommanderSystem.Policy(u).FiringDistance : .85);

    public Vec2? Intent(Regiment u)
    {
        u.TargetId=null;u.PursuitId=null;u.SightState="none";
        if(battle.Rules.MoraleEnabled)
        {
            if(u.State==MoraleState.Routing)return RoutingSystem.Destination(battle,u);
            u.RoutHeading=null;u.RoutNextPlan=0;
            if(u.Order.Kind==OrderKind.Withdraw)
            {
                if(u.Position.X<18 || u.Position.X>battle.Rules.Width-18)
                {u.Withdrawn=true;battle.Metrics.Escapes++;battle.Emit("withdraw",u,null,u.Position,2,0,$"{u.Name}: ordered withdrawal, {u.Strength} survivors");return null;}
                return new Vec2(u.Army==0?10:battle.Rules.Width-10,u.Position.Y);
            }
            if(u.State==MoraleState.Rallying)return null;
        }
        if(u.AboutTurnTicks>0)return null;
        bool cavalry=battle.Rules.CavalryEnabled && u.Archetype.Category==UnitCategory.Cavalry;
        if(u.Order.Kind is OrderKind.HoldFire or OrderKind.ResumeFire) { return null; }
        if(!u.CombatCapable && !cavalry && !u.Archetype.MeleeOnly)return u.Order.Kind is OrderKind.Move or OrderKind.Disengage or OrderKind.Advance or OrderKind.Defend?u.Order.Destination:null;
        if(u.Order.Kind==OrderKind.Pursue && battle.Unit(u.Order.TargetId??-1) is not {Active:true,State:MoraleState.Routing})
        {if(cavalry)battle.Cavalry.Cancel(u,"Explicit pursuit target escaped, died or recovered");u.Order=new(OrderKind.Hold);return null;}
        var target=Designated(u)??NearestVisible(u);
        if(target is not null)
        {
            u.TargetId=target.Id;
            var sight=InfantrySight(u,target,u.Position,out double openShare);
            u.SightState=sight.Visible && openShare==1 ? sight.State : sight.Reason;
            u.SightTransmission=sight.Transmission;
            if(sight.Visible)u.LastSeenTargetPosition=target.Position;
            else if(battle.Rules.MoraleEnabled)u.TargetId=null;
        }
        if(cavalry && target is {State:MoraleState.Routing} && u.TargetId==target.Id && u.Order.Kind is OrderKind.Attack or OrderKind.Advance or OrderKind.Charge or OrderKind.Pursue)u.PursuitId=target.Id;
        if(u.Order.Kind is OrderKind.Move or OrderKind.Disengage || u.Order.Kind==OrderKind.Advance && u.Order.Facing is not null && u.Order.Destination is { } d && (d-u.Position).Length<1)return u.Order.Destination;
        if(u.Order.Kind==OrderKind.Skirmish && battle.Rules.AiEnabled && target is not null)return battle.Ai.Skirmish(u,target);
        if(u.Order.Kind is OrderKind.Attack or OrderKind.Advance or OrderKind.Charge or OrderKind.Pursue or OrderKind.FireAt)
        {
            if (u.CompanyFronts && u.Order.Kind != OrderKind.Charge && u.Companies!.Any(c=>c.MeleeTargetId.HasValue)) return null;
            if(target is null)return u.Order.Destination;
            if (!cavalry && u.CompanyFronts && u.Order.Kind is (OrderKind.Attack or OrderKind.Advance or OrderKind.FireAt) &&
                CompanyContact(u,target) is { } contact)
            {
                u.TargetId=target.Id;
                u.LastSeenTargetPosition=target.Position;
                u.SightState="company contact";
                u.SightTransmission=contact.Sight.Transmission;
                FaceThreat(u,target.Position);
                return null;
            }
            if(u.Archetype.Category!=UnitCategory.Artillery && !Sight(u,target).Visible)return u.LastSeenTargetPosition??u.Order.Destination;
            if(u.Order.Kind==OrderKind.FireAt){FaceThreat(u,target.Position);return null;}
            var key=Key(u,target);
            bool pursuing=cavalry && target.State==MoraleState.Routing && u.Cohesion>=battle.Rules.PursuitMinCohesion && u.Fatigue<battle.Rules.PursuitMaxFatigue;
            if (!cavalry && u.CompanyLine && u.Order.Kind == OrderKind.Charge && target.Archetype.Category == UnitCategory.Infantry)
                return target.Position;
            if(!pursuing && !u.InfantryCharging && engaged.Contains(key) && u.Touching(target)) { FaceThreat(u,target.Position);return null; }
            if(cavalry || u.Archetype.MeleeOnly || u.Order.Kind==OrderKind.Charge)return target.Position;
            double range=u.FiringRange, distance=(target.Position-u.Position).Length;
            if(Designated(u) is { } designated && distance<=range)
            {
                var blocker=FiringBlocker(u,designated);
                if(blocker?.Army==u.Army)return designated.Position;
                FaceThreat(u,designated.Position);return null;
            }
            if(distance<=EngagementRange(u)){FaceThreat(u,target.Position);return null;}
            return target.Position;
        }
        if(u.Order.Kind==OrderKind.Defend && u.Order.Destination is { } anchor && (u.Position-anchor).Length>20)return anchor;
        if(target is not null && !(u.Order.Kind==OrderKind.Hold && u.Order.Facing is not null) && (target.Position-u.Position).Length<=u.FiringRange && Math.Abs(Vec2.AngleDelta(u.Facing,Vec2.AngleTo(u.Position,target.Position)))<Math.PI/2)FaceThreat(u,target.Position);
        return null;
    }
    public static bool InArc(Regiment shooter,Regiment target,double halfArc)=>Math.Abs(Vec2.AngleDelta(shooter.Facing,Vec2.AngleTo(shooter.Position,target.Position)))<=halfArc;
    public IEnumerable<Regiment> SegmentCandidates(Vec2 a,Vec2 b)=>Candidates(a,b);
    private IEnumerable<Regiment> Candidates(Vec2 a,Vec2 b,double padding=0)=>index?.Segment(a,b,padding)??battle.Units;
    private void EnsureGroups()
    {
        if(!groupsDirty)return;
        groups.Clear();var active=battle.Units.Where(u=>u.Active).ToArray();
        foreach(var u in active)groups[u.Id]=u.Id;
        int Root(int id){while(groups[id]!=id){groups[id]=groups[groups[id]];id=groups[id];}return id;}
        foreach(var(a,b) in SpatialIndex.Candidates(active))if(a.Army==b.Army && (a.CompanyFronts || b.CompanyFronts ? a.OverlapArea(b)>1e-8 : OrientedRect.Separation(a.Rect,b.Rect)is not null))groups[Root(b.Id)]=Root(a.Id);
        foreach(var u in active)groups[u.Id]=Root(u.Id);
        groupsDirty=false;
    }
    public double LaneCover(Regiment shooter,Regiment target,Regiment obstacle,Vec2? origin=null)
    {
        var start=origin??shooter.Position;
        var side=Vec2.Direction(Vec2.AngleTo(start,target.Position)+Math.PI/2);
        double sourceZ=0,targetZ=0,obstacleZ=0;
        if(!battle.Terrain.Empty){sourceZ=battle.Terrain.Elevation(start)+1.7;targetZ=battle.Terrain.Elevation(target.Position)+1.7;obstacleZ=battle.Terrain.Elevation(obstacle.Position)+1.7;}
        int covered=0;
        foreach(double fraction in new[]{-.35,0,.35})
        {
            var shift=side*(shooter.Width*fraction);
            if(obstacle.FirstIntersection(start+shift,target.Position+shift) is not { } entry)continue;
            if(!battle.Terrain.Empty && sourceZ+(targetZ-sourceZ)*entry>obstacleZ+battle.Rules.FriendlyFireClearance)continue;
            covered++;
        }
        return covered/3.0;
    }
    public Regiment? FiringBlocker(Regiment shooter,Regiment target,Vec2? origin=null)
    {
        if(shooter.Archetype.Category==UnitCategory.Artillery)return null;
        battle.Metrics.FiringBlockerChecks++;EnsureGroups();var start=origin??shooter.Position;
        Regiment? best=null;double first=double.PositiveInfinity;
        foreach(var u in Candidates(start,target.Position))
        {
            if(!u.Active || u.Id==shooter.Id || u.Id==target.Id)continue;
            if(u.FirstIntersection(start,target.Position) is not { } entry)continue;
            if(groups[u.Id]==groups[target.Id])continue;
            if(origin is null && groups[u.Id]==groups[shooter.Id] && shooter.OverlapArea(u)>1e-8)continue;
            if(u.Army==shooter.Army && (u.Formation==Formation.Skirmish || LaneCover(shooter,target,u,origin)<.99))continue;
            if(entry<first || entry==first && u.Id<best!.Id){first=entry;best=u;}
        }
        return best;
    }
    public double FriendlyFireFactor(Regiment shooter,Regiment target)
    {
        if(shooter.Archetype.Category!=UnitCategory.Infantry)return 1;
        double shared=1,cover=0;
        foreach(var friend in Candidates(shooter.Position,target.Position,shooter.Width/2))
        {
            if(friend.Id==shooter.Id || !friend.Active || friend.Army!=shooter.Army)continue;
            double density=friend.Formation==Formation.Skirmish?battle.Rules.FriendlyLooseDensity:1;
            double area=shooter.OverlapArea(friend);
            if(area>1e-8)shared+=Math.Min(1,area/shooter.OccupiedArea())*density;
            else cover=Math.Max(cover,LaneCover(shooter,target,friend)*density);
        }
        return Math.Clamp((1-cover)/shared,0,1);
    }
    public bool CanFire(Regiment shooter,Regiment target)
    {
        if (shooter.Archetype.Category == UnitCategory.Artillery && shooter.AvailableGuns == 0) return false;
        if(!battle.Terrain.Environment.InVisibility(shooter.Position,target.Position) || shooter.Archetype.Category==UnitCategory.Artillery && (shooter.TransitCompact || shooter.Navigation.CrossingId.Length>0) || shooter.InfantryCharging || shooter.HoldFire || shooter.Archetype.Category==UnitCategory.Artillery && (shooter.Limbered || shooter.SetupLeft>0))return false;
        if(shooter.Archetype.Weapon is null || !shooter.Effective || !shooter.CombatCapable || !Enemy(shooter,target))return false;
        if (shooter.CompanyFronts) return CompanyContact(shooter,target) != null;
        double range=shooter.FiringRange;
        if((target.Position-shooter.Position).LengthSquared>range*range || !InArc(shooter,target,battle.Rules.FiringHalfArc))return false;
        if(shooter.Archetype.Category==UnitCategory.Artillery && battle.Ai.Autonomous(shooter) && (!battle.Perceives(shooter,target) || battle.Ai.UnsafeShot(shooter,target)))return false;
        return (shooter.Archetype.Category==UnitCategory.Artillery || Sight(shooter,target).Visible) && FiringBlocker(shooter,target)is null;
    }
    public Regiment? SelectFireTarget(Regiment u)
    {
        if(u.Archetype.Weapon is null || u.AboutTurnTicks>0 || u.RepeatingFire is not null && u.ReloadLeft>0)return null;
        if(Designated(u)is { } designated)return CanFire(u,designated)?designated:null;
        var preferred=battle.Unit(u.Order.TargetId??-1);
        if(preferred is not null && CanFire(u,preferred))return preferred;
        double range=u.FiringRange;
        return Candidates(u.Position,u.Position,range).Where(e=>Enemy(u,e) && (e.Position-u.Position).LengthSquared<=range*range)
            .OrderBy(e=>(e.Position-u.Position).LengthSquared).ThenBy(e=>e.Id).FirstOrDefault(e=>CanFire(u,e) && battle.Perceives(u,e));
    }
    public double ForestCover(Regiment u)=>battle.Terrain.Forests.Count>0?battle.Terrain.MovementEffect(u,Vec2.Zero).Forest:0;
    private double InfantryTargetExposure(Regiment shooter, Regiment target, Vec2 origin, InfantryCompany? section)
    {
        double formationFactor = target.Formation == Formation.Skirmish ? .65 : 1;
        if (shooter.Archetype.Category != UnitCategory.Infantry ||
            target.Archetype.Category != UnitCategory.Infantry) return formationFactor;

        const double aimedShare = .35;
        var march = battle.March(target.Id);
        if (march == null || march.Count == 0)
            return formationFactor * (aimedShare + (1 - aimedShare) * target.Strength / target.MaximumStrength);

        var body = section?.Rect ?? target.Rect;
        var direction = (body.Position - origin).Normalized;
        var side = new Vec2(-direction.Y, direction.X);
        // Keep holes inside the intended frontage, but include stragglers and troops in transit.
        double right = Math.Max(1, body.Extent(side)), left = -right;
        for (int i = 0; i < march.Count; i++)
        {
            if (section != null && march.CompanyAt(i) != section.Index) continue;
            double across = (march.PositionAt(i) - body.Position).Dot(side);
            left = Math.Min(left, across - march.AgentRadius);
            right = Math.Max(right, across + march.AgentRadius);
        }

        double width = right - left;
        int lanes = Math.Clamp((int)Math.Ceiling(width / 3), 1, 64);
        Span<int> counts = stackalloc int[lanes];
        counts.Clear();
        for (int i = 0; i < march.Count; i++)
        {
            if (section != null && march.CompanyAt(i) != section.Index) continue;
            double across = (march.PositionAt(i) - body.Position).Dot(side);
            int lane = Math.Clamp((int)((across - left) * lanes / width), 0, lanes - 1);
            counts[lane]++;
        }

        // One dressed rank supplies most of a lane's exposure. A second fills
        // gaps behind it. Extra bodies in one lane cannot fill an empty neighbour.
        double filesPerLane = width / lanes / Formations.InfantryFileSpacing;
        double survivingShare = Math.Min(1, (double)target.Strength / march.Count);
        double coverage = 0;
        foreach (int count in counts)
        {
            double ranks = count * survivingShare / filesPerLane;
            coverage += .70 * Math.Min(1, ranks) + .30 * Math.Clamp(ranks - 1, 0, 1);
        }
        // Allow aimed shots at visible individuals even on a nearly empty frontage.
        return aimedShare + (1 - aimedShare) * Math.Min(1, coverage / lanes / .97);
    }

    public VolleyCalculation CalculateVolley(Regiment u,Regiment target)
    {
        var weapon=u.Archetype.Weapon??throw new InvalidOperationException("Combat-disabled unit");
        var sight = InfantrySight(u, target, u.Position, out double openShare);
        double lane=FriendlyFireFactor(u,target)*openShare,distance=(target.Position-u.Position).Length;
        VolleyRank? rank=null;
        double ready;
        if(u.Formation==Formation.Line &&
            weapon.MagazineCapacity==0 && ScenarioDefinition.IsCompanyInfantry(u.Archetype))
        {
            rank=u.Strength==1?VolleyRank.Front:u.NextLineRank;
            ready=rank==VolleyRank.Front?(u.Strength+1)/2:u.Strength/2;
        }
        else if(u.Formation==Formation.Skirmish &&
            u.Archetype.LooseVolleyParticipation is { } participation)
            ready=u.Strength*Math.Clamp(participation,0,1);
        else
        {
            double firing=u.Formation switch{Formation.Line=>1,Formation.Column=>.32,_=>.52};
            ready=u.Strength*.42*firing;
        }
        int shots=Math.Max(1,(int)(ready*lane*weapon.VolleyFraction));
        return new(shots, VolleyProbability(u,target,sight,distance,u.Position),lane,distance,rank);
    }

    private double VolleyProbability(Regiment u,Regiment target,Visibility sight,double distance,Vec2 origin, bool settled=false, InfantryCompany? section=null, InfantryCompany? source=null)
    {
        var weapon=u.Archetype.Weapon!;
        double p=battle.Rules.MusketAccuracy*(1-.65*distance/weapon.Range)*(.3+(source?.Cohesion ?? u.Cohesion)/140)*weapon.Accuracy;
        if(SpecialistSystem.Has(u,"drill"))p*=.85+.30*SpecialistSystem.Drill(u);
        p*=Math.Min(1.5,SpecialistSystem.Aimed(u,sight.Transmission)*CommanderSystem.Accuracy(u,sight.Transmission,source));
        p*=InfantryTargetExposure(u,target,origin,section);
        if(!battle.Terrain.Empty)
        {
            double cover=source == null ? ForestCover(u) : battle.Terrain.CompanyForest(source);
            double targetCover=section == null ? ForestCover(target) : battle.Terrain.CompanyForest(section);
            double depth=Math.Min(1,sight.Vegetation/40),protection=.60*targetCover*Math.Min(1,sight.Vegetation/4);
            var a=u.Archetype;bool special=battle.Rules.SpecialistsEnabled;
            double transmission=Math.Pow(sight.Transmission,1-(1-(special?a.ForestAim:1))*cover);
            p*=transmission*Math.Max(.1,1-.45*cover*(special?a.ForestFire:1)*depth)*Math.Max(.15,1-protection)*(1+((special?a.ForestAccuracy:1)-1)*SpecialistSystem.WoodlandSkill(cover));
        }
        p*=battle.Terrain.Environment.Defence(target,origin,section:section);
        if(!settled && u.Speed>.1)p*=.45;
        if(battle.Rules.MoraleEnabled)
        {if(u.State==MoraleState.Shaken)p*=battle.Rules.ShakenAccuracyFactor;else if(u.State==MoraleState.Wavering)p*=battle.Rules.WaveringAccuracyFactor;}
        return Math.Clamp(p,0,.95);
    }
    public int ScaleCasualties(int losses,double multiplier)
    {
        if(losses<=0 || multiplier==1)return losses;
        double scaled=Math.Max(0,losses*multiplier),fraction=scaled-(int)scaled;
        return (int)scaled+(fraction>1e-9 && battle.Random.NextDouble()<fraction?1:0);
    }
    public void AdvanceReload(Regiment u)
    {
        if (u.Companies != null)
        {
            foreach (var c in u.Companies)
                c.ReloadLeft = Math.Max(0, c.ReloadLeft - Rules.Dt * (u.FireMarch && c.MovedOnFireMarch ? .65 : 1));
            u.ReloadLeft = CompanyReload(u);
        }
        else if(u.RepeatingFire is { } repeating)UpdateRepeatingStatus(u,repeating);
        else u.ReloadLeft=Math.Max(0,u.ReloadLeft-Rules.Dt);
    }

    private void UpdateRepeatingStatus(Regiment u,RepeatingFire repeating)
    {
        var (rounds,reloading,nextReady)=repeating.Advance(u.Strength,battle.Tick);
        u.MagazineRounds=rounds;
        u.ReloadingRifles=reloading;
        u.ReloadLeft=nextReady*Rules.Dt;
    }

    private static int ShotTicks(double seconds)=>Math.Max(1,(int)Math.Ceiling(seconds/Rules.Dt-1e-9));

    public bool Fire(Regiment u,Regiment target)
    {
        if (u.CompanyFronts) return FireCompanies(u,target);
        if(!u.Effective || !u.CombatCapable || u.CombatState==CombatState.Melee || u.ReloadLeft>0 || u.MagazineReloading || u.TransitionLeft>0 || !CanFire(u,target))return false;
        var volley=CalculateVolley(u,target);u.FireLaneFactor=volley.LaneFactor;
        if(volley.LaneFactor<=0)return false;
        var weapon=u.Archetype.Weapon!;
        double reloadFactor=UpgradeSystem.VolleyReload(battle,u);
        double reload=Math.Max(.5,SpecialistSystem.Reload(u)*reloadFactor);
        var repeating=u.RepeatingFire;
        if(weapon.MagazineCapacity>0)
        {
            int cycle=ShotTicks(Math.Max(.5,SpecialistSystem.Reload(u,weapon.CycleSeconds)*reloadFactor));
            repeating=u.RepeatingFire??=new(weapon,u.Strength,battle.Tick,cycle);
            int shots=repeating.Fire(u.Strength,battle.Tick,cycle,ShotTicks(reload));
            UpdateRepeatingStatus(u,repeating);
            if(shots==0)return false;
            // Each fired round uses normal weapon accuracy. Partial friendly obstruction still reduces hits.
            volley=volley with {Shots=shots,Probability=volley.Probability*volley.LaneFactor};
        }
        else
        {
            u.ReloadLeft=reload;
            if (u.Companies != null) foreach (var c in u.Companies) c.ReloadLeft=reload;
        }
        u.CombatState=CombatState.Firing;u.TargetId=target.Id;
        battle.Metrics.FirstEngagement??=battle.Time;u.ShotsFired++;
        if(u.Archetype.Category==UnitCategory.Artillery){battle.Artillery.Salvo(u,target);return true;}
        if(SpecialistSystem.Aimed(u,Sight(u,target).Transmission)>1.05)SpecialistSystem.Activate(battle,u,"Aimed Fire: stationary precision volley");
        if(SpecialistSystem.Drill(u)>.2)SpecialistSystem.Activate(battle,u,"Prussian Drill: coordinated volley");
        if(SpecialistSystem.Has(u,"woodland") && ForestCover(u)>.2)SpecialistSystem.Activate(battle,u,"Woodland Warfare: firing from cover");
        u.LastVolleyProbability=volley.Probability;u.LastVolleyShots=volley.Shots;battle.Metrics.Volleys++;
        u.LastVolleyRank=volley.Rank;
        if(volley.Rank is { } rank)
            u.NextLineRank=rank==VolleyRank.Front?VolleyRank.Rear:VolleyRank.Front;
        if(repeating is null || battle.Tick-repeating.LastEffectTick>=3)
        {
            if(repeating is not null)repeating.LastEffectTick=battle.Tick;
            double depth=volley.Rank switch
            {
                VolleyRank.Front=>Formations.InfantryRankSpacing*.5,
                VolleyRank.Rear=>-Formations.InfantryRankSpacing*.5,
                _=>u.Depth/2+2
            };
            string fire=repeating is not null?"air-rifle fire":volley.Rank switch
            {
                VolleyRank.Front=>"front-rank volley",
                VolleyRank.Rear=>"rear-rank volley",
                _=>"volley"
            };
            battle.Emit(repeating is not null?"air_rifle_volley":"volley",u,target,u.Position+Vec2.Direction(u.Facing)*depth,
                repeating is not null?.45:3,0,$"{u.Name}: {fire} at {target.Name}");
        }
        int losses=0;for(int i=0;i<volley.Shots;i++)if(battle.Random.NextDouble()<volley.Probability)losses++;
        int before=target.Strength;
        double shock=.9*volley.LaneFactor*weapon.VolleyFraction;
        if(repeating is not null)shock*=volley.Shots/(double)u.Strength;
        Damage(target,ScaleCasualties(losses,battle.Rules.InfantryVolleyDamage),u,shock,repeating is not null?"air-rifle fire":"musket volley", ranged:true);
        if(u.Commander.Upgrades is {Count:>0})UpgradeSystem.OnVolley(battle,u,target,before-target.Strength);
        return true;
    }
    internal static double FlankFactor(double angle) => angle<Math.PI/3 ? 1 : angle<2.3 ? 1.6 : 2.2;

    public MeleeCalculation CalculateMelee(Regiment a,Regiment target,int mask=-1,double? localAngle=null) =>
        MeleeWithExposure(a,target,mask,FlankFactor(localAngle ?? target.DefenceAngle(a.Position)));

    internal MeleeCalculation MeleeWithExposure(Regiment a,Regiment target,int mask,double flank)
    {
        double density=a.Formation==Formation.Skirmish?.25:a.Formation==Formation.Column?.6:1;
        double terrain=Math.Max(.2,1-.45*ForestCover(a)*density);
        if(!battle.Terrain.Empty)
        {
            double grade=(battle.Terrain.Elevation(target.Position)-battle.Terrain.Elevation(a.Position))/Math.Max(10,(target.Position-a.Position).Length);
            terrain/=1+Math.Max(0,grade)*2;
        }
        double skill=SpecialistSystem.WoodlandSkill(ForestCover(a));
        double forestPower=battle.Rules.SpecialistsEnabled?1+(a.Archetype.ForestMeleeDamage-1)*skill:1;
        double power=a.Strength*.013*(.3+FrontCohesion(a,mask)/100)*flank*terrain*forestPower;
        if(a.Formation==Formation.Skirmish)power*=.65;
        if(target.Archetype.Category==UnitCategory.Artillery)power*=battle.Rules.ArtilleryMeleeVulnerability;
        double state=battle.Rules.MoraleEnabled?MoraleSystem.MeleeEffectiveness(a,battle.Rules):1;
        if(battle.Rules.MoraleEnabled || battle.Rules.CavalryEnabled)power*=a.Archetype.Melee;
        if(a.Archetype.Category==UnitCategory.Cavalry)power*=battle.Rules.CavalryMeleeFactor;
        double shock=flank*terrain*state*(battle.Rules.MoraleEnabled||battle.Rules.CavalryEnabled?a.Archetype.MeleeShock:1);
        if(battle.Rules.SpecialistsEnabled)shock*=1+(a.Archetype.ForestMeleeShock-1)*skill;
        if(a.Archetype.Category==UnitCategory.Artillery){power*=.10;shock*=.10;}
        power*=CommanderSystem.FrontalPenalty(a,target)*HistoricalEffects.Melee(a);
        return new(power*state,shock,flank,terrain);
    }
    private static double CohesionCost(Regiment target, int losses, double shock) =>
        losses/(double)target.MaximumStrength*130 + shock*.35;

    public void Damage(Regiment target,int losses,Regiment attacker,double shock,string reason,bool ranged=false,
        ReadOnlySpan<double> companyWeights=default)
    {
        if(!target.Active)return;
        losses=Math.Clamp(losses,0,target.Strength);target.Strength-=losses;
        if (ranged) target.RangedLosses += losses;
        else target.MeleeLosses += losses;
        if(losses>0 && target.RepeatingFire is { } repeating)UpdateRepeatingStatus(target,repeating);
        if(battle.Rules.MoraleEnabled)
        {
            double actualShock=shock*Math.Max(UpgradeSystem.Has(target,"steadfast_defence")?.55:.65,target.Archetype.ShockResistance*CommanderSystem.Shock(target));
            target.Morale=Math.Clamp(target.Morale-(losses/(double)target.MaximumStrength*battle.Rules.CasualtyMorale*HistoricalEffects.CasualtyMorale(target)+actualShock)/target.Archetype.Discipline,0,100);
            if(losses>0)attacker.Morale=Math.Min(100,attacker.Morale+losses*.025);
            if(losses>0 || actualShock>0)target.LastAttackerId=attacker.Id;
        }
        target.AdjustCohesion(-CohesionCost(target,losses,shock)*CommanderSystem.Defence(target,attacker),companyWeights);
        if(battle.Rules.MoraleEnabled)UpgradeSystem.Inspired(battle,attacker,target,losses);
        attacker.DamageInflicted+=losses;if(losses>0)battle.Metrics.FirstEngagement??=battle.Time;
        battle.Metrics.Casualties+=losses;
        if(losses>0)battle.Emit("casualties",target,attacker,target.Position,1.5,losses,$"{target.Name}: {losses} lost to {reason}");
        if(!target.Active)
        {
            target.Speed=0;target.Velocity=Vec2.Zero;target.CombatState=CombatState.Destroyed;target.TargetId=null;groupsDirty=true;
            battle.Emit("destroyed",target,attacker,target.Position,3,0,$"{target.Name} destroyed");
        }
    }
    private static (int,int) Key(Regiment a,Regiment b)=>(Math.Min(a.Id,b.Id),Math.Max(a.Id,b.Id));
    public void ResolveMelee(IReadOnlyList<Regiment> active)
    {
        contacts.Clear();
        activeFronts.Clear();
        foreach(var(a,b) in PrepareFronts(active))
        {
            if(!a.Active || !b.Active || a.Army==b.Army || !CanMelee(a) && !CanMelee(b))continue;
            var key=Key(a,b);
            var marchA = battle.March(a.Id);
            var marchB = battle.March(b.Id);
            if (marchA == null || marchB == null || !fronts.TryGetValue(key,out var masks)) continue;
            if (battle.Rules.CavalryEnabled && battle.Cavalry.Contact(a,b,masks.ImpactContact)) continue;
            bool touching = marchA.StillFighting(marchB,battle.Tick);
            if(touching && battle.Rules.InfantryChargesEnabled)
            {
                battle.InfantryCharges.Impact(a,b,FrontShare(a,masks.A));
                battle.InfantryCharges.Impact(b,a,FrontShare(b,masks.B));
            }
            if(!a.Active || !b.Active)continue;
            a.EnemyContact=b.EnemyContact=true;
            contacts.Add(key);
            if(!engaged.Contains(key))battle.Emit("melee_enter",a,b,(a.Position+b.Position)/2,2,0,$"{a.Name} in melee with {b.Name}");
            a.CombatState=b.CombatState=CombatState.Melee;a.TargetId=b.Id;b.TargetId=a.Id;
            marchA.UpdateStrength();
            marchB.UpdateStrength();
            marchA.CloseContact(marchB,battle.Tick,masks.A);
            marchB.CloseContact(marchA,battle.Tick,masks.B);
            if (!exchangeFronts.TryGetValue(key, out var front))
            {
                front = a.Army < b.Army ? new(marchA,marchB) : new(marchB,marchA);
                exchangeFronts.Add(key,front);
            }
            activeFronts.Add(front);
        }
        // Resolve against the same post-movement snapshot before removing any victims.
        // Preserve valid engagements across every front before filling vacancies.
        FlexibleMarch.ExchangeFront.ResolveAll(battle,activeFronts);
        foreach(var key in engaged.OrderBy(k=>k.Item1).ThenBy(k=>k.Item2))
            if(!contacts.Contains(key))Leave(key);
        (engaged,contacts)=(contacts,engaged);
    }
    private readonly Dictionary<(int,int),FlexibleMarch.ExchangeFront> exchangeFronts = new();
    private readonly List<FlexibleMarch.ExchangeFront> activeFronts = new();

    private void Leave((int,int) key)
    {
        exchangeFronts.Remove(key);
        var a=battle.Unit(key.Item1);var b=battle.Unit(key.Item2);
        if(a is not null && b is not null)battle.Emit("melee_leave",a,b,(a.Position+b.Position)/2,1,0,$"{a.Name} disengaged from {b.Name}");
    }
    public void Cleanup()
    {
        foreach(var key in engaged.Where(k=>battle.Unit(k.Item1)?.Active!=true || battle.Unit(k.Item2)?.Active!=true).ToArray()) {engaged.Remove(key);Leave(key);}
        foreach(var u in battle.Units)
        {
            if (u.CompanyFronts)
                foreach (var c in u.Companies!)
                    if (!u.Active || c.Strength == 0 || c.MeleeTargetId is { } opponent && battle.Unit(opponent)?.Active != true)
                        c.MeleeTargetId = null;
            if(u.TargetId is { } id && !Enemy(u,battle.Unit(id)))u.TargetId=null;
            if(u.Order.TargetId is { } ordered && !Enemy(u,battle.Unit(ordered)))
            {
                // A targeted charge is complete. Clearing just the ID makes
                // Intent redirect the scattered line to the next visible enemy.
                u.Order=u.CompanyLine && u.Archetype.Category==UnitCategory.Infantry && u.Order.Kind==OrderKind.Charge
                    ? new(OrderKind.Hold,Facing:u.Facing) : u.Order with {TargetId=null};
            }
            if(!u.Active || !u.Effective || u.InfantryChargeTargetId is { } chargeTarget && battle.Unit(chargeTarget)?.Active!=true)battle.InfantryCharges.Cancel(u);
            if(!u.Active){u.CombatState=u.Withdrawn?CombatState.Withdrawn:CombatState.Destroyed;u.TargetId=null;u.ReloadLeft=0;u.Speed=0;u.Velocity=Vec2.Zero;SeparationSystem.Reset(u);}
            else if(u.CombatState==CombatState.Melee && !engaged.Any(k=>k.Item1==u.Id||k.Item2==u.Id))u.CombatState=CombatState.Idle;
        }
    }
}
