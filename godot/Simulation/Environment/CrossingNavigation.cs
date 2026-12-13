namespace Quiberon.Simulation;

public sealed class NavigationState
{
    internal readonly List<(Vec2 Point,string Crossing)> Route=new();
    internal Vec2? Goal;
    internal CrossingGeometry? DirectFord;
    internal (double Width,double Depth) FordFootprint;
    internal Vec2? LocalDetour;
    internal int RetryDetour, RetryBridgeCourse;

    internal string? PreferredCrossing;
    internal double ReplanAt;
    internal bool AlignAtWaypoint;
    internal Vec2? BankGoal;
    public string CrossingId { get; internal set; }="";
    public string Status { get; internal set; }="";
    internal int BankSince, BankSeen = -2, BankDirection;
    internal string WaitingBridge = "";
    public bool Waiting { get; internal set; }
    public IReadOnlyList<Vec2> Waypoints=>Route.Select(p=>p.Point).ToArray();
}
public readonly record struct EnvironmentalPose(Vec2 Position,double Facing,Formation Formation,bool Compact,double Cohesion);
/// <summary>Distance-only crossing graph and footprint-based passage access.</summary>
public sealed class CrossingNavigation(BattleSimulation battle)
{
    private BattleEnvironment Environment=>battle.Terrain.Environment;
    private sealed record Passage(string Crossing, int Direction, double Offset, Vec2 Entry, Vec2 Exit,
        double Width, double Depth, bool Started=false, bool Admitted=false);
    private readonly Dictionary<int,Passage> passages=new();
    private const int DirectionWaitTicks = 80; // Eight simulated seconds.
    private readonly Dictionary<(string Bridge,int Army),int> lastDirection = new();
    private readonly Dictionary<int,EnvironmentalPose> safe=new();
    public IReadOnlyDictionary<string,int[]> Occupants => Environment.Crossings
        .Select(c=>(c.Definition.Id, Units:battle.Units.Where(u=>u.Active && OrientedRect.Touching(c.Rect,u.Rect,0)).Select(u=>u.Id).ToArray()))
        .Where(c=>c.Units.Length>0).ToDictionary(c=>c.Id,c=>c.Units,StringComparer.Ordinal);
    internal IReadOnlyList<Vec2> Waypoints(Regiment unit)
    {
        var nav=unit.Navigation;
        if(nav.DirectFord is not null && nav.Goal is { } goal)
            return nav.LocalDetour is { } bend ? [bend,goal] : [goal];
        return passages.ContainsKey(unit.Id)
            ? nav.Route.Select(step=>PassageDestination(unit,step)).ToArray()
            : nav.Waypoints;
    }
    public long Plans { get; private set; }
    public void Begin()
    {
        if(!Environment.HasMovementObstacles)return;
        foreach(var u in battle.Units)if(u.Active)safe[u.Id]=Pose(u);
        foreach(var (id,passage) in passages.ToArray())
        {
            var unit=battle.Unit(id);
            if(unit?.Active!=true || unit.Navigation.Route.All(p=>p.Crossing!=passage.Crossing))
                passages.Remove(id);
            else if((unit.Width!=passage.Width || unit.Depth!=passage.Depth) &&
                Environment.Passable(unit.Rect,unit.Archetype.Category,false))
                passages.Remove(id);
        }
    }
    public EnvironmentalPose Before(Regiment u)=>safe.TryGetValue(u.Id,out var value)?value:Pose(u);
    public static EnvironmentalPose Pose(Regiment u)=>new(u.Position,u.Facing,u.Formation,u.TransitCompact,u.Cohesion);
    public bool Active(Regiment u)=>u.Navigation.Route.Count>0 || u.Navigation.CrossingId!="";
    private static double CompactWidth(Regiment u)=>u.Archetype.Category==UnitCategory.Infantry?Formations.Get(Formation.Column).Width:12;
    internal static bool Fits(Regiment u,CrossingGeometry c)=>c.Permits(u.Archetype.Category) &&
        (u.Width+.5<=c.Definition.Width || CompactWidth(u)+.5<=c.Definition.Width &&
            (u.Archetype.Category!=UnitCategory.Infantry || u.Archetype.Formations.Contains(Formation.Column)));
    // A preferred crossing constrains only its own river, allowing other rivers
    // on a multi-river route to retain their ordinary compatible connections.
    private bool Preferred(Regiment u,CrossingGeometry c)=>u.Order.ViaCrossing is null ||
        Environment.Crossings.FirstOrDefault(x=>x.Definition.Id==u.Order.ViaCrossing) is not { } preferred ||
        preferred.Definition.RiverId!=c.Definition.RiverId || preferred.Definition.Id==c.Definition.Id;
    private bool DryLink(Regiment u,Vec2 a,Vec2 b)
    {
        if((a-b).Length<.1)return true;double angle=Vec2.AngleTo(a,b);
        return Environment.Swept(new(a,angle,u.Width,u.Depth),new(b,angle,u.Width,u.Depth),u.Archetype.Category,false);
    }
    private Vec2 BankApproach(Regiment u, CrossingGeometry crossing, int side)
    {
        var direction = crossing.Direction * side;
        var bank = side < 0 ? crossing.Entry : crossing.Exit;
        double diameter = 2 * (u.Rect.Radius + 2);
        double heading = Vec2.AngleTo(crossing.Entry, crossing.Exit);
        foreach (double setback in new[] { 8, 16, 24, 32, 46 })
        {
            var point = bank + direction * setback;
            if (MovementSystem.InCircleBounds(point, diameter / 2, battle.Rules) &&
                Environment.Passable(new(point, heading, diameter, diameter), u.Archetype.Category, false))
                return point;
        }
        return bank + direction * 46;
    }
    private bool Inside(Vec2 p)=>p.X>=1 && p.Y>=1 && p.X<=battle.Rules.Width-1 && p.Y<=battle.Rules.Height-1;
    private bool Plan(Regiment u,Vec2 goal)
    {
        Plans++;var nav=u.Navigation;nav.Route.Clear();nav.Goal=goal;nav.ReplanAt=battle.Time+3;nav.PreferredCrossing=u.Order.ViaCrossing;
        var banks = Environment.Crossings.SelectMany(c => new[] { BankApproach(u,c,-1), BankApproach(u,c,1) }).ToArray();
        int bankCount = banks.Length;
        var points = banks.Concat(ObstacleCorners(u)).Append(u.Position).Append(goal).ToArray();
        var occupied = Environment.CrossingAt(u.Position);
        bool inWater = occupied is not null && !Environment.Passable(u.Rect, u.Archetype.Category, false);
        int count=points.Length,start=count-2,end=count-1;
        var costs=Enumerable.Repeat(double.PositiveInfinity,count).ToArray();var previous=Enumerable.Repeat(-1,count).ToArray();var via=new string[count];var visited=new bool[count];costs[start]=0;
        for(int pass=0;pass<count;pass++)
        {
            int current=-1;for(int i=0;i<count;i++)if(!visited[i] && (current<0 || costs[i]<costs[current]))current=i;
            if(current<0 || double.IsPositiveInfinity(costs[current]))break;if(current==end)break;visited[current]=true;
            for(int next=0;next<count;next++)
            {
                if(next==current || visited[next] || !Inside(points[next]))continue;
                string crossing="";bool permitted;
                if(current<bankCount && next<bankCount && current/2==next/2 && current%2!=next%2)
                {
                    var c=Environment.Crossings[current/2];crossing=c.Definition.Id;
                    permitted=Fits(u,c) && Preferred(u,c);
                }
                else if(next==end && Environment.CrossingAt(goal) is { } targetCross && current<bankCount && targetCross==Environment.Crossings[current/2])
                {crossing=targetCross.Definition.Id;permitted=Fits(u,targetCross) && Preferred(u,targetCross);}
                else if(current==start && inWater)
                {
                    crossing=occupied!.Definition.Id;
                    permitted=next<bankCount && Environment.Crossings[next/2]==occupied &&
                        u.Rect.Forward.Dot((points[next]-u.Position).Normalized)>.8 &&
                        Environment.Swept(u.Rect,new(points[next],u.Facing,u.Width,u.Depth),u.Archetype.Category);
                }
                else permitted=DryLink(u,points[current],points[next]);
                if(!permitted)continue;
                double distance=(points[next]-points[current]).Length;
                double cost=costs[current]+distance*(crossing.Length>0 && Environment.Crossings.First(c=>c.Definition.Id==crossing).Definition.Kind==CrossingKind.Ford?2:1);
                if(cost+1e-8<costs[next]){costs[next]=cost;previous[next]=current;via[next]=crossing;}
            }
        }
        if(previous[end]<0)return false;
        var route=new List<int>();for(int n=end;n!=start;n=previous[n])route.Add(n);route.Reverse();
        foreach(int n in route)nav.Route.Add((points[n],via[n]??""));
        return true;
    }
    private IEnumerable<Vec2> ObstacleCorners(Regiment u)
    {
        double clearance = u.Rect.Radius + 6;
        foreach (var building in Environment.Buildings)
        {
            var box = new OrientedRect(building.Position, building.Facing, building.Width + 2 * clearance, building.Length + 2 * clearance);
            for (int i = 0; i < 4; i++) yield return box.Corner(i);
        }
        foreach (var pond in Environment.Ponds)
        {
            var bounds = Bounds2.Of(pond.Points, clearance);
            foreach (double x in new[] { bounds.MinX, bounds.MaxX })
                foreach (double y in new[] { bounds.MinY, bounds.MaxY })
                    yield return new(x, y);
        }
    }
    private Vec2 ObstacleEscape(Regiment u)
    {
        var nav=u.Navigation;if(nav.BankGoal is { } goal && (goal-u.Position).Length>4)return goal;
        var away=Environment.Farm.ClearanceDirection(u.Rect)??Environment.ClosestBankAway(u.Position)??new(1,0);var along=new Vec2(-away.Y,away.X);
        Vec2 best=u.Position;double score=double.NegativeInfinity;
        foreach(int sign in new[]{1,-1})
        {
            var p=u.Position+along*(sign*90);p=new(Math.Clamp(p.X,2,battle.Rules.Width-2),Math.Clamp(p.Y,2,battle.Rules.Height-2));
            if(!DryLink(u,u.Position,p))continue;var threat=battle.Unit(u.LastAttackerId??-1);double value=threat is null?-Math.Min(p.Y,battle.Rules.Height-p.Y):(p-threat.Position).Length;
            if(value>score){score=value;best=p;}
        }
        nav.BankGoal=best;u.RoutHeading=(best-u.Position).Normalized;return best;
    }
    internal CrossingGeometry? OnBridge(Regiment unit) =>
        Environment.CrossingAt(unit.Position) is { Definition.Kind: CrossingKind.Bridge } bridge ? bridge : null;

