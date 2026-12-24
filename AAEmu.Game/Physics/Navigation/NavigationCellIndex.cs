using System.Numerics;

namespace AAEmu.Game.Physics.Navigation;

/// <summary>Maps world-space placement bounds to their owning collision cells.</summary>
internal sealed class NavigationCellIndex
{
    private const int CellSize = 1024;
    private readonly int _width;
    private readonly int _height;
    private readonly Dictionary<(int X, int Y), (int X, int Y)[]> _owners;

    private NavigationCellIndex(int width, int height, Dictionary<(int X, int Y), (int X, int Y)[]> owners)
    {
        _width = width;
        _height = height;
        _owners = owners;
    }

    internal static NavigationCellIndex Create(int width, int height,
        Func<int, int, IEnumerable<(Vector3 Min, Vector3 Max)>> placements)
    {
        var owners = new Dictionary<(int X, int Y), HashSet<(int X, int Y)>>();
        for (var x = 0; x < width; x++)
        {
            for (var y = 0; y < height; y++)
            {
                foreach (var (min, max) in placements(x, y))
                {
                    if (!float.IsFinite(min.X) || !float.IsFinite(min.Y) ||
                        !float.IsFinite(max.X) || !float.IsFinite(max.Y) ||
                        min.X > max.X || min.Y > max.Y)
                    {
                        throw new InvalidDataException("Invalid placement bounds.");
                    }

                    // Clip before converting to integers, including for large off-world bounds.
                    if (max.X < 0 || max.Y < 0 || min.X >= (float)width * CellSize || min.Y >= (float)height * CellSize)
                    {
                        continue;
                    }

                    var x0 = (int)MathF.Floor(Math.Max(0, min.X) / CellSize);
                    var y0 = (int)MathF.Floor(Math.Max(0, min.Y) / CellSize);
                    var x1 = (int)MathF.Floor(Math.Min(width - 1, max.X / CellSize));
                    var y1 = (int)MathF.Floor(Math.Min(height - 1, max.Y / CellSize));
                    for (var tx = x0; tx <= x1; tx++)
                    {
                        for (var ty = y0; ty <= y1; ty++)
                        {
                            if (!owners.TryGetValue((tx, ty), out var cells))
                            {
                                owners[(tx, ty)] = cells = [];
                            }

                            cells.Add((x, y));
                        }
                    }
                }
            }
        }

        return new(width, height, owners.ToDictionary(p => p.Key, p => p.Value.OrderBy(c => c.Item1).ThenBy(c => c.Item2).ToArray()));
    }

    internal IEnumerable<NavigationTriangle> Query(Vector3 from, Vector3 to, float radius,
        Func<int, int, NavigationGeometry> loadCell)
    {
        var lo = Vector3.Min(from, to) - new Vector3(radius);
        var hi = Vector3.Max(from, to) + new Vector3(radius);
        if (!float.IsFinite(lo.X) || !float.IsFinite(lo.Y) || !float.IsFinite(hi.X) || !float.IsFinite(hi.Y) ||
            lo.X < 0 || lo.Y < 0 || hi.X >= (float)_width * CellSize || hi.Y >= (float)_height * CellSize)
        {
            throw new InvalidDataException("Navigation query outside the world.");
        }

        var visited = new HashSet<(int X, int Y)>();
        for (var x = (int)MathF.Floor(lo.X / CellSize); x <= (int)MathF.Floor(hi.X / CellSize); x++)
        {
            for (var y = (int)MathF.Floor(lo.Y / CellSize); y <= (int)MathF.Floor(hi.Y / CellSize); y++)
            {
                // Keep the touched cell even if a placement file has no records.
                visited.Add((x, y));
                if (_owners.TryGetValue((x, y), out var cells))
                {
                    visited.UnionWith(cells);
                }
            }
        }

        foreach (var (x, y) in visited)
        {
            foreach (var triangle in loadCell(x, y).Query(from, to, radius))
            {
                yield return triangle;
            }
        }
    }
}
