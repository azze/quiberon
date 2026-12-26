namespace Quiberon.Simulation;

internal sealed partial class FlexibleMarch
{
    internal const int MaxAttackers = 3;
    internal bool AttackingAt(int index,int tick) => soldiers[index].ExchangeTick==tick;
    // Shared by all enemy regiments. Claim in stable order each tick, keeping
    // at least the movement controller's friendly spacing between attackers.
    internal struct AttackSlots
    {
        private int tick, count;
        private Vec2 first, second;
        private double firstPitch, secondPitch;

        public readonly int CountAt(int now) => now==tick ? count : 0;

        public readonly int Available(Vec2 p, int now, double pitch=.59)
        {
            if (tick != now || count == 0) return 1;
            if (count >= MaxAttackers || TooClose(p-first,pitch+firstPitch) ||
                count == 2 && TooClose(p-second,pitch+secondPitch)) return 0;
            static bool TooClose(Vec2 d,double combined) => d.LengthSquared < combined*combined*.25;
            return count+1;
        }

        public int Claim(Vec2 p, int now, double pitch=.59)
        {
            int rank = Available(p, now, pitch);
            if (rank == 0) return 0;
            if (rank == 1) { first = p; firstPitch = pitch; }
            if (rank == 2) { second = p; secondPitch = pitch; }
            tick = now;
            count = rank;
            return rank;
        }
    }

    // Prefer an unopposed enemy, then the movement target and nearest file.
    private Soldier? OpenTarget(Soldier source, int now)
    {
        var p = source.Position;
        double best = double.PositiveInfinity;
        Soldier? found = null;
        double reach = Reach(source.Rider,Mounted);
        double margin = reach + .15;
        for (int x=(int)((p.X-margin)/MeleeCell); x<=(int)((p.X+margin)/MeleeCell); x++)
        for (int y=(int)((p.Y-margin)/MeleeCell); y<=(int)((p.Y+margin)/MeleeCell); y++)
        for (var s=meleeGrid.GetValueOrDefault((x,y)); s!=null; s=s.NextMeleeNeighbor)
        {
            double distance = (s.Position-p).LengthSquared;
            if (distance > reach*reach) continue;
            int rank = s.Incoming.Available(p,now,source.Spacing);
            if (rank == 0) continue;
            double score = rank*4 + (source.MeleeOpponent==s ? -1 : distance);
            if (score>best || score==best && found!=null && s.Identity>=found.Identity ||
                terrain.Environment.HasMovementObstacles && !Clear(p,s.Position)) continue;
            found=s;
            best=score;
        }
        return found;
    }

    private bool InReach(Soldier a, Soldier b)
    {
        double reach=Reach(a.Rider,b.Rider);
        return (a.Position-b.Position).LengthSquared <= reach*reach &&
            (!terrain.Environment.HasMovementObstacles || Clear(a.Position,b.Position));
    }

    private void MarkContact(Soldier s, int tick)
    {
        // Keep the original clock across replacement opponents and brief
        // gaps between steps, including contact on another regiment front.
        if (tick-s.LastFightContact > 15)
        {
            s.FightStarted = tick;
            s.OpeningFacing = unit.Companies?[s.Company].Facing ?? unit.Facing;
        }
        s.LastFightContact = tick;
        unit.LastExchangePoint=s.Position;
        unit.LastExchangeTick=tick;
    }

    internal int LocalFighters(Vec2 point)
    {
        int count=0;
        foreach (var s in Fighters)
            if ((s.Position-point).LengthSquared<=100) count++;
        return count;
    }

    private int exchangeLosses;

    private void CompactExchangeLosses()
    {
        if (exchangeLosses == 0) return;
        CompactLosses(exchangeLosses);
        exchangeLosses=0;
        if (Count>0) UpdateSharedExtent();
    }

    // One rolling casualty ceiling shared by every regiment pursuing this target.
    private int pursuitWindowEnd, pursuitLosses;

    private bool AllowPursuitLoss(int tick)
    {
        if (tick>=pursuitWindowEnd)
        {
            pursuitWindowEnd=tick+Math.Max(1,(int)Math.Round(rules.PursuitInterval/Rules.Dt));
            pursuitLosses=0;
        }
        if (pursuitLosses>=(int)(unit.MaximumStrength*rules.PursuitMaxFraction)) return false;
        pursuitLosses++;
        return true;
    }

