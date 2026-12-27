using System.IO.Compression;
using System.Reflection;
using System.Text.Json;
using Wildfire.Core;
using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeOwnedWorldDomainTests
{
    [Fact]
    public void InstalledMapSizeInitializerProvidesActualTerrainAndBuildableDimensions()
    {
        string zip = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Library/Application Support/Steam/steamapps/common/Timberborn/Timberborn.app/Contents/Resources/Data/StreamingAssets/Modding/Blueprints.zip");
        using var archive = ZipFile.OpenRead(zip);
        var entry = archive.Entries.Single(item => item.FullName.EndsWith("/MapSize.blueprint.json", StringComparison.Ordinal) || item.FullName == "MapSize.blueprint.json");
        using var spec = JsonDocument.Parse(entry.Open()); var values = spec.RootElement.GetProperty("MapSizeSpec");
        var f = new NativeOwnedWorldDomainFixture(values.GetProperty("MaxGameTerrainHeight").GetInt32(), values.GetProperty("MaxHeightAboveTerrain").GetInt32());
        Assert.Equal(new FireGrid(1, 1, 23), f.Grid("TerrainGrid"));
        Assert.Equal(new FireGrid(1, 1, 33), f.Grid("WorldGrid"));
        // Separate nondefault native spec establishes that no fixed ten-air-layer adjustment is encoded.
        var changed = new NativeOwnedWorldDomainFixture(5, 2);
        Assert.Equal(6, changed.Grid("TerrainGrid").Depth); Assert.Equal(8, changed.Grid("WorldGrid").Depth);
    }

    [Fact]
    public void ReusedSurfaceIndicesStillReadLiveMoistureAndNoticeUnannouncedColumnChanges()
    {
        var f = new NativeOwnedWorldDomainFixture();
        f.TrackTerrain(true);
        var grid = f.Grid("WorldGrid");
        var first = f.CaptureRaw(grid);
        f.VerifyCachedTerrain(first);
        Assert.False(f.ReusedSurfaceIndices);
        f.Terrain.Moisture[13] = 0.125f;
        var next = f.CaptureRaw(grid);
        Assert.True(f.ReusedSurfaceIndices);
        Assert.Equal([4f, .125f], f.MoistureReadings(next));
        Assert.Equal([4f, 12f], f.MoistureReadings(first));
        f.RequireUnchanged(next);
        f.AlterColumnCount(1);
        var lower = f.CaptureRaw(grid);
        Assert.False(f.ReusedSurfaceIndices);
        Assert.Equal([4f], f.MoistureReadings(lower));
        f.VerifyCachedTerrain(lower);
        f.AlterColumnCount(2);
        var both = f.CaptureRaw(grid);
        f.VerifyCachedTerrain(both);
        f.AlterColumn(3, 3);
        Assert.IsType<InvalidOperationException>(Assert.Throws<TargetInvocationException>(() => f.CaptureRaw(grid)).InnerException);
    }

    [Fact]
    public void DryReadingsStillCarryContaminationAndPreserveTheSmallestFilm()
    {
        var f = new NativeOwnedWorldDomainFixture();
        var grid = f.Grid("WorldGrid");
        f.TrackTerrain(true);
        f.RequireUnchanged(f.CaptureFullTerrain(grid));
        foreach (int slot in new[] { 4, 13 })
        {
            f.Terrain.Moisture[slot] = 0;
            f.Terrain.SetWaterDepth(slot, 0);
        }
        f.RequireUnchanged(f.CaptureRaw(grid));
        var dry = f.CaptureRaw(grid);
        Assert.True(f.ReusedSurfaceIndices);
        // The upper soil and water slots still have independent contamination.
        f.RequireUnchanged(dry);
        f.Terrain.SetWaterDepth(4, float.Epsilon);
        f.Terrain.Moisture[4] = float.Epsilon;
        var film = f.CaptureRaw(grid);
        f.RequireUnchanged(film);
        Assert.Equal([float.Epsilon, 0f], f.WaterDepths(film));
        Assert.Equal([float.Epsilon, 0f], f.MoistureReadings(film));
        Assert.Equal([0f, 0f], f.WaterDepths(dry));
        Assert.Equal([0f, 0f], f.MoistureReadings(dry));
    }

    [Fact]
    public void RowRefreshPreservesSignedZeroAndRejectsUnexpectedLayerCounts()
    {
        var f = new NativeOwnedWorldDomainFixture();
        f.UseReviewedFields();
        f.TrackTerrain(true);
        var grid = f.Grid("WorldGrid");
        f.VerifyCachedTerrain(f.CaptureRaw(grid));
        f.Terrain.SetWaterDepth(4, -0f);
        f.Terrain.Moisture[4] = -0f;
        var zero = f.CaptureRaw(grid);
        Assert.True(f.ReusedSurfaceIndices);
        Assert.Equal(int.MinValue, BitConverter.SingleToInt32Bits(f.WaterDepths(zero)[0]));
        Assert.Equal(int.MinValue, BitConverter.SingleToInt32Bits(f.MoistureReadings(zero)[0]));
        f.VerifyCachedTerrain(zero);
        f.Terrain.SetWaterColumnCount(3);
        Assert.IsType<InvalidOperationException>(Assert.Throws<TargetInvocationException>(() => f.CaptureRaw(grid)).InnerException);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AWaterLayerChangeReadsBodiesOnceOnTheOwnerThread(bool useWorker)
    {
        var f = new NativeOwnedWorldDomainFixture();
        if (useWorker) f.UseReviewedFields();
        f.TrackTerrain(true);
        var grid = f.Grid("WorldGrid");
        int owner = Environment.CurrentManagedThreadId;
        object Capture()
        {
            int checks = 0;
            var result = f.CaptureAlongside(grid, () =>
            {
                Assert.Equal(owner, Environment.CurrentManagedThreadId);
                checks++;
            });
            Assert.Equal(1, checks);
            f.RequireUnchanged(result);
            return result;
        }

        var initial = Capture();
        f.Terrain.SetWaterDepth(13, .625f);
        var refreshed = Capture();
        Assert.True(f.ReusedSurfaceIndices);
        f.Terrain.ClearWaterSlot(4);
        var rebuilt = Capture();
        Assert.True(f.ReusedSurfaceIndices);
        Assert.Equal([.25f, 1.5f], f.WaterDepths(initial));
        Assert.Equal([.25f, .625f], f.WaterDepths(refreshed));
        Assert.Equal([.625f], f.WaterDepths(rebuilt));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LiveRefreshKeepsBothWaterLayersIndependentAndAuditsTheNativeRead(bool rows)
    {
        var f = new NativeOwnedWorldDomainFixture();
        if (rows) f.UseReviewedFields();
        f.TrackTerrain(true);
        var grid = f.Grid("WorldGrid");
        var first = f.CaptureRaw(grid);
        f.VerifyCachedTerrain(first);
        f.Terrain.SetWaterDepth(4, 0);
        f.Terrain.SetWaterDepth(13, .625f);
        var changed = f.CaptureRaw(grid);
        Assert.Equal([.25f, 1.5f], f.WaterDepths(first));
        Assert.Equal([0, .625f], f.WaterDepths(changed));
        f.RequireUnchanged(changed);

        f.Terrain.ClearWaterSlot(4);
        var crater = f.CaptureRaw(grid);
        Assert.Equal([.625f], f.WaterDepths(crater));
        f.RequireUnchanged(crater);
        Assert.Throws<TargetInvocationException>(() => f.RequireUnchanged(changed));
        f.Terrain.SetWaterDepth(4, .001f);
        Assert.IsType<ArgumentException>(Assert.Throws<TargetInvocationException>(() => f.CaptureRaw(grid)).InnerException);
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(-.01f)]
    public void StableSitesStillRejectInvalidLiveReadings(float invalid)
    {
        var f = new NativeOwnedWorldDomainFixture();
        f.TrackTerrain(true);
        var grid = f.Grid("WorldGrid");
        var first = f.CaptureRaw(grid);
        f.VerifyCachedTerrain(first);
        f.Terrain.SetWaterDepth(13, invalid);
        Assert.IsType<ArgumentException>(Assert.Throws<TargetInvocationException>(() => f.CaptureRaw(grid)).InnerException);
        f.Terrain.SetWaterDepth(13, .5f);
        f.VerifyCachedTerrain(f.CaptureRaw(grid));
        f.Terrain.Moisture[4] = invalid;
        Assert.IsType<ArgumentException>(Assert.Throws<TargetInvocationException>(() => f.CaptureRaw(grid)).InnerException);
    }

    [Fact]
    public void FullLoadReadsStayIndependentAndFirstTickChecksTheAuditedImage()
    {
        var f = new NativeOwnedWorldDomainFixture();
        var grid = f.Grid("WorldGrid");
        f.TrackTerrain(true);
        f.RequireUnchanged(f.CaptureFullTerrain(grid));
        f.Terrain.SolidVoxels[22] = true;
        var final = f.CaptureFullTerrain(grid);
        Assert.False(f.ReusedSurfaceIndices);
        f.RequireUnchanged(final);
        var first = f.CaptureRaw(grid);
        Assert.True(f.ReusedSurfaceIndices);
        f.VerifyCachedTerrain(first);
        Assert.True(f.ComparedVoxelImage);
        f.Terrain.SolidVoxels[22] = false;
        Assert.IsType<InvalidOperationException>(Assert.Throws<TargetInvocationException>(() => f.VerifyCachedTerrain(first)).InnerException);
        var corrected = f.CaptureRaw(grid);
        Assert.False(f.ReusedSurfaceIndices);
        f.RequireUnchanged(corrected);
    }

    [Fact]
    public void VerifiedTerrainReusesOnlyTheSameSolidAndRejectsSilentEditsEvenAfterFailure()
    {
        var f = new NativeOwnedWorldDomainFixture();
        var grid = f.Grid("WorldGrid");
        f.TrackTerrain(true);
        var initial = f.CaptureRaw(grid);
        f.VerifyCachedTerrain(initial);
        Assert.False(f.ComparedVoxelImage);
        var next = f.CaptureRaw(grid);
        f.VerifyCachedTerrain(next);
        Assert.True(f.ComparedVoxelImage);
        f.Terrain.SolidVoxels[22] = true; // buried edit with no height event
        for (int i = 0; i < 2; i++)
            Assert.IsType<InvalidOperationException>(Assert.Throws<TargetInvocationException>(() => f.VerifyCachedTerrain(next)).InnerException);
        var corrected = f.CaptureRaw(grid);
        f.VerifyCachedTerrain(corrected);
        Assert.False(f.ComparedVoxelImage);
        f.VerifyCachedTerrain(corrected);
        Assert.True(f.ComparedVoxelImage);
        f.TrackTerrain(false);
        f.VerifyCachedTerrain(corrected);
        Assert.False(f.ComparedVoxelImage);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(5)]
    public void OwnedAuditStillDetectsSilentVoxelChangesAtEveryHeight(int z)
    {
        var f = new NativeOwnedWorldDomainFixture();
        var capture = f.CaptureRaw(f.Grid("WorldGrid"));
        f.VerifyCachedTerrain(capture);
        f.Terrain.SolidVoxels[4 + 9 * z] ^= true;
        var error = Assert.Throws<TargetInvocationException>(() => f.VerifyCachedTerrain(capture));
        Assert.IsType<InvalidOperationException>(error.InnerException);
    }

    [Fact]
    public void SolidReadsStayInNativeTerrainWhileTopSoilAndLiquidUseFullWorld()
    {
        var f = new NativeOwnedWorldDomainFixture(); f.PutSoilAtTerrainTop();
        var grid = f.Grid("WorldGrid"); Assert.Equal(10, grid.Depth);
        var captured = f.Capture(grid);
        Assert.Equal(54, f.Terrain.SolidVoxels.Length); // Native padded 3*3*6 allocation, not world depth10.
        Assert.Equal(new[] { 0, 5 }, captured.SolidVoxelIndices);
        var top = captured.SoilSurfaces.Single(sample => sample.CellIndex == 6);
        Assert.Equal(12, top.Moisture); Assert.Equal(.6f, top.Contamination);
        var projected = TimberbornInitialEnvironmentProjection.Project(captured);
        Assert.Equal(FireSimBaselineDefinition.OpenSoil, projected.MaterialBaseline.GetCell(6));
        Assert.Equal(FireSimBaselineDefinition.Badwater, projected.MaterialBaseline.GetCell(9));
        Assert.Equal(3, projected.InitialFields[6].Wetness);
        Assert.All(projected.LiquidContacts, contact => Assert.InRange(contact.CellIndex, 0, 9));
    }

    [Fact]
    public void SoilFlagsFollowEachVerifiedCeilingWhenOnlyTheMoistureMoves()
    {
        var f = new NativeOwnedWorldDomainFixture();
        var grid = f.Grid("WorldGrid");
        f.Terrain.Moisture[4] = 0;
        var first = f.Capture(grid);
        Assert.Equal([(false, false), (true, true)], first.SoilSurfaces.Select(s => (s.IsMoist, s.IsContaminated)));
        f.Terrain.Moisture[4] = .001f;
        f.Terrain.Moisture[13] = 0;
        var next = f.Capture(grid);
        Assert.Equal([(true, false), (false, true)], next.SoilSurfaces.Select(s => (s.IsMoist, s.IsContaminated)));
    }

    [Fact]
    public void HollowNativeColumnsPreserveSeparateSoilSamplesAndRejectMalformedStorage()
    {
        var f = new NativeOwnedWorldDomainFixture();
        var captured = f.Capture(f.Grid("WorldGrid"));
        Assert.Equal(new[] { 0, 3 }, captured.SolidVoxelIndices);
        Assert.Equal(new[] { 1, 4 }, captured.SoilSurfaces.Select(sample => sample.CellIndex));
        Assert.Equal(new[] { 4f, 12f }, captured.SoilSurfaces.Select(sample => sample.Moisture));
        f.AlterColumnCount(3);
        Assert.IsType<InvalidOperationException>(Assert.Throws<TargetInvocationException>(() => f.CaptureRaw(f.Grid("WorldGrid"))).InnerException);
        f.AlterColumnCount(2); f.TruncateColumns();
        Assert.IsType<InvalidOperationException>(Assert.Throws<TargetInvocationException>(() => f.CaptureRaw(f.Grid("WorldGrid"))).InnerException);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NativeEmptyBaseSentinelIsNotSolidOrSoil(bool keepUpperTerrain)
    {
        // Native ColumnTerrainMap.LoadColumns emits (0, 0) when voxel z0 is empty,
        // including below floating terrain. It is a storage sentinel, not a soil face.
        var f = new NativeOwnedWorldDomainFixture(); f.PutEmptyBaseColumn(keepUpperTerrain);
        var captured = f.Capture(f.Grid("WorldGrid"));
        Assert.Equal(keepUpperTerrain ? new[] { 3 } : Array.Empty<int>(), captured.SolidVoxelIndices);
        Assert.Equal(keepUpperTerrain ? new[] { 4 } : Array.Empty<int>(), captured.SoilSurfaces.Select(sample => sample.CellIndex));
        Assert.Equal(2, captured.WaterColumns.Count);
        var raw = f.CaptureRaw(f.Grid("WorldGrid")); f.RequireUnchanged(raw);
    }

    [Theory]
    [InlineData(5, 7, 4)] // Above the terrain domain, even though still inside world air.
    [InlineData(5, 6, 0)] // Native world has no air cell at this ceiling.
    [InlineData(3, 3, 4)] // Empty or inverted terrain column.
    [InlineData(0, 4, 4)] // Overlaps the first native column.
    public void InvalidNativeCeilingsCannotPublishSoil(int floor, int ceiling, int air)
    {
        var f = new NativeOwnedWorldDomainFixture(5, air); f.AlterColumn(floor, ceiling);
        Assert.IsType<InvalidOperationException>(Assert.Throws<TargetInvocationException>(() => f.CaptureRaw(f.Grid("WorldGrid"))).InnerException);
    }

    [Fact]
    public void TerrainOnlySavedGridRejectsAndNativeDomainChangeCannotPassReread()
    {
        var f = new NativeOwnedWorldDomainFixture();
        var mismatch = Assert.Throws<TargetInvocationException>(() => f.CaptureRaw(f.Grid("TerrainGrid")));
        Assert.IsType<NotSupportedException>(mismatch.InnerException);
        var captured = f.CaptureRaw(f.Grid("WorldGrid")); f.RequireUnchanged(captured);
        f.AlterTotal(1, 11);
        Assert.Throws<TargetInvocationException>(() => f.RequireUnchanged(captured));
        f.AlterTotal(2, 10);
        Assert.Throws<TargetInvocationException>(() => f.ReadDomain());
        f.AlterTotal(1, 5);
        Assert.Throws<TargetInvocationException>(() => f.ReadDomain());
    }

    [Fact]
    public void ActualNativeFootprintIncludesHighestBuildableLayerAndRejectsAboveWorld()
    {
        using var f = new NativeMaterialFootprintTests.NativeFootprintFixture();
        var upper = f.Project("Cw0", false, new(20, 20, 33), z: 32);
        Assert.All(upper, slot => Assert.Equal(32, new FireGrid(20, 20, 33).FromIndex(slot.CellIndex).Z));
        Assert.Throws<TargetInvocationException>(() => f.Project("Cw0", false, new(20, 20, 23), z: 32));
        Assert.Throws<TargetInvocationException>(() => f.Project("Cw0", false, new(20, 20, 33), z: 33));
    }
}
