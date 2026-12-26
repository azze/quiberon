using System.Diagnostics;
using Quiberon.Simulation;

// Matched starting positions and seeds. Keep the extra contact scan out of timing runs.
internal static class MeleeTrial
{
    internal static int Run(string[] args)
    {
        if (args.ElementAtOrDefault(1)=="remnant") return DuelTrial.Remnant(args.Length>2 ? int.Parse(args[2]) : 30);
        if (args.ElementAtOrDefault(1)=="duels")
        {
            var count=args.Skip(2).FirstOrDefault(arg=>arg!="--breakdown");
            return DuelTrial.Run(count==null ? 10 : int.Parse(count),args.Contains("--breakdown"));
        }
        if (args.ElementAtOrDefault(1)=="foot-pursuit") return FootPursuit();
        if (args.ElementAtOrDefault(1)=="breaches") return Breaches(args.Length>2 ? int.Parse(args[2]) : 5, args.Length>3 ? int.Parse(args[3]) : 15);
        if (args.ElementAtOrDefault(1)=="breach-load") return BreachLoad();
        if (args.ElementAtOrDefault(1)=="rear") return Rear(args.Length>2 ? int.Parse(args[2]) : 3);
        if (args.ElementAtOrDefault(1)=="formations") return Formations(args.Length>2 ? int.Parse(args[2]) : 3);
        if (args.ElementAtOrDefault(1)=="benchmark") return Benchmark();
        if (args.ElementAtOrDefault(1)=="defence") return Defence();
        int seeds=args.Length>1 ? int.Parse(args[1]) : 30;
        int duration=args.Length>2 ? int.Parse(args[2]) : 120;
        bool swap=args.Contains("--swap");
        var angles=args.Skip(3).Where(x=>x!="--swap").Select(int.Parse).ToArray();
        if (angles.Length==0) angles=[0,45,75,90];
        if (seeds<1 || duration<1 || angles.Any(x=>x is < -180 or > 180))
            throw new ArgumentException("Expected --melee-trial [seed count] [seconds] [angles from -180 to 180] [--swap]");
        Console.WriteLine("angle,seed,mode,attacker_id,first_s,blue20,red20,blue_total,red_total,impact_losses,fighter_seconds,attacks,secondary,third,losses,blue_rout_s,red_rout_s,result");
        foreach (int angle in angles)
        for (int seed=17;seed<17+seeds;seed++)
        foreach (var mode in Enum.GetValues<InfantryMeleeMode>())
        {
            int blue=swap ? 1-seed%2 : seed%2, red=1-blue;
            var setup=CombatScenarios.Get($"line-test:infantry:{angle}:60");
            var scenario=setup with { Seed=seed, InfantryMelee=mode,
                Units=[setup.Units[0] with {Id=blue},setup.Units[1] with {Id=red}] };
            var b=scenario.Create();
            b.Issue(new(blue,new(OrderKind.Charge,TargetId:red)));
            var left=b.Unit(blue)!;
            var right=b.Unit(red)!;
            int first=-1, a20=-1, b20=-1;
            while (b.Tick<duration*10 && b.Result==null)
            {
                b.Step();
                if (first<0 && b.Combat.IsEngaged(left,right) &&
                    b.March(blue)!.StillFighting(b.March(red)!,b.Tick-1)) first=b.Tick;
                if (first>=0 && b.Tick-first==199) { a20=left.MeleeLosses; b20=right.MeleeLosses; }
            }
            var m=b.Metrics;
            Console.WriteLine(FormattableString.Invariant($"{angle},{seed},{mode},{blue},{first*.1:F1},{a20},{b20},{left.MeleeLosses},{right.MeleeLosses},{m.ImpactCasualties},{m.MeleeFighterTicks*.1:F1},{m.MeleeExchanges},{m.SecondaryAttacks},{m.ThirdAttacks},{m.ExchangeLosses},{left.FirstRoutTime:F1},{right.FirstRoutTime:F1},{b.Result?.Id ?? "timeout"}"));
        }
        return 0;
    }

