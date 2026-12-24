using System.Numerics;
using System.Text;
using AAEmu.Game.IO;

namespace AAEmu.Game.Physics.Navigation;

/// <summary>Reads collision slot 0 from 1.2 CryTek 0x744/0x745 models, including render-shared physics meshes.</summary>
public static class NavigationModelReader
{
    private readonly record struct Chunk(uint Type, int Id, int Offset, int Size);
    private static int I(byte[] d, int p)
    {
        return BitConverter.ToInt32(d, p);
    }

    private static float F(byte[] d, int p)
    {
        return BitConverter.ToSingle(d, p);
    }

    private static Vector3 V(byte[] d, int p)
    {
        return new(F(d, p), F(d, p + 4), F(d, p + 8));
    }

    public static NavigationTriangle[] Read(byte[] data)
    {
        if (data.Length < 20 || Encoding.ASCII.GetString(data, 0, 6) != "CryTek")
        {
            throw new InvalidDataException("Not a CryTek model.");
        }

        var version = I(data, 12);
        if (version is not (0x744 or 0x745))
        {
            throw new InvalidDataException("Unsupported CGF version.");
        }

        var table = I(data, 16);
        var count = I(data, table);
        if (count < 0 || count > 100000)
        {
            throw new InvalidDataException("Invalid CGF chunk count.");
        }

        var chunks = new Dictionary<int, Chunk>();
        for (var i = 0; i < count; i++)
        {
            var p = checked(table + 4 + i * (version == 0x744 ? 16 : 20));
            var offset = I(data, p + 8);
            var size = version == 0x745 ? I(data, p + 16) : data.Length - offset;
            if (offset < 0 || size < 16 || offset > data.Length - size)
            {
                throw new InvalidDataException("Invalid CGF extent.");
            }

            chunks.Add(I(data, p + 12), new((uint)I(data, p), I(data, p + 12), offset, size));
        }

        byte[] Body(Chunk c)
        {
            return data[(c.Offset + 16)..(c.Offset + c.Size)];
        }

        var output = new List<NavigationTriangle>();
        foreach (var mesh in chunks.Values.Where(c => c.Type == 0xCCCC0000))
        {
            var m = Body(mesh);
            if (m.Length < 108 || !chunks.TryGetValue(I(m, 92), out var phys) || phys.Type != 0xCCCC0018)
            {
                continue;
            }

            var size = I(data, phys.Offset + 16);
            if (size < 72 || size > phys.Size - 40)
            {
                throw new InvalidDataException("Invalid CGF physics extent.");
            }

            var blob = data[(phys.Offset + 40)..(phys.Offset + 40 + size)];
            var nodes = chunks.Values.Where(c => c.Type == 0xCCCC000B && Body(c).Length >= 148 && I(Body(c), 64) == mesh.Id).ToArray();
            if (nodes.Length == 0)
            {
                continue;
            }

            var triangles = Physics(blob, Stream(m, 0), Stream(m, 5));
            foreach (var node in nodes)
            {
                var tm = Matrix4x4.Identity;
                var current = node;
                var seen = new HashSet<int>();
                while (seen.Add(current.Id))
                {
                    var b = Body(current);
                    tm *= new Matrix4x4(F(b, 84), F(b, 88), F(b, 92), 0, F(b, 100), F(b, 104), F(b, 108), 0, F(b, 116), F(b, 120), F(b, 124), 0, 0, 0, 0, 1);
                    if (!chunks.TryGetValue(I(b, 68), out current) || current.Type != 0xCCCC000B)
                    {
                        break;
                    }
                }

                // Physics proxies use the node chain's rotation, without node translation or scale.
                var x = Vector3.Normalize(new(tm.M11, tm.M12, tm.M13));
                var y = Vector3.Normalize(new(tm.M21, tm.M22, tm.M23));
                var z = Vector3.Normalize(new(tm.M31, tm.M32, tm.M33));
                if (!float.IsFinite(x.X) || !float.IsFinite(y.X) || !float.IsFinite(z.X))
                {
                    continue;
                }

                Vector3 Rotate(Vector3 p)
                {
                    return p.X * x + p.Y * y + p.Z * z;
                }

                foreach (var t in triangles)
                {
                    output.Add(new(Rotate(t.A), Rotate(t.B), Rotate(t.C)));
                }
            }
        }

        return output.ToArray();
        (int Count, int Stride, byte[] Bytes) Stream(byte[] m, int kind)
        {
            if (!chunks.TryGetValue(I(m, 28 + kind * 4), out var stream))
            {
                if (kind == 0)
                {
                    return Stream(m, 15);
                }

                return (0, 0, []);
            }

            var b = Body(stream);
            var n = I(b, 8);
            var stride = I(b, 12);
            if (n < 0 || stride < 0 || (long)n * stride > b.Length - 24)
            {
                throw new InvalidDataException("Invalid CGF data stream.");
            }

            return (n, stride, b[24..(24 + n * stride)]);
        }
    }

