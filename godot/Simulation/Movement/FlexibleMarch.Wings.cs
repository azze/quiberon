namespace Quiberon.Simulation;

internal sealed partial class FlexibleMarch
{
    // Fix the approach axes once. Turning defenders cannot swap the two
    // flanks. Translate waypoints with the target before movement each tick.
    private sealed class Wings(Vec2 forward, Vec2 side, Vec2 offset, double width, double depth,
        int until, int capacity)
    {
        public readonly Vec2 Forward=forward, Side=side, Offset=offset;
        public readonly double Edge=width/2, Rear=depth/2;
        public readonly int Until=until;
        public Vec2 Centre;
        public readonly WingFile[] Files=new WingFile[capacity];
        public readonly List<Soldier> Left=new(), Right=new();
    }

    private struct WingFile
    {
        public int Sign;
        public Vec2 Bend, Station;
        public bool Passed;
    }

    private bool OnWing(Soldier s) => assault?.Wings is { } w && w.Files[s.Identity].Sign!=0;
    internal bool WrappingAt(int index) => OnWing(soldiers[index]);

    private void UpdateWings(Wings w,FlexibleMarch enemy,int tick)
    {
        if (tick>=w.Until || !unit.CompanyLine)
        {
            assault!.Wings=null;
            reviewOpenings=0;
            return;
        }
        w.Centre=enemy.unit.Position+w.Offset;
        if (extraFronts==null || extraFronts.Count==0) return;
        foreach (var s in soldiers)
        {
            if (!OnWing(s)) continue;
            foreach (var front in extraFronts)
            {
                if (front.NearestFighter(s.Position,CloseSearch) is not { } threat ||
                    !ClearLeg(s.Position,threat.Position)) continue;
                // A reserve has joined this flank. Let local targeting
                // handle the threatened file, preserving real exchanges.
                w.Files[s.Identity].Sign=0;
                if (s.MeleeOpponent is { } old && !InReach(s,old)) s.MeleeOpponent=null;
                s.RideOffset=Vec2.Zero;
                break;
            }
        }
    }

    private bool ClearLeg(Vec2 from,Vec2 point) => Inside(point) &&
        (!terrain.Environment.HasMovementObstacles || DryStep(from,point) && Clear(from,point));

    private Wings? PlanWings(FlexibleMarch enemy,int tick)
    {
        if (unit.Velocity is not { } velocity || velocity.LengthSquared<1) return null;
        var axis=velocity.Normalized;
        var side=new Vec2(-axis.Y,axis.X);
        double lo=double.PositiveInfinity, hi=double.NegativeInfinity, near=lo, far=hi;
        foreach (var foe in enemy.Fighters)
        {
            double x=foe.Position.Dot(side), y=foe.Position.Dot(axis);
            lo=Math.Min(lo,x); hi=Math.Max(hi,x);
            near=Math.Min(near,y); far=Math.Max(far,y);
        }
        // A deep column or the end of a long infantry line is a local
        // fight. Do not send a flank on a trip to the far end of it.
        if (hi<lo || far-near>2*WideSearch) return null;
        var centre=axis*((far+near)/2)+side*((lo+hi)/2);
        Wings? plan=null;
        foreach (var s in soldiers)
        {
            if (RunningIn(s) || s.LastStride.Dot(axis)<=0) continue;
            var offset=s.Position-centre;
            double x=offset.Dot(side);
            int sign=Math.Sign(x);
            double outside=Math.Abs(x)-(hi-lo)/2;
            if (outside<GapTo(enemy)+1 || outside>2*WideSearch || far-s.Position.Dot(axis)>2*WideSearch) continue;
            if ((unit.Companies![s.Company].Position-centre).Dot(side)*sign<(hi-lo)/2) continue;
            // Keep the files spaced on the approach. Wider files take a
            // deeper arc, leaving the inside shoulder for the lead horses.
            var bend=axis*((far-near)/2+outside*.18)+side*(x-sign*Math.Max(0,outside-4)*.35);
            if (!ClearLeg(s.Position,centre+bend)) continue;
            plan??=new Wings(axis,side,centre-enemy.unit.Position,hi-lo,far-near,tick+180,unit.MaximumStrength);
            double angle=Math.Min(1.48,outside*.055);
            var station=axis*(plan.Rear+5*Math.Sin(angle))+side*(sign*(plan.Edge+5)*Math.Cos(angle));
            plan.Files[s.Identity]=new() {Sign=sign, Bend=bend, Station=station};
            (sign<0 ? plan.Left : plan.Right).Add(s);
        }
        if (plan==null) return null;
        // Interleave inside files from both flanks before the centre picks
        // from the remaining openings. Stable IDs break equal-distance ties.
        double Cost(Soldier s)
        {
            var p=s.Position-centre;
            return Math.Abs(p.Dot(side))-p.Dot(axis);
        }
        int Compare(Soldier a,Soldier b)
        {
            int order=Cost(a).CompareTo(Cost(b));
            return order!=0 ? order : a.Identity.CompareTo(b.Identity);
        }
        plan.Left.Sort(Compare);
        plan.Right.Sort(Compare);
        return plan;
    }

