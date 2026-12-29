namespace Wildfire.Core.Tests;

public sealed class TimberbornGpuFieldRendererTests
{
    [Fact]
    public void QaResultTokenIncludesGpuFieldRendererTelemetry()
    {
        TimberbornQaCommandState state = new(
            IsSimulatorIntegrated: true,
            VisualFieldSurfaceBound: true,
            VisualFieldSurfaceCellCount: 16,
            GpuFieldRendererEnabled: true,
            GpuFieldRendererMaterialReady: true,
            GpuFieldRendererSurfaceBound: true,
            GpuFieldRendererVisibleRegionCount: 0,
            GpuFieldRendererUpdatedRegionCount: 0,
            GpuFieldRendererLastNonZeroUpdatedRegionCount: 0,
            GpuFieldRendererLastNonZeroUpdatedRegionTick: null,
            GpuFieldRendererMaxUpdatedRegionCount: 0,
            GpuFieldRendererDroppedRegionCount: 0,
            GpuFieldRendererInvisibleRegionCount: 0,
            GpuFieldRendererMaterialFailureCount: 0,
            GpuFieldRendererLastUpdatedTick: null);

        TimberbornQaCommandResult result = TimberbornQaCommandResult.CreateSuccess(
            "status",
            state,
            ["status"]);

        Assert.Contains("gpu_field_renderer_enabled=true", result.ResultToken);
        Assert.Contains("gpu_field_renderer_material_ready=true", result.ResultToken);
        Assert.Contains("gpu_field_renderer_visible_regions=0", result.ResultToken);
        Assert.Contains("gpu_field_renderer_updated_regions=0", result.ResultToken);
        Assert.Contains("gpu_field_renderer_dropped_regions=0", result.ResultToken);
        Assert.Contains("gpu_field_renderer_invisible_regions=0", result.ResultToken);
        Assert.Contains("gpu_field_renderer_material_failures=0", result.ResultToken);
    }

    [Fact]
    public void ScorchFollowsBurnedRootsIndependentlyOfLooseAshOrReplanting()
    {
        var marks = new GroundScorch();
        var tree = Guid.NewGuid();
        int at = new FireGrid(32, 12, 3).ToIndex(7, 11, 2);
        marks.Record(tree, at);
        var cells = marks.Cells;
        marks.Record(tree, at);
        Assert.Same(cells, marks.Cells);

        var field = new TimberbornGpuFieldRendererPresentation(new object(), new object(), 32, 12, 3)
            { ScorchedSoil = cells, WorkedSoil = [at] };
        var mesh = AshOverlayGeometry.Build(field, .02f, debug: false);
        Assert.Equal(20, mesh.Vertices.Length);
        Assert.All(mesh.Layers.Take(4), uv => Assert.Equal((2f, 2f), (uv.x, uv.y)));
        Assert.All(mesh.Layers.Skip(4).Take(12), uv => Assert.Equal(0f, uv.x));
        Assert.All(mesh.Layers.Skip(16), uv => Assert.Equal((1f, 2f), (uv.x, uv.y)));
        Assert.Equal((6.375f, 10.375f), (mesh.Vertices[0].x, mesh.Vertices[0].z));
        Assert.Equal((8.625f, 12.625f), (mesh.Vertices[3].x, mesh.Vertices[3].z));
        Assert.Equal((0f, 0f), (mesh.Colors[0].r, mesh.Colors[0].g));
        Assert.Equal((1f, 1f), (mesh.Colors[3].r, mesh.Colors[3].g));
        Assert.Equal((7f, 11f), (mesh.Vertices[16].x, mesh.Vertices[16].z));
        Assert.Equal((8f, 12f), (mesh.Vertices[19].x, mesh.Vertices[19].z));

        marks.Remove(Guid.NewGuid());
        Assert.False(marks.Dirty);
        marks.Remove(tree);
        Assert.True(marks.Dirty);
        Assert.Empty(marks.Cells);
    }

