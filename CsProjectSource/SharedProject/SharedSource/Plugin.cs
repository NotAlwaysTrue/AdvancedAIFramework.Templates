using AdvancedAIFramework.API;
using AdvancedAIFramework.Navigation;
using CombatAction = AdvancedAIFramework.Navigation.CombatAction;
using Barotrauma;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace AAFExample;

public sealed class Plugin : IBarotraumaPlugin
{
    // BuildData.props sets the same title for the client and server assemblies.
    private static readonly string Owner = typeof(Plugin).Assembly.GetCustomAttribute<AssemblyTitleAttribute>()!.Title;
    private static readonly string WalkCommand = Owner.ToLowerInvariant() + "_walk";
    private static readonly string NavigateCommand = Owner.ToLowerInvariant() + "_navigate";
    private static readonly string PathCommand = Owner.ToLowerInvariant() + "_path";
    private static readonly string TeamCommand = Owner.ToLowerInvariant() + "_team";
    private static readonly string ReleaseCommand = Owner.ToLowerInvariant() + "_release";
    private readonly ConditionalWeakTable<IAgentGroupHandle, MasterAgent> teams = new();
    private static readonly string ControlCommand = Owner.ToLowerInvariant() + "_control";
    private static readonly string ControlStatus = Owner.ToLowerInvariant() + "_control_status";
    private sealed record Binding(CharacterAgent Agent, ControlPolicy? Policy, MasterAgent? Master);
    private readonly ConditionalWeakTable<IAgentHandle, Binding> bindings = new();
    private IDebugConsole console = null!;

    public void Init()
    {
        console = PluginServiceProvider.GetService<IDebugConsole>();

        //-:cnd:noEmit
        console.RegisterCommand(WalkCommand, $"{WalkCommand} <bot id> <signed distance>",
            CommandFlags.DoNotRelayToServer, args => Walk(args)
#if SERVER
            , onCommandExecutedByClient: (_, _, _) => { }
#endif
        );
        console.RegisterCommand(NavigateCommand, $"{NavigateCommand} <bot id> <worldX> <worldY>",
            CommandFlags.DoNotRelayToServer, args => Navigate(args)
#if SERVER
            , onCommandExecutedByClient: (_, _, _) => { }
#endif
        );
        console.RegisterCommand(PathCommand, $"{PathCommand} <bot id> <x> <y> ...",
            CommandFlags.DoNotRelayToServer, args => FollowPath(args)
#if SERVER
            , onCommandExecutedByClient: (_, _, _) => { }
#endif
        );
        console.RegisterCommand(TeamCommand, TeamUsage,
            CommandFlags.DoNotRelayToServer, args => Team(args)
#if SERVER
            , onCommandExecutedByClient: (_, _, _) => { }
#endif
        );
        console.RegisterCommand(ReleaseCommand, $"{ReleaseCommand} <binding or group id>",
            CommandFlags.DoNotRelayToServer, args => Release(args)
#if SERVER
            , onCommandExecutedByClient: (_, _, _) => { }
#endif
        );
        console.RegisterCommand(ControlCommand, $"{ControlCommand} <binding> off|vanilla|engage|once|return|arrive|retake [target | cover target | direction x y distance | point x y]",
            CommandFlags.DoNotRelayToServer, args => Control(args, false)
#if SERVER
            , onCommandExecutedByClient: (_, _, _) => { }
#endif
        );
        console.RegisterCommand(ControlStatus, $"{ControlStatus} <binding>",
            CommandFlags.DoNotRelayToServer, args => Control(args, true)
#if SERVER
            , onCommandExecutedByClient: (_, _, _) => { }
#endif
        );
        //+:cnd:noEmit
    }

