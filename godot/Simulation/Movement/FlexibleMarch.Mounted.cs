namespace Quiberon.Simulation;

internal sealed partial class FlexibleMarch
{
    // A tired regiment can still attack at its current gait. Only its
    // designated opponent opens to model-level movement on the way in.
    internal bool Approaching(Regiment enemy) => Mounted && unit.Effective &&
        unit.CavalryState==CavalryState.Approach && unit.CavalryTargetId==enemy.Id &&
        enemy.Effective && unit.Order.Kind is OrderKind.Attack or OrderKind.Advance or OrderKind.Charge;

    internal const double ApproachSearch = 9;
    private bool CloseApproach(Soldier s, FlexibleMarch target, double stride)
    {
        // Bridge and ford tracks retain control. Leave committed charges
        // on their straight impact lanes and reserve no duel before contact.
        if (HasCrossing || target.HasCrossing || unit.TransitionLeft>0 ||
            target.NearestFighter(s.Position,ApproachSearch) is not { } foe ||
            !Clear(s.Position,foe.Position) || !DryStep(s.Position,foe.Position)) return false;
        var delta=foe.Position-s.Position;
        double distance=delta.Length;
        if (distance<=StrikeReach(target)) return true;
        var next=s.Position+delta*(Math.Min(stride,distance-GapTo(target))/distance);
        if (!HardClear(s.Position,next)) return false;
        TakeStep(s,next);
        return true;
    }

    // Plans are approach points only. Actual attacks still need a clear,
    // in-reach exchange slot after the two sides have moved.
    private readonly record struct Opening(FlexibleMarch Regiment, Soldier Enemy, Vec2 Offset, Vec2 Point);
    private List<Opening>? approachOpenings;
    private const int OpeningReviewTicks=9;
    private const double DirectApproach=3;
    private int reviewOpenings;
    private static readonly Vec2[] bearings =
        Enumerable.Range(0,8).Select(i=>Vec2.Direction(i*Math.PI/4)).ToArray();

    private List<FlexibleMarch>? extraFronts;

    private struct Bypass
    {
        public Vec2 Direction;
        public int Until, Review;
    }

    // Two failed steps can mean that even a sidestep would cut into a
    // neighbour. Look for room around its shoulder, including behind us.
    // Take a few short side or backing steps without wheeling in place.
    private void TryBypass(Soldier s, FlexibleMarch enemy, Vec2 forward, Vec2 side)
    {
        int tick=battle!.Tick;
        var routes=assault!.Detours??=new Bypass[unit.MaximumStrength];
        ref var route=ref routes[s.Identity];
        if (tick<route.Review) return;
        route.Review=tick+5;
        for (int i=0;i<7;i++)
        {
            var turn=bearings[(i/2)+1];
            var direction=forward*turn.X+side*(i%2==0 ? turn.Y : -turn.Y);
            var point=s.Position+direction;
            if (!Inside(point) || RiderBlocked(s,direction) || enemy.ClosesGap(s,point,GapTo(enemy)) ||
                terrain.Environment.HasMovementObstacles && (!Clear(s.Position,point) || !DryStep(s.Position,point)) ||
                sharedSpace!.BlockerTangent(s.Position,point,enemy.Id)!=null) continue;
            route.Direction=direction;
            route.Until=tick+7;
            return;
        }
    }

    private bool ContinueBypass(Soldier s, FlexibleMarch enemy, Soldier? target, double stride)
    {
        if (assault!.Detours==null) return false;
        ref var route=ref assault.Detours[s.Identity];
        if (route.Until<=battle!.Tick) return false;
        if ((target==null || !InReach(s,target)) &&
            TryAssaultStep(s,route.Direction*Math.Min(.16,stride),enemy)) return true;
        route.Until=0;
        return false;
    }

