using AdvancedAIFramework.Navigation;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;

namespace AAF.Sensors;

// Synthetic readings. Substitute equipment state and actual samples in a device mod.
public sealed class Plugin : IBarotraumaPlugin
{
    private IDisposable? heat,life;
    public void Init()
    {
        heat = CustomDataSource.Register(new("example.suit","heat-percent",1),new Heat());
        life = CustomDataSource.Register(new("example.scanner","life-signals",1),new Life());
    }

    public void OnContentLoaded() { }
    public void Dispose() { life?.Dispose(); heat?.Dispose(); }

    private sealed class Heat : CustomDataSource
    {
        public override CustomDataValue Read(in CustomDataContext c) =>
            CustomDataValue.Number((c.SimulationTime * 10) % 100);
    }

    private sealed class Life : CustomDataSource
    {
        public override CustomDataValue Read(in CustomDataContext c) =>
            CustomDataValue.Signals([CustomSignal.Bearing(Vector2.UnitX,.5f,c.SimulationStep)]);
    }
}