    private void Control(string[] args, bool status)
    {
        if (!AgentRuntime.IsRunning || !long.TryParse(args.FirstOrDefault(), out long id) ||
            AgentRuntime.Find(id) is not { } handle || !bindings.TryGetValue(handle, out var entry))
        {
            console.AddWarning("Expected a live binding from this plugin.");
            return;
        }
        if (status)
        {
            var s = entry.Agent.Observe();
            var p = s.Movement.Progress;
            console.NewMessage($"#{id} owner={s.Owner} returned={s.Returned} epoch={s.Epoch} " +
                $"plan={handle.Context.ActivePlanId} station={p.Station} lease={p.ReservationVersion} " +
                $"generation={p.Generation} state={p.State} control={s.LastControl.Reason} " +
                $"combat={s.Combat} native={s.Movement.Combat} last={s.LastTerminal} input={entry.Agent.LastInput}");
            return;
        }
        if (args is [_, var mode])
        {
            if (entry.Master is { } master && mode is "arrive" or "retake" or "off")
            {
                master.SetOrder(id, mode == "arrive" ? ControlOrder.Return :
                    mode == "retake" ? ControlOrder.Retake : ControlOrder.Keep);
                return;
            }
            if (entry.Policy != null && mode is "vanilla" or "return" or "arrive" or "retake" or "off")
            {
                entry.Policy.Current = new(mode);
                return;
            }
        }
        if (args is [_, "engage" or "once", ..])
        {
            var action = args[1] == "once" ? CombatAction.EngageOnce : CombatAction.Engage;
            double until = handle.Context.SimulationTime + ControlPolicy.ActionSeconds;
            long seq = FireOrders.Next();
            CombatRequest request;
            if (args is [_, _, "direction", var dx, var dy, var length] &&
                Coordinate(dx, out float x) && Coordinate(dy, out float y) && (x != 0 || y != 0) &&
                Coordinate(length, out float distance) && distance is > 0 and <= 1000)
                request = CombatRequest.FireDirection(seq, action, new(x, y), distance, until);
            else if (args is [_, _, "point", var px, var py] &&
                Coordinate(px, out float wx) && Coordinate(py, out float wy))
                request = CombatRequest.FireAtPosition(seq, action, new(wx, wy), until);
            else if (args is [_, _, _] or [_, _, "cover", _] && ushort.TryParse(args[^1], out ushort targetId) &&
                Entity.FindEntityByID(targetId) is Character { Removed: false, IsDead: false } enemy)
            {
                bool cover = args.Length == 4;
                try
                {
                    request = new(seq, action, entry.Agent.TrackCharacter(enemy), until)
                    {
                        AllowPenetration = cover,
                        AllowedSensors = cover ? SensorKind.Visual | SensorKind.Thermal : SensorKind.Visual
                    };
                }
                catch (ArgumentException error) { console.AddWarning(error.Message); return; }
            }
            else { console.AddWarning("Expected target ID, cover ID, direction X Y distance or point X Y."); return; }
            if (entry.Master is { } team) team.SetCombat(id, request);
            else entry.Policy!.Current = new(args[1], request);
            return;
        }
        console.AddWarning("Use off, vanilla, return, arrive, retake, once or engage.");
    }

    private static CharacterAgent CreateAgent(AICharacter bot) => new(bot)
    {
        EnableLadderFire = true, EnablePolicyCombat = true, EnableVanillaCombat = true, EnableDirectedFire = true,
        EnableCoverFire = true, AllowedSensors = SensorKind.Visual | SensorKind.Thermal
    };

    private void Walk(string[] args)
    {
        if (!AgentRuntime.IsRunning || args.Length != 2 || !ushort.TryParse(args[0], out var id)
            || !int.TryParse(args[1], out var distance) || Entity.FindEntityByID(id) is not AICharacter bot)
        {
            console.AddWarning("Expected a local bot ID and distance.");
            return;
        }

        var actor = CreateAgent(bot);
        actor.SetGoal(bot.WorldPosition + new Vector2(distance, 0));
        Bind(bot, actor, new WalkPolicy());
    }

    private static bool Coordinate(string text, out float value) =>
        float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && float.IsFinite(value);

    private void Navigate(string[] args)
    {
        if (!AgentRuntime.IsRunning || args.Length != 3 || !ushort.TryParse(args[0], out var id) ||
            Entity.FindEntityByID(id) is not AICharacter bot || !Coordinate(args[1], out var x) ||
            !Coordinate(args[2], out var y) || !float.IsFinite(x*x + y*y))
        {
            console.AddWarning($"Usage {NavigateCommand} <bot id> <worldX> <worldY>");
            return;
        }
        var actor = CreateAgent(bot);
        actor.SetGoal(new(x,y));
        Bind(bot, actor, new NavigatePolicy());
    }

    private void FollowPath(string[] args)
    {
        if (!AgentRuntime.IsRunning || args.Length < 3 || args.Length % 2 != 1 ||
            !ushort.TryParse(args[0], out var id) || Entity.FindEntityByID(id) is not AICharacter bot)
        {
            console.AddWarning($"Usage {PathCommand} <bot id> <worldX> <worldY> ...");
            return;
        }
        var points = new Vector2[args.Length / 2];
        for (int i = 0; i < points.Length; i++)
        {
            if (!Coordinate(args[2 * i + 1], out float x) || !Coordinate(args[2 * i + 2], out float y) ||
                !float.IsFinite(x * x + y * y))
            {
                console.AddWarning("Expected finite pairs of world coordinates.");
                return;
            }
            points[i] = new Vector2(x, y);
        }
        var actor = CreateAgent(bot);
        actor.SetPath(points);
        Bind(bot, actor, new PathPolicy());
    }

    private void Bind(AICharacter bot, CharacterAgent actor, IPolicy<ControlSnapshot, ControlIntent> policy)
    {
        var control = new ControlPolicy(policy);
        if (AgentRuntime.TryBind(Owner, bot, actor, control, new() { ActionLifetime = TimeSpan.FromSeconds(ControlPolicy.ActionSeconds) }, out var handle, out var error))
        {
            bindings.Add(handle!, new(actor, control, null));
            console.NewMessage($"Binding #{handle!.Id}. Use {ReleaseCommand} {handle.Id} to hand back control.");
        }
        else
        {
            console.AddWarning(error.ToString());
        }
    }

