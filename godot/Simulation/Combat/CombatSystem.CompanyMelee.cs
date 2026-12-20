namespace Quiberon.Simulation;

public sealed partial class CombatSystem
{
    private readonly List<(Regiment A, Regiment B)> trialPairs = new();
    private readonly Dictionary<(int,int), (int A, int B, bool ImpactContact)> fronts = new();
    private readonly Dictionary<int,int> unsplitOpponents = new();

    // Reserve each company's share before resolving any pair. A second
    // opponent on the same frontage splits that budget in stable pair order.
    private IEnumerable<(Regiment A, Regiment B)> PrepareFronts(IReadOnlyList<Regiment> units)
    {
        fronts.Clear();
        foreach (var u in units)
        {
            if (u.Companies == null) continue;
            foreach (var c in u.Companies)
            {
                c.MeleeTargetId = null;
                c.MeleeOpponents = 0;
            }
        }
        double padding = Math.Max(1.5,battle.Rules.MeleeDisengageDistance);
        trialPairs.Clear();
        unsplitOpponents.Clear();
        foreach (var (a,b) in SpatialIndex.Candidates(units,Math.Max(8,padding)))
        {
            if (a.Army == b.Army || !a.Active || !b.Active || !CanMelee(a) && !CanMelee(b)) continue;
            bool mounted = a.Archetype.Category == UnitCategory.Cavalry || b.Archetype.Category == UnitCategory.Cavalry;
            if (battle.March(a.Id) is { } ma && battle.March(b.Id) is { } mb)
            {
                var key = Key(a,b);
                // Riders retain the normal impact and pursuit controller. Reserve
                // only the squadrons in contact. Once committed, riders can
                // sustain the fight even if their original line has moved away.
                bool retained=engaged.Contains(key);
                bool charging=a.CavalryState==CavalryState.Charging || b.CavalryState==CavalryState.Charging;
                bool battery=a.Archetype.Category==UnitCategory.Artillery || b.Archetype.Category==UnitCategory.Artillery;
                if (mounted && !battery && (!retained || charging) &&
                    !a.Touching(b,retained ? battle.Rules.MeleeDisengageDistance : 0)) continue;
                // SharedMarchSpace blocks a rider at a formed front, but lets
                // riders pass between guns. Don't reserve a squadron (and stop
                // its approach) until it can actually reach a crew member.
                bool crewContact = charging && battery;
                double radius = crewContact ? ma.StrikeReach(mb) : retained ? 8 : 6;
                int left = ma.ContactMask(mb,battle.Tick,radius);
                if (left == 0) continue;
                int right = mb.ContactMask(ma,battle.Tick,radius);
                if (right == 0) continue;
                fronts.Add(key,(left,right,crewContact || charging && a.Touching(b)));
                Reserve(a,b,left);
                Reserve(b,a,right);
            }
            trialPairs.Add((a,b));
        }
        return trialPairs;
    }

    private void Reserve(Regiment u, Regiment enemy, int mask)
    {
        if (!u.CompanyFronts)
        {
            unsplitOpponents[u.Id] = unsplitOpponents.GetValueOrDefault(u.Id)+1;
            return;
        }
        foreach (var c in u.Companies!)
        {
            if ((mask & (1 << c.Index)) == 0) continue;
            c.MeleeTargetId ??= enemy.Id;
            c.TargetId = null;
            c.MeleeOpponents++;
        }
    }

    private static double FrontCohesion(Regiment u, int mask)
    {
        if (mask < 0 || !u.CompanyFronts) return u.Cohesion;
        double total=0, members=0;
        foreach (var c in u.Companies!)
        {
            if ((mask & (1 << c.Index)) == 0) continue;
            double active = (double)c.Strength/Math.Max(1,c.MeleeOpponents);
            members += active;
            total += active*c.Cohesion;
        }
        return members > 0 ? total/members : 0;
    }

    internal double FrontShare(Regiment u, int mask)
    {
        if (!u.CompanyFronts) return 1.0/unsplitOpponents[u.Id];
        double share = 0;
        foreach (var c in u.Companies!)
            if ((mask & (1 << c.Index)) != 0) share += (double)c.Strength/c.MeleeOpponents;
        return Math.Min(1,share/Math.Max(1,u.Strength));
    }
}
