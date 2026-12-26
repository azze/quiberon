namespace Quiberon.Simulation;

/// <summary>Charge lifecycle/moving pursuit from cavalry.py; ordinary melee is shared.</summary>
public sealed class CavalrySystem(BattleSimulation battle)
{
    private static double Clamp(double x) => Math.Clamp(x,0,1);
    public static bool UsesGaits(Regiment unit, Rules rules) =>
        rules.CavalryGaitsEnabled && unit.Archetype.Category == UnitCategory.Cavalry;

    private static CavalryGait EffectiveGait(Regiment unit) =>
        unit.State == MoraleState.Routing ? CavalryGait.Gallop : unit.Gait;

    internal double? MarchSpeed(Regiment unit)
    {
        if (!UsesGaits(unit, battle.Rules)) return null;
        double multiplier = EffectiveGait(unit) switch
        {
            CavalryGait.Walk => .58,
            CavalryGait.Gallop => 1.45,
            _ => 1
        };
        double pace = unit.Archetype.Speed * Formations.Get(unit.Formation).Speed * multiplier;
        return Math.Min(pace, battle.Rules.ChargeMaxSpeed * unit.Archetype.ChargeSpeed * .85);
    }

    public double ChargeReach(Regiment unit)
    {
        if (!UsesGaits(unit, battle.Rules)) return battle.Rules.ChargeRange;
        return unit.Fatigue >= 75 ? 0 : battle.Rules.ChargeRange * (1 - .006 * unit.Fatigue);
    }

    internal void SelectGait(Regiment unit, Vec2? destination)
    {
        if (!UsesGaits(unit, battle.Rules) || !battle.Ai.Autonomous(unit) ||
            unit.CavalryState != CavalryState.Approach || destination is null) return;
        bool hurry = battle.Unit(unit.CavalryTargetId ?? -1) is { Effective: true } target &&
            (target.Position - unit.Position).Length <= 180;
        if (hurry && unit.Fatigue < (unit.Gait == CavalryGait.Gallop ? 45 : 30))
            unit.Gait = CavalryGait.Gallop;
        else
            unit.Gait = unit.Fatigue >= (unit.Gait == CavalryGait.Walk ? 55 : 65) ? CavalryGait.Walk : CavalryGait.Trot;
    }

    internal void RecoverFatigue(Regiment unit)
    {
        if (!UsesGaits(unit, battle.Rules) || !unit.Effective || unit.Speed > .1 ||
            unit.CombatState == CombatState.Melee ||
            unit.CavalryState is CavalryState.Charging or CavalryState.Pursuit or CavalryState.Recoil) return;
        unit.Fatigue = Math.Max(0, unit.Fatigue - .45 * Rules.Dt);
        HistoricalEffects.RecoverFatigue(unit);
    }

    private static double Support(Regiment u,Vec2 axis)=>Math.Abs(Vec2.Direction(u.Facing).Dot(axis))*u.Depth/2+
        Math.Abs(Vec2.Direction(u.Facing+Math.PI/2).Dot(axis))*u.Width/2;
    public static double Gap(Regiment a,Regiment b)
    {
        if (a.Archetype.Category==UnitCategory.Cavalry && (a.CompanyFronts || b.CompanyFronts))
        {
            double nearest=double.PositiveInfinity;
            for (int i=0;i<a.PartCount;i++)
            for (int j=0;j<b.PartCount;j++)
            {
                var left=a.Part(i);
                var right=b.Part(j);
                if (left.Width==0 || right.Width==0) continue;
                var delta=right.Position-left.Position;
                var direction=delta.Normalized;
                nearest=Math.Min(nearest,delta.Length-left.Extent(direction)-right.Extent(direction));
            }
            if (double.IsFinite(nearest)) return nearest;
        }
        var offset=b.Position-a.Position;var axis=offset.Normalized;
        return offset.Length-Support(a,axis)-Support(b,axis);
    }
    public static double Readiness(Regiment attacker,Regiment target)
    {
        if(target.Archetype.Category!=UnitCategory.Infantry || target.State!=MoraleState.Steady || target.TransitionLeft>0 || target.Formation==Formation.Skirmish)return 0;
        if (target.CompanySquare && !target.SquareIntact) return 0;
        double front=Clamp(1-target.DefenceAngle(attacker.Position)/(Math.PI/3));
        return front*Clamp(1-target.Speed/1.5)*Clamp(((target.FacingCompany(attacker.Position)?.Cohesion ?? target.Cohesion)-40)/50);
    }
    private static bool PursuitOrder(Regiment u, Regiment target) =>
        u.Effective && target.Active && target.State==MoraleState.Routing &&
        u.Order.Kind is OrderKind.Attack or OrderKind.Advance or OrderKind.Charge or OrderKind.Pursue &&
        (target.Id==u.TargetId || target.Id==u.Order.TargetId);

