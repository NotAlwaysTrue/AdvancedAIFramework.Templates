using AdvancedAIFramework.API;
using AdvancedAIFramework.Navigation;

namespace AAFExample;

public sealed class WalkPolicy : IPolicy<Snapshot, Intent>
{
    public ValueTask<Intent> DecideAsync(Snapshot value, CancellationToken token)
    {
        var delta = value.Goal - value.Position;
        return ValueTask.FromResult(new Intent(value.Version,
            Math.Abs(delta.X) < 12 ? Motion.Stop : Motion.Walk, new(Math.Sign(delta.X), 0)));
    }
}

/// <summary>Follow the points supplied by CharacterAgent.SetPath without requesting live pathfinding.</summary>
public sealed class PathPolicy : IPolicy<Snapshot, Intent>
{
    public ValueTask<Intent> DecideAsync(Snapshot value, CancellationToken token) =>
        ValueTask.FromResult(new Intent(value.Version, Motion.FollowPath, default));
}
