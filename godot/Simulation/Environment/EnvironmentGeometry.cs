namespace Quiberon.Simulation;

internal readonly record struct Bounds2(double MinX,double MinY,double MaxX,double MaxY)
{
    public bool Overlaps(Bounds2 b)=>MinX<=b.MaxX && MaxX>=b.MinX && MinY<=b.MaxY && MaxY>=b.MinY;
    public static Bounds2 Of(IEnumerable<Vec2> points,double margin=0)=>new(points.Min(p=>p.X)-margin,points.Min(p=>p.Y)-margin,points.Max(p=>p.X)+margin,points.Max(p=>p.Y)+margin);
}
/// <summary>Static 100 m broad phase. Queries are stable and never iterate all river segments.</summary>
internal sealed class FeatureGrid<T>
{
    private readonly Dictionary<(int,int),int[]> cells;
    private readonly T[] values;
    private readonly Bounds2[] bounds;
    public FeatureGrid(T[] values,Func<T,Bounds2> box)
    {
        this.values=values;bounds=values.Select(box).ToArray();var build=new Dictionary<(int,int),List<int>>();
        long cellBudget=0;
        for(int i=0;i<values.Length;i++){var b=bounds[i];cellBudget+=((long)Math.Floor(b.MaxX/100)-(long)Math.Floor(b.MinX/100)+1)*((long)Math.Floor(b.MaxY/100)-(long)Math.Floor(b.MinY/100)+1);if(cellBudget>200000)throw new ArgumentException("Environmental spatial-index budget exceeded; split long diagonal polylines into shorter segments.");for(int x=(int)Math.Floor(b.MinX/100);x<=Math.Floor(b.MaxX/100);x++)for(int y=(int)Math.Floor(b.MinY/100);y<=Math.Floor(b.MaxY/100);y++){if(!build.TryGetValue((x,y),out var list))build[(x,y)]=list=new();list.Add(i);}}
        cells=build.ToDictionary(p=>p.Key,p=>p.Value.ToArray());
    }
    // Allocation-free broad phase before constructing swept hulls/clip buffers.
    public bool Intersects(Bounds2 b)
    {
        for(int x=(int)Math.Floor(b.MinX/100);x<=Math.Floor(b.MaxX/100);x++)
            for(int y=(int)Math.Floor(b.MinY/100);y<=Math.Floor(b.MaxY/100);y++)
                if(cells.TryGetValue((x,y),out var list))foreach(int i in list)if(bounds[i].Overlaps(b))return true;
        return false;
    }
    // Boolean predicates can safely retest a feature on a cell boundary.
    // Avoid allocating an iterator and a duplicate set for every soldier step.
    public ReadOnlySpan<int> Cell(int x,int y) => cells.GetValueOrDefault((x,y));
    public bool Matches(int index,Bounds2 b) => bounds[index].Overlaps(b);
    public T At(int index) => values[index];

