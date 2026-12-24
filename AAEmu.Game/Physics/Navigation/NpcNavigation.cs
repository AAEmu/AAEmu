using System.Diagnostics;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models;
using AAEmu.Game.Models.Game.NPChar;
using AAEmu.Game.Models.Game.Skills;
using AAEmu.Game.Models.Game.Units;
using Jitter2.LinearMath;

namespace AAEmu.Game.Physics.Navigation;

/// <summary>Managed terrain and static obstacle navigation for grounded NPCs.</summary>
public static class NpcNavigation
{
    private static bool s_ready;
    public static bool Enabled => s_ready && AppConfiguration.Instance.NpcNavigation.Enabled;

    public static void Initialize()
    {
        if (!AppConfiguration.Instance.NpcNavigation.Enabled)
        {
            return;
        }

        s_ready = true;
    }

    private static bool Supports(Npc npc)
    {
        return Enabled && !npc.CanFly && npc.Transform.Parent == null && npc.ParentWorld != null && !npc.IsUnderWater;
    }

    public static void Reset(Npc npc)
    {
        npc.Navigation.Reset();
        s_chases.Remove(npc);
    }

    public static bool TryStep(Npc npc, JVector goal, float distance, out JVector position)
    {
        position = default;
        if (!Supports(npc))
        {
            return false;
        }

        if (Query(npc, 0, goal, distance, 0, out position) != 1)
        {
            position = npc.Transform.World.Position;
        }

        return true;
    }

    public static bool CanHit(Npc npc, BaseUnit victim, float reach)
    {
        if (!Supports(npc))
        {
            return true;
        }

        return npc.GetDistanceTo(victim, true) <= reach && Query(npc, 3, victim.Transform.World.Position, 0, 0, out _) == 2;
    }

    public static bool TryChase(Npc npc, BaseUnit victim, float distance, byte flags, float reach)
    {
        if (!Supports(npc) || victim == null || victim.ParentWorld != npc.ParentWorld || (victim.Transform.World.Position - npc.Transform.World.Position).Length() > LocalNavigator.Range)
        {
            // The legacy chase takes over without inheriting local obstruction immunity.
            Reset(npc);
            return false;
        }

        var start = npc.Transform.World.Position;
        if (npc.Navigation.HasDifferentVictim(victim.ObjId))
        {
            Reset(npc);
        }

        var result = Query(npc, 1, victim.Transform.World.Position, distance, reach + npc.ModelSize + victim.ModelSize, out var next);
        ApplyChaseResult(npc, victim.ObjId, (NavigationResult)result, start, next, distance, flags, Stopwatch.GetTimestamp());
        return true;
    }

    internal static void ApplyChaseResult(Npc npc, uint victim, NavigationResult result,
        JVector start, JVector next, float distance, byte flags, long now)
    {
        if (result == NavigationResult.Step)
        {
            npc.MoveTowards(next, distance, flags, 0.001f);
            if ((npc.Transform.World.Position - start).Length() > 0.005f)
            {
                npc.Navigation.Reset();
            }
        }
        else if (result == NavigationResult.Arrived)
        {
            npc.Navigation.Reset();
            npc.StopMovement();
        }
        else if (result == NavigationResult.Blocked)
        {
            npc.StopMovement();
            npc.Navigation.Blocked(victim, now);
        }
        else if (result == NavigationResult.Unavailable)
        {
            npc.Navigation.Reset();
        }

        // Replanning does not extend an existing obstruction deadline.
        // Pending searches alone still cannot start protection.
        if (npc.Navigation.HasExpired(victim, now))
        {
            Reset(npc);
            npc.Ai.GoToReturn();
            npc.Hp = npc.MaxHp;
            npc.Mp = npc.MaxMp;
            npc.BroadcastPacket(new SCUnitPointsPacket(npc.ObjId, npc.Hp, npc.Mp), true);
        }
    }

    public static bool TryWalk(Npc npc, JVector goal, float distance, byte flags)
    {
        // Preserve the return-home caller's long-distance handoff. Its
        // MoveTowards fallback still validates each individual movement step.
        if ((goal - npc.Transform.World.Position).Length() > LocalNavigator.Range)
        {
            return false;
        }

        return TryWalk(npc, goal, distance, flags, out _);
    }

