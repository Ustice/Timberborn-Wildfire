using Wildfire.Core;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Tests;

public sealed class DeltaDispatchOrderTests : ITimberbornFireDebugVisualSink, ITimberbornFireVisualEffectDispatchSink,
    ITimberbornFireAlertDispatchSink, ITimberbornFireGameplayConsequenceSink
{
    private readonly List<string> _calls = new();
    private readonly CellDelta[] _source = [Ignition(9), Ignition(2)];

    [Fact]
    public void SourceIsDecodedBeforeCallbacksAndEachPhaseKeepsInputOrder()
    {
        var result = Consumer().Consume(5, _source);
        Assert.Equal(["debug 9", "debug 2", "effects begin", "effect 9", "effect 2", "effects end",
            "gameplay 9", "gameplay 2", "alerts begin", "alert 9", "alert 2", "alerts end"], _calls);
        Assert.Equal(2, result.StartedBurningCount);
        Assert.Equal(2, result.VisualEffectEventCount);
        Assert.Equal(2, result.AlertCount);
        Assert.Equal(10, result.MaxHeat);
    }

    [Fact]
    public void EmptyStepsStillOpenAndCloseBothDispatches()
    {
        var result = Consumer().Consume(6, []);
        Assert.Equal(["effects begin", "effects end", "alerts begin", "alerts end"], _calls);
        Assert.Equal(0, result.MaxHeat);
        Assert.Equal(0, result.VisualEffectEventCount);
        Assert.Equal(0, result.AlertCount);
    }

    [Fact]
    public void FailedBeginPreservesEventCountsAndIndependentGameplay()
    {
        _reject = true;
        var result = Consumer().Consume(7, _source);
        Assert.Equal(["debug 9", "debug 2", "effects begin", "effects end", "gameplay 9", "gameplay 2",
            "alerts begin"], _calls);
        Assert.Equal(2, result.VisualEffectEventCount);
        Assert.Equal(1, result.VisualEffectFailureCount);
        Assert.Equal(2, result.AlertCount);
    }

    private bool _reject;

    private void Begin(string stage)
    {
        _calls.Add(stage);
        if (_reject) throw new InvalidOperationException("Failed begin");
    }

    private TimberbornFireDeltaConsumer Consumer() => new(NullTimberbornFireLogSink.Instance,
        new(debugVisualSink: this, visualEffectSink: this, gameplayConsequenceSink: this, alertSink: this));

    private static CellDelta Ignition(int cell) =>
        new(cell, PackedCell.Pack(1, 2, 0, 0, 0, 0), PackedCell.Pack(1, 10, 0, 0, 0, 1));

    void ITimberbornFireDebugVisualSink.UpdateDebugVisualState(TimberbornFireDebugVisualCellState state)
    {
        _source[1] = default;
        _calls.Add($"debug {state.CellIndex}");
    }

    void ITimberbornFireVisualEffectDispatchSink.BeginVisualEffectDispatch(uint tick) => Begin("effects begin");
    void ITimberbornFireVisualEffectSink.UpdateVisualEffect(TimberbornFireVisualEffectEvent effectEvent) => _calls.Add($"effect {effectEvent.CellIndex}");
    void ITimberbornFireVisualEffectDispatchSink.CompleteVisualEffectDispatch(uint tick) => _calls.Add("effects end");
    void ITimberbornFireGameplayConsequenceSink.ApplyConsequence(TimberbornFireGameplayConsequence consequence) => _calls.Add($"gameplay {consequence.CellIndex}");
    void ITimberbornFireAlertDispatchSink.BeginAlertDispatch(uint tick) => Begin("alerts begin");
    void ITimberbornFireAlertSink.PublishAlert(TimberbornFireAlertEvent alertEvent) => _calls.Add($"alert {alertEvent.CellIndex}");
    void ITimberbornFireAlertDispatchSink.CompleteAlertDispatch(uint tick) => _calls.Add("alerts end");
}
