namespace Quiberon.Simulation;

/// <summary>Absolute elevation, swept OBB hits, analytic terrain normals; never Godot physics.</summary>
public sealed class Projectile
{
    public long Id { get; internal set; }
    public int OwnerId { get; init; }
    public int Army { get; internal set; }
    public Vec2 Position { get; set; }
    public Vec2 Velocity { get; set; }
    public double Height { get; set; }
    public double VerticalSpeed { get; set; }
    public double Energy { get; set; }=1;
    public double Age { get; set; }
    public int Bounces { get; set; }
    public string Type { get; init; } = "round_shot";
    public double Distance { get; internal set; }
    public HashSet<int> HitIds { get; }=new();
}
public sealed record ProjectileSnapshot(long Id,int OwnerId,int Army,Vec2 Position,Vec2 Velocity,double Height,double VerticalSpeed,double Energy,int Bounces,double Age,string Type="round_shot");

public sealed class ArtillerySystem(BattleSimulation battle)
{
    private readonly List<Projectile> shots=new();
    private enum HitKind { Formation, Soldier, Crew, Gun }
    private readonly List<(double Entry, Regiment Unit, HitKind Kind, int Identity)> hits = new();
    internal const double ShellBlastRadius=18;
    private long nextId;
    private int BounceLimit => battle.Rules.UsePythonArtilleryReference ? 5 : 2;
    public IReadOnlyList<Projectile> Projectiles=>shots.AsReadOnly();
    public Projectile Add(Projectile p)
    {
        if(p.Type is not ("round_shot" or "canister" or "rocket" or "shell") || !p.Position.Finite || !p.Velocity.Finite || !double.IsFinite(p.Height+p.VerticalSpeed+p.Energy+p.Age) || p.Energy<=0 || p.Age<0 || p.Bounces<0 || battle.Unit(p.OwnerId)is null)throw new ArgumentException("Invalid projectile");
        p.Army=battle.Unit(p.OwnerId)!.Army;p.Id=nextId++;shots.Add(p);battle.Metrics.PeakProjectiles=Math.Max(battle.Metrics.PeakProjectiles,shots.Count);return p;
    }
    // Corrected Euclidean norm, like Python math.hypot: a 1-ulp error at
    // exactly 100 m/s changes ceil(speed*dt/2), hence the clipped bounce step.
    internal static double Length(Vec2 v)
    {
        double maximum=Math.Max(Math.Abs(v.X),Math.Abs(v.Y));if(maximum==0)return 0;
        int exponent=Math.ILogB(maximum);double x=Math.ScaleB(v.X,-exponent),y=Math.ScaleB(v.Y,-exponent);
        double xx=x*x,yy=y*y,sum=xx+yy;
        double tail=xx>=yy?yy-(sum-xx):xx-(sum-yy);
        double h=Math.Sqrt(sum);
        double correction=(Math.FusedMultiplyAdd(x,x,-xx)+Math.FusedMultiplyAdd(y,y,-yy)+tail+Math.FusedMultiplyAdd(-h,h,sum))/(2*h);
        return Math.ScaleB(h+correction,exponent);
    }
    private double Uniform(double a,double b)=>a+(b-a)*battle.Random.NextDouble();
    internal static bool UsesShell(Regiment battery) =>
        battery.Archetype.Weapon?.Id=="shell" && battery.Ammunition!=ArtilleryAmmunition.RoundShot;
    internal static double HorizontalShotSpeed(Regiment battery)=>UsesShell(battery)?60:100;
    internal static bool UsesCanister(Regiment battery,Regiment target,Vec2 origin)
    {
        if(!battery.CanSelectAmmunition || battery.Ammunition==ArtilleryAmmunition.RoundShot)return false;
        double range=battery.Ammunition==ArtilleryAmmunition.Canister?battery.CanisterRange:battery.Archetype.CanisterRange;
        return range>0 && (target.Position-origin).LengthSquared<=range*range;
    }

