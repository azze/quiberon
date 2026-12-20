namespace Quiberon.Simulation;

/// <summary>Immutable scenario geometry and weather. No scene nodes or RNG.</summary>
public sealed class BattleEnvironment
{
    public IReadOnlyList<RiverDefinition> Rivers { get; }
    public IReadOnlyList<CrossingGeometry> Crossings { get; }
    public IReadOnlyList<RoadDefinition> Roads { get; }
    public IReadOnlyList<DefenceDefinition> Defences { get; }
    public IReadOnlyList<BuildingDefinition> Buildings { get; }
    public IReadOnlyList<WheatFieldDefinition> WheatFields { get; }
    public IReadOnlyList<HedgerowDefinition> Hedgerows { get; }
    public IReadOnlyList<PondDefinition> Ponds { get; }
    public IReadOnlyList<WaterPolygon> Water { get; }
    public WeatherDefinition Weather { get; }
    public bool Legacy { get; }
    public long GeometryQueries { get; private set; }
    private readonly FeatureGrid<WaterPolygon> waterGrid;
    private readonly FeatureGrid<(WaterPolygon Water,RiverDefinition River)>? bankGrid;
    private readonly FeatureGrid<(WaterPolygon Water,RiverDefinition River)>? gradedBanks;
    private readonly FeatureGrid<(RoadDefinition Road,Vec2 A,Vec2 B)> roadGrid;
    private readonly FeatureGrid<DefenceDefinition> defenceGrid;
    internal FarmTerrain Farm { get; }
    internal bool HasRaisedBanks => bankGrid is not null || gradedBanks is not null;
    public bool HasMovementObstacles => Water.Count > 0 || Buildings.Count > 0;
    public EnvironmentDefinition Definition=>new(1,Rivers.ToArray(),Crossings.Select(c=>c.Definition).ToArray(),Roads.ToArray(),Defences.ToArray(),Weather,
        Buildings.Count == 0 ? null : Buildings.ToArray(), WheatFields.Count == 0 ? null : WheatFields.ToArray(),
        Hedgerows.Count == 0 ? null : Hedgerows.ToArray(), Ponds.Count == 0 ? null : Ponds.ToArray());
    public BattleEnvironment(EnvironmentDefinition? definition=null)
    {
        var d=definition??new();if(d.Version!=1)throw new ArgumentException("Unsupported terrain.environment version.");
        Rivers=Array.AsReadOnly((d.Rivers??[]).Select(r=>r with{Points=Array.AsReadOnly(r.Points.ToArray()),Widths=r.Widths is null?null:Array.AsReadOnly(r.Widths.ToArray())}).ToArray());
        Roads=Array.AsReadOnly((d.Roads??[]).Select(r=>r with{Points=Array.AsReadOnly(r.Points.ToArray())}).ToArray());
        Defences=Array.AsReadOnly((d.Defences??[]).ToArray());Weather=d.Weather??new();
        var buildings = d.Buildings?.ToArray() ?? [];
        var fields = d.WheatFields?.Select(f=>f.Points is null?f:f with { Points=Array.AsReadOnly(EnvironmentGeometry.ValidateOutline(f.Points)) }).ToArray() ?? [];
        var hedgerows = (d.Hedgerows ?? []).Select(h => h with { Points = Array.AsReadOnly(h.Points.ToArray()) }).ToArray();
        Buildings = Array.AsReadOnly(buildings);
        WheatFields = Array.AsReadOnly(fields);
        Hedgerows = Array.AsReadOnly(hedgerows);
        var ids=new HashSet<string>(StringComparer.Ordinal);
        void Id(string id){if(string.IsNullOrWhiteSpace(id) || id.Length>96 || id.Any(char.IsControl) || !ids.Add(id))throw new ArgumentException("Environmental IDs must be printable, stable and unique.");}
        void Path(IReadOnlyList<Vec2> points,double width){if(points.Count is <2 or >256 || !double.IsFinite(width) || width is <1 or >300 || points.Any(p=>!p.Finite || Math.Abs(p.X)>10000 || Math.Abs(p.Y)>10000) || points.Zip(points.Skip(1)).Any(p=>(p.First-p.Second).Length<.1))throw new ArgumentException("Invalid environmental polyline or width.");}
        static bool ValidPlot(Vec2 p, double facing, double width, double length, double max) =>
            p.Finite && Math.Abs(p.X) <= 10000 && Math.Abs(p.Y) <= 10000 &&
            double.IsFinite(facing + width + length) && width >= 2 && width <= max && length >= 2 && length <= max;
        foreach (var building in buildings)
        {
            Id(building.Id);
            if (!ValidPlot(building.Position, building.Facing, building.Width, building.Length, 75) ||
                !double.IsFinite(building.WallHeight + building.RoofHeight) || building.WallHeight is < 2 or > 18 ||
                building.RoofHeight is < 0 or > 10 || !Enum.IsDefined(building.Kind))
                throw new ArgumentException("Invalid farm building geometry.");
        }
        foreach (var field in fields)
        {
            Id(field.Id);
            if(field.Points is { } outline)
            {
                var bounds=Bounds2.Of(outline);
                if(bounds.MaxX-bounds.MinX>300 || bounds.MaxY-bounds.MinY>300)
                    throw new ArgumentException("A wheat field outline must fit within 300 × 300 m.");
            }
            if (!ValidPlot(field.Position, field.Facing, field.Width, field.Length, 300) ||
                !double.IsFinite(field.MusketExposure) || field.MusketExposure is < .90 or > 1)
                throw new ArgumentException("Invalid wheat field geometry or cover.");
        }
        foreach (var hedge in hedgerows)
        {
            Id(hedge.Id);
            Path(hedge.Points, hedge.Width);
            if (hedge.Width > 12 || !double.IsFinite(hedge.Height + hedge.MusketExposure) ||
                hedge.Height is < .4 or > 1.65 || hedge.MusketExposure is < .90 or > 1)
                throw new ArgumentException("Invalid low hedgerow geometry or cover.");
        }
        Farm = new(buildings, fields, hedgerows);
        foreach(var r in Rivers)
        {
            Id(r.Id);Path(r.Points,r.Width);
            if(!double.IsFinite(r.WaterHeight+r.Depth) || Math.Abs(r.WaterHeight)>200 || r.Depth is <.5 or >10)
                throw new ArgumentException("Invalid river elevation/depth.");
            if(!double.IsFinite(r.BankHeight+r.BankWidth) || r.BankHeight is <0 or >12 || r.BankWidth is <8 or >100)
                throw new ArgumentException("Invalid raised riverbank geometry.");
            if(!double.IsFinite(r.FlowSpeed) || r.FlowSpeed is <0 or >20 ||
                r.Widths is { } widths && (widths.Count!=r.Points.Count || widths.Any(w=>!double.IsFinite(w) || w is <1 or >300)))
                throw new ArgumentException("Invalid river widths or flow speed.");
        }
        foreach(var r in Roads){Id(r.Id);Path(r.Points,r.Width);if(!Enum.IsDefined(r.Surface) || !double.IsFinite(r.Multiplier) || r.Multiplier is <.8 or >1.15)throw new ArgumentException("Invalid road surface modifier.");}
        foreach(var f in Defences){Id(f.Id);if(!f.Position.Finite || Math.Abs(f.Position.X)>10000 || Math.Abs(f.Position.Y)>10000 || !double.IsFinite(f.Facing+f.Width+f.Depth+f.ProtectionDepth+f.MusketExposure+f.ChargeResistance) || f.Width is <2 or >500 || f.Depth is <.5 or >15 || f.ProtectionDepth is <2 or >60 || f.MusketExposure is <.35 or >1 || f.ChargeResistance is <.35 or >1 || !Enum.IsDefined(f.Kind))throw new ArgumentException("Invalid defensive position.");}
        if(!Enum.IsDefined(Weather.Type) || !double.IsFinite(Weather.VisibilityLimit+Weather.InfantryWetSpeed+Weather.CavalryWetSpeed+Weather.ArtilleryWetSpeed+Weather.FirearmReload+Weather.ArtilleryReload+Weather.WetDisorder) || Weather.VisibilityLimit is <40 or >2000 || Weather.InfantryWetSpeed is <.6 or >1 || Weather.CavalryWetSpeed is <.6 or >1 || Weather.ArtilleryWetSpeed is <.5 or >1 || Weather.FirearmReload is <1 or >1.3 || Weather.ArtilleryReload is <1 or >1.2 || Weather.WetDisorder is <1 or >1.5)throw new ArgumentException("Invalid weather parameters.");
        var pieces=new List<WaterPolygon>();
        foreach(var r in Rivers)for(int i=1;i<r.Points.Count;i++)
        {
            double a=(r.Widths?[i-1]??r.Width)/2, b=(r.Widths?[i]??r.Width)/2;
            pieces.Add(new(r.Id,EnvironmentGeometry.Capsule(r.Points[i-1],r.Points[i],a,b),r.WaterHeight));
        }
        var ponds = d.Ponds ?? [];
        var validatedPonds = new List<PondDefinition>();
        foreach (var pond in ponds)
        {
            Id(pond.Id);
            if (pond.Points.Count is < 3 or > 64 || pond.Points.Any(p => !p.Finite || Math.Abs(p.X) > 10000 || Math.Abs(p.Y) > 10000) ||
                !double.IsFinite(pond.WaterHeight) || Math.Abs(pond.WaterHeight) > 200)
                throw new ArgumentException("Invalid pond geometry.");
            var hull = EnvironmentGeometry.Hull(pond.Points);
            if (hull.Length != pond.Points.Count) throw new ArgumentException("Pond shoreline must be convex.");
            var points = Array.AsReadOnly(hull);
            validatedPonds.Add(pond with { Points = points });
            pieces.Add(new(pond.Id, points, pond.WaterHeight, IsPond: true));
        }
        Ponds = validatedPonds.AsReadOnly();
        Water=Array.AsReadOnly(pieces.ToArray());waterGrid=new(pieces.ToArray(),p=>Bounds2.Of(p.Points));
        var raisedBanks=Rivers.Where(r=>r.BankHeight>0 && r.SmoothBanks != true)
            .SelectMany(r=>pieces.Where(p=>!p.IsPond && p.RiverId==r.Id).Select(p=>(Water:p,River:r))).ToArray();
        if(raisedBanks.Length>0)
            bankGrid=new(raisedBanks,b=>Bounds2.Of(b.Water.Points,b.River.BankWidth));
        var graded = Rivers.Where(r => r.SmoothBanks == true)
            .SelectMany(r => pieces.Where(p => p.RiverId == r.Id).Select(p => (Water:p, River:r))).ToArray();
        if (graded.Length > 0)
            gradedBanks = new(graded, b => Bounds2.Of(b.Water.Points,b.River.BankWidth));
        var crossings=new List<CrossingGeometry>();
        foreach(var original in d.Crossings??[])
        {
            var c=original with{Permitted=original.Permitted is null?null:Array.AsReadOnly(original.Permitted.ToArray())};Id(c.Id);
            var river=Rivers.FirstOrDefault(r=>r.Id==c.RiverId)??throw new ArgumentException("Crossing references an unknown river.");
            if(!c.Position.Finite || Math.Abs(c.Position.X)>10000 || Math.Abs(c.Position.Y)>10000 || !double.IsFinite(c.Facing+c.Length+c.Width+(c.Speed??1)+c.CohesionPerMetre+(c.SurfaceHeight??0)) || c.Length is <5 or >600 || c.Width is <2 or >200 || c.Speed is <.1 or >1 || c.CohesionPerMetre is <0 or >1 || !Enum.IsDefined(c.Kind) || !Enum.IsDefined(c.FordDepth) || c.Permitted?.Any(p=>!Enum.IsDefined(p))==true || c.Permitted is {Count:0})throw new ArgumentException("Invalid crossing geometry/permissions.");
            var axis=Vec2.Direction(c.Facing);var entry=c.Position-axis*c.Length/2;var exit=c.Position+axis*c.Length/2;
            if(!InRiver(c.Position,c.RiverId) || InRiver(entry,c.RiverId) || InRiver(exit,c.RiverId))throw new ArgumentException("A crossing must span its river, with both endpoints on dry banks.");
            double surface=c.SurfaceHeight??(river.WaterHeight+(c.Kind==CrossingKind.Bridge?.55:-.15));
            if(Math.Abs(surface-river.WaterHeight)>5)throw new ArgumentException("Crossing surface must be within 5 m of water level.");
            crossings.Add(new(c,new(c.Position,c.Facing,c.Width,c.Length),entry,exit,surface));
        }
        Crossings=Array.AsReadOnly(crossings.ToArray());
        var segments=new List<(RoadDefinition,Vec2,Vec2)>();foreach(var r in Roads)for(int i=1;i<r.Points.Count;i++)segments.Add((r,r.Points[i-1],r.Points[i]));
        roadGrid=new(segments.ToArray(),s=>Bounds2.Of(new[]{s.Item2,s.Item3},s.Item1.Width/2));
        defenceGrid=new(Defences.ToArray(),f=>Bounds2.Of(EnvironmentGeometry.Corners(new(f.Position,f.Facing,f.Width,f.ProtectionDepth*2+f.Depth))));
        Legacy=!HasMovementObstacles && WheatFields.Count==0 && Hedgerows.Count==0 && Roads.Count==0 && Defences.Count==0 && Weather.Type==WeatherType.Clear;
    }
    public bool InRiver(Vec2 p,string? river=null)
    {GeometryQueries++;return waterGrid.Query(new(p.X,p.Y,p.X,p.Y)).Any(w=>!w.IsPond && (river is null || w.RiverId==river) && EnvironmentGeometry.Contains(w.Points,p));}
    public bool InWater(Vec2 p) => WaterHeight(p) is not null;
    public double? WaterHeight(Vec2 p) => WaterAt(p)?.Height;
    private WaterPolygon? WaterAt(Vec2 p, bool riversOnly = false)
    {
        foreach (var water in waterGrid.Query(new(p.X,p.Y,p.X,p.Y)))
            if ((!riversOnly || !water.IsPond) && EnvironmentGeometry.Contains(water.Points,p)) return water;
        return null;
    }
    public CrossingGeometry? CrossingAt(Vec2 p)
    {
        foreach(var crossing in Crossings)
            if(crossing.Rect.Contains(p))return crossing;
        return null;
    }
    public double Elevation(Vec2 p,double baseline)
    {
        if(Rivers.Count==0)return baseline;
        var crossing=CrossingAt(p);if(crossing?.Definition.Kind==CrossingKind.Bridge)return crossing.SurfaceHeight;
        var water = WaterAt(p, riversOnly:true);
        if (water != null && crossing != null) return crossing.SurfaceHeight;
        if (gradedBanks != null && GradedElevation(p, baseline, water?.RiverId) is { } elevation) return elevation;
        if (water == null) return baseline + RaisedBank(p);
        return water.Height - Rivers.First(r => r.Id == water.RiverId).Depth;
    }
    private double? GradedElevation(Vec2 point, double baseline, string? wetRiver)
    {
        RiverDefinition? nearest = null;
        double best = double.PositiveInfinity;
        foreach (var (water, river) in gradedBanks!.Query(new(point.X,point.Y,point.X,point.Y)))
        {
            if (wetRiver != null && water.RiverId != wetRiver) continue;
            var polygon = water.Points;
            bool inside = wetRiver != null && EnvironmentGeometry.Contains(polygon,point);
            if (wetRiver != null && !inside) continue;
            double squared = double.PositiveInfinity;
            for (int i = 0; i < polygon.Count; i++)
            {
                var closest = EnvironmentGeometry.Closest(point,polygon[i],polygon[(i+1)%polygon.Count]);
                squared = Math.Min(squared,(point-closest).LengthSquared);
            }
            // Overlapping river segments share a bed: an internal cap is never a new shoreline.
            double distance = Math.Sqrt(squared) * (inside ? -1 : 1);
            if (distance < best && distance < river.BankWidth) { best = distance; nearest = river; }
        }
        if (nearest is null) return null;
        if (best < 0)
        {
            double shelf = Math.Clamp(nearest.Width * .2, 1, 12);
            return nearest.WaterHeight - nearest.Depth * SmoothStep(-best / shelf);
        }
        double t = best / nearest.BankWidth;
        double blend = SmoothStep(t);
        double crest = 16*t*t*(1-t)*(1-t) * nearest.BankHeight;
        return nearest.WaterHeight + (baseline-nearest.WaterHeight)*blend +
            GradeAtCrossings(point,nearest,crest);
    }

