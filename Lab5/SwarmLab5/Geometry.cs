using System.Text.Json.Serialization;
namespace SwarmLab5;

public readonly record struct V(double X, double Y)
{
    [JsonIgnore] public double Length => Math.Sqrt(X * X + Y * Y);
    [JsonIgnore] public double LengthSquared => X * X + Y * Y;
    [JsonIgnore] public bool IsFinite => double.IsFinite(X) && double.IsFinite(Y);
    [JsonIgnore] public V Unit => Length > 1e-9 ? this / Length : default;
    [JsonIgnore] public V Perp => new(-Y, X);
    public static V operator +(V a, V b) => new(a.X + b.X, a.Y + b.Y);
    public static V operator -(V a, V b) => new(a.X - b.X, a.Y - b.Y);
    public static V operator *(V a, double s) => new(a.X * s, a.Y * s);
    public static V operator /(V a, double s) => new(a.X / s, a.Y / s);
    public static double Dot(V a, V b) => a.X * b.X + a.Y * b.Y;
    public static double Cross(V a, V b) => a.X * b.Y - a.Y * b.X;
    public static double Distance(V a, V b) => (a - b).Length;
    public static V Angle(double a) => new(Math.Cos(a), Math.Sin(a));
}

public static class Geometry
{
    public const double Eps = 1e-8;
    // Sutherland–Hodgman: keep dot(x - origin, normal) <= limit.
    public static List<V> Clip(IReadOnlyList<V> poly, V origin, V normal, double limit)
    {
        var result = new List<V>();
        if (poly.Count == 0) return result;
        V a = poly[^1];
        double da = V.Dot(a - origin, normal) - limit;
        foreach (V b in poly)
        {
            double db = V.Dot(b - origin, normal) - limit;
            if ((da <= Eps) != (db <= Eps))
                result.Add(a + (b - a) * Math.Clamp(da / (da - db), 0, 1));
            if (db <= Eps) result.Add(b);
            a = b; da = db;
        }
        return result;
    }

    public static List<V> Bisect(IReadOnlyList<V> poly, V p, V q)
    {
        V delta = q - p;
        return delta.Length < Eps ? poly.ToList() : Clip(poly, p, delta.Unit, delta.Length / 2);
    }

    // Polygon is convex, vertices ordered counterclockwise in mathematical coordinates.
    public static bool Contains(IReadOnlyList<V> poly, V p)
    {
        if (poly.Count < 3) return false;
        for (int i = 0; i < poly.Count; i++)
            if (V.Cross(poly[(i + 1) % poly.Count] - poly[i], p - poly[i]) < -1e-6) return false;
        return true;
    }

    public static double RayLimit(IReadOnlyList<V> poly, V p, V direction)
    {
        if (poly.Count < 3 || direction.Length < Eps) return 0;
        double result = double.PositiveInfinity;
        for (int i = 0; i < poly.Count; i++)
        {
            V a = poly[i], edge = poly[(i + 1) % poly.Count] - a;
            double slope = V.Cross(edge, direction);
            if (slope < -Eps) result = Math.Min(result, V.Cross(edge, p - a) / -slope);
        }
        return Math.Max(0, double.IsFinite(result) ? result : 0);
    }

    public static double SegmentDistance(V a, V b, V p)
    {
        V ab = b - a;
        double t = ab.LengthSquared < Eps ? 0 : Math.Clamp(V.Dot(p - a, ab) / ab.LengthSquared, 0, 1);
        return V.Distance(a + ab * t, p);
    }

    // A point is on the outside of its neighbours' hull iff their directions leave a gap >= pi.
    public static bool OutsideHull(V p, IReadOnlyList<V> neighbours)
    {
        var angles = neighbours.Where(q => V.Distance(p, q) > Eps)
            .Select(q => Math.Atan2(q.Y - p.Y, q.X - p.X)).OrderBy(a => a).ToArray();
        if (angles.Length < 3) return true;
        for (int i = 0; i < angles.Length; i++)
        {
            double next = i + 1 == angles.Length ? angles[0] + 2 * Math.PI : angles[i + 1];
            if (next - angles[i] >= Math.PI - 1e-7) return true;
        }
        return false;
    }
}
