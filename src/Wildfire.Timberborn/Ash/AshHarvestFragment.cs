using Timberborn.Gathering;
using Timberborn.TemplateSystem;
using Wildfire.Timberborn.Runtime;
using Timberborn.BaseComponentSystem;
using Timberborn.EntityPanelSystem;
using Timberborn.Localization;
using UnityEngine.UIElements;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Ash;

/// <summary>Show harvest progress on workers and the separate ash inventory on gatherer flags.</summary>
public sealed class AshHarvestFragment : IEntityPanelFragment
{
    private readonly ILoc _loc;
    private readonly NativeResourceCoordinator _resources;
    private Label _status = null!;
    private AshHarvestExecutor? _executor;
    private FertileAshOutput? _output;
    private GatherablePrioritizer? _priority;
    private int _shown = -1;
    public AshHarvestFragment(ILoc loc, NativeResourceCoordinator resources) { _loc = loc; _resources = resources; }
    public VisualElement InitializeFragment()
    {
        _status = new Label { name = "WildfireAshHarvest" };
        _status.style.whiteSpace = WhiteSpace.Normal;
        _status.style.paddingLeft = 8; _status.style.paddingRight = 8;
        ClearFragment(); return _status;
    }
    public void ShowFragment(BaseComponent entity)
    {
        _executor = entity.GetComponent<AshHarvestExecutor>();
        _output = entity.GetComponent<FertileAshOutput>();
        _priority = _output ? entity.GetComponent<GatherablePrioritizer>() : null;
        _shown = -1;
        UpdateFragment();
    }

    public void ClearFragment()
    {
        _executor = null;
        _output = null;
        _priority = null;
        _status.style.display = DisplayStyle.None;
    }

    public void UpdateFragment()
    {
        if (_output && _output!.Inventory is { Enabled: true } inventory)
        {
            int stock = inventory.AmountInStock("FertileAsh");
            bool selected = _priority && _priority!.PrioritizedGatherable?.GetSpec<TemplateSpec>().TemplateName
                == TimberbornFireRuntime.FertileAshFieldGatherableTemplateName;
            _status.style.display = selected || stock > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            if (_shown != stock)
            {
                _status.text = _loc.T("Wildfire.Ash.Stored", stock.ToString(), FertileAshOutput.Capacity.ToString());
                _shown = stock;
            }
            return;
        }
        if (_output) { _status.style.display = DisplayStyle.None; return; }
        if (_executor is null || !_executor) { ClearFragment(); return; }
        if (_executor.Phase == AshHarvestPhase.Idle) { _status.style.display = DisplayStyle.None; return; }
        _status.style.display = DisplayStyle.Flex;
        _status.text = _loc.T(_resources.IsIndeterminate ? "Wildfire.Resources.Recovery" : _executor.StatusKey);
    }
}
