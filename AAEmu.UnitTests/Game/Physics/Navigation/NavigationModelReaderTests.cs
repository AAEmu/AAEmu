using System.Numerics;
using System.Text;
using AAEmu.Game.Physics.Navigation;

namespace AAEmu.UnitTests.Game.Physics.Navigation;

public class NavigationModelReaderTests
{
    private static byte[] BoxModel()
    {
        var node = new byte[204];
        var mesh = new byte[108];
        var physics = new byte[40 + 136];
        static void I(byte[] d, int p, int v)
        {
            BitConverter.GetBytes(v).CopyTo(d, p);
        }

        static void F(byte[] d, int p, float v)
        {
            BitConverter.GetBytes(v).CopyTo(d, p);
        }

        I(node, 64, 2);
        I(node, 68, -1);
        for (var i = 0; i < 4; i++)
        {
            F(node, 84 + (i * 4 + i) * 4, 1);
        }

        I(mesh, 92, 3);
        I(physics, 0, unchecked((int)0xCCCC0018));
        I(physics, 4, 0x800);
        I(physics, 16, 136);
        I(physics, 40, 1);
        I(physics, 40 + 68, 0);
        for (var i = 0; i < 3; i++)
        {
            F(physics, 40 + 72 + i * 16, 1);
        }

        F(physics, 40 + 72 + 48, 1);
        for (var i = 0; i < 3; i++)
        {
            F(physics, 40 + 72 + 52 + i * 4, 1);
        }

        var chunks = new[]
        {
            node,
            mesh,
            physics[16..]
        };
        uint[] types = [0xCCCC000B, 0xCCCC0000, 0xCCCC0018];
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        writer.Write(Encoding.ASCII.GetBytes("CryTek"));
        writer.Write((ushort)0);
        writer.Write(0);
        writer.Write(0x745);
        writer.Write(0);
        var offsets = new List<int>();
        for (var i = 0; i < chunks.Length; i++)
        {
            offsets.Add((int)buffer.Position);
            writer.Write(types[i]);
            writer.Write(0x800);
            writer.Write((int)buffer.Position - 8);
            writer.Write(i + 1);
            writer.Write(chunks[i]);
        }

        var table = (int)buffer.Position;
        writer.Write(3);
        for (var i = 0; i < 3; i++)
        {
            writer.Write(types[i]);
            writer.Write(0x800);
            writer.Write(offsets[i]);
            writer.Write(i + 1);
            writer.Write(16 + chunks[i].Length);
        }

        var bytes = buffer.ToArray();
        I(bytes, 16, table);
        return bytes;
    }

    [Test]
    public async Task Read_CompiledBoxProxy_ReturnsSolidTriangles()
    {
        var triangles = NavigationModelReader.Read(BoxModel());
        await Assert.That(triangles.Length).IsEqualTo(12);
        await Assert.That(triangles.Any(t => t.Ray(new(0, 0, 4), new(0, 0, -1), out _))).IsTrue();
        await Assert.That(triangles.Max(t => Math.Max(t.A.Z, Math.Max(t.B.Z, t.C.Z)))).IsEqualTo(2);
    }

    [Test]
    public async Task Read_InvalidChunkExtents_RejectsInput()
    {
        var rejected = false;
        try
        {
            NavigationModelReader.Read(new byte[20]);
        }
        catch (InvalidDataException)
        {
            rejected = true;
        }

        await Assert.That(rejected).IsTrue();
        var bytes = BoxModel();
        BitConverter.GetBytes(int.MaxValue).CopyTo(bytes, 16);
        rejected = false;
        try
        {
            NavigationModelReader.Read(bytes);
        }
        catch (ArgumentException)
        {
            rejected = true;
        }

        await Assert.That(rejected).IsTrue();
    }
}