    private static NavigationTriangle[] Physics(byte[] d, (int Count, int Stride, byte[] Bytes) render, (int Count, int Stride, byte[] Bytes) indices)
    {
        if (I(d, 0) != 1)
        {
            throw new InvalidDataException("Unsupported physics version.");
        }

        var type = I(d, 68);
        if (type == 0) // oriented box, 64 byte primitive
        {
            var p = 72;
            var center = V(d, p + 40);
            var extent = V(d, p + 52);
            var x = V(d, p);
            var y = V(d, p + 12);
            var z = V(d, p + 24);
            var points = new Vector3[8];
            for (var i = 0; i < 8; i++)
            {
                points[i] = center + x * ((i & 1) == 0 ? -extent.X : extent.X) + y * ((i & 2) == 0 ? -extent.Y : extent.Y) + z * ((i & 4) == 0 ? -extent.Z : extent.Z);
            }

            int[] faces = [0, 2, 3, 0, 3, 1, 4, 5, 7, 4, 7, 6, 0, 1, 5, 0, 5, 4, 2, 6, 7, 2, 7, 3, 0, 4, 6, 0, 6, 2, 1, 3, 7, 1, 7, 5];
            return Enumerable.Range(0, 12).Select(i => new NavigationTriangle(points[faces[i * 3]], points[faces[i * 3 + 1]], points[faces[i * 3 + 2]])).ToArray();
        }

        if (type is 4 or 5 or 6)
        {
            var center = V(d, 72);
            var axis = type == 4 ? Vector3.UnitZ : Vector3.Normalize(V(d, 84));
            var radius = F(d, type == 4 ? 84 : 96);
            var half = type == 4 ? 0 : F(d, 100);
            if (!float.IsFinite(radius) || radius <= 0 || !float.IsFinite(axis.X))
            {
                throw new InvalidDataException("Invalid rounded primitive.");
            }

            var u = Vector3.Normalize(Vector3.Cross(axis, Math.Abs(axis.Z) < 0.9f ? Vector3.UnitZ : Vector3.UnitX));
            var v = Vector3.Cross(axis, u);
            const int around = 16;
            var rings = new List<Vector3[]>();
            // Circumscribe curved proxies so chords cannot open gaps inside a solid.
            var expanded = radius / MathF.Cos(MathF.PI / around);
            for (var ring = 0; ring <= 12; ring++)
            {
                var angle = -MathF.PI / 2 + MathF.PI * ring / 12;
                var z = type == 5 ? (ring < 6 ? -half : half) : MathF.Sin(angle) * expanded + (ring < 6 ? -half : half);
                var r = type == 5 ? expanded : MathF.Cos(angle) * expanded;
                rings.Add(Enumerable.Range(0, around).Select(i => center + axis * z + r * (u * MathF.Cos(i * MathF.Tau / around) + v * MathF.Sin(i * MathF.Tau / around))).ToArray());
            }

            var triangles = new List<NavigationTriangle>();
            for (var ring = 0; ring + 1 < rings.Count; ring++)
            {
                for (var i = 0; i < around; i++)
                {
                    var j = (i + 1) % around;
                    triangles.Add(new(rings[ring][i], rings[ring][j], rings[ring + 1][j]));
                    triangles.Add(new(rings[ring][i], rings[ring + 1][j], rings[ring + 1][i]));
                }
            }

            if (type == 5)
            {
                for (var i = 0; i < around; i++)
                {
                    triangles.Add(new(center - axis * half, rings[0][i], rings[0][(i + 1) % around]));
                    triangles.Add(new(center + axis * half, rings[^1][(i + 1) % around], rings[^1][i]));
                }
            }

            return triangles.ToArray();
        }

        if (type != 1)
        {
            throw new InvalidDataException($"Unsupported collision primitive {type}.");
        }

        var nv = I(d, 72);
        var nt = I(d, 76);
        var flags = I(d, 84);
        var at = 88;
        if (nv < 0 || nv > 1000000 || nt < 0 || nt > 1000000)
        {
            throw new InvalidDataException("Invalid physics mesh count.");
        }

        ushort[] map = [];
        if (d[at++] != 0)
        {
            map = new ushort[nv];
            for (var i = 0; i < nv; i++)
            {
                map[i] = BitConverter.ToUInt16(d, at);
                at += 2;
            }
        }

        ushort[] foreign = [];
        if (d[at++] != 0)
        {
            foreign = new ushort[nt];
            for (var i = 0; i < nt; i++)
            {
                foreign[i] = BitConverter.ToUInt16(d, at);
                at += 2;
            }
        }

        var shared = foreign.Length > 0 && (flags & 0x400000) == 0;
        var vertices = new Vector3[shared || (flags & 1) != 0 ? render.Count : nv];
        for (var i = 0; i < vertices.Length; i++)
        {
            if (shared || (flags & 1) != 0)
            {
                var p = i * render.Stride;
                vertices[i] = render.Stride == 12 ? V(render.Bytes, p) : new((float)BitConverter.ToHalf(render.Bytes, p), (float)BitConverter.ToHalf(render.Bytes, p + 2), (float)BitConverter.ToHalf(render.Bytes, p + 4));
            }
            else
            {
                vertices[i] = V(d, at);
                at += 12;
            }
        }

        var result = new NavigationTriangle[nt];
        for (var i = 0; i < nt; i++)
        {
            var ids = new int[3];
            for (var j = 0; j < 3; j++)
            {
                var index = shared ? BitConverter.ToUInt16(indices.Bytes, (foreign[i] * 3 + j) * indices.Stride) : BitConverter.ToUInt16(d, at);
                if (!shared)
                {
                    at += 2;
                }

                ids[j] = map.Length > index ? map[index] : index;
                if (ids[j] >= vertices.Length)
                {
                    throw new InvalidDataException("Physics index outside vertex stream.");
                }
            }

            result[i] = new(vertices[ids[0]], vertices[ids[1]], vertices[ids[2]]);
        }

        return result;
    }

    internal static byte[] File(string path)
    {
        using var stream = ClientFileManager.GetFileStream(path);
        if (stream == null)
        {
            return [];
        }

        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }
}
