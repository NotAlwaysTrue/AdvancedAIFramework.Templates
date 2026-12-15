using AdvancedAIFramework.Navigation;
using Barotrauma;
using Barotrauma.Plugins;
using System.Collections.Immutable;

namespace AAF.InterpreterExample;

public sealed class Plugin : IBarotraumaPlugin
{
    private static IDisposable? registration;
    public static bool Registered => registration != null;
    public static int Attempts { get; private set; }
    public static int Hits { get; private set; }
    public static int OriginalNodeCount { get; private set; }
    public static int LastNodeCount { get; private set; }

    public void Init() => registration ??=
        RouteInterpreters.Register<IReadOnlyList<WayPoint>>(new ShortSteps(), priority: 10);

    public void OnContentLoaded() { }
    public static void Unregister() => Interlocked.Exchange(ref registration, null)?.Dispose();
    public void Dispose() => Unregister();

    private sealed class ShortSteps : IRouteInterpreter<IReadOnlyList<WayPoint>>
    {
        public bool TryInterpret(NavigationRequest request, IReadOnlyList<WayPoint> path,
            out ImmutableArray<RouteNode> nodes)
        {
            Attempts++;
            nodes = [];
            // Calling the default directly avoids invoking the extension chain recursively.
            if (!RouteInterpreters.TryInterpretDefault(request, path, out var route) ||
                route.Length < 2 || route.Any(n => n.Action != RouteAction.Walk || n.Interaction.HasValue ||
                    n.SubmarineId != route[0].SubmarineId || Math.Abs(n.Position.Y - route[0].Position.Y) > 12))
                return false;

            // Split long, level walking segments without bypassing any original waypoint.
            var result = ImmutableArray.CreateBuilder<RouteNode>();
            result.Add(route[0]);
            for (int i = 1; i < route.Length; i++)
            {
                var previous = route[i - 1];
                var next = route[i];
                if (Math.Abs(next.Position.X - previous.Position.X) > 128)
                {
                    result.Add(next with
                    {
                        Position = (previous.Position + next.Position) * .5f,
                        FaceId = 0, HullId = previous.HullId == next.HullId ? next.HullId : null,
                        Cost = previous.Cost + (next.Cost - previous.Cost) * .5f
                    });
                }
                result.Add(next);
            }
            if (result.Count == route.Length) return false;

            nodes = result.ToImmutable();
            OriginalNodeCount = route.Length;
            LastNodeCount = nodes.Length;
            Hits++;
            return true;
        }
    }
}
