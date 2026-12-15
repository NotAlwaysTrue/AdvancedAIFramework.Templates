using AdvancedAIFramework.API;
using AdvancedAIFramework.Navigation;
using Microsoft.Xna.Framework;
using System.Collections.Immutable;

namespace AAFExample;

public readonly record struct TeamTask(string Id, Vector2 Position, int Priority = 0, int RequiredSkill = 0,
    bool QueryPath = true, bool RequirePathData = false, ushort? ItemId = null, long GoalVersion = 1)
{
    public NavigationGoal Goal => new(Position, GoalVersion, ItemId);

    internal Intent Navigate(int version, long lease) => new(version, Motion.Navigate, default)
    {
        Station = Id, ReservationVersion = lease, Goal = Goal, AllowReplan = true
    };
}

public readonly record struct Station(TeamTask Task, GroupMemberKey? ReservedBy, long ReservationVersion,
    ImmutableHashSet<long> CoolingDown)
{
    public bool Eligible(GroupMember<Snapshot> member) =>
        member.Observation.Available && member.Observation.Skill >= Task.RequiredSkill &&
        (ReservedBy == null || ReservedBy == member.Key) && !CoolingDown.Contains(member.Key.BindingId);
}

public readonly record struct PathCost(int InputIndex, NavigationCost Result);

public sealed record TeamObservation(ImmutableArray<Station> Stations)
{
    internal long? ServiceVersion { get; init; }
    internal long ServiceRound { get; init; }
    public ImmutableDictionary<(GroupMemberKey Member, string Task), PathCost> Costs { get; init; }
        = ImmutableDictionary<(GroupMemberKey, string), PathCost>.Empty;

    public bool Eligible(Station station, GroupMember<Snapshot> member) =>
        station.Eligible(member) && !Stations.Any(s => s.ReservedBy == member.Key && s.Task.Id != station.Task.Id);

    public float? Cost(Station station, GroupMember<Snapshot> member)
    {
        if (!Eligible(station, member)) return null;
        if (!station.Task.QueryPath) return Vector2.Distance(member.Observation.Position, station.Task.Position);
        if (!Costs.TryGetValue((member.Key, station.Task.Id), out var value)) return null;
        if (value.Result is { Status: NavigationStatus.Success, Cost: var cost } &&
            float.IsFinite(cost) && cost >= 0) return cost;

        // Water, ladders and moving hatches can briefly invalidate a fresh start projection.
        // The existing full route still owns its interactions and bounded progress checks.
        var p = member.Observation.Progress;
        bool swimming = member.Observation.InWater && p is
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
public sealed class TeamPolicy : IGroupPolicy<TeamObservation, Snapshot, Intent>
{
    public ValueTask<GroupPlan<Intent>> DecideGroupAsync(GroupSnapshot<TeamObservation, Snapshot> input,
        CancellationToken token)
    {
        var actions = ImmutableArray.CreateBuilder<GroupAction<Intent>>(input.Members.Length);
        foreach (var member in input.Members)
            actions.Add(new(member.Key, new Intent(member.Observation.Version, Motion.Stop, default)));

        foreach (var station in input.Global.Stations.OrderByDescending(s => s.Task.Priority)
                     .ThenBy(s => s.Task.Id, StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            int winner = -1;
            float best = float.PositiveInfinity;
            for (int i = 0; i < input.Members.Length; i++)
            {
                var member = input.Members[i];
                if (actions[i].ExclusiveResource != null || input.Global.Cost(station, member) is not float cost
                    || !float.IsFinite(cost)) continue;
                if (cost < best || (cost == best && member.Key.BindingId < input.Members[winner].Key.BindingId))
                {
                    best = cost;
                    winner = i;
                }
            }
            if (winner < 0) continue;
            var chosen = input.Members[winner];
            var action = station.Task.Navigate(chosen.Observation.Version, station.ReservationVersion);
            actions[winner] = new(chosen.Key, action, station.Task.Id);
        }
        return ValueTask.FromResult(new GroupPlan<Intent>(input.Frame, actions.MoveToImmutable()));
    }
}
