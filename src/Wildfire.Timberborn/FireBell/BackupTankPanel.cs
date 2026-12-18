using Timberborn.BlockingSystem;
using Timberborn.GameDistricts;
using Timberborn.InventorySystem;
using Timberborn.Localization;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.FireBell;

internal readonly record struct ClosedTank(Inventory Tank, bool Hot, int Water);

// Only the selected bell asks about district stock. A surplus is not a
// promise of a trip. Distance, safe routes and competing offers still apply.
internal readonly record struct BackupTanks(int Available, ClosedTank? Closed)
{
    internal static BackupTanks? Survey(FireBellStation bell)
    {
        var district = bell.GetComponent<DistrictBuilding>()?.District;
        if (district is null) return null;
        var registry = district.GetComponent<DistrictInventoryRegistry>();
        int count = 0;
        float nearest = float.PositiveInfinity;
        ClosedTank? closed = null;
        foreach (var tank in registry.ActiveInventoriesWithStock(WardenEquipment.WaterId))
        {
            if (!BorrowedDutyExecutor.HasSpareWater(tank, 0)) continue;
            if (BorrowedDutyExecutor.OpenInDistrict(tank, district))
            {
                count++;
                continue;
            }
            // An unrelated blocker or an invalid inventory alone says
            // nothing about heat. Check the tank's own current status.
            if (count > 0 || tank.GetComponent<BlockableObject>() is not { IsUnblocked: false } ||
                !ReferenceEquals(tank.GetComponent<DistrictBuilding>()?.District, district) ||
                tank.GetComponent<OwnedStructureFireStatus>() is not { } fire ||
                !fire.Dangerous && !fire.Damaged) continue;
            float distance = (tank.Transform.position - bell.Transform.position).sqrMagnitude;
            if (distance >= nearest) continue;
            nearest = distance;
            closed = new(tank, fire.Dangerous, tank.AmountInStock(WardenEquipment.WaterId));
        }
        return new(count, count == 0 ? closed : null);
    }
}

internal sealed class BackupTankPanel
{
    private readonly ILoc _loc;
    private readonly Action<Vector3> _move;
    private readonly Button _show;
    private readonly Label _help;
    private FireBellStation? _station;
    private BackupTanks? _displayed;
    private float _nextCheck;
    private bool _reportSupply;

    internal BackupTankPanel(VisualElement root, ILoc loc, Action<Vector3> move)
    {
        _loc = loc;
        _move = move;
        _help = new Label(loc.T("Wildfire.FireBell.TankHelp")) { name = "WildfireTankHelp" };
        _help.style.whiteSpace = WhiteSpace.Normal;
        _show = FirePanel.ActionButton(string.Empty, Focus);
        _show.name = "WildfireShowClosedTank";
        _show.style.display = DisplayStyle.None;
        root.Add(_help);
        root.Add(_show);
    }

    internal void Show(FireBellStation? station, bool reportSupply = false)
    {
        _help.style.display = station is null ? DisplayStyle.None : DisplayStyle.Flex;
        var enabled = station is { AllowTankWater: true } ? station : null;
        if (!ReferenceEquals(_station, enabled) || _reportSupply != reportSupply) _nextCheck = 0;
        _reportSupply = reportSupply;
        _station = enabled;
        if (enabled is not null && Time.unscaledTime < _nextCheck) return;
        _nextCheck = Time.unscaledTime + .5f;
        var supply = enabled is null ? null : BackupTanks.Survey(enabled);
        // Heat can close both buildings. Keep the tank location available,
        // but do not suggest a closed post can send a runner.
        if (!reportSupply && supply?.Closed is null) supply = null;
        if (supply == _displayed) return;
        _displayed = supply;
        _help.text = supply switch
        {
            null => _loc.T("Wildfire.FireBell.TankHelp"),
            { Closed: { } blocked } => _loc.T(blocked.Hot ? "Wildfire.FireBell.TankHot" : "Wildfire.FireBell.TankDamaged"),
            { Available: 0 } => _loc.T("Wildfire.FireBell.NoTankSurplus"),
            _ => _loc.T("Wildfire.FireBell.TankSurplus", supply.Value.Available) + "\n" + _loc.T("Wildfire.FireBell.TankHelp")
        };
        _show.style.display = supply?.Closed is null ? DisplayStyle.None : DisplayStyle.Flex;
        if (supply?.Closed is { } tank)
            _show.text = _loc.T("Wildfire.FireBell.ShowClosedTank", tank.Water, tank.Tank.Capacity);
    }

    internal void Reset()
    {
        Show(null);
        _nextCheck = 0;
    }

    private void Focus()
    {
        if (_station is not { Finished: true } bell || !bell || _displayed?.Closed is not { } prior) return;
        _nextCheck = 0;
        Show(bell, _reportSupply);
        if (_displayed?.Closed is { } current && ReferenceEquals(prior.Tank, current.Tank))
            _move(current.Tank.Transform.position);
    }
}