    private static string SolidShotType(Regiment battery) =>
        battery.Archetype.Weapon?.Id=="rocket"?"rocket":UsesShell(battery)?"shell":"round_shot";
    private static bool Explosive(Projectile projectile)=>projectile.Type is "rocket" or "shell";
    private static string AmmunitionName(string? type)=>type switch
    {
        "rocket"=>"rocket",
        "shell"=>"explosive shell",
        "canister"=>"canister",
        _=>"round shot"
    };
    public Projectile Launch(Regiment u,Regiment target,Vec2? origin=null)
    {
        var start=origin??u.Position;var r=battle.Rules;
        string type=SolidShotType(u);
        double speed=HorizontalShotSpeed(u);
        double cover=battle.Terrain.Empty?0:battle.Terrain.MovementEffect(u,Vec2.Zero).Forest;
        double spread=type is "rocket" or "shell" ? 1/Math.Clamp(u.Archetype.Weapon!.Accuracy,.05,3) : 1;
        double scatter=Math.Min(r.ArtilleryScatter*(1+cover)*spread,Length(target.Position-start)*.5)*CommanderSystem.Scatter(u);
        var aim=target.Position+new Vec2(Uniform(-scatter,scatter),Uniform(-scatter,scatter));
        var delta=aim-start;double distance=Length(delta);
        double flight=Math.Max(.1,distance/speed),z=battle.Terrain.Elevation(start)+1.2;
        double vz=(battle.Terrain.Elevation(aim)-z+.5*r.Gravity*flight*flight)/flight;
        if(battle.Terrain.Empty)vz=Math.Max(0,vz);
        if(r.ArtilleryVerticalScatter>0)vz+=Uniform(-r.ArtilleryVerticalScatter*CommanderSystem.Scatter(u),r.ArtilleryVerticalScatter*CommanderSystem.Scatter(u));
        var p=Add(new(){OwnerId=u.Id,Army=u.Army,Position=start,Velocity=(distance>0?delta/distance:Vec2.Zero)*speed,Height=z,VerticalSpeed=vz,Energy=u.Archetype.ProjectilePower,Type=type});
        battle.Metrics.ArtilleryShots++;battle.Emit("gun_fired",u,target,start,1,0,$"{u.Name}: {AmmunitionName(type)} {p.Id}");return p;
    }
    public void Salvo(Regiment u,Regiment target)
    {
        var side=Vec2.Direction(u.Facing+Math.PI/2);int count=u.AvailableGuns;
        bool canister=UsesCanister(u,target,u.Position);
        if(!canister && u.Ammunition==ArtilleryAmmunition.Canister)return;
        var battery = battle.RoundShotSoldiers(u);
        battery?.UpdateStrength();
        for(int i=0;i<count;i++)
        {
            var origin=u.Position+side*(((i+.5)/count-.5)*u.Width*.8);
            if (battery is not null) origin = battery.PositionAt(i) + Vec2.Direction(battery.FacingAt(i)) * 1.4;
            if(!canister){Launch(u,target,origin);continue;}
            // Eight statistical shot groups per gun, each a real swept projectile.
            // Spread, height, hills and friendly footprints determine every hit.
            double flight=Math.Max(.1,(target.Position-origin).Length/100),z=battle.Terrain.Elevation(origin)+1.2;
            double vz=(battle.Terrain.Elevation(target.Position)+1-z+.5*battle.Rules.Gravity*flight*flight)/flight;
            for(int pellet=0;pellet<8;pellet++)Add(new(){OwnerId=u.Id,Position=origin,
                Velocity=Vec2.Direction(Vec2.AngleTo(origin,target.Position)+Uniform(-.12,.12))*100,
                Height=z,VerticalSpeed=vz+Uniform(-.6,.6),Energy=u.Archetype.ProjectilePower,Type="canister"});
            battle.Metrics.ArtilleryShots++;battle.Emit("gun_fired",u,target,origin,1,0,$"{u.Name}: physical canister");
        }
        string ammunition=AmmunitionName(canister?"canister":SolidShotType(u));
        battle.Emit("artillery_fire",u,target,u.Position,3,0,$"{u.Name}: {count}-gun {ammunition} salvo");
    }
    internal static double BlastDistance(Vec2 point,Regiment unit)
    {
        var offset=point-unit.Position;
        var rect=unit.Rect;
        double forward=Math.Max(0,Math.Abs(offset.Dot(rect.Forward))-rect.Depth/2);
        double lateral=Math.Max(0,Math.Abs(offset.Dot(rect.Side))-rect.Width/2);
        return Math.Sqrt(forward*forward+lateral*lateral);
    }
    private void Detonate(Projectile projectile,Vec2 point)
    {
        bool rocket=projectile.Type=="rocket";
        double radius=rocket?33:ShellBlastRadius;
        var owner=battle.Unit(projectile.OwnerId)!;
        string blast=rocket?"rocket blast":"shell blast";
        battle.Emit(rocket?"rocket_burst":"shell_burst",owner,null,point,1.3,0,rocket?"Rocket burst":"Shell burst");
        foreach (var unit in battle.Combat.Nearby(point,radius+70).Where(u=>u.Active).OrderBy(u=>u.Id))
        {
            double falloff=1-BlastDistance(point,unit)/radius;
            if(falloff<=0)continue;
            if(!rocket && battle.Terrain.Forests.Count>0)
                falloff*=1-.45*battle.Terrain.ForestDensity(unit.Position);
            int before=unit.Strength;
            int losses=battle.Combat.ScaleCasualties(rocket?4:8,falloff);
            battle.Combat.Damage(unit,losses,owner,(rocket?13:5)*falloff,blast);
            if(unit.Army==owner.Army && unit.Strength<before)
            {
                battle.Metrics.FriendlyFireHits++;
                battle.Emit("friendly_fire",owner,unit,point,.8,before-unit.Strength,$"Friendly {blast}");
            }
        }
        projectile.Position=point;
        projectile.Energy=0;
    }
    private double Surface(Vec2 point)=>Math.Max(battle.Terrain.Elevation(point),battle.Terrain.Environment.CrossingAt(point)?.Definition.Kind==CrossingKind.Bridge?double.NegativeInfinity:battle.Terrain.Environment.WaterHeight(point)??double.NegativeInfinity);
    private void GatherSoldierHits(Projectile shot, Vec2 from, double fromHeight, Vec2 to, double toHeight,
        bool obstructed)
    {
        var horizontal = to - from;
        double heightDelta = toHeight - fromHeight;
        foreach (var unit in battle.Units)
        {
            if (!unit.Active || unit.Id == shot.OwnerId || battle.RoundShotSoldiers(unit) is not { } march) continue;
            if (unit.Archetype.Category == UnitCategory.Artillery)
            {
                GatherBatteryHits(unit, march, from, fromHeight, to, toHeight, obstructed);
                continue;
            }
            double radius = march.AgentRadius;
            var bounds = new Bounds2(Math.Min(from.X, to.X) - radius, Math.Min(from.Y, to.Y) - radius,
                Math.Max(from.X, to.X) + radius, Math.Max(from.Y, to.Y) + radius);
            if (!march.SweptBounds.Overlaps(bounds)) continue;
            // Earlier combat in this tick may already have reduced strength.
            march.UpdateStrength();
            double height = unit.Archetype.Category == UnitCategory.Cavalry ? 3.0 : 1.95;
            for (int i = 0; i < march.Count; i++)
            {
                var centre = march.PositionAt(i);
                if (centre.X < bounds.MinX || centre.X > bounds.MaxX ||
                    centre.Y < bounds.MinY || centre.Y > bounds.MaxY) continue;
                battle.Metrics.ProjectileCollisionChecks++;
                double? entry = SoldierHit(from - centre, horizontal, radius,
                    fromHeight - battle.Terrain.Elevation(centre), heightDelta, height);
                if (entry is { } at && (!obstructed || at < 1 - 1e-9))
                    hits.Add((at, unit, HitKind.Soldier, march.IdentityAt(i)));
            }
        }
    }

