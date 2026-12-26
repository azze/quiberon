namespace Quiberon.Simulation;

internal sealed partial class FlexibleMarch
{
    // A company can claim either exposed side of a section. Claims are rebuilt
    // in stable regiment order, only by formations already in local contact.
    private sealed class Assault
    {
        public required int Enemy;
        public int Review, LastContact;
        public BreachFront? Breach;
        public Bypass[]? Detours;
        public Wings? Wings;
        public Vec2 Normal;
        public double ColumnLimit;
        public readonly int[] Sections = [-1,-1,-1,-1];
        public readonly Vec2[] Centres = new Vec2[CompanyCount];
        public readonly Vec2[] LastPositions = new Vec2[CompanyCount];
        public readonly int[] Stalled = new int[CompanyCount];
    }

    private Assault? assault;
    private bool reformAfterAssault;

    private void ReleaseAssault()
    {
        reviewOpenings=0;
        runIn=null;
        if (assault == null && pursuitEnemy == null) return;
        // The pre-rout approach slots are stale after a running fight.
        if (!Mounted && pursuitEnemy!=null && unit.Effective && unit.Order.Kind==OrderKind.Charge && !HasCrossing)
            replan=true;
        if (Mounted && unit.Effective) returningFromCombat=true;
        assault=null;
        pursuitEnemy=null;
        foreach (var s in soldiers)
        {
            s.MeleeOpponent=null;
            s.AtMeleeFront=s.Supporting=false;
            s.OpponentRegiment=-1;
            s.NextSearch=0;
        }
    }

    private readonly int[] frontageClaims = new int[2*CompanyCount];
    private int claimTick = -1;
    private FlexibleMarch? assaultEnemy;
    private FlexibleMarch? pursuitEnemy;
    private Vec2 pursuitCentre;
    internal bool FollowingFugitives => pursuitEnemy != null;
    internal bool PursuingOnFoot(FlexibleMarch enemy) => !Mounted && pursuitEnemy==enemy;

    // Continue an existing bayonet fight. A rout near a holding or firing
    // battalion must never turn into an order to leave its post.
    private bool CanFollowOnFoot(FlexibleMarch enemy) =>
        unit.Archetype.Category==UnitCategory.Infantry && unit.Effective &&
        unit.Formation is Formation.Line or Formation.Skirmish &&
        unit.Order.Kind==OrderKind.Charge && unit.TransitionLeft==0 && !unit.InfantryCharging &&
        unit.Cohesion>=rules.PursuitMinCohesion && unit.Fatigue<rules.PursuitMaxFatigue &&
        enemy.Army!=Army && enemy.unit.State==MoraleState.Routing &&
        battle!.Combat.IsEngaged(unit,enemy.unit) && !HasCrossing && !enemy.EnteringCrossing();

    private bool FeedingColumn => unit.Companies!=null && unit.Formation==Formation.Column;

    private bool CanCloseOn(FlexibleMarch enemy, bool localContact=false)
    {
        if (unit.Archetype.Category==UnitCategory.Artillery ||
            (!unit.CompanyLine && !FeedingColumn) || !unit.Effective || unit.TransitionLeft>0 || HasCrossing ||
            enemy.unit.Army==Army || !enemy.unit.Effective || enemy.HasCrossing || enemy.unit.NonCombatant) return false;
        // A holding rider returns to Approach in the intent phase and
        // enters Melee again at contact. Do not lose that front every tick.
        if (enemy.Mounted && enemy.unit.CavalryState is CavalryState.Recoil or CavalryState.Reforming or CavalryState.Pursuit) return false;
        if (Mounted)
            return unit.CavalryState==CavalryState.Melee && (localContact || unit.CavalryTargetId==enemy.Id) &&
                unit.Order.Kind is OrderKind.Attack or OrderKind.Charge or OrderKind.Advance;
        return unit.Order.Kind==OrderKind.Charge;
    }

    // Report live identities, never a compacted array index or a dead opponent.
    internal int? AssaultOpponentAt(int index)
    {
        var target=soldiers[index].MeleeOpponent;
        return assaultEnemy!=null && target!=null && battle?.March(soldiers[index].OpponentRegiment) is { } enemy &&
            enemy.IsSurvivor(target) ? target.Identity : null;
    }