    public IEnumerable<T> Query(Bounds2 b)
    {
        int x0=(int)Math.Floor(b.MinX/100),x1=(int)Math.Floor(b.MaxX/100),y0=(int)Math.Floor(b.MinY/100),y1=(int)Math.Floor(b.MaxY/100);
        if(x0==x1 && y0==y1){if(cells.TryGetValue((x0,y0),out var single))foreach(int i in single)if(bounds[i].Overlaps(b))yield return values[i];yield break;}
        var seen=new HashSet<int>();
        for(int x=x0;x<=x1;x++)for(int y=y0;y<=y1;y++)if(cells.TryGetValue((x,y),out var list))foreach(int i in list)if(seen.Add(i) && bounds[i].Overlaps(b))yield return values[i];
    }
}
public static class EnvironmentGeometry
{
    public static Vec2[] Corners(OrientedRect r)=>Enumerable.Range(0,4).Select(r.Corner).ToArray();
    public static double Distance(Vec2 p,Vec2 a,Vec2 b)=> (p-Closest(p,a,b)).Length;
    public static Vec2 Closest(Vec2 p,Vec2 a,Vec2 b){var d=b-a;return a+d*Math.Clamp((p-a).Dot(d)/Math.Max(1e-12,d.LengthSquared),0,1);}
    // Convex capsule with eight edges per semicircle. This exact polygon is also
    // exported to Godot: there is no circular/visual containment disagreement.
    public static Vec2[] Capsule(Vec2 a,Vec2 b,double radius)
    {
        double angle=Vec2.AngleTo(a,b);var result=new List<Vec2>();
        for(int i=0;i<=8;i++)result.Add(b+Vec2.Direction(angle-Math.PI/2+i*Math.PI/8)*radius);
        for(int i=0;i<=8;i++)result.Add(a+Vec2.Direction(angle+Math.PI/2+i*Math.PI/8)*radius);
        return result.ToArray();
    }
    public static Vec2[] Capsule(Vec2 a,Vec2 b,double startRadius,double endRadius)
    {
        if(startRadius==endRadius)return Capsule(a,b,startRadius);
        var samples=new Vec2[32];
        for(int i=0;i<16;i++)
        {
            var direction=Vec2.Direction(Math.Tau*i/16);
            samples[i]=a+direction*startRadius;
            samples[16+i]=b+direction*endRadius;
        }
        return Hull(samples);
    }
    public static double Area(IReadOnlyList<Vec2> polygon)
    {
        double twice=0;
        for(int i=0;i<polygon.Count;i++)twice+=Vec2.Cross(polygon[i],polygon[(i+1)%polygon.Count]);
        return Math.Abs(twice)*.5;
    }
    public static Vec2[] ValidateOutline(IReadOnlyList<Vec2> points)
    {
        if(points.Count is <3 or >64 || points.Any(p=>!p.Finite || Math.Abs(p.X)>10000 || Math.Abs(p.Y)>10000))
            throw new ArgumentException("An outline needs 3–64 valid points.");
        if(points.Distinct().Count()!=points.Count || Area(points)<1)
            throw new ArgumentException("An outline needs distinct corners and a usable area.");
        for(int i=0;i<points.Count;i++)
        {
            var a=points[i];var b=points[(i+1)%points.Count];var c=points[(i+2)%points.Count];
            if(Side(a,b,c)==0 && (b-a).Dot(c-b)<0)
                throw new ArgumentException("Outline edges cannot double back.");
            for(int j=i+2;j<points.Count;j++)
            {
                if(i==0 && j==points.Count-1)continue;
                if(EdgesMeet(a,b,points[j],points[(j+1)%points.Count]))
                    throw new ArgumentException("Outline edges cannot cross or touch.");
            }
        }
        return points.ToArray();
    }
    private static int Side(Vec2 a,Vec2 b,Vec2 p)
    {
        double cross=Vec2.Cross(b-a,p-a);
        return Math.Abs(cross)<1e-8?0:Math.Sign(cross);
    }
    private static bool Within(Vec2 a,Vec2 b,Vec2 p) =>
        p.X>=Math.Min(a.X,b.X) && p.X<=Math.Max(a.X,b.X) &&
        p.Y>=Math.Min(a.Y,b.Y) && p.Y<=Math.Max(a.Y,b.Y);
    private static bool EdgesMeet(Vec2 a,Vec2 b,Vec2 c,Vec2 d)
    {
        int cSide=Side(a,b,c),dSide=Side(a,b,d),aSide=Side(c,d,a),bSide=Side(c,d,b);
        return cSide*dSide<0 && aSide*bSide<0 ||
            cSide==0 && Within(a,b,c) || dSide==0 && Within(a,b,d) ||
            aSide==0 && Within(c,d,a) || bSide==0 && Within(c,d,b);
    }
    public static bool ContainsOutline(IReadOnlyList<Vec2> polygon,Vec2 point)
    {
        bool inside=false;
        for(int i=0;i<polygon.Count;i++)
        {
            var a=polygon[i];var b=polygon[(i+1)%polygon.Count];
            int side=Side(a,b,point);
            if(side==0 && Within(a,b,point))return true;
            if((a.Y>point.Y)!=(b.Y>point.Y) && side==Math.Sign(b.Y-a.Y))inside=!inside;
        }
        return inside;
    }
    public static bool Contains(IReadOnlyList<Vec2> polygon,Vec2 p)
    {for(int i=0;i<polygon.Count;i++)if(Vec2.Cross(polygon[(i+1)%polygon.Count]-polygon[i],p-polygon[i]) < -1e-8)return false;return true;}