    internal void ResetRoute(Regiment unit)
    {
        var nav=unit.Navigation;
        nav.Route.Clear();
        passages.Remove(unit.Id);
        nav.Goal=null;
        nav.ReplanAt=0;
        nav.DirectFord=null;
        nav.LocalDetour=null;
        nav.WaitingBridge="";
        nav.CrossingId="";
    }

    public Vec2? Destination(Regiment u,Vec2? requested,bool mayReverse)
    {
        if(!Environment.HasMovementObstacles)return requested;
        var nav=u.Navigation;nav.Waiting=false;nav.AlignAtWaypoint=false;
        bool onDeck = passages.TryGetValue(u.Id,out var courseInUse) && courseInUse.Started &&
            !Environment.Passable(u.Rect, u.Archetype.Category, false);
        if(requested is null && onDeck && u.Order.Kind is not (OrderKind.Hold or OrderKind.AboutTurn) && u.AboutTurnTicks==0 && nav.DirectFord is null && u.CombatState!=CombatState.Melee &&
            Environment.Crossings.Any(c=>c.Definition.Id==nav.CrossingId && c.Definition.Kind==CrossingKind.Bridge))
            requested=nav.Goal; // Clear the crossing before stopping.
        if(u.AboutTurnTicks>0)return null;
        if(requested is null)
        {
            ResetRoute(u);
            if(OnBridge(u) is { } stopped)
            {
                nav.CrossingId=stopped.Definition.Id;
                nav.Status="Holding on bridge";
            }
            else
            {
                nav.Status="";
                TryRestore(u);
            }
            return null;
        }
        var goal=new Vec2(Math.Clamp(requested.Value.X,1,battle.Rules.Width-1),Math.Clamp(requested.Value.Y,1,battle.Rules.Height-1));
        var bridge=OnBridge(u);
        if(mayReverse && bridge is not null && ReverseOnBridge(u,bridge,goal))return null;
        if(bridge is { } deck && deck.Rect.Contains(goal))
        {
            var offset=goal-u.Position;
            var heading=Vec2.AngleTo(u.Position,goal);
            bool arrived=offset.Length<1;
            if(arrived || u.Rect.Forward.Dot(offset)>0 &&
                Environment.Swept(u.Rect,new(goal,heading,u.Width,u.Depth),u.Archetype.Category,true,deck))
            {
                ResetRoute(u);
                nav.CrossingId=deck.Definition.Id;
                nav.Status=arrived ? "Holding on bridge" : "Moving to position on bridge";
                return arrived ? null : goal;
            }
        }
        bool changedFordOrder=nav.PreferredCrossing!=u.Order.ViaCrossing || nav.Goal!=goal;
        if(nav.DirectFord is { } direct)
        {
            if(!changedFordOrder && nav.FordFootprint==(u.Width,u.Depth) && (goal-u.Position).Length>1 &&
                OrientedRect.Segment(u.Position,goal,direct.Rect,u.Rect.Radius) is not null)
                return FordSteer(u,direct,goal);
            nav.DirectFord=null;nav.LocalDetour=null;nav.CrossingId="";
        }
        if(onDeck && changedFordOrder && Environment.Crossings.Any(c=>c.Definition.Id==nav.CrossingId && c.Definition.Kind==CrossingKind.Ford))
        {
            nav.Route.Clear();passages.Remove(u.Id);nav.LocalDetour=null;nav.ReplanAt=0;onDeck=false;
        }
        if(!onDeck && (nav.PreferredCrossing!=u.Order.ViaCrossing || nav.Goal is { } old && (old-goal).Length>25))
        {
            nav.Route.Clear();
            passages.Remove(u.Id);
            nav.LocalDetour=null;nav.WaitingBridge="";
            nav.ReplanAt=0;
        }
        if(nav.Route.Count==0)
        {
            foreach(var ford in Environment.Crossings)
            {
                if(ford.Definition.Kind!=CrossingKind.Ford || !Preferred(u,ford) || !ford.Permits(u.Archetype.Category) ||
                    OrientedRect.Segment(u.Position,goal,ford.Rect) is null)continue;
                var heading=Vec2.AngleTo(u.Position,goal);
                var end=new OrientedRect(goal,heading,u.Width,u.Depth);
                bool reversing=false;
                if(!Environment.Swept(u.Rect,end,u.Archetype.Category,true,ford))
                {
                    var aligned=new OrientedRect(u.Position,heading,u.Width,u.Depth);
                    if(!mayReverse || !Environment.Swept(aligned,end,u.Archetype.Category,true,ford) ||
                        !MovementSystem.TryAboutTurnTowards(u,heading,Environment))continue;
                    reversing=true;
                }
                nav.DirectFord=ford;nav.FordFootprint=(u.Width,u.Depth);nav.Goal=goal;nav.PreferredCrossing=u.Order.ViaCrossing;
                nav.CrossingId=ford.Definition.Id;
                if(!reversing)return FordSteer(u,ford,goal);
                nav.Status="About-turn in ford";
                return null;
            }
            var occupied = Environment.Crossings.FirstOrDefault(c=>OrientedRect.Touching(u.Rect,c.Rect,0));
            if(occupied is not null && !Environment.Passable(u.Rect,u.Archetype.Category,false))
            {
                // Recover from the actual wet footprint, including after combat erased a route.
                int direction = u.Rect.Forward.Dot(occupied.Direction) < 0 ? -1 : 1;
                var bank = BankApproach(u,occupied,direction);
                nav.Goal=goal;
                nav.Route.Add((bank,occupied.Definition.Id));

                // Only the exit is committed. Replan the land leg from that bank.
            }
        }
        if(nav.Route.Count==0)
        {
            double angle=Vec2.AngleTo(u.Position,goal);
            if(Environment.Swept(u.Rect,new(goal,angle,u.Width,u.Depth),u.Archetype.Category,false))
            {nav.CrossingId="";nav.Status="";TryRestore(u);return goal;}
            if(nav.Goal is { } last && (last-goal).Length<20 && battle.Time<nav.ReplanAt)
            {nav.Status=BlockedRoute();return u.State==MoraleState.Routing?ObstacleEscape(u):null;}
            if(!Plan(u,goal)){nav.Status=BlockedRoute();return u.State==MoraleState.Routing?ObstacleEscape(u):null;}
        }
        while(nav.Route.Count>0 && ((PassageDestination(u,nav.Route[0])-u.Position).Length<WaypointTolerance(nav) || CanLeaveLanding(u)))
        {
            var reached=nav.Route[0];nav.Route.RemoveAt(0);
            if(reached.Crossing.Length>0){passages.Remove(u.Id);nav.CrossingId="";nav.LocalDetour=null;}
        }
        if(nav.Route.Count==0)
        {
            nav.Goal=null;nav.CrossingId="";TryRestore(u);
            return Environment.Swept(u.Rect,new(goal,Vec2.AngleTo(u.Position,goal),u.Width,u.Depth),u.Archetype.Category,false)
                ? goal : null;
        }
        var step=nav.Route[0];nav.CrossingId=step.Crossing;
        if(step.Crossing.Length==0)
        {
            var approaching = nav.Route.Count>1 ? Environment.Crossings.FirstOrDefault(c=>c.Definition.Id==nav.Route[1].Crossing) : null;
            nav.Status=approaching is null ? "Detouring around an obstacle" : "Approaching crossing entry";
            if(approaching is null)return step.Point;
            if((u.Position-step.Point).Length<120 && u.TransitionLeft<=0 && u.Width+.5<=approaching.Definition.Width)
            {
                if(!passages.TryGetValue(u.Id,out var course))
                {
                    course=ChooseCourse(u,approaching,step.Point,nav.Route[1].Point,false);
                    if(course is not null)passages[u.Id]=course;
                }
                if(course is not null)
                {
                    nav.CrossingId=approaching.Definition.Id;
                    if(nav.WaitingBridge==course.Crossing && NearMouth(u,approaching,course))
                        NoteWait(u,approaching,course.Direction);
                    var opposing=OpposingTraffic(u,approaching,course);
                    if(opposing is not null && NearMouth(u,approaching,course))
                    {
                        NoteWait(u,approaching,course.Direction);
                        return YieldAtBank(u,approaching,opposing.Id);
                    }
                    return course.Entry;
                }
            }
            return step.Point;
        }
        var crossing=Environment.Crossings.First(c=>c.Definition.Id==step.Crossing);
        if(!Prepare(u,crossing)){nav.Waiting=true;return null;}
        if(!passages.TryGetValue(u.Id,out var passage))
        {
            bool wet=!Environment.Passable(u.Rect,u.Archetype.Category,false);
            passage=ChooseCourse(u,crossing,u.Position,step.Point,wet);
            if(passage is null){nav.Waiting=true;nav.Status="Bank edge blocks formation";return null;}
            passages[u.Id]=passage;
        }
        if(nav.WaitingBridge==crossing.Definition.Id && NearMouth(u,crossing,passage))
            NoteWait(u,crossing,passage.Direction);
        if(!passage.Started)
        {
            var opposite=OpposingTraffic(u,crossing,passage);
            if(opposite is not null && NearMouth(u,crossing,passage))
            {
                NoteWait(u,crossing,passage.Direction);
                return YieldAtBank(u,crossing,opposite.Id);
            }
            var heading=Vec2.AngleTo(u.Position,passage.Exit);
            var aligned=new OrientedRect(u.Position,heading,u.Width,u.Depth);
            // Any approach pose that fits the corridor can enter. Very narrow
            // oblique decks may still require centring and turning on dry ground.
            bool fitsPath=Environment.Swept(aligned,new(passage.Exit,heading,u.Width,u.Depth),u.Archetype.Category);
            double lateralError=Math.Abs((u.Position-passage.Entry).Dot(crossing.Rect.Side));
            bool needsCentre=lateralError>(crossing.Definition.Width-u.Width)*.3;
            if((u.Position-passage.Entry).Length>8 || (!fitsPath || needsCentre) && (u.Position-passage.Entry).Length>.2)
            {
                nav.AlignAtWaypoint=true;
                nav.Status="Approaching usable crossing width";
                return passage.Entry;
            }
            if(u.Rect.Extent(crossing.Rect.Side)*2+.2>crossing.Definition.Width ||
                Math.Abs(Vec2.AngleDelta(u.Facing,heading))>Math.Clamp((crossing.Definition.Width-u.Width-.2)/(2*u.Depth),.004,.26))
            {
                nav.Status="Turning formation at the bank";
                if(!mayReverse || nav.WaitingBridge.Length>0 || !MovementSystem.TryAboutTurnTowards(u,heading,Environment))
                    MovementSystem.TurnTo(u,heading);
                return null;
            }
            passage=passage with {Started=true};
            passages[u.Id]=passage;
        }
        if(crossing.Definition.Kind==CrossingKind.Bridge && !passage.Admitted)
        {
            var opposite=OpposingTraffic(u,crossing,passage);
            if(opposite is not null && NearMouth(u,crossing,passage))
            {
                NoteWait(u,crossing,passage.Direction);
                passages[u.Id]=passage with {Started=false};
                return YieldAtBank(u,crossing,opposite.Id);
            }
            if(DeckGap(u,crossing,passage.Direction)<=5)
            {
                var blocker=BridgeBlocker(u,crossing,passage);
                if(blocker is not null)
                {
                    NoteWait(u,crossing,passage.Direction);
                    if(Parked(blocker) && TryPassAlongside(u,crossing,passage,blocker) is { } beside)
                        return beside;
                    if(blocker.Navigation.WaitingBridge==step.Crossing)
                    {
                        passages[u.Id]=passage with {Started=false};
                        return YieldAtBank(u,crossing,blocker.Id);
                    }
                    nav.Waiting=true;nav.Status=$"Waiting at bridge for regiment {blocker.Id}";
                    return null;
                }
                lastDirection[(step.Crossing,u.Army)]=passage.Direction;
                passages[u.Id]=passage with {Admitted=true};
                nav.WaitingBridge="";
            }
        }
        nav.Status=crossing.Definition.Kind==CrossingKind.Ford?"Fording: reduced speed and cohesion":"Crossing bridge";
        if(u.Archetype.Category==UnitCategory.Cavalry && u.CavalryState==CavalryState.Charging)battle.Cavalry.Cancel(u,"Crossing requires a compact marching formation");
        if(u.InfantryCharging)battle.InfantryCharges.Cancel(u);
        if(crossing.Definition.Kind==CrossingKind.Ford)return FordSteer(u,crossing,passage.Exit);
        return crossing.Definition.Width>2*u.Width+3 ? SteerAroundParked(u,crossing,passage.Exit) : passage.Exit;
    }
    private bool ReverseOnBridge(Regiment unit,CrossingGeometry bridge,Vec2 goal)
    {
        double advance=(goal-unit.Position).Dot(bridge.Direction);
        double facing=unit.Rect.Forward.Dot(bridge.Direction);
        if(Math.Abs(advance)<1 || advance*facing>=0)return false;

        // Use the planned bank landing rather than turning straight towards a
        // possibly off-axis destination beyond the water.
        var exit=bridge.Rect.Contains(goal) ? goal : BankApproach(unit,bridge,advance>0?1:-1);
        var course=ChooseCourse(unit,bridge,unit.Position,exit,true);
        if(course is null || !MovementSystem.TryAboutTurnTowards(unit,Vec2.AngleTo(unit.Position,course.Exit),Environment))
            return false;
        ResetRoute(unit);
        unit.Navigation.CrossingId=bridge.Definition.Id;
        unit.Navigation.Status="About-turn on bridge";
        return true;
    }

