using AdvancedAIFramework.API;
using Microsoft.Xna.Framework;
using PathFindingOverhaul;
using System.Collections.Immutable;

namespace AAFExample;

public readonly record struct TeamTask(string Id, Vector2 Position, int Priority = 0, int RequiredSkill = 0,
    bool QueryPath = true, bool RequirePathData = false);

public readonly record struct Station(TeamTask Task, GroupMemberKey? ReservedBy)
{
    public bool Eligible(GroupMember<Snapshot> member) =>
        member.Observation.Available && member.Observation.Skill >= Task.RequiredSkill &&
        (ReservedBy == null || ReservedBy == member.Key);
}

public readonly record struct PathCost(int InputIndex, NavQueryStatus Status, float? Cost);

public sealed record TeamObservation(ImmutableArray<Station> Stations)
{
    public long NavigationRound { get; init; }
    public long NavigationFrame { get; init; }
    public ImmutableDictionary<(GroupMemberKey Member, string Task), PathCost> Costs { get; init; }
        = ImmutableDictionary<(GroupMemberKey, string), PathCost>.Empty;

    public float? Cost(Station station, GroupMember<Snapshot> member)
    {
        if (!station.Eligible(member)) return null;
        if (!station.Task.QueryPath) return Vector2.Distance(member.Observation.Position, station.Task.Position);
        if (Costs.TryGetValue((member.Key, station.Task.Id), out var value) && value.Status == NavQueryStatus.Success
            && value.Cost is float cost && float.IsFinite(cost) && cost >= 0) return cost;
        return null;
    }
}

/// <summary>Assign one bot per station. The example uses straight-line movement in an open compartment.</summary>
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
            var body = chosen.Observation;
            var delta = station.Task.Position - body.Position;
            bool arrived = body.InWater ? delta.LengthSquared() <= 144 : Math.Abs(delta.X) <= 12;
            var motion = arrived ? Motion.Stop : body.InWater ? Motion.Swim : Motion.Walk;
            var direction = arrived ? Vector2.Zero : body.InWater ? Vector2.Normalize(delta) : new Vector2(Math.Sign(delta.X), 0);
            actions[winner] = new(chosen.Key, new Intent(body.Version, motion, direction), station.Task.Id);
        }
        return ValueTask.FromResult(new GroupPlan<Intent>(input.Frame, actions.MoveToImmutable()));
    }
}