    internal sealed class ExchangeFront(FlexibleMarch left, FlexibleMarch right, bool pursuit=false)
    {
        private enum Role { Melee, Pursuer, Fugitive }
        private readonly Direction forward = new(left,right,pursuit ? Role.Pursuer : Role.Melee);
        private readonly Direction reverse = new(right,left,pursuit ? Role.Fugitive : Role.Melee);
        private int nextMatch, nextGroup;
        private bool committed;
        private const int RefreshTicks = 4;
        private const double FullFront = 120;

        private static bool InMelee(Regiment u) => u.NonCombatant || u.Effective &&
            (u.Archetype.Category!=UnitCategory.Cavalry || u.CavalryState==CavalryState.Melee);

        private static bool CanStrike(Regiment u) =>
            u.Order.Kind is not (OrderKind.Disengage or OrderKind.Withdraw) &&
            (u.Order.Kind!=OrderKind.Move || u.Navigation.CrossingId.Length>0);

        // Preserve existing pairings before filling vacancies, then resolve
        // all fronts against the same snapshot before removing any victims.
        internal static void ResolveAll(BattleSimulation battle,List<ExchangeFront> fronts)
        {
            foreach (var front in fronts) front.Retain(battle);
            foreach (var front in fronts) front.Match(battle);
            foreach (var front in fronts) front.Resolve(battle);
            foreach (var front in fronts) front.Apply(battle);
            foreach (var front in fronts) front.Compact();
        }

        private void Retain(BattleSimulation battle)
        {
            int tick = battle.Tick;
            // Foot pursuit keeps its timers. Mounted pursuit has a separate
            // contact front and casualty budget, using the same duel rules.
            committed = (pursuit || InMelee(left.unit) && InMelee(right.unit) ||
                left.PursuingOnFoot(right) || right.PursuingOnFoot(left)) &&
                left.unit.ChargeImpactTick!=tick && right.unit.ChargeImpactTick!=tick;
            // A movement order interrupts only that side's outgoing attacks.
            // Its opponent keeps the original timer while the pair stays in reach.
            forward.Retain(tick,committed);
            reverse.Retain(tick,committed);
            if (!committed) nextGroup=nextMatch=0;
        }

        private void Match(BattleSimulation battle)
        {
            if (!committed) return;
            int tick = battle.Tick;
            if (tick >= nextMatch)
            {
                int stagger=nextMatch==0 ? left.Id/2 % RefreshTicks : 0;
                nextMatch=tick+RefreshTicks-stagger;
                forward.Fill(battle);
                reverse.Fill(battle);
            }
            int fighters=forward.Count+reverse.Count;
            if (fighters==0) nextGroup=0;
            else if (nextGroup==0) nextGroup=tick+20;
            if (!pursuit) battle.Metrics.MeleeFighterTicks+=fighters;
        }

        private void Resolve(BattleSimulation battle)
        {
            if (forward.Count+reverse.Count==0) return;
            bool grouped=battle.Rules.InfantryMelee!=InfantryMeleeMode.Exchanges;
            int due=grouped ? nextGroup : 0;
            forward.Resolve(battle,reverse,true,due);
            reverse.Resolve(battle,forward,false,due);
            if (grouped && battle.Tick>=nextGroup) nextGroup=battle.Tick+20;
        }

        private void Apply(BattleSimulation battle)
        {
            forward.Apply(battle);
            reverse.Apply(battle);
        }

        private void Compact()
        {
            left.CompactExchangeLosses();
            right.CompactExchangeLosses();
        }

        // Every fighter has one outgoing attack. Receiving an attack neither
        // consumes that attack nor grants a free counter against each opponent.
        private sealed class Direction(FlexibleMarch side, FlexibleMarch enemy, Role role)
        {
            private readonly record struct Strike(Soldier Attacker, Soldier Target);
            private readonly List<Strike> strikes = new();
            private readonly double[] weights = new double[CompanyCount];
            private readonly List<Soldier> casualties = new();
            private double shock;
            private bool enabled;
            public int Count => strikes.Count;

