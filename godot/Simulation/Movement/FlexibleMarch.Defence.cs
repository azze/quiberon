namespace Quiberon.Simulation;

internal sealed partial class FlexibleMarch
{
    // Local counter-movement only. The battalion order and the posts to which
    // survivors return never move with the edge of the fight.
    // Contain the head of a column without chasing down the length of its files.
    private static double PostLimit(FlexibleMarch enemy) => enemy.FeedingColumn ? 5.5 : 15;
    private const double DefenceStride = .12;

    private bool DefendingAgainst(FlexibleMarch enemy) =>
        !unit.CompanySquare && !FeedingColumn && !Marching &&
        unit.Order.Kind is OrderKind.Hold or OrderKind.Defend && !HasCrossing && !enemy.HasCrossing &&
        enemy.unit.Effective && enemy.unit.Order.Kind is OrderKind.Charge or OrderKind.Attack;

    private void DefendBreach(FlexibleMarch enemy, int tick, int mask)
    {
        if (battle?.Units.Count>2) sharedSpace?.Rebuild(battle.Units,this);
        foreach (var s in soldiers)
        {
            if (s.LastFightStep==tick || mask>=0 && unit.CompanyFronts && (mask & (1<<s.Company))==0) continue;
            bool same=s.OpponentRegiment==enemy.Id;
            bool fighting=tick>0 && s.ExchangeTick==tick-1;
            if (!same && fighting) continue;
            if (GuardOpening(s,enemy,tick)) continue;
            var target=same ? s.MeleeOpponent : null;
            bool lost=target!=null && (!enemy.IsSurvivor(target) ||
                terrain.Environment.HasMovementObstacles && !Clear(s.Position,target.Position));
            if (!same || lost || tick>=s.NextSearch || fighting ||
                target!=null && target.Incoming.Available(target.Position+s.DefenceOffset,tick-1,s.Spacing)==0)
            {
                // Keep a live strike. Otherwise, first look for someone we
                // could fight right here before moving around another file.
                if (lost || target==null || !fighting || !InReach(s,target))
                {
                    fighting=false;
                    target=enemy.OpenTarget(s,tick-1);
                }
                s.DefenceOffset=Vec2.Zero;
                target??=FindOpening(s,enemy,tick,5);
                target??=FindOpening(s,enemy,tick,WideSearch);
                s.NextSearch=tick+7+s.Identity%5;
                s.MeleeOpponent=target;
                s.OpponentRegiment=enemy.Id;
            }
            if (target==null)
            {
                // A genuinely full front can wait. Walking home between
                // searches would repeatedly undo the approach.
                if (s.LastFightStep==tick-1 && enemy.NearestFighter(s.Position,4.5) is { } nearby &&
                    Clear(s.Position,nearby.Position)) FaceFighter(s,nearby,tick);
                continue;
            }

            FaceFighter(s,target,tick);
            if (InReach(s,target) && (fighting || target.Incoming.Available(s.Position,tick-1,s.Spacing)>0))
            {
                s.DefenceSide=0;
                var forward=target.Position-s.Position;
                double gap=forward.Length;
                double stop=Mounted || enemy.Mounted ? Reach(Mounted,enemy.Mounted)-.45 : 1.22;
                if (gap>stop) TryDefenceStep(s,enemy,forward*(Math.Min(DefenceStride,gap-stop)/gap));
                continue;
            }
            var goal=target.Position+s.DefenceOffset;
            var delta=goal-s.Position;
            if (delta.LengthSquared<.001) continue;
            var step=delta.Normalized*Math.Min(DefenceStride,delta.Length);
            if (TryDefenceStep(s,enemy,step)) continue;

            // Keep the same shoulder while sliding past an occupied file.
            var side=new Vec2(-step.Y,step.X);
            if (s.DefenceSide==0)
            {
                var blocker=NearestFighter(s.Position+step,s.Spacing,s);
                s.DefenceSide=blocker!=null && (blocker.Position-s.Position).Dot(side)>0 ? -1 : 1;
            }
            side*=s.DefenceSide;
            if (TryDefenceStep(s,enemy,step*.6+side*.8) || TryDefenceStep(s,enemy,side) ||
                TryDefenceStep(s,enemy,step*.6-side*.8) || TryDefenceStep(s,enemy,side*(-1))) continue;
            s.BlockedFightTick=tick;
            s.NextSearch=Math.Min(s.NextSearch,tick+4);
        }
    }

