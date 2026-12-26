namespace Quiberon.Simulation;

internal sealed partial class FlexibleMarch
{
    // Regiment envelopes include empty space around actual ranks. Fighters
    // can step into that space but cannot chase an opponent across the map.
    private const double FightingReach = 1.65;
    // Centre-to-centre distances. Each mounted file replaces a short
    // infantry rank with a 2.8 m horse. Allow room to strike beside it.
    private static double Reach(bool a,bool b) => a && b ? 3 : a || b ? 2.4 : FightingReach;
    internal double StrikeReach(FlexibleMarch enemy) => Reach(Mounted,enemy.Mounted);
    private double GapTo(FlexibleMarch enemy) => ModelGap(Mounted,enemy.Mounted);
    private static double ModelGap(bool leftMounted,bool rightMounted) =>
        leftMounted && rightMounted ? 2.2 : leftMounted || rightMounted ? 1.65 : 1.05;
    private const double MeleeCell = 3;
    private readonly Dictionary<(int, int), Soldier> meleeGrid = new();
    private int meleeGridTick = -1;
    private readonly List<(Soldier Soldier, double Distance)> exposed = new();

    // Gun movers are equipment. Reuse crew objects across ticks so a duel
    // remains attached to the same person even if another crewman is lost.
    private Soldier[]? crewFront;
    private MarchSoldierSnapshot[]? indexedCrew;
    private Soldier[] Fighters
    {
        get
        {
            if (crewIdentities == null) return soldiers;
            var models = BatteryCrew();
            if (models == null) return [];
            if (models == indexedCrew) return crewFront!;
            if (crewFront?.Length != models.Length)
            {
                var old = crewFront;
                crewFront = new Soldier[models.Length];
                for (int i=0;i<models.Length;i++)
                {
                    var model=models[i];
                    crewFront[i] = old?.FirstOrDefault(s=>s.Identity==model.Identity)
                        ?? new Soldier(model.Identity,model.Position,model.Facing,false);
                    crewFront[i].Id=i;
                }
            }
            for (int i=0;i<models.Length;i++)
            {
                crewFront[i].Position=models[i].Position;
                crewFront[i].Facing=models[i].Facing;
            }
            indexedCrew=models;
            return crewFront;
        }
    }

    // A company envelope can include an empty street, a dispersed withdrawal
    // or a whole bridge approach. Reuse the model grid for those steps.
    internal bool RegroupingRiders => Mounted && unit.CavalryState==CavalryState.Reforming;
    internal bool MountedInCombat => Mounted && (unit.CavalryState==CavalryState.Charging ||
        assaultEnemy!=null || FollowingFugitives || unit.DispersedRiders);
    internal bool NeedsLocalClearance => MountedInCombat || HasCrossing || unit.Order.Kind is OrderKind.Disengage or OrderKind.Withdraw;
    internal void IndexMovementBlockers() => IndexFront(-2);
    // A turn of a gun moves its trailing crew even when the anchor didn't
    // step towards a horse. Ease overlaps out through the normal capped push.
    internal Vec2 CrewClearance(Vec2 rider)
    {
        double gap = ModelGap(true,false);
        if (NearestFighter(rider,gap) is not { } crew) return Vec2.Zero;
        var away = rider - crew.Position;
        double distance = away.Length;
        return distance < 1e-6 ? Vec2.Direction(crew.Facing + Math.PI) * gap :
            away * ((gap-distance)/distance);
    }

    internal Vec2? BlockingTangent(Vec2 from, Vec2 to, bool mountedInCombat)
    {
        double spacing = mountedInCombat ? ModelGap(true,Mounted) : SoldierSpacing;
        if (NearestFighter(to,spacing) is not { } other) return null;
        var normal=to-other.Position;
        if (normal.LengthSquared>(from-other.Position).LengthSquared) return null;
        return new Vec2(-normal.Y,normal.X).Normalized;
    }

    private void IndexFront(int tick)
    {
        if (meleeGridTick == tick) return;
        meleeGridTick = tick;
        meleeGrid.Clear();
        foreach (var s in Fighters)
        {
            var key = ((int)(s.Position.X / MeleeCell), (int)(s.Position.Y / MeleeCell));
            s.NextMeleeNeighbor = meleeGrid.GetValueOrDefault(key);
            meleeGrid[key] = s;
        }
    }

