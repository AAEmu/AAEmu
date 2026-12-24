using System.Collections.Concurrent;
using System.Numerics;
using System.Text;
using AAEmu.Game.Models.Game.World;
using NLog;

namespace AAEmu.Game.Physics.Navigation;

/// <summary>Terrain plus lazy static brush collision. All NPCs share immutable cell and model indices.</summary>
public sealed class ClientNavigationWorld(WorldInstance world) : INavigationWorld
{
    private static readonly Logger s_logger = LogManager.GetCurrentClassLogger();
    private static readonly ConcurrentDictionary<string, Lazy<NavigationTriangle[]>> s_models = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<(string World, int X, int Y), Lazy<NavigationGeometry>> s_cells = new();
    private static readonly ConcurrentQueue<(string World, int X, int Y)> s_cellOrder = new();
    private static float F(byte[] d, int p)
    {
        return BitConverter.ToSingle(d, p);
    }

    private static Vector3 V(byte[] d, int p)
    {
        return new(F(d, p), F(d, p + 4), F(d, p + 8));
    }

    private static readonly ConcurrentDictionary<(string World, int X, int Y), Lazy<NavigationCellIndex>> s_placementIndices = new();

    private IEnumerable<NavigationTriangle> Triangles(Vector3 a, Vector3 b, float radius = 0)
    {
        var index = s_placementIndices.GetOrAdd((world.Template.Name, world.Template.CellX, world.Template.CellY),
            key => new(() => NavigationCellIndex.Create(key.X, key.Y,
                (x, y) => PlacementBounds(key.World, x, y)))).Value;
        return index.Query(a, b, radius, (x, y) =>
        {
            var cell = s_cells.GetOrAdd((world.Template.Name, x, y), key =>
            {
                s_cellOrder.Enqueue(key);
                return new(() => LoadCell(key.World, key.X, key.Y));
            }).Value;
            while (s_cells.Count > 32 && s_cellOrder.TryDequeue(out var old))
            {
                s_cells.TryRemove(old, out _);
            }

            return cell;
        });
    }

    private static IEnumerable<(Vector3 Min, Vector3 Max)> PlacementBounds(string name, int cx, int cy)
    {
        var dir = $"game/worlds/{name}/cells/{cx:000}_{cy:000}/client";
        foreach (var (file, grid, stride) in new[] { ("brush.dat", 16, 128), ("vegetation.dat", 4, 64) })
        {
            var data = NavigationModelReader.File($"{dir}/{file}");
            if (data.Length == 0)
            {
                continue;
            }

            var sectors = grid * grid;
            var headerSize = 4 + sectors * 8;
            if (data.Length < headerSize || BitConverter.ToInt32(data, 0) != 1)
            {
                throw new InvalidDataException("Invalid placement cell.");
            }

            for (var sector = 0; sector < sectors; sector++)
            {
                var offset = BitConverter.ToInt32(data, 4 + 4 * sector);
                var length = BitConverter.ToInt32(data, 4 + sectors * 4 + 4 * sector);
                if (offset < 0 || length < 0 || offset > data.Length - length || length % stride != 0)
                {
                    throw new InvalidDataException("Invalid placement sector extent.");
                }

                var origin = new Vector3(cx * 1024 + sector / grid * (1024 / grid),
                    cy * 1024 + sector % grid * (1024 / grid), 0);
                for (var p = offset; p < offset + length; p += stride)
                {
                    yield return (V(data, p) + origin, V(data, p + 12) + origin);
                }
            }
        }
    }

