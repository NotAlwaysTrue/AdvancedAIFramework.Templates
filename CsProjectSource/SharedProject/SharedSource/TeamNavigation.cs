using AdvancedAIFramework.API;
using PathFindingOverhaul;
using System.Collections.Immutable;

namespace AAFExample;

/// <summary>One PFO session per team. A batch is submitted from the simulation thread at capture time.</summary>
public sealed class TeamNavigation : IGroupObservationEnricher<TeamObservation, Snapshot>, IDisposable
{
    private readonly record struct QueryKey(GroupMemberKey Member, TeamTask Task, int Index);
    private static readonly NavQueryProfile Profile = new(NavQueryType.Humanoid)
    {
        Width = 40, Height = 150, GroundCenterHeight = 108, CanWalk = true, CanSwim = true, Species = "human"
    };
    private NavQuerySession? session;
    private long round;
    public NavQueryOptions Options { get; init; } = new(NavQueryMode.LowLatency);
    public bool IsValid => session != null && round == NavMeshQuery.CurrentRoundId;

    internal void Open()
    {
        session = NavMeshQuery.OpenSession();
        round = NavMeshQuery.CurrentRoundId;
    }

    public void Dispose()
    {
        session?.Dispose();
        session = null;
    }

    public async ValueTask<ObservationResult<TeamObservation>> EnrichAsync(
        GroupSnapshot<TeamObservation, Snapshot> snapshot, int queryBudget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var requests = new List<NavQueryRequest>();
        var keys = new List<QueryKey>();
        foreach (var station in snapshot.Global.Stations)
        {
            if (!station.Task.QueryPath) continue;
            foreach (var member in snapshot.Members)
            {
                if (!station.Eligible(member)) continue;
                if (requests.Count >= queryBudget)
                {
                    if (station.Task.RequirePathData)
                        return new(ObservationStatus.Skip, snapshot.Global)
                            { Reason = $"Query budget exhausted for #{member.Key.BindingId} {station.Task.Id}" };
                    break;
                }
                keys.Add(new(member.Key, station.Task, requests.Count));
                requests.Add(new(NavQueryKind.GetPathCost, Profile, member.Observation.Position, station.Task.Position));
            }
        }
        if (requests.Count == 0) return new(ObservationStatus.Ready, snapshot.Global);
        if (!IsValid) return new(ObservationStatus.Cancelled, snapshot.Global);
        long expected = round, frame = NavMeshQuery.CurrentFrame;
        var results = await NavMeshQuery.QueryBatchAsync(requests, Options, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (keys.Count != results.Length)
            return new(ObservationStatus.Failed, snapshot.Global) { Reason = "PFO result count mismatch" };

        // PFO returns a positional array. Never compact the result list before matching its input indices.
        var costs = ImmutableDictionary.CreateBuilder<(GroupMemberKey, string), PathCost>();
        foreach (var key in keys)
        {
            var result = results[key.Index];
            var status = result.Status;
            if (result.RoundId != expected || status is NavQueryStatus.Cancelled or NavQueryStatus.RoundEnded)
                return new(ObservationStatus.Cancelled, snapshot.Global) { Reason = "PFO cancelled or round changed" };
            bool hasSnapshot = status is NavQueryStatus.Success or NavQueryStatus.NoProjection or NavQueryStatus.Unreachable;
            if ((hasSnapshot && (frame <= 0 || result.SubmitFrame != frame || result.SnapshotFrame != frame)) ||
                (result.SubmitFrame != 0 && result.SubmitFrame != frame) ||
                (result.SnapshotFrame != 0 && result.SnapshotFrame != frame))
                return new(ObservationStatus.Cancelled, snapshot.Global) { Reason = "PFO frame mismatch" };

            if (status == NavQueryStatus.Success && (!float.IsFinite(result.Cost) || result.Cost < 0))
                status = NavQueryStatus.InternalError;
            if (key.Task.RequirePathData && status is not (NavQueryStatus.Success or NavQueryStatus.NoProjection or NavQueryStatus.Unreachable))
            {
                var outcome = status is NavQueryStatus.InvalidInput or NavQueryStatus.InternalError
                    ? ObservationStatus.Failed : ObservationStatus.Skip;
                return new(outcome, snapshot.Global) { Reason = $"PFO #{key.Member.BindingId} {key.Task.Id} {status}" };
            }
            costs.Add((key.Member, key.Task.Id), new(key.Index, status,
                status == NavQueryStatus.Success ? result.Cost : null));
        }
        return new(ObservationStatus.Ready, snapshot.Global with
        {
            NavigationRound = expected, NavigationFrame = frame, Costs = costs.ToImmutable()
        });
    }
}
