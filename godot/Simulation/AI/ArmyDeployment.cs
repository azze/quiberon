namespace Quiberon.Simulation;

public sealed record DeploymentArea(int Army,Vec2 Min,Vec2 Max)
{
    internal bool Contains(OrientedRect footprint)
    {
        for (int i=0;i<4;i++)
        {
            var point=footprint.Corner(i);
            if (point.X<Min.X || point.X>Max.X || point.Y<Min.Y || point.Y>Max.Y) return false;
        }
        return true;
    }

    internal Vec2 Clamp(Vec2 point,double marginX,double marginY) => new(
        ClampAxis(point.X,Min.X,Max.X,marginX),ClampAxis(point.Y,Min.Y,Max.Y,marginY));

    private static double ClampAxis(double value,double min,double max,double margin) =>
        max-min>margin*2 ? Math.Clamp(value,min+margin,max-margin) : (min+max)*.5;
}

internal static partial class AiDeployment
{
    private enum Duty { Line, Screen, Cavalry, Battery }
    private sealed record Slot(Regiment Unit,Duty Duty,Vec2 Centre,Vec2 Forward,Vec2 Focus,Formation Formation,int SearchRadius=4);

    private static void PlaceArmies(ScenarioDefinition scenario,Regiment[] units,TerrainMap terrain,
        HashSet<int> placed,List<Regiment> batteries)
    {
        if (scenario.AiDeploymentAreas is not { Length: >0 } areas) return;
        var definitions=scenario.Units.ToDictionary(u=>u.Id);
        var directives=(scenario.Mission?.Directives??[]).ToDictionary(d=>d.UnitId);
        var fixedPosts=(scenario.Mission?.Assignments??[]).Where(a=>a.DeployAtPost)
            .SelectMany(a=>a.Units??[]).ToHashSet();
        foreach (var area in areas.OrderBy(a=>a.Army))
        {
            if (!area.Min.Finite || !area.Max.Finite || area.Min.X<0 || area.Min.Y<0 ||
                area.Max.X>scenario.Width || area.Max.Y>scenario.Height ||
                area.Max.X-area.Min.X<35 || area.Max.Y-area.Min.Y<35)
                throw new ArgumentException("Invalid AI deployment bounds.");
            if (!scenario.AiArmies.Contains(area.Army)) continue;
            var ready=units.Where(u=>u.Army==area.Army && u.Effective && !u.NonCombatant &&
                !placed.Contains(u.Id) && !fixedPosts.Contains(u.Id) &&
                CanReposition(definitions[u.Id]) &&
                directives.GetValueOrDefault(u.Id) is not ({ Arrival: >0 } or { Condition: not null } or { Convoy:true }))
                .OrderBy(u=>u.Id).ToArray();
            if (ready.Length==0) continue;

            var slots=PlanSlots(scenario,area,ready,units,terrain.Environment);
            // Unplaced regiments reserve their original footprints so every failed placement can safely fall back.
            foreach (var slot in slots)
            {
                var position=FindPosition(slot,area,units,terrain);
                if (position is null) continue;
                var u=slot.Unit;
                u.Position=position.Value;
                u.Facing=Facing(slot,u.Position);
                u.Formation=slot.Formation;
                placed.Add(u.Id);
                if (slot.Duty==Duty.Battery) batteries.Add(u);
            }
        }
    }

