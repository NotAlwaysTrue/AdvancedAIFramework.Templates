using AdvancedAIFramework.Navigation;
using Barotrauma;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;
using System.Runtime.CompilerServices;

namespace AAF.Sonar;

public sealed class Plugin : CustomDataSource, ICustomActionProvider, IBarotraumaPlugin
{
    private sealed record Sample(CustomActionId Id,long Step,Vector2 Point);
    private readonly ConditionalWeakTable<AICharacter,Sample> scans = new();
    private IDisposable? data,action;
    public int ScanCount { get; private set; }

    public void Init()
    {
        data = Register(new("example.sonar","signals",1),this);
        action = CustomActions.Register(new("example.sonar","scan",1),this);
    }
    public void OnContentLoaded() { }
    public void Dispose() { action?.Dispose(); data?.Dispose(); scans.Clear(); }
    public bool Validate(in CustomActionRequest r) => r.Payload == "short" && r.ItemId == null && r.Target == null;
    public ICustomActionExecution Create(in CustomActionRequest r) => new Scan(this);

    private sealed class Scan(Plugin device) : ICustomActionExecution
    {
        private int charged;
        public CustomActionResult Tick(in CustomActionContext c)
        {
            if (!c.Actor.CanInteract) return new(CustomActionProgress.Failed,1);
            if (++charged < 3) return new(CustomActionProgress.Running);
            // Fake a beacon 100 display units to the right. Only Tick changes the device.
            device.ScanCount++;
            device.scans.AddOrUpdate(c.Actor,new(c.Id,c.SimulationStep,c.Actor.WorldPosition + new Vector2(100,0)));
            return new(CustomActionProgress.Succeeded);
        }
        public void Dispose() { }
    }

    public override CustomDataValue Read(in CustomDataContext c)
    {
        if (!scans.TryGetValue(c.Actor,out var sample) || sample.Id.Action.Scope != c.Scope ||
            sample.Id.Epoch != c.Epoch || c.SimulationStep - sample.Step is < 0 or > 120)
            return CustomDataValue.Unavailable;
        return CustomDataValue.Signals([CustomSignal.Position(sample.Point,10,.8f,sample.Step)]).WithOrigin(sample.Id);
    }
}
