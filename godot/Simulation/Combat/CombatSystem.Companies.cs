namespace Quiberon.Simulation;

public sealed partial class CombatSystem
{
    private readonly record struct CompanyLane(Regiment Target, InfantryCompany? Section,
        Visibility Sight, double Distance, double Open);
    private readonly record struct CompanyHit(Regiment Target, int Losses, double Shock);
    private readonly CompanyHit[] hits = new CompanyHit[4];

    // Column keeps its shared volley and must wait for the slowest reload,
    // even after changing formation. Line and Square report the next face.
    private static double CompanyReload(Regiment u)
    {
        double seconds = u.CompanyFronts ? double.PositiveInfinity : 0;
        foreach (var c in u.Companies!)
            if (c.Strength > 0) seconds = u.CompanyFronts ? Math.Min(seconds,c.ReloadLeft) : Math.Max(seconds,c.ReloadLeft);
        return double.IsFinite(seconds) ? seconds : 0;
    }

    private CompanyLane? CompanyContact(Regiment u, Regiment target)
    {
        foreach (var c in u.Companies!)
            if (c.MeleeTargetId == null && c.Formed && c.Strength > 0 && CompanyTarget(u,c,target) is { } lane) return lane;
        return null;
    }

    internal int FiringCompaniesAt(Regiment u, Regiment target, Vec2 centre, double heading, double pitch)
    {
        int count = 0;
        var side = Vec2.Direction(heading + Math.PI/2);
        foreach (var c in u.Companies!)
        {
            if (c.Strength==0 || c.MeleeTargetId!=null) continue;
            var point = centre + side * ((c.Index-1.5)*pitch);
            if (CompanyTarget(u,c,target,new(point,heading,pitch,c.Rect.Depth))!=null) count++;
        }
        return count;
    }

    private CompanyLane? CompanyTarget(Regiment u, InfantryCompany c, Regiment? designated,
        OrientedRect? projected = null)
    {
        var origin = projected?.Position ?? c.Position;
        double facing = projected?.Facing ?? c.Facing;
        var rect = projected ?? c.Rect;
        CompanyLane? best = null;
        double score = double.PositiveInfinity;
        if (designated != null) Check(designated);
        else foreach (var target in Nearby(origin,u.FiringRange+80)) Check(target);
        return best;

        void Check(Regiment target)
        {
            if (!Enemy(u,target)) return;
            if (target.CompanyFronts)
            {
                foreach (var section in target.Companies!)
                    if (section.Strength > 0) Consider(target,section);
            }
            else Consider(target,null);
        }

        void Consider(Regiment target, InfantryCompany? section)
        {
            if (section?.MeleeTargetId != null || target.CombatState == CombatState.Melee &&
                section == null) return;
            var end = section?.Position ?? target.Position;
            double distance = (end-origin).Length;
            if (distance > u.FiringRange || !battle.Terrain.Environment.InVisibility(origin,end)) return;
            if (u.CompanySquare)
            {
                // Partition bearings at the corners, so adjacent faces never
                // claim the same point. Actual range and sight use the face.
                double bearing = Vec2.AngleDelta(facing,Vec2.AngleTo(u.Position,end));
                if (bearing < -Math.PI/4 || bearing >= Math.PI/4 || (end-origin).Dot(rect.Forward)<=0) return;
            }
            else if (Math.Abs(Vec2.AngleDelta(facing,Vec2.AngleTo(origin,end))) > battle.Rules.FiringHalfArc) return;
            double cost = distance + Math.Abs((end-origin).Dot(rect.Side))*.35;
            if (cost >= score) return;
            double opacity = 1;
            if (battle.Rules.SpecialistsEnabled && battle.Terrain.Forests.Count > 0)
                opacity += (target.Archetype.Concealment-1)*battle.Terrain.ForestDensity(end);
            int open = 0;
            double transmission = 0, vegetation = 0;
            for (int file = -1; file <= 1; file++)
            {
                var shift = rect.Side * (file * (u.CompanySquare ? Math.Min(5,rect.Width/3) : 7));
                var from = origin + shift;
                var to = end + shift * Math.Min(1, (section?.Rect ?? target.Rect).Extent(rect.Side)/11.5);
                var sight = battle.Visibility.Query(from,to,opacity);
                if (!sight.Visible || CompanyScreened(u,c,target,from,to,projected.HasValue)) continue;
                open++;
                transmission += sight.Transmission;
                vegetation += sight.Vegetation;
            }
            if (open == 0) return;
            cost += (3-open)*12;
            if (cost >= score) return;
            score = cost;
            best = new(target,section,new(true,transmission/open,vegetation/open,"company"),distance,open/3.0);
        }
    }

    private bool CompanyScreened(Regiment shooter, InfantryCompany c, Regiment target, Vec2 from, Vec2 to, bool projecting)
    {
        foreach (var other in Candidates(from,to))
        {
            // A proposed straight line has vacated its previous footprint.
            // Live fire still tests the actual positions of all sister companies.
            if (!other.Active || other == target || projecting && other == shooter) continue;
            if (other.CompanyFronts)
            {
                foreach (var part in other.Companies!)
                    if (part != c && part.Strength > 0 && Blocks(part.Rect)) return true;
            }
            else if (other != shooter && Blocks(other.Rect)) return true;
        }
        return false;

        bool Blocks(OrientedRect rect)
        {
            if (OrientedRect.Segment(from,to,rect) is not { } entry) return false;
            if (battle.Terrain.Empty) return true;
            double z = battle.Terrain.Elevation(from);
            return z + (battle.Terrain.Elevation(to)-z)*entry <=
                battle.Terrain.Elevation(rect.Position)+battle.Rules.FriendlyFireClearance;
        }
    }