            private int Reserve(Soldier a, Soldier b, int tick)
            {
                int rank=b.Incoming.Claim(a.Position,tick,a.Spacing);
                if (rank==0) return 0;
                a.ExchangeTick=tick;
                a.ExchangeRegiment=enemy.Id;
                a.ExchangeIdentity=b.Identity;
                a.ExchangeRank=rank;
                if (side.DefendingAgainst(enemy))
                {
                    a.MeleeOpponent=b;
                    a.OpponentRegiment=enemy.Id;
                }
                side.MarkContact(a,tick);
                enemy.MarkContact(b,tick);
                return rank;
            }

            public void Retain(int tick, bool committed)
            {
                ready=0;
                enabled=committed && (role!=Role.Melee || CanStrike(side.unit));
                if (!enabled) { strikes.Clear(); return; }
                int kept=0;
                for (int i=0;i<strikes.Count;i++)
                {
                    var strike=strikes[i];
                    var a=strike.Attacker;
                    var b=strike.Target;
                    if (a.ExchangeTick==tick || !side.IsSurvivor(a) || !enemy.IsSurvivor(b) ||
                        !side.InReach(a,b)) continue;
                    int rank=Reserve(a,b,tick);
                    if (rank!=0) strikes[kept++]=strike;
                }
                strikes.RemoveRange(kept,strikes.Count-kept);
            }

            public void Fill(BattleSimulation battle)
            {
                if (!enabled || !battle.Combat.CanMelee(side.unit)) return;
                int tick=battle.Tick;
                enemy.IndexFront(tick);
                var bounds=enemy.NextStepBounds;
                double extra=Reach(side.Mounted,enemy.Mounted)-FightingReach;
                foreach (var a in side.Fighters)
                {
                    if (a.ExchangeTick==tick || side.RunningIn(a) || a.Position.X<bounds.MinX-extra || a.Position.X>bounds.MaxX+extra ||
                        a.Position.Y<bounds.MinY-extra || a.Position.Y>bounds.MaxY+extra) continue;
                    if (enemy.OpenTarget(a,tick) is not { } b) continue;
                    if (Reserve(a,b,tick)==0) continue;
                    a.ExchangeDue=-1;
                    strikes.Add(new(a,b));
                }
            }

            // Profile values are shared by all files of a company fighting
            // this enemy. They expire each tick, including after a rout.
            private readonly DuelSkill[] profiles=new DuelSkill[CompanyCount];
            private int ready;
            private DuelSkill Skill(BattleSimulation battle,Soldier s,Soldier opponent)
            {
                int bit=1<<s.Company;
                if ((ready&bit)==0)
                {
                    profiles[s.Company]=DuelRules.Profile(battle,side.unit,enemy.unit,s.Company);
                    ready|=bit;
                }
                double angle=Vec2.AngleTo(s.Position,opponent.Position);
                double position=side.unit.SquareIntact ? 0 : DuelRules.Position(
                    Math.Abs(Vec2.AngleDelta(s.OpeningFacing,angle)),
                    Math.Abs(Vec2.AngleDelta(s.Facing,angle)),battle.Tick-s.FightStarted);
                return profiles[s.Company] with {
                    Position=position, Outnumbered=DuelRules.Outnumbered(s.Incoming.CountAt(battle.Tick))
                };
            }

            public void Resolve(BattleSimulation battle,Direction other,bool first,int groupDue)
            {
                bool grouped=groupDue>0;
                Span<double> rolls=stackalloc double[CompanyCount*CompanyCount];
                if (grouped) rolls.Fill(-1);
                int tick=battle.Tick;
                foreach (var strike in strikes)
                {
                    var a=strike.Attacker;
                    var b=strike.Target;
                    bool mutual=b.ExchangeTick==tick && b.ExchangeRegiment==side.Id && b.ExchangeIdentity==a.Identity;
                    // The forward pass owns reciprocal pairs. Every other
                    // attacker keeps a separate, one-sided opportunity.
                    if (mutual && !first) continue;
                    if (grouped) a.ExchangeDue=groupDue;
                    else if (a.ExchangeDue<0)
                        a.ExchangeDue=mutual && b.ExchangeDue>=0 ? b.ExchangeDue : Next(battle);
                    if (mutual) b.ExchangeDue=a.ExchangeDue;
                    var odds=DuelRules.Compare(battle.Rules,Skill(battle,a,b),other.Skill(battle,b,a),mutual);
                    a.ExchangeOdds=odds;
                    if (mutual) b.ExchangeOdds=odds.Reverse();
                    if (tick<a.ExchangeDue) continue;

                    double roll;
                    if (grouped)
                    {
                        int segment=a.Company*CompanyCount+b.Company;
                        roll=rolls[segment]<0 ? battle.Random.NextDouble() : rolls[segment];
                        double remainder=roll-odds.Chance-odds.CounterChance;
                        rolls[segment]=remainder<0 ? remainder+1 : remainder;
                        a.ExchangeDue=tick+20;
                    }
                    else
                    {
                        roll=battle.Random.NextDouble();
                        a.ExchangeDue=Next(battle);
                    }

                    // Disjoint intervals on ONE draw. If the victim has
                    // already fallen there is no replacement or second roll.
                    Record(battle,a,b,odds,roll,0,grouped);
                    if (mutual)
                    {
                        b.ExchangeDue=a.ExchangeDue;
                        other.Record(battle,b,a,odds.Reverse(),roll,odds.Chance,grouped);
                    }
                }
            }