    private bool IsSurvivor(Soldier s) => (uint)s.Id < (uint)Fighters.Length && Fighters[s.Id]==s;

    // Run after all marches have planned, before any soldier steps. Keep the
    // order target separate from the most recent pair visited by ResolveMelee.
    internal void PrepareAssault(int tick)
    {
        assaultEnemy = null;
        extraFronts?.Clear();
        if (Mounted && unit.CavalryState==CavalryState.Pursuit && !HasCrossing &&
            battle?.March(unit.CavalryTargetId ?? -1) is { } fleeing &&
            battle.Cavalry.CanPursue(unit,fleeing.unit) && !fleeing.EnteringCrossing())
        {
            if (pursuitEnemy!=fleeing) ReleaseAssault();
            pursuitEnemy=fleeing;
            reformAfterAssault=unit.CompanyLine;
            AssignFighters(fleeing,tick);
            return;
        }
        if (!Mounted && unit.Order.Kind==OrderKind.Charge &&
            battle?.March(unit.Order.TargetId ?? unit.TargetId ?? -1) is { } broken && CanFollowOnFoot(broken))
        {
            if (pursuitEnemy!=broken) ReleaseAssault();
            pursuitEnemy=broken;
            pursuitCentre=broken.unit.Position;
            unit.PursuitId=broken.Id;
            AssignFighters(broken,tick);
            return;
        }
        if (FollowingFugitives) ReleaseAssault();
        var enemy=battle?.March(unit.Order.TargetId ?? unit.TargetId ?? -1);
        if (Mounted && unit.CavalryState==CavalryState.Melee && unit.CompanyLine)
            enemy=MountedFront(enemy,tick);
        if (battle==null || enemy==null || !CanCloseOn(enemy,Mounted && unit.CompanyLine))
        {
            ReleaseAssault();
            return;
        }

        // The company inspector only reports its first opponent. Use the actual pair.
        bool contact = battle.Combat.IsEngaged(unit,enemy.unit);
        if (!contact && (Mounted || FeedingColumn || assault?.Enemy != enemy.Id || tick-assault.LastContact > 15))
        {
            ReleaseAssault();
            return;
        }

        if (runIn is { } run && (tick>run.Until || tick!=run.LastTick+1 || run.Target!=enemy.Id)) runIn=null;
        if (assault?.Enemy != enemy.Id)
        {
            reviewOpenings=0;
            // Present the nearest side of a square or the length of a narrow
            // column rather than steering everybody towards its centre.
            var normal=Vec2.Direction(enemy.unit.Facing);
            var toward=unit.Position-enemy.unit.Position;
            if ((enemy.unit.CompanySquare || enemy.FeedingColumn) &&
                Math.Abs(Vec2.Cross(normal,toward))>Math.Abs(normal.Dot(toward)))
                normal=new(-normal.Y,normal.X);
            assault = new Assault { Enemy=enemy.Id, Normal=normal };
            if (Mounted && unit.CompanyLine && unit.ChargeImpactTargetId==enemy.Id &&
                unit.ChargeImpactTick==tick-1 && unit.ChargeLastMomentum>.1)
                assault.Wings=PlanWings(enemy,tick);
        }
        if (contact) assault.LastContact=tick;
        reformAfterAssault=unit.CompanyLine;
        assaultEnemy=enemy;
        if (FeedingColumn)
        {
            IndexFront(tick);
            enemy.IndexFront(tick);
            // Bound the file advance by actual enemy positions across the
            // head, even when attacking a deep column or the end of a line.
            var axis=Vec2.Direction(unit.Facing);
            assault.ColumnLimit=double.PositiveInfinity;
            double width=TravelFiles*FileSpacing*.5+Reach(Mounted,enemy.Mounted);
            foreach (var foe in enemy.Fighters)
                if (Math.Abs(Vec2.Cross(axis,foe.Position-unit.Position))<=width)
                    assault.ColumnLimit=Math.Min(assault.ColumnLimit,foe.Position.Dot(axis)-GapTo(enemy));
            return;
        }
        if (enemy.claimTick != tick)
        {
            Array.Clear(enemy.frontageClaims);
            enemy.claimTick=tick;
        }
        if (tick >= assault.Review)
        {
            AssignFrontage(assault,enemy);
            // Review simultaneous attacks together so existing claims are
            // counted in the same order even with staggered first contacts.
            assault.Review=tick+10-tick%10;
        }
        else
            foreach (int slot in assault.Sections)
                if (slot>=0) enemy.frontageClaims[slot]++;
        AssignFighters(enemy,tick);
        ReviewBreakthrough(assault,enemy,tick);
    }

