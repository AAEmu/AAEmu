using System.Numerics;

namespace AAEmu.Game.Physics.Navigation;

public readonly record struct NavigationTriangle(Vector3 A, Vector3 B, Vector3 C)
{
    public Vector3 Normal => Vector3.Normalize(Vector3.Cross(B - A, C - A));

    public bool Ray(Vector3 from, Vector3 to, out float fraction)
    {
        fraction = 0;
        var direction = to - from;
        var edge1 = B - A;
        var edge2 = C - A;
        var h = Vector3.Cross(direction, edge2);
        var det = Vector3.Dot(edge1, h);
        if (Math.Abs(det) < 1e-8f)
        {
            return false;
        }

        var inv = 1 / det;
        var s = from - A;
        var u = inv * Vector3.Dot(s, h);
        var q = Vector3.Cross(s, edge1);
        var v = inv * Vector3.Dot(direction, q);
        fraction = inv * Vector3.Dot(edge2, q);
        return u >= 0 && v >= 0 && u + v <= 1 && fraction >= 0 && fraction <= 1;
    }

    private Vector3 Closest(Vector3 p)
    {
        var ab = B - A;
        var ac = C - A;
        var ap = p - A;
        var d1 = Vector3.Dot(ab, ap);
        var d2 = Vector3.Dot(ac, ap);
        if (d1 <= 0 && d2 <= 0)
        {
            return A;
        }

        var bp = p - B;
        var d3 = Vector3.Dot(ab, bp);
        var d4 = Vector3.Dot(ac, bp);
        if (d3 >= 0 && d4 <= d3)
        {
            return B;
        }

        var vc = d1 * d4 - d3 * d2;
        if (vc <= 0 && d1 >= 0 && d3 <= 0)
        {
            return A + ab * (d1 / (d1 - d3));
        }

        var cp = p - C;
        var d5 = Vector3.Dot(ab, cp);
        var d6 = Vector3.Dot(ac, cp);
        if (d6 >= 0 && d5 <= d6)
        {
            return C;
        }

        var vb = d5 * d2 - d1 * d6;
        if (vb <= 0 && d2 >= 0 && d6 <= 0)
        {
            return A + ac * (d2 / (d2 - d6));
        }

        var va = d3 * d6 - d5 * d4;
        if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0)
        {
            return B + (C - B) * ((d4 - d3) / (d4 - d3 + d5 - d6));
        }

        var denom = 1 / (va + vb + vc);
        return A + ab * (vb * denom) + ac * (vc * denom);
    }

    private static float Segments(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        var u = b - a;
        var v = d - c;
        var w = a - c;
        var aa = Vector3.Dot(u, u);
        var bb = Vector3.Dot(u, v);
        var cc = Vector3.Dot(v, v);
        var dd = Vector3.Dot(u, w);
        var ee = Vector3.Dot(v, w);
        var denom = aa * cc - bb * bb;
        var s = denom > 1e-10f ? Math.Clamp((bb * ee - cc * dd) / denom, 0, 1) : 0;
        var t = cc > 1e-10f ? Math.Clamp((bb * s + ee) / cc, 0, 1) : 0;
        s = aa > 1e-10f ? Math.Clamp((bb * t - dd) / aa, 0, 1) : 0;
        return Vector3.DistanceSquared(a + u * s, c + v * t);
    }

    public bool NearSegment(Vector3 a, Vector3 b, float radius)
    {
        if (Ray(a, b, out _))
        {
            return true;
        }

        var distance = Math.Min(Vector3.DistanceSquared(a, Closest(a)), Vector3.DistanceSquared(b, Closest(b)));
        distance = Math.Min(distance, Segments(a, b, A, B));
        distance = Math.Min(distance, Segments(a, b, B, C));
        distance = Math.Min(distance, Segments(a, b, C, A));
        return distance < radius * radius;
    }
}

/// <summary>Immutable 8 m XY index. Shared by every actor visiting a world cell.</summary>
public sealed class NavigationGeometry
{
    public int TriangleCount { get; private set; }

    private readonly Dictionary<(int X, int Y), NavigationTriangle[]> _bins;
    public NavigationGeometry(IEnumerable<NavigationTriangle> triangles)
    {
        var bins = new Dictionary<(int, int), List<NavigationTriangle>>();
        foreach (var t in triangles)
        {
            if (Vector3.Cross(t.B - t.A, t.C - t.A).LengthSquared() < 1e-10f)
            {
                continue;
            }

            TriangleCount++;
            var lo = Vector3.Min(t.A, Vector3.Min(t.B, t.C));
            var hi = Vector3.Max(t.A, Vector3.Max(t.B, t.C));
            if (hi.X - lo.X > 2048 || hi.Y - lo.Y > 2048)
            {
                throw new InvalidDataException("Oversize collision triangle.");
            }

            for (var x = (int)MathF.Floor(lo.X / 8); x <= (int)MathF.Floor(hi.X / 8); x++)
            {
                for (var y = (int)MathF.Floor(lo.Y / 8); y <= (int)MathF.Floor(hi.Y / 8); y++)
                {
                    if (!bins.TryGetValue((x, y), out var list))
                    {
                        bins[(x, y)] = list = [];
                    }

                    list.Add(t);
                }
            }
        }

        _bins = bins.ToDictionary(p => p.Key, p => p.Value.ToArray());
    }

    public IEnumerable<NavigationTriangle> Query(Vector3 from, Vector3 to, float radius = 0)
    {
        var lo = Vector3.Min(from, to) - new Vector3(radius);
        var hi = Vector3.Max(from, to) + new Vector3(radius);
        for (var x = (int)MathF.Floor(lo.X / 8); x <= (int)MathF.Floor(hi.X / 8); x++)
        {
            for (var y = (int)MathF.Floor(lo.Y / 8); y <= (int)MathF.Floor(hi.Y / 8); y++)
            {
                if (_bins.TryGetValue((x, y), out var triangles))
                {
                    foreach (var triangle in triangles)
                    {
                        yield return triangle;
                    }
                }
            }
        }
    }
}
