using AdvancedAIFramework.API;
using AdvancedAIFramework.Navigation;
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

    // A free station's next token is predictable from its last change, even across unrelated commits.
    internal long LeaseVersion(string id) =>
        leases.TryGetValue(id, out var lease) ? lease.Version : revisions.GetValueOrDefault(id) + 1;

    internal long VersionFor(ImmutableArray<TeamTask> tasks)
    {
        long latest = 0;
        foreach (var task in tasks) latest = Math.Max(latest, revisions.GetValueOrDefault(task.Id));
        return latest;
    }

    public bool TryReserve(string id, GroupMemberKey owner, out StationLease lease)
    {
        if (leases.TryGetValue(id, out lease)) return false;
        lease = new(id, owner, LeaseVersion(id));
        leases.Add(id, lease);
        revisions[id] = ++Version;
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

public sealed class MasterAgent : IGroupAgent<TeamObservation, ControlSnapshot, ControlIntent>, ILocalGroupRecovery
{
    private readonly ImmutableArray<TeamTask> tasks;
    private readonly Dictionary<string, StationLease> held = new(StringComparer.Ordinal);
    private readonly Dictionary<long, Func<NavigationProgress>> progress = new();
    private readonly Dictionary<(long Binding, string Station), double> cooldowns = new();
    private readonly Func<bool>? targetValid;
    private ImmutableDictionary<long, ControlOrder> orders = ImmutableDictionary<long, ControlOrder>.Empty;
    private ImmutableDictionary<long, CombatRequest> combat = ImmutableDictionary<long, CombatRequest>.Empty;
    private long combatVersion;

    internal void SetCombat(long bindingId, CombatRequest request)
    {
        orders = orders.Remove(bindingId);
        combat = combat.SetItem(bindingId, request);
        combatVersion++;
    }

    public void SetOrder(long bindingId, ControlOrder order)
    {
        orders = orders.SetItem(bindingId, order);
        combat = combat.Remove(bindingId);
        combatVersion++;
    }
    private GroupContext context = null!;
    private double retainedUntil;
    private long retainedRoster;
    public TeamReservations Reservations { get; }
    public TeamNavigation Navigation { get; } = new();
    public long ResourceVersion => Reservations.VersionFor(tasks);
    public bool IsValid
    {
        get
        {
            if (retainedUntil > 0 && (context.SimulationTime >= retainedUntil ||
                context.RosterVersion != retainedRoster || AgentRuntime.FindGroup(context.Id)?.State != AgentState.Running))
                ReleaseAll();
            return targetValid?.Invoke() ?? true;
        }
    }
    public GroupPlan<ControlIntent>? Plan { get; private set; }

    public MasterAgent(IEnumerable<TeamTask> tasks, TeamReservations? reservations = null,
        Func<bool>? targetValid = null)
    {
        this.tasks = [.. tasks.OrderByDescending(t => t.Priority).ThenBy(t => t.Id, StringComparer.Ordinal)];
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var task in this.tasks)
            if (string.IsNullOrWhiteSpace(task.Id) || !ids.Add(task.Id) || !float.IsFinite(task.Position.LengthSquared())
                || (task.RequirePathData && !task.QueryPath) || (task.ItemId.HasValue && targetValid == null))
                throw new ArgumentException("Each station needs a unique ID, finite position, valid query settings and live item check.");
        Reservations = reservations ?? new();
        this.targetValid = targetValid;
    }

    public void OnAttached(GroupContext value) => context = value;

    // Read live terminal progress before AAF revokes member actions, even between two observations.
    public void Track(long bindingId, Func<NavigationProgress> read) => progress.Add(bindingId, read);
    public NavigationProgress? Progress(long bindingId) => progress.GetValueOrDefault(bindingId)?.Invoke();

    public TeamObservation Observe()
    {
        foreach (var pair in cooldowns)
            if (pair.Value <= context.SimulationTime) cooldowns.Remove(pair.Key);
        foreach (var binding in progress.Keys)
            if (AgentRuntime.Find(binding) == null)
            {
                progress.Remove(binding);
                combat = combat.Remove(binding);
            }
        foreach (var (id, request) in combat)
            combat = combat.SetItem(id, FireOrders.Renew(request, context.SimulationTime));

        return new([.. tasks.Select(task => new Station(task, Reservations.Owner(task.Id),
            Reservations.LeaseVersion(task.Id), cooldowns.Keys.Where(k => k.Station == task.Id)
                .Select(k => k.Binding).ToImmutableHashSet()))]) { Orders = orders, Combat = combat, CombatVersion = combatVersion };
    }

    public bool ValidatePlan(GroupSnapshot<TeamObservation, ControlSnapshot> snapshot, GroupPlan<ControlIntent> plan)
    {
        if (snapshot.Global.CombatVersion != combatVersion || snapshot.Global.Orders != orders ||
            targetValid?.Invoke() == false || snapshot.Frame.ResourceVersion != ResourceVersion) return false;
        // Costs can become stale between collection and publication, even within one round.
        if (snapshot.Global.ServiceVersion is long versionAtQuery &&
            (versionAtQuery != NavigationServices.Version ||
             snapshot.Global.ServiceRound != NavigationServices.Current?.RoundId)) return false;
        var members = snapshot.Members.ToDictionary(m => m.Key);
        var stations = snapshot.Global.Stations.ToDictionary(s => s.Task.Id, StringComparer.Ordinal);
        foreach (var action in plan.Actions)
        {
            if (!members.TryGetValue(action.Key, out var member)) return false;
            var s = member.Observation;
            var order = snapshot.Global.Order(member);
            var progress = s.Movement.Progress;
            var expected = new ControlIntent(new(s.Movement.Version, Motion.Stop, default), s.Epoch, order)
            {
                ReturnCondition = order == ControlOrder.Return ? new(progress.Generation, progress.GoalVersion) : null
            };
            expected = snapshot.Global.WithCombat(member, expected);
            if (action.ExclusiveResource is not { } id)
            {
                if (action.Action != expected) return false;
                continue;
            }
            if (!stations.TryGetValue(id, out var station) || station.ReservedBy != Reservations.Owner(id) ||
                station.ReservationVersion != Reservations.LeaseVersion(id) ||
                action.Action != (expected with { Movement = station.Task.Navigate(s.Movement, station.ReservationVersion) }) ||
                snapshot.Global.Cost(station, member) is not float cost || !float.IsFinite(cost)) return false;
        }
        return true;
    }

    public void OnPlanCommitted(GroupPlan<ControlIntent> plan)
    {
        var retained = new HashSet<string>(StringComparer.Ordinal);
        foreach (var action in plan.Actions)
        {
            if (action.ExclusiveResource is not { } id) continue;
            var expected = new StationLease(id, action.Key, action.Action.Movement.ReservationVersion);
            if (!retained.Add(id) || Reservations.LeaseVersion(id) != expected.Version ||
                (held.TryGetValue(id, out var current)
                    ? current != expected || Reservations.Owner(id) != action.Key
                    : Reservations.Owner(id) != null))
                throw new InvalidOperationException($"Unexpected lease for {id}.");
        }
        var added = new List<StationLease>();
        try
        {
            foreach (var action in plan.Actions)
            {
                if (action.ExclusiveResource is not { } id || held.ContainsKey(id)) continue;
                if (!Reservations.TryReserve(id, action.Key, out var lease))
                    throw new InvalidOperationException($"Station {id} already occupied.");
                added.Add(lease);
                held.Add(id, lease);
            }
        }
        catch
        {
            foreach (var lease in added)
            {
                Reservations.Release(lease);
                held.Remove(lease.StationId);
            }
            throw;
        }
        retainedUntil = 0;
        foreach (var pair in held)
        {
            if (retained.Contains(pair.Key)) continue;
            Release(pair.Value);
            held.Remove(pair.Key);
        }
        Plan = plan;
    }

    private bool Failed(StationLease lease) =>
        Progress(lease.Owner.BindingId) is { State: NavigationState.Failed } failure &&
        failure.Station == lease.StationId && failure.ReservationVersion == lease.Version;

    private void Release(StationLease lease)
    {
        if (!Reservations.Release(lease)) return;
        if (Failed(lease))
            cooldowns[(lease.Owner.BindingId, lease.StationId)] = context.SimulationTime + 5;
    }

    private void ReleaseAll()
    {
        retainedUntil = 0;
        foreach (var lease in held.Values) Release(lease);
        held.Clear();
        Plan = null;
    }

    public void OnActionsRevoked(long decisionId,ImmutableArray<GroupMemberKey> affected,GroupInvalidation reason)
    {
        if (Plan is not { } plan || plan.Frame.GroupDecisionId != decisionId) return;
        foreach (var lease in held.Values.Where(v => affected.Contains(v.Owner)).ToArray())
        {
            Release(lease);
            held.Remove(lease.StationId);
        }
        Plan = plan with { Actions = [..plan.Actions.Where(a => !affected.Contains(a.Key))] };
    }

    public void OnPlanInvalidated(long decisionId, GroupInvalidation reason)
    {
        // AAF revokes every input on a member failure. Keep unrelated leases for the
        // replacement decision, bounded by the original deadline and roster.
        if (reason == GroupInvalidation.ExecutionFailed && Plan is { } plan &&
            plan.ExpiresAt > context.SimulationTime && held.Values.Any(Failed))
        {
            foreach (var pair in held)
            {
                if (!Failed(pair.Value)) continue;
                Release(pair.Value);
                held.Remove(pair.Key);
            }
            retainedUntil = held.Count == 0 ? 0 : plan.ExpiresAt;
            retainedRoster = context.RosterVersion;
            Plan = null;
            return;
        }
        ReleaseAll();
    }

    public void OnDetached(AgentStopReason reason)
    {
        ReleaseAll();
        progress.Clear();
        cooldowns.Clear();
    }
}