    public bool CanPursue(Regiment u,Regiment target)
    {
        if (!PursuitOrder(u,target)) return false;
        // A single loss must not repeatedly switch a chase off and back on.
        // The grace band belongs only to an established chase of this target.
        double margin = u.CavalryState==CavalryState.Pursuit && u.CavalryTargetId==target.Id ? 5 : 0;
        return u.Cohesion>=battle.Rules.PursuitMinCohesion-margin &&
               u.Fatigue<battle.Rules.PursuitMaxFatigue+margin;
    }
    public void Cancel(Regiment u,string reason="Order or target changed")
    {
        if(u.CavalryState==CavalryState.Charging)
        {battle.Metrics.AbortedCharges++;Emit("charge_aborted",u,battle.Unit(u.CavalryTargetId??-1),reason);}
        if(u.CavalryState==CavalryState.Pursuit)Emit("pursuit_end",u,battle.Unit(u.CavalryTargetId??-1),reason);
        u.CavalryState=CavalryState.Approach;u.CavalryTargetId=null;u.ChargeMomentum=0;u.ChargeDistance=0;
        u.RecoilGoal=null;u.PursuitSpeedLimit=null;u.PursuitId=null;
        // Sequence, impact lock, clearance and cooldown survive repeated orders.
    }
    public void Recoil(Regiment u,Regiment target)
    {
        var away=(u.Position-target.Position).Normalized;if(away.Length<.1)away=Vec2.Direction(u.Facing+Math.PI);
        var point=u.Position+away*battle.Rules.ChargeRecoilDistance;double radius=u.Rect.Radius+1;
        u.RecoilGoal=new(Math.Clamp(point.X,radius,battle.Rules.Width-radius),Math.Clamp(point.Y,radius,battle.Rules.Height-radius));
        u.CavalryState=CavalryState.Recoil;u.CavalryRetreatUntil=battle.Time+10;u.ChargeMomentum=0;
        Emit("charge_repulsed",u,target,"Charge held; recoil and reform");
    }
    public Vec2? Intent(Regiment u,Vec2? destination)
    {
        var r=battle.Rules;u.PursuitSpeedLimit=null;
        if(u.Navigation.InTransit || u.TransitCompact){Cancel(u,"Crossing travel mode");return destination;}double reform=r.ChargeReformSeconds*HistoricalEffects.Reform(u)*(UpgradeSystem.Has(u,"controlled_charge")?UpgradeSystem.T("controlled_reform"):1);
        if(!u.ChargeReady)
        {
            var previous=battle.Unit(u.ChargeImpactTargetId??-1);
            bool clear=previous is null || !previous.Active || Gap(u,previous)>=r.ChargeClearance;
            if(clear && battle.Time-u.ChargeContactAt>reform)
            {
                u.ChargeClearSince??=battle.Time;
                if(battle.Time-u.ChargeClearSince.Value>=reform && u.ChargeCooldown<=0)u.ChargeReady=true;
            }
            else u.ChargeClearSince=null;
        }
        var target=battle.Unit(u.TargetId??-1);
        if(!u.Effective || u.Order.Kind is not (OrderKind.Attack or OrderKind.Advance or OrderKind.Charge or OrderKind.Pursue) || target is null || !target.Active)
        {Cancel(u,u.Effective?"No active charge/pursuit order":"Regiment no longer combat-effective");return destination;}
        if(u.CavalryTargetId is not null && u.CavalryTargetId!=target.Id)Cancel(u);
        u.CavalryTargetId=target.Id;
        if(u.Order.Kind==OrderKind.Pursue && target.State!=MoraleState.Routing)
        {Cancel(u,"Target recovered; explicit pursuit ended");u.Order=new(OrderKind.Hold);return null;}
        if(battle.Ai.LimitPursuit(u,target))return u.AiRetreatGoal;
        if(battle.Ai.Autonomous(u) && u.CavalryState==CavalryState.Melee && battle.Time-u.ChargeMeleeSince>CommanderSystem.Policy(u).DisengageSeconds && target.State!=MoraleState.Routing && (u.Cohesion<50 || target.Strength>u.Strength*CommanderSystem.Policy(u).Overmatch)){Recoil(u,target);return u.RecoilGoal;}
        double distance=(target.Position-u.Position).Length,clearance=Gap(u,target);
        // An effective opponent still tying down this regiment takes precedence.
        // Keep the pursuit order so it resumes when the last real front clears.
        if (u.CavalryState==CavalryState.Melee && !target.Effective && battle.Combat.HasEffectiveFront(u))
        {
            u.PursuitId=null;
            return null;
        }
        if(CanPursue(u,target))
        {
            u.PursuitId=target.Id;
            if(clearance<=CommanderSystem.PursuitGap(u,battle.Rules.PursuitContactGap))
            {
                if(u.CavalryState==CavalryState.Charging)return target.Position;
                EnterPursuit(u,target);
                var axis=(target.Position-u.Position).Normalized;
                var velocity=target.Velocity??Vec2.Direction(target.Facing)*target.Speed;
                u.PursuitSpeedLimit=Math.Max(0,velocity.Dot(axis))+Math.Max(0,clearance-.25)/Rules.Dt;
                return target.Position;
            }
            if(u.CavalryState==CavalryState.Pursuit) ClosePursuitGap(u,target);
        }
        else if (target.State==MoraleState.Routing && u.CavalryState!=CavalryState.Recoil)
        {
            // Keep the order, but don't fall back to marching at the fugitives'
            // moving centre. Dress here once, then wait for recovery.
            if (u.CavalryState!=CavalryState.Reforming)
            {
                const string reason="Too disorganized or tired to pursue";
                Cancel(u,reason);
                u.StateReason=reason;
                u.CavalryTargetId=target.Id;
                u.CavalryState=CavalryState.Reforming;
                u.CavalryRetreatUntil=battle.Time;
                battle.March(u.Id)?.RegroupHere();
            }
            return null;
        }
        else if(u.CavalryState==CavalryState.Pursuit)
        {
            Emit("pursuit_end",u,target,"Target rallied");
            u.CavalryState=u.Touching(target)?CavalryState.Melee:CavalryState.Approach;u.ChargeMomentum=0;u.PursuitId=null;
        }
        if(u.CavalryState==CavalryState.Recoil)
        {
            if((u.Position-u.RecoilGoal!.Value).Length<4 || battle.Time>=u.CavalryRetreatUntil)
            {
                if(u.Touching(target)){u.CavalryState=CavalryState.Melee;u.ChargeMeleeSince=battle.Time;}
                else {u.CavalryState=CavalryState.Reforming;u.CavalryRetreatUntil=battle.Time+reform;}
            }
            else return u.RecoilGoal;
        }
        if(u.CavalryState==CavalryState.Reforming)
        {if(battle.Time<u.CavalryRetreatUntil)return null;u.CavalryState=CavalryState.Approach;}
        if(u.CavalryState==CavalryState.Melee && !battle.Combat.HasEffectiveFront(u))u.CavalryState=CavalryState.Approach;
        if(u.CavalryState==CavalryState.Charging)
        {
            bool spentRun = UsesGaits(u, r) && u.ChargeRunLimit > 0 && u.ChargeDistance >= u.ChargeRunLimit;
            if(u.Cohesion<r.PursuitMinCohesion || u.Fatigue>=r.PursuitMaxFatigue || u.ForestCover>Math.Max(.65,r.ChargeMaxForest) ||
                Math.Abs(Vec2.AngleDelta(u.Facing,Vec2.AngleTo(u.Position,target.Position)))>1.3 || battle.Time-u.ChargeStarted>r.ChargeMaxSeconds || spentRun)
            {
                Cancel(u, spentRun ? "Charge reached its fatigue-limited distance" : "Charge lost alignment, cohesion, time or suitable terrain");
                u.ChargeCooldown=Math.Max(u.ChargeCooldown,3);
            }
            return destination;
        }
        bool aligned=Math.Abs(Vec2.AngleDelta(u.Facing,Vec2.AngleTo(u.Position,target.Position)))<.55;
        if(battle.Tick==0 && !battle.Terrain.Empty)
        {var ground=battle.Terrain.MovementEffect(u,Vec2.Direction(u.Facing));u.ForestCover=ground.Forest;u.GroundSlope=ground.Slope;}
        double reach = ChargeReach(u);
        if(u.ChargeReady && u.ChargeCooldown<=0 && destination is not null && clearance>=r.ChargeMinRun && distance<=reach &&
            aligned && u.Cohesion>=r.ChargeMinCohesion && u.Fatigue<75 && u.ForestCover<=r.ChargeMaxForest && u.GroundSlope<=r.ChargeMaxSlope &&
            u.Navigation.CrossingId.Length==0)
        {
            u.CavalryState=CavalryState.Charging;u.ChargeSequence++;u.ChargeDistance=0;u.ChargeStarted=battle.Time;u.ChargeMomentum=0;
            u.ChargeRunLimit = reach;
            // An attack can start outside charge reach. Its approach paths
            // still lead through narrow marching files even when the target
            // hasn't moved. Give squadrons a fresh route on commitment.
            battle.March(u.Id)?.Replan();
            battle.Metrics.ChargeStarts++;Emit("charge_start",u,target,$"Charging from {distance:F0} m");
        }
        return destination;
    }
    public void AfterMove(Regiment u,Vec2 before)
    {
        if (UsesGaits(u, battle.Rules) && u.Speed > .1)
        {
            double rate = u.CavalryState == CavalryState.Charging ? 1.10 : EffectiveGait(u) switch
            {
                CavalryGait.Walk => .035,
                CavalryGait.Gallop => .65,
                _ => .16
            };
            u.Fatigue = Math.Min(100, u.Fatigue + rate * Rules.Dt);
        }
        if(u.CavalryState!=CavalryState.Charging)return;
        var r=battle.Rules;u.ChargeDistance+=(u.Position-before).Length;
        var target=battle.Unit(u.CavalryTargetId??-1);if(target is null){u.ChargeMomentum=0;return;}
        var velocity=u.Velocity??Vec2.Zero;
        double alignment=Clamp(velocity.Normalized.Dot((target.Position-u.Position).Normalized)*(UpgradeSystem.Has(u,"controlled_charge")?UpgradeSystem.T("controlled_alignment"):1));
        double speed=Clamp((velocity.Length-r.ChargeMinSpeed)/Math.Max(.1,r.ChargeMaxSpeed*u.Archetype.ChargeSpeed-r.ChargeMinSpeed));
        double terrain=Clamp(1-.8*u.ForestCover)/(1+u.GroundSlope*5);
        u.ChargeMomentum=Clamp(speed*Clamp(u.ChargeDistance/r.ChargeMinRun)*u.Cohesion/100*alignment*terrain);
    }
    public void Impact(Regiment u,Regiment target)
    {
        if(!u.Effective || u.CavalryState!=CavalryState.Charging || u.ChargeImpactedSequence==u.ChargeSequence)return;
        var r=battle.Rules;
        u.ChargeImpactedSequence=u.ChargeSequence;u.ChargeImpactTargetId=target.Id;u.ChargeImpactTick=battle.Tick;
        u.ChargeReady=false;u.ChargeClearSince=null;u.ChargeCooldown=r.ChargeCooldownSeconds*HistoricalEffects.Cooldown(u)*(UpgradeSystem.Has(u,"controlled_charge")?UpgradeSystem.T("controlled_cooldown"):1);u.ChargeContactAt=battle.Time;
        u.ChargeMeleeSince=battle.Time;u.CavalryState=CavalryState.Melee;
        var velocity=u.Velocity??Vec2.Zero;
        double momentum=u.ChargeMomentum*Clamp(velocity.Normalized.Dot((target.Position-u.Position).Normalized)*(UpgradeSystem.Has(u,"controlled_charge")?UpgradeSystem.T("controlled_alignment"):1));
        u.ChargeLastMomentum=momentum;u.ChargeMomentum=0;
        double environmentalDefence=battle.Terrain.Environment.Defence(target,u.Position,true);
        double ready=Readiness(u,target),angle=target.DefenceAngle(u.Position);
        double flank=angle<Math.PI/3?1:angle<2.3?1.5:1.9,resistance=environmentalDefence*(1-.85*ready)*(ready>.5?CommanderSystem.Defence(target,u):1);
        double exploit=SpecialistSystem.Exploit(u,target,ready>.5);
        double power=u.Strength*r.ChargeDamage*momentum*flank*resistance*exploit*u.Archetype.Impact*CommanderSystem.FrontalPenalty(u,target);
        if(target.Formation==Formation.Column)power*=.85;
        Span<double> impact = stackalloc double[4];
        impact.Clear();
        // Each rider rolls only against the first person in its file, including gunners.
        double chance=Math.Clamp(2*power/u.Strength,0,.95);
        int losses=battle.March(u.Id)!.StartChargeContact(battle.March(target.Id)!,battle.Tick,velocity,chance,impact);
        double boost=CommanderSystem.ChargeShock(u,target,momentum,ready>.5);
        double shock=r.ChargeShock*momentum*flank*resistance*exploit*boost*u.Archetype.Impact;
        if(boost>1 && HistoricalCommanders.Has(u,"vorwarts"))u.AdjustCohesion(-2*momentum);
        if(boost>1 && CommanderSystem.Has(u,"firebrand"))u.AdjustCohesion(-CommanderSystem.T("firebrand_disorder")*momentum);
        if(exploit>1)SpecialistSystem.Activate(battle,u,"Exploit the Break: disrupted enemy charged");int before=target.Strength;
        if (impact[0]+impact[1]+impact[2]+impact[3]==0 && target.FacingCompany(u.Position) is { } face)
            impact[face.Index] = 1;
        battle.Combat.Damage(target,losses,u,shock,"charge impact",companyWeights:impact);
        target.AdjustCohesion(-r.ChargeCohesionDamage*momentum*resistance,impact);
        int inflicted=before-target.Strength;
        u.Charges++;battle.Metrics.ChargeImpacts++;battle.Metrics.ImpactCasualties+=inflicted;battle.Metrics.ImpactMomentum+=momentum;
        battle.Metrics.ImpactMoraleShock+=shock*target.Archetype.ShockResistance;
        bool success=momentum>.1 && (inflicted>=target.MaximumStrength*.05 || target.Morale<=r.RoutThreshold && ready<.5);
        if(success)battle.Metrics.ChargeSuccesses++;
        bool failed=ready>.5 && target.Active && target.Morale>r.RoutThreshold;
        u.HitsToChargeSuccess=success || failed || momentum<=.1 ? 0 :
            (int)Math.Ceiling(target.MaximumStrength*.05)-inflicted;
        if(failed)
        {
            battle.Metrics.FailedCharges++;u.AdjustCohesion(-14*momentum*ready*(UpgradeSystem.Has(u,"controlled_charge")?UpgradeSystem.T("controlled_disorder"):1));u.Morale=Math.Max(0,u.Morale-6*momentum*ready);
        }
        u.ChargeResult=failed?"prepared front":success && target.Effective?"formation disrupted":"exposed formation";
        bool closing=!failed && battle.March(u.Id)?.FinishingCharge(target.Id)==true;
        Emit("charge_impact",u,target,closing
            ? $"Charge connects, momentum {momentum:P0}. Riders still closing."
            : $"Impact: {inflicted} losses, momentum {momentum:P0} ({u.ChargeResult})",inflicted);
        if(failed)Recoil(u,target);
        else if(success)Emit("breakthrough",u,target,"Formation disrupted by charge");
    }
    private void ClosePursuitGap(Regiment u,Regiment target)
    {
        Emit("pursuit_end",u,target,"Contact lost; closing distance");
        u.CavalryState=CavalryState.Approach;
        u.ChargeMomentum=0;
        u.PursuitSpeedLimit=null;
    }

