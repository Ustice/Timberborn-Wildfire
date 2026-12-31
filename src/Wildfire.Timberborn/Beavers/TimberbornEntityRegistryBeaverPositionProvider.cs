using Timberborn.Beavers;
using Timberborn.Characters;
using Timberborn.EntitySystem;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.Beavers;

public interface ITimberbornBeaverPositionProvider
{
    TimberbornBeaverPositionSnapshot GetPositions(FireGrid grid);
}

public sealed class TimberbornEntityRegistryBeaverPositionProvider : ITimberbornBeaverPositionProvider
{
    private readonly EntityRegistry _entityRegistry;
    private readonly CharacterPopulation _population;

    private readonly ResidentIdText _ids = new();

    public TimberbornEntityRegistryBeaverPositionProvider(EntityRegistry entityRegistry, CharacterPopulation population)
    {
        _entityRegistry = entityRegistry ?? throw new ArgumentNullException(nameof(entityRegistry));
        _population = population ?? throw new ArgumentNullException(nameof(population));
    }

    public TimberbornBeaverPositionSnapshot GetPositions(FireGrid grid)
    {
        try
        {
            // Timberborn maintains this list on character creation and death.
            // Resolve the current population each step, including newborns and
            // migrants. No cross-step cache of positions or entity references.
            var characters = _population.Characters;
            var beavers = new List<TimberbornBeaverPositionSample>(characters.Count);
            for (int i = 0; i < characters.Count; i++)
            {
                var character = characters[i];
                if (!character.Alive || !character.TryGetComponent(out Beaver _)) continue;
                var entity = character.GetComponent<EntityComponent>();
                var id = entity.EntityId;
                if (!ReferenceEquals(_entityRegistry.GetEntity(id), entity)) continue;
                if (TryReadPosition(entity, grid, _ids.Format(beavers.Count, id)) is { } sample)
                    beavers.Add(sample);
            }
#if WILDFIRE_VERIFY_PROJECTION
            // A dead beaver may still have a body in the registry for many
            // ticks. It is no longer a candidate for coughing or heat exposure.
            var registry = _entityRegistry.Entities
                .Where(static entity => entity.TryGetComponent(out Beaver _) && entity.GetComponent<Character>().Alive)
                .Select(entity => TryReadPosition(entity, grid, entity.EntityId.ToString()))
                .Where(static sample => sample.HasValue)
                .Select(static sample => sample!.Value)
                .OrderBy(static sample => sample.BeaverId, StringComparer.Ordinal);
            if (!registry.SequenceEqual(beavers.OrderBy(static sample => sample.BeaverId, StringComparer.Ordinal)))
                Debug.LogError("Resident population differs from the living native registry.");
            else
                Debug.Log($"wildfire_population_verified residents={beavers.Count}");
#endif
            return TimberbornBeaverPositionSnapshot.Available(beavers);
        }
        catch (Exception exception)
        {
            return TimberbornBeaverPositionSnapshot.Unavailable(
                "position_api_exception:" + exception.GetType().Name);
        }
    }

    private static TimberbornBeaverPositionSample? TryReadPosition(EntityComponent entity, FireGrid grid, string beaverId)
    {
        Vector3 position = entity.Transform.position;
        Vector3Int? coordinates = WorldToFireGridCoordinates(position, grid);
        if (coordinates is null)
        {
            return null;
        }

        return new TimberbornBeaverPositionSample(
            beaverId,
            coordinates.Value.x,
            coordinates.Value.y,
            coordinates.Value.z,
            position.x,
            position.y,
            position.z);
    }

    public static Vector3Int? WorldToFireGridCoordinates(Vector3 position, FireGrid grid)
    {
        TimberbornBeaverFireGridCoordinates? coordinates = WorldToFireGridCoordinates(
            position.x,
            position.y,
            position.z,
            grid);
        return coordinates is null
            ? null
            : new Vector3Int(coordinates.Value.X, coordinates.Value.Y, coordinates.Value.Z);
    }

    public static TimberbornBeaverFireGridCoordinates? WorldToFireGridCoordinates(
        float worldX,
        float worldY,
        float worldZ,
        FireGrid grid)
    {
        int x = Mathf.FloorToInt(worldX);
        int y = Mathf.FloorToInt(worldZ);
        int z = Mathf.FloorToInt(worldY);
        if (x < 0 || y < 0 || z < 0 || x >= grid.Width || y >= grid.Height || z >= grid.Depth)
        {
            return null;
        }

        return new TimberbornBeaverFireGridCoordinates(x, y, z);
    }
}

// Native population slots can shift after a death. Reuse only the text
// for an exact ID match, never a character, position or eligibility check.
internal sealed class ResidentIdText
{
    private (Guid Id, string Text)[] _slots = Array.Empty<(Guid, string)>();

    internal string Format(int slot, Guid id)
    {
        if (slot >= _slots.Length)
            Array.Resize(ref _slots, Math.Max(slot + 1, 2 * _slots.Length));
        ref var entry = ref _slots[slot];
        if (entry.Text is null || entry.Id != id)
            entry = (id, id.ToString());
        return entry.Text;
    }
}