    private void GatherBatteryHits(Regiment unit, FlexibleMarch march, Vec2 from, double fromHeight,
        Vec2 to, double toHeight, bool obstructed)
    {
        bool rocket = unit.Archetype.Weapon?.Id == "rocket";
        double radius = rocket ? .65 : .28;
        double height = rocket ? 3.0 : 1.95;
        double crewSpacing = rocket ? 2.3 / 2 : .9 / 3;
        double padding = 6 + unit.MaximumStrength * crewSpacing;
        var bounds = new Bounds2(Math.Min(from.X, to.X), Math.Min(from.Y, to.Y),
            Math.Max(from.X, to.X), Math.Max(from.Y, to.Y));
        if (!march.SweptBounds.Overlaps(new(bounds.MinX - padding, bounds.MinY - padding,
            bounds.MaxX + padding, bounds.MaxY + padding))) return;

        march.UpdateStrength();
        double dz = toHeight - fromHeight;
        for (int i = 0; i < unit.AvailableGuns; i++)
        {
            var centre = march.PositionAt(i);
            double facing = march.FacingAt(i);
            var equipment = new OrientedRect(centre + Vec2.Direction(facing) * (rocket ? -1.0 : .15),
                facing, rocket ? .9 : 1.84, rocket ? 3.2 : 3.3);
            battle.Metrics.ProjectileCollisionChecks++;
            if (OrientedRect.Segment(from, to, equipment) is not { } entry ||
                OrientedRect.Segment(to, from, equipment) is not { } reverse) continue;
            double z = fromHeight - battle.Terrain.Elevation(centre);
            if (ClipHeight(z, dz, rocket ? 2.2 : 1.45, ref entry, 1 - reverse) && (!obstructed || entry < 1 - 1e-9))
                hits.Add((entry, unit, HitKind.Gun, march.IdentityAt(i)));
        }
        foreach (var soldier in march.BatteryCrew() ?? [])
        {
            var centre = soldier.Position;
            if (centre.X < bounds.MinX - radius || centre.X > bounds.MaxX + radius ||
                centre.Y < bounds.MinY - radius || centre.Y > bounds.MaxY + radius) continue;
            battle.Metrics.ProjectileCollisionChecks++;
            if (SoldierHit(from - centre, to - from, radius, fromHeight - battle.Terrain.Elevation(centre), dz, height)
                is { } entry && (!obstructed || entry < 1 - 1e-9))
                hits.Add((entry, unit, HitKind.Crew, soldier.Identity));
        }
    }