    private Vec2 FordSteer(Regiment u,CrossingGeometry ford,Vec2 goal)
    {
        var nav=u.Navigation;
        nav.Status="Crossing shallow ground";
        if(Environment.Fording(u))
        {
            if(u.CavalryState==CavalryState.Charging)battle.Cavalry.Cancel(u,"Fording requires a marching formation");
            if(u.InfantryCharging)battle.InfantryCharges.Cancel(u);
        }
        return SteerAroundParked(u,ford,goal);
    }
    private Vec2 SteerAroundParked(Regiment u,CrossingGeometry crossing,Vec2 goal)
    {
        var nav=u.Navigation;
        if(nav.LocalDetour is { } detour)
        {
            if((detour-u.Position).Length>2)return detour;
            nav.LocalDetour=null;
        }
        if(battle.Tick<nav.RetryDetour)return goal;
        nav.RetryDetour=battle.Tick+10;
        var delta=goal-u.Position;
        if(delta.Length<2)return goal;
        var forward=delta.Normalized;
        var side=new Vec2(-forward.Y,forward.X);
        var ahead=u.Position+forward*Math.Min(delta.Length,u.Rect.Radius*2+30);
        foreach(var f in battle.Units)
        {
            if(f==u || !f.Active || f.Army!=u.Army || f.Speed>.1 ||
                OrientedRect.Segment(u.Position,ahead,f.Rect,u.Rect.Extent(side)+1) is null)continue;
            var direction=(u.Position-f.Position).Dot(side)>=0?1:-1;
            foreach(var sign in new[]{direction,-direction})
            {
                var offset=f.Rect.Extent(side)+u.Rect.Radius+3;
                var point=f.Position+side*(sign*offset);
                var pose=new OrientedRect(point,Vec2.AngleTo(u.Position,point),u.Width,u.Depth);
                if(!Inside(point) || OrientedRect.Segment(u.Position,point,f.Rect,u.Rect.Extent(side)) is not null ||
                    !Environment.Swept(u.Rect,pose,u.Archetype.Category,true,crossing) ||
                    !Environment.Swept(pose,new(goal,Vec2.AngleTo(point,goal),u.Width,u.Depth),u.Archetype.Category,true,crossing))continue;
                nav.LocalDetour=point;
                return point;
            }
        }
        return goal;
    }

