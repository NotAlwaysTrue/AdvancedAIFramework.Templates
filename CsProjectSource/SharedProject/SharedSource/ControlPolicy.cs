using AdvancedAIFramework.API;
using AdvancedAIFramework.Navigation;

namespace AAFExample;

// Commands publish immutable input. The worker never dereferences a game character.
internal sealed class ControlPolicy(IPolicy<ControlSnapshot, ControlIntent> movement) : IPolicy<ControlSnapshot, ControlIntent>
{
    // Leave room for native equip cooldown, turning and a charged shot.
    internal const double ActionSeconds = 2.5;
    internal sealed record Selection(string Mode, CharacterRef Target = default);
    internal volatile Selection Current = new("off");
    private long sequence;
    private Selection? issued;
    private CombatRequest? once;

    public async ValueTask<ControlIntent> DecideAsync(ControlSnapshot s, CancellationToken token)
    {
        var input = Current;
        var stop = new Intent(s.Movement.Version, Motion.Stop, default);
        if (s.Returned && input.Mode != "retake") return new(stop, s.Epoch);
        var command = await movement.DecideAsync(s, token);
        var p = s.Movement.Progress;
        if (s.Returned) return command with { Order = ControlOrder.Retake };
        if (input.Mode == "return" || input.Mode == "arrive" && p.Arrived)
            return new(stop, s.Epoch, ControlOrder.Return)
            {
                ReturnCondition = input.Mode == "arrive" ? new(p.Generation, p.GoalVersion) : null
            };
        if (input.Mode == "vanilla") return command with { Source = CombatSource.Vanilla };
        if (!s.Targets.Contains(input.Target)) return command;
        if (!ReferenceEquals(issued, input))
        {
            issued = input;
            once = null;
        }
        var request = input.Mode == "once"
            ? once ??= new(++sequence, CombatAction.EngageOnce, input.Target, s.SimulationTime + ActionSeconds)
            : new CombatRequest(++sequence, CombatAction.Engage, input.Target, s.SimulationTime + .2);
        return command with { Source = CombatSource.Policy, Request = request };
    }
}