    internal static bool SweptDiscTouches(IReadOnlyList<Vec2> polygon, Vec2 from, Vec2 to, double radius)
    {
        if (Contains(polygon, from) || Contains(polygon, to)) return true;
        double radiusSquared = radius * radius;
        for (int i = 0; i < polygon.Count; i++)
        {
            var a = polygon[i];
            var b = polygon[(i + 1) % polygon.Count];
            if (EdgesMeet(from, to, a, b) ||
                (from - Closest(from, a, b)).LengthSquared < radiusSquared ||
                (to - Closest(to, a, b)).LengthSquared < radiusSquared ||
                (a - Closest(a, from, to)).LengthSquared < radiusSquared)
                return true;
        }
        return false;
    }

    // Sutherland-Hodgman, same winding and edge convention as Clip below.
    // A convex subject gains at most one vertex per clip edge.
    internal static int ClipStep(OrientedRect rect,IReadOnlyList<Vec2> clip,Span<Vec2> result)
    {
        Span<Vec2> scratch=stackalloc Vec2[4+clip.Count];
        for(int i=0;i<4;i++) result[i]=rect.Corner(i);
        int count=4;
        double winding=0;
        for(int i=0;i<clip.Count;i++) winding+=Vec2.Cross(clip[i],clip[(i+1)%clip.Count]);
        winding=winding>=0?1:-1;
        for(int edge=0;edge<clip.Count && count>0;edge++)
        {
            var a=clip[edge];
            var direction=clip[(edge+1)%clip.Count]-a;
            var previous=result[count-1];
            double dp=winding*Vec2.Cross(direction,previous-a);
            int next=0;
            foreach(var point in result[..count])
            {
                double dc=winding*Vec2.Cross(direction,point-a);
                if((dc>=0)!=(dp>=0)) scratch[next++]=previous+(point-previous)*(dp/(dp-dc));
                if(dc>=0) scratch[next++]=point;
                previous=point;
                dp=dc;
            }
            scratch[..next].CopyTo(result);
            count=next;
        }
        return count;
    }

    public static Vec2[] Clip(IReadOnlyList<Vec2> polygon,IReadOnlyList<Vec2> clip)
    {
        var input=polygon.ToList();double winding=0;for(int i=0;i<clip.Count;i++)winding+=Vec2.Cross(clip[i],clip[(i+1)%clip.Count]);winding=winding>=0?1:-1;
        for(int edge=0;edge<clip.Count && input.Count>0;edge++)
        {
            var output=new List<Vec2>(input.Count+2);var a=clip[edge];var direction=clip[(edge+1)%clip.Count]-a;var previous=input[^1];double dp=winding*Vec2.Cross(direction,previous-a);
            foreach(var point in input){double dc=winding*Vec2.Cross(direction,point-a);if((dc>=0)!=(dp>=0))output.Add(previous+(point-previous)*(dp/(dp-dc)));if(dc>=0)output.Add(point);previous=point;dp=dc;}input=output;
        }
        return input.ToArray();
    }
    public static Vec2[] Hull(IEnumerable<Vec2> input)
    {
        var p=input.Distinct().OrderBy(v=>v.X).ThenBy(v=>v.Y).ToArray();if(p.Length<=2)return p;
        var hull=new List<Vec2>();foreach(var v in p){while(hull.Count>=2 && Vec2.Cross(hull[^1]-hull[^2],v-hull[^1])<=0)hull.RemoveAt(hull.Count-1);hull.Add(v);}int first=hull.Count;
        for(int i=p.Length-2;i>=0;i--){while(hull.Count>first && Vec2.Cross(hull[^1]-hull[^2],p[i]-hull[^1])<=0)hull.RemoveAt(hull.Count-1);hull.Add(p[i]);}hull.RemoveAt(hull.Count-1);return hull.ToArray();
    }
}