    public static bool TryWalk(Npc npc, JVector goal, float distance, byte flags, out NavigationResult result)
    {
        result = NavigationResult.Unavailable;
        if (!Supports(npc))
        {
            return false;
        }

        if ((goal - npc.Transform.World.Position).Length() > LocalNavigator.Range)
        {
            result = NavigationResult.Blocked;
            npc.StopMovement();
            return true;
        }

        result = (NavigationResult)Query(npc, 2, goal, distance, 0, out var next);
        if (result == NavigationResult.Step)
        {
            npc.MoveTowards(next, distance, flags, 0.001f);
        }
        else
        {
            npc.StopMovement();
        }

        return true;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Npc, Chase> s_chases = new();
    private sealed class Chase
    {
        public System.Numerics.Vector3 Start;
        public System.Numerics.Vector3 Goal;
        public float Reach;
        public LocalNavigator.Search Search;
        public Queue<System.Numerics.Vector3> Route = [];
        public long? Failed;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Npc, object> s_errors = new();
    private static int Query(Npc npc, uint mode, JVector goal, float distance, float reach, out JVector next)
    {
        try
        {
            return QueryCore(npc, mode, goal, distance, reach, out next);
        }
        catch (Exception e) when (e is IOException or ArgumentException or IndexOutOfRangeException or OverflowException)
        {
            next = npc.Transform.World.Position;
            s_errors.GetValue(npc, _ =>
            {
                NLog.LogManager.GetCurrentClassLogger().Warn(e, "NPC {0} navigation data query failed", npc.ObjId);
                return new object();
            });
            return -1;
        }
    }

    private static int QueryCore(Npc npc, uint mode, JVector goal, float distance, float reach, out JVector next)
    {
        next = npc.Transform.World.Position;
        if (mode == 4)
        {
            s_chases.Remove(npc);
            return 2;
        }

        static System.Numerics.Vector3 V(JVector p)
        {
            return new(p.X, p.Y, p.Z);
        }

        var from = V(npc.Transform.World.Position);
        var target = V(goal);
        var scene = new ClientNavigationWorld(npc.ParentWorld);
        var body = new NavigationBody(Math.Clamp(npc.ModelSize, 0.2f, 4f), Math.Max(1.8f, npc.ModelSize * 2f));
        var nav = new LocalNavigator(scene, body);
        if (mode == 3)
        {
            return scene.Visible(from, target) ? 2 : -2;
        }

        if (mode == 0)
        {
            if (!nav.TryStep(from, target, distance, out var p))
            {
                return -2;
            }

            next = new(p.X, p.Y, p.Z);
            return 1;
        }

        bool Reached(System.Numerics.Vector3 p)
        {
            return mode == 2 ? nav.IsAtDestination(p, target) : System.Numerics.Vector3.Distance(p, target) <= reach && scene.Visible(p, target);
        }

        if (Reached(from))
        {
            s_chases.Remove(npc);
            return 2;
        }

        var chase = s_chases.GetValue(npc, _ => new() { Start = from, Goal = target, Reach = reach });
        if (System.Numerics.Vector3.Distance(chase.Goal, target) > 0.65f || System.Numerics.Vector3.Distance(chase.Start, from) > 0.05f || Math.Abs(chase.Reach - reach) > 0.05f)
        {
            chase.Search = null;
            chase.Route.Clear();
            chase.Goal = target;
            chase.Start = from;
            chase.Reach = reach;
            chase.Failed = null;
        }

        while (chase.Route.TryPeek(out var corner) && System.Numerics.Vector3.Distance(corner, from) < 0.02f)
        {
            chase.Route.Dequeue();
        }

        if (chase.Route.TryPeek(out var q) && nav.TryStep(from, q, distance, out var at))
        {
            chase.Start = at;
            next = new(at.X, at.Y, at.Z);
            return 1;
        }

        chase.Route.Clear();
        if (nav.TryStep(from, target, distance, out var direct) && System.Numerics.Vector3.Distance(from, direct) > 0.005f)
        {
            s_chases.Remove(npc);
            next = new(direct.X, direct.Y, direct.Z);
            return 1;
        }

        if (chase.Failed.HasValue && Stopwatch.GetElapsedTime(chase.Failed.Value).TotalMilliseconds < 750)
        {
            return -2;
        }

        chase.Search ??= nav.Begin(from, target);
        Queue<System.Numerics.Vector3> route;
        var result = mode == 2 ? chase.Search.AdvanceToGoal(out route) : chase.Search.Advance(Reached, out route);
        if (result == NavigationResult.Arrived)
        {
            chase.Search = null;
            chase.Route = route;
            if (route.TryPeek(out var step) && nav.TryStep(from, step, distance, out var p))
            {
                chase.Start = p;
                next = new(p.X, p.Y, p.Z);
                return 1;
            }
        }

        if (result == NavigationResult.Blocked)
        {
            chase.Search = null;
            chase.Failed = Stopwatch.GetTimestamp();
        }

        return result == NavigationResult.Pending ? 0 : -2;
    }
}

/// <summary>One continuous period of physical obstruction, measured with the monotonic clock.</summary>
public sealed class NpcNavigationState
{
    private readonly object _gate = new();
    private uint _victim;
    private long? _since;
    public bool HasDifferentVictim(uint target)
    {
        lock (_gate)
        {
            return _victim != 0 && _victim != target;
        }
    }

    public bool IsImmune(uint target)
    {
        lock (_gate)
        {
            return _since.HasValue && target != 0 && target == _victim;
        }
    }

    public bool HasExpired(uint victim, long now)
    {
        lock (_gate)
        {
            return HasExpiredCore(victim, now);
        }
    }

    private bool HasExpiredCore(uint victim, long now)
    {
        return _victim == victim && _since.HasValue &&
            Stopwatch.GetElapsedTime(_since.Value, now) >= TimeSpan.FromSeconds(5);
    }

    public bool Blocked(uint victim, long now)
    {
        lock (_gate)
        {
            if (_victim != victim || !_since.HasValue)
            {
                _victim = victim;
                _since = now;
            }

            return HasExpiredCore(victim, now);
        }
    }

    public void Reset()
    {
        lock (_gate)
        {
            _victim = 0;
            _since = null;
        }
    }
}

public sealed class NpcNavigationConfig
{
    /// <summary>Uses the configured 1.2 client sources. Disabled by default.</summary>
    public bool Enabled { get; set; }
}
