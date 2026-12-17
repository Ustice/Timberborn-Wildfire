using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Consequences;

namespace Wildfire.Timberborn.Tests;

public sealed class StoredFlourTests
{
    [Theory]
    [InlineData(false, 7, 6, false)] // Bakery spark
    [InlineData(false, 1, 0, false)] // First spark on the last fuel band
    [InlineData(true, 3, 2, false)]
    [InlineData(true, 1, 0, true)]
    public void FlourBurnsButOnlyBurnoutTriggersTheNativeBlastAndPlume(bool burning, int before, int after, bool blast)
    {
        var effects = new Effects();
        var result = effects.Apply(Loss(burning, before, after), "WheatFlour");
        Assert.Equal(1, result.ExplosiveGoodCount);
        effects.AssertBlasts(blast ? 1 : 0, result);
    }

    [Theory]
    [InlineData("Fireworks", false)]
    [InlineData("Explosives", false)]
    [InlineData("Explosives", true)]
    public void MixedLossKeepsTheOrdinaryBlastAndNeverFiresTwice(string other, bool burnout)
    {
        var effects = new Effects();
        var result = effects.Apply(burnout ? Loss(true, 2, 0) : Loss(false, 7, 5), "WheatFlour", other);
        Assert.Equal(2, result.ExplosiveGoodCount);
        effects.AssertBlasts(1, result);
    }

    private static TimberbornStoredGoodBurnConsequence Loss(bool burning, int before, int after)
    {
        var delta = new CellDelta(1, PackedCell.Pack(before, 4, 3, 0, 1, burning ? 4 : 0),
            PackedCell.Pack(after, 5, 3, 0, 1, 4));
        return TimberbornStoredGoodBurnConsequence.FromDecision(42, TimberbornFireCellDeltaDecision.FromDelta(delta));
    }

    private sealed class Effects : ITimberbornNativeBlastRadiusApi, ITimberbornExplosiveInfrastructureHeatPulseSink,
        ITimberbornStoredGoodContaminationPulseSink
    {
        private int _blasts, _pulses;

        internal TimberbornStoredGoodHazardConsequenceResult Apply(TimberbornStoredGoodBurnConsequence loss, params string[] ids)
        {
            var sink = new TimberbornStoredGoodHazardConsequenceSink(new FireGrid(3, 3, 3),
                () => new(true, true, 1, 1, 1), this, this, this);
            var goods = ids.Select(id => new TimberbornStoredGoodStack(id, 1)).ToArray();
            var hazards = ids.Select(id => new TimberbornStoredGoodHazardStack(id, 1, 1, true, false)).ToArray();
            return sink.ApplyHazards(new("bakery", goods, true), loss, hazards);
        }

        public TimberbornNativeBlastRadiusResult TriggerBlastRadius(Vector3Int center, int radius) => new(++_blasts);
        public int EnqueueHeatPulse(TimberbornExplosiveInfrastructureTarget target, int pulseHeat, int pulseRadius) => ++_pulses;
        public int EnqueueContaminationPulse(TimberbornExplosiveInfrastructureTarget target, int pulseRadius) =>
            throw new InvalidOperationException("Unexpected contamination");

        internal void AssertBlasts(int expected, TimberbornStoredGoodHazardConsequenceResult result)
        {
            Assert.Equal(expected, result.ExplosiveBlastTriggeredCount);
            Assert.Equal(expected, _blasts);
            Assert.Equal(expected, _pulses);
        }
    }
}