    private void ReserveWings(Wings w,FlexibleMarch enemy,int tick,List<Opening> points)
    {
        for (int i=0;i<Math.Max(w.Left.Count,w.Right.Count);i++)
        {
            if (i<w.Left.Count) Reserve(w.Left[i]);
            if (i<w.Right.Count) Reserve(w.Right[i]);
        }

        void Reserve(Soldier s)
        {
            ref var file=ref w.Files[s.Identity];
            if (file.Sign==0 || !IsSurvivor(s) ||
                s.MeleeOpponent is { } local && InReach(s,local)) return;
            var from=file.Passed ? s.Position : w.Centre+file.Bend;
            double best=double.PositiveInfinity;
            int chosen=-1;
            for (int i=0;i<points.Count;i++)
            {
                var opening=points[i];
                if (opening.Regiment!=enemy) continue;
                var foe=opening.Enemy;
                int claims=foe.ClaimTick==tick ? foe.ClaimCount : 0;
                if (claims>=MaxAttackers || foe.Incoming.Available(opening.Point,tick-1,s.Spacing)==0) continue;
                var p=opening.Point-w.Centre;
                double lateral=p.Dot(w.Side)*file.Sign, depth=p.Dot(w.Forward);
                if (lateral<0 || depth<w.Rear-1 && lateral<w.Edge+.5) continue;
                double cost=(opening.Point-from).LengthSquared+24*claims;
                if (foe==s.MeleeOpponent) cost-=16;
                if (cost>=best || cost>4*WideSearch*WideSearch || !ClearLeg(from,opening.Point)) continue;
                chosen=i;
                best=cost;
            }
            s.OpponentRegiment=enemy.Id;
            if (chosen<0)
            {
                s.MeleeOpponent=null;
                s.RideOffset=Vec2.Zero;
                return;
            }
            var goal=points[chosen];
            Claim(s,goal.Enemy,tick);
            s.RideOffset=goal.Offset;
            RemoveOpening(points,goal,s.Spacing);
        }
    }

    private Vec2? WingGoal(Soldier s,FlexibleMarch enemy,Soldier? target)
    {
        if (assault?.Wings is not { } w || enemy.Id!=assault.Enemy) return null;
        ref var file=ref w.Files[s.Identity];
        if (file.Sign==0) return null;
        if (target!=null && InReach(s,target))
        {
            file.Passed=true;
            return null;
        }
        var bend=w.Centre+file.Bend;
        if ((bend-s.Position).Dot(w.Forward)<3) file.Passed=true;
        var goal=!file.Passed ? bend : target!=null ? target.SharedStart+s.RideOffset : w.Centre+file.Station;
        if (ClearLeg(s.Position,goal)) return goal;
        // A moving target can take the route behind an obstacle. Release
        // this file to local steering rather than cutting across the obstacle.
        file.Sign=0;
        return null;
    }
}