    private double RaisedBank(Vec2 point)
    {
        if(bankGrid is null)return 0;
        double rise=0;
        foreach(var (water,river) in bankGrid.Query(new(point.X,point.Y,point.X,point.Y)))
        {
            var polygon=water.Points;
            double squaredDistance=river.BankWidth*river.BankWidth;
            for(int i=0;i<polygon.Count;i++)
            {
                var closest=EnvironmentGeometry.Closest(point,polygon[i],polygon[(i+1)%polygon.Count]);
                squaredDistance=Math.Min(squaredDistance,(point-closest).LengthSquared);
            }
            double height=river.BankHeight*(1-SmoothStep(Math.Sqrt(squaredDistance)/river.BankWidth));
            if(height<=rise)continue;
            height=GradeAtCrossings(point,river,height);
            rise=Math.Max(rise,height);
        }
        return rise;
    }
    private double GradeAtCrossings(Vec2 point, RiverDefinition river, double height)
    {
        foreach(var crossing in Crossings)
        {
            if(crossing.Definition.RiverId!=river.Id)continue;
            var local=point-crossing.Rect.Position;
            double along=Math.Abs(local.Dot(crossing.Direction))-crossing.Rect.Depth/2;
            double across=Math.Abs(local.Dot(crossing.Rect.Side))-crossing.Rect.Width/2;
            // Keep bridge approaches and ford banks graded along the full width.
            double clearance=Math.Max((along-12)/20,(across-8)/22);
            height*=SmoothStep(clearance);
        }
        return height;
    }
    private static double SmoothStep(double value)
    {
        double t=Math.Clamp(value,0,1);
        return t*t*(3-2*t);
    }
    public bool PolygonPassable(IReadOnlyList<Vec2> polygon,UnitCategory category,bool crossings=true,CrossingGeometry? only=null)
    {
        if(!HasMovementObstacles)return true;
        var bounds = Bounds2.Of(polygon);
        if (Farm.Blocks(polygon, bounds)) return false;
        return WaterPassable(polygon,bounds,category,crossings,only);
    }
    private bool WaterPassable(IReadOnlyList<Vec2> polygon,Bounds2 bounds,UnitCategory category,bool crossings,CrossingGeometry? only)
    {
        if(Water.Count==0)return true;GeometryQueries++;
        foreach(var water in waterGrid.Query(bounds))
        {
            var overlap=EnvironmentGeometry.Clip(polygon,water.Points);if(overlap.Length<3)continue;
            double area=0;for(int i=0;i<overlap.Length;i++)area+=Vec2.Cross(overlap[i],overlap[(i+1)%overlap.Length]);if(Math.Abs(area)<1e-6)continue;
            if(water.IsPond || !crossings || !Crossings.Any(c=>(only is null || c==only) && c.Definition.RiverId==water.RiverId && c.Permits(category) && overlap.All(c.Rect.Contains)))return false;
        }
        return true;
    }
    internal bool FootpathWaterClear(Vec2 from, Vec2 to, UnitCategory category, double margin, bool crossings = true)
    {
        var bounds = new Bounds2(Math.Min(from.X,to.X)-margin, Math.Min(from.Y,to.Y)-margin,
            Math.Max(from.X,to.X)+margin, Math.Max(from.Y,to.Y)+margin);
        if (Water.Count == 0 || !waterGrid.Intersects(bounds)) return true;
        var rect = new OrientedRect((from+to)*.5, Vec2.AngleTo(from,to), margin*2, (to-from).Length+margin*2);
        GeometryQueries++;
        for(int x=(int)Math.Floor(bounds.MinX/100);x<=Math.Floor(bounds.MaxX/100);x++)
        for(int y=(int)Math.Floor(bounds.MinY/100);y<=Math.Floor(bounds.MaxY/100);y++)
        foreach(int i in waterGrid.Cell(x,y))
        {
            if (!waterGrid.Matches(i,bounds)) continue;
            var water=waterGrid.At(i);
            if (water.IsPond ? EnvironmentGeometry.SweptDiscTouches(water.Points,from,to,margin)
                : !RiverStepClear(rect,water,category,crossings)) return false;
        }
        return true;
    }