    private bool CanLeaveLanding(Regiment unit)
    {
        // A local detour can clear the far bank beside the planned landing.
        // Continuing to the next dry waypoint avoids marching back into its blocker.
        var route=unit.Navigation.Route;
        if(route.Count<2 || route[0].Crossing.Length==0 || route[1].Crossing.Length!=0 ||
            !passages.TryGetValue(unit.Id,out var course) || !course.Started)return false;
        var c=Environment.Crossings.First(c=>c.Definition.Id==course.Crossing);
        if((unit.Position-c.Rect.Position).Dot(c.Direction)*course.Direction<c.Definition.Length/2 ||
            !Environment.Passable(unit.Rect,unit.Archetype.Category,false))return false;
        var next=route[1].Point;
        return Environment.Swept(unit.Rect,new(next,Vec2.AngleTo(unit.Position,next),unit.Width,unit.Depth),unit.Archetype.Category,false);
    }

    private static double WaypointTolerance(NavigationState nav) =>
        nav.Route.Count>1 && nav.Route[0].Crossing.Length==0 && nav.Route[1].Crossing.Length>0 ? 5 : 2.5;
    private Vec2 PassageDestination(Regiment unit, (Vec2 Point,string Crossing) step)
    {
        if(!passages.TryGetValue(unit.Id,out var passage))return step.Point;
        if(passage.Crossing==step.Crossing)return passage.Exit;
        var route=unit.Navigation.Route;
        return step.Crossing.Length==0 && route.Count>1 && route[1].Crossing==passage.Crossing ? passage.Entry : step.Point;
    }

