using Timberborn.BaseComponentSystem;
using Timberborn.EntitySystem;
using Timberborn.InventorySystem;
using UnityEngine;

namespace Wildfire.Timberborn.FireResponse.Presentation;

// The float shows water physically in the tank, including reserved units.
// Read it on the next frame, outside the inventory transaction itself.
public sealed class WardenGauge : BaseComponent, IPostInitializableEntity, ILateUpdatableComponent, IDeletableEntity
{
    private WardenStation? _station;
    private Transform? _tab;
    private Vector3 _empty;
    private bool _dirty;

    public void PostInitializeEntity()
    {
        _station = GetComponent<WardenStation>();
        _station.Inventory.InventoryStockChanged += OnChanged;
        _dirty = true;
    }

    private void OnChanged(object sender, InventoryStockChangedEventArgs args) => _dirty = true;

    public void LateUpdate()
    {
        if (!_dirty || _station is null || !_station.Finished) return;
        _dirty = false;
        try
        {
            if (_tab is null)
            {
                _tab = Transform.Find("#Finished/Scene Collection/#WaterLevel");
                _empty = _tab.localPosition;
            }
            int units = _station.Inventory.AmountInStock(WardenEquipment.WaterId);
            _tab.localPosition = _empty + Vector3.up * WardenStationPresentation.GaugeHeight(units);
        }
        catch (Exception error)
        {
            DeleteEntity();
            Debug.LogWarning($"wildfire_warden_gauge status=unavailable error={error}");
        }
    }

    public void DeleteEntity()
    {
        if (_station is null) return;
        _station.Inventory.InventoryStockChanged -= OnChanged;
        _station = null;
    }
}
