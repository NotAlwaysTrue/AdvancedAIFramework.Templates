using AdvancedAIFramework.API;
using AdvancedAIFramework.Navigation;
using Microsoft.Xna.Framework;
using System.Collections.Immutable;

namespace AAFExample;

public readonly record struct TeamTask(string Id, Vector2 Position, int Priority = 0, int RequiredSkill = 0,
    bool QueryPath = true, bool RequirePathData = false, ushort? ItemId = null, long GoalVersion = 1,
    NavigationDestruction AllowedDestruction = NavigationDestruction.None)
{
    public NavigationGoal Goal => new(Position, GoalVersion, ItemId);

    internal Intent Navigate(Snapshot member, long lease) => new(member.Version, Motion.Navigate, default)
    {
        Station = Id, ReservationVersion = lease, Goal = Goal with { AllowedDestruction = AllowedDestruction & member.Tools }, AllowReplan = true
    };
}

public readonly record struct Station(TeamTask Task, GroupMemberKey? ReservedBy, long ReservationVersion,
    ImmutableHashSet<long> CoolingDown)
{
    public bool Eligible(GroupMember<ControlSnapshot> member) =>
        member.Observation.Movement.Available && member.Observation.Movement.Skill >= Task.RequiredSkill &&
        (ReservedBy == null || ReservedBy == member.Key) && !CoolingDown.Contains(member.Key.BindingId);
}

public readonly record struct PathCost(int InputIndex, NavigationCost Result, NavigationEstimate? Estimate = null);

public sealed record TeamObservation(ImmutableArray<Station> Stations)
{
    public ImmutableDictionary<long, ControlOrder> Orders { get; init; } = ImmutableDictionary<long, ControlOrder>.Empty;

    internal ControlOrder Order(GroupMember<ControlSnapshot> member)
    {
        var order = Orders.GetValueOrDefault(member.Key.BindingId);
        bool returned = member.Observation.Returned;
        return order == ControlOrder.Return && !returned && member.Observation.Movement.Progress.Arrived ||
               order == ControlOrder.Retake && returned ? order : ControlOrder.Keep;
    }

    internal long? ServiceVersion { get; init; }
    internal long ServiceRound { get; init; }
    public ImmutableDictionary<(GroupMemberKey Member, string Task), PathCost> Costs { get; init; }
        = ImmutableDictionary<(GroupMemberKey, string), PathCost>.Empty;

    public bool Eligible(Station station, GroupMember<ControlSnapshot> member) =>
        Order(member) != ControlOrder.Return && (!member.Observation.Returned || Order(member) == ControlOrder.Retake) &&
        station.Eligible(member) && !Stations.Any(s => s.ReservedBy == member.Key && s.Task.Id != station.Task.Id);

    public float? Cost(Station station, GroupMember<ControlSnapshot> member)
    {
        if (!Eligible(station, member)) return null;
        if (!station.Task.QueryPath) return Vector2.Distance(member.Observation.Movement.Position, station.Task.Position);
        if (!Costs.TryGetValue((member.Key, station.Task.Id), out var value)) return null;
        if (value.Estimate is { } estimate)
        {
            // Prefer a complete route to any authorized first operation, even a very cheap one.
            if (estimate is { Reachability: Reachability.WorkPoint, Status: NavigationStatus.Success,
                RemainingUnknown: true, WorkPointCost: float work } && float.IsFinite(work) && work >= 0 &&
                estimate.RequiredCapability != 0 && (estimate.RequiredCapability & station.Task.AllowedDestruction &
                    member.Observation.Movement.Tools) == estimate.RequiredCapability)
                return work;
            if (estimate.Reachability is Reachability.Unknown or Reachability.WorkPoint) return null;
        }
        if (value.Result is { Status: NavigationStatus.Success, Cost: var cost } &&
            float.IsFinite(cost) && cost >= 0) return cost;

        // Water, ladders and moving hatches can briefly invalidate a fresh start projection.
        // The existing full route still owns its interactions and bounded progress checks.
        var p = member.Observation.Movement.Progress;
        bool swimming = member.Observation.Movement.InWater && p is
            { State: NavigationState.Following, Generation: > 0, Request: > 0, PlanId: not null, Arrived: false };
        if (station.ReservedBy == member.Key && p.Station == station.Task.Id &&
            p.ReservationVersion == station.ReservationVersion && p.GoalVersion == station.Task.GoalVersion &&
            p.QueryStatus == NavigationStatus.Success &&
            (swimming || p.State is NavigationState.Operating or NavigationState.Climbing or NavigationState.Leaving) &&
            value.Result.Status is NavigationStatus.NoProjection or NavigationStatus.Unreachable) return 0;
        return null;
    }
}

/// <summary>Assign at most one station per member. Only the character executor decides arrival.</summary>
public sealed class TeamPolicy : IGroupPolicy<TeamObservation, ControlSnapshot, ControlIntent>
{
    public ValueTask<GroupPlan<ControlIntent>> DecideGroupAsync(GroupSnapshot<TeamObservation, ControlSnapshot> input,
        CancellationToken token)
    {
        var actions = ImmutableArray.CreateBuilder<GroupAction<ControlIntent>>(input.Members.Length);
        foreach (var member in input.Members)
        {
            var s = member.Observation;
            var order = input.Global.Order(member);
            var progress = s.Movement.Progress;
            actions.Add(new(member.Key, new(new(s.Movement.Version, Motion.Stop, default), s.Epoch, order)
            {
                ReturnCondition = order == ControlOrder.Return ? new(progress.Generation, progress.GoalVersion) : null
            }));
        }

        foreach (var station in input.Global.Stations.OrderByDescending(s => s.Task.Priority)
                     .ThenBy(s => s.Task.Id, StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            int winner = -1;
            float best = float.PositiveInfinity;
            bool bestPartial = true;
            for (int i = 0; i < input.Members.Length; i++)
            {
                var member = input.Members[i];
                if (actions[i].ExclusiveResource != null || input.Global.Cost(station, member) is not float cost
                    || !float.IsFinite(cost)) continue;
                bool partial = input.Global.Costs.GetValueOrDefault((member.Key, station.Task.Id)).Estimate?.Reachability
                    == Reachability.WorkPoint;
                if (winner < 0 || bestPartial && !partial || partial == bestPartial &&
                    (cost < best || cost == best && member.Key.BindingId < input.Members[winner].Key.BindingId))
                {
                    best = cost;
                    bestPartial = partial;
                    winner = i;
                }
            }
            if (winner < 0) continue;
            var chosen = input.Members[winner];
            var action = station.Task.Navigate(chosen.Observation.Movement, station.ReservationVersion);
            actions[winner] = new(chosen.Key, new(action, chosen.Observation.Epoch, input.Global.Order(chosen)), station.Task.Id);
        }
        return ValueTask.FromResult(new GroupPlan<ControlIntent>(input.Frame, actions.MoveToImmutable()));
    }
}
