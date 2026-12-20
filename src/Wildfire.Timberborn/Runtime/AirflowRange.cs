using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.BuildingRange;
using Timberborn.Common;
using Timberborn.Localization;
using UnityEngine;

namespace Wildfire.Timberborn.Runtime;

// Timberborn shows a preview warning and still lets the player build.
// A canal can drain or an obstruction can be removed after placement.
public abstract class AirflowRange : BaseComponent, IBuildingWithRange, IPreviewValidator
{
    private static readonly ReadOnlyHashSet<BaseComponent> None = new HashSet<BaseComponent>().AsReadOnlyHashSet();

    private readonly ILoc _loc;
    private readonly string _warningKey;

    protected AirflowRange(ILoc loc, string warningKey)
    {
        _loc = loc;
        _warningKey = warningKey;
    }

    public abstract string RangeName { get; }
    public abstract IEnumerable<Vector3Int> GetBlocksInRange();
    public IEnumerable<BaseComponent> GetObjectsInRange() => Array.Empty<BaseComponent>();

    // The visible outline alone misses air over canals and hidden levels.
    protected abstract bool HasCoverage();

    public bool IsValid(out string warningMessage)
    {
        bool covered = HasCoverage();
        warningMessage = covered ? string.Empty : _loc.T(_warningKey);
        return covered;
    }

    public ReadOnlyHashSet<BaseComponent> InvalidatedObjects(out string warningMessage)
    {
        warningMessage = string.Empty;
        return None;
    }
}
