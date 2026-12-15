using AdvancedAIFramework.API;
using Barotrauma;
using Barotrauma.Plugins;
using HarmonyLib;
using Microsoft.Xna.Framework;
using System.Reflection;

namespace AAFExample;

public sealed class Plugin : IBarotraumaPlugin
{
    // BuildData.props sets the same title for the client and server assemblies.
    private static readonly string Owner = typeof(Plugin).Assembly.GetCustomAttribute<AssemblyTitleAttribute>()!.Title;
    private static readonly string WalkCommand = Owner.ToLowerInvariant() + "_walk";
    private static readonly string TeamCommand = Owner.ToLowerInvariant() + "_team";
    private static readonly string ReleaseCommand = Owner.ToLowerInvariant() + "_release";
    private readonly Harmony harmony = new(Owner);
    private IDebugConsole console = null!;
    internal static Action<string>? Warn;

    public void Init()
    {
        console = PluginServiceProvider.GetService<IDebugConsole>();
        Warn = message => console.AddWarning(message);
        harmony.PatchAll(typeof(Plugin).Assembly);

        //-:cnd:noEmit
        console.RegisterCommand(WalkCommand, $"{WalkCommand} <bot id> <signed distance>",
            CommandFlags.DoNotRelayToServer, args => Walk(args)
#if SERVER
            , onCommandExecutedByClient: (_, _, _) => { }
#endif
        );
        console.RegisterCommand(TeamCommand, $"{TeamCommand} <signed distance> <bot id> <bot id> ...",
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
        if (AgentRuntime.TryBind(Owner, bot, actor, new WalkPolicy(), new(), out var handle, out var error))
        {
            console.NewMessage($"Binding #{handle!.Id}. Use {ReleaseCommand} {handle.Id} to hand back control.");
        }
        else
        {
            console.AddWarning(error.ToString());
        }
    }

    private void Team(string[] args)
    {
        if (!AgentRuntime.IsRunning || args.Length < 3 || !int.TryParse(args[0], out int distance))
        {
            console.AddWarning($"Usage {TeamCommand} <signed distance> <bot id> <bot id> ...");
            return;
        }
        var crew = new List<AICharacter>();
        foreach (var argument in args.Skip(1))
        {
            if (!ushort.TryParse(argument, out var id) || Entity.FindEntityByID(id) is not AICharacter bot ||
                bot.AIController is not HumanAIController)
            {
                console.AddWarning($"Expected a crew bot ID, got {argument}.");
                return;
            }
            crew.Add(bot);
        }

        var station = new TeamTask("station", crew[0].WorldPosition + new Vector2(distance, 0));
        var master = new MasterAgent([station]);
        if (!AgentRuntime.TryCreateGroup(Owner, master, new TeamPolicy(), new(), out var group, out var error,
                master.Navigation))
        {
            console.AddWarning(error.ToString());
            return;
        }
        foreach (var bot in crew)
        {
            if (group.TryBind(bot, new CharacterAgent(bot), out _, out error)) continue;
            group.Dispose();
            console.AddWarning($"Cannot bind bot {bot.ID} ({error}). Team released.");
            return;
        }
        console.NewMessage($"Group #{group.Id}. Use {ReleaseCommand} {group.Id} to hand back control.");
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
        console.DeregisterCommand(TeamCommand);
        console.DeregisterCommand(ReleaseCommand);
        harmony.UnpatchSelf();
        Warn = null;
    }
}
