using System.IO;
using UnityEngine.UIElements;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Research;

internal static class StationSupplies
{
    internal static string Read(VisualElement panel, WardenStation station)
    {
        var rows = panel.Query(className: "inventory-row--informational").ToList();
        if (rows.Count != 2 || !panel.ClassListContains("bg-sub-box--green"))
            throw new InvalidDataException("Expected both Warden inputs in a workplace section");
        var water = Check(rows[0], WardenEquipment.WaterId, WardenStation.WaterCapacity);
        Check(rows[1], WardenStation.FoamId, WardenStation.FoamCapacity);
        return water;

        string Check(VisualElement row, string good, int capacity)
        {
            var amount = row.Q<Label>("Amount").text;
            var limit = row.Q<Label>("Limit").text;
            var name = row.Q<Label>("Name").text;
            if (amount != station.Inventory.AmountInStock(good).ToString() || limit != capacity.ToString() ||
                !row.Q<Image>("Image").sprite || string.IsNullOrWhiteSpace(name) ||
                !row.Q<Image>("Type").ClassListContains("inventory-row-informational__type--input"))
                throw new InvalidDataException($"Bad stock row for {good}: {name} {amount}/{limit}");
            return $"{name} {amount}/{limit}";
        }
    }
}