    private void AssignFrontage(Assault plan, FlexibleMarch enemy)
    {
        // Use the occupied files rather than the bounding rectangle. Project
        // unsplit opponents onto four strips across their actual frontage.
        var normal=plan.Normal;
        var tangent=new Vec2(-normal.Y,normal.X);
        Span<double> low=stackalloc double[4], high=stackalloc double[4];
        Span<double> near=stackalloc double[4], far=stackalloc double[4];
        low.Fill(double.PositiveInfinity);
        near.Fill(double.PositiveInfinity);
        high.Fill(double.NegativeInfinity);
        far.Fill(double.NegativeInfinity);
        foreach (var s in enemy.Fighters)
        {
            double along=s.Position.Dot(tangent), depth=s.Position.Dot(normal);
            int i=enemy.unit.CompanyLine ? s.Company :
                Math.Clamp((int)(2+4*(s.Position-enemy.unit.Position).Dot(tangent)/Math.Max(1,enemy.unit.Width)),0,3);
            low[i]=Math.Min(low[i],along);
            high[i]=Math.Max(high[i],along);
            near[i]=Math.Min(near[i],depth);
            far[i]=Math.Max(far[i],depth);
        }

        // Preserve the outer companies' routes along a flank. Work across
        // the line in file order and favour staying on the same stretch.
        // At the narrow end of a line, reserve the nearest corners for
        // the centre squadrons. Let the wings ride past on the outside
        // rather than cutting in front of those already in contact.
        bool endOn=Mounted && enemy.unit.CompanyLine && Math.Abs(unit.Rect.Forward.Dot(normal))<.5;
        ReadOnlySpan<int> order=endOn ? [1,2,0,3] : [0,1,2,3];
        foreach (int index in order)
        {
            var c=unit.Companies![index];
            int old=plan.Sections[index], chosen=-1;
            bool stalled=old>=0 && c.MeleeOpponents==0 && (c.Position-plan.Centres[index]).LengthSquared>64 &&
                (c.Position-plan.LastPositions[index]).LengthSquared<.16;
            plan.Stalled[index]=stalled ? plan.Stalled[index]+1 : 0;
            plan.LastPositions[index]=c.Position;
            if (c.Strength==0) { plan.Sections[index]=-1; continue; }
            double best=double.PositiveInfinity;
            for (int slot=0;slot<2*CompanyCount;slot++)
            {
                int i=slot/2;
                if (low[i]>high[i]) continue;
                int sign=(slot&1)==0 ? -1 : 1;
                double edge=sign<0 ? near[i] : far[i];
                double distance=(c.Position.Dot(normal)-edge)*sign;
                // Do not plan to walk through the line to reach the far side.
                if (distance < -1) continue;
                var centre=tangent*((low[i]+high[i])*.5)+normal*(edge+sign*(Mounted || enemy.Mounted ? Reach(Mounted,enemy.Mounted)-.1 : 1.6));
                double turnCost=3*(1+c.Rect.Forward.Dot(normal)*sign);
                double shortage=Math.Max(0,FileSpacing*((c.Strength+1)/2-1)-(high[i]-low[i]));
                double continuity=slot!=old ? 0 : plan.Stalled[index]>=2 ? 24 : -12;
                double score=(c.Position-centre).Length+turnCost+shortage+enemy.frontageClaims[slot]*55+continuity;
                if (score>=best || !Inside(centre) || !DryStep(c.Position,centre) || !Clear(c.Position,centre)) continue;
                chosen=slot;
                best=score;
                plan.Centres[c.Index]=centre;
            }
            if (chosen!=old) plan.Stalled[index]=0;
            plan.Sections[c.Index]=chosen;
            if (chosen<0) continue;
            int section=chosen/2;
            int occupied=enemy.frontageClaims[chosen]++;
            var outward=normal*((chosen&1)==0 ? -1 : 1);
            // Keep persistent files spread along the assigned section. A second
            // company on a full section waits one rank group farther back.
            int member=0, files=(c.Strength+1)/2;
            double pitch=Math.Clamp((high[section]-low[section]+FileSpacing)/files,Mounted ? 1.35 : .59,FileSpacing);
            if (c.Rect.Forward.Dot(normal)<0) pitch=-pitch;
            foreach (var s in soldiers)
            {
                if (s.Company!=c.Index) continue;

                double file=(member%files-(files-1)*.5)*pitch;
                s.AssaultGoal=plan.Centres[c.Index]+tangent*file+outward*(occupied*3+member/files*RankSpacing);
                member++;
            }
        }
    }

