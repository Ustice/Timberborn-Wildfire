using System.Collections;
using System.Collections.Immutable;
using System.Reflection;
using Wildfire.Core;
using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeMaterialFootprintTests
{
    [Fact]
    public void NativeBelowGroundReservationsDoNotCreateMaterialSlots()
    {
        using var fixture = new NativeFootprintFixture(occupyAllBelow: true);
        var grid = new FireGrid(20, 20, 10);
        foreach (string rotation in new[] { "Cw0", "Cw90", "Cw180", "Cw270" })
        foreach (bool flipped in new[] { false, true })
        foreach (int height in new[] { 0, 2, 7 })
        {
            var slots = fixture.Project(rotation, flipped, grid, z: height);
            Assert.Equal(4, slots.Count);
            Assert.All(slots, slot =>
            {
                Assert.Equal(0, slot.LocalCoordinates.Z);
                Assert.Equal(height, grid.FromIndex(slot.CellIndex).Z);
            });
        }
    }

    [Fact]
    public void NativeSparseFootprintPreservesLocalIdentityThroughAllRotationsAndFlips()
    {
        using var fixture = new NativeFootprintFixture();
        var grid = new FireGrid(20, 20, 5);
        var registry = new TimberbornNativeMaterialRegistry(grid, Array.Empty<int>());
        Guid entity = Guid.NewGuid();
        Dictionary<TimberbornCellCoordinates, TimberbornMaterialOwner>? original = null;
        var placements = new HashSet<string>();
        foreach (string rotation in new[] { "Cw0", "Cw90", "Cw180", "Cw270" })
        foreach (bool flipped in new[] { false, true })
        {
            var footprint = fixture.Project(rotation, flipped, grid);
            Assert.Equal(4, footprint.Count); // Native size3x2 with two deliberately unoccupied blocks.
            registry.Reconcile(new[] { new TimberbornMaterialProjection(entity, footprint.Reverse(),
                new[] { TimberbornMaterialPart.Building("LumberMill.Folktails") }) }, Array.Empty<Guid>());
            var current = footprint.ToDictionary(slot => slot.LocalCoordinates, slot => registry.ResolveCell(slot.CellIndex).Owner!.Value);
            original ??= current;
            foreach (var slot in current) Assert.Equal(original[slot.Key], slot.Value);
            Assert.Single(current.Values.Select(owner => owner.TargetId).Distinct());
            Assert.Equal(4, current.Values.Select(owner => owner.SlotId).Distinct().Count());
            placements.Add(string.Join(",", footprint.OrderBy(slot => slot.LocalCoordinates.X).ThenBy(slot => slot.LocalCoordinates.Y).Select(slot => slot.CellIndex)));
        }
        Assert.Equal(8, placements.Count); // The test actually exercises distinct native transforms.
    }

    [Fact]
    public void NativeOutOfGridPlacementFailsAsAWholeInsteadOfClippingSlots()
    {
        using var fixture = new NativeFootprintFixture();
        var failure = Assert.Throws<TargetInvocationException>(() => fixture.Project("Cw0", false, new FireGrid(2, 2, 1)));
        Assert.IsType<ArgumentOutOfRangeException>(failure.InnerException);
    }

    [Fact]
    public void CachedNativeFootprintsFollowPlacementGridAndReplacementDefinitions()
    {
        using var fixture = new NativeFootprintFixture(occupyAllBelow: true);
        var grid = new FireGrid(20, 20, 10);
        Guid entity = Guid.NewGuid();
        var original = fixture.CachedProject(entity, "Cw0", false, grid);
        Assert.Same(original, fixture.CachedProject(entity, "Cw0", false, grid));
        var rotated = fixture.CachedProject(entity, "Cw90", true, grid, z: 4);
        Assert.NotSame(original, rotated);
        Assert.Equal(fixture.Project("Cw90", true, grid, z: 4), NativeFootprintFixture.ReadSlots(rotated));
        var wider = new FireGrid(21, 20, 10);
        var resized = fixture.CachedProject(entity, "Cw90", true, wider, z: 4);
        Assert.Equal(fixture.Project("Cw90", true, wider, z: 4), NativeFootprintFixture.ReadSlots(resized));
        Assert.NotEqual(NativeFootprintFixture.ReadSlots(rotated), NativeFootprintFixture.ReadSlots(resized));
        fixture.ReplaceBlocks();
        var replaced = fixture.CachedProject(entity, "Cw90", true, wider, z: 4);
        Assert.NotSame(resized, replaced);
        Assert.Equal(NativeFootprintFixture.ReadSlots(resized), NativeFootprintFixture.ReadSlots(replaced));
        var failure = Assert.Throws<TargetInvocationException>(() => fixture.CachedProject(entity, "Cw90", true, new FireGrid(2, 2, 1)));
        Assert.IsType<ArgumentOutOfRangeException>(failure.InnerException);
        // A failed projection cannot replace the last validated entry.
        Assert.Same(replaced, fixture.CachedProject(entity, "Cw90", true, wider, z: 4));
        fixture.RetainEntities(Array.Empty<Guid>());
        Assert.NotSame(replaced, fixture.CachedProject(entity, "Cw90", true, wider, z: 4));
        Assert.Equal(fixture.Project("Cw0", false, grid), NativeFootprintFixture.ReadSlots(original));
    }

    internal sealed class NativeFootprintFixture : IDisposable
    {
        private readonly NativeManagedTestContext _native = new();
        private object _blocks;
        private readonly object _spec;
        private readonly object _cache;
        private readonly Type _vector;
        private readonly Type _placement;
        private readonly Type _orientation;
        private readonly Type _flip;
        private readonly MethodInfo _project;
        internal NativeFootprintFixture(bool occupyAllBelow = false)
        {
            var blockAssembly = _native.LoadNative("Timberborn.BlockSystem");
            var coordinateAssembly = _native.LoadNative("Timberborn.Coordinates");
            _vector = _native.LoadNative("UnityEngine.CoreModule").GetType("UnityEngine.Vector3Int")!;
            _placement = coordinateAssembly.GetType("Timberborn.Coordinates.Placement")!;
            _orientation = coordinateAssembly.GetType("Timberborn.Coordinates.Orientation")!;
            _flip = coordinateAssembly.GetType("Timberborn.Coordinates.FlipMode")!;
            var specType = blockAssembly.GetType("Timberborn.BlockSystem.BlockObjectSpec")!;
            var blockSpecType = blockAssembly.GetType("Timberborn.BlockSystem.BlockSpec")!;
            var spec = Activator.CreateInstance(specType)!;
            _spec = spec;
            specType.GetProperty("Size")!.SetValue(spec, Activator.CreateInstance(_vector, 3, 2, 1));
            var entries = Array.CreateInstance(blockSpecType, 6);
            for (int index = 0; index < 6; index++)
            {
                var block = Activator.CreateInstance(blockSpecType)!;
                var occupations = blockSpecType.GetProperty("Occupations")!;
                occupations.SetValue(block, Enum.Parse(occupations.PropertyType, index is 1 or 4 ? "None" : "All"));
                blockSpecType.GetProperty("OccupyAllBelow")!.SetValue(block, occupyAllBelow);
                entries.SetValue(block, index);
            }
            var createRange = typeof(ImmutableArray).GetMethods().Single(method => method.Name == "CreateRange" && method.GetParameters().Length == 1 &&
                method.GetParameters()[0].ParameterType.GetGenericTypeDefinition() == typeof(IEnumerable<>));
            specType.GetProperty("Blocks")!.SetValue(spec, createRange.MakeGenericMethod(blockSpecType).Invoke(null, new object[] { entries }));
            _blocks = blockAssembly.GetType("Timberborn.BlockSystem.Blocks")!.GetMethod("From")!.Invoke(null, new[] { spec })!;
            _cache = Activator.CreateInstance(_native.LoadMod().GetType("Wildfire.Timberborn.Mapping.TimberbornNativeFootprintCache")!)!;
            _project = _native.LoadMod().GetType("Wildfire.Timberborn.Mapping.TimberbornNativeMaterialFootprint")!.GetMethod("Project")!;
        }
        private object Placement(string rotation, bool flipped, int z) =>
            Activator.CreateInstance(_placement, Activator.CreateInstance(_vector, 8, 8, z),
                Enum.Parse(_orientation, rotation), Activator.CreateInstance(_flip, new object[] { flipped }))!;

        internal IReadOnlyList<TimberbornMaterialFootprintSlot> Project(string rotation, bool flipped, FireGrid grid, int z = 2) =>
            ReadSlots(_project.Invoke(null, new[] { _blocks, Placement(rotation, flipped, z), (object)grid })!);

        internal object CachedProject(Guid entity, string rotation, bool flipped, FireGrid grid, int z = 2) =>
            _cache.GetType().GetMethod("Project")!.Invoke(_cache, new[] { (object)entity, _blocks, Placement(rotation, flipped, z), grid })!;

        internal void ReplaceBlocks() => _blocks = _blocks.GetType().GetMethod("From")!.Invoke(null, new[] { _spec })!;
        internal void RetainEntities(Guid[] ids) => _cache.GetType().GetMethod("RetainEntities")!.Invoke(_cache, new object[] { ids });

        internal static IReadOnlyList<TimberbornMaterialFootprintSlot> ReadSlots(object result) =>
            ((IEnumerable)result).Cast<object>().Select(slot =>
            {
                var local = slot.GetType().GetProperty("LocalCoordinates")!.GetValue(slot)!;
                int Read(string name) => (int)local.GetType().GetProperty(name)!.GetValue(local)!;
                return new TimberbornMaterialFootprintSlot(new(Read("X"), Read("Y"), Read("Z")),
                    (int)slot.GetType().GetProperty("CellIndex")!.GetValue(slot)!);
            }).ToArray();
        public void Dispose() => _native.Dispose();
    }
}
