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
        console.RegisterCommand(ReleaseCommand, $"{ReleaseCommand} <binding id>",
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

    private static void Release(string[] args)
    {
        if (AgentRuntime.IsRunning && long.TryParse(args.FirstOrDefault(), out long id)
            && AgentRuntime.Find(id) is { } binding && binding.Context.OwnerId == Owner)
        {
            binding.Dispose();
        }
    }

    public void OnContentLoaded() => AgentRuntime.UnbindOwner(Owner);

    public void Dispose()
    {
        AgentRuntime.UnbindOwner(Owner);
        console.DeregisterCommand(WalkCommand);
        console.DeregisterCommand(ReleaseCommand);
        harmony.UnpatchSelf();
        Warn = null;
    }
}
