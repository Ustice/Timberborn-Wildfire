using System.Collections;
using System.Collections.Immutable;
using System.Reflection;
using Wildfire.Core;
using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeMaterialFootprintTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void NativeBelowGroundReservationsDoNotCreateMaterialSlots(int layers)
    {
        using var fixture = new NativeFootprintFixture(occupyAllBelow: true, layers: layers);
        var grid = new FireGrid(20, 20, 10);
        foreach (string rotation in new[] { "Cw0", "Cw90", "Cw180", "Cw270" })
        foreach (bool flipped in new[] { false, true })
        foreach (int height in new[] { 0, 2, 7 })
        {
            var slots = fixture.Project(rotation, flipped, grid, z: height);
            // Reservations from higher layers overlap the authored cells below.
            Assert.Equal(4 * layers, slots.Count);
            for (int i = 0; i < slots.Count; i++)
            {
                Assert.Equal(i / 4, slots[i].LocalCoordinates.Z);
                Assert.Equal(height + i / 4, grid.FromIndex(slots[i].CellIndex).Z);
            }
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
        var geometry = fixture.Geometry("Cw0", false, grid);
        Assert.True(fixture.Matches(geometry, "Cw0", false, grid));
        Assert.False(fixture.Matches(geometry, "Cw90", false, grid));
        Assert.False(fixture.Matches(geometry, "Cw0", true, grid));
        Assert.False(fixture.Matches(geometry, "Cw0", false, grid, z: 4));
        Assert.False(fixture.Matches(geometry, "Cw0", false, new FireGrid(21, 20, 10)));
        var original = fixture.Project("Cw0", false, grid);
        fixture.ReplaceBlocks();
        Assert.False(fixture.Matches(geometry, "Cw0", false, grid));
        Assert.Equal(original, fixture.Project("Cw0", false, grid));
    }

    internal sealed class NativeFootprintFixture : IDisposable
    {
        private readonly NativeManagedTestContext _native = new();
        private object _blocks;
        private readonly object _spec;
        private readonly Type _geometry;
        private readonly Type _vector;
        private readonly Type _placement;
        private readonly Type _orientation;
        private readonly Type _flip;
        private readonly MethodInfo _project;
        internal NativeFootprintFixture(bool occupyAllBelow = false, int layers = 1)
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
            specType.GetProperty("Size")!.SetValue(spec, Activator.CreateInstance(_vector, 3, 2, layers));
            var entries = Array.CreateInstance(blockSpecType, 6 * layers);
            for (int index = 0; index < entries.Length; index++)
            {
                var block = Activator.CreateInstance(blockSpecType)!;
                var occupations = blockSpecType.GetProperty("Occupations")!;
                occupations.SetValue(block, Enum.Parse(occupations.PropertyType, index % 6 is 1 or 4 ? "None" : "All"));
                blockSpecType.GetProperty("OccupyAllBelow")!.SetValue(block, occupyAllBelow);
                entries.SetValue(block, index);
            }
            var createRange = typeof(ImmutableArray).GetMethods().Single(method => method.Name == "CreateRange" && method.GetParameters().Length == 1 &&
                method.GetParameters()[0].ParameterType.GetGenericTypeDefinition() == typeof(IEnumerable<>));
            specType.GetProperty("Blocks")!.SetValue(spec, createRange.MakeGenericMethod(blockSpecType).Invoke(null, new object[] { entries }));
            _blocks = blockAssembly.GetType("Timberborn.BlockSystem.Blocks")!.GetMethod("From")!.Invoke(null, new[] { spec })!;
            _geometry = _native.LoadMod().GetType("Wildfire.Timberborn.Mapping.NativeFootprintKey")!;
            _project = _native.LoadMod().GetType("Wildfire.Timberborn.Mapping.TimberbornNativeMaterialFootprint")!.GetMethod("Project")!;
        }
        private object Placement(string rotation, bool flipped, int z) =>
            Activator.CreateInstance(_placement, Activator.CreateInstance(_vector, 8, 8, z),
                Enum.Parse(_orientation, rotation), Activator.CreateInstance(_flip, new object[] { flipped }))!;

        internal IReadOnlyList<TimberbornMaterialFootprintSlot> Project(string rotation, bool flipped, FireGrid grid, int z = 2) =>
            ReadSlots(_project.Invoke(null, new[] { _blocks, Placement(rotation, flipped, z), (object)grid })!);

        internal object Geometry(string rotation, bool flipped, FireGrid grid) =>
            Activator.CreateInstance(_geometry, _blocks, Placement(rotation, flipped, 2), grid)!;

        internal bool Matches(object geometry, string rotation, bool flipped, FireGrid grid, int z = 2) =>
            (bool)_geometry.GetMethod("Matches")!.Invoke(geometry, new[] { _blocks, Placement(rotation, flipped, z), (object)grid })!;

        internal void ReplaceBlocks() => _blocks = _blocks.GetType().GetMethod("From")!.Invoke(null, new[] { _spec })!;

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
