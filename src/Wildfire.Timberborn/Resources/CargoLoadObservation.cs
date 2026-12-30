using Timberborn.Carrying;

namespace Wildfire.Timberborn.Resources;

// When no district store has room, GoodCarrierCapacityReserver empties
// native hands during post-load. Observe only the saved executor's load,
// regardless of which component deserializes first. A second load makes
// ownership ambiguous. Never infer the goods from the saved phase.
internal sealed class CargoLoadObservation : IDisposable
{
    private readonly GoodCarrier _hands;
    private CarriedGood _original;
    internal CarriedGood? Removed { get; private set; }

    internal CargoLoadObservation(GoodCarrier hands)
    {
        _hands = hands;
        _original = hands.CarriedGood;
        hands.CarriedGoodsChanged += Observe;
    }

    private void Observe(object sender, CarriedGoodsChangedEventArgs change)
    {
        if (_original.IsEmpty)
        {
            _original = change.CarriedGood;
            return;
        }
        if (change.CarriedGood.IsEmpty && Removed is null)
            Removed = _original;
        else
        {
            Removed = null;
            Dispose();
        }
    }

    public void Dispose() => _hands.CarriedGoodsChanged -= Observe;
}
