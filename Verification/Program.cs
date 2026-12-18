using AdvancedAIFramework.API;
using AdvancedAIFramework.Navigation;
using AAFExample;
using System.Collections.Immutable;

var policy = new TeamPolicy();
int checks = 0;
async Task Check(bool tool, bool permission, bool complete, bool basic, long? expected)
{
    var task = new TeamTask("repair", default, AllowedDestruction: permission ? NavigationDestruction.Door : 0);
    var station = new Station(task, null, 7, ImmutableHashSet<long>.Empty);
    var actor = new Snapshot(1, default, default, false, false, null, null, 0, "")
        { Tools = tool ? NavigationDestruction.Door : 0 };
    GroupMember<Snapshot> first = new(new(1,1),1,actor), second = new(new(2,1),1,actor with { Tools = 0 });
    var costs = new TeamObservation([station]);
    var work = new NavigationEstimate(Reachability.WorkPoint, 40, 2, 1, default, 40, true,
        NavigationDestruction.Door, NavigationStatus.Success);
    costs = costs with { Costs = costs.Costs
        .Add((first.Key, task.Id), new(0, new(NavigationStatus.Success,1,1,1,40), basic ? null : work))
        .Add((second.Key, task.Id), new(1, new(complete ? NavigationStatus.Success :
            NavigationStatus.Unreachable,1,1,1,2880))) };
    var plan = await policy.DecideGroupAsync(new(new(1,1,1,1,1,0,1,1),costs,[first,second]),default);
    var assigned = plan.Actions.Where(a => a.ExclusiveResource != null).ToArray();
    if (assigned.Length != (expected.HasValue ? 1 : 0) ||
        expected.HasValue && (assigned[0].Key.BindingId != expected ||
            assigned[0].Action.Goal?.AllowedDestruction != (tool && permission && expected == 1 ? NavigationDestruction.Door : 0)))
        throw new Exception($"Assignment mismatch tool={tool} permission={permission} complete={complete} basic={basic}");
    checks++;
}
await Check(false, true, false, false, null);
await Check(true, false, false, false, null);
await Check(true, true, false, false, 1);
await Check(true, true, true, false, 2);
await Check(false, false, true, true, 1);
Console.WriteLine($"PASS template checks={checks}");

static class RuntimeReferences
{
    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void Register()
    {
        System.Runtime.Loader.AssemblyLoadContext.Default.Resolving += (context,name) =>
        {
            string path = Path.Combine(AppContext.BaseDirectory,name.Name+".dll");
            return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
        };
    }
}
