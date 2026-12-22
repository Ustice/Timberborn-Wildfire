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
        Assert.Equal("wildfire_visual_mac", TimberbornUnityGpuFieldRendererPresenter.AshOverlayShaderBundleMac);
        Assert.Contains(TimberbornUnityGpuFieldRendererPresenter.AshOverlayMaskTextureResourceName,
            typeof(AshOverlayGeometry).Assembly.GetManifestResourceNames());
    }

    [Fact]
    public void AshOverlayPresentationBindsAtmosphericAshWithoutProjection()
    {
        string rendererSource = ReadTimberbornGpuFieldRendererSource();
        string shaderSource = ReadUnitySource("AshOverlay.shader");

        Assert.Contains("object? TransportFieldsBuffer = null", rendererSource, StringComparison.Ordinal);
        Assert.Contains("renderBinding.TransportFieldsBuffer", rendererSource, StringComparison.Ordinal);
        Assert.Contains("Shader.PropertyToID(\"_AtmosphericFields\")", rendererSource, StringComparison.Ordinal);
        Assert.Contains("Shader.PropertyToID(\"_UseAtmosphericAsh\")", rendererSource, StringComparison.Ordinal);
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
    public void LegacyRuntimeSourcePreparesRestoredPresentationBeforePublishingSession()
    {
        // This checks the call order. Rendered appearance still needs a live check.
        string runtimeSource = ReadTimberbornSource("TimberbornFireRuntime.Legacy.cs");
        int restore = runtimeSource.IndexOf(
            "RestoreLegacyState(_persistence.LoadedSnapshot, damage);", StringComparison.Ordinal);
        int rendererPreparation = runtimeSource.IndexOf("renderer = PrepareRenderer(fireSystem, grid);", StringComparison.Ordinal);
        int fieldPresentation = runtimeSource.IndexOf(
            "_gpuFieldRenderer.RefreshSoil(fireSystem.LastTick ?? 0, _ashFieldService.WorkedSoil, initial: true);", StringComparison.Ordinal);
        int publication = runtimeSource.IndexOf("_fireSystem = fireSystem;", StringComparison.Ordinal);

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
    public void IndirectRendererSeedsSmoothedFieldsFromRestoredBuffers()
    {
        string indirectRenderer = ReadTimberbornSource("TimberbornGpuIndirectFireRenderer.cs");

        Assert.Contains("public void SeedSmoothedFieldsFromRestoredBuffers(uint tick)", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("_simulator.VisualFieldsBuffer.GetData(visualFields);", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("_simulator.CurrentAtmosphericFieldsBuffer.GetData(atmosphericFields);", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("WildfireTransportFieldState atmospheric = WildfireTransportFieldState.Unpack(atmosphericFields[index]);", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("atmospheric.SmokeContamination / 7f", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("atmospheric.Steam / 7f", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("_smoothedFieldsBuffer!.SetData(smoothedFields);", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("wildfire_timberborn_gpu_indirect_renderer_seeded", indirectRenderer, StringComparison.Ordinal);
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
        string fieldRenderer = ReadTimberbornGpuFieldRendererSource();

        Assert.Contains("DestroyUnityObject(ref _root);", fieldRenderer, StringComparison.Ordinal);
        Assert.Contains("DestroyUnityObject(ref _mesh);", fieldRenderer, StringComparison.Ordinal);
        Assert.Contains("DestroyUnityObject(ref _material);", fieldRenderer, StringComparison.Ordinal);
        Assert.Contains("UnloadShaderBundle();", fieldRenderer, StringComparison.Ordinal);
        Assert.Contains("T? target = unityObject;\n        unityObject = null;", fieldRenderer, StringComparison.Ordinal);
        Assert.Contains("UnityEngine.Object.Destroy(target);", fieldRenderer, StringComparison.Ordinal);
        Assert.Contains("bundle.Unload(unloadAllLoadedObjects: true);", fieldRenderer, StringComparison.Ordinal);
        Assert.Contains("catch (NullReferenceException)", fieldRenderer, StringComparison.Ordinal);
        Assert.Contains("catch (MissingReferenceException)", fieldRenderer, StringComparison.Ordinal);
        Assert.Contains("wildfire_timberborn_gpu_field_renderer_clear_skipped", fieldRenderer, StringComparison.Ordinal);
        Assert.Contains("reason=unity_teardown", fieldRenderer, StringComparison.Ordinal);
    }

    [Fact]
    public void GpuFieldRendererClearSkippedLogDoesNotIncludeExceptionTokens()
    {
        string fieldRenderer = ReadTimberbornGpuFieldRendererSource();

        Assert.Contains(
            "\"wildfire_timberborn_gpu_field_renderer_clear_skipped \" +\n            \"reason=unity_teardown\"",
            fieldRenderer,
            StringComparison.Ordinal);
        Assert.DoesNotContain("reason=unity_teardown exception=", fieldRenderer, StringComparison.Ordinal);
        Assert.DoesNotContain("reason=unity_teardown\" +\n            $\"message=", fieldRenderer, StringComparison.Ordinal);
        Assert.DoesNotContain("Object reference not set to an instance of an object.", fieldRenderer, StringComparison.Ordinal);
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
    public void FireSimKeepsDynamicAshOutOfCompanionFields()
    {
        string source = ReadUnitySource("FireSim.compute");

        Assert.Contains("bool IsEntityMaterial(uint companion)", source, StringComparison.Ordinal);
        Assert.Contains("bool IsAshLandingSurface(uint companion, uint3 coordinate)", source, StringComparison.Ordinal);
        Assert.Contains("bool IsAshLandingSurfaceForCell(uint cell, uint companion, uint3 coordinate)", source, StringComparison.Ordinal);
        Assert.Contains("materialClass == 2u ||", source, StringComparison.Ordinal);
        Assert.Contains("materialClass == 3u ||", source, StringComparison.Ordinal);
        Assert.Contains("materialClass == 4u ||", source, StringComparison.Ordinal);
        Assert.Contains("materialClass == 5u ||", source, StringComparison.Ordinal);
        Assert.Contains("materialClass == 6u ||", source, StringComparison.Ordinal);
        Assert.Contains("materialClass == 7u;", source, StringComparison.Ordinal);
        Assert.Contains("if (CompanionMaterialClass(companion) == 1u)", source, StringComparison.Ordinal);
        Assert.Contains("return CompanionMaterialClass(belowCompanion) != CompanionMaterialClass(companion);", source, StringComparison.Ordinal);
        Assert.Contains("return Terrain(cell) == 1u || IsAshLandingSurface(companion, coordinate);", source, StringComparison.Ordinal);
        Assert.DoesNotContain("CompanionFields[index] = companion;", source, StringComparison.Ordinal);
        Assert.DoesNotContain("uint companion = UpdateCompanionAsh(CompanionFields[index], id, oldCell, newCell, atmospheric);", source, StringComparison.Ordinal);
    }

    [Fact]
    public void FireSimFallsNewAshSourcesOffUnsupportedCells()
    {
        string source = ReadUnitySource("FireSim.compute");

        Assert.Contains("uint AshSourceAmount(uint oldCell, uint newCell, uint oldAtmospheric)", source, StringComparison.Ordinal);
        Assert.Contains("uint localAshSource = AshSourceAmount(oldCell, newCell, oldAtmospheric);", source, StringComparison.Ordinal);
        Assert.Contains("uint aboveAshSource = AshSourceAmount(aboveOldCell, aboveNewCell, aboveAtmospheric);", source, StringComparison.Ordinal);
        Assert.Contains("if (!IsAshLandingSurfaceForCell(aboveNewCell, aboveCompanion, aboveCoordinate))", source, StringComparison.Ordinal);
        Assert.Contains("uint fallingAsh = max(AtmosphericAsh(aboveAtmospheric), aboveAshSource);", source, StringComparison.Ordinal);
        Assert.Contains("ash = max(ash, isAshLandingSurface ? localAshSource : 0u);", source, StringComparison.Ordinal);
        Assert.DoesNotContain("ash = max(ash, ashSource);", source, StringComparison.Ordinal);
    }

    [Fact]
    public void FireSimDoesNotPerformInlineWaterAshWashout()
    {
        string source = ReadUnitySource("FireSim.compute");

        Assert.Contains("uint ApplyAshChange(uint atmospheric, FireSimChangeGpu change)", source, StringComparison.Ordinal);
        Assert.Contains("uint removeAsh = (change.AddFields >> 10) & 0x3u;", source, StringComparison.Ordinal);
        Assert.DoesNotContain("Water(newCell) > 0u && ash > 0u && (Tick & 63u) == 0u", source, StringComparison.Ordinal);
        Assert.DoesNotContain("ash -= 1u;", source, StringComparison.Ordinal);
    }

    [Fact]
    public void FireSimTaintableMaterialsCanEmitContaminatedSmokeFromSoilContamination()
    {
        string source = ReadUnitySource("FireSim.compute");

        Assert.Contains("uint CompanionSoilContamination(uint companion)", source, StringComparison.Ordinal);
        Assert.Contains("return (companion >> 25) & 0x7u;", source, StringComparison.Ordinal);
        Assert.Contains("sourceContamination == 0u && contaminationBehavior == 1u", source, StringComparison.Ordinal);
        Assert.Contains("sourceContamination = CompanionSoilContamination(companion);", source, StringComparison.Ordinal);
        Assert.Contains("AddSmokeContribution(smokeTotal, smokeContaminationWeightedTotal, smokeSource, sourceContamination);", source, StringComparison.Ordinal);
    }

    [Fact]
    public void FireSimGathersSmokeFromTheSameRouteUsedForRetention()
    {
        string source = ReadUnitySource("FireSim.compute");

        Assert.Contains("float SmokeMoveProbability(uint sourceSmoke)", source, StringComparison.Ordinal);
        Assert.Contains("return saturate(0.08f + ((float)sourceSmoke * 0.018f) + (EffectiveWindStrength() * 0.07f));", source, StringComparison.Ordinal);
        Assert.Contains("float SmokeWindBias(float directionX, float directionY)", source, StringComparison.Ordinal);
        Assert.Contains("float directionalBias = lerp(0.03f, 5.0f, saturate((alignment + 1.0f) * 0.5f));", source, StringComparison.Ordinal);
        Assert.Contains("float AtmosphericWindAdvectionProbability(uint sourceAmount, float directionX, float directionY, int verticalOffset)", source, StringComparison.Ordinal);
        Assert.Contains("float alignment = saturate((directionX * WindDirectionX) + (directionY * WindDirectionY));", source, StringComparison.Ordinal);
        Assert.Contains("float lift = saturate((strength - 0.55f) * 2.2222223f);", source, StringComparison.Ordinal);
        Assert.Contains("float settling = saturate((0.35f - strength) * 2.857143f);", source, StringComparison.Ordinal);
        Assert.Contains("uint AtmosphericWindAdvectionTravelAmount(uint sourceAmount, uint distance)", source, StringComparison.Ordinal);
        Assert.Contains("bool AtmosphericWindAdvectionRollPasses(uint sourceIndex, uint sourceAmount, float directionX, float directionY, int verticalOffset, uint salt)", source, StringComparison.Ordinal);
        Assert.Contains("bool SmokeSourceChoosesTarget(uint3 sourceCoordinate, uint3 targetCoordinate, uint sourceSmoke)", source, StringComparison.Ordinal);
        Assert.Contains("return SmokeSourceChoosesTarget(sourceCoordinate, targetCoordinate, sourceSteam) ? 1u : 0u;", source, StringComparison.Ordinal);
        Assert.Contains("uint movedOut = SmokeMoveRollPasses(sourceIndex, sourceSteam, SmokeMoveWeightTotal(sourceCoordinate)) ? 1u : 0u;", source, StringComparison.Ordinal);
        Assert.DoesNotContain("SteamMoveWeightTotal", source, StringComparison.Ordinal);
        Assert.DoesNotContain("SteamSourceChoosesTarget", source, StringComparison.Ordinal);
        Assert.Contains("TransportSmoke(smokeTotal, smokeContaminationWeightedTotal, coordinate, oldAtmospheric);", source, StringComparison.Ordinal);
        Assert.Contains("SmokeDestination(coordinate, drift, amount) == ToIndex(coordinate)", source, StringComparison.Ordinal);
        Assert.Contains("SmokeDestination(source, drift, amount) == ToIndex(coordinate)", source, StringComparison.Ordinal);
        Assert.Contains("MixedSmokeContamination(coordinate, air, amount)", source, StringComparison.Ordinal);
        Assert.Contains("float baseWeight = hasHorizontalDrift", source, StringComparison.Ordinal);
        Assert.Contains("? lerp(0.15f, 1.15f, strength)", source, StringComparison.Ordinal);
        Assert.Contains("? lerp(0.62f, 0.12f, strength)", source, StringComparison.Ordinal);
        Assert.Contains("bool TrySmokeMoveOffset(uint3 sourceCoordinate, int3 offset, out uint3 targetCoordinate)", source, StringComparison.Ordinal);
        Assert.Contains("float SmokeMoveOffsetSinkWeight(int3 offset)", source, StringComparison.Ordinal);
        Assert.Contains("for (int z = -1; z <= 1; z++)", source, StringComparison.Ordinal);
        Assert.Contains("return SmokeDirectionWeight((float)dx / length, (float)dy / length, diagonal, dz > 0, dz < 0);", source, StringComparison.Ordinal);
        Assert.DoesNotContain("illegalUpDiagonal", source, StringComparison.Ordinal);
        Assert.Contains("bool IsSmokeMoveTargetOpen(uint3 targetCoordinate)", source, StringComparison.Ordinal);
        Assert.Contains("return Terrain(CurrentCells[ToIndex(targetCoordinate)]) == 0u;", source, StringComparison.Ordinal);
        Assert.Contains("float AddSmokeMoveSinkCandidate(float total, float directionX, float directionY, bool diagonal, bool upward)", source, StringComparison.Ordinal);
        Assert.Contains("void SkipSmokeMoveSink(inout float cursor, float directionX, float directionY, bool diagonal, bool upward)", source, StringComparison.Ordinal);
        Assert.Contains("uint DilutedSmokeContamination(uint smokeTotal, uint contaminationWeightedTotal)", source, StringComparison.Ordinal);
        Assert.Contains("smokeTotal += smokeContribution;", source, StringComparison.Ordinal);
        Assert.Contains("contaminationWeightedTotal += smokeContribution * contamination;", source, StringComparison.Ordinal);
        Assert.DoesNotContain("smokeContamination = max(smokeContamination", source, StringComparison.Ordinal);
    }

    [Fact]
    public void FireSimTransportsCleanSteamWithoutContaminationLane()
    {
        string source = ReadUnitySource("FireSim.compute");

        Assert.Contains("uint SteamSourceFromMoistureAndHeat(uint cell)", source, StringComparison.Ordinal);
        Assert.Contains("uint SteamMoveAmount(uint3 sourceCoordinate, uint3 targetCoordinate)", source, StringComparison.Ordinal);
        Assert.Contains("uint sourceSteam = DecayBy(AtmosphericSteam(NeighborAtmospheric(sourceCoordinate)), 2u);", source, StringComparison.Ordinal);
        Assert.Contains("uint SteamMovedOutAmount(uint3 sourceCoordinate)", source, StringComparison.Ordinal);
        Assert.Contains("steam = steam > movedOutSteam ? steam - movedOutSteam : 0u;", source, StringComparison.Ordinal);
        Assert.Contains("void AddMovedSteamContribution(inout uint steam, uint3 sourceCoordinate, uint3 targetCoordinate)", source, StringComparison.Ordinal);
        Assert.Contains("steam += SteamMoveAmount(sourceCoordinate, targetCoordinate);", source, StringComparison.Ordinal);
        Assert.Contains("AddMovedSteamContribution(", source, StringComparison.Ordinal);
        Assert.Contains("uint SteamWindMovedOutContribution(", source, StringComparison.Ordinal);
        Assert.Contains("movedOut += SteamWindMovedOutContribution(sourceCoordinate, sourceSteam, sourceIndex, int3(0, 0, -1), 0.0f, 0.0f, 1u, 0x5e2a6d51u);", source, StringComparison.Ordinal);
        Assert.Contains("void AddWindAdvectedSteamContributions(inout uint steam, uint3 targetCoordinate)", source, StringComparison.Ordinal);
        Assert.Contains("AddWindAdvectedSteamContribution(steam, targetCoordinate, int3(-2, 0, -1), 1.0f, 0.0f, 2u, 0x5e2a6d56u);", source, StringComparison.Ordinal);
        Assert.Contains("AddWindAdvectedSteamContributions(steam, coordinate);", source, StringComparison.Ordinal);
        Assert.Contains("Steam: atmospheric.Steam / 7f", ReadTimberbornSource("TimberbornGpuVisualFieldDataReader.cs"), StringComparison.Ordinal);
        Assert.DoesNotContain("SteamContamination", source, StringComparison.Ordinal);
        Assert.DoesNotContain("ToxicSteam", source, StringComparison.Ordinal);
        Assert.DoesNotContain("contaminated steam", source, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SmokeAndSteamRenderersUseReleasePuffTuning()
    {
        string cloudShader = ReadUnitySource("WildfireCloud.shader");
        string ashOverlayShader = ReadUnitySource("AshOverlay.shader");
        string indirectRenderer = ReadTimberbornSource("TimberbornGpuIndirectFireRenderer.cs");

        Assert.Contains("_MaxOpacity     (\"Max Opacity\",               Range(0, 1)) = 0.62", cloudShader, StringComparison.Ordinal);
        Assert.Contains("Smoke: _PuffsPerCell staggered puffs per cell", cloudShader, StringComparison.Ordinal);
        Assert.Contains("float CloudNoise(float2 p)", cloudShader, StringComparison.Ordinal);
        Assert.Contains("worldPos.xz += jitter;", cloudShader, StringComparison.Ordinal);
        Assert.DoesNotContain("sphereShade", cloudShader, StringComparison.Ordinal);
        Assert.Contains("private const int SmokePuffsPerCell  = 8;", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("private const float SmokeRadius = 1.38f;", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("private const float SmokeHeightOffset = 3.55f;", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("private const float SmokeMaxOpacity = 0.74f;", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("private const int SteamPuffsPerCell  = 8;", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("private const float SteamColorRed = 0.92f;", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("private const float SteamColorGreen = 0.98f;", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("private const float SteamColorBlue = 1.0f;", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("private const float SteamRadius = 1.18f;", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("private const float SteamHeightOffset = 0.08f;", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("private const float SteamMaxHeight = 2.85f;", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("private const float SteamMaxOpacity = 0.72f;", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("(uint)(VertsPerCloud * SmokePuffsPerCell)", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("(uint)(VertsPerCloud * SteamPuffsPerCell)", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("_smokeMaterial.SetColor(\"_BaseColor\",   new Color(0.34f, 0.35f, 0.34f));", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("_smokeMaterial.SetFloat(\"_Radius\",        SmokeRadius);", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("_smokeMaterial.SetFloat(\"_HeightOffset\",  SmokeHeightOffset);", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("_smokeMaterial.SetFloat(\"_MaxOpacity\",    Math.Clamp(SmokeMaxOpacity * _options.VisualIntensityScale, 0f, 1f));", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("_smokeMaterial.SetFloat(\"_PuffsPerCell\",  (float)SmokePuffsPerCell);", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("new Color(SteamColorRed, SteamColorGreen, SteamColorBlue)", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("_steamMaterial.SetFloat(\"_Radius\",        SteamRadius);", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("_steamMaterial.SetFloat(\"_HeightOffset\",  SteamHeightOffset);", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("_steamMaterial.SetFloat(\"_MaxSteamHeight\", SteamMaxHeight);", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("_steamMaterial.SetFloat(\"_MaxOpacity\",    Math.Clamp(SteamMaxOpacity * _options.VisualIntensityScale, 0f, 1f));", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("_smokeMaterial!.SetVector(\"_Wind\", cloudWind);", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("_steamMaterial!.SetVector(\"_Wind\", cloudWind);", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("wildfire_timberborn_gpu_indirect_renderer_smoke_tuning", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("wildfire_timberborn_gpu_indirect_renderer_steam_tuning", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("field_source=atmospheric_fields clean=true contaminated=false", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("visualSettings.ToGpuIndirectFireRendererOptions()", ReadTimberbornSource("TimberbornFireRuntime.cs"), StringComparison.Ordinal);
        Assert.Contains("float orderedSlot = (float)puffSlot", cloudShader, StringComparison.Ordinal);
        Assert.Contains("float slotActivation = smoothstep(slotThreshold", cloudShader, StringComparison.Ordinal);
        Assert.Contains(": saturate(intensity * 1.35);", cloudShader, StringComparison.Ordinal);
        Assert.Contains("float slotThreshold = saturate(lerp(0.0, 0.46, orderedSlot)", cloudShader, StringComparison.Ordinal);
        Assert.Contains("float smokeBreakup = smoothstep(0.34, 0.92, noise);", cloudShader, StringComparison.Ordinal);
        Assert.Contains("float smokePhase = frac(_Time.y", cloudShader, StringComparison.Ordinal);
        Assert.Contains("float smokeAngle = seedC * 6.2831853", cloudShader, StringComparison.Ordinal);
        Assert.Contains("float contaminationStrength = saturate(i.contam);", cloudShader, StringComparison.Ordinal);
        Assert.Contains("jitter += windDir * windStrength", cloudShader, StringComparison.Ordinal);
        Assert.Contains("private const float SmokeUpSpeed  = 2.8f;", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("private const float SmokeDownSpeed = 0.72f;", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("_smoothingShader.SetFloat( \"_SmokeDownSpeed\",SmokeDownSpeed);", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("private const float SteamUpSpeed  = 3.10f;", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("private const float SteamDownSpeed = 0.70f;", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("_smoothingShader.SetFloat( \"_SteamUpSpeed\",  SteamUpSpeed);", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("_smoothingShader.SetFloat( \"_SteamDownSpeed\",SteamDownSpeed);", indirectRenderer, StringComparison.Ordinal);
        Assert.Contains("float puffPhase = frac(_Time.y * 0.18", cloudShader, StringComparison.Ordinal);
        Assert.Contains("jitter += windDir * windStrength * puffPhase * 0.18;", cloudShader, StringComparison.Ordinal);
        Assert.Contains("lerp(0.34, 0.82, intensity)", ashOverlayShader, StringComparison.Ordinal);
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