    // Distinct live riders with at least one reservation per squadron.
    // Time relative to the impact, so angle-dependent approach length drops out.
    private static int Rear(int seeds)
    {
        if (seeds<1) throw new ArgumentOutOfRangeException(nameof(seeds));
        Console.WriteLine("angle,seed,impact_s,impact_losses,first_a,first_b,first_c,first_d,a,b,c,d,red_rout_s,red_losses,blue_losses,impacts");
        foreach (int angle in new[] {180,178,175,170,165,155,-170,-155,90,0})
        for (int seed=17;seed<17+seeds;seed++)
        {
            var b=(CombatScenarios.Get($"line-test:cavalry:{angle}:100") with {Seed=seed}).Create();
            b.Issue(new(0,new(OrderKind.Attack,TargetId:1)));
            var seen=new HashSet<int>();
            int[] first=[-1,-1,-1,-1], count=new int[4];
            int impact=-1;
            while (b.Tick<500 && b.Result==null)
            {
                b.Step();
                if (b.Metrics.ChargeImpacts==0) continue;
                if (impact<0) impact=b.Tick;
                if (b.March(0) is not { } m) break;
                for (int i=0;i<m.Count;i++)
                {
                    if (!m.AttackingAt(i,b.Tick-1) || !seen.Add(m.IdentityAt(i))) continue;
                    int c=m.CompanyAt(i);
                    if (first[c]<0) first[c]=b.Tick-impact;
                    count[c]++;
                }
                if (b.Tick-impact>=150) break;
            }
            var red=b.Unit(1)!;
            var metrics=b.Metrics;
            Console.WriteLine(FormattableString.Invariant($"{angle},{seed},{impact*.1:F1},{metrics.ImpactCasualties},{first[0]*.1:F1},{first[1]*.1:F1},{first[2]*.1:F1},{first[3]*.1:F1},{count[0]},{count[1]},{count[2]},{count[3]},{red.FirstRoutTime:F1},{red.MeleeLosses},{b.Unit(0)!.MeleeLosses},{metrics.ChargeImpacts}"));
        }
        return 0;
    }

    private static int Formations(int seeds)
    {
        if (seeds<1) throw new ArgumentOutOfRangeException(nameof(seeds));
        Console.WriteLine("blue,red,angle,seed,mode,impacts,failed,impact_losses,engaged_s,first_match_s,peak_blue,peak_red,sections,exchanges,blue_lost,red_lost,result");
        foreach (var (blue,red,angle) in new (string,string,int)[] {
            ("cavalry","line",0), ("cavalry","line",90), ("cavalry","line",180),
            ("cavalry","cavalry",0), ("cavalry","square",0), ("infantry","square",45),
            ("infantry","cavalry",0), ("infantry","column",0), ("column","line",0), ("mounted_column","line",90) })
        for (int seed=17;seed<17+seeds;seed++)
        foreach (var mode in new[]{InfantryMeleeMode.Exchanges,InfantryMeleeMode.Grouped})
        {
            string attacker=blue switch { "column"=>"infantry", "mounted_column"=>"cavalry", _=>blue };
            var setup=CombatScenarios.Get($"line-test:{attacker}:{angle}:100"+(red=="line"?"":":"+red));
            if (blue!=attacker) setup.Units[0]=setup.Units[0] with {Formation=Formation.Column};
            var b=(setup with {Seed=seed,InfantryMelee=mode}).Create();
            var a=b.Unit(0)!;
            var d=b.Unit(1)!;
            b.Issue(new(0,new(attacker=="cavalry"?OrderKind.Attack:OrderKind.Charge,TargetId:1)));
            int start=-1, first=-1, sections=0;
            int[] peak=[0,0];
            while (b.Tick<750 && b.Result==null)
            {
                b.Step();
                if (start<0 && b.Combat.IsEngaged(a,d)) start=b.Tick;
                if (start>=0 && b.Tick-start>=300) break;
                if (b.Metrics.MeleeFighterTicks==0) continue;
                if (first<0) first=b.Tick;
                for (int side=0;side<2;side++)
                {
                    if (b.March(side) is not { } m) continue;
                    int count=0;
                    for (int i=0;i<m.Count;i++)
                        if (m.AttackingAt(i,b.Tick-1))
                        {
                            count++;
                            if (side==0) sections|=1<<m.CompanyAt(i);
                        }
                    peak[side]=Math.Max(count,peak[side]);
                }
            }
            var metrics=b.Metrics;
            Console.WriteLine(FormattableString.Invariant($"{blue},{red},{angle},{seed},{mode},{metrics.ChargeImpacts},{metrics.FailedCharges},{metrics.ImpactCasualties},{start*.1:F1},{first*.1:F1},{peak[0]},{peak[1]},{System.Numerics.BitOperations.PopCount((uint)sections)},{metrics.MeleeExchanges},{a.MaximumStrength-a.Strength},{d.MaximumStrength-d.Strength},{b.Result?.Id??"sample"}"));
        }
        return 0;
    }

