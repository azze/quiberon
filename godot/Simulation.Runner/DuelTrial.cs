using Quiberon.Simulation;

// Hold fire, a clear field, a single order. Exchange losses exclude the opening blow.
internal static class DuelTrial
{
    // Count resolved attacks through the first rout tick. Count each
    // participant in a mutual exchange once, as in MeleeExchanges.
    private sealed class Strikes
    {
        private int count,unanswered;
        private double chance,skill,cohesion,morale,fatigue,position,numbers;
        public void Add(DuelOdds odds)
        {
            count++;
            if (!odds.Mutual) unanswered++;
            chance+=odds.Chance;
            var s=odds.Self;
            skill+=s.Total;
            cohesion+=s.Cohesion;
            morale+=s.Morale;
            fatigue+=s.Fatigue;
            position+=s.Position;
            numbers+=s.Outnumbered;
        }
        public static string Columns(string side) =>
            $",{side}_strikes,{side}_one_way,{side}_chance_pct,{side}_skill,{side}_cohesion,{side}_morale,{side}_fatigue,{side}_position,{side}_outnumbered";
        public string Values()
        {
            if (count==0) return ",0,0,,,,,,,";
            return FormattableString.Invariant($",{count},{unanswered},{chance*100/count:F3},{skill/count:F3},{cohesion/count:F3},{morale/count:F3},{fatigue/count:F3},{position/count:F3},{numbers/count:F3}");
        }
    }

    internal static int Run(int seeds,bool breakdown)
    {
        if (seeds<1) throw new ArgumentOutOfRangeException(nameof(seeds));
        string extra=breakdown ? ",blue_start,red_start,failed_charges,impact_to_rout,blue_losses_to_rout,red_losses_to_rout"+Strikes.Columns("blue")+Strikes.Columns("red") : "";
        Console.WriteLine("attacker,defender,seed,contact_s,seconds,blue_losses,red_losses,impacts,attacks,exchange_losses,blue_rout_s,red_rout_s,result"+extra);
        foreach (var (attacker,defender) in new (string,string)[] {
            ("infantry","infantry"), ("prussian_grenadiers","infantry"),
            ("infantry","commonwealth_militia"), ("commonwealth_scythemen","infantry"),
            ("commonwealth_national_cavalry","hanover_rocket_artillery"),
            ("commonwealth_national_cavalry","infantry"), ("prussian_cuirassiers","infantry") })
        for (int seed=17;seed<17+seeds;seed++)
        {
            var s=CombatScenarios.Get($"line-test:{attacker}:0:100");
            s.Units[1]=s.Units[1] with {Archetype=defender};
            var b=(s with {Seed=seed}).Create();
            var a=b.Unit(0)!;
            var t=b.Unit(1)!;
            var blue=new Strikes();
            var red=new Strikes();
            var initial=(Blue:a.Strength,Red:t.Strength);
            if (breakdown) b.Metrics.ObserveStrike=(id,odds)=>(id==a.Id ? blue : red).Add(odds);
            int blueLoss=0,redLoss=0;
            long impacts=0;
            b.Issue(new(0,new(a.Archetype.Category==UnitCategory.Cavalry ? OrderKind.Attack : OrderKind.Charge,TargetId:1)));
            double? start=null;
            while(b.Time<120 && b.Result==null)
            {
                b.Step();
                if (b.Metrics.MeleeFighterTicks>0) start??=b.Time;
                if (b.Metrics.ObserveStrike!=null)
                {
                    blueLoss=a.MeleeLosses;
                    redLoss=t.MeleeLosses;
                    impacts=b.Metrics.ImpactCasualties;
                    if (a.FirstRoutTime!=null || t.FirstRoutTime!=null) b.Metrics.ObserveStrike=null;
                }
            }
            var m=b.Metrics;
            if (breakdown) extra=$",{initial.Blue},{initial.Red},{m.FailedCharges},{impacts},{blueLoss},{redLoss}"+blue.Values()+red.Values();
            Console.WriteLine(FormattableString.Invariant($"{attacker},{defender},{seed},{start:F1},{b.Time:F1},{a.MeleeLosses},{t.MeleeLosses},{m.ImpactCasualties},{m.MeleeExchanges},{m.ExchangeLosses},{a.FirstRoutTime:F1},{t.FirstRoutTime:F1},{b.Result?.Id??"timeout"}")+extra);
        }
        return 0;
    }

    // Reproduce the last rocket gunner's predicament without relying on a
    // particular outcome earlier in the old replay. No charge acceleration.
    internal static int Remnant(int seeds)
    {
        if (seeds<1) throw new ArgumentOutOfRangeException(nameof(seeds));
        Console.WriteLine("seed,first_contact_s,contact_to_result_s,result,impacts,attacks");
        for (int seed=17;seed<17+seeds;seed++)
        {
            var s=CombatScenarios.Get("line-test:commonwealth_national_cavalry:0:100");
            var b=(s with {Seed=seed,Units=[
                s.Units[0] with {Position=new(344,200),Cohesion=40,Fatigue=58,Morale=52,State=MoraleState.Shaken},
                s.Units[1] with {Archetype="hanover_rocket_artillery",Strength=1,Cohesion=88,Morale=65},
                s.Units[1] with {Id=2,Position=new(455,200)}
            ]}).Create();
            b.Issue(new(0,new(OrderKind.Attack,TargetId:1)));
            var target=b.Unit(1)!;
            double? first=null;
            while(b.Time<75 && b.Result==null && target.Active && target.State!=MoraleState.Routing)
            {
                b.Step();
                if (b.Metrics.MeleeFighterTicks>0) first??=b.Time;
            }
            string outcome=target.Strength==0 ? "killed" : target.State==MoraleState.Routing ? "routed" : "unresolved";
            Console.WriteLine(FormattableString.Invariant($"{seed},{first:F1},{b.Time-first:F1},{outcome},{b.Metrics.ChargeImpacts},{b.Metrics.MeleeExchanges}"));
        }
        return 0;
    }
}
