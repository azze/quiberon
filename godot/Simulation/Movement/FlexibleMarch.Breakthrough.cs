namespace Quiberon.Simulation;

internal sealed partial class FlexibleMarch
{
    // One front per committed assault. Fix the frame of reference on first
    // contact so turning to face a rider cannot itself count as penetration.
    private sealed class BreachFront(Vec2 centre, Vec2 forward, int capacity)
    {
        public readonly Vec2 Centre = centre, Forward = forward, Side = new(-forward.Y,forward.X);
        public readonly Passage[] Files = new Passage[capacity];
        public List<OpeningInLine> Previous = new(), Current = new();
        public readonly Dictionary<int, Response> Guards = new();
        public int Review, ReviewRear;
        public bool Reported;
    }

    private readonly record struct OpeningInLine(double Left, double Right);
    private readonly record struct Response(Vec2 Mouth, Soldier Attacker, int Until);
    private struct Passage
    {
        public Vec2 Exit, Offset;
        public int Until, Blocked, Retry;
        public bool Through;
    }

    internal bool PassedLineAt(int index) => Across(soldiers[index]);
    private bool Across(Soldier s) => assault?.Breach is { Reported:true } f && f.Files[s.Identity].Through;

    // Share the mounted perimeter search across everyone through this gap.
    // Wait for space on the far face instead of accepting a near-side target.
    private void AssignFarSide(FlexibleMarch enemy,BreachFront front,int tick)
    {
        bool review=tick>=front.ReviewRear;
        if (review) front.ReviewRear=tick+ReviewInterval;
        List<Opening>? points=null;
        foreach (var s in soldiers)
        {
            if (!front.Files[s.Identity].Through) continue;
            s.OpponentRegiment=enemy.Id;
            var old=s.MeleeOpponent;
            if (old!=null && !enemy.IsSurvivor(old)) s.MeleeOpponent=old=null;
            if (old!=null && s.ExchangeTick==tick-1 && InReach(s,old))
                Claim(s,old,tick);
            else if (enemy.OpenTarget(s,tick-1) is {} local)
                Claim(s,local,tick);
            else if (review)
            {
                if (points==null)
                {
                    points=approachOpenings??=new();
                    SamplePerimeter(enemy,tick,points,front);
                }
                MoveToOpening(s,enemy,tick,points,front);
            }
            else if (old!=null) Claim(s,old,tick);
        }
        points?.Clear();
    }

    private int reviewedImpact = -1;

    // Project both ranks across 128 m, wider than the largest line.
    // Occupied bins round outwards. An interior gap needs two shoulders.
    private const int BreachBins = 512;
    private const double BinWidth = .25;
    private const int ReviewInterval = 4;
    private const int PressureWindow = 150;

    private void ReviewBreakthrough(Assault plan, FlexibleMarch enemy, int tick)
    {
        if (!unit.CompanyLine || !enemy.unit.CompanyLine || enemy.Mounted ||
            unit.ChargeImpactTargetId!=enemy.Id || unit.ChargeImpactTick<0 ||
            unit.ChargeLastMomentum<.1 || unit.Cohesion<30 || unit.Fatigue>=85)
        {
            plan.Breach=null;
            return;
        }
        if (tick-unit.ChargeImpactTick>PressureWindow) return;
        if (plan.Breach==null)
        {
            // Recontact or a repeated order cannot restart a spent charge.
            if (reviewedImpact==unit.ChargeImpactTick) return;
            reviewedImpact=unit.ChargeImpactTick;
            // End-on attacks should wrap the flank rather than going down
            // the entire length of a line.
            double direction=plan.Normal.Dot(unit.Rect.Forward);
            if (Math.Abs(direction)<.65) return;
            plan.Breach=new(enemy.unit.Position,plan.Normal*Math.Sign(direction),unit.MaximumStrength);
        }
        var front=plan.Breach;
        if (tick<front.Review) return;
        if (tick!=front.Review) front.Previous.Clear();
        front.Review=tick+ReviewInterval;

        Span<int> bins=stackalloc int[BreachBins];
        bins.Fill(-1);
        foreach (var foe in enemy.soldiers)
        {
            var offset=foe.Position-front.Centre;
            int bin=(int)Math.Floor(offset.Dot(front.Side)/BinWidth)+BreachBins/2;
            if ((uint)bin<BreachBins) bins[bin]=foe.Id;
        }
        front.Current.Clear();
        int last=-1;
        double gap=GapTo(enemy);
        for (int i=0;i<bins.Length;i++)
        {
            if (bins[i]<0) continue;
            int left=last;
            last=i;
            if (left<0 || (i-left-1)*BinWidth<2*gap) continue;
            var a=enemy.soldiers[bins[left]];
            var b=enemy.soldiers[bins[i]];
            double depthA=(a.Position-front.Centre).Dot(front.Forward);
            double depthB=(b.Position-front.Centre).Dot(front.Forward);
            if (Math.Abs(depthA)>4 || Math.Abs(depthB)>4 || Math.Abs(depthA-depthB)>3) continue;

            // An orderly shoulder can contest more of the entrance.
            var ranks=enemy.unit.Companies!;
            bool steady=enemy.unit.State==MoraleState.Steady &&
                Math.Min(ranks[a.Company].Cohesion,ranks[b.Company].Cohesion)>=70;
            double clearance=gap+(steady ? .4 : .05);
            var opening=new OpeningInLine((left+1-BreachBins/2)*BinWidth+clearance,
                (i-BreachBins/2)*BinWidth-clearance);
            if (opening.Right<opening.Left) continue;
            front.Current.Add(opening);
            foreach (var old in front.Previous)
            {
                double lo=Math.Max(old.Left,opening.Left), hi=Math.Min(old.Right,opening.Right);
                if (lo>hi) continue;
                // Keep the commitment short. Files that emerge turn back
                // into the fight, using the normal exposure and strike rules.
                double depth=Math.Max(0,Math.Max(depthA,depthB))+Formations.InfantryRankSpacing+gap+1;
                double pitch=Mounted ? 1.8 : 1.15;
                int lanes=Math.Min(4,1+(int)((hi-lo)/pitch));
                for (int lane=0;lane<lanes;lane++)
                {
                    double across=(lo+hi)*.5+(lane-(lanes-1)*.5)*pitch;
                    var mouth=front.Centre+front.Side*across;
                    double near=Math.Min(0,Math.Min(depthA,depthB));
                    if (CommitFile(front,mouth,near,depth,tick) is not { } attacker) continue;
                    // The soldiers bordering the hole can contest it from
                    // their own posts, subject to normal defence movement.
                    if (lane==0) front.Guards[a.Identity]=new(mouth,attacker,tick+25);
                    if (lane==lanes-1) front.Guards[b.Identity]=new(mouth,attacker,tick+25);
                }
                break;
            }
        }
        (front.Previous,front.Current)=(front.Current,front.Previous);
    }