    private static IEnumerable<Slot> PlanSlots(ScenarioDefinition scenario,DeploymentArea area,Regiment[] ready,
        Regiment[] units,BattleEnvironment terrain)
    {
        var objective=scenario.Mission?.Objectives.FirstOrDefault(o=>!o.Optional);
        var focus=objective?.Position??new(scenario.Width*.5,scenario.Height*.5);
        double direction=(area.Min.X+area.Max.X)*.5<scenario.Width*.5 ? 1 : -1;
        if (objective is { Type:"convoy", Units:{ } convoy })
        {
            var escorted=units.Where(u=>u.Army==area.Army && convoy.Contains(u.Id)).ToArray();
            if (escorted.Length>0) focus=new(escorted.Average(u=>u.Position.X),escorted.Average(u=>u.Position.Y));
        }
        Vec2 forward=new(direction,0);
        bool defend=scenario.AiStrategies.GetValueOrDefault(area.Army)=="hold_the_line" ||
            objective is { Type:"hold" or "delay" } && objective.Army==area.Army ||
            objective is { Type:"capture" } && objective.Army!=area.Army;
        var formed=ready.Where(u=>u.Archetype.Category==UnitCategory.Infantry && !u.Archetype.Skirmisher).ToArray();
        var body=formed.Length>0 ? formed : ready;
        var origin=new Vec2(body.Average(u=>u.Position.X),body.Average(u=>u.Position.Y));
        var desired=area.Clamp(focus-forward*(defend ? 15 : Math.Max(105,(objective?.Radius??70)+45)),42,78);
        // Most maps reserve the authored starting distance. Reorganize the formation
        // locally before attempting a larger advance after contact.
        double advance=objective?.Type is "rescue" or "convoy" ? 25 : 55;
        var centre=origin+new Vec2(Math.Clamp(desired.X-origin.X,-advance,advance),
            Math.Clamp(desired.Y-origin.Y,-100,100));
        var crossing=scenario.Mission?.CrossingAssault;
        if (crossing?.Army==area.Army)
        {
            // Prefer a short compatible approach. Contact after Start can change this route.
            var route=crossing.Routes.Select(r=>(Route:r,Geometry:terrain.Crossings.FirstOrDefault(c=>c.Definition.Id==r.Crossing)))
                .Where(r=>r.Geometry is not null && ready.Any(u=>crossing.Units.Contains(u.Id) && CrossingNavigation.Fits(u,r.Geometry)))
                .OrderBy(r=>(r.Route.Landing-focus).Length+r.Geometry!.Definition.Length/r.Geometry.Speed+
                    ready.Min(u=>(u.Position-r.Route.Assembly).Length)*.65)
                .ThenBy(r=>r.Route.Crossing,StringComparer.Ordinal).FirstOrDefault();
            if (route.Geometry is { } geometry)
            {
                forward=(route.Route.Landing-route.Route.Assembly).Dot(geometry.Direction)>=0 ? geometry.Direction : geometry.Direction*-1;
                centre=route.Route.Assembly;
                var members=crossing.Units.Order().ToArray();
                foreach (var u in ready.Where(u=>members.Contains(u.Id) && CrossingNavigation.Fits(u,geometry) &&
                    u.Archetype.Category==UnitCategory.Infantry))
                {
                    var formation=geometry.Definition.Kind==CrossingKind.Bridge && u.Archetype.Formations.Contains(Formation.Column)
                        ? Formation.Column : u.Formation;
                    yield return new(u,Duty.Line,TacticalAi.CrossingAssemblySlot(centre,forward,Array.IndexOf(members,u.Id)),
                        forward,route.Route.Landing,formation);
                }
                ready=ready.Where(u=>!members.Contains(u.Id) || !CrossingNavigation.Fits(u,geometry) ||
                    u.Archetype.Category!=UnitCategory.Infantry).ToArray();
            }
        }

        var side=new Vec2(-forward.Y,forward.X);
        var line=ready.Where(u=>u.Archetype.Category==UnitCategory.Infantry && !u.Archetype.Skirmisher)
            .OrderBy(u=>u.Position.Dot(side)).ThenBy(u=>u.Id).ToArray();
        bool assembleForAssault=scenario.Mission?.Assignments?.Any(a=>a.Army==area.Army && a.Kind=="assault")==true;
        int lanes=Math.Max(1,Math.Min(6,(int)((area.Max.Y-area.Min.Y)/75)));
        int width=Math.Min(lanes,line.Length);
        for (int i=0;i<line.Length;i++)
        {
            var u=line[i];
            var approach=scenario.Mission?.Directives?.FirstOrDefault(d=>d.UnitId==u.Id);
            if (approach is { Waypoints.Length: >0 } && (approach.Waypoints[0]-u.Position).Length>40)
            {
                var waypoint=approach.Waypoints[0];
                var heading=(waypoint-u.Position).Normalized;
                yield return new(u,Duty.Line,u.Position+heading*20,heading,waypoint,u.Formation,1);
                continue;
            }
            if (objective?.Type=="rescue")
            {
                // Preserve the opening space between the separated party and its pursuers.
                yield return new(u,Duty.Line,u.Position+forward*12,forward,focus,u.Formation,1);
                continue;
            }
            double lateral=(i%lanes-(width-1)*.5)*85;
            double depth=Math.Clamp((u.Position-origin).Dot(forward)*.35,-25,25)-i/lanes*55;
            var formation=assembleForAssault && u.Archetype.Formations.Contains(Formation.Column) &&
                (focus-u.Position).Length>360 ? Formation.Column : u.Formation;
            yield return new(u,Duty.Line,centre+side*lateral+forward*depth,forward,focus,formation);
        }
        var supports=ready.Except(line).OrderBy(u=>u.Archetype.Category==UnitCategory.Artillery ? 0 : 1).ToArray();
        int guns=0,horses=0,screens=0;
        int cavalry=ready.Count(u=>u.Archetype.Category==UnitCategory.Cavalry);
        foreach (var u in supports)
        {
            var duty=u.Archetype.Category switch
            {
                UnitCategory.Artillery=>Duty.Battery,
                UnitCategory.Cavalry=>Duty.Cavalry,
                _=>Duty.Screen
            };
            double halfFront=Math.Clamp(width*37.5,35,160);
            int index=duty switch { Duty.Battery=>guns++,Duty.Cavalry=>horses++,_=>screens++ };
            double flank=duty==Duty.Cavalry && cavalry==1
                ? ((u.Position-centre).Dot(side)<0 ? -1 : 1)
                : (index%2==0 ? 1 : -1);
            double depth=duty switch { Duty.Battery=>40,Duty.Cavalry=>95,_=>8 };
            double lateral=halfFront+(duty==Duty.Battery ? 25 : 45)+index/2*40;
            var station=centre-forward*depth+side*(lateral*flank);
            int search=4;
            if (duty==Duty.Battery &&
                scenario.Mission?.Directives?.Any(d=>d.UnitId==u.Id && d.Waypoints.Length>0)==true)
            {
                var offset=station-u.Position;
                station=u.Position+offset.Normalized*Math.Min(32,offset.Length);
                search=1;
            }
            yield return new(u,duty,station,forward,focus,u.Formation,search);
        }
    }