    // Keep an open file for the next arrival. Claims last only one tick so a
    // withdrawal, a casualty or a new order never leaves a permanently full slot.
    private const double CloseSearch = 6;
    private const double WideSearch = 18;
    private const double PursuitSearch = 24;
    private int AssaultLimit => MaxAttackers;

    private void AssignFighters(FlexibleMarch enemy,int tick)
    {
        enemy.IndexFront(tick);
        IndexFront(tick);
        if (assault?.Breach is { Reported:true } front) AssignFarSide(enemy,front,tick);
        if (Mounted)
        {
            AssignRiders(enemy,tick);
            return;
        }
        const double radius=WideSearch;
        foreach (var s in soldiers)
        {
            if (Across(s)) continue;
            // A trailing file can still be crossing after the lead company.
            if (terrain.Environment.Water.Count!=0 && !DryStep(s.Position,s.Position))
            {
                s.MeleeOpponent=null;
                s.NextSearch=tick+1;
                continue;
            }
            var old=s.MeleeOpponent;
            double distanceSquared=old==null ? 0 : (s.Position-old.Position).LengthSquared;
            if (s.OpponentRegiment!=enemy.Id || old==null || !enemy.IsSurvivor(old) ||
                distanceSquared>radius*radius || !Clear(s.Position,old.Position) ||
                old.ClaimTick==tick && old.ClaimCount>=AssaultLimit)
            {
                if (old!=null || s.OpponentRegiment!=enemy.Id) s.NextSearch=tick;
                s.MeleeOpponent=null;
                s.OpponentRegiment=enemy.Id;
            }
            else if (distanceSquared<=CloseSearch*CloseSearch) Claim(s,old,tick);
        }
        // Give every nearby file a chance before a distant wing can claim
        // its opponent. Reconsider distant choices on the staggered timer.
        foreach (var s in soldiers)
        {
            if (Across(s) || RunningIn(s) || tick<s.NextSearch || HasCloseTarget(s)) continue;
            if (enemy.OpenOpponent(s.Position,Vec2.Direction(s.Facing),tick,CloseSearch) is { } near)
            {
                Claim(s,near,tick);
                s.NextSearch=tick+3+s.Identity%5;
            }
        }
        foreach (var s in soldiers)
        {
            if (Across(s) || RunningIn(s) || HasCloseTarget(s)) continue;
            if (s.MeleeOpponent is { } old && (old.ClaimTick!=tick || old.ClaimCount<AssaultLimit))
            {
                Claim(s,old,tick);
                if (tick>=s.NextSearch) s.NextSearch=tick+3+s.Identity%5;
                continue;
            }
            s.MeleeOpponent=null;
            if (tick<s.NextSearch) continue;
            s.NextSearch=tick+3+s.Identity%5;
            if (enemy.OpenOpponent(s.Position,Vec2.Direction(s.Facing),tick,radius) is { } far)
                Claim(s,far,tick);
        }

        static bool HasCloseTarget(Soldier s) => s.MeleeOpponent is { } old &&
            (s.Position-old.Position).LengthSquared<=CloseSearch*CloseSearch;
    }

    private static void Claim(Soldier fighter,Soldier target,int tick)
    {
        if (target.ClaimTick!=tick)
        {
            target.ClaimTick=tick;
            target.ClaimCount=0;
        }
        fighter.Supporting=target.ClaimCount++>0;
        fighter.MeleeOpponent=target;
    }