    // Outside the straight impact lane, the previous forward stride may
    // carry a horse into a turn. This step can never deal impact damage.
    private double ClosingStride(Soldier s,FlexibleMarch enemy,Soldier? target,
        double distance,double alignment,double budget)
    {
        var nearest=enemy.NearestFighter(s.Position,CloseSearch);
        bool clear=nearest==null && (distance>CloseSearch || OnWing(s));
        if (alignment<.7 && (!clear || alignment<-.25)) return 0;
        double previous=Math.Max(0,s.LastStride.Dot(Vec2.Direction(s.Facing)));
        double pace=MountedMeleeStep;
        if (clear)
        {
            pace=Math.Min(budget,.55);
            // Brake by 0.6 m/s per tick until we reach the local gait.
            if (unit.ChargeImpactTargetId==enemy.Id && battle!.Tick-unit.ChargeImpactTick<=RunInTicks)
                pace=Math.Max(pace,previous-.06);
            // Keep turning at the usual rate. Shorten the arc for tighter bends.
            pace=Math.Min(pace,Math.Max(.18,alignment*1.25));
        }
        else if (target!=null && alignment>=.7 &&
            (target.SharedStart-s.Position).Dot(target.LastStride)>.05*distance &&
            (nearest==null || nearest==target || (nearest.SharedStart-s.Position).LengthSquared>9))
        {
            // A retreating skirmisher can outrun the walk even without routing.
            // Build speed only while the intended opponent is pulling away.
            double gain=rules.ChargeAcceleration*Rules.Dt*Rules.Dt;
            pace=Math.Clamp(previous+gain,MountedMeleeStep,.55);
        }
        return Math.Min(pace,Math.Max(budget,previous-.06));
    }

    // The grid holds start positions. Earlier riders have committed their
    // steps, later ones still occupy their starts. Check both trajectories
    // at the same instant, including a crossing between the two endpoints.
    private bool RiderBlocked(Soldier s, Vec2 step)
    {
        var p=s.SharedStart;
        double radius=s.Spacing;
        var run=RunningIn(s) ? runIn : null;
        double range=(run==null ? radius : 2.1)+step.Length+
            Math.Max(.55,rules.ChargeMaxSpeed*unit.Archetype.ChargeSpeed*Rules.Dt);
        for (int x=(int)((p.X-range)/MeleeCell);x<=(int)((p.X+range)/MeleeCell);x++)
        for (int y=(int)((p.Y-range)/MeleeCell);y<=(int)((p.Y+range)/MeleeCell);y++)
        for (var other=meleeGrid.GetValueOrDefault((x,y));other!=null;other=other.NextMeleeNeighbor)
        {
            if (other==s) continue;
            var delta=other.SharedStart-p;
            var relative=step-(other.Position-other.SharedStart);
            // A horse needs more room nose-to-tail than side-by-side.
            if (run!=null)
            {
                delta-=run.Axis*(delta.Dot(run.Axis)*(1-radius/2.1));
                relative-=run.Axis*(relative.Dot(run.Axis)*(1-radius/2.1));
            }
            double approach=relative.Dot(delta);
            if (approach<=1e-9) continue;
            var closest=delta-relative*Math.Min(1,approach/relative.LengthSquared);
            if (closest.LengthSquared<radius*radius) return true;
        }
        return false;
    }

    // The order still owns the approach, breakthrough and pursuit. Once contact
    // is made, files may help on other actual fronts in stable simulation order.
    private FlexibleMarch? MountedFront(FlexibleMarch? preferred,int tick)
    {
        var primary=preferred!=null && CanCloseOn(preferred) && battle!.Combat.IsEngaged(unit,preferred.unit)
            ? preferred : null;
        foreach (var other in battle!.Units)
        {
            if (other.Army==Army || other.Id==primary?.Id || !battle.Combat.IsEngaged(unit,other) ||
                battle.March(other.Id) is not { } front || !CanCloseOn(front,localContact:true)) continue;
            if (primary==null) primary=front;
            else
            {
                front.IndexFront(tick);
                (extraFronts??=new()).Add(front);
            }
        }
        return primary;
    }

    private FlexibleMarch? RiderFront(int id,FlexibleMarch primary)
    {
        if (id==primary.Id) return primary;
        if (extraFronts!=null)
            foreach (var front in extraFronts)
                if (front.Id==id) return front;
        return null;
    }