    private bool RiverStepClear(OrientedRect rect,WaterPolygon water,UnitCategory category,bool crossings)
    {
        Span<Vec2> vertices=stackalloc Vec2[4+water.Points.Count];
        int n=EnvironmentGeometry.ClipStep(rect,water.Points,vertices);
        if(n<3) return true;
        double area=0;
        for(int i=0;i<n;i++) area+=Vec2.Cross(vertices[i],vertices[(i+1)%n]);
        if(Math.Abs(area)<1e-6) return true;
        if(!crossings) return false;
        for(int i=0;i<Crossings.Count;i++)
        {
            var crossing=Crossings[i];
            if(crossing.Definition.RiverId!=water.RiverId || !crossing.Permits(category)) continue;
            int k=0;
            while(k<n && crossing.Rect.Contains(vertices[k])) k++;
            if(k==n) return true;
        }
        return false;
    }

    internal bool DryDeploymentApproach(OrientedRect from,OrientedRect to,UnitCategory category)
    {
        if (Water.Count == 0) return true;
        var polygon = EnvironmentGeometry.Hull(EnvironmentGeometry.Corners(from).Concat(EnvironmentGeometry.Corners(to)));
        return WaterPassable(polygon,Bounds2.Of(polygon),category,false,null);
    }
    public bool Passable(OrientedRect rect,UnitCategory category,bool crossings=true)
    {
        if (Farm.Blocks(rect)) return false;
        double radius=rect.Radius+.15;
        if(Water.Count==0 || !waterGrid.Intersects(new(rect.Position.X-radius,rect.Position.Y-radius,rect.Position.X+radius,rect.Position.Y+radius)))return true;
        return PolygonPassable(EnvironmentGeometry.Corners(new(rect.Position,rect.Facing,rect.Width+.10,rect.Depth+.10)),category,crossings);
    }
    public bool Swept(OrientedRect from,OrientedRect to,UnitCategory category,bool crossings=true,CrossingGeometry? only=null)
    {
        if(!HasMovementObstacles)return true;
        double radius=Math.Max(from.Radius,to.Radius)+.15;
        var bounds = new Bounds2(Math.Min(from.Position.X,to.Position.X)-radius,Math.Min(from.Position.Y,to.Position.Y)-radius,
            Math.Max(from.Position.X,to.Position.X)+radius,Math.Max(from.Position.Y,to.Position.Y)+radius);
        if(!waterGrid.Intersects(bounds) && !Farm.Near(bounds))return true;
        int steps=Math.Max(1,(int)Math.Ceiling(Math.Abs(Vec2.AngleDelta(from.Facing,to.Facing))/.025));
        if(steps>4096)return false;var previous=from;
        for(int i=1;i<=steps;i++)
        {
            double t=i/(double)steps;var next=new OrientedRect(from.Position+(to.Position-from.Position)*t,from.Facing+Vec2.AngleDelta(from.Facing,to.Facing)*t,to.Width+.10,to.Depth+.10);
            if(!PolygonPassable(EnvironmentGeometry.Hull(EnvironmentGeometry.Corners(previous).Concat(EnvironmentGeometry.Corners(next))),category,crossings,only))return false;previous=next;
        }
        return true;
    }
    public Vec2? ClosestBankAway(Vec2 point)
    {
        double best=double.PositiveInfinity;Vec2? result=null;
        foreach(var r in Rivers)for(int i=1;i<r.Points.Count;i++){var closest=EnvironmentGeometry.Closest(point,r.Points[i-1],r.Points[i]);double d=(point-closest).Length;if(d<best){best=d;result=(point-closest).Normalized;}}
        foreach (var pond in Ponds)
            for (int i = 0; i < pond.Points.Count; i++)
            {
                var closest = EnvironmentGeometry.Closest(point, pond.Points[i], pond.Points[(i + 1) % pond.Points.Count]);
                double distance = (point - closest).Length;
                if (distance < best) { best = distance; result = (point - closest).Normalized; }
            }
        return result;
    }
    public bool Fording(Regiment u)=>Crossings.Any(c=>c.Definition.Kind==CrossingKind.Ford && c.Permits(u.Archetype.Category) && OrientedRect.Touching(c.Rect,u.Rect,0)) && !Passable(u.Rect,u.Archetype.Category,false);
    public (string Id,double Bonus,double RainProtection) Road(Regiment u,Vec2 motion, Vec2? location=null)
    {
        var point = location ?? u.Position;
        if(Roads.Count==0)return ("",1,0);GeometryQueries++;double bonus=1,protection=0;string id="";
        foreach(var s in roadGrid.Query(new(point.X,point.Y,point.X,point.Y)))
        {
            if(EnvironmentGeometry.Distance(point,s.A,s.B)>s.Road.Width/2)continue;
            double shelter=s.Road.Surface==RoadSurface.MainRoad?.8:.4;protection=Math.Max(protection,shelter);
            double alignment=motion.Length<.01?1:Math.Abs(motion.Normalized.Dot((s.B-s.A).Normalized));
            double gain=u.Archetype.Category==UnitCategory.Artillery?.20:u.Archetype.Category==UnitCategory.Cavalry?.05:u.Formation==Formation.Column?.08:0;
            if(s.Road.Surface==RoadSurface.Track)gain*=.45;
            if(u.CavalryState==CavalryState.Charging || u.InfantryCharging)gain=0;
            double value=alignment>.85?Math.Clamp((1+gain)*s.Road.Multiplier,1,1.25):1;
            if(value>bonus || id==""){bonus=value;id=s.Road.Id;}
        }
        return(id,bonus,protection);
    }
    public TerrainEffect Movement(Regiment u,Vec2 motion,TerrainEffect baseline, bool applyCrossing = true, Vec2? location=null)
    {
        if(Legacy)return baseline;var road=Road(u,motion,location);if(location==null)u.RoadId=road.Id;
        double wet=1,loss=baseline.LossPerMetre;
        if(Weather.Type==WeatherType.Rain){double raw=u.Archetype.Category switch{UnitCategory.Artillery=>Weather.ArtilleryWetSpeed,UnitCategory.Cavalry=>Weather.CavalryWetSpeed,_=>Weather.InfantryWetSpeed};wet=raw+(1-raw)*road.RainProtection;loss=loss*Weather.WetDisorder+.004*(1-road.RainProtection);}
        double crossSpeed=1;if(applyCrossing && Fording(u)){var c=Crossings.First(c=>c.Definition.Kind==CrossingKind.Ford && OrientedRect.Touching(c.Rect,u.Rect,0));crossSpeed=c.Speed;loss+=c.Definition.CohesionPerMetre;}
        else if(applyCrossing && CrossingAt(u.Position) is {Definition.Kind:CrossingKind.Bridge} bridge)crossSpeed=bridge.Speed;
        return baseline with{Speed=Math.Clamp(baseline.Speed*road.Bonus*wet*crossSpeed,.10,1.30),LossPerMetre=loss};
    }
    public double Reload(UnitCategory category)=>Weather.Type==WeatherType.Rain?(category==UnitCategory.Artillery?Weather.ArtilleryReload:Weather.FirearmReload):1;
    public bool InVisibility(Vec2 a,Vec2 b)=>Weather.Type!=WeatherType.Fog || (b-a).Length<=Weather.VisibilityLimit;
    public Visibility Sight(Vec2 a,Vec2 b,Visibility original)
    {
        if(Weather.Type!=WeatherType.Fog)return original;
        double distance=(b-a).Length;if(distance>Weather.VisibilityLimit)return new(false,0,original.Vegetation,"fog",original.Samples);
        if(!original.Visible)return original;
        double attenuation=1-.65*Math.Clamp((distance/Weather.VisibilityLimit-.55)/.45,0,1);
        return original with{Transmission=original.Transmission*attenuation,Reason=attenuation<.99?"fog":original.Reason};
    }
    public double Defence(Regiment defender,Vec2 attacker,bool charge=false, InfantryCompany? section=null)
    {
        var rect = section?.Rect ?? defender.Rect;
        double factor = charge ? 1 : Farm.MusketExposure(rect);
        if (!charge && defender.Archetype.Category == UnitCategory.Infantry)
            factor = Math.Min(factor, Farm.HedgerowExposure(attacker, rect.Position));
        if(Defences.Count==0 || !defender.Effective || charge && defender.State!=MoraleState.Steady || defender.Cohesion<45 || defender.Speed>.1 || defender.TransitionLeft>0 || defender.Formation==Formation.Skirmish)return factor;
        GeometryQueries++;
        foreach(var f in defenceGrid.Query(new(rect.Position.X,rect.Position.Y,rect.Position.X,rect.Position.Y)))
        {
            var front=Vec2.Direction(f.Facing);var side=new Vec2(-front.Y,front.X);var offset=rect.Position-f.Position;
            double behind=offset.Dot(front);if(behind+rect.Extent(front)> -f.Depth/2 || behind< -f.ProtectionDepth || Math.Abs(offset.Dot(side))+rect.Extent(side)>f.Width/2 || Math.Abs(Vec2.AngleDelta(rect.Facing,f.Facing))>Math.PI/4)continue;
            if((attacker-f.Position).Dot(front)<=0 || (attacker-rect.Position).Normalized.Dot(front)<.5)continue;
            factor=Math.Min(factor,charge?f.ChargeResistance:f.MusketExposure);
        }
        return factor;
    }
}