    [Fact]
    public void AppliedDoseCoversOneWholeTileAboveTheCorrectLayerOfANonSquareMap()
    {
        var field = new TimberbornGpuFieldRendererPresentation(new object(), new object(), 32, 12, 3)
            { WorkedSoil = [2 * 32 * 12 + 11 * 32 + 7] };
        var mesh = AshOverlayGeometry.Build(field, .125f, debug: false);
        Assert.Equal(16, mesh.Vertices.Length);
        Assert.All(mesh.Layers.Take(12), uv => Assert.Equal(0f, uv.x));
        Assert.All(mesh.Layers.Skip(12), uv => Assert.Equal((1f, 2f), (uv.x, uv.y)));
        Assert.Equal(new[] { (7f, 11f), (8f, 11f), (7f, 12f), (8f, 12f) },
            mesh.Vertices.Skip(12).Select(v => (v.x, v.z)));
        Assert.All(mesh.Vertices.Skip(12), v => Assert.Equal(2.125f, v.y));
        Assert.Equal(new[] { 12, 14, 13, 14, 15, 13 }, mesh.Triangles.Skip(18));
    }

    [Fact]
    public void AshOverlayLayoutTracksGroundChangesIndependentlyOfRotatingBuffers()
    {
        var field = new TimberbornGpuFieldRendererPresentation(new object(), new object(), 32, 12, 3);
        var next = field with { MaterialFieldsBuffer = new object(), TransportFieldsBuffer = new object() };
        Assert.Equal(field.Layout, next.Layout);
        Assert.NotEqual(field.Layout, (field with { GridDepth = 4 }).Layout);
        Assert.NotEqual(field.Layout, (field with { WorkedSoil = [1] }).Layout);
        Assert.NotEqual(field.Layout, (field with { ScorchedSoil = [new(1, 2)] }).Layout);
        var path = field with { PathPatches = [new(1, new(0, 2), true)] };
        Assert.NotEqual(field.Layout, path.Layout);
        Assert.NotEqual(path.Layout, (path with { TransportFieldsBuffer = null }).Layout);
        Assert.Equal(default(AshOverlayLayout), (field with { GridWidth = 0 }).Layout);
    }

    [Fact]
    public void TrimmingFalloutPreservesScorchWorkedSoilAndWorldCoordinates()
    {
        var all = new TimberbornGpuFieldRendererPresentation(new object(), new object(), 4, 3, 5)
        {
            ScorchedSoil = [new(0, 2)],
            WorkedSoil = [59]
        };
        var middle = all with { FalloutLayers = new AshLayers(1, 2) };
        var empty = all with { FalloutLayers = new AshLayers(0, 0) };
        Assert.NotEqual(all.Layout, middle.Layout);
        Assert.NotEqual(middle.Layout, empty.Layout);

        var mesh = AshOverlayGeometry.Build(middle, .125f, false);
        Assert.Equal([0f, 1f, 2f, 4f], mesh.Layers.Chunk(4).Select(q => q[0].y));
        Assert.Equal([2f, 0f, 0f, 1f], mesh.Layers.Chunk(4).Select(q => q[0].x));
        Assert.Equal(1.125f, mesh.Vertices[4].y);
        Assert.Equal(2.125f, mesh.Vertices[8].y);
        Assert.Equal(8, AshOverlayGeometry.Build(empty, .125f, false).Vertices.Length);
        Assert.Equal(28, AshOverlayGeometry.Build(empty, .125f, true).Vertices.Length);
        Assert.Equal(28, AshOverlayGeometry.Build(all, .125f, false).Vertices.Length);
        var bare = empty with { ScorchedSoil = [], WorkedSoil = [] };
        Assert.Empty(AshOverlayGeometry.Build(bare, .125f, false).Triangles);
    }