    // A course is private steering guidance. No course grants right of way.
    private Passage? ChooseCourse(Regiment unit,CrossingGeometry crossing,Vec2 approach,Vec2 exit,bool wet)
    {
        var side=crossing.Rect.Side;
        var center=crossing.Rect.Position;
        int direction=(exit-approach).Dot(crossing.Direction)<0?-1:1;
        double current=(unit.Position-center).Dot(side);
        double range=Math.Max(0,(crossing.Definition.Width-unit.Width)/2-.35);
        double preferred=Math.Clamp(current,-range,range);
        if(range<3 || unit.TransitCompact && range<unit.Width)preferred=0;
        else if(Math.Abs(preferred)<1)preferred=direction*range;
        var offsets=new List<double>{preferred,0,range,-range};
        var nearby=battle.Units.Where(f=>f!=unit && f.Active && f.Army==unit.Army &&
            (OrientedRect.Touching(f.Rect,crossing.Rect,4) ||
            Parked(f) && OrientedRect.Touching(f.Rect,new(exit,crossing.Rect.Facing,crossing.Definition.Width,unit.Depth),1))).ToArray();
        foreach(var f in nearby)
        {
            double lateral=(f.Position-center).Dot(side);
            double space=f.Rect.Extent(side)+unit.Width/2+2;
            offsets.Add(lateral+space);offsets.Add(lateral-space);
        }
        Passage? fallback=null;
        foreach(double offset in offsets)
        {
            if(Math.Abs(offset)>range)continue;
            var entry=wet ? unit.Position : approach+side*(offset-(approach-center).Dot(side));
            var end=crossing.Rect.Contains(exit) && crossing.Definition.Kind==CrossingKind.Bridge
                ? exit : exit+side*(offset-(exit-center).Dot(side));
            // A travelling column can be longer than its formation at planning time.
            // Leave the whole rear rank room to turn on the landing.
            if (!crossing.Rect.Contains(exit))
            {
                var landing=BankApproach(unit,crossing,direction);
                double extra=(landing-end).Dot(crossing.Direction)*direction;
                if(extra>0)end+=crossing.Direction*(extra*direction);
            }
            double heading=Vec2.AngleTo(entry,end);
            if(!Inside(entry) || !Inside(end) || !wet && !DryLink(unit,unit.Position,entry) ||
                !Environment.Swept(new(entry,heading,unit.Width,unit.Depth),new(end,heading,unit.Width,unit.Depth),unit.Archetype.Category))
                continue;
            var course=new Passage(crossing.Definition.Id,direction,offset,entry,end,unit.Width,unit.Depth,wet,
                wet && crossing.Definition.Kind==CrossingKind.Bridge);
            fallback??=course;
            if(!nearby.Any(f=>Math.Abs((f.Position-center).Dot(side)-offset)<f.Rect.Extent(side)+unit.Width/2+1))return course;
        }
        return fallback;
    }