    private Soldier? OpenOpponent(Vec2 point,Vec2 forward,int tick,double radius)
    {
        var bounds=NextStepBounds;
        if (point.X<bounds.MinX-radius || point.X>bounds.MaxX+radius ||
            point.Y<bounds.MinY-radius || point.Y>bounds.MaxY+radius) return null;
        Soldier? best=null;
        double score=double.PositiveInfinity;
        for (int x=(int)((point.X-radius)/MeleeCell);x<=(int)((point.X+radius)/MeleeCell);x++)
        for (int y=(int)((point.Y-radius)/MeleeCell);y<=(int)((point.Y+radius)/MeleeCell);y++)
        for (var candidate=meleeGrid.GetValueOrDefault((x,y));candidate!=null;candidate=candidate.NextMeleeNeighbor)
        {
            int claims=candidate.ClaimTick==tick ? candidate.ClaimCount : 0;
            if (claims>=AssaultLimit || radius>CloseSearch && candidate.Incoming.CountAt(tick-1)>=MaxAttackers) continue;
            var delta=candidate.Position-point;
            double distance=delta.LengthSquared;
            double value=distance+claims*4+Math.Max(0,-delta.Dot(forward));
            if (distance>radius*radius || value>score || value==score && best!=null && candidate.Identity>=best.Identity ||
                !Clear(point,candidate.Position) ||
                terrain.Environment.Water.Count!=0 && !DryStep(point,candidate.Position)) continue;
            best=candidate;
            score=value;
        }
        return best;
    }

    // Close independently on the fleeing files. Check against the same
    // start-of-tick positions whichever regiment takes its step first.
    private bool SteerPursuit(Soldier s,double stride)
    {
        if (pursuitEnemy is not { } enemy) return false;
        if (!Mounted) return FollowRunner(s,enemy,stride);
        if (s.MeleeOpponent is not { } target) return false;
        // Match a fleeing horse's last stride. Aiming at its old position every
        // tick leaves a full gallop stride between riders on top of the gap.
        var lead=target.Rider ? target.LastStride : Vec2.Zero;
        if (lead.LengthSquared>stride*stride) lead=lead.Normalized*stride;
        var delta=target.SharedStart+lead+s.RideOffset-s.Position;
        double distance=delta.Length;
        double room=s.RideOffset==Vec2.Zero ? distance-GapTo(enemy)-.15 : distance;
        if (room<=0) return true;
        TurnSoldier(s,Math.Atan2(delta.Y,delta.X),.11);
        var direction=Vec2.Direction(s.Facing);
        if (direction.Dot(delta)<distance*.7) { s.TurnHeldTick=battle!.Tick; return true; }
        var step=direction*Math.Min(stride,room);
        if (TryAssaultStep(s,step,enemy)) return true;
        var side=new Vec2(-step.Y,step.X);
        if (side.Dot(s.Position-enemy.unit.Position)<0) side*= -1;
        if (TryAssaultStep(s,step*.8+side*.6,enemy) || TryAssaultStep(s,step*.8-side*.6,enemy)) return true;
        if (!TryAssaultStep(s,side,enemy) && !TryAssaultStep(s,side*(-1),enemy))
            s.BlockedFightTick=battle!.Tick;
        return true;
    }

    private bool FollowRunner(Soldier s,FlexibleMarch enemy,double stride)
    {
        // Unassigned files follow the rout instead of walking back to Rest.
        // Keep the normal contact gap and leave the damage roll to exchanges.
        var delta=(s.MeleeOpponent?.SharedStart ?? pursuitCentre)-s.Position;
        double distance=delta.Length;
        s.RecoverMeleeFacing=true;
        TurnSoldier(s,Math.Atan2(delta.Y,delta.X),.22);
        double room=distance-GapTo(enemy)-.1;
        if (room<=0) return true;
        var step=delta*(Math.Min(stride,room)/distance);
        if (TryAssaultStep(s,step,enemy)) return true;
        var side=new Vec2(-step.Y,step.X);
        if (side.Dot(s.Position-pursuitCentre)<0) side*= -1;
        if (!TryAssaultStep(s,step*.6+side*.8,enemy) && !TryAssaultStep(s,step*.6-side*.8,enemy))
        {
            s.MeleeOpponent=null;
            s.BlockedFightTick=battle!.Tick;
            s.NextSearch=battle.Tick+1;
        }
        return true;
    }

