using System.Diagnostics;
using System.Numerics;
using AAEmu.Game.Physics.Navigation;

namespace AAEmu.UnitTests.Game.Physics.Navigation;

public class LocalNavigatorTests
{
    private sealed class Scene : INavigationWorld
    {
        public NavigationGeometry Geometry = new([]);
        public bool Missing;
        public float Water;
        public bool Floor(float x, float y, float bottom, float top, out Vector3 p, out float normal, out float depth)
        {
            p = new(x, y, 10);
            normal = 1;
            depth = Water;
            return !Missing && bottom <= 10 && top >= 10;
        }

        public bool Clear(Vector3 a, Vector3 b, NavigationBody body)
        {
            foreach (var t in Geometry.Query(a, b, body.Radius))
            {
                if (t.NearSegment(a + Vector3.UnitZ, b + Vector3.UnitZ, body.Radius))
                {
                    return false;
                }
            }

            return true;
        }

        public bool Visible(Vector3 a, Vector3 b)
        {
            foreach (var t in Geometry.Query(a, b))
            {
                if (t.Ray(a + Vector3.UnitZ, b + Vector3.UnitZ, out _))
                {
                    return false;
                }
            }

            return true;
        }
    }

    [Test]
    public async Task TryStep_ArbitraryHeading_PreservesDistanceAndDestination()
    {
        var scene = new Scene();
        var nav = new LocalNavigator(scene, new());
        var a = new Vector3(100.13f, 100.27f, 10);
        var b = new Vector3(110.2f, 103.1f, 10);
        await Assert.That(nav.TryStep(a, b, 0.54f, out var p)).IsTrue();
        await Assert.That(Math.Abs(Vector3.Distance(a, p) - 0.54f) < 0.001f).IsTrue();
        await Assert.That(nav.TryStep(p, b, 20, out p)).IsTrue();
        await Assert.That(Vector3.Distance(p, b) < 0.001f).IsTrue();
    }

    [Test]
    public async Task Advance_NewWall_ReturnsExecutableDetour()
    {
        var scene = new Scene();
        var nav = new LocalNavigator(scene, new());
        var a = new Vector3(0, 0, 10);
        var b = new Vector3(4, 0, 10);
        await Assert.That(nav.TryStep(a, b, 4, out _)).IsTrue();
        scene.Geometry = new([new(new(2, -1, 10), new(2, 1, 10), new(2, 1, 13)), new(new(2, -1, 10), new(2, 1, 13), new(2, -1, 13))]);
        await Assert.That(nav.TryStep(a, b, 4, out _)).IsFalse();
        var search = nav.Begin(a, b);
        Queue<Vector3> route = [];
        var result = NavigationResult.Pending;
        for (var i = 0; i < 100 && result == NavigationResult.Pending; i++)
        {
            result = search.Advance(p => Vector3.Distance(p, b) < 0.3f, out route);
        }

        await Assert.That(result).IsEqualTo(NavigationResult.Arrived);
        foreach (var corner in route)
        {
            await Assert.That(nav.TryStep(a, corner, 40, out var next)).IsTrue();
            a = next;
        }

        await Assert.That(Vector3.Distance(a, b) < 0.3f).IsTrue();
    }

    [Test]
    public async Task TryStep_UnsupportedFloorOrWater_BlocksMovement()
    {
        var scene = new Scene();
        var nav = new LocalNavigator(scene, new());
        var a = new Vector3(0, 0, 10);
        scene.Missing = true;
        await Assert.That(nav.TryStep(a, Vector3.UnitX, 1, out _)).IsFalse();
        scene.Missing = false;
        scene.Water = 2;
        await Assert.That(nav.TryStep(a, new(1, 0, 10), 1, out _)).IsFalse();
        scene.Water = 0;
        await Assert.That(nav.TryStep(new(0, 0, 20), new(1, 0, 20), 1, out _)).IsFalse();
    }

