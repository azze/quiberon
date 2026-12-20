namespace Quiberon.Simulation;

internal sealed partial class FlexibleMarch
{
    private bool DryStep(Vec2 from,Vec2 to) =>
        terrain.Environment.FootpathWaterClear(from,to,unit.Archetype.Category,AgentRadius,crossings:false);

    // All decisions here are made when planning an order. The shared tick
    // loop only needs a lane lookup and the current position of each file.
    private CompanyLane?[]? PlanIndependentCrossings(Soldier[][] groups, (Vec2 Start, Vec2 End)[] centres,
        MarchNavigationGraph graph, IEnumerable<CrossingGeometry> crossings, Vec2[] slots, Vec2[][] paths)
    {
        var assigned = new CompanyLane?[CompanyCount];
        var lanes = new Dictionary<(CrossingGeometry,int),CompanyLane[]>();
        var candidates = new List<(CompanyLane Lane,double Cost)>();
        for (int i=0;i<groups.Length;i++)
        {
            var company = groups[i];
            var (start,end) = centres[i];
            // A company already on the destination bank has no reason to
            // return to a gate, even when the order names a bridge.
            if (company.All(s=>DryStep(s.Position,slots[s.Id]) && Clear(s.Position,slots[s.Id])))
            {
                foreach (var s in company) paths[s.Id]=[slots[s.Id]];
                continue;
            }

            candidates.Clear();
            var occupied = company.Select(s=>terrain.Environment.CrossingAt(s.Position))
                .FirstOrDefault(c=>c!=null);
            // A pond or a bend in the bank can interrupt a straight step
            // without actually separating the two positions by a river.
            if (occupied == null && RequiredCrossing == null && CompanySpine(graph,start,end) is { } dry &&
                BuildCompanyFiles(company,start,dry,slots,paths)) continue;
            foreach (var crossing in crossings)
            {
                if (occupied != null && occupied != crossing) continue;
                int direction = (end-crossing.Rect.Position).Dot(crossing.Direction)<0 ? -1 : 1;
                if (!lanes.TryGetValue((crossing,direction),out var strips))
                    lanes[(crossing,direction)] = strips = CrossingLanes(graph,crossing,direction);
                foreach (var lane in strips)
                {
                    double distance = (start-lane.Approach).Length+(end-lane.Runout).Length+
                        (lane.Runout-lane.Approach).Length;
                    // Preserve lateral order when a wide line funnels into
                    // adjacent lanes. Avoid crossing files on either bank.
                    if (unit.CompanyLine)
                    {
                        double lateral=(start-crossing.Rect.Position).Dot(crossing.Rect.Side);
                        double room=(crossing.Definition.Width-2*CompanyClearance)*.5;
                        double preferred=lateral*Math.Min(1,room/(1.5*LinePitch));
                        distance+=Math.Abs((lane.Entry-crossing.Entry).Dot(crossing.Rect.Side)-preferred);
                    }
                    // Prefer an open lane over joining a queue of twenty ranks.
                    foreach (var used in assigned) if (used == lane) distance += 24;
                    candidates.Add((lane,distance));
                }
            }

            int index=company[0].Company;
            foreach (var (lane,_) in candidates.OrderBy(pair=>pair.Cost))
            {
                if (occupied != null || company.Any(s=>(s.Position-lane.Approach).Dot(lane.Forward)>0))
                {
                    if (!ContinueCrossing(company,lane,slots,paths)) continue;
                }
                else
                {
                    var approach=graph.LanePath(start,lane.Approach,true);
                    var departure=graph.LanePath(end,lane.Runout,false);
                    if (approach==null || departure==null ||
                        !BuildCompanyFiles(company,start,[..approach,lane.Entry,lane.Exit,lane.Runout,..departure],slots,paths))
                        continue;
                }
                assigned[index]=lane;
                break;
            }
            if (assigned[index]==null) return null;
        }
        return assigned.Any(lane=>lane.HasValue) ? assigned : null;
    }

    // On a redirect the head and tail of one company can be on opposite
    // banks. Clip each file's shared route at its actual progress.
    private bool ContinueCrossing(Soldier[] company,CompanyLane lane,Vec2[] slots,Vec2[][] paths)
    {
        for (int i=0;i<company.Length;i++)
        {
            var s=company[i];
            var from=s.Position;
            var goal=slots[s.Id];
            if (DryStep(from,goal) && FindPath(from,goal) is { } dry)
            {
                paths[s.Id]=dry;
                continue;
            }

            var side=lane.Crossing.Rect.Side;
            var offset=side*((i%TravelFiles-1)*FileSpacing);
            var entry=lane.Entry+offset;
            var exit=lane.Exit+offset;
            if (lane.Crossing.Rect.Contains(from))
            {
                // Stay in the file actually occupied on the deck. A diagonal
                // shift to a newly assigned lane can clip the edge.
                exit=from+lane.Forward*(lane.Exit-from).Dot(lane.Forward);
                if (!Clear(from,exit) || FindPath(exit,goal) is not { } departure) return false;
                paths[s.Id]=[exit,..departure];
            }
            else
            {
                if (navigationGraph.LanePath(from,entry,true) is not { } approach ||
                    !Clear(entry,exit) || navigationGraph.LanePath(goal,exit,false) is not { } departure) return false;
                paths[s.Id]=[..approach,exit,..departure];
            }
        }
        return true;
    }
}