    private void AssignRiders(FlexibleMarch enemy,int tick)
    {
        if (assault?.Wings is { } wings) UpdateWings(wings,enemy,tick);
        foreach (var s in soldiers)
        {
            if (Across(s) || RunningIn(s)) continue;
            var old=s.MeleeOpponent;
            var previous=RiderFront(s.OpponentRegiment,enemy);
            if (terrain.Environment.Water.Count!=0 && !DryStep(s.Position,s.Position))
            {
                s.MeleeOpponent=null;
                s.OpponentRegiment=-1;
                continue;
            }
            if (previous==null || old!=null && !previous.IsSurvivor(old)) old=s.MeleeOpponent=null;
            bool close=old!=null && InReach(s,old);
            if (close && old!=null &&
                (s.ExchangeTick==tick-1 || old.Incoming.Available(s.Position,tick-1,s.Spacing)>0))
            {
                s.RideOffset=Vec2.Zero;
                Claim(s,old,tick);
                continue;
            }

            // Prefer a duel in reach over a ride through the crowd.
            var owner=enemy;
            var local=enemy.OpenTarget(s,tick-1);
            if (local==null && extraFronts!=null)
                foreach (var front in extraFronts)
                    if (front.OpenTarget(s,tick-1) is { } found)
                    {
                        local=found;
                        owner=front;
                        break;
                    }
            if (local!=null)
            {
                s.OpponentRegiment=owner.Id;
                s.RideOffset=Vec2.Zero;
                Claim(s,local,tick);
            }
            else if (old==null || close ||
                     terrain.Environment.HasMovementObstacles && !Clear(s.Position,old.Position))
            {
                s.OpponentRegiment=enemy.Id;
                s.MeleeOpponent=null;
            }
        }
        // Take the last few metres directly instead of giving up a
        // position which the rider himself now occupies.
        foreach (var s in soldiers)
        {
            if (Across(s) || RunningIn(s) || s.OpponentRegiment!=enemy.Id || s.MeleeOpponent!=null && InReach(s,s.MeleeOpponent)) continue;
            if (enemy.OpenOpponent(s.Position,Vec2.Direction(s.Facing),tick,DirectApproach) is {} near)
            {
                Claim(s,near,tick);
                s.RideOffset=Vec2.Zero;
            }
        }
        if (tick<reviewOpenings) return;
        reviewOpenings=tick+OpeningReviewTicks;
        var points=approachOpenings??=new();
        SamplePerimeter(enemy,tick,points);
        if (extraFronts!=null)
            foreach (var front in extraFronts) SamplePerimeter(front,tick,points);
        if (assault?.Wings is { } plan) ReserveWings(plan,enemy,tick,points);
        foreach (var s in soldiers)
        {
            if (Across(s) || RunningIn(s) || OnWing(s) || s.OpponentRegiment<0 ||
                s.MeleeOpponent is {} close && (close.Position-s.Position).LengthSquared<DirectApproach*DirectApproach)
                continue;
            MoveToOpening(s,enemy,tick,points);
        }
        points.Clear();
    }

    // Sample the perimeter once per review, shared by every squadron.
    private void SamplePerimeter(FlexibleMarch enemy,int tick,List<Opening> points,BreachFront? front=null)
    {
        double reach=Reach(Mounted,enemy.Mounted);
        double gap=GapTo(enemy);
        foreach (var foe in enemy.Fighters)
        {
            if (foe.Incoming.CountAt(tick-1)>=MaxAttackers) continue;
            foreach (var axis in bearings)
            {
                var offset=axis*(reach-.24);
                var p=foe.Position+offset;
                if (front!=null && (axis.Dot(front.Forward)<.35 || (p-front.Centre).Dot(front.Forward)<1)) continue;
                if (!Inside(p) || enemy.Occupied(p,gap) || Occupied(p,Mounted ? 1.35 : .59) ||
                    terrain.Environment.HasMovementObstacles && (!Clear(p,foe.Position) || !DryStep(p,p))) continue;
                points.Add(new(enemy,foe,offset,p));
            }
        }
    }