    private Soldier? NearestFighter(Vec2 point, double radius, Soldier? exclude = null)
    {
        Soldier? nearest = null;
        double best = radius * radius;
        // A cell entry may have taken one short combat step since indexing.
        double margin = radius + .15;
        for (int x = (int)((point.X-margin)/MeleeCell); x <= (int)((point.X+margin)/MeleeCell); x++)
        for (int y = (int)((point.Y-margin)/MeleeCell); y <= (int)((point.Y+margin)/MeleeCell); y++)
        for (var s = meleeGrid.GetValueOrDefault((x,y)); s != null; s = s.NextMeleeNeighbor)
        {
            if (s == exclude) continue;
            double distance = (s.Position - point).LengthSquared;
            if (distance < best || distance == best && (nearest == null || s.Identity < nearest.Identity))
            {
                best = distance;
                nearest = s;
            }
        }
        return nearest;
    }

    internal bool WithinFrontBounds(FlexibleMarch enemy, double radius)
    {
        var b = enemy.NextStepBounds;
        return NextStepBounds.Overlaps(new(b.MinX-radius,b.MinY-radius,b.MaxX+radius,b.MaxY+radius));
    }

    // A broad rectangle can span an empty street. Only reachable soldiers
    // commit a company, and only the nearest files actually step forward.
    internal int ContactMask(FlexibleMarch enemy, int tick, double radius)
    {
        if (!WithinFrontBounds(enemy,radius)) return 0;
        enemy.IndexFront(tick);
        int mask = 0;
        foreach (var s in Fighters)
        {
            int bit = unit.CompanyFronts ? 1 << s.Company : 1;
            if ((mask & bit) != 0) continue;
            if (enemy.NearestFighter(s.Position, radius) is { } opponent && Clear(s.Position, opponent.Position))
                mask |= bit;
        }
        return mask;
    }

    internal void CloseContact(FlexibleMarch enemy, int tick, int mask = -1)
    {
        if (!unit.Effective || unit.Order.Kind is OrderKind.Disengage or OrderKind.Withdraw ||
            unit.Order.Kind==OrderKind.Move && !HasCrossing && !enemy.HasCrossing) return;
        if (crewIdentities != null || unit.NonCombatant) return;
        if ((!enemy.unit.Effective || enemy.unit.Order.Kind is OrderKind.Disengage or OrderKind.Withdraw ||
            Mounted && unit.CavalryState!=CavalryState.Melee ||
            enemy.Mounted && enemy.unit.CavalryState!=CavalryState.Melee)) return;
        // The first step into proximity already used this tick's stride.
        // The assault planner takes over on the next shared movement tick.
        if (assaultEnemy != null || CanCloseOn(enemy) && (unit.Order.TargetId ?? unit.TargetId)==enemy.Id) return;
        IndexFront(tick);
        enemy.IndexFront(tick);
        double reach=Reach(Mounted,enemy.Mounted);
        if (DefendingAgainst(enemy))
        {
            DefendBreach(enemy,tick,mask);
            UpdateSharedExtent();
            return;
        }
        // Fixed faces and files may look farther, but must not break ranks.
        bool holdPosts=(unit.CompanySquare || FeedingColumn || Mounted && unit.CompanyLine);
        foreach (var s in Fighters)
        {
            if (s.LastFightStep == tick || mask >= 0 && unit.CompanyFronts && (mask & (1 << s.Company)) == 0) continue;
            if (holdPosts && enemy.NearestFighter(s.Position,reach) is { } foe && Clear(s.Position,foe.Position))
            {
                FaceFighter(s,foe,tick);
                continue;
            }
            if (s.OpponentRegiment != enemy.Id || tick >= s.NextSearch ||
                s.MeleeOpponent is { } old && !enemy.IsSurvivor(old))
            {
                var forward=Vec2.Direction(s.Facing);
                s.MeleeOpponent = enemy.OpenTarget(s,tick-1) ?? enemy.OpenOpponent(s.Position,forward,tick,CloseSearch);
                s.MeleeOpponent ??= enemy.OpenOpponent(s.Position,forward,tick,WideSearch);
                s.OpponentRegiment = enemy.Id;
                s.NextSearch = tick + 8 + s.Identity % 7;
            }
            if (s.MeleeOpponent is not { } target) continue;
            if (mask >= 0 && ((target.Position-s.Position).LengthSquared > WideSearch*WideSearch ||
                !Clear(s.Position,target.Position))) { s.NextSearch = tick; continue; }
            if (holdPosts)
            {
                // Looking toward a distant threat must not interrupt a
                // displaced soldier's return to their assigned post.
                TurnSoldier(s,Vec2.AngleTo(s.Position,target.Position),s.Rider ? .11 : .22);
                s.RecoverMeleeFacing=true;
                continue;
            }
            Claim(s,target,tick);
            if (s.LastFightStep < tick - 1)
            {
                s.MeleeOrigin = s.Position;
                s.MeleeAxis = (target.Position - s.Position).Normalized;
            }
            s.LastFightStep = tick;
            s.AtMeleeFront = s.RecoverMeleeFacing = true;
            var delta = target.Position - s.Position;
            double distance = delta.Length;
            if (distance < .001) continue;
            double heading = Math.Atan2(delta.Y, delta.X);
            s.Facing += Math.Clamp(Vec2.AngleDelta(s.Facing, heading), -.22, .22);
            if (distance <= reach * .8) continue;
            var next = s.Position + delta * (Math.Min(.12, distance - reach * .8) / distance);
            if (unit.CompanyLine && unit.Order.Kind == OrderKind.Hold && (next-s.Rest).LengthSquared > 9) continue;
            var travel = next - s.MeleeOrigin;
            // Keep each fighter in a local file, including on an attacked flank.
            if (Math.Abs(Vec2.Cross(travel, s.MeleeAxis)) > 2) continue;
            if (travel.LengthSquared > WideSearch * WideSearch ||
                NearestFighter(next, s.Spacing, s) != null || !Clear(s.Position, next)) continue;
            s.Position = next;
        }
        UpdateSharedExtent();
    }