    internal static NavigationGeometry LoadCell(string name, int cx, int cy)
    {
        var dir = $"game/worlds/{name}/cells/{cx:000}_{cy:000}/client";
        var data = NavigationModelReader.File($"{dir}/brush.dat");
        var names = NavigationModelReader.File($"{dir}/statobjs.dat");
        if (data.Length == 0)
        {
            return new([]);
        }

        if (data.Length < 2052 || BitConverter.ToInt32(data, 0) != 1)
        {
            throw new InvalidDataException("Invalid brush cell.");
        }

        var models = new List<string>();
        // Fixed 256 byte name records.
        if (names.Length < 4 || BitConverter.ToInt32(names, 0) < 0 || (long)BitConverter.ToInt32(names, 0) * 256 > names.Length - 4)
        {
            throw new InvalidDataException("Invalid brush model table.");
        }

        for (var p = 4; p + 256 <= names.Length; p += 256)
        {
            var end = Array.IndexOf(names, (byte)0, p, 256);
            var modelName = Encoding.UTF8.GetString(names, p, (end < 0 ? p + 256 : end) - p).Trim().Replace((char)92, '/').TrimStart('/');
            while (modelName.Contains("//"))
            {
                modelName = modelName.Replace("//", "/");
            }

            models.Add(modelName.StartsWith("game/", StringComparison.OrdinalIgnoreCase) ? modelName : "game/" + modelName);
        }

        var triangles = new List<NavigationTriangle>();
        var unknown = 0;
        for (var sector = 0; sector < 256; sector++)
        {
            var offset = BitConverter.ToInt32(data, 4 + 4 * sector);
            var length = BitConverter.ToInt32(data, 1028 + 4 * sector);
            if (offset < 0 || length < 0 || offset > data.Length - length || length % 128 != 0)
            {
                throw new InvalidDataException("Invalid brush sector extent.");
            }

            var origin = new Vector3(cx * 1024 + (sector / 16) * 64, cy * 1024 + (sector % 16) * 64, 0);
            for (var p = offset; p < offset + length; p += 128)
            {
                var id = BitConverter.ToInt32(data, p + 123);
                if (id < 0 || id >= models.Count)
                {
                    throw new InvalidDataException("Invalid brush model.");
                }

                var model = models[id];
                try
                {
                    var tris = s_models.GetOrAdd(model, path => new(() => NavigationModelReader.Read(NavigationModelReader.File(path)))).Value;
                    var x = V(data, p + 67);
                    var y = V(data, p + 83);
                    var z = V(data, p + 99);
                    var translation = new Vector3(F(data, p + 79), F(data, p + 95), F(data, p + 111)) + origin;
                    Vector3 Transform(Vector3 v)
                    {
                        return new(Vector3.Dot(x, v), Vector3.Dot(y, v), Vector3.Dot(z, v));
                    }

                    foreach (var t in tris)
                    {
                        triangles.Add(new(Transform(t.A) + translation, Transform(t.B) + translation, Transform(t.C) + translation));
                    }
                }
                catch (Exception e) when (e is InvalidDataException or ArgumentException or IndexOutOfRangeException)
                {
                    // Unknown solid geometry must not silently become walkable.
                    unknown++;
                    var lo = V(data, p) + origin;
                    var hi = V(data, p + 12) + origin;
                    triangles.AddRange(Box(lo, hi));
                }
            }
        }

        LoadVegetation(name, cx, cy, triangles, ref unknown);
        s_logger.Debug("Navigation {0} cell {1},{2}: {3} triangles, {4} conservative brushes", name, cx, cy, triangles.Count, unknown);
        if (s_models.Count > 1024)
        {
            foreach (var key in s_models.Keys.Take(s_models.Count - 1024))
            {
                s_models.TryRemove(key, out _);
            }
        }

        return new(triangles);
    }

    private static void LoadVegetation(string name, int cx, int cy, List<NavigationTriangle> triangles, ref int unknown)
    {
        var xml = AAEmu.Game.IO.ClientFileManager.GetFileAsString($"game/worlds/{name}/vegetation.xml");
        if (string.IsNullOrWhiteSpace(xml))
        {
            return;
        }

        var doc = System.Xml.Linq.XDocument.Parse(xml);
        var groups = doc.Descendants().Where(n => n.Name.LocalName.Equals("group", StringComparison.OrdinalIgnoreCase)).Where(n => n.Attribute("id") != null && n.Attribute("modelFileName") != null).ToDictionary(n => (ushort)(int)n.Attribute("id"), n => ((string)n.Attribute("modelFileName")).Trim().Replace((char)92, '/'));
        var data = NavigationModelReader.File($"game/worlds/{name}/cells/{cx:000}_{cy:000}/client/vegetation.dat");
        if (data.Length == 0)
        {
            return;
        }

        if (data.Length < 132 || BitConverter.ToInt32(data, 0) != 1)
        {
            throw new InvalidDataException("Invalid vegetation cell.");
        }

        for (var sector = 0; sector < 16; sector++)
        {
            var offset = BitConverter.ToInt32(data, 4 + 4 * sector);
            var length = BitConverter.ToInt32(data, 68 + 4 * sector);
            if (offset < 0 || length < 0 || offset > data.Length - length || length % 64 != 0)
            {
                throw new InvalidDataException("Invalid vegetation extent.");
            }

            var origin = new Vector3(cx * 1024 + sector / 4 * 256, cy * 1024 + sector % 4 * 256, 0);
            for (var p = offset; p < offset + length; p += 64)
            {
                var id = BitConverter.ToUInt16(data, p + 55);
                if (!groups.TryGetValue(id, out var model) || string.IsNullOrWhiteSpace(model))
                {
                    continue;
                }

                if (!model.StartsWith("game/", StringComparison.OrdinalIgnoreCase))
                {
                    model = "game/" + model.TrimStart('/');
                }

                try
                {
                    var tris = s_models.GetOrAdd(model, path => new(() => NavigationModelReader.Read(NavigationModelReader.File(path)))).Value;
                    var position = V(data, p + 39) + origin;
                    var scale = F(data, p + 51);
                    var angles = new Vector3(data[p + 57], data[p + 58], data[p + 60]) * (MathF.Tau / 255);
                    var rotation = Matrix4x4.CreateRotationX(angles.X) * Matrix4x4.CreateRotationY(angles.Y) * Matrix4x4.CreateRotationZ(angles.Z);
                    Vector3 Transform(Vector3 v)
                    {
                        return Vector3.Transform(v * scale, rotation) + position;
                    }

                    foreach (var t in tris)
                    {
                        triangles.Add(new(Transform(t.A), Transform(t.B), Transform(t.C)));
                    }
                }
                catch (Exception e) when (e is InvalidDataException or ArgumentException or IndexOutOfRangeException)
                {
                    unknown++;
                    triangles.AddRange(Box(V(data, p) + origin, V(data, p + 12) + origin));
                }
            }
        }
    }

