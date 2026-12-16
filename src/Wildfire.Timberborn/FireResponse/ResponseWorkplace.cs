using Timberborn.Buildings;
using Timberborn.GameDistricts;
using Timberborn.WorkSystem;

namespace Wildfire.Timberborn.FireResponse;

internal static class ResponseWorkplace
{
    // A road at the entrance may itself be cut off from the district.
    // Use actual membership for player feedback, never the placement preview.
    internal static bool HasDistrict(Workplace workplace) =>
        workplace.GetComponent<DistrictBuilding>()?.District != null;

    // Enabled can remain true after pausing, including on the first tick
    // after a reload. A workplace without a pause control can still serve.
    internal static bool Available(Workplace workplace) =>
        workplace && workplace.Enabled && workplace.GetComponent<PausableBuilding>() is not { Paused: true };
}