    private Soldier? CommitFile(BreachFront front,Vec2 mouth,double near,double depth,int tick)
    {
        var exit=mouth+front.Forward*depth;
        if (!Inside(exit)) return null;
        Soldier? best=null;
        double cost=double.PositiveInfinity;
        int pressure=0;
        foreach (var s in soldiers)
        {
            var offset=s.Position-mouth;
            double along=offset.Dot(front.Forward), lateral=Math.Abs(offset.Dot(front.Side));
            if (along<near-7 || along>=near || lateral>4) continue;
            pressure++;
            ref var file=ref front.Files[s.Identity];
            if (file.Until>tick)
            {
                if (Math.Abs((file.Exit-mouth).Dot(front.Side))<s.Spacing) return null;
                continue;
            }
            if (file.Through || file.Retry>tick || RunningIn(s) || OnWing(s) || lateral>1.8 ||
                unit.Companies![s.Company].Cohesion<30 || Vec2.Direction(s.Facing).Dot(front.Forward)<.3) continue;
            double score=offset.LengthSquared+5*lateral*lateral;
            if (score>=cost || terrain.Environment.HasMovementObstacles &&
                (!DryStep(s.Position,exit) || !Clear(s.Position,exit))) continue;
            best=s;
            cost=score;
        }
        if (best==null || pressure<2) return null;
        front.Files[best.Identity]=new() { Exit=exit, Until=tick+60 };
        battle!.Metrics.PassageAttempts++;
        return best;
    }

    // Called in the defender's normal movement slot. A free guard tries
    // to seal the gap. A hard-pressed, disordered guard can give ground.
    private bool GuardOpening(Soldier s,FlexibleMarch enemy,int tick)
    {
        if (enemy.assaultEnemy!=this || enemy.assault?.Breach is not { } front ||
            !front.Guards.TryGetValue(s.Identity,out var guard) || guard.Until<=tick ||
            !enemy.IsSurvivor(guard.Attacker)) return false;
        var file=front.Files[guard.Attacker.Identity];
        if (!file.Through && file.Until<=tick) return false;
        var delta=guard.Mouth-s.Position;
        if (delta.LengthSquared>36) return false;
        bool pressed=(unit.State==MoraleState.Wavering || unit.Companies![s.Company].Cohesion<45)
            && s.Incoming.CountAt(tick-1)>=2;
        if (pressed)
        {
            if (guard.Until-tick<=18) return false;
            delta=front.Forward;
        }
        else if (s.ExchangeTick==tick-1 || delta.LengthSquared<.04 ||
            enemy.NearestFighter(s.Position,Reach(false,enemy.Mounted))!=null) return false;
        if (!TryDefenceStep(s,enemy,delta.Normalized*DefenceStride)) return false;
        FaceFighter(s,guard.Attacker,tick);
        return true;
    }

    private bool StepThrough(Soldier s,FlexibleMarch enemy,BreachFront front,double stride)
    {
        ref var pass=ref front.Files[s.Identity];
        if (pass.Until<=battle!.Tick) return false;
        var delta=pass.Exit-s.Position;
        double distance=delta.Length;
        TurnSoldier(s,Math.Atan2(delta.Y,delta.X),Mounted ? .11 : .22);
        s.RecoverMeleeFacing=true;
        var direction=Mounted ? Vec2.Direction(s.Facing) : delta.Normalized;
        double length=Math.Min(distance,Math.Min(stride,Mounted ? MountedMeleeStep : .18));
        if (direction.Dot(delta)<distance*.7 || length<.001 ||
            !TryAssaultStep(s,direction*length,enemy))
        {
            // A defender closing the lane wins the space. Don't push a
            // model through him or keep a blocked file waiting indefinitely.
            if (++pass.Blocked>=4)
            {
                pass.Until=0;
                pass.Retry=battle.Tick+20;
            }
            return true;
        }
        pass.Blocked=0;
        if ((pass.Exit-s.Position).Dot(front.Forward)>.05) return true;
        pass.Through=true;
        s.MeleeOpponent=null;
        s.RideOffset=Vec2.Zero;
        pass.Until=0;
        battle.Metrics.FilesThrough++;
        if (!front.Reported)
        {
            front.Reported=true;
            battle.Metrics.LinesPierced++;
            unit.ChargeResult="line pierced";
            battle.Emit("line_pierced",unit,enemy.unit,s.Position,2,0,
                $"{unit.Name} through the ranks of {enemy.unit.Name}");
        }
        return true;
    }
}
