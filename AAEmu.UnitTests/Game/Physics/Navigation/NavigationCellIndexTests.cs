using System.Numerics;
using AAEmu.Game.Physics.Navigation;

namespace AAEmu.UnitTests.Game.Physics.Navigation;

public class NavigationCellIndexTests
{
    [Test]
    [Arguments(-1, -1)]
    [Arguments(-1, 0)]
    [Arguments(-1, 1)]
    [Arguments(0, -1)]
    [Arguments(0, 1)]
    [Arguments(1, -1)]
    [Arguments(1, 0)]
    [Arguments(1, 1)]
    public async Task Query_ObstacleExtendsIntoNeighbor_ReturnsCollisionForMovementSightAndFloor(int dx, int dy)
    {
        var center = new Vector3(
            (1 + dx) * 1024 + (dx < 0 ? 1020 : dx > 0 ? 4 : 512),
            (1 + dy) * 1024 + (dy < 0 ? 1020 : dy > 0 ? 4 : 512), 1.5f);
        var min = center - new Vector3(1, 1, 1.5f);
        var max = center + new Vector3(1, 1, 1.5f);
        var geometry = new NavigationGeometry(ClientNavigationWorld.Box(min, max));
        var origin = new Vector3(1536, 1536, 0);
        var index = NavigationCellIndex.Create(3, 3, (x, y) => x == 1 && y == 1
            ? [(Vector3.Min(min, origin), Vector3.Max(max, origin))]
            : []);
        NavigationGeometry Load(int x, int y)
        {
            return x == 1 && y == 1 ? geometry : new([]);
        }

        var from = center - Vector3.UnitX * 2;
        var to = center + Vector3.UnitX * 2;
        var sight = index.Query(from, to, 0, Load).Any(t => t.Ray(from, to, out _));
        var movement = index.Query(from, to, 0.3f, Load).Any(t => t.NearSegment(from, to, 0.3f));
        var above = center + Vector3.UnitZ * 3;
        var below = center - Vector3.UnitZ * 3;
        var floor = index.Query(above, below, 0, Load).Any(t => t.Ray(above, below, out _));

        await Assert.That(sight).IsTrue();
        await Assert.That(movement).IsTrue();
        await Assert.That(floor).IsTrue();
    }

    [Test]
    public async Task Query_PlacementExtendsAcrossMultipleCells_LoadsDistantOwnerOnlyOnce()
    {
        var geometry = new NavigationGeometry(ClientNavigationWorld.Box(new(3500, 10, 0), new(3502, 12, 3)));
        var index = NavigationCellIndex.Create(5, 1, (x, y) => x == 0
            ? [(new Vector3(0, 10, 0), new Vector3(3502, 12, 3))]
            : []);
        var loads = new List<(int, int)>();
        NavigationGeometry Load(int x, int y)
        {
            loads.Add((x, y));
            return x == 0 ? geometry : new([]);
        }

        var from = new Vector3(3000, 11, 1);
        var to = new Vector3(3600, 11, 1);
        var hit = index.Query(from, to, 0, Load).Any(t => t.Ray(from, to, out _));

        await Assert.That(hit).IsTrue();
        await Assert.That(loads.Count(c => c == (0, 0))).IsEqualTo(1);
        await Assert.That(loads.Contains((4, 0))).IsFalse();
    }

    [Test]
    public async Task Query_OverhangingWorldEdge_ClipsPlacementWithoutLoadingOutsideWorld()
    {
        var geometry = new NavigationGeometry(ClientNavigationWorld.Box(new(1, 1, 0), new(3, 3, 3)));
        var index = NavigationCellIndex.Create(1, 1, (_, _) =>
            [(new Vector3(-100, -100, 0), new Vector3(1100, 1100, 3))]);
        var loads = new List<(int, int)>();
        NavigationGeometry Load(int x, int y)
        {
            loads.Add((x, y));
            return geometry;
        }

        var from = new Vector3(0.5f, 2, 1);
        var to = new Vector3(4, 2, 1);
        var hit = index.Query(from, to, 0, Load).Any(t => t.Ray(from, to, out _));

        await Assert.That(hit).IsTrue();
        await Assert.That(loads.Count).IsEqualTo(1);
        await Assert.That(loads[0]).IsEqualTo((0, 0));
    }

    [Test]
    public async Task Query_RadiusOverlapsNeighbor_ReturnsObstacleWithoutEndpointCrossing()
    {
        var geometry = new NavigationGeometry(ClientNavigationWorld.Box(new(1024.1f, 10, 0), new(1025, 12, 3)));
        var index = NavigationCellIndex.Create(2, 1, (x, _) => x == 1
            ? [(new Vector3(1024.1f, 10, 0), new Vector3(1025, 12, 3))]
            : []);
        var from = new Vector3(1023.9f, 10, 1);
        var to = new Vector3(1023.9f, 12, 1);
        var hit = index.Query(from, to, 0.3f,
            (x, _) => x == 1 ? geometry : new([])).Any(t => t.NearSegment(from, to, 0.3f));

        await Assert.That(hit).IsTrue();
    }

    [Test]
    [Arguments(float.NaN)]
    [Arguments(float.PositiveInfinity)]
    public async Task Create_NonFinitePlacementBounds_RejectsInvalidData(float value)
    {
        await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() =>
            NavigationCellIndex.Create(1, 1, (_, _) =>
                [(new Vector3(value, 0, 0), new Vector3(10, 10, 3))])));
    }
}