            private static int Next(BattleSimulation battle) =>
                battle.Tick+DuelRules.Interval(battle.Random.NextDouble());

            private void Record(BattleSimulation battle,Soldier a,Soldier b,DuelOdds odds,
                double roll,double start,bool grouped)
            {
                int tick=battle.Tick;
                var u=side.unit;
                battle.Metrics.ObserveStrike?.Invoke(u.Id,odds);
                bool hit=roll>=start && roll<start+odds.Chance;
                bool killed=hit && b.CasualtyTick!=tick && (role!=Role.Pursuer || enemy.AllowPursuitLoss(tick));
                string kind=role switch { Role.Pursuer=>"Pursuit", Role.Fugitive=>"Resistance", _=>"Melee" };
                string outcome=killed ? "Kill" : !hit ? "Miss" :
                    b.CasualtyTick==tick ? "Already killed" : "Pursuit limit";
                a.LastAttack=new(tick,kind,enemy.Id,b.Identity,a.ExchangeRank,odds.Chance,roll,outcome,grouped,odds,start);
                if (killed)
                {
                    b.CasualtyTick=tick;
                    casualties.Add(b);
                }
                double pressure;
                if (role==Role.Melee)
                {
                    // Shock affects morale only, never the probability of a kill.
                    double state=battle.Rules.MoraleEnabled ? MoraleSystem.MeleeEffectiveness(u,battle.Rules) : 1;
                    double forest=battle.Rules.SpecialistsEnabled ?
                        1+(u.Archetype.ForestMeleeShock-1)*SpecialistSystem.WoodlandSkill(u.ForestCover) : 1;
                    pressure=u.Archetype.MeleeShock*state*forest*(1-.3*odds.Opponent.Position)/FullFront;
                    battle.Metrics.MeleeExchanges++;
                    if (a.ExchangeRank==2) battle.Metrics.SecondaryAttacks++;
                    if (a.ExchangeRank==3) battle.Metrics.ThirdAttacks++;
                }
                else
                {
                    pressure=(role==Role.Pursuer ? .8 : battle.Rules.RoutingMeleeFactor*.5)/u.MaximumStrength;
                    battle.Metrics.PursuitExchanges++;
                }
                shock+=pressure;
                weights[b.Company]+=pressure+(killed ? 1 : 0);
            }

            public void Apply(BattleSimulation battle)
            {
                int count=casualties.Count;
                if (count==0 && shock==0) return;
                foreach (var soldier in casualties) soldier.Id=-1;
                enemy.exchangeLosses+=count;
                string reason="melee";
                if (role==Role.Pursuer)
                {
                    reason="cavalry pursuit";
                    battle.Metrics.PursuitCasualties+=count;
                    if (count>0) battle.Emit("pursuit_casualties",side.unit,enemy.unit,casualties[0].Position,3,count,
                        $"{side.unit.Name} inflicted {count} pursuit losses");
                }
                else if (role==Role.Fugitive)
                {
                    reason="pursuit resistance";
                    battle.Metrics.PursuitLosses+=count;
                }
                else battle.Metrics.ExchangeLosses+=count;
                battle.Combat.Damage(enemy.unit,count,side.unit,shock,reason,companyWeights:weights);
                Array.Clear(weights);
                casualties.Clear();
                shock=0;
            }
        }
    }
}