    internal static IEnumerable<NavigationTriangle> Box(Vector3 lo, Vector3 hi)
    {
        var v = Enumerable.Range(0, 8).Select(i => new Vector3((i & 1) == 0 ? lo.X : hi.X, (i & 2) == 0 ? lo.Y : hi.Y, (i & 4) == 0 ? lo.Z : hi.Z)).ToArray();
        int[] f = [0, 2, 3, 0, 3, 1, 4, 5, 7, 4, 7, 6, 0, 1, 5, 0, 5, 4, 2, 6, 7, 2, 7, 3, 0, 4, 6, 0, 6, 2, 1, 3, 7, 1, 7, 5];
        for (var i = 0; i < f.Length; i += 3)
        {
            yield return new(v[f[i]], v[f[i + 1]], v[f[i + 2]]);
        }
    }

    public bool Floor(float x, float y, float bottom, float top, out Vector3 position, out float normalZ, out float depth)
    {
        position = new(x, y, float.NegativeInfinity);
        normalZ = 0;
        depth = 0;
        if (x < 0 || y < 0 || x >= world.Template.CellX * 1024 || y >= world.Template.CellY * 1024)
        {
            return false;
        }

        if (!AAEmu.Game.IO.ClientFileManager.FileExists($"game/worlds/{world.Template.Name}/cells/{(int)x / 1024:000}_{(int)y / 1024:000}/client/terrain/heightmap.dat"))
        {
            return false;
        }

        var terrain = world.GetHeight(x, y);
        // GetHeight lazily fills this cell. A failed/missing heightmap cannot be treated as Z=0.
        var cell = world.Template.Cells[(int)x / 1024, (int)y / 1024];
        if (cell?.Loaded != true || cell.HeightMap == null)
        {
            return false;
        }

        if (terrain >= bottom && terrain <= top)
        {
            position.Z = terrain;
            var dx = (world.GetHeight(x + 0.125f, y) - world.GetHeight(Math.Max(0, x - 0.125f), y)) / 0.25f;
            var dy = (world.GetHeight(x, y + 0.125f) - world.GetHeight(x, Math.Max(0, y - 0.125f))) / 0.25f;
            normalZ = 1 / MathF.Sqrt(1 + dx * dx + dy * dy);
        }

        foreach (var t in Triangles(new(x, y, bottom), new(x, y, top)))
        {
            if (t.Ray(new(x, y, top + 0.001f), new(x, y, bottom - 0.001f), out var f))
            {
                var z = top + 0.001f - f * (top - bottom + 0.002f);
                if (z > position.Z)
                {
                    position.Z = z;
                    normalZ = Math.Abs(t.Normal.Z);
                }
            }
        }

        if (!float.IsFinite(position.Z))
        {
            return false;
        }

        // The server's authored water volumes, including rivers, decide wading.
        if (world.IsWater(new(x, y, position.Z + 1.3f)))
        {
            depth = 1.31f;
        }

        return true;
    }

    public bool Clear(Vector3 a, Vector3 b, NavigationBody body)
    {
        var low = body.StepUp + body.Radius;
        var high = Math.Max(low, body.Height - body.Radius);
        var count = Math.Max(1, (int)Math.Ceiling((high - low) / body.Radius));
        foreach (var t in Triangles(a, b, body.Radius))
        {
            for (var i = 0; i <= count; i++)
            {
                var offset = new Vector3(0, 0, low + (high - low) * i / count);
                if (t.NearSegment(a + offset, b + offset, body.Radius))
                {
                    return false;
                }
            }
        }

        return true;
    }

    public bool Visible(Vector3 from, Vector3 to)
    {
        var a = from + Vector3.UnitZ;
        var b = to + Vector3.UnitZ;
        foreach (var t in Triangles(a, b))
        {
            if (t.Ray(a, b, out var f) && f > 0.001f && f < 0.999f)
            {
                return false;
            }
        }

        var count = Math.Max(1, (int)Math.Ceiling(Vector2.Distance(new(a.X, a.Y), new(b.X, b.Y)) / 0.5f));
        for (var i = 1; i < count; i++)
        {
            var p = Vector3.Lerp(a, b, (float)i / count);
            if (world.GetHeight(p.X, p.Y) > p.Z)
            {
                return false;
            }
        }

        return true;
    }
}