    internal bool FireCompanies(Regiment u, Regiment? designated)
    {
        if (!u.Effective || !u.CombatCapable || u.HoldFire ||
            u.InfantryCharging || u.AboutTurnTicks > 0 || u.TransitionLeft > 0 || u.Archetype.Weapon is not { } weapon)
        {
            foreach (var company in u.Companies!) company.AimTicks = 0;
            return false;
        }
        // Up to four target battalions and four companies per target.
        // Keep morale and casualty accounting grouped once per battalion.
        Span<double> disruption = stackalloc double[4*4];
        disruption.Clear();
        int total = 0, groupsHit = 0;
        double expected = 0, share = 0;
        VolleyRank? rank = null;
        foreach (var c in u.Companies!)
        {
            bool marching = c.MarchLineReady && u.FireMarch;
            int aimed = c.AimTicks;
            c.AimTicks = 0;
            if (c.MeleeTargetId != null || c.Strength == 0 || (marching ? c.Cohesion < 40 : !c.Formed))
            {
                c.TargetId = null;
                continue;
            }
            if (c.TargetId is { } id && (battle.Unit(id) is not { Active:true } || designated != null && designated.Id != id))
                c.TargetId = null;
            if (c.ReloadLeft > 0) continue;
            int? previousTarget = c.TargetId;
            var lane = CompanyTarget(u,c,designated);
            c.TargetId = lane?.Target.Id;
            if (lane is not { } shot) continue;
            var target = shot.Target;
            if (marching)
            {
                // A lost lane releases this company immediately. Count only stationary
                // ticks on the same target, independently of the other three reloads.
                if (c.MovedOnFireMarch || previousTarget != target.Id) aimed = 0;
                if (aimed * Rules.Dt < 1)
                {
                    c.AimTicks = aimed + 1;
                    continue;
                }
            }
            var firing = c.Strength == 1 ? VolleyRank.Front : c.NextRank;
            int ready = u.CompanySquare ? (c.Strength+2)/3 :
                firing == VolleyRank.Front ? (c.Strength+1)/2 : c.Strength/2;
            int shots = Math.Max(1,(int)(ready*shot.Open*weapon.VolleyFraction));
            double probability = VolleyProbability(u,target,shot.Sight,shot.Distance,c.Position,settled:true,section:shot.Section,source:c);
            int rolled = 0;
            for (int i=0;i<shots;i++) if (battle.Random.NextDouble()<probability) rolled++;
            int losses = ScaleCasualties(rolled,battle.Rules.InfantryVolleyDamage);
            int group = 0;
            while (group < groupsHit && hits[group].Target != target) group++;
            if (group == groupsHit) hits[groupsHit++] = new(target,0,0);
            var prior = hits[group];
            losses = Math.Min(losses,target.Strength-prior.Losses);
            double fraction = shot.Open*c.Strength/u.Strength;
            double shock = .9*fraction*weapon.VolleyFraction;
            if (shot.Section is { } victim && battle.March(target.Id) is { } march)
            {
                losses = Math.Min(losses,victim.Strength);
                disruption[group*4+victim.Index] += CohesionCost(target,losses,shock);
                march.CompanyLosses(victim.Index,losses);
            }
            hits[group] = new(target,prior.Losses+losses,prior.Shock+shock);
            if (u.CompanyLine)
                c.NextRank = firing == VolleyRank.Front ? VolleyRank.Rear : VolleyRank.Front;
            c.ReloadLeft = Math.Max(.5,SpecialistSystem.Reload(u)*UpgradeSystem.VolleyReload(battle,u,c));
            c.Disrupted = true;
            c.LastShots = shots;
            c.LastFireTick = battle.Tick;
            rank = total == 0 || rank == firing ? firing : null;
            total += shots;
            expected += probability*shots;
            share += fraction;
            battle.Emit("volley",u,target,c.Position,3,0,$"{u.Name} • {(char)('A'+c.Index)}: {shots} shots",c.Rect.Width,c.Facing);
        }
        if (total == 0) return false;
        u.ReloadLeft = CompanyReload(u);
        u.LastVolleyShots = total;
        u.LastVolleyRank = u.CompanySquare ? null : rank;
        u.LastVolleyProbability = expected/total;
        u.FireLaneFactor = share;
        if (u.CombatState != CombatState.Melee)
        {
            u.CombatState = CombatState.Firing;
            u.TargetId = hits[0].Target.Id;
        }
        u.ShotsFired++;
        u.SightState = "company contact";
        battle.Metrics.Volleys++;
        battle.Metrics.FirstEngagement ??= battle.Time;
        for (int i=0;i<groupsHit;i++)
        {
            var hit = hits[i];
            Damage(hit.Target,hit.Losses,u,hit.Shock,"company volley",ranged:true,companyWeights:disruption.Slice(i*4,4));
            if (u.Commander.Upgrades is { Count: > 0 }) UpgradeSystem.OnVolley(battle,u,hit.Target,hit.Losses);
        }
        return true;
    }
}
