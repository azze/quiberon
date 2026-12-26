namespace Quiberon.Simulation;

internal sealed partial class FlexibleMarch
{
    // One regiment charge, spread over the time its already moving files
    // take to arrive. Stable rider identities survive array compaction.
    private const int RunInTicks=35;
    private sealed class ChargeRun(int target,int tick,Vec2 axis,double stride,double chance,int capacity)
    {
        public readonly int Target=target, Until=tick+RunInTicks;
        public readonly Vec2 Axis=axis;
        public readonly double Stride=stride, Chance=chance;
        // Zero means spent, -1 means check the final step this tick.
        public readonly double[] Remaining=new double[capacity];
        public Soldier[]? Files;
        public int LastTick=tick;
    }

    private ChargeRun? runIn;
    private static double LaneHalfWidth(FlexibleMarch enemy) => enemy.Mounted ? 1.35 : .93;
    private bool RunningIn(Soldier s) => runIn is { } run && run.Remaining[s.Identity]>0;
    internal bool FinishingCharge(int target) => runIn?.Target==target;

    internal int StartChargeContact(FlexibleMarch enemy,int tick,Vec2 velocity,double chance,Span<double> weights)
    {
        UpdateStrength();
        enemy.UpdateStrength();
        runIn=null;
        if (chance<=0 || Count==0 || velocity.LengthSquared<.01) return 0;
        var axis=velocity.Normalized;
        var run=new ChargeRun(enemy.Id,tick,axis,velocity.Length*Rules.Dt,chance,soldiers[^1].Identity+1);
        runIn=run;
        // Project once along the incoming heading. A rider cannot steer
        // around an obstacle or turn towards a new victim for an impact.
        double reach=Reach(true,enemy.Mounted);
        double lane=LaneHalfWidth(enemy);
        double budget=HasCrossing || enemy.HasCrossing ? 0 : Math.Min(36,run.Stride*(run.Until-tick));
        foreach (var horse in soldiers)
        {
            if ((horse.Position-horse.SharedStart).Dot(axis)<.01) continue;
            double first=double.PositiveInfinity;
            foreach (var foe in enemy.Fighters)
            {
                var offset=foe.Position-horse.Position;
                double along=offset.Dot(axis);
                if (along<=0 || along>=first || along>budget+reach ||
                    Math.Abs(Vec2.Cross(axis,offset))>lane) continue;
                first=along;
            }
            if (!double.IsFinite(first)) continue;
            // Do not advance to the next rank when the initial file moves.
            run.Remaining[horse.Identity]=Math.Max(.01,Math.Min(budget,first-GapTo(enemy)));
        }
        return ResolveRiderHits(enemy,tick,weights);
    }

    // Resolve leaders first so a trailing horse can spend the space actually
    // vacated this tick. Never reorder identities or combat rolls. Rebuild
    // after a casualty, otherwise keep the original file order.
    private Soldier[] MovementOrder()
    {
        if (runIn is not { } run || assaultEnemy==null) return soldiers;
        if (run.Files?.Length==soldiers.Length) return run.Files;
        run.Files=soldiers.ToArray();
        Array.Sort(run.Files,(a,b)=>
        {
            int ahead=b.SharedStart.Dot(run.Axis).CompareTo(a.SharedStart.Dot(run.Axis));
            return ahead!=0 ? ahead : a.Identity.CompareTo(b.Identity);
        });
        return run.Files;
    }

    // Before the ordinary walk/turn steering. No charge path replans.
    private bool FinishRun(Soldier horse,FlexibleMarch enemy)
    {
        var run=runIn!;
        ref double left=ref run.Remaining[horse.Identity];
        double stride=Math.Min(left,run.Stride);
        for (int attempt=0;attempt<3;attempt++,stride*=.5)
        {
            var step=run.Axis*stride;
            if (!TryAssaultStep(horse,step,enemy)) continue;
            left=left<=stride ? -1 : left-stride;
            TurnSoldier(horse,Math.Atan2(run.Axis.Y,run.Axis.X),.11);
            horse.RecoverMeleeFacing=true;
            return true;
        }
        left=0;
        return false;
    }

    internal int ResolveRiderHits(FlexibleMarch enemy,int tick,Span<double> weights)
    {
        var run=runIn!;
        run.LastTick=tick;
        double reach=Reach(true,enemy.Mounted);
        double lane=LaneHalfWidth(enemy);
        enemy.IndexFront(tick);
        int killed=0;
        bool pending=false;
        foreach (var horse in soldiers)
        {
            ref double left=ref run.Remaining[horse.Identity];
            if (left==0) continue;
            var p=horse.Position;
            Soldier? victim=null;
            double first=double.PositiveInfinity;
            for (int x=(int)((p.X-reach)/MeleeCell);x<=(int)((p.X+reach)/MeleeCell);x++)
            for (int y=(int)((p.Y-reach)/MeleeCell);y<=(int)((p.Y+reach)/MeleeCell);y++)
            for (var foe=enemy.meleeGrid.GetValueOrDefault((x,y));foe!=null;foe=foe.NextMeleeNeighbor)
            {
                var delta=foe.Position-p;
                double along=delta.Dot(run.Axis);
                double lateral=Vec2.Cross(run.Axis,delta);
                if (along<=0 || delta.LengthSquared>reach*reach || Math.Abs(lateral)>lane ||
                    !Clear(p,foe.Position)) continue;
                // First intersection of the incoming file with the combined
                // body radius. A direct hit beats a graze on the same rank.
                double entry=along-Math.Sqrt(Math.Max(0,lane*lane-lateral*lateral));
                if (entry>first || entry==first && victim!=null && victim.Identity<foe.Identity) continue;
                first=entry;
                victim=foe;
            }
            if (victim==null)
            {
                if (left<0) left=0;
                pending|=left>0;
                continue;
            }
            // Even a miss or a simultaneous hit on a fallen opponent spends
            // this horse's one chance. Never transfer it to someone behind.
            left=0;
            if (victim.Id<0) continue;
            double roll=battle!.Random.NextDouble();
            horse.LastAttack=new(tick,"Charge impact",enemy.Id,victim.Identity,0,
                run.Chance,roll,roll<run.Chance ? "Kill" : "Miss",false);
            if (roll>=run.Chance) continue;
            weights[victim.Company]++;
            victim.Id=-1;
            killed++;
        }
        if (!pending) runIn=null;
        if (killed>0)
        {
            enemy.CompactLosses(killed);
            if (enemy.Count>0) enemy.UpdateSharedExtent();
        }
        return killed;
    }
}