    private static bool NearMouth(Regiment unit,CrossingGeometry crossing,Passage course) =>
        (unit.Position-course.Entry).Length < unit.Rect.Radius+crossing.Definition.Width/2+20;

    // Signed distance from the leading rank to its bank end of the actual deck.
    private static double DeckGap(Regiment u,CrossingGeometry c,int direction) =>
        -(u.Position-c.Rect.Position).Dot(c.Direction)*direction-c.Definition.Length/2-u.Rect.Extent(c.Direction);

    private void NoteWait(Regiment u,CrossingGeometry c,int direction)
    {
        var nav=u.Navigation;
        if(nav.WaitingBridge!=c.Definition.Id || nav.BankDirection!=direction || nav.BankSeen<battle.Tick-1)
            nav.BankSince=battle.Tick;
        nav.WaitingBridge=c.Definition.Id;nav.BankSeen=battle.Tick;nav.BankDirection=direction;
    }

    private bool Conflicts(Regiment candidate,Regiment u,CrossingGeometry c,Passage course) =>
        Math.Abs((candidate.Position-c.Rect.Position).Dot(c.Rect.Side)-course.Offset) <
            candidate.Rect.Extent(c.Rect.Side)+u.Width/2+1;

    private Regiment? OpposingTraffic(Regiment u,CrossingGeometry c,Passage course)
    {
        if(c.Definition.Kind!=CrossingKind.Bridge)return null;
        return battle.Units.FirstOrDefault(f=>f.Active && f.Army==u.Army && f!=u && Conflicts(f,u,c,course) &&
            passages.TryGetValue(f.Id,out var other) && other.Crossing==course.Crossing && other.Admitted &&
            other.Direction!=course.Direction && (OrientedRect.Touching(f.Rect,c.Rect,0) ||
                DeckGap(f,c,other.Direction) is >=0 and <=5));
    }

