using AdvancedAIFramework.API;
using AdvancedAIFramework.Navigation;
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
    private static readonly string PathCommand = Owner.ToLowerInvariant() + "_path";
    private static readonly string TeamCommand = Owner.ToLowerInvariant() + "_team";
    private static readonly string ReleaseCommand = Owner.ToLowerInvariant() + "_release";
    private readonly ConditionalWeakTable<IAgentGroupHandle, MasterAgent> teams = new();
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
        //+:cnd:noEmit
    }

    private void Walk(string[] args)
    {
        if (!AgentRuntime.IsRunning || args.Length != 2 || !ushort.TryParse(args[0], out var id)
            || !int.TryParse(args[1], out var distance) || Entity.FindEntityByID(id) is not AICharacter bot)
        {
            console.AddWarning("Expected a local bot ID and distance.");
            return;
        }

        var actor = new CharacterAgent(bot);
        actor.SetGoal(bot.WorldPosition + new Vector2(distance, 0));
        Bind(bot, actor, new WalkPolicy());
    }

    private static bool Coordinate(string text, out float value) =>
        float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && float.IsFinite(value);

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
        var actor = new CharacterAgent(bot);
        actor.SetPath(points);
        Bind(bot, actor, new PathPolicy());
    }

    private void Bind(AICharacter bot, CharacterAgent actor, IPolicy<Snapshot, Intent> policy)
    {
        if (AgentRuntime.TryBind(Owner, bot, actor, policy, new(), out var handle, out var error))
        {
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
                new() { MissingMemberPolicy = MissingMemberPolicy.Independent }, out var group, out var error,
                master.Navigation))
        {
            console.AddWarning(error.ToString());
            return;
        }
        foreach (var bot in crew)
        {
            var agent = new CharacterAgent(bot);
            if (item != null) agent.TrackItem(item);
            if (group.TryBind(bot, agent, out var member, out error))
            {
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
        console.DeregisterCommand(PathCommand);
        console.DeregisterCommand(TeamCommand);
        console.DeregisterCommand(ReleaseCommand);
        teams.Clear();
    }
}
