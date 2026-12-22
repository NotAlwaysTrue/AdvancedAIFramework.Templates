using AdvancedAIFramework.API;
using AdvancedAIFramework.Navigation;

namespace AAFExample;

// Commands publish immutable input. The worker never dereferences a game character.
internal sealed class ControlPolicy(IPolicy<ControlSnapshot, ControlIntent> movement) : IPolicy<ControlSnapshot, ControlIntent>
{
    // Leave room for native equip cooldown, turning and a charged shot.
    internal const double ActionSeconds = FireOrders.ActionSeconds;
    internal sealed record Selection(string Mode, CombatRequest? Request = null);
    internal volatile Selection Current = new("off");

    public async ValueTask<ControlIntent> DecideAsync(ControlSnapshot s, CancellationToken token)
    {
        var input = Current;
        var stop = new Intent(s.Movement.Version, Motion.Stop, default);
        if (s.Returned && input.Mode != "retake") return new(stop, s.Epoch);
        var command = await movement.DecideAsync(s, token);
        var p = s.Movement.Progress;
        // A custom operation owns a complete Stop. Never combine it with a control or combat order.
        if (command.Custom.HasValue && (s.Returned || input.Mode == "vanilla" || input.Request.HasValue))
            command = new(stop, s.Epoch);
        if (s.Returned) return command with { Order = ControlOrder.Retake };
        if (input.Mode == "return" || input.Mode == "arrive" && p.Arrived)
            return new(stop, s.Epoch, ControlOrder.Return)
            {
                ReturnCondition = input.Mode == "arrive" ? new(p.Generation, p.GoalVersion) : null
            };
        if (input.Mode == "vanilla") return command with { Source = CombatSource.Vanilla };
        return input.Request is { } request
            ? FireOrders.Apply(command, s, FireOrders.Renew(request, s.SimulationTime)) : command;
    }
}