    [Fact]
    public void UnityAshOverlayMeshUsesTopFacingTriangleWinding()
    {
        var field = new TimberbornGpuFieldRendererPresentation(new object(), new object(), 32, 12, 3);
        var mesh = AshOverlayGeometry.Build(field, .125f, debug: false);
        Assert.Equal(12, mesh.Vertices.Length);
        Assert.Equal(18, mesh.Triangles.Length);
        for (int layer = 0; layer < field.GridDepth; layer++)
        {
            var indices = mesh.Triangles.Skip(layer * 6).Take(6).ToArray();
            Assert.Equal(Enumerable.Range(layer * 4, 4), indices.Distinct().Order());
            for (int i = 0; i < 6; i += 3)
            {
                var a = mesh.Vertices[indices[i]];
                var b = mesh.Vertices[indices[i + 1]];
                var c = mesh.Vertices[indices[i + 2]];
                // Positive Y normal, with each triangle covering half of the map.
                float normalY = (b.z - a.z) * (c.x - a.x) - (b.x - a.x) * (c.z - a.z);
                Assert.Equal(32f * 12, normalY);
            }
            foreach (int i in indices)
            {
                var v = mesh.Vertices[i];
                Assert.Equal(layer + .125f, v.y);
                Assert.Equal((0f, (float)layer), (mesh.Layers[i].x, mesh.Layers[i].y));
                Assert.Equal((v.x / 16, v.z / 16), (mesh.Pattern[i].x, mesh.Pattern[i].y));
                Assert.Equal(0f, mesh.Colors[i].a);
            }
        }
        var debugMesh = AshOverlayGeometry.Build(field, .125f, debug: true);
        Assert.All(debugMesh.Colors, color => Assert.Equal(.42f, color.a));
        Assert.Empty(AshOverlayGeometry.Build(field with { TransportFieldsBuffer = null }, 0, true).Vertices);
        Assert.Equal("wildfire_visual_mac", AshOverlayResources.AshOverlayShaderBundleMac);
        Assert.Contains(AshOverlayResources.AshOverlayMaskTextureResourceName,
            typeof(AshOverlayGeometry).Assembly.GetManifestResourceNames());
    }

    [Fact]
    public void AshOverlayRequiresOnlyTheTwoBoundFieldBuffers()
    {
        // Metal validates every declared input even when no vertex selects its branch.
        var buffers = ReadUnitySource("AshOverlay.shader").Split('\n')
            .Select(line => line.Trim())
            .Where(line => line.StartsWith("StructuredBuffer<", StringComparison.Ordinal))
            .OrderBy(line => line, StringComparer.Ordinal);

        Assert.Equal(new[] { "StructuredBuffer<uint> _AtmosphericFields;", "StructuredBuffer<uint> _CompanionFields;" }, buffers);
    }