    private Vec2? TryPassAlongside(Regiment u,CrossingGeometry c,Passage current,Regiment blocker)
    {
        if(c.Definition.Width<u.Width+2*blocker.Rect.Extent(c.Rect.Side)+3 ||
            u.Navigation.RetryBridgeCourse>battle.Tick || !Environment.Passable(u.Rect,u.Archetype.Category,false))return null;
        u.Navigation.RetryBridgeCourse=battle.Tick+20;
        var approach=BankApproach(u,c,-current.Direction);
        var alternate=ChooseCourse(u,c,approach,current.Exit,false);
        if(alternate is null || Conflicts(blocker,u,c,alternate))return null;
        passages[u.Id]=alternate;
        u.Navigation.Status=$"Taking clear space beside regiment {blocker.Id}";
        return alternate.Entry;
    }

    private static bool Parked(Regiment f) => f.Speed<.05 &&
        (f.Order.Kind is OrderKind.Hold or OrderKind.Reserve ||
         f.Order.Kind==OrderKind.Move && f.Order.Destination is { } goal && (goal-f.Position).Length<1);

    private Regiment? BridgeBlocker(Regiment u,CrossingGeometry c,Passage course)
    {
        // Leave landing room for friends already across. Enemies still engage normally.
        var landing=new OrientedRect(course.Exit,c.Rect.Facing,u.Width,u.Depth);
        foreach(var f in battle.Units)
            if(f!=u && f.Active && f.Army==u.Army && Parked(f) &&
                (OrientedRect.Touching(landing,f.Rect,1) || OnBridge(f)==c &&
                 Conflicts(f,u,c,course) && (f.Position-u.Position).Dot(c.Direction)*course.Direction>0 &&
                 (f.Position-u.Position).Dot(c.Direction)*course.Direction<(course.Exit-u.Position).Dot(c.Direction)*course.Direction))
                return f;

        if(!lastDirection.TryGetValue((course.Crossing,u.Army),out int last) || last!=course.Direction)return null;
        return battle.Units.FirstOrDefault(f=>f!=u && f.Active && f.Army==u.Army &&
            f.Navigation.WaitingBridge==course.Crossing && f.Navigation.BankDirection!=course.Direction &&
            f.Navigation.BankSeen>=battle.Tick-1 && battle.Tick-f.Navigation.BankSince>=DirectionWaitTicks &&
            u.Width+f.Width+3>c.Definition.Width);
    }

