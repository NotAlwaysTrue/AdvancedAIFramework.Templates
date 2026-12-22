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
    ControlSnapshot control = new(actor, 1, default, 0, default, [], default, default);
    GroupMember<ControlSnapshot> first = new(new(1,1),1,control), second = new(new(2,1),1,control with { Movement = actor with { Tools = 0 } });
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
            assigned[0].Action.Movement.Goal?.AllowedDestruction != (tool && permission && expected == 1 ? NavigationDestruction.Door : 0)))
        throw new Exception($"Assignment mismatch tool={tool} permission={permission} complete={complete} basic={basic}");
    checks++;
}
await Check(false, true, false, false, null);
await Check(true, false, false, false, null);
await Check(true, true, false, false, 1);
await Check(true, true, true, false, 2);
await Check(false, false, true, true, 1);
void Assert(bool ok, string label)
{
    if (!ok) throw new Exception(label);
    checks++;
}
var book = new TeamReservations();
var master = new MasterAgent([new("S", default, QueryPath: false), new("T", default, QueryPath: false)],book);
master.OnAttached(new(1,"test",1));
var a = new GroupMemberKey(1,0);
var b = new GroupMemberKey(2,0);
var c = new GroupMemberKey(3,0);
var movement = new Snapshot(1, default, default, false, false, null, null, 0, "");
ControlSnapshot initial = new(movement,1,ControlOwner.Framework,0,default,[],default,default);
GroupSnapshot<TeamObservation,ControlSnapshot> Capture(long plan, ControlSnapshot first) =>
    new(new(1,1,plan,1,1,0,master.ResourceVersion,1), master.Observe(), [new(a,plan,first),new(b,plan,initial),new(c,plan,initial)]);
var input = Capture(1,initial);
var grant = await policy.DecideGroupAsync(input,default);
Assert(master.ValidatePlan(input,grant),"grant");
master.OnPlanCommitted(grant);
Assert(book.Owner("S")==a && book.Owner("T")==b,"both owners");
long retained = book.LeaseVersion("T");
var shot = CombatRequest.FireDirection(FireOrders.Next(), CombatAction.EngageOnce, new(1,0), 500, 2.5);
var individual = new ControlPolicy(new PathPolicy()) { Current = new("once", shot) };
var path = await individual.DecideAsync(initial, default);
Assert(path.Movement.Motion == Motion.FollowPath && path.Request == shot &&
    (await individual.DecideAsync(initial with { SimulationTime = 1 }, default)).Request == shot, "directed path once");
var onLadder = initial with { Movement = movement with { Climbing = true,
    Progress = new() { State = NavigationState.Climbing } } };
var moving = await new NavigatePolicy().DecideAsync(onLadder, default);
Assert(moving.Movement.Motion == Motion.Navigate && moving.Movement.Goal?.Position == movement.Goal,
    "live route uses the requested destination");
var combined = FireOrders.Apply(moving,onLadder,shot);
Assert(combined.Movement == moving.Movement && combined.Request == shot &&
    combined.Source == CombatSource.Policy, "ladder fire preserves navigation and goal");
Assert(FireOrders.Apply(moving,onLadder with { SimulationTime = 3 },shot) == moving,
    "expired ladder fire leaves navigation intact");
var contact = new CharacterRef(new(1,1,1), 8, 2);
var cover = new CombatRequest(FireOrders.Next(), CombatAction.Engage, contact, 3)
    { AllowedSensors = SensorKind.Thermal, AllowPenetration = true };
individual.Current = new("engage", cover);
Assert((await individual.DecideAsync(initial, default)).Request == null, "hidden enemy filtered");
var thermal = initial with { Contacts = [new(contact, SensorKind.Thermal, new(10,0), 1)] };
Assert((await individual.DecideAsync(thermal, default)).Request is { AllowPenetration: true }, "thermal contact authorized");
master.SetCombat(1, cover);
master.SetCombat(3, shot);
var combatFrame = Capture(2,thermal);
var firing = await policy.DecideGroupAsync(combatFrame,default);
Assert(master.ValidatePlan(combatFrame,firing) && firing.Actions[0].Action.Request is { AllowPenetration: true } &&
    firing.Actions[0].Action.Movement.ReservationVersion == book.LeaseVersion("S") &&
    firing.Actions[2].Action.Movement.Motion == Motion.Stop && firing.Actions[2].Action.Request == shot,
    "team navigation and stopped member keep fire orders");