    private void MoveToOpening(Soldier s,FlexibleMarch enemy,int tick,List<Opening> points,BreachFront? front=null)
    {
        double search=FollowingFugitives ? PursuitSearch : WideSearch;
        double radius=2*search;
        double best=double.PositiveInfinity;
        int chosen=-1;
        var heading=Vec2.Direction(s.Facing);
        for (int i=0;i<points.Count;i++)
        {
            var opening=points[i];
            var foe=opening.Enemy;
            int claims=foe.ClaimTick==tick ? foe.ClaimCount : 0;
            if (claims>=MaxAttackers) continue;
            // Chase an escaping file before adding support to a pinned one.
            if (FollowingFugitives && claims>=2) continue;
            var delta=opening.Point-s.Position;
            double d=delta.LengthSquared;
            if (d>radius*radius || front!=null && foe.Incoming.Available(opening.Point,tick-1,s.Spacing)==0) continue;
            double cost=d+claims*24+Math.Max(0,-delta.Dot(heading))*4+
                Math.Max(0,opening.Offset.Dot(delta))*5;
            if (front!=null)
            {
                // Favour a post a few files along the line. An immediate
                // about-turn in the exit leaves the next rider boxed in.
                double along=Math.Abs((opening.Point-front.Files[s.Identity].Exit).Dot(front.Side));
                double room=2*s.Spacing;
                if (along<room) cost+=6*(room-along);
            }
            if (FollowingFugitives && enemy.unit.RoutHeading is {} headingOut)
            {
                double lead=Math.Max(0,(foe.Position-enemy.unit.Position).Dot(headingOut));
                cost/=1+Math.Min(6,lead/3);
            }
            // A secondary opening must be appreciably better at comparable distances.
            if (opening.Regiment!=enemy) cost+=25;
            if (foe==s.MeleeOpponent) cost-=12;
            // Only inspect competitive candidates. A close opponent behind
            // a stationary file can cost more to reach than an open flank.
            if (cost<best && Mounted && !FollowingFugitives && front==null && d>9)
            {
                var ahead=s.Position+delta*(2/Math.Sqrt(d));
                if (Occupied(ahead,s.Spacing,s) || opening.Regiment.Occupied(ahead,GapTo(opening.Regiment)))
                    cost+=48;
            }
            if (cost>=best || terrain.Environment.HasMovementObstacles &&
                (!Clear(s.Position,opening.Point) || !DryStep(s.Position,opening.Point))) continue;
            best=cost;
            chosen=i;
        }
        s.OpponentRegiment=enemy.Id;
        s.MeleeOpponent=null;
        if (chosen<0)
        {
            if (front==null && enemy.OpenOpponent(s.Position,heading,tick,search) is {} reserve)
            {
                Claim(s,reserve,tick);
                s.RideOffset=Vec2.Zero;
            }
            return;
        }
        var goal=points[chosen];
        enemy=goal.Regiment;
        s.OpponentRegiment=enemy.Id;
        Claim(s,goal.Enemy,tick);
        if (front!=null) front.Files[s.Identity].Offset=goal.Offset;
        else s.RideOffset=goal.Offset;
        // Keep the outside files wide until they pass a congested front.
        var path=goal.Point-s.Position;
        if (front==null && path.LengthSquared>CloseSearch*CloseSearch && assault!=null && !FollowingFugitives)
        {
            var normal=assault.Normal;
            double sign=(s.Position-enemy.unit.Position).Dot(normal)>0 ? 1 : -1;
            if (Math.Abs(path.Dot(normal))<path.Length*.75)
            {
                var swing=normal*(sign*Math.Min(10,path.Length*.68));
                var via=goal.Point+swing;
                if (Inside(via) && (!terrain.Environment.HasMovementObstacles ||
                    Clear(s.Position,via) && DryStep(s.Position,via) && Clear(via,goal.Point) && DryStep(via,goal.Point)))
                    s.RideOffset+=swing;
            }
        }

        // Do not assign the same piece of ground via two adjacent foes.
        RemoveOpening(points,goal,s.Spacing);
    }

    private static void RemoveOpening(List<Opening> points,Opening goal,double spacing)
    {
        for (int i=points.Count-1;i>=0;i--)
            if ((points[i].Point-goal.Point).LengthSquared<spacing*spacing)
            {
                points[i]=points[^1];
                points.RemoveAt(points.Count-1);
            }
    }
}