    private static string TeamUsage => $"{TeamCommand} <signedDistance | point X Y | item itemId> <botId> <botId> ..." +
        $" or {TeamCommand} status <groupId>";

    private void Status(long id)
    {
        if (AgentRuntime.FindGroup(id) is not { } group || !teams.TryGetValue(group, out var master))
        {
            console.AddWarning($"Unknown {Owner} group #{id}.");
            return;
        }
        console.NewMessage($"Group #{id} {group.State} plan={group.Context.ActivePlanId} " +
            $"revision={master.ResourceVersion} last={group.Metrics.LastReason}");
        foreach (var member in group.Members)
        {
            if (master.Progress(member.Id) is not { } p) continue;
            console.NewMessage($"#{member.Id} {p.State} station={p.Station} lease={p.ReservationVersion} " +
                $"generation={p.Generation} request={p.Request} node={p.Node} object={p.ObjectId} passage={p.PassageId} " +
                $"query={p.QueryStatus} retries={p.Retries} arrived={p.Arrived} reason={p.Reason}");
        }
    }

    private void Team(string[] args)
    {
        if (!AgentRuntime.IsRunning) { console.AddWarning("Requires an active local round."); return; }
        int start;
        float distance = 0;
        Vector2? point = null;
        Item? item = null;
        if (args is ["status", var groupId] && long.TryParse(groupId, out long number))
        {
            Status(number);
            return;
        }
        if (args is ["point", var x, var y, _, _, ..] && Coordinate(x, out float px) &&
            Coordinate(y, out float py) && float.IsFinite(px * px + py * py))
        {
            start = 3;
            point = new Vector2(px, py);
        }
        else if (args is ["item", var itemId, _, _, ..] && ushort.TryParse(itemId, out ushort targetId) &&
            Entity.FindEntityByID(targetId) is Item { Removed: false } target)
        {
            start = 2;
            item = target;
            point = target.WorldPosition;
        }
        else if (args.Length >= 3 && Coordinate(args[0], out distance) && float.IsFinite(distance * distance))
            start = 1;
        else
        {
            console.AddWarning(TeamUsage);
            return;
        }
        if (NavigationServices.Current == null)
        {
            console.AddWarning("MissingService. AAF navigation is unavailable in this round.");
            return;
        }
        var crew = new List<AICharacter>();
        foreach (var argument in args.Skip(start))
        {
            if (!ushort.TryParse(argument, out var id) || Entity.FindEntityByID(id) is not AICharacter bot ||
                bot.AIController is not HumanAIController)
            {
                console.AddWarning($"Expected a crew bot ID, got {argument}.");
                return;
            }
            crew.Add(bot);
        }

        var station = new TeamTask("station", point ?? crew[0].WorldPosition + new Vector2(distance, 0), ItemId: item?.ID);
        var master = new MasterAgent([station], targetValid: () => item == null ||
            !item.Removed && ReferenceEquals(Entity.FindEntityByID(item.ID), item) &&
            Vector2.DistanceSquared(item.WorldPosition, station.Position) <= 1);
        if (!AgentRuntime.TryCreateGroup(Owner, master, new TeamPolicy(),
                new() { MissingMemberPolicy = MissingMemberPolicy.Independent, ActionLifetime = TimeSpan.FromSeconds(ControlPolicy.ActionSeconds) }, out var group, out var error,
                master.Navigation))
        {
            console.AddWarning(error.ToString());
            return;
        }
        foreach (var bot in crew)
        {
            var agent = CreateAgent(bot);
            if (item != null) agent.TrackItem(item);
            if (group.TryBind(bot, agent, out var member, out error))
            {
                bindings.Add(member, new(agent, null, master));
                master.Track(member.Id, () => agent.Progress);
                continue;
            }
            group.Dispose();
            console.AddWarning($"Cannot bind bot {bot.ID} ({error}). Team released.");
            return;
        }
        teams.Add(group, master);
        console.NewMessage($"Group #{group.Id}. Use {TeamCommand} status {group.Id} or {ReleaseCommand} {group.Id}.");
    }

    private static void Release(string[] args)
    {
        if (!AgentRuntime.IsRunning || !long.TryParse(args.FirstOrDefault(), out long id)) return;
        if (AgentRuntime.Find(id) is { } binding && binding.Context.OwnerId == Owner) binding.Dispose();
        else if (AgentRuntime.FindGroup(id) is { } group && group.Context.OwnerId == Owner) group.Dispose();
    }

    public void OnContentLoaded() => AgentRuntime.UnbindOwner(Owner);

    public void Dispose()
    {
        AgentRuntime.UnbindOwner(Owner);
        console.DeregisterCommand(WalkCommand);
        console.DeregisterCommand(NavigateCommand);
        console.DeregisterCommand(PathCommand);
        console.DeregisterCommand(TeamCommand);
        console.DeregisterCommand(ReleaseCommand);
        console.DeregisterCommand(ControlCommand);
        console.DeregisterCommand(ControlStatus);
        bindings.Clear();
        teams.Clear();
    }
}