    // Sample actual reservations every half second. A defender who has a
    // pending strike is fighting even if the damage roll is several ticks away.
    private static int Defence()
    {
        Console.WriteLine("angle,seed,period,striking,reach,idle,waiting,drift,far,dmax,blueloss,redloss");
        foreach (int angle in new[] {0,45,75,90,-90,180})
        for (int seed=17;seed<23;seed++)
        {
            var setup=CombatScenarios.Get($"line-test:infantry:{angle}:60");
            var b=(setup with {Seed=seed}).Create();
            b.Issue(new(0,new(OrderKind.Charge,TargetId:1)));
            var defence=b.March(1)!;
            var attack=b.March(0)!;
            var home=Enumerable.Range(0,defence.Count).Select(defence.PositionAt).ToArray();
            var previous=home.ToArray();
            var waits=new int[home.Length];
            while (b.Tick<350 && b.Result==null && b.Metrics.MeleeFighterTicks==0) b.Step();
            if (b.Metrics.MeleeFighterTicks==0) throw new InvalidOperationException($"No contact at {angle}°, seed {seed}");
            for (int period=0;period<2;period++)
            {
                int striking=0, reach=0, idle=0, waiting=0, drift=0, far=0;
                double max=0;
                for (int sample=0;sample<40;sample++)
                {
                    if (period!=0 || sample!=0)
                        for (int i=0;i<5;i++) b.Step();
                    if (b.Result!=null) throw new InvalidOperationException($"Trial ended early at {angle}°, seed {seed}");
                    for (int j=0;j<defence.Count;j++)
                    {
                        var p=defence.PositionAt(j);
                        int id=defence.IdentityAt(j);
                        double distance=double.MaxValue;
                        for (int k=0;k<attack.Count;k++)
                            distance=Math.Min(distance,(attack.PositionAt(k)-p).LengthSquared);
                        bool active=defence.AttackingAt(j,b.Tick-1);
                        if (active) striking++;
                        if (distance<=1.65*1.65) reach++;
                        if (!active && distance<=4.5*4.5)
                        {
                            idle++;
                            waits[id]=(p-previous[id]).Length<.15 ? waits[id]+1 : 0;
                            if (waits[id]>=4) waiting++;
                        }
                        else waits[id]=0;
                        previous[id]=p;
                        double displacement=(p-home[id]).Length;
                        if (displacement>=.5) drift++;
                        if (displacement>3.1) far++;
                        max=Math.Max(max,displacement);
                    }
                }
                Console.WriteLine(FormattableString.Invariant($"{angle},{seed},{period},{striking/40.0},{reach/40.0},{idle/40.0},{waiting/40.0},{drift/40.0},{far/40.0},{max:F2},{b.Unit(0)!.MeleeLosses},{b.Unit(1)!.MeleeLosses}"));
            }
        }
        return 0;
    }