    private Vec2? YieldAtBank(Regiment u,CrossingGeometry c,int blocker)
    {
        var nav=u.Navigation;
        nav.Waiting=true;nav.AlignAtWaypoint=false;
        nav.Status=$"Waiting off the exit for regiment {blocker}";
        var side=c.Rect.Side;
        double clearance=u.Rect.Radius+c.Definition.Width/2+12;
        double lateral=(u.Position-c.Rect.Position).Dot(side);
        if(Math.Abs(lateral)>=clearance-1)return null;
        foreach(int sign in new[]{lateral<0?-1:1,lateral<0?1:-1})
        {
            var point=u.Position+side*(sign*clearance-lateral);
            if(MovementSystem.InCircleBounds(point,u.Rect.Radius+1,battle.Rules) && DryLink(u,u.Position,point))return point;
        }
        return null;
    }
    private string BlockedRoute()=>Environment.Rivers.Count>0?"No reachable compatible crossing":"No clear route around impassable terrain";
    private bool Prepare(Regiment u,CrossingGeometry c)
    {
        if(u.TransitionLeft>0){u.Navigation.Status="Forming crossing column";return false;}
        if(u.Width+.5<=c.Definition.Width)return true;
        if(u.Archetype.Category==UnitCategory.Infantry)
        {
            if(u.PlayerFormationPinned && u.Formation!=Formation.Column){u.Navigation.Status="Crossing too narrow: order column formation";return false;}
            if(!u.Archetype.Formations.Contains(Formation.Column)){u.Navigation.Status="Formation cannot use crossing";return false;}
            battle.ChangeFormation(u,Formation.Column);u.Navigation.Status="Reforming into column before crossing";return false;
        }
        u.TransitTarget=true;u.TransitionLeft=4;u.Cohesion=Math.Max(0,u.Cohesion-6);u.Navigation.Status="Forming compact travelling column";return false;
    }
    private void TryRestore(Regiment u)
    {
        if(!u.TransitCompact || OnBridge(u) is not null || u.TransitTarget is not null || u.TransitionLeft>0 || Environment.InRiver(u.Position))return;
        double width=u.Archetype.Category==UnitCategory.Cavalry?40:28,depth=18;
        if(Environment.Passable(new(u.Position,u.Facing,width,depth),u.Archetype.Category,false))
        {u.TransitTarget=false;u.TransitionLeft=4;u.Navigation.Status="Reforming after crossing";}
    }
    public void Constrain(Regiment u,EnvironmentalPose before)
    {
        if(!Environment.HasMovementObstacles)return;
        var from=new OrientedRect(before.Position,before.Facing,Width(u,before),Depth(u,before));
        bool clearGround=Environment.Swept(from,u.Rect,u.Archetype.Category);
        bool changed=u.Position!=before.Position || u.Facing!=before.Facing || u.Width!=from.Width || u.Depth!=from.Depth;
        Regiment? blocker=null;
        bool friendBlocks=clearGround && changed &&
            Environment.Crossings.Any(c=>OrientedRect.Touching(c.Rect,u.Rect,0) &&
                (blocker=battle.Units.FirstOrDefault(f=>f.Id!=u.Id && f.Active && f.Army==u.Army &&
                    OrientedRect.Touching(u.Rect,f.Rect,0) &&
                    OrientedRect.IntersectionArea(u.Rect,f.Rect)>OrientedRect.IntersectionArea(from,f.Rect)+1e-6)) is not null);
        if(clearGround && !friendBlocks){safe[u.Id]=Pose(u);return;}
        u.Position=before.Position;u.Facing=before.Facing;u.Formation=before.Formation;u.TransitCompact=before.Compact;u.Cohesion=before.Cohesion;u.Speed=0;u.Velocity=Vec2.Zero;u.ChargeMomentum=0;u.ChargeDistance=0;
        if(friendBlocks)
        {
            u.Navigation.Waiting=true;u.Navigation.Status=$"Waiting for spacing behind regiment {blocker!.Id}";
            safe[u.Id]=Pose(u);return;
        }
        var buildingAway = Environment.Farm.ClearanceDirection(u.Rect);
        u.Navigation.Status=buildingAway is not null?"Building blocks footprint; backing for clearance":"Bank/bridge edge blocks footprint; backing for clearance";
        // A bounded backwards/sideways clearance step avoids turn-in-place locks
        // at a bank. It is a real swept displacement, never a teleport.
        if((buildingAway??Environment.ClosestBankAway(u.Position)) is { } away)
        {
            var p=u.Position+away*(u.Archetype.Speed*.35*Rules.Dt);var rect=new OrientedRect(p,u.Facing,u.Width,u.Depth);
            if(Inside(p) && Environment.Swept(u.Rect,rect,u.Archetype.Category,false))
            {u.Velocity=(p-u.Position)/Rules.Dt;u.Position=p;u.Speed=u.Velocity.Value.Length;}
        }
        safe[u.Id]=Pose(u);
    }
    private static double Width(Regiment u,EnvironmentalPose p)=>p.Compact?12:u.Archetype.Category==UnitCategory.Infantry?Formations.Get(p.Formation).Width:u.Archetype.Category==UnitCategory.Cavalry?40:28;
    private static double Depth(Regiment u,EnvironmentalPose p)=>p.Compact?(u.Archetype.Category==UnitCategory.Cavalry?60:42):u.Archetype.Category==UnitCategory.Infantry?Formations.Get(p.Formation).Depth:18;
    public void FinalGuard()
    {
        if(!Environment.HasMovementObstacles)return;
        foreach(var u in battle.Units)if(u.Active && !battle.UsesSharedMarch(u.Id) && safe.TryGetValue(u.Id,out var pose))Constrain(u,pose);
    }
}
