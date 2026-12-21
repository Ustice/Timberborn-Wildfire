using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Timberborn.BaseComponentSystem;
using Timberborn.BlockObjectTools;
using Timberborn.BlockSystem;
using Timberborn.BuildingRange;
using Timberborn.Buildings;
using Timberborn.BuildingsNavigation;
using Timberborn.Coordinates;
using Timberborn.EntitySystem;
using Timberborn.RangedEffectBuildingUI;
using Timberborn.StatusSystem;
using Timberborn.TemplateSystem;
using Timberborn.ToolButtonSystem;
using UnityEngine;

namespace Wildfire.Research;

public sealed partial class DistrictWatch
{
    // Exercise the native preview independently of the finished building.
    // Moving the same ghost back to a usable site must clear the warning.
    internal void CheckAirPreview(PreviewFactory previews, string name, Vector3Int open, Vector3Int blocked, string key,
        System.Action<Preview, IPreviewValidator, BlockObjectSpec, Vector3Int> rotate)
    {
        var specs = templates.GetTemplate(name).Blueprint.Specs;
        var preview = previews.Create(specs.OfType<PlaceableBlockObjectSpec>().Single());
        if (preview.GetComponent<IBuildingWithRange>() is not IPreviewValidator range)
            throw new InvalidDataException($"Missing {name} placement check");
        var warning = loc.T(key);
        if (string.IsNullOrWhiteSpace(warning) || warning == key)
            throw new InvalidDataException($"Missing {key} localization");
        void Check(Vector3Int site, bool expected)
        {
            preview.Reposition(new Placement(site));
            if (range.IsValid(out var message) != expected || message != (expected ? string.Empty : warning))
                throw new InvalidDataException($"Unexpected {name} range at {site}: {message}");
        }
        Check(open, true);
        rotate(preview, range, specs.OfType<BlockObjectSpec>().Single(), open);
        Check(blocked, false);
        Check(open, true);
        preview.Hide();
        Debug.Log($"AIR_PREVIEW {name} warning={warning} cleared=True");
    }

    internal void ShowBuildingGroup(ToolButtonService buttons, string name)
    {
        var spec = templates.GetTemplate(name).Blueprint.Specs.OfType<PlaceableBlockObjectSpec>().Single();
        var button = buttons.ToolButtons.Single(b => b.Tool is BlockObjectTool tool && tool.Template == spec);
        buttons.GetToolGroupButton(button).Select();
    }

    internal void BridgeMistStreet()
    {
        var trench = Enumerable.Range(22, 6).Select(x => new Vector3Int(x, 27, 2)).ToHashSet();
        if (trench.Any(p => !terrain.OnGround(p + Vector3Int.forward) || blocks.AnyObjectAt(p + Vector3Int.forward)))
            throw new InvalidDataException("Unexpected terrain on mist street");
        terrain.UnsetTerrain(trench);
        for (int x = 22; x <= 27; x++) AddBlock("Platform.Folktails", new Vector3Int(x, 27, 2));
    }

    internal void RestoreMistGround()
    {
        ClearPlot("Path", 22, 27, 1, 1, 3);
        ClearPlot("Platform.Folktails", 22, 27, 1, 1, 2);
        terrain.SetTerrain(new Vector3Int(22, 27, 2));
        AddBlock("Path", new Vector3Int(22, 27, 3));
    }

    internal void CheckAirStatus(BaseComponent entity, string key, bool blocked)
    {
        string warning = loc.T(key);
        var matching = entity.GetComponent<StatusSubject>().ActiveStatuses
            .Where(s => s.StatusDescription == warning && s.IsVisible()).ToArray();
        if (matching.Length != (blocked ? 1 : 0) || matching.Any(s => s.IsPriorityStatus))
            throw new InvalidDataException($"Expected {key} blocked={blocked}");
        CheckAirTiles(entity.GetComponent<IBuildingWithRange>());
    }

    // The correct obstruction warning and arrow can coexist with old gold
    // tiles. Inspect the native drawing set without forcing a redraw.
    internal void CheckAirTiles(IBuildingWithRange range)
    {
        var field = typeof(RangeTileMarkerService).GetField("_showableRange", BindingFlags.Instance | BindingFlags.NonPublic);
        if (field?.GetValue(rangeMarkers) is not HashSet<Vector3Int> drawn || !drawn.SetEquals(range.GetBlocksInRange()))
            throw new InvalidDataException($"Selected {range.RangeName} disagrees with native range tiles");
    }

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
