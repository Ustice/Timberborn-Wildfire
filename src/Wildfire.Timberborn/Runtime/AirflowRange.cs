using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.BuildingRange;
using Timberborn.Common;
using Timberborn.Localization;
using Timberborn.RangedEffectBuildingUI;
using Timberborn.SelectionSystem;
using Timberborn.StatusSystem;
using UnityEngine;

namespace Wildfire.Timberborn.Runtime;

// Timberborn shows a preview warning and still lets the player build.
// A canal can drain or an obstruction can be removed after placement.
public abstract class AirflowRange : BaseComponent, IBuildingWithRange, IPreviewValidator
{
    private static readonly ReadOnlyHashSet<BaseComponent> None = new HashSet<BaseComponent>().AsReadOnlyHashSet();

    private readonly ILoc _loc;
    private readonly EntitySelectionService _selection;
    private readonly RangeTileMarkerService _markers;
    private readonly string _warningKey;
    private Vector3Int[]? _shown;
    private StatusToggle? _obstruction;

    protected AirflowRange(ILoc loc, EntitySelectionService selection, RangeTileMarkerService markers, string warningKey)
    {
        _loc = loc;
        _selection = selection;
        _markers = markers;
        _warningKey = warningKey;
    }

    public abstract string RangeName { get; }
    protected abstract IEnumerable<Vector3Int> Surfaces();

    // Placement compares nearby buildings. Selection should show only
    // the strip belonging to the selected arrow or operator.
    public IEnumerable<Vector3Int> GetBlocksInRange()
    {
        if (_selection.SelectedObject?.GetComponent<AirflowRange>() is { } selected &&
            selected != this && !GetComponent<BlockObject>().IsPreview)
            return Array.Empty<Vector3Int>();
        return Surfaces();
    }

    // Native markers can outlive the surfaces they mark. Use the same
    // quarter-second refresh as the outlet arrow and obstruction status.
    internal void UpdateSelection(bool blocked)
    {
        ShowObstruction(blocked);
        if (_selection.SelectedObject?.GetComponent<AirflowRange>() != this) return;
        var current = Surfaces();
        if (_shown != null && _shown.SequenceEqual(current)) return;
        _shown = current.ToArray();
        _markers.RecalculateArea(RangeName);
        _markers.DrawArea();
    }

    public IEnumerable<BaseComponent> GetObjectsInRange() => Array.Empty<BaseComponent>();

    // The visible outline alone misses air over canals and hidden levels.
    protected abstract bool HasCoverage();

    // Use the native range warning icon in the selected building's status
    // list. No alert or floating icon for intentionally blocked outlets.
    internal void ShowObstruction(bool blocked)
    {
        if (_obstruction is null)
        {
            if (!blocked) return;
            _obstruction = StatusToggle.CreateNormalStatus("NothingToDo", _loc.T(_warningKey));
            GetComponent<StatusSubject>().RegisterStatus(_obstruction);
        }
        _obstruction.Toggle(blocked);
    }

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