    private const double MountedMeleeStep = .28;

    // Consume this soldier's normal march budget. A blocked long leg falls
    // back to the existing company route, including its terrain detours.
    private bool SteerAssault(Soldier s,double stride)
    {
        var enemy=assaultEnemy!;
        // Infantry charge acceleration uses centroid speed. At a narrow
        // contact that can collapse to almost zero while files have clear
        // ground ahead. Allow a normal walk to bridge that last gap.
        if (!Mounted && (FeedingColumn || enemy.FeedingColumn || enemy.unit.CompanySquare))
        {
            double surface=unit.CompanyLine && !terrain.Empty ? unit.Companies![s.Company].Ground.Speed : unit.TerrainSpeed;
            stride=Math.Max(stride,unit.Archetype.Speed*surface*(1-unit.Fatigue*.003)*Rules.Dt);
        }
        if (RunningIn(s) && FinishRun(s,enemy)) return true;
        if (FeedingColumn) return FeedFile(s,enemy,stride);
        if (assault?.Breach is { } front && StepThrough(s,enemy,front,stride)) return true;
        var target=s.MeleeOpponent;
        bool across=Across(s);
        if (Mounted && !across && target!=null && s.OpponentRegiment!=enemy.Id)
        {
            if (RiderFront(s.OpponentRegiment,enemy) is { } local) enemy=local;
            else s.MeleeOpponent=target=null;
        }
        if (across)
        {
            // Do not return through the breach to the assigned near-side file
            // while waiting for an opening. Keep any exchange within reach.
            if (target==null) return true;
            if (InReach(s,target))
            {
                FaceFighter(s,target,battle!.Tick);
                return true;
            }
        }
        bool assigned=assault!.Sections[s.Company]>=0;
        var wingGoal=WingGoal(s,enemy,target);
        if (target==null && wingGoal==null && (!assigned || !Inside(s.AssaultGoal) || terrain.Environment.HasMovementObstacles &&
            (!DryStep(s.Position,s.AssaultGoal) || !Clear(s.Position,s.AssaultGoal))))
            return false;
        s.AtMeleeFront=false;
        s.RecoverMeleeFacing=true;
        var goal=target?.SharedStart ?? s.AssaultGoal;
        if (wingGoal.HasValue) goal=wingGoal.Value;
        else if (across) goal+=assault.Breach!.Files[s.Identity].Offset;
        else if (Mounted && target!=null) goal+=s.RideOffset;
        if (Mounted && !across && ContinueBypass(s,enemy,target,stride)) return true;
        var delta=goal-s.Position;
        double distance=delta.Length;
        if (distance<.001) return true;
        double reach=Reach(Mounted,enemy.Mounted);
        TurnSoldier(s,Math.Atan2(delta.Y,delta.X),Mounted ? .11 : .22);
        // Keep the exact original foot distances. Tiny changes at
        // contact can alter a later reservation and its seeded roll.
        double stop=across || target==null || wingGoal.HasValue || s.RideOffset!=Vec2.Zero ? 0 : Mounted || enemy.Mounted
            ? reach-(s.Supporting ? .1 : .45)
            : s.Supporting ? 1.55 : 1.2;
        if (distance<=stop) return true;
        double length=Math.Min(stride,distance-stop);
        var step=delta*(length/distance);
        if (Mounted)
        {
            var direction=Vec2.Direction(s.Facing);
            double alignment=direction.Dot(delta)/distance;
            double pace=ClosingStride(s,enemy,target,distance,alignment,stride);
            if (pace<=0) { s.TurnHeldTick=battle!.Tick; return true; }
            step=direction*Math.Min(pace,distance-stop);
        }
        if (TryAssaultStep(s,step,enemy)) return true;
        if (Mounted && target!=null && (target.SharedStart-s.Position).LengthSquared<=reach*reach) return true;
        // A sideways escape should never inherit charge velocity.
        if (Mounted && step.LengthSquared>MountedMeleeStep*MountedMeleeStep)
            step=step.Normalized*MountedMeleeStep;

        // Bias detours towards the assigned section. A mounted file may
        // need a lateral step to clear the horse directly in front of it.
        // Every alternative spends at most the original step length.
        var side=new Vec2(-step.Y,step.X);
        if (across)
        {
            if (side.Dot(assault.Breach!.Forward)<0) side*= -1;
        }
        else if (Mounted && target!=null)
        {
            if (side.Dot(s.Position-enemy.unit.Position)<0) side*= -1;
        }
        else if (assigned && side.Dot(s.AssaultGoal-s.Position)<0) side*= -1;
        if (TryAssaultStep(s,step*.6+side*.8,enemy) || TryAssaultStep(s,step*.6-side*.8,enemy)) return true;
        if ((Mounted || across) && (TryAssaultStep(s,side,enemy) || TryAssaultStep(s,side*(-1),enemy))) return true;
        if (Mounted && !across && s.BlockedFightTick==battle!.Tick-1)
            TryBypass(s,enemy,step.Normalized,side.Normalized);
        s.BlockedFightTick=battle!.Tick;
        if (!Mounted && !across && target!=null && distance>reach && battle!.Tick>=s.NextSearch)
        {
            s.MeleeOpponent=null;
            s.NextSearch=battle.Tick+3+s.Identity%4;
        }
        return true;
    }