    [Fact]
    public void AshOverlayPresentationBindsAtmosphericAshWithoutProjection()
    {
        string rendererSource = ReadTimberbornGpuFieldRendererSource();
        string resources = ReadTimberbornSource("AshOverlayResources.cs");
        string shaderSource = ReadUnitySource("AshOverlay.shader");

        Assert.Contains("object? TransportFieldsBuffer = null", rendererSource, StringComparison.Ordinal);
        Assert.Contains("renderBinding.TransportFieldsBuffer", rendererSource, StringComparison.Ordinal);
        Assert.Contains("Shader.PropertyToID(\"_AtmosphericFields\")", resources, StringComparison.Ordinal);
        Assert.Contains("Shader.PropertyToID(\"_UseAtmosphericAsh\")", resources, StringComparison.Ordinal);
        Assert.Contains("StructuredBuffer<uint> _AtmosphericFields;", shaderSource, StringComparison.Ordinal);
        Assert.Contains("AtmosphericFalloutAshAndContamination", shaderSource, StringComparison.Ordinal);
        Assert.DoesNotContain("for (int scanZ = z + 1; scanZ < _GridDepth; scanZ += 1)", shaderSource, StringComparison.Ordinal);
        Assert.DoesNotContain("projectedAsh = max(projectedAsh, lerp(atmosphericLower, atmosphericUpper, blend.y));", shaderSource, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void PresenterRootActivationKeepsValidDebugOverlayVisible(
        bool debugOverlayEnabled,
        bool expectedActive)
    {
        TimberbornGpuFieldRendererPresentation presentation = new(
            MaterialFieldsBuffer: new object(),
            TransportFieldsBuffer: new object(),
            GridWidth: 4,
            GridHeight: 3,
            GridDepth: 2);

        bool shouldActivate = TimberbornUnityGpuFieldRendererPresenter.ShouldActivateRootForPresentation(
            presentation,
            debugOverlayEnabled);

        Assert.Equal(expectedActive, shouldActivate);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PresenterRootActivationRejectsInvalidPresentationInNormalAndDebugModes(bool debugOverlayEnabled)
    {
        TimberbornGpuFieldRendererPresentation presentation = new(
            MaterialFieldsBuffer: new object(),
            TransportFieldsBuffer: null,
            GridWidth: 4,
            GridHeight: 3,
            GridDepth: 2);

        bool shouldActivate = TimberbornUnityGpuFieldRendererPresenter.ShouldActivateRootForPresentation(
            presentation,
            debugOverlayEnabled);

        Assert.False(shouldActivate);
    }

    [Fact]
    public void CompleteVisualEffectDispatchCanRenderRestoredAshBeforeSimulationTick()
    {
        object visualFieldsBuffer = new();
        object materialFieldsBuffer = new();
        object transportFieldsBuffer = new();
        TimberbornGpuVisualFieldSurface surface = new(new RecordingFireLogSink());
        surface.Bind(new TimberbornGpuVisualFieldSurfaceBinding(
            visualFieldsBuffer,
            transportFieldsBuffer,
            materialFieldsBuffer,
            width: 4,
            height: 3,
            depth: 2,
            cellCount: 24,
            strideBytes: 16,
            channels: TimberbornGpuVisualFieldChannels.All));
        surface.MarkUpdated(37);
        RecordingGpuFieldRendererPresenter presenter = new();
        TimberbornGpuFieldRendererSink renderer = new(
            surface,
            new RecordingFireLogSink(),
            TimberbornGpuFieldRendererOptions.Default,
            presenter);

        renderer.CompleteVisualEffectDispatch(37);

        Assert.Equal(1, presenter.RenderPresentationCallCount);
        Assert.Same(materialFieldsBuffer, presenter.LastPresentation.MaterialFieldsBuffer);
        Assert.Same(transportFieldsBuffer, presenter.LastPresentation.TransportFieldsBuffer);
        Assert.Equal(4, presenter.LastPresentation.GridWidth);
        Assert.Equal(3, presenter.LastPresentation.GridHeight);
        Assert.Equal(2, presenter.LastPresentation.GridDepth);
    }

    [Fact]
    public void FalloutRefreshNoticesTheLastDepositEvenWithNoChangeToFarmPlots()
    {
        var log = new RecordingFireLogSink();
        var surface = new TimberbornGpuVisualFieldSurface(log);
        surface.Bind(new TimberbornGpuVisualFieldSurfaceBinding(
            new object(), new object(), new object(), 4, 3, 2, 24, 16, TimberbornGpuVisualFieldChannels.All));
        var presenter = new RecordingGpuFieldRendererPresenter();
        var renderer = new TimberbornGpuFieldRendererSink(surface, log, TimberbornGpuFieldRendererOptions.Default, presenter);
        var soil = Array.Empty<int>();
        renderer.RefreshSoil(0, soil, initial: true);
        Assert.Null(presenter.LastPresentation.FalloutLayers);
        renderer.RefreshSoil(1, soil, new AshLayers(1, 1));
        renderer.RefreshSoil(2, soil, new AshLayers(1, 1));
        Assert.Equal(2, presenter.RenderPresentationCallCount);
        renderer.RefreshSoil(3, soil, new AshLayers(0, 0));
        Assert.Equal(3, presenter.RenderPresentationCallCount);
        Assert.Empty(AshOverlayGeometry.Build(presenter.LastPresentation, 0, false).Vertices);
        renderer.RefreshSoil(4, soil, new AshLayers(0, 1));
        Assert.Equal(4, AshOverlayGeometry.Build(presenter.LastPresentation, 0, false).Vertices.Length);
    }

    [Fact]
    public void LegacyRuntimeSourcePreparesRestoredPresentationBeforePublishingSession()
    {
        // This checks the call order. Rendered appearance still needs a live check.
        string runtimeSource = ReadTimberbornSource("TimberbornFireRuntime.Legacy.cs");
        int restore = runtimeSource.IndexOf(
            "RestoreLegacyState(_persistence.LoadedSnapshot, damage);", StringComparison.Ordinal);
        int rendererPreparation = runtimeSource.IndexOf("renderer = PrepareRenderer(fireSystem, grid);", StringComparison.Ordinal);
        int fieldPresentation = runtimeSource.IndexOf(
            "_gpuFieldRenderer.RefreshSoil(fireSystem.LastTick ?? 0, _ashFieldService.WorkedSoil, initial: true);", StringComparison.Ordinal);
        int publication = runtimeSource.IndexOf("PublishPreparedSystem(fireSystem,", StringComparison.Ordinal);

        Assert.True(restore >= 0 && restore < rendererPreparation);
        Assert.True(rendererPreparation < fieldPresentation && fieldPresentation < publication);
        Assert.Contains("renderer.SeedSmoothedFieldsFromRestoredBuffers(fireSystem.LastTick ?? 0);",
            ReadTimberbornSource("TimberbornFireRuntime.cs"), StringComparison.Ordinal);
        Assert.DoesNotContain(".OnUpdate();", runtimeSource.Substring(restore, publication - restore), StringComparison.Ordinal);
    }

    [Fact]
    public void RestoredCellsKeepFlamesSeparateFromTransportedSmokeAndAsh()
    {
        uint fire = PackedCell.SetBurningLevel(PackedCell.SetHeat(0, 9), 2);
        uint cloud = new WildfireTransportFieldState(0, 5, 2, 3, 1, false).Pack();
        var fields = TimberbornVisualFieldProjection.Restore([0, fire], [cloud, 0], FireSimParameters.Default);

        Assert.Equal(2, fields.Length);
        Assert.Equal(0f, fields[0].x);
        Assert.Equal(5f / 7, fields[0].y);
        Assert.Equal(3f / 7, fields[0].z);
        Assert.Equal(5f / 7 * .9f, fields[0].w);
        Assert.Equal(.78f, fields[1].x, 5);
        Assert.Equal(0f, fields[1].y);
        Assert.Equal(0f, fields[1].z);
        Assert.Equal(fields[1].x, fields[1].w);
    }

    [Fact]
    public void LegacyCellWithoutTransportStillShowsHotAsh()
    {
        uint ember = PackedCell.SetTerrain(PackedCell.SetHeat(0, 3), 1);
        var fields = TimberbornVisualFieldProjection.Restore([ember], [], FireSimParameters.Default);

        var field = Assert.Single(fields);
        Assert.Equal(0f, field.x);
        Assert.Equal(0f, field.y);
        Assert.Equal(0f, field.z);
        Assert.Equal(.5952f, field.w, 5);
    }

    [Fact]
    public void SourceWiringRestoresVisualFieldsAndPublishesTheRestoredTick()
    {
        string simulatorSource = ReadTimberbornSource("TimberbornComputeFireSimulator.cs");

        Assert.Contains("_visualFields.SetData(TimberbornVisualFieldProjection.Restore(upload.Cells, upload.Transport, parameters));", simulatorSource, StringComparison.Ordinal);
        Assert.Contains("_visualFields.SetData(TimberbornVisualFieldProjection.Restore(cells, transportFields, _parameters));", simulatorSource, StringComparison.Ordinal);
        Assert.Contains("_step.InitializeLegacyBuffers(snapshot.Tick, () =>", simulatorSource, StringComparison.Ordinal);
        Assert.Contains("_visualFieldBindingLifecycle?.MarkUpdated(snapshot.Tick);", simulatorSource, StringComparison.Ordinal);
    }

    [Fact]
    public void RestoredSmoothingKeepsFireAndSmokeButReplacesAshAndVisibility()
    {
        UnityEngine.Vector4[]? readback = null;
        UnityEngine.Vector4[]? uploaded = null;
        TimberbornGpuIndirectFireRenderer.SeedSmoothedFields(3,
            fields =>
            {
                readback = fields;
                fields[0] = new(.75f, .125f, .2f, .8f);
                fields[1] = new(0, .5f, 1, .3f);
                fields[2] = new(0, 0, .9f, 1);
            },
            air =>
            {
                air[0] = new WildfireTransportFieldState(0, 3, 7, 2, 1, true).Pack();
                air[1] = new WildfireTransportFieldState(5, 6, 2, 0, 0, false).Pack();
                air[2] = 0;
            },
            fields => uploaded = fields);

        Assert.Same(readback, uploaded);
        Assert.Collection(uploaded!,
            cell => Assert.Equal((.75f, .125f, 1f, 0f), (cell.x, cell.y, cell.z, cell.w)),
            cell => Assert.Equal((0f, .5f, 2f / 7, 5f / 7), (cell.x, cell.y, cell.z, cell.w)),
            cell => Assert.Equal((0f, 0f, 0f, 0f), (cell.x, cell.y, cell.z, cell.w)));
    }

    [Fact]
    public void IndirectRendererBundleUnloadIsDefensiveDuringUnityTeardown()
    {
        string indirectRenderer = ReadTimberbornSource("TimberbornGpuIndirectFireRenderer.cs");

        Assert.Contains("DisposeGpuResources();\n        UnloadBundle();", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("AssetBundle? bundle = _bundle;", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("_bundle = null;", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("if (bundle == null)", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("bundle.Unload(unloadAllLoadedObjects: true);", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("catch (NullReferenceException exception)", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("catch (MissingReferenceException exception)", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("wildfire_timberborn_effects_bundle_unload_skipped", indirectRenderer, StringComparison.Ordinal);
    }

    [Fact]
    public void GpuFieldRendererClearIsDefensiveDuringUnityTeardown()
    {
        string fieldRenderer = ReadTimberbornSource("AshOverlayResources.cs");

        Assert.Contains("DestroyUnityObject(_root);", fieldRenderer, StringComparison.Ordinal);
        Assert.Contains("DestroyUnityObject(_mesh);", fieldRenderer, StringComparison.Ordinal);
        Assert.Contains("DestroyUnityObject(_material);", fieldRenderer, StringComparison.Ordinal);
        Assert.Contains("UnloadShaderBundle();", fieldRenderer, StringComparison.Ordinal);
        Assert.Contains("DestroyUnityObject(_pathMaterial);", fieldRenderer, StringComparison.Ordinal);
        Assert.Contains("DestroyUnityObject(_ashOverlayMaskTexture);", fieldRenderer, StringComparison.Ordinal);
        Assert.Contains("if (_disposed) return;", fieldRenderer, StringComparison.Ordinal);
        Assert.Contains("UnityEngine.Object.Destroy(target);", fieldRenderer, StringComparison.Ordinal);
        Assert.Contains("bundle.Unload(unloadAllLoadedObjects: true);", fieldRenderer, StringComparison.Ordinal);
        Assert.Contains("catch (NullReferenceException)", fieldRenderer, StringComparison.Ordinal);
        Assert.Contains("catch (MissingReferenceException)", fieldRenderer, StringComparison.Ordinal);
        Assert.Contains("wildfire_timberborn_gpu_field_renderer_clear_skipped", fieldRenderer, StringComparison.Ordinal);
        Assert.Contains("reason=unity_teardown", fieldRenderer, StringComparison.Ordinal);
    }

    [Fact]
    public void GpuFieldRendererClearLogsUnexpectedCleanupExceptionDiagnostics()
    {
        TimberbornGpuVisualFieldSurface surface = new(new RecordingFireLogSink());
        RecordingFireLogSink logSink = new();
        TimberbornGpuFieldRendererSink renderer = new(
            surface,
            logSink,
            TimberbornGpuFieldRendererOptions.Default,
            new ThrowingClearGpuFieldRendererPresenter());

        renderer.Clear();

        string warning = Assert.Single(logSink.WarningMessages);
        Assert.Contains("wildfire_timberborn_gpu_field_renderer_failed", warning, StringComparison.Ordinal);
        Assert.Contains("stage=clear", warning, StringComparison.Ordinal);
        Assert.Contains("message=\"synthetic unexpected clear failure\"", warning, StringComparison.Ordinal);
    }

    [Fact]
    public void CloudDiagnosticsDistinguishCleanSteamFromSmoke()
    {
        var log = new RecordingFireLogSink();
        FireEffectTuning.Log(log);
        Assert.Collection(log.InfoMessages,
            smoke => Assert.StartsWith("wildfire_timberborn_gpu_indirect_renderer_smoke_tuning ", smoke),
            steam => Assert.StartsWith("wildfire_timberborn_gpu_indirect_renderer_steam_tuning " +
                "field_source=atmospheric_fields clean=true contaminated=false ", steam));
    }

    [Fact]
    public void IndirectRendererSourceWiresWindToBothCloudMaterialsAndUsesPlayerSettings()
    {
        string indirectRenderer = ReadTimberbornSource("TimberbornGpuIndirectFireRenderer.cs");
        Assert.Contains("_smokeMaterial!.SetVector(\"_Wind\", cloudWind);", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("_steamMaterial!.SetVector(\"_Wind\", cloudWind);", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("visualSettings.ToGpuIndirectFireRendererOptions()", ReadTimberbornSource("TimberbornFireRuntime.cs"), StringComparison.Ordinal);
    }

    private static string ReadTimberbornGpuFieldRendererSource()
    {
        return ReadTimberbornSource("TimberbornGpuFieldRenderer.cs");
    }

    private static string ReadTimberbornSource(string fileName)
    {
        string path = SelfAndParents(new DirectoryInfo(AppContext.BaseDirectory))
            .Select(directory => Path.Combine(directory.FullName, "src", "Wildfire.Timberborn"))
            .Where(Directory.Exists)
            .SelectMany(directory => Directory.EnumerateFiles(directory, fileName, SearchOption.AllDirectories))
            .First(File.Exists);

        return File.ReadAllText(path);
    }

    private static string ReadUnitySource(string fileName)
    {
        string path = SelfAndParents(new DirectoryInfo(AppContext.BaseDirectory))
            .Select(directory => Path.Combine(
                directory.FullName,
                "src",
                "Wildfire.Unity",
                fileName))
            .First(File.Exists);

        return File.ReadAllText(path);
    }

    private static IEnumerable<DirectoryInfo> SelfAndParents(DirectoryInfo directory)
    {
        return directory.Parent is null
            ? [directory]
            : new[] { directory }.Concat(SelfAndParents(directory.Parent));
    }

    private sealed class RecordingGpuFieldRendererPresenter : ITimberbornGpuFieldRendererPresenter
    {
        public void SetView(float scale, int maxVisibleLevel) { }
        public TimberbornGpuFieldRendererPresenterState State { get; } = new(
            RendererEnabled: true,
            MaterialReady: true);

        public int RenderPresentationCallCount { get; private set; }

        public TimberbornGpuFieldRendererPresentation LastPresentation { get; private set; }

        public TimberbornGpuFieldRendererPresentationResult RenderRegions(
            IReadOnlyList<TimberbornGpuFieldRendererRegionState> regions)
        {
            return TimberbornGpuFieldRendererPresentationResult.Applied;
        }

        public TimberbornGpuFieldRendererPresentationResult RenderPresentation(
            TimberbornGpuFieldRendererPresentation presentation)
        {
            RenderPresentationCallCount++;
            LastPresentation = presentation;
            return TimberbornGpuFieldRendererPresentationResult.Applied;
        }

        public void Clear()
        {
        }
    }

    private sealed class ThrowingClearGpuFieldRendererPresenter : ITimberbornGpuFieldRendererPresenter
    {
        public void SetView(float scale, int maxVisibleLevel) { }
        public TimberbornGpuFieldRendererPresenterState State { get; } = new(
            RendererEnabled: true,
            MaterialReady: true);

        public TimberbornGpuFieldRendererPresentationResult RenderRegions(
            IReadOnlyList<TimberbornGpuFieldRendererRegionState> regions)
        {
            return TimberbornGpuFieldRendererPresentationResult.Applied;
        }

        public TimberbornGpuFieldRendererPresentationResult RenderPresentation(
            TimberbornGpuFieldRendererPresentation presentation)
        {
            return TimberbornGpuFieldRendererPresentationResult.Applied;
        }

        public void Clear()
        {
            throw new InvalidOperationException("synthetic unexpected clear failure");
        }
    }

    private sealed class RecordingFireLogSink : ITimberbornFireLogSink
    {
        public List<string> InfoMessages { get; } = [];

        public List<string> WarningMessages { get; } = [];

        public void Info(string message)
        {
            InfoMessages.Add(message);
        }

        public void Warning(string message)
        {
            WarningMessages.Add(message);
        }
    }
}