    private void EnterPursuit(Regiment u,Regiment target)
    {
        if(u.CavalryState!=CavalryState.Pursuit)Emit("pursuit_start",u,target,$"Pursuing broken {target.Name}");
        u.CavalryState=CavalryState.Pursuit;
    }
    public bool Contact(Regiment a,Regiment b,bool physicalContact=true)
    {
        return One(a,b) || One(b,a);
        bool One(Regiment u,Regiment target)
        {
            if(u.Archetype.Category!=UnitCategory.Cavalry || !u.Effective)return false;
            if (u.CavalryState==CavalryState.Melee && target.Effective &&
                battle.March(u.Id) is { } riders && riders.FinishingCharge(target.Id) &&
                battle.March(target.Id) is { } defenders)
            {
                Span<double> weights=stackalloc double[4];
                weights.Clear();
                int losses=riders.ResolveRiderHits(defenders,battle.Tick,weights);
                if (losses>0)
                {
                    battle.Combat.Damage(target,losses,u,0,"charge impact",companyWeights:weights);
                    battle.Metrics.ImpactCasualties+=losses;
                    if (u.HitsToChargeSuccess>0 && (u.HitsToChargeSuccess-=losses)<=0)
                    {
                        battle.Metrics.ChargeSuccesses++;
                        if (u.ChargeResult!="line pierced") u.ChargeResult="formation disrupted";
                        Emit("breakthrough",u,target,"Formation disrupted by charge");
                    }
                }
            }
            if(!physicalContact && u.CavalryState==CavalryState.Charging)return false;
            if(physicalContact)Impact(u,target);
            u.ChargeContactAt=battle.Time;
            if(CanPursue(u,target))
            {
                // Earlier pairs in this pass may already have established a live fight.
                if (battle.Combat.EngagingThisTick(u)) return true;
                // Physical contact identifies the fugitive even if a narrow
                // ridge concealed its centre before this movement phase.
                u.CavalryTargetId=target.Id;u.PursuitId=target.Id;
                EnterPursuit(u,target);
                return true;
            }
            // A paused chase must not grant immunity against fresh attackers.
            if(u.CavalryState!=CavalryState.Recoil && (u.CavalryState!=CavalryState.Reforming ||
                target.Effective && battle.Time>=u.CavalryRetreatUntil))
            {if(u.CavalryState!=CavalryState.Melee)u.ChargeMeleeSince=battle.Time;u.CavalryState=CavalryState.Melee;}
            return false;
        }
    }
    private readonly Dictionary<(int,int),FlexibleMarch.ExchangeFront> pursuits=new();
    private readonly List<FlexibleMarch.ExchangeFront> activePursuits=new();
    public void Pursuits(IReadOnlyList<Regiment> units)
    {
        activePursuits.Clear();
        foreach(var u in units)
        {
            if (u.Archetype.Category!=UnitCategory.Cavalry || u.CombatState==CombatState.Melee ||
                u.CavalryState is CavalryState.Recoil or CavalryState.Charging) continue;
            var target=battle.Unit(u.CavalryTargetId??-1);
            if (target==null || !PursuitOrder(u,target)) continue;
            bool chasing=u.CavalryState==CavalryState.Pursuit && CanPursue(u,target);
            if (chasing && Gap(u,target)>CommanderSystem.PursuitGap(u,battle.Rules.PursuitContactGap))
            {
                ClosePursuitGap(u,target);
                chasing=false;
            }
            if (chasing)
            {
                u.CombatState=CombatState.Pursuit;u.TargetId=target.Id;u.ChargeContactAt=battle.Time;target.CombatState=CombatState.Pursuit;
                battle.Metrics.PursuitSeconds+=Rules.Dt;
            }
            // Local blows do not grant permission to follow. Share duel clocks
            // and the casualty budget across the transition into recovery.
            if (battle.March(u.Id) is not { } riders || battle.March(target.Id) is not { } fleeing ||
                !chasing && !riders.StillFighting(fleeing,battle.Tick)) continue;
            var key=(u.Id,target.Id);
            if (!pursuits.TryGetValue(key,out var front))
                pursuits.Add(key,front=new(riders,fleeing,pursuit:true));
            activePursuits.Add(front);
        }
        FlexibleMarch.ExchangeFront.ResolveAll(battle,activePursuits);
        if (pursuits.Count!=activePursuits.Count)
            foreach (var pair in pursuits)
                if (!activePursuits.Contains(pair.Value)) pursuits.Remove(pair.Key);

    }
    public void Cleanup()
    {
        foreach(var u in battle.Units)
            if(u.Archetype.Category==UnitCategory.Cavalry && (!u.Active || u.CavalryTargetId is { } id && battle.Unit(id)?.Active!=true))Cancel(u,"Target escaped/destroyed or pursuer unavailable");
    }
    public static void PursuitLanes(BattleSimulation battle,IReadOnlyList<Regiment> units,Dictionary<int,Vec2?> intents)
    {
        foreach(var group in units.Where(u=>u.PursuitId is not null && intents[u.Id] is not null).GroupBy(u=>u.PursuitId!.Value))
        {
            var target=battle.Unit(group.Key);var followers=group.ToArray();if(target is null || followers.Length<2)continue;
            var side=Vec2.Direction(target.Facing+Math.PI/2);double limit=Math.Min(24,target.Width*.3);
            for(int i=0;i<followers.Length;i++)
            {
                var u=followers[i];double offset=Math.Clamp((i-(followers.Length-1)/2.0)*battle.Rules.PursuitLaneSpacing,-limit,limit);
                offset*=Clamp(((u.Position-target.Position).Length-25)/80);var p=target.Position+side*offset;double radius=u.Rect.Radius+1;
                intents[u.Id]=new Vec2(Math.Clamp(p.X,radius,battle.Rules.Width-radius),Math.Clamp(p.Y,radius,battle.Rules.Height-radius));
            }
        }
    }
    private void Emit(string kind,Regiment u,Regiment? target,string message,int losses=0)
    {u.StateReason=message;battle.Emit(kind,u,target,u.Position,kind=="charge_impact"?1:3,losses,$"{u.Name}: {message}");}
}