    // Force the same morale collapse during an established bayonet fight.
    // The defender still chooses its escape direction and moves normally.
    private static int FootPursuit()
    {
        Console.WriteLine("angle,seed,forward_1s,forward_5s,retreat_5s,fighter_ticks,losses,impacts");
        foreach (int angle in new[]{0,45,90,180})
        for (int seed=17;seed<=21;seed++)
        {
            var setup=CombatScenarios.Get($"line-test:infantry:{angle}:100:depleted");
            var b=(setup with { Seed=seed }).Create();
            var blue=b.Unit(0)!;
            var red=b.Unit(1)!;
            var files=b.March(0)!;
            b.Issue(new(0,new(OrderKind.Charge,TargetId:1)));
            while (b.Tick<600 && !b.Combat.IsEngaged(blue,red)) b.Step();
            for (int i=0;i<60;i++) b.Step();
            if (!red.Effective || !blue.Effective || !b.Combat.IsEngaged(blue,red))
                throw new InvalidOperationException($"Missing fight at {angle} degrees, seed {seed}");
            red.Morale=0;
            b.Step();
            var start=blue.Position;
            var retreat=red.Position;
            int strength=red.Strength, ticks=0;
            double first=0;
            Vec2 axis=default;
            for (int i=0;i<50;i++)
            {
                b.Step();
                if (i==0) axis=red.RoutHeading!.Value;
                if (i==9) first=(blue.Position-start).Dot(axis);
                for (int j=0;j<files.Count;j++)
                    if (files.AttackingAt(j,b.Tick-1)) ticks++;
            }
            Console.WriteLine(FormattableString.Invariant($"{angle},{seed},{first:F2},{(blue.Position-start).Dot(axis):F2},{(red.Position-retreat).Dot(axis):F2},{ticks},{strength-red.Strength},{b.Metrics.ChargeImpacts}"));
        }
        return 0;
    }

    // Observe real coordinates, independently of the breach planner's own counters.
    // Only count passages near the original interior files, before a rout.
    private static int Breaches(int seeds,int seconds)
    {
        if (seeds<1) throw new ArgumentOutOfRangeException(nameof(seeds));
        if (seconds is <1 or >600) throw new ArgumentOutOfRangeException(nameof(seconds));
        Console.WriteLine("attacker,angle,strength,seed,impacts,behind,attacking_behind,attempts,through,blue_lost,red_lost,routed,engaged_far_side,returned,far_side_fighter_ticks");
        foreach (string type in new[]{"infantry","cavalry"})
        foreach (int angle in new[]{0,180})
        foreach (int strength in new[]{240,144})
        for (int seed=17;seed<17+seeds;seed++)
        {
            var setup=CombatScenarios.Get($"line-test:{type}:{angle}:100");
            if (strength<240) setup.Units[1]=setup.Units[1] with {Strength=strength,Cohesion=60};
            var b=(setup with {Seed=seed}).Create();
            var blue=b.Unit(0)!;
            var red=b.Unit(1)!;
            var files=b.March(0)!;
            b.Issue(new(0,new(type=="infantry" ? OrderKind.Charge : OrderKind.Attack,TargetId:1)));
            int end=750;
            Vec2? line=null;
            var behind=new HashSet<int>();
            var fighting=new HashSet<int>();
            var engaged=new HashSet<int>();
            var returned=new HashSet<int>();
            int fighterTicks=0;
            while (b.Tick<end && b.Result==null && blue.Effective && red.Effective)
            {
                b.Step();
                if (b.Metrics.ChargeImpacts==0 || !red.Effective || !blue.Effective) continue;
                if (line==null) { line=red.Position; end=b.Tick+(int)Math.Round(seconds/Rules.Dt); }
                for (int i=0;i<files.Count;i++)
                {
                    var p=files.PositionAt(i)-line.Value;
                    if (files.PassedLineAt(i))
                    {
                        if (p.X<0) returned.Add(files.IdentityAt(i));
                        if (p.X>=1 && files.AttackingAt(i,b.Tick-1))
                        {
                            engaged.Add(files.IdentityAt(i));
                            fighterTicks++;
                        }
                    }
                    if (p.X<2.5 || Math.Abs(p.Y)>29) continue;
                    behind.Add(files.IdentityAt(i));
                    if (files.AttackingAt(i,b.Tick-1)) fighting.Add(files.IdentityAt(i));
                }
            }
            var m=b.Metrics;
            Console.WriteLine($"{type},{angle},{strength},{seed},{m.ChargeImpacts},{behind.Count},{fighting.Count},{m.PassageAttempts},{m.FilesThrough},{blue.MaximumStrength-blue.Strength},{strength-red.Strength},{red.State==MoraleState.Routing},{engaged.Count},{returned.Count},{fighterTicks}");
        }
        return 0;
    }