    private static double Facing(Slot slot,Vec2 point) =>
        slot.Duty==Duty.Battery && (slot.Focus-point).LengthSquared>1 ? Vec2.AngleTo(point,slot.Focus) :
            Math.Atan2(slot.Forward.Y,slot.Forward.X);

    private static Vec2? FindPosition(Slot slot,DeploymentArea area,Regiment[] units,TerrainMap terrain)
    {
        var u=slot.Unit;
        double width=(u.UsesCompanies || u.Archetype.Category==UnitCategory.Infantry) ? u.Footprint(slot.Formation).Width : u.Width;
        double depth=(u.UsesCompanies || u.Archetype.Category==UnitCategory.Infantry) ? u.Footprint(slot.Formation).Depth : u.Depth;
        var facing=Facing(slot,slot.Centre);
        var rect=new OrientedRect(slot.Centre,facing,width,depth);
        var centre=area.Clamp(slot.Centre,rect.Extent(new(1,0))+1,rect.Extent(new(0,1))+1);
        double best=double.PositiveInfinity;
        Vec2? position=null;
        // Search around each assigned slot. This runs before tick zero, with a fixed budget per regiment.
        for (int y=-slot.SearchRadius;y<=slot.SearchRadius;y++)
        for (int x=-slot.SearchRadius;x<=slot.SearchRadius;x++)
        {
            var point=centre+new Vec2(x*20,y*20);
            if (point==u.Position) continue;
            facing=Facing(slot,point);
            var footprint=new OrientedRect(point,facing,width,depth);
            if (!area.Contains(footprint) || units.Any(other=>other!=u && other.Active && OrientedRect.Touching(footprint,other.Rect,7))) continue;
            double slope=terrain.Gradient(point).Length;
            double forest=terrain.ForestDensity(point);
            double score=(point-centre).Length+.05*(point-u.Position).Length+slope*130;
            score+=slot.Duty switch { Duty.Battery=>forest*145,Duty.Cavalry=>forest*65,Duty.Screen=>-forest*32,_=>forest*18 };
            if (score>=best || !terrain.Environment.Passable(footprint,u.Archetype.Category,crossings:false)) continue;
            var approach=new OrientedRect(u.Position,facing,width,depth);
            if (!terrain.Environment.DryDeploymentApproach(approach,footprint,u.Archetype.Category)) continue;
            if (slot.Duty==Duty.Battery)
            {
                var sight=terrain.Visibility(point,slot.Focus);
                score+=sight.Reason is "ridge" or "building" ? 65 : 0;
                score+=sight.Vegetation*.8;
                score+=units.Any(f=>f!=u && f.Army==u.Army && f.Effective &&
                    OrientedRect.Segment(point,slot.Focus,f.Rect) is not null) ? 65 : 0;
            }
            if (score>=best) continue;
            best=score;
            position=point;
        }
        return position;
    }
}
