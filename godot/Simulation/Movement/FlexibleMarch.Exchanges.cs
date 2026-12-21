namespace Quiberon.Simulation;

internal sealed partial class FlexibleMarch
{
    internal const int MaxAttackers = 3;
    internal bool AttackingAt(int index,int tick) => soldiers[index].ExchangeTick==tick;
    internal static double AttackWeight(int rank) => rank switch { 1=>1, 2=>.7, 3=>.4, _=>0 };

    // The opening surprise decays over three seconds. A real flank or rear
    // attack remains dangerous at any time, without stacking both bonuses.
    internal static double Exposure(double openingAngle, double currentAngle, int elapsedTicks)
    {
        double remaining = Math.Clamp(1 - elapsedTicks * Rules.Dt / 3, 0, 1);
        double surprise = (CombatSystem.FlankFactor(openingAngle) - 1) * remaining;
        return Math.Max(1 + surprise, CombatSystem.FlankFactor(currentAngle));
    }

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
        private const double PerFighter = 2.75;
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
            // CavalrySystem validates pursuit orders and routing state before admission.
            committed = (pursuit || InMelee(left.unit) && InMelee(right.unit)) &&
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
            if (grouped && battle.Tick<nextGroup) return;
            if (grouped) nextGroup=battle.Tick+20;
            forward.Resolve(battle,grouped);
            reverse.Resolve(battle,grouped);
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
            private readonly record struct Strike(Soldier Attacker, Soldier Target, int Due, int Rank);
            private readonly List<Strike> strikes = new();
            private readonly double[] weights = new double[CompanyCount];
            private readonly List<Soldier> casualties = new();
            private double shock;
            private bool enabled;
            public int Count => strikes.Count;

            private static int Next(BattleSimulation battle) =>
                battle.Tick + 10 + (int)(battle.Random.NextDouble()*21);

            private int Reserve(Soldier a, Soldier b, int tick)
            {
                int rank=b.Incoming.Claim(a.Position,tick,a.Spacing);
                if (rank==0) return 0;
                a.ExchangeTick=tick;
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
                    if (rank!=0) strikes[kept++]=strike with { Rank=rank };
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
                    int rank=Reserve(a,b,tick);
                    int due=battle.Rules.InfantryMelee==InfantryMeleeMode.Exchanges ? Next(battle) : 0;
                    strikes.Add(new(a,b,due,rank));
                }
            }

            public void Resolve(BattleSimulation battle, bool grouped)
            {
                Span<double> rolls=stackalloc double[CompanyCount*CompanyCount];
                if (grouped) rolls.Fill(-1);
                int tick=battle.Tick;
                var u=side.unit;
                var target=enemy.unit;
                double tired=1-.30*Math.Clamp(u.Fatigue/100,0,1);
                double pursuitChance=role switch
                {
                    Role.Pursuer=>battle.Rules.PursuitDamage*CavalrySystem.PursuitPower(u),
                    Role.Fugitive=>battle.Rules.PursuitResistance*battle.Rules.RoutingMeleeFactor*(.3+u.Cohesion/100),
                    _=>0
                };
                for (int i=0;i<strikes.Count;i++)
                {
                    var strike=strikes[i];
                    if (!grouped && tick<strike.Due) continue;
                    var a=strike.Attacker;
                    var b=strike.Target;
                    double weight=AttackWeight(strike.Rank);
                    double chance,pressure;
                    if (role==Role.Melee)
                    {
                        double bearing=Vec2.AngleTo(b.Position,a.Position);
                        double flank=target.SquareIntact ? 1 : Exposure(
                            Math.Abs(Vec2.AngleDelta(b.OpeningFacing,bearing)),
                            Math.Abs(Vec2.AngleDelta(b.Facing,bearing)),tick-b.FightStarted);
                        var hit=battle.Combat.MeleeWithExposure(u,target,1<<a.Company,flank);
                        chance=weight*Math.Min(.40,hit.Power/u.Strength*PerFighter*u.Archetype.MeleeDamage*tired);
                        pressure=weight*hit.Shock/FullFront;
                        battle.Metrics.MeleeExchanges++;
                        if (strike.Rank==2) battle.Metrics.SecondaryAttacks++;
                        if (strike.Rank==3) battle.Metrics.ThirdAttacks++;
                    }
                    else
                    {
                        chance=weight*pursuitChance;
                        pressure=weight*(role==Role.Pursuer ? .8 : battle.Rules.RoutingMeleeFactor*.5)/u.MaximumStrength;
                        battle.Metrics.PursuitExchanges++;
                    }
                    double roll;
                    if (grouped)
                    {
                        int segment=a.Company*CompanyCount+b.Company;
                        roll=rolls[segment]<0 ? battle.Random.NextDouble() : rolls[segment];
                        rolls[segment]=roll<chance ? roll-chance+1 : roll-chance;
                    }
                    else
                    {
                        roll=battle.Random.NextDouble();
                        strikes[i]=strike with { Due=Next(battle) };
                    }
                    // All strikes are simultaneous. Credit a fallen soldier
                    // only once even if two different regiments hit them.
                    bool killed=roll<chance && b.CasualtyTick!=tick &&
                        (role!=Role.Pursuer || enemy.AllowPursuitLoss(tick));
                    if (killed)
                    {
                        b.CasualtyTick=tick;
                        casualties.Add(b);
                    }
                    shock+=pressure;
                    weights[b.Company]+=pressure+(killed ? 1 : 0);
                }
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
