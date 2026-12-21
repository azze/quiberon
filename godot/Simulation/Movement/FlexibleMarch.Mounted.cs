namespace Quiberon.Simulation;

internal sealed partial class FlexibleMarch
{
    // Plans are approach points only. Actual attacks still need a clear,
    // in-reach exchange slot after the two sides have moved.
    private readonly record struct Opening(Soldier Enemy, Vec2 Offset, Vec2 Point);
    private List<Opening>? mountedOpenings;
    private const int OpeningReviewTicks=9;
    private const double DirectApproach=3;
    private int reviewOpenings;
    private static readonly Vec2[] bearings =
        Enumerable.Range(0,8).Select(i=>Vec2.Direction(i*Math.PI/4)).ToArray();

    private void AssignRiders(FlexibleMarch enemy,int tick)
    {
        foreach (var s in soldiers)
        {
            if (RunningIn(s)) continue;
            var old=s.MeleeOpponent;
            bool same=s.OpponentRegiment==enemy.Id;
            s.OpponentRegiment=enemy.Id;
            if (terrain.Environment.Water.Count!=0 && !DryStep(s.Position,s.Position))
            {
                s.MeleeOpponent=null;
                s.OpponentRegiment=-1;
                continue;
            }
            // Keep a duel in reach. Otherwise take a local opening immediately,
            // even if the previous movement assignment was still valid.
            if (!same || old!=null && !enemy.IsSurvivor(old)) old=null;
            bool close=old!=null && InReach(s,old);
            if (close && old!=null &&
                (s.ExchangeTick==tick-1 || old.Incoming.Available(s.Position,tick-1,s.Spacing)>0))
            {
                s.RideOffset=Vec2.Zero;
                Claim(s,old,tick);
            }
            else if (enemy.OpenTarget(s,tick-1) is {} local)
            {
                s.RideOffset=Vec2.Zero;
                Claim(s,local,tick);
            }
            else if (old==null || close ||
                     terrain.Environment.HasMovementObstacles && !Clear(s.Position,old.Position))
                s.MeleeOpponent=null;
        }
        // Take the last few metres directly instead of giving up a
        // position which the rider himself now occupies.
        foreach (var s in soldiers)
        {
            if (RunningIn(s) || s.OpponentRegiment!=enemy.Id || s.MeleeOpponent!=null && InReach(s,s.MeleeOpponent)) continue;
            if (enemy.OpenOpponent(s.Position,Vec2.Direction(s.Facing),tick,DirectApproach) is {} near)
            {
                Claim(s,near,tick);
                s.RideOffset=Vec2.Zero;
            }
        }
        if (tick<reviewOpenings) return;
        reviewOpenings=tick+OpeningReviewTicks;
        var points=mountedOpenings??=new();
        SamplePerimeter(enemy,tick,points);
        foreach (var s in soldiers)
        {
            if (RunningIn(s) || s.OpponentRegiment!=enemy.Id ||
                s.MeleeOpponent is {} close && (close.Position-s.Position).LengthSquared<DirectApproach*DirectApproach)
                continue;
            RideToOpening(s,enemy,tick,points);
        }
        points.Clear();
    }

    // Sample the perimeter once per review, shared by every squadron.
    private void SamplePerimeter(FlexibleMarch enemy,int tick,List<Opening> points)
    {
        double reach=Reach(true,enemy.Mounted);
        double gap=GapTo(enemy);
        foreach (var foe in enemy.Fighters)
        {
            if (foe.Incoming.CountAt(tick-1)>=MaxAttackers) continue;
            foreach (var axis in bearings)
            {
                var offset=axis*(reach-.24);
                var p=foe.Position+offset;
                if (!Inside(p) || enemy.Occupied(p,gap) || Occupied(p,1.35) ||
                    terrain.Environment.HasMovementObstacles && (!Clear(p,foe.Position) || !DryStep(p,p))) continue;
                points.Add(new(foe,offset,p));
            }
        }
    }

    private void RideToOpening(Soldier s,FlexibleMarch enemy,int tick,List<Opening> points)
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
            if (d>radius*radius) continue;
            double cost=d+claims*24+Math.Max(0,-delta.Dot(heading))*4+
                Math.Max(0,opening.Offset.Dot(delta))*5;
            if (FollowingFugitives && enemy.unit.RoutHeading is {} headingOut)
            {
                double lead=Math.Max(0,(foe.Position-enemy.unit.Position).Dot(headingOut));
                cost/=1+Math.Min(6,lead/3);
            }
            if (foe==s.MeleeOpponent) cost-=12;
            if (cost>=best || terrain.Environment.HasMovementObstacles &&
                (!Clear(s.Position,opening.Point) || !DryStep(s.Position,opening.Point))) continue;
            best=cost;
            chosen=i;
        }
        s.MeleeOpponent=null;
        if (chosen<0)
        {
            if (enemy.OpenOpponent(s.Position,heading,tick,search) is {} reserve)
            {
                Claim(s,reserve,tick);
                s.RideOffset=Vec2.Zero;
            }
            return;
        }
        var goal=points[chosen];
        Claim(s,goal.Enemy,tick);
        s.RideOffset=goal.Offset;
        // Keep the outside files wide until they pass a congested front.
        var path=goal.Point-s.Position;
        if (path.LengthSquared>CloseSearch*CloseSearch && assault!=null && !FollowingFugitives)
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
        for (int i=points.Count-1;i>=0;i--)
            if ((points[i].Point-goal.Point).LengthSquared<s.Spacing*s.Spacing)
            {
                points[i]=points[^1];
                points.RemoveAt(points.Count-1);
            }
    }
}