    internal bool StillFighting(FlexibleMarch enemy, int tick)
    {
        if (!NextStepBounds.Overlaps(enemy.NextStepBounds)) return false;
        double reach=StrikeReach(enemy);
        enemy.IndexFront(tick);
        foreach (var s in Fighters)
            if (enemy.NearestFighter(s.Position, reach) is { } opponent &&
                Clear(s.Position, opponent.Position)) return true;
        return false;
    }

    internal int TakeContactLosses(FlexibleMarch enemy, int requested, int tick, ISimulationRandom random, Span<double> victims=default)
    {
        if (requested <= 0) return 0;
        enemy.IndexFront(tick);
        exposed.Clear();
        double reach = Reach(Mounted,enemy.Mounted);
        foreach (var s in Fighters)
        {
            if (enemy.NearestFighter(s.Position, reach) is not { } opponent ||
                !Clear(s.Position, opponent.Position)) continue;
            // Small seeded variation breaks ties along an evenly dressed line.
            exposed.Add((s, (opponent.Position - s.Position).Length + random.NextDouble() * .2));
        }
        return RemoveExposed(requested,victims);
    }

    private int RemoveExposed(int requested, Span<double> victims)
    {
        int count = Math.Min(exposed.Count, requested);
        if (count == 0) return 0;
        exposed.Sort((a,b) =>
        {
            int order = a.Distance.CompareTo(b.Distance);
            return order != 0 ? order : a.Soldier.Identity.CompareTo(b.Soldier.Identity);
        });
        for (int i = 0; i < count; i++)
        {
            var casualty = exposed[i].Soldier;
            if (!victims.IsEmpty && unit.Companies != null) victims[casualty.Company]++;
            casualty.Id = -1;
        }
        CompactLosses(count);
        return count;
    }

    private void CompactLosses(int count)
    {
        meleeGridTick = -1;
        if (crewIdentities != null)
        {
            foreach (var member in crewFront!)
                if (member.Id < 0) RemoveCrew(member.Identity);
            return;
        }
        var survivors = new Soldier[soldiers.Length - count];
        int index = 0;
        foreach (var s in Fighters)
        {
            if (s.Id < 0) continue;
            s.Id = index;
            survivors[index++] = s;
        }
        SetSurvivors(survivors);
    }
}
