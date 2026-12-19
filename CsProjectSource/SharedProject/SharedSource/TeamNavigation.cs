using AdvancedAIFramework.API;
using AdvancedAIFramework.Navigation;
using System.Collections.Immutable;

namespace AAFExample;

/// <summary>Submit a value-only cost batch at capture time. AAF owns the service and its session.</summary>
public sealed class TeamNavigation : IGroupObservationEnricher<TeamObservation, ControlSnapshot>
{
    public long QueryCount { get; private set; }

    public async ValueTask<ObservationResult<TeamObservation>> EnrichAsync(
        GroupSnapshot<TeamObservation, ControlSnapshot> snapshot, int queryBudget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var requests = new List<NavigationRequest>();
        var keys = new List<(GroupMemberKey Member, Station Station)>();
        foreach (var station in snapshot.Global.Stations)
        {
            if (!station.Task.QueryPath) continue;
            foreach (var member in snapshot.Members)
            {
                if (!snapshot.Global.Eligible(station, member)) continue;
                if (requests.Count >= queryBudget)
                {
                    if (station.Task.RequirePathData || station.ReservedBy.HasValue)
                        return new(ObservationStatus.Skip, snapshot.Global)
                            { Reason = $"Query budget exhausted for #{member.Key.BindingId} {station.Task.Id}" };
                    break;
                }
                keys.Add((member.Key, station));
                requests.Add(new(member.Observation.Movement.Profile, member.Observation.Movement.Position, station.Task.Position)
                { AllowedDestruction = station.Task.AllowedDestruction & member.Observation.Movement.Tools });
            }
        }
        if (requests.Count == 0) return new(ObservationStatus.Ready, snapshot.Global);
        long version = NavigationServices.Version;
        var service = NavigationServices.Current;
        if (service == null)
            return new(ObservationStatus.Skip, snapshot.Global) { Reason = nameof(NavigationStatus.MissingService) };
        long round = service.RoundId, frame = service.Frame;
        QueryCount += requests.Count;
        NavigationEstimate[]? estimates = null;
        NavigationCost[] results;
        if (service is IRouteEstimationService estimator && service.Capabilities.HasFlag(NavigationCapabilities.Estimation))
        {
            estimates = await estimator.EstimateRoutesAsync(requests, new(), token).ConfigureAwait(false);
            results = Array.ConvertAll(estimates, e => new NavigationCost(e.Status, e.RoundId, frame,
                e.SnapshotFrame, e.Reachability == Reachability.Complete ? e.EstimatedTime : float.PositiveInfinity));
        }
        else
        {
            results = await service.CostsAsync(requests.ConvertAll(r => r with { AllowedDestruction = 0 }), token)
                .ConfigureAwait(false);
        }
        token.ThrowIfCancellationRequested();
        if (results.Length != keys.Count)
            return new(ObservationStatus.Failed, snapshot.Global) { Reason = "Cost batch size mismatch" };
        if (version != NavigationServices.Version || service != NavigationServices.Current || round != service.RoundId)
            return new(ObservationStatus.Cancelled, snapshot.Global) { Reason = "Navigation service or round changed" };

        var costs = ImmutableDictionary.CreateBuilder<(GroupMemberKey, string), PathCost>();
        for (int i = 0; i < results.Length; i++)
        {
            var (member, station) = keys[i];
            var result = results[i];
            var status = result.Status;
            if (status is NavigationStatus.Cancelled or NavigationStatus.RoundEnded)
                return new(ObservationStatus.Cancelled, snapshot.Global) { Reason = status.ToString() };
            if (status is NavigationStatus.Success or NavigationStatus.NoProjection or NavigationStatus.Unreachable)
            {
                if (frame <= 0 || result.RoundId != round || result.SubmitFrame != frame ||
                    result.SnapshotFrame < frame || result.SnapshotFrame > service.Frame)
                    return new(ObservationStatus.Cancelled, snapshot.Global) { Reason = "Cost snapshot mismatch" };
                if (status == NavigationStatus.Success && estimates?[i].Reachability != Reachability.WorkPoint &&
                    (!float.IsFinite(result.Cost) || result.Cost < 0))
                    status = NavigationStatus.InternalError;
            }

            // A skipped decision preserves the live lease only until the existing plan expires.
            if ((station.ReservedBy.HasValue || station.Task.RequirePathData) &&
                status is not (NavigationStatus.Success or NavigationStatus.NoProjection or NavigationStatus.Unreachable))
                return new(ObservationStatus.Skip, snapshot.Global)
                    { Reason = $"Cost #{member.BindingId} {station.Task.Id} {status}" };

            costs.Add((member, station.Task.Id), new(i, result with { Status = status }, estimates?[i]));
        }
        return new(ObservationStatus.Ready, snapshot.Global with
        {
            Costs = costs.ToImmutable(), ServiceVersion = version, ServiceRound = round
        });
    }
}