    private static void FaceFighter(Soldier s,Soldier target,int tick)
    {
        s.LastFightStep=tick;
        s.AtMeleeFront=s.RecoverMeleeFacing=true;
        TurnSoldier(s,Vec2.AngleTo(s.Position,target.Position),s.Rider ? .11 : .22);
    }

    // Only need the first blocker, even in a dense file. Entries in the
    // contact grid may have moved by one step since indexing.
    private bool Occupied(Vec2 p,double radius,Soldier? except=null)
    {
        double margin=radius+DefenceStride;
        for (int x=(int)((p.X-margin)/MeleeCell);x<=(int)((p.X+margin)/MeleeCell);x++)
        for (int y=(int)((p.Y-margin)/MeleeCell);y<=(int)((p.Y+margin)/MeleeCell);y++)
        for (var s=meleeGrid.GetValueOrDefault((x,y));s!=null;s=s.NextMeleeNeighbor)
            if (s!=except && (s.Position-p).LengthSquared<=radius*radius) return true;
        return false;
    }

    private bool TryDefenceStep(Soldier s, FlexibleMarch enemy, Vec2 step)
    {
        if (Mounted && Vec2.Direction(s.Facing).Dot(step)<step.Length*.7) return false;
        var next=s.Position+step;
        double limit=PostLimit(enemy);
        if ((next-s.Rest).LengthSquared>limit*limit || !Inside(next) ||
            Occupied(next,s.Spacing,s) || enemy.Occupied(next,GapTo(enemy)) ||
            // Return-to-post uses a straight step. Keep that route open as
            // well, so wrapping around men cannot strand a file behind a wall.
            terrain.Environment.HasMovementObstacles &&
                (!DryStep(s.Position,next) || !Clear(s.Position,next) || !Clear(s.Rest,next)) ||
            battle?.Units.Count>2 && sharedSpace?.BlockerTangent(s.Position,next,enemy.Id)!=null) return false;
        s.Position=next;
        return true;
    }

    private Soldier? FindOpening(Soldier s, FlexibleMarch enemy,int tick,double radius)
    {
        double limit=PostLimit(enemy);
        double spacing=Mounted || enemy.Mounted ? Reach(Mounted,enemy.Mounted)-.3 : 1.4;
        var p=s.Position;
        double best=double.PositiveInfinity;
        Soldier? found=null;
        for (int x=(int)((p.X-radius)/MeleeCell);x<=(int)((p.X+radius)/MeleeCell);x++)
        for (int y=(int)((p.Y-radius)/MeleeCell);y<=(int)((p.Y+radius)/MeleeCell);y++)
        for (var t=enemy.meleeGrid.GetValueOrDefault((x,y));t!=null;t=t.NextMeleeNeighbor)
        {
            var delta=p-t.Position;
            double distance=delta.LengthSquared;
            if (distance>radius*radius || distance<.001) continue;
            int claims=t.ClaimTick==tick ? t.ClaimCount : 0;
            int occupied=t.Incoming.CountAt(tick-1);
            double cost=distance+claims*3+occupied*2;
            if (claims+occupied>=MaxAttackers || cost>=best ||
                (s.Rest-t.Position).LengthSquared>(limit+spacing)*(limit+spacing) ||
                terrain.Environment.HasMovementObstacles && !Clear(p,t.Position)) continue;
            var radial=delta.Normalized*spacing;
            var tangent=new Vec2(-radial.Y,radial.X);
            for (int k=0;k<5;k++)
            {
                var offset=k switch {
                    0=>radial, 1=>(radial+tangent)*.7071, 2=>(radial-tangent)*.7071,
                    3=>tangent, _=>tangent*(-1)
                };
                var goal=t.Position+offset;
                double score=cost+(goal-p).LengthSquared*.6;
                if (score>=best || t.Incoming.Available(goal,tick-1,s.Spacing)==0 || (goal-s.Rest).LengthSquared>limit*limit ||
                    !Inside(goal) || Occupied(goal,s.Spacing,s) || enemy.Occupied(goal,GapTo(enemy)) ||
                    terrain.Environment.HasMovementObstacles &&
                        (!Clear(p,goal) || !Clear(goal,t.Position) || !Clear(s.Rest,goal))) continue;
                best=score;
                found=t;
                s.DefenceOffset=offset;
                break;
            }
        }
        if (found!=null) Claim(s,found,tick);
        return found;
    }
}