    private static int BreachLoad()
    {
        Console.WriteLine("units,mean_ms,p95_ms,bytes_tick,impacts,passages");
        foreach (int count in new[]{12,24,36,60})
        {
            var setup=CombatScenarios.Get("line-test:cavalry:180:100");
            var units=new UnitDefinition[count];
            for (int i=0;i<count;i+=2)
            {
                double y=100+100*i;
                units[i]=setup.Units[0] with {Id=i,Position=new(250,y),Order=new(OrderKind.Attack,TargetId:i+1)};
                units[i+1]=setup.Units[1] with {Id=i+1,Position=new(350,y),Strength=144,Cohesion=60};
            }
            var b=(setup with {Height=count*100+100,Units=units,Seed=17}).Create();
            for (int i=0;i<100;i++) b.Step();
            var ms=new double[120];
            long bytes=GC.GetAllocatedBytesForCurrentThread();
            for (int i=0;i<ms.Length;i++)
            {
                long t=Stopwatch.GetTimestamp();
                b.Step();
                ms[i]=Stopwatch.GetElapsedTime(t).TotalMilliseconds;
            }
            bytes=GC.GetAllocatedBytesForCurrentThread()-bytes;
            Array.Sort(ms);
            Console.WriteLine(FormattableString.Invariant($"{count},{ms.Average():F3},{ms[113]:F3},{bytes/ms.Length},{b.Metrics.ChargeImpacts},{b.Metrics.FilesThrough}"));
        }
        return 0;
    }

    private static int Benchmark()
    {
        Console.WriteLine("units,mode,attacking,mean_ms,p95_ms,bytes_tick,pairs");
        foreach (int count in new[]{12,24,36,60})
        foreach (bool attacking in new[]{false,true})
        foreach (var mode in Enum.GetValues<InfantryMeleeMode>())
        {
            var setup=CombatScenarios.Get("line-test:infantry:0:60");
            var units=new UnitDefinition[count];
            for (int i=0;i<count;i+=2)
            {
                double y=100+100*i, angle=Math.PI*(1-(i/2%3+1)*.15);
                units[i]=setup.Units[0] with {Id=i,Position=new(200,y),
                    Order=attacking ? new(OrderKind.Charge,TargetId:i+1) : new(OrderKind.Hold,Facing:0)};
                units[i+1]=setup.Units[1] with {Id=i+1,Position=new(260,y),Facing=angle,Order=new(OrderKind.Hold,Facing:angle)};
            }
            var b=(setup with {Height=count*100+100,Units=units,InfantryMelee=mode}).Create();
            for (int i=0;i<200;i++) b.Step();
            var ms=new double[120];
            long bytes=GC.GetAllocatedBytesForCurrentThread();
            for (int i=0;i<ms.Length;i++)
            {
                long t=Stopwatch.GetTimestamp();
                b.Step();
                ms[i]=Stopwatch.GetElapsedTime(t).TotalMilliseconds;
            }
            bytes=GC.GetAllocatedBytesForCurrentThread()-bytes;
            Array.Sort(ms);
            Console.WriteLine(FormattableString.Invariant($"{count},{mode},{attacking},{ms.Average():F3},{ms[113]:F3},{bytes/ms.Length},{b.Combat.EngagementCount}"));
        }
        return 0;
    }
}
