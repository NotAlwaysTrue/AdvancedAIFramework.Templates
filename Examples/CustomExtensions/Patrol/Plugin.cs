using AdvancedAIFramework.API;
using AdvancedAIFramework.Navigation;
using Barotrauma;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;

namespace AAF.Patrol;

public sealed class Plugin : IBarotraumaPlugin
{
    private const string Owner = "AAF.Patrol";
    private const string Command = "aaf_custom_patrol";
    private static readonly CustomDataKey Heat = new("example.suit","heat-percent",1);
    private static readonly CustomDataKey Life = new("example.scanner","life-signals",1);
    private static readonly CustomDataKey Signals = new("example.sonar","signals",1);
    private static readonly CustomActionKey Scan = new("example.sonar","scan",1);
    private IDebugConsole console = null!;

    public void Init()
    {
        console = PluginServiceProvider.GetService<IDebugConsole>();
        console.RegisterCommand(Command,Command+" <bot id> | stop",CommandFlags.DoNotRelayToServer,Start
#if SERVER
            , onCommandExecutedByClient: (_,_,_) => { }
#endif
        );
    }
    public void OnContentLoaded() { }
    public void Dispose() { console.DeregisterCommand(Command); AgentRuntime.UnbindOwner(Owner); }
    private void Start(string[] args)
    {
        if (!AgentRuntime.IsRunning) return;
        if (args is ["stop"]) { AgentRuntime.UnbindOwner(Owner); return; }
        if (args.Length != 1 || !ushort.TryParse(args[0],out var id) || Entity.FindEntityByID(id) is not AICharacter bot)
        { console.AddWarning("Expected a local bot ID or stop."); return; }
        var agent = new CharacterAgent(bot) { RequestedCustomData = [Heat,Life,Signals], AllowedCustomActions = [Scan] };
        if (!AgentRuntime.TryBind(Owner,bot,agent,new Patrol(bot.WorldPosition.X),new(),out _,out var error))
            console.AddWarning(error.ToString());
    }

    // One policy instance per binding. Each end of the patrol starts at most one scan.
    private sealed class Patrol(float home) : IPolicy<ControlSnapshot,ControlIntent>
    {
        private CustomActionRequest? pending;
        private CustomActionId id;
        private long sequence;
        private int direction = 1;
        private float? investigate;
        public ValueTask<ControlIntent> DecideAsync(ControlSnapshot s,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return ValueTask.FromResult(Decide(s));
        }

        private ControlIntent Decide(ControlSnapshot s)
        {
            var m = s.Movement;
            var stop = new ControlIntent(new(m.Version,Motion.Stop,default),s.Epoch);
            if (s.Returned || !m.Available || s.CustomData.TryGetNumber(Heat,out var heat) && heat is >= 90 and <= 100)
            { pending = null; return stop; }
            var action = s.CustomActions.FirstOrDefault(a => a.Key == Scan);
            if (pending is { } old)
            {
                if (s.LastCustomTerminal is { } end && end.Id == id)
                {
                    if (end.Status == CustomActionStatus.Succeeded)
                    {
                        if (s.CustomData.TryGetOrigin(Signals,out var origin) && origin == id &&
                            s.CustomData.TryGetSignals(Signals,out var hits))
                        {
                            foreach (var hit in hits)
                                if (hit.Kind == CustomSignalKind.Position && s.CustomData.CapturedStep-hit.ObservedStep <= 60)
                                { investigate = hit.Vector.X; break; }
                        }
                        else if (s.SimulationTime < old.ExpiresAt) return stop;
                    }
                }
                else if (id.Epoch == s.Epoch && action == old.Action && s.SimulationTime < old.ExpiresAt)
                    return stop with { Custom = old };
                pending = null;
            }
            float delta = (investigate ?? home+direction*120)-m.Position.X;
            if (Math.Abs(delta)>12)
                return new(new(m.Version,Motion.Walk,new Vector2(Math.Sign(delta),0)),s.Epoch);
            if (investigate.HasValue) { investigate = null; return stop; }
            direction = -direction;
            if (action == default || s.CustomData.GetStatus(Signals) is not (CustomDataStatus.Ready or CustomDataStatus.Unavailable))
                return stop;
            id = new(action,s.Epoch,++sequence);
            pending = new(action,sequence,s.SimulationTime+2,"short");
            return stop with { Custom = pending };
        }
    }
}