master.SetOrder(3,ControlOrder.Keep);
Assert(!master.ValidatePlan(combatFrame,firing), "stale combat plan rejected");
master.SetOrder(1,ControlOrder.Return);
var arrived = initial with { Movement = movement with { Progress = new() { Arrived=true, Generation=1, GoalVersion=1, Station="S" } } };
var handoff = Capture(2,arrived);
var release = await policy.DecideGroupAsync(handoff,default);
Assert(release.Actions[0].Action.Order==ControlOrder.Return && release.Actions[0].ExclusiveResource==null &&
    release.Actions[2].ExclusiveResource==null && master.ValidatePlan(handoff, release),"return with no early steal");
var fake = release.Actions[0] with { Action = release.Actions[0].Action with { Epoch=0 } };
Assert(!master.ValidatePlan(handoff,release with { Actions=release.Actions.SetItem(0,fake) }),"stale command");
master.OnPlanCommitted(release);
Assert(book.Owner("S")==null && book.Owner("T")==b && book.LeaseVersion("T")==retained,"independent lease unchanged");
var returned = arrived with { Returned=true, Owner=ControlOwner.Vanilla, Epoch=2 };
var next = Capture(3,returned);
var transfer = await policy.DecideGroupAsync(next,default);
Assert(transfer.Actions[0].Action.Order==ControlOrder.Keep && transfer.Actions[2].ExclusiveResource=="S" &&
    master.ValidatePlan(next,transfer),"returned member excluded");
var wrong = transfer.Actions[1] with { Action = transfer.Actions[1].Action with
    { Movement = transfer.Actions[1].Action.Movement with { ReservationVersion=-1 } } };
try { master.OnPlanCommitted(transfer with { Actions=transfer.Actions.SetItem(1,wrong) }); throw new Exception("accepted forged lease"); }
catch (InvalidOperationException) { Assert(book.Owner("S")==null && book.Owner("T")==b,"failed commit leaves no new lease"); }
master.OnPlanCommitted(transfer);
Assert(book.Owner("S")==c && !book.TryReserve("S",a,out _),"exclusive ownership");
master.SetOrder(1,ControlOrder.Retake);
var retake = Capture(4,returned);
var resume = await policy.DecideGroupAsync(retake,default);
Assert(resume.Actions[0].Action.Order==ControlOrder.Retake && master.ValidatePlan(retake,resume),"retake");
master.OnPlanInvalidated(3,GroupInvalidation.Expired);
Assert(book.Owner("S")==null && book.Owner("T")==null,"expiry releases both");
var custom = new ControlPolicy(new CustomStop());
foreach (var selection in new ControlPolicy.Selection[] { new("once",shot),new("vanilla"),new("return"),new("retake") })
{
    custom.Current = selection;
    var command = await custom.DecideAsync(initial with { Returned=selection.Mode=="retake" },default);
    Assert(!command.Custom.HasValue,"custom operation must yield to "+selection.Mode);
}
custom.Current = new("off");
Assert((await custom.DecideAsync(initial,default)).Custom.HasValue,"custom operation preserved");
Console.WriteLine($"PASS template checks={checks}");

sealed class CustomStop : IPolicy<ControlSnapshot,ControlIntent>
{
    public ValueTask<ControlIntent> DecideAsync(ControlSnapshot s,CancellationToken token) =>
        new(new ControlIntent(new(s.Movement.Version,Motion.Stop,default),s.Epoch)
            { Custom=new CustomActionRequest(default,1,10) });
}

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
