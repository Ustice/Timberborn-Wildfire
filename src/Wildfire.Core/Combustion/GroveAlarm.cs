namespace Wildfire.Core
{
    // A watch covers one grove. Spread within an ongoing fire does not
    // authorize another bucket. A quiet observation separates incidents.
    public sealed class GroveAlarm
    {
        private bool active;

        public GroveAlarm(bool alreadyResponding = false) => active = alreadyResponding;

        // Stable tile order breaks ties when several pines start together.
        public int? Observe(GroveFuel grove)
        {
            for (int tile = 0; tile < grove.Extent.Count; tile++)
            {
                if (!(grove[tile]?.Rate > 0)) continue;
                if (active) return null;
                active = true;
                return tile;
            }
            active = false;
            return null;
        }
    }
}
