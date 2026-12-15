using AdvancedAIFramework.API;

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
