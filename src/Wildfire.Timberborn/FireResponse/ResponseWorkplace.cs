using Timberborn.Buildings;
using Timberborn.WorkSystem;

namespace Wildfire.Timberborn.FireResponse;

internal static class ResponseWorkplace
{
    // Enabled can remain true after pausing, including on the first tick
    // after a reload. A workplace without a pause control can still serve.
    internal static bool Available(Workplace workplace) =>
        workplace && workplace.Enabled && workplace.GetComponent<PausableBuilding>() is not { Paused: true };
}