    // A marching column fills vacancies along its own axis. A file cannot
    // spread sideways, push through its head, or advance through a gap
    // beyond the nearest enemy rank.
    private bool FeedFile(Soldier s,FlexibleMarch enemy,double stride)
    {
        var axis=Vec2.Direction(unit.Facing);
        if (enemy.NearestFighter(s.Position,Reach(Mounted,enemy.Mounted)) is { } foe &&
            Clear(s.Position,foe.Position))
        {
            FaceFighter(s,foe,battle!.Tick);
            return true;
        }
        double room=assault!.ColumnLimit-s.Position.Dot(axis);
        if (!double.IsFinite(room) || room<=0) return true;
        TurnSoldier(s,unit.Facing,Mounted ? .11 : .22);
        if (Mounted && Vec2.Direction(s.Facing).Dot(axis)<.7) return true;
        var step=axis*Math.Min(room,Math.Min(stride,Mounted ? MountedMeleeStep : .12));
        if (!ClosesGap(s,s.Position+step,RankSpacing*.9)) TryAssaultStep(s,step,enemy);
        return true;
    }

    private bool TryAssaultStep(Soldier s,Vec2 step,FlexibleMarch enemy)
    {
        var next=s.Position+step;
        if (!Inside(next) || terrain.Environment.HasMovementObstacles && (!DryStep(s.Position,next) || !Clear(s.Position,next)))
        { s.LastObstacle="terrain"; return false; }
        if (sharedSpace!.BlockerTangent(s.Position,next,enemy.Id)!=null)
        { s.LastObstacle="other unit"; return false; }
        if (Mounted && assaultEnemy!=null ? RiderBlocked(s,step) : ClosesGap(s,next,s.Spacing))
        { s.LastObstacle="friendly"; return false; }
        if (enemy.ClosesGap(s,next,GapTo(enemy),Mounted && enemy.Mounted && pursuitEnemy==enemy))
        { s.LastObstacle="enemy"; return false; }
        s.Position=next;
        return true;
    }

    // The grid and positions are both from the start of the tick. Let soldiers
    // who were pushed too close separate, but never deepen an overlap.
    private bool ClosesGap(Soldier mover,Vec2 next,double radius, bool chase=false)
    {
        for (int x=(int)((next.X-radius)/MeleeCell);x<=(int)((next.X+radius)/MeleeCell);x++)
        for (int y=(int)((next.Y-radius)/MeleeCell);y<=(int)((next.Y+radius)/MeleeCell);y++)
        for (var other=meleeGrid.GetValueOrDefault((x,y));other!=null;other=other.NextMeleeNeighbor)
        {
            if (other==mover) continue;
            double gap=(next-other.SharedStart).LengthSquared;
            if (gap>=radius*radius || gap>=(mover.SharedStart-other.SharedStart).LengthSquared) continue;
            if (chase && gap>=1.35*1.35 && (next-other.SharedStart-other.LastStride).LengthSquared>=radius*radius) continue;
            return true;
        }
        return false;
    }
}
