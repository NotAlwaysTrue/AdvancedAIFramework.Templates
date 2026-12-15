using AdvancedAIFramework.API;
using PathFindingOverhaul;
using System.Collections.Immutable;

namespace AAFExample;

public readonly record struct StationLease(string StationId, GroupMemberKey Owner, long Version);

/// <summary>Share this simulation-thread book among teams competing for the same stations.</summary>
public sealed class TeamReservations
{
    private readonly Dictionary<string, StationLease> leases = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> revisions = new(StringComparer.Ordinal);
    public long Version { get; private set; }
    public GroupMemberKey? Owner(string id) => leases.TryGetValue(id, out var lease) ? lease.Owner : null;

    // Keep release revisions, including a reserve-and-release between two simulation callbacks.
    internal long VersionFor(ImmutableArray<TeamTask> tasks)
    {
        long latest = 0;
        foreach (var task in tasks) latest = Math.Max(latest, revisions.GetValueOrDefault(task.Id));
        return latest;
    }

    public bool TryReserve(string id, GroupMemberKey owner, out StationLease lease)
    {
        if (leases.TryGetValue(id, out lease)) return false;
        lease = new(id, owner, ++Version);
        leases.Add(id, lease);
        revisions[id] = Version;
        return true;
    }

    public bool Release(StationLease lease)
    {
        if (lease.StationId == null || !leases.TryGetValue(lease.StationId, out var current) || current != lease) return false;
        leases.Remove(lease.StationId);
        revisions[lease.StationId] = ++Version;
        return true;
    }
}

public sealed class MasterAgent : IGroupAgent<TeamObservation, Snapshot, Intent>
{
    private readonly ImmutableArray<TeamTask> tasks;
    private readonly bool needsNavigation;
    private readonly Dictionary<string, StationLease> held = new(StringComparer.Ordinal);
    public TeamReservations Reservations { get; }
    public TeamNavigation Navigation { get; }
    public long ResourceVersion => Reservations.VersionFor(tasks);
    public bool IsValid => !needsNavigation || Navigation.IsValid;
    public GroupPlan<Intent>? Plan { get; private set; }
    public TeamObservation? LastObservation { get; private set; }

    public MasterAgent(IEnumerable<TeamTask> tasks, TeamReservations? reservations = null,
        NavQueryOptions? queryOptions = null)
    {
        this.tasks = [.. tasks.OrderByDescending(t => t.Priority).ThenBy(t => t.Id, StringComparer.Ordinal)];
        needsNavigation = this.tasks.Any(t => t.QueryPath);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var task in this.tasks)
            if (string.IsNullOrWhiteSpace(task.Id) || !ids.Add(task.Id) || !float.IsFinite(task.Position.LengthSquared())
                || (task.RequirePathData && !task.QueryPath))
                throw new ArgumentException("Each station needs a unique ID, finite position and valid query settings.");
        Reservations = reservations ?? new();
        Navigation = new() { Options = queryOptions ?? new(NavQueryMode.LowLatency) };
    }

    public void OnAttached(GroupContext context)
    {
        if (needsNavigation) Navigation.Open();
    }

    public TeamObservation Observe() => new([.. tasks.Select(t => new Station(t, Reservations.Owner(t.Id)))]);

    public bool ValidatePlan(GroupSnapshot<TeamObservation, Snapshot> snapshot, GroupPlan<Intent> plan)
    {
        LastObservation = snapshot.Global;
        var members = snapshot.Members.ToDictionary(m => m.Key);
        var stations = snapshot.Global.Stations.ToDictionary(s => s.Task.Id, StringComparer.Ordinal);
        foreach (var action in plan.Actions)
        {
            if (!members.TryGetValue(action.Key, out var member) || action.Action.Version != member.Observation.Version)
                return false;
            if (action.ExclusiveResource is not { } id)
            {
                if (action.Action.Motion != Motion.Stop || action.Action.Interaction != Interaction.None) return false;
                continue;
            }
            if (!stations.TryGetValue(id, out var station) || station.ReservedBy != Reservations.Owner(id) ||
                snapshot.Global.Cost(station, member) == null) return false;
        }
        return true;
    }

    public void OnPlanCommitted(GroupPlan<Intent> plan)
    {
        var retained = new HashSet<string>(StringComparer.Ordinal);
        foreach (var action in plan.Actions)
        {
            if (action.ExclusiveResource is not { } id) continue;
            retained.Add(id);
            if (held.ContainsKey(id)) continue;
            if (Reservations.TryReserve(id, action.Key, out var lease)) held.Add(id, lease);
            else if (lease.Owner != action.Key) throw new InvalidOperationException($"Station {id} already occupied.");
        }
        foreach (var pair in held)
        {
            if (retained.Contains(pair.Key)) continue;
            Reservations.Release(pair.Value);
            held.Remove(pair.Key);
        }
        Plan = plan;
    }

    private void Release()
    {
        foreach (var lease in held.Values) Reservations.Release(lease);
        held.Clear();
        Plan = null;
    }

    public void OnPlanInvalidated(long decisionId, GroupInvalidation reason) => Release();

    public void OnDetached(AgentStopReason reason)
    {
        Release();
        Navigation.Dispose();
        LastObservation = null;
    }
}
