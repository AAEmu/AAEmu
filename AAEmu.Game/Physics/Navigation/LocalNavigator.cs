using System.Diagnostics;
using System.Numerics;

namespace AAEmu.Game.Physics.Navigation;

public readonly record struct NavigationBody(float Radius = 0.35f, float Height = 1.8f, float StepUp = 0.5f, float MaxGrade = 1.19f, float MaxDrop = 2f, float WadeDepth = 1.3f)
{
    public NavigationBody() : this(0.35f, 1.8f, 0.5f, 1.19f, 2f, 1.3f)
    {
    }
}

public interface INavigationWorld
{
    bool Floor(float x, float y, float bottom, float top, out Vector3 position, out float normalZ, out float depth);
    bool Clear(Vector3 from, Vector3 to, NavigationBody body);
    bool Visible(Vector3 from, Vector3 to);
}

public enum NavigationResult
{
    Unavailable = -1,
    Blocked = -2,
    Pending = 0,
    Step = 1,
    Arrived = 2
}

/// <summary>25 cm surface checks shared by actual movement and bounded weighted A*.</summary>
public sealed class LocalNavigator(INavigationWorld world, NavigationBody body)
{
    public const float Spacing = 0.25f;
    public const float Range = 40f;
    public bool TryStep(Vector3 from, Vector3 goal, float distance, out Vector3 result)
    {
        result = from;
        if (!Valid(from) || !Valid(goal) || !float.IsFinite(distance) || distance < 0 || !Support(from, from.X, from.Y, body.StepUp, out from) || !world.Clear(from, from, body))
        {
            return false;
        }

        var length = Vector2.Distance(new(from.X, from.Y), new(goal.X, goal.Y));
        if (length > Range && distance > Range)
        {
            return false;
        }

        var fraction = length > 0 ? Math.Min(1, distance / length) : 0;
        var to = Vector3.Lerp(from, goal, fraction);
        return Trace(from, to, out result);
    }

    private static bool Valid(Vector3 p)
    {
        return float.IsFinite(p.X) && float.IsFinite(p.Y) && float.IsFinite(p.Z) && Math.Abs(p.X) < 100000 && Math.Abs(p.Y) < 100000 && Math.Abs(p.Z) < 100000;
    }

    private bool Support(Vector3 from, float x, float y, float drop, out Vector3 p)
    {
        if (!world.Floor(x, y, from.Z - drop, from.Z + body.StepUp, out p, out var normal, out var depth))
        {
            return false;
        }

        return p.Z >= from.Z - drop && p.Z <= from.Z + body.StepUp && normal >= 1 / MathF.Sqrt(1 + body.MaxGrade * body.MaxGrade) && depth <= body.WadeDepth;
    }

    private bool Trace(Vector3 from, Vector3 to, out Vector3 result)
    {
        result = from;
        var count = (int)Math.Ceiling(Vector2.Distance(new(from.X, from.Y), new(to.X, to.Y)) / Spacing);
        for (var i = 1; i <= count; i++)
        {
            var next = Vector3.Lerp(from, to, (float)i / count);
            if (!Support(result, next.X, next.Y, body.MaxDrop, out var p) || p.Z - result.Z > Vector2.Distance(new(p.X, p.Y), new(result.X, result.Y)) * body.MaxGrade + 0.001f || !world.Clear(result, p, body))
            {
                return false;
            }

            result = p;
        }

        return true;
    }

    public bool IsAtDestination(Vector3 from, Vector3 goal)
    {
        return Vector2.Distance(new(from.X, from.Y), new(goal.X, goal.Y)) <= 0.05f && Math.Abs(from.Z - goal.Z) <= body.StepUp;
    }

    private bool TryConnect(Vector3 from, Vector3 goal, out Vector3 end)
    {
        return Trace(from, goal, out end) && Math.Abs(end.Z - goal.Z) <= body.StepUp;
    }

    public Search Begin(Vector3 from, Vector3 goal)
    {
        return new(this, from, goal);
    }