    private static bool ClipHeight(double z, double dz, double height, ref double enter, double leave)
    {
        if (Math.Abs(dz) <= 1e-12) return z >= 0 && z <= height && enter <= leave;
        double bottom = -z / dz;
        double top = (height - z) / dz;
        enter = Math.Max(enter, Math.Min(bottom, top));
        leave = Math.Min(leave, Math.Max(bottom, top));
        return enter <= leave;
    }

    private static double? SoldierHit(Vec2 offset, Vec2 delta, double radius, double z, double dz, double height)
    {
        double enter = 0, leave = 1;
        double lengthSquared = delta.LengthSquared;
        double distance = offset.LengthSquared - radius * radius;
        if (lengthSquared > 1e-12)
        {
            double dot = offset.Dot(delta);
            double discriminant = dot * dot - lengthSquared * distance;
            if (discriminant < 0) return null;
            double root = Math.Sqrt(discriminant);
            enter = Math.Max(enter, (-dot - root) / lengthSquared);
            leave = Math.Min(leave, (-dot + root) / lengthSquared);
        }
        else if (distance > 0) return null;

        return ClipHeight(z, dz, height, ref enter, leave) ? enter : null;
    }

    public void AdvancePiece(Projectile p,double dt,bool terrainEnabled)
    {
        var t=battle.Terrain;var r=battle.Rules;var old=p.Position;double oldZ=p.Height,vertical=p.VerticalSpeed;
        var end=old+p.Velocity*dt;double endZ=oldZ+vertical*dt-.5*r.Gravity*dt*dt,ground=Surface(end);
        bool collision=endZ<=ground;double fraction=1;
        if(collision && (terrainEnabled || Explosive(p)))
        {
            double lo=0,hi=1;
            for(int i=0;i<16;i++){double f=(lo+hi)/2;var point=old+p.Velocity*(dt*f);double z=oldZ+vertical*dt*f-.5*r.Gravity*Math.Pow(dt*f,2);if(z<=Surface(point))hi=f;else lo=f;}
            fraction=hi;end=old+p.Velocity*(dt*fraction);ground=Surface(end);endZ=ground;
        }
        var structure = t.Environment.Buildings.Count == 0 ? null : t.BuildingHit(old, oldZ, end, endZ);
        bool woodland = terrainEnabled && t.Forests.Count > 0;
        double? trunk = woodland && !r.UsePythonArtilleryReference
            ? WoodlandTrees.FirstTrunk(t, r.Width, r.Height, old, oldZ, end, endZ)
            : null;
        bool hitTree = trunk is { } tree && tree < (structure?.Fraction ?? double.PositiveInfinity);
        double obstructionFraction = hitTree ? trunk!.Value : structure?.Fraction ?? 1;
        if (obstructionFraction < 1)
        {
            fraction *= obstructionFraction;
            end = old + (end - old) * obstructionFraction;
            endZ = oldZ + (endZ - oldZ) * obstructionFraction;
        }
        double travelled = Length(end-old);
        var middle = (old+end)*.5;
        double drag = woodland && (oldZ+endZ)/2 < t.Elevation(middle)+12
            ? t.ForestDensity(middle) * travelled * (r.UsePythonArtilleryReference ? .008 : r.ProjectileForestDrag)
            : 0;
        p.Distance+=travelled;p.Position=end;p.Height=endZ;p.VerticalSpeed=vertical-r.Gravity*dt*fraction;hits.Clear();
        bool roundShot = p.Type == "round_shot" && battle.UsesIndividualRoundShot;
        if (roundShot) GatherSoldierHits(p, old, oldZ, end, endZ, hitTree || structure is not null);
        foreach(var u in battle.Combat.SegmentCandidates(old,end))
        {
            if(!u.Active || u.Id==p.OwnerId || p.HitIds.Contains(u.Id))continue;
            if (roundShot && battle.RoundShotSoldiers(u) is not null) continue;
            battle.Metrics.ProjectileCollisionChecks++;
            if(OrientedRect.Segment(old,end,u.Rect)is not { } entry)continue;
            if ((hitTree || structure is not null) && entry >= 1 - 1e-9) continue;
            var point=old+(end-old)*entry;double z=oldZ+(endZ-oldZ)*entry;
            if(z<=t.Elevation(point)+3)hits.Add((entry,u,HitKind.Formation,-1));
        }
        hits.Sort((a,b) =>
        {
            int order = a.Entry.CompareTo(b.Entry);
            if (order != 0) return order;
            order = a.Unit.Id.CompareTo(b.Unit.Id);
            if (order != 0) return order;
            order = a.Kind.CompareTo(b.Kind);
            return order != 0 ? order : a.Identity.CompareTo(b.Identity);
        });
        if (Explosive(p))
        {
            if(hits.Count>0)Detonate(p,old+(end-old)*hits[0].Entry);
            else if(collision || hitTree || structure is not null)Detonate(p,end);
            return;
        }
        foreach(var hit in hits)
        {
            if(p.Type=="canister" && p.Distance-travelled+travelled*hit.Entry>105)continue;
            double impactEnergy = r.UsePythonArtilleryReference ? p.Energy : p.Energy * Math.Exp(-drag * hit.Entry);
            if (!r.UsePythonArtilleryReference && impactEnergy <= .15) break;
            var u=hit.Unit;
            if (!u.Active) continue;
            var march = battle.RoundShotSoldiers(u);
            if (hit.Kind == HitKind.Gun)
            {
                if (march?.DisableGun(hit.Identity) != true) continue;
                p.Energy *= .45;
                battle.Metrics.ProjectileHits++;
                var gunner = battle.Unit(p.OwnerId)!;
                battle.Emit("projectile_hit",gunner,u,old+(end-old)*hit.Entry,.8,0,$"Round shot {p.Id} disabled a gun of {u.Name}");
                continue;
            }
            bool individual = hit.Kind != HitKind.Formation;
            if (hit.Kind == HitKind.Soldier && march?.RemoveSoldier(hit.Identity) != true) continue;
            if (hit.Kind == HitKind.Crew && march?.RemoveCrew(hit.Identity) != true) continue;
            int losses=individual?1:(int)(Uniform(p.Type=="canister"?1:5,p.Type=="canister"?3:13)*impactEnergy*(u.Formation==Formation.Skirmish?.75:1));
            int before=u.Strength;var owner=battle.Unit(p.OwnerId)!;
            battle.Combat.Damage(u,losses,owner,(individual ? .65 : p.Type=="canister"?.6:5)*impactEnergy,p.Type);
            if (!individual) p.HitIds.Add(u.Id);
            p.Energy*=individual?.96:.75;battle.Metrics.ProjectileHits++;
            bool friendly=u.Army==p.Army;if(friendly && before>u.Strength)battle.Metrics.FriendlyFireHits++;
            battle.Emit(friendly?"friendly_fire":"projectile_hit",owner,u,old+(end-old)*hit.Entry,.8,before-u.Strength,$"{(p.Type=="canister"?"Canister":"Round shot")} {p.Id} struck {u.Name}{(friendly?" (friendly fire)":"")}");
            if(p.Type=="canister"){p.Energy=0;break;}
        }
        if (drag > 0) p.Energy *= Math.Exp(-drag);
        if (hitTree)
        {
            if (p.Energy > .15)
            {
                battle.Metrics.ProjectileTreeHits++;
                battle.Emit("projectile_tree", battle.Unit(p.OwnerId)!, null, end, 1, 0, $"Shot {p.Id} stopped by a tree");
            }
            p.Energy = 0;
            return;
        }
        if (structure is { } obstruction)
        {
            if (p.Energy > 0)
                battle.Emit("projectile_building", battle.Unit(p.OwnerId)!, null, end, 1, 0, $"Shot struck {obstruction.Id}");
            p.Energy = 0;
            return;
        }
        if(collision)
        {
            if(battle.Terrain.Environment.WaterHeight(end) is { } water && battle.Terrain.Environment.CrossingAt(end)?.Definition.Kind!=CrossingKind.Bridge && p.Height<=water+.02)
            {p.Energy=0;battle.Emit("projectile_water",battle.Unit(p.OwnerId)!,null,end,1,0,$"{p.Type}: water impact");return;}
            if(p.Type=="canister" || !r.UsePythonArtilleryReference && p.Energy<=.15){p.Energy=0;return;}
            p.Height=ground+(terrainEnabled?.01:0);var gradient=t.Gradient(end);double norm=Math.Sqrt(1+gradient.Dot(gradient));var normal=gradient*(-1/norm);double nz=1/norm;
            double dot=p.Velocity.Dot(normal)+p.VerticalSpeed*nz;
            if(dot<0){p.Velocity=p.Velocity*.78-normal*(1.26*dot);p.VerticalSpeed=p.VerticalSpeed*.78-nz*1.26*dot;}
            else {p.Velocity*=.78;p.VerticalSpeed=Math.Abs(p.VerticalSpeed)*.48;}
            p.Energy*=.72;p.Bounces++;battle.Metrics.ProjectileBounces++;
            battle.Emit("projectile_bounce",battle.Unit(p.OwnerId)!,null,p.Position,1,0,$"Round shot {p.Id}: ground impact/ricochet {p.Bounces}");
        }
    }
    public void Update()
    {
        bool terrain=!battle.Terrain.Empty;
        for(int i=0;i<shots.Count;)
        {
            var p=shots[i];int pieces=terrain || Explosive(p)?Math.Max(1,Math.Max((int)Math.Ceiling(Length(p.Velocity)*Rules.Dt/battle.Terrain.SampleStep(battle.Rules.ProjectileStep)),(int)Math.Ceiling(Rules.Dt/.025))):1;
            p.Age+=Rules.Dt;
            for(int j=0;j<pieces && p.Bounces<BounceLimit && p.Energy>.15;j++)AdvancePiece(p,Rules.Dt/pieces,terrain);
            if(p.Age<battle.Rules.ProjectileLifetime && (p.Type!="canister" || p.Distance<=105) && p.Bounces<BounceLimit && p.Energy>.15 && p.Position.X> -50 && p.Position.X<battle.Rules.Width+50 && p.Position.Y> -50 && p.Position.Y<battle.Rules.Height+50){i++;continue;}
            string ammunition=p.Type switch { "rocket"=>"Rocket", "shell"=>"Shell", "canister"=>"Canister", _=>"Round shot" };
            battle.Emit("projectile_end",battle.Unit(p.OwnerId)!,null,p.Position,.4,0,$"{ammunition} {p.Id} terminated");shots.RemoveAt(i);
        }
    }
    public void Clear()=>shots.Clear();
    public ProjectileSnapshot[] Snapshot()=>shots.Select(p=>new ProjectileSnapshot(p.Id,p.OwnerId,p.Army,p.Position,p.Velocity,p.Height,p.VerticalSpeed,p.Energy,p.Bounces,p.Age,p.Type)).ToArray();
}
