using System.IO;
using System.Linq;
using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Timberborn.BuildingsNavigation;
using Timberborn.Coordinates;
using Timberborn.EntitySystem;
using Timberborn.TemplateSystem;
using UnityEngine;

namespace Wildfire.Research;

public sealed partial class DistrictWatch
{
    internal BlockObject StartSite(string name, Vector3Int position)
    {
        var placement = new Placement(position);
        return construction.CreateAsUnfinished(CheckedBlock(name, placement), placement);
    }

    private EntitySetup.Builder CheckedBlock(string name, Placement placement)
    {
        var blueprint = templates.GetTemplate(name).Blueprint;
        if (!validator.BlocksValid(blueprint.Specs.OfType<BlockObjectSpec>().Single(), placement))
            throw new InvalidDataException($"Invalid {name} at {placement.Coordinates}");
        return new EntitySetup.Builder(blueprint);
    }

    internal BlockObject AddBlock(string name, Vector3Int position, Orientation orientation = Orientation.Cw0)
    {
        var placement = new Placement(position, orientation, default);
        var block = construction.CreateAsFinished(CheckedBlock(name, placement), placement);
        Debug.Log($"DISTRICT added={name} at={position}");
        return block;
    }

    internal void ClearPlot(string template, int x, int y, int width, int height, int z = 16)
    {
        var occupants = entities.Entities.Select(e => e.GetComponent<BlockObject>())
            .Where(b => b && b.Positioned && !b.IsPreview && b.GetComponent<TemplateSpec>().TemplateName == template)
            .Where(b => b.Coordinates.x >= x && b.Coordinates.x < x + width &&
                b.Coordinates.y >= y && b.Coordinates.y < y + height && b.Coordinates.z == z)
            .ToArray();
        if (occupants.Select(b => b.Coordinates).Distinct().Count() != width * height || occupants.Length != width * height)
            throw new InvalidDataException($"Incomplete {template} plot at ({x}, {y})");
        foreach (var item in occupants) service.Delete(item);
        Debug.Log($"DISTRICT cleared={occupants.Length} template={template}");
    }

    internal BlockObject AddByRoad(string name, Vector3Int access)
    {
        var blueprint = templates.GetTemplate(name).Blueprint;
        var site = FindSite(blueprint.Specs.OfType<BlockObjectSpec>().Single(), access, access);
        return construction.CreateAsFinished(new EntitySetup.Builder(blueprint), site);
    }

    private Placement FindSite(BlockObjectSpec spec, Vector3Int center, Vector3Int preferred, bool exact = false)
    {
        var roads = entities.Entities.Select(e => e.GetComponent<BlockObject>())
            .Where(b => b && b.GetComponent<TemplateSpec>().TemplateName == "Path")
            .Select(b => b.Coordinates)
            .Where(c => exact ? c == preferred : (c - center).sqrMagnitude <= 16 * 16)
            .OrderBy(c => (c - preferred).sqrMagnitude).ToArray();
        var blocks = spec.GetBlocks();
        foreach (var access in roads)
        foreach (var orientation in new[] { Orientation.Cw90, Orientation.Cw270, Orientation.Cw180, Orientation.Cw0 })
        {
            var basis = new Placement(Vector3Int.zero, orientation, default);
            var offset = PositionedEntrance.From(blocks, spec.Entrance, basis).Coordinates;
            var placement = new Placement(access - offset, orientation, default);
            if (!validator.BlocksValid(spec, placement)) continue;
            Debug.Log($"DISTRICT site={placement.Coordinates} orientation={orientation} access={access}");
            return placement;
        }
        throw new InvalidDataException($"No valid site along {roads.Length} roads");
    }
}
