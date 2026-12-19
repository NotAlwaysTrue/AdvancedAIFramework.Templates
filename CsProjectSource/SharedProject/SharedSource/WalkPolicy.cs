using AdvancedAIFramework.API;
using AdvancedAIFramework.Navigation;

namespace AAFExample;

public sealed class WalkPolicy : IPolicy<ControlSnapshot, ControlIntent>
{
    public ValueTask<ControlIntent> DecideAsync(ControlSnapshot input, CancellationToken token)
    {
        var value = input.Movement;
        var delta = value.Goal - value.Position;
        return ValueTask.FromResult(new ControlIntent(new(value.Version,
            Math.Abs(delta.X) < 12 ? Motion.Stop : Motion.Walk, new(Math.Sign(delta.X), 0)), input.Epoch));
    }
}

/// <summary>Follow the points supplied by CharacterAgent.SetPath without requesting live pathfinding.</summary>
public sealed class PathPolicy : IPolicy<ControlSnapshot, ControlIntent>
{
    public ValueTask<ControlIntent> DecideAsync(ControlSnapshot input, CancellationToken token) =>
        ValueTask.FromResult(new ControlIntent(new(input.Movement.Version, Motion.FollowPath, default), input.Epoch));
}