    /// <summary>Keeps the frontier between ticks. A pending slice is not evidence of an unreachable victim.</summary>
    public sealed class Search
    {
        private readonly LocalNavigator _nav;
        private readonly Vector3 _goal;
        private readonly List<Node> _nodes = [];
        private readonly HashSet<(int X, int Y, int Z)> _visited = [];
        private readonly PriorityQueue<(int Parent, int X, int Y), float> _edges = new();
        private int _probes;
        private readonly record struct Node(int X, int Y, Vector3 Position, float Cost, int Parent);
        private static readonly (int X, int Y)[] s_directions = [(1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1)];
        internal Search(LocalNavigator nav, Vector3 start, Vector3 goal)
        {
            _nav = nav;
            _goal = goal;
            if (!nav.TryStep(start, start, 0, out start) || Vector3.Distance(start, goal) > Range)
            {
                return;
            }

            _nodes.Add(new(0, 0, start, 0, -1));
            _visited.Add((0, 0, (int)MathF.Round(start.Z * 100)));
            Enqueue(0);
        }

        private void Enqueue(int parent)
        {
            var n = _nodes[parent];
            var start = _nodes[0].Position;
            foreach (var (dx, dy) in s_directions)
            {
                var (x, y) = (n.X + dx, n.Y + dy);
                var p = new Vector3(start.X + x * Spacing, start.Y + y * Spacing, n.Position.Z);
                if (p.X < Math.Min(start.X, _goal.X) - 3 || p.X > Math.Max(start.X, _goal.X) + 3 || p.Y < Math.Min(start.Y, _goal.Y) - 3 || p.Y > Math.Max(start.Y, _goal.Y) + 3)
                {
                    continue;
                }

                _edges.Enqueue((parent, x, y), n.Cost + Vector3.Distance(n.Position, p) + 1.6f * Vector3.Distance(p, _goal));
            }
        }

        /// <summary>Connects a nearby search node to the exact goal through the same checked movement edges.</summary>
        public NavigationResult AdvanceToGoal(out Queue<Vector3> route, int sliceProbes = 160, int totalProbes = 1024, double milliseconds = 12)
        {
            var end = _goal;
            var result = Advance(p => Vector2.Distance(new(p.X, p.Y), new(_goal.X, _goal.Y)) <= Spacing * 1.5f && _nav.TryConnect(p, _goal, out end), out route, sliceProbes, totalProbes, milliseconds);
            if (result == NavigationResult.Arrived && (!route.TryPeek(out _) || route.Last() != end))
            {
                route.Enqueue(end);
            }

            return result;
        }

        public NavigationResult Advance(Func<Vector3, bool> reached, out Queue<Vector3> route, int sliceProbes = 160, int totalProbes = 1024, double milliseconds = 12)
        {
            route = [];
            var started = Stopwatch.GetTimestamp();
            var stop = _probes + sliceProbes;
            while (_probes < stop && Stopwatch.GetElapsedTime(started).TotalMilliseconds < milliseconds)
            {
                if (_probes >= totalProbes || !_edges.TryDequeue(out var edge, out _))
                {
                    return NavigationResult.Blocked;
                }

                var parent = _nodes[edge.Parent];
                var layer = (int)MathF.Round(parent.Position.Z * 100);
                if (_visited.Contains((edge.X, edge.Y, layer)))
                {
                    continue;
                }

                var origin = _nodes[0].Position;
                var p = new Vector3(origin.X + edge.X * Spacing, origin.Y + edge.Y * Spacing, parent.Position.Z);
                _probes++;
                if (!_nav.Trace(parent.Position, p, out p) || !_visited.Add((edge.X, edge.Y, (int)MathF.Round(p.Z * 100))))
                {
                    continue;
                }

                var index = _nodes.Count;
                _nodes.Add(new(edge.X, edge.Y, p, parent.Cost + Vector3.Distance(parent.Position, p), edge.Parent));
                if (reached(p))
                {
                    var path = new List<Vector3>();
                    while (index > 0)
                    {
                        path.Add(_nodes[index].Position);
                        index = _nodes[index].Parent;
                    }

                    path.Reverse();
                    for (var i = 0; i < path.Count; i++)
                    {
                        if (i == path.Count - 1 || i == 0 || Vector3.Cross(path[i] - path[i - 1], path[i + 1] - path[i]).LengthSquared() > 0.000001f)
                        {
                            route.Enqueue(path[i]);
                        }
                    }

                    return NavigationResult.Arrived;
                }

                Enqueue(index);
            }

            return NavigationResult.Pending;
        }
    }
}