    [Test]
    public async Task Advance_ProbeLimits_ReturnsPendingThenBlocked()
    {
        var nav = new LocalNavigator(new Scene(), new());
        var search = nav.Begin(new(0, 0, 10), new(10, 0, 10));
        await Assert.That(search.Advance(_ => false, out _, sliceProbes: 1)).IsEqualTo(NavigationResult.Pending);
        var result = NavigationResult.Pending;
        for (var i = 0; i < 100 && result == NavigationResult.Pending; i++)
        {
            result = search.Advance(_ => false, out _, totalProbes: 20);
        }

        await Assert.That(result).IsEqualTo(NavigationResult.Blocked);
    }

    [Test]
    public async Task Blocked_FiveSecondsOrNewVictim_ExpiresOrRestartsTimer()
    {
        var state = new NpcNavigationState();
        var now = Stopwatch.GetTimestamp();
        await Assert.That(state.Blocked(42, now)).IsFalse();
        await Assert.That(state.IsImmune(42)).IsTrue();
        await Assert.That(state.IsImmune(43)).IsFalse();
        await Assert.That(state.Blocked(42, now + (long)(4.999 * Stopwatch.Frequency))).IsFalse();
        await Assert.That(state.Blocked(42, now + 5 * Stopwatch.Frequency)).IsTrue();
        await Assert.That(state.Blocked(43, now + 5 * Stopwatch.Frequency)).IsFalse();
        state.Reset();
        await Assert.That(state.IsImmune(43)).IsFalse();
    }

    [Test]
    public async Task Visible_ElevatedTarget_RequiresClearSight()
    {
        var scene = new Scene();
        var a = new Vector3(0, 0, 10);
        var b = new Vector3(6, 0, 15);
        await Assert.That(scene.Visible(a, b)).IsTrue();
        scene.Geometry = new([new(new(3, -2, 10), new(3, 2, 10), new(3, 2, 20)), new(new(3, -2, 10), new(3, 2, 20), new(3, -2, 20))]);
        await Assert.That(scene.Visible(a, b)).IsFalse();
    }

    [Test]
    public async Task AdvanceToGoal_OffGridDestination_ReturnsExactExecutableEndpoint()
    {
        var scene = new Scene
        {
            Geometry = new([new(new(2, -1, 10), new(2, 1, 10), new(2, 1, 13)), new(new(2, -1, 10), new(2, 1, 13), new(2, -1, 13))])
        };
        var nav = new LocalNavigator(scene, new());
        var start = new Vector3(0, 0, 10);
        var goal = new Vector3(4.125f, 0.125f, 10);
        await Assert.That(nav.TryStep(start, goal, 10, out _)).IsFalse();
        var search = nav.Begin(start, goal);
        var result = NavigationResult.Pending;
        Queue<Vector3> route = [];
        for (var i = 0; i < 100 && result == NavigationResult.Pending; i++)
        {
            result = search.AdvanceToGoal(out route);
        }

        await Assert.That(result).IsEqualTo(NavigationResult.Arrived);
        await Assert.That(route.Last()).IsEqualTo(goal);
        foreach (var corner in route)
        {
            await Assert.That(nav.TryStep(start, corner, 40, out var next)).IsTrue();
            start = next;
        }

        await Assert.That(start).IsEqualTo(goal);
    }

    [Test]
    public async Task AdvanceToGoal_BlockedFinalConnection_DoesNotReportArrival()
    {
        var scene = new Scene
        {
            Geometry = new([new(new(4, -20, 10), new(4, 20, 10), new(4, 20, 13)), new(new(4, -20, 10), new(4, 20, 13), new(4, -20, 13))])
        };
        var nav = new LocalNavigator(scene, new());
        var search = nav.Begin(new(0, 0, 10), new(4.125f, 0.125f, 10));
        var result = NavigationResult.Pending;
        for (var i = 0; i < 100 && result == NavigationResult.Pending; i++)
        {
            result = search.AdvanceToGoal(out _);
        }

        await Assert.That(result).IsEqualTo(NavigationResult.Blocked);
    }

    [Test]
    public async Task IsAtDestination_FloorHeightDiffersWithinStepUp_AcceptsSupportedGoal()
    {
        var nav = new LocalNavigator(new Scene(), new());
        await Assert.That(nav.IsAtDestination(new(1, 1, 10), new(1, 1, 10.1f))).IsTrue();
        await Assert.That(nav.IsAtDestination(new(1, 1, 10), new(1, 1, 12))).IsFalse();
    }
}
