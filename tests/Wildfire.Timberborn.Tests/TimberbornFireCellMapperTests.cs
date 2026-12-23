using Wildfire.Core;

namespace Wildfire.Core.Tests;

public sealed class TimberbornFireCellMapperTests
{
    [Fact]
    public void CreateInitialCellsMapsSourcesByGridIndex()
    {
        FireGrid grid = new(3, 2, 1);
        TimberbornFireCellMapper mapper = new();
        TimberbornTerrainAdapter terrainAdapter = new();
        TimberbornResourceAdapter resourceAdapter = new();
        TimberbornWaterAdapter waterAdapter = new();

        ushort[] cells = mapper.CreateInitialCells(
            grid,
            [
                terrainAdapter.CreateSource(0, 0, 0, isSolid: true),
                resourceAdapter.CreateSource(1, 0, 0, fuel: 9, flammability: 3, TimberbornResourceKind.Vegetation),
                waterAdapter.CreateSource(1, 0, 0, water: 2),
            ]);

        Assert.Equal(PackedCell.Pack(fuel: 0, heat: 0, flammability: 0, water: 0, terrain: 1, burningLevel: 0), cells[0]);
        Assert.Equal(PackedCell.Pack(fuel: 9, heat: 0, flammability: 3, water: 2, terrain: 1, burningLevel: 0), cells[1]);
        Assert.Equal(TimberbornFireCellMapper.EmptyCell, cells[2]);
    }

    [Fact]
    public void CreateInitialCellsUsesDeterministicMaterialBands()
    {
        FireGrid grid = new(5, 1, 1);
        TimberbornFireCellMapper mapper = new();
        TimberbornTerrainAdapter terrainAdapter = new();
        TimberbornResourceAdapter resourceAdapter = new();
        TimberbornBuildingAdapter buildingAdapter = new();

        ushort[] cells = mapper.CreateInitialCells(
            grid,
            [
                terrainAdapter.CreateSource(0, 0, 0, isSolid: true),
                resourceAdapter.CreateStockpileResourceSource(1, 0, 0),
                resourceAdapter.CreateVegetationSource(2, 0, 0),
                buildingAdapter.CreateWoodLikeSource(3, 0, 0),
                buildingAdapter.CreateNonBurnableSource(4, 0, 0),
            ]);

        Assert.Equal(PackedCell.Pack(fuel: 0, heat: 0, flammability: 0, water: 0, terrain: 1, burningLevel: 0), cells[0]);
        Assert.Equal(PackedCell.Pack(fuel: 8, heat: 0, flammability: 2, water: 0, terrain: 1, burningLevel: 0), cells[1]);
        Assert.Equal(PackedCell.Pack(fuel: 10, heat: 0, flammability: 3, water: 0, terrain: 1, burningLevel: 0), cells[2]);
        Assert.Equal(PackedCell.Pack(fuel: 15, heat: 0, flammability: 1, water: 0, terrain: 1, burningLevel: 0), cells[3]);
        Assert.Equal(PackedCell.Pack(fuel: 0, heat: 0, flammability: 0, water: 0, terrain: 1, burningLevel: 0), cells[4]);
    }

    [Fact]
    public void TreeStumpNamesStayOutOfBurnableTreeFuelImport()
    {
        FireGrid grid = new(5, 1, 1);
        TimberbornFireCellMapper mapper = new();
        TimberbornResourceAdapter resourceAdapter = new();
        string[] treeCandidates =
        [
            "Pine",
            "PineMatureStump",
            "Oak#Leftover",
        ];
        TimberbornCellSource[] treeSources = treeCandidates
            .Select((name, index) => new { Name = name, Index = index })
            .Where(candidate => TimberbornNaturalResourceNameClassifier.IsTreeName(candidate.Name))
            .Select(candidate => resourceAdapter.CreateTreeSource(candidate.Index, 0, 0, candidate.Name))
            .Append(resourceAdapter.CreateCropSource(3, 0, 0, "Corn"))
            .Append(resourceAdapter.CreateVegetationSource(4, 0, 0))
            .ToArray();

        ushort[] cells = mapper.CreateInitialCells(grid, treeSources);
        WildfireMaterialField[] materialFields = mapper.CreateMaterialFields(grid, treeSources);

        Assert.True(TimberbornNaturalResourceNameClassifier.IsTreeName("Pine"));
        Assert.True(TimberbornNaturalResourceNameClassifier.IsTreeStumpName("PineMatureStump"));
        Assert.True(TimberbornNaturalResourceNameClassifier.IsTreeStumpName("Oak#Leftover"));
        Assert.Equal(PackedCell.Pack(fuel: 8, heat: 0, flammability: 3, water: 0, terrain: 1, burningLevel: 0), cells[0]);
        Assert.Equal(TimberbornFireCellMapper.EmptyCell, cells[1]);
        Assert.Equal(TimberbornFireCellMapper.EmptyCell, cells[2]);
        Assert.Equal(PackedCell.Pack(fuel: 2, heat: 0, flammability: 3, water: 0, terrain: 1, burningLevel: 0), cells[3]);
        Assert.Equal(PackedCell.Pack(fuel: 10, heat: 0, flammability: 3, water: 0, terrain: 1, burningLevel: 0), cells[4]);
        Assert.Equal(WildfireMaterialClass.Tree, materialFields[0].State.MaterialClass);
        Assert.Equal(WildfireMaterialClass.Empty, materialFields[1].State.MaterialClass);
        Assert.Equal(WildfireMaterialClass.Empty, materialFields[2].State.MaterialClass);
        Assert.Equal(WildfireMaterialClass.Crop, materialFields[3].State.MaterialClass);
        Assert.Equal(WildfireMaterialClass.Vegetation, materialFields[4].State.MaterialClass);
    }

    [Fact]
    public void CreateMappedCellsIsDeterministicAcrossSourceOrder()
    {
        FireGrid grid = new(2, 2, 1);
        TimberbornFireCellMapper mapper = new();
        TimberbornTerrainAdapter terrainAdapter = new();
        TimberbornBuildingAdapter buildingAdapter = new();
        TimberbornResourceAdapter resourceAdapter = new();
        TimberbornWaterAdapter waterAdapter = new();
        TimberbornCellSource[] orderedSources =
        [
            terrainAdapter.CreateSource(0, 0, 0, isSolid: true, wetness: 1),
            resourceAdapter.CreateSource(0, 0, 0, fuel: 4, flammability: 2, TimberbornResourceKind.StockpileResource),
            buildingAdapter.CreateSource(0, 0, 0, fuel: 12, flammability: 1 ),
            waterAdapter.CreateSource(0, 0, 0, water: 3),
            resourceAdapter.CreateSource(1, 1, 0, fuel: 8, flammability: 3, TimberbornResourceKind.Vegetation),
        ];
        TimberbornCellSource[] reversedSources = orderedSources.Reverse().ToArray();

        IReadOnlyList<TimberbornMappedCell> ordered = mapper.CreateMappedCells(grid, orderedSources);
        IReadOnlyList<TimberbornMappedCell> reversed = mapper.CreateMappedCells(grid, reversedSources);

        Assert.Equal(ordered, reversed);
        Assert.Equal(
            new TimberbornMappedCell(
                0,
                PackedCell.Pack(fuel: 12, heat: 0, flammability: 1, water: 3, terrain: 1, burningLevel: 0)),
            ordered[0]);
        Assert.Equal(
            new TimberbornMappedCell(
                3,
                PackedCell.Pack(fuel: 8, heat: 0, flammability: 3, water: 0, terrain: 1, burningLevel: 0)),
            ordered[1]);
    }

    [Theory]
    [InlineData("building")]
    [InlineData("resource")]
    public void CreateMappedCellsOverlaysTerrainWetnessOnSelectedMaterial(string selectedMaterial)
    {
        FireGrid grid = new(1, 1, 1);
        TimberbornFireCellMapper mapper = new();
        TimberbornTerrainAdapter terrainAdapter = new();
        TimberbornBuildingAdapter buildingAdapter = new();
        TimberbornResourceAdapter resourceAdapter = new();
        TimberbornCellSource materialSource = selectedMaterial == "building"
            ? buildingAdapter.CreateSource(0, 0, 0, fuel: 11, flammability: 2 )
            : resourceAdapter.CreateSource(0, 0, 0, fuel: 7, flammability: 3, TimberbornResourceKind.Vegetation);
        ushort expectedCell = selectedMaterial == "building"
            ? PackedCell.Pack(fuel: 11, heat: 0, flammability: 2, water: 2, terrain: 1, burningLevel: 0)
            : PackedCell.Pack(fuel: 7, heat: 0, flammability: 3, water: 2, terrain: 1, burningLevel: 0);

        IReadOnlyList<TimberbornMappedCell> cells = mapper.CreateMappedCells(
            grid,
            [
                terrainAdapter.CreateSource(0, 0, 0, isSolid: true, wetness: 2),
                materialSource,
            ]);

        TimberbornMappedCell cell = Assert.Single(cells);
        Assert.Equal(new TimberbornMappedCell(0, expectedCell), cell);
    }

    [Fact]
    public void CreateMappedCellsPrioritizesNonBurnableBuildingWithoutFuel()
    {
        FireGrid grid = new(1, 1, 1);
        TimberbornFireCellMapper mapper = new();
        TimberbornTerrainAdapter terrainAdapter = new();
        TimberbornBuildingAdapter buildingAdapter = new();
        TimberbornResourceAdapter resourceAdapter = new();
        TimberbornWaterAdapter waterAdapter = new();

        TimberbornMappedCell cell = Assert.Single(mapper.CreateMappedCells(
            grid,
            [
                terrainAdapter.CreateSource(0, 0, 0, isSolid: true, wetness: 1),
                resourceAdapter.CreateVegetationSource(0, 0, 0),
                buildingAdapter.CreateNonBurnableSource(0, 0, 0),
                waterAdapter.CreateSource(0, 0, 0, water: 2),
            ]));

        Assert.Equal(
            new TimberbornMappedCell(
                0,
                PackedCell.Pack(fuel: 0, heat: 0, flammability: 0, water: 2, terrain: 1, burningLevel: 0)),
            cell);
    }

    [Fact]
    public void CreateMappedCellsAddsStoredGoodFuelToStorageBuildingFuel()
    {
        FireGrid grid = new(1, 1, 1);
        TimberbornFireCellMapper mapper = new();
        TimberbornBuildingAdapter buildingAdapter = new();
        TimberbornResourceAdapter resourceAdapter = new();

        TimberbornMappedCell cell = Assert.Single(mapper.CreateMappedCells(
            grid,
            [
                buildingAdapter.CreateBuildingSource(0, 0, 0, "SmallWarehouse.Folktails"),
                resourceAdapter.CreateStockpileResourceSource(0, 0, 0, "Log"),
            ]));

        Assert.Equal(
            new TimberbornMappedCell(
                0,
                PackedCell.Pack(fuel: 4, heat: 0, flammability: 1, water: 0, terrain: 1, burningLevel: 0)),
            cell);
    }

    [Fact]
    public void CreateMappedCellsClampsStoredGoodFuelAddedToStorageBuilding()
    {
        FireGrid grid = new(1, 1, 1);
        TimberbornFireCellMapper mapper = new();
        TimberbornBuildingAdapter buildingAdapter = new();
        TimberbornResourceAdapter resourceAdapter = new();

        TimberbornMappedCell cell = Assert.Single(mapper.CreateMappedCells(
            grid,
            [
                buildingAdapter.CreateBuildingSource(0, 0, 0, "LargeWarehouse.Folktails"),
                resourceAdapter.CreateStockpileResourceSource(0, 0, 0, "Log"),
            ]));

        Assert.Equal(
            new TimberbornMappedCell(
                0,
                PackedCell.Pack(fuel: 15, heat: 0, flammability: 2, water: 0, terrain: 1, burningLevel: 0)),
            cell);
    }

    [Fact]
    public void CreateMappedCellsClampsWetCellsWithoutOverwritingMaterial()
    {
        FireGrid grid = new(1, 1, 1);
        TimberbornFireCellMapper mapper = new();
        TimberbornTerrainAdapter terrainAdapter = new();
        TimberbornBuildingAdapter buildingAdapter = new();
        TimberbornWaterAdapter waterAdapter = new();

        TimberbornMappedCell cell = Assert.Single(mapper.CreateMappedCells(
            grid,
            [
                terrainAdapter.CreateSource(0, 0, 0, isSolid: true, wetness: 9),
                buildingAdapter.CreateWoodLikeSource(0, 0, 0),
                waterAdapter.CreateSource(0, 0, 0, water: 1),
            ]));

        Assert.Equal(
            new TimberbornMappedCell(
                0,
                PackedCell.Pack(fuel: 15, heat: 0, flammability: 1, water: 3, terrain: 1, burningLevel: 0)),
            cell);
    }

    [Theory]
    [InlineData(-1f, 0)]
    [InlineData(0f, 0)]
    [InlineData(3.999f, 0)]
    [InlineData(4f, 1)]
    [InlineData(7.999f, 1)]
    [InlineData(8f, 2)]
    [InlineData(11.999f, 2)]
    [InlineData(12f, 3)]
    [InlineData(15.999f, 3)]
    [InlineData(16f, 3)]
    [InlineData(99f, 3)]
    [InlineData(float.NaN, 0)]
    [InlineData(float.NegativeInfinity, 0)]
    [InlineData(float.PositiveInfinity, 3)]
    public void TerrainAdapterQuantizesSoilMoistureToPackedWaterBand(float soilMoisture, int expectedWater)
    {
        Assert.Equal((byte)expectedWater, TimberbornTerrainAdapter.QuantizeSoilMoisture(soilMoisture));
    }

    [Theory]
    [InlineData(0.0f, false, 0)]
    [InlineData(0.0f, true, 0)]
    [InlineData(0.05f, false, 0)]
    [InlineData(0.05f, true, 1)]
    [InlineData(0.2f, true, 2)]
    [InlineData(0.45f, true, 4)]
    [InlineData(0.9f, true, 7)]
    [InlineData(9.0f, true, 7)]
    [InlineData(float.NaN, true, 0)]
    [InlineData(float.NegativeInfinity, true, 0)]
    [InlineData(float.PositiveInfinity, true, 7)]
    [InlineData(float.PositiveInfinity, false, 0)]
    public void TerrainAdapterQuantizesSoilContaminationToCompanionBand(
        float soilContamination,
        bool isContaminated,
        int expectedContamination)
    {
        Assert.Equal(
            (byte)expectedContamination,
            TimberbornTerrainAdapter.QuantizeSoilContamination(soilContamination, isContaminated));
    }

    [Fact]
    public void CreateMaterialFieldsCarriesTerrainSoilContaminationUnderBurnableMaterial()
    {
        FireGrid grid = new(1, 1, 1);
        TimberbornFireCellMapper mapper = new();
        TimberbornTerrainAdapter terrainAdapter = new();
        TimberbornResourceAdapter resourceAdapter = new();

        WildfireMaterialField material = Assert.Single(mapper.CreateMaterialFields(
            grid,
            [
                terrainAdapter.CreateSource(0, 0, 0, isSolid: true, soilContamination: 5),
                resourceAdapter.CreateTreeSource(0, 0, 0, materialTargetId: 99u),
            ]));

        Assert.Equal(WildfireMaterialClass.Tree, material.State.MaterialClass);
        Assert.Equal(99u, material.TargetId);
        Assert.Equal(5, material.State.SoilContamination);
        Assert.Equal(5, WildfireMaterialFieldState.Unpack(material.State.Pack()).SoilContamination);
    }

    [Fact]
    public void BadwaterSourceActsWaterLikeWithoutBecomingCleanWater()
    {
        FireGrid grid = new(1, 1, 1);
        TimberbornFireCellMapper mapper = new();
        TimberbornWaterAdapter waterAdapter = new();

        TimberbornCellSource badwater = waterAdapter.CreateSource(
            0,
            0,
            0,
            water: 3,
            isContaminated: true,
            isBadwater: true);
        TimberbornMappedCell mappedCell = Assert.Single(mapper.CreateMappedCells(grid, [badwater]));
        WildfireMaterialField material = Assert.Single(mapper.CreateMaterialFields(grid, [badwater]));

        Assert.Equal(3, PackedCell.Water(mappedCell.PackedCell));
        Assert.Equal(WildfireMaterialClass.Badwater, material.State.MaterialClass);
        Assert.Equal(WildfireContaminationBehavior.TaintedSource, material.State.ContaminationBehavior);
    }

    [Fact]
    public void ContaminationTelemetryCountsBadwaterInputsWithoutNativeDecontamination()
    {
        FireGrid grid = new(2, 1, 1);
        TimberbornTerrainAdapter terrainAdapter = new();
        TimberbornResourceAdapter resourceAdapter = new();
        TimberbornWaterAdapter waterAdapter = new();
        TimberbornCellSource[] sources =
        [
            terrainAdapter.CreateSource(0, 0, 0, isSolid: true, soilContamination: 7),
            resourceAdapter.CreateTreeSource(0, 0, 0, materialTargetId: 1u),
            waterAdapter.CreateSource(0, 0, 0, water: 0, isContaminated: true, isBadwater: true),
            waterAdapter.CreateSource(1, 0, 0, water: 2, isBadwater: true),
            waterAdapter.CreateSource(1, 0, 0, water: 1, isContaminated: true),
            waterAdapter.CreateSource(1, 0, 0, water: 3, isContaminated: true, isBadwater: true),
        ];
        TimberbornImportedFieldTarget[] importedTargets =
        [
            new(
                CellIndex: 0,
                X: 0,
                Y: 0,
                Z: 0,
                MaterialClass: WildfireMaterialClass.Tree,
                CompanionTargetId: 1u,
                InitialCell: PackedCell.Pack(fuel: 12, heat: 0, flammability: 2, water: 0, terrain: 1, burningLevel: 0),
                SoilContamination: 7),
            new(
                CellIndex: 1,
                X: 1,
                Y: 0,
                Z: 0,
                MaterialClass: WildfireMaterialClass.Badwater,
                CompanionTargetId: 0u,
                InitialCell: PackedCell.Pack(fuel: 0, heat: 0, flammability: 0, water: 3, terrain: 0, burningLevel: 0),
                SoilContamination: 0),
        ];

        TimberbornContaminationFireConsequenceSummary summary =
            TimberbornContaminationFireConsequenceTelemetry.Summarize(grid, sources, importedTargets);

        Assert.Equal(1, summary.ContaminatedAffectedMapCellCount);
        Assert.Equal(1, summary.BadwaterWaterLikeMapCellCount);
        Assert.Equal(1, summary.ContaminatedWaterLikeMapCellCount);
        Assert.Equal(0, summary.BadwaterSuppressionInputCellCount);
        Assert.Equal(0, summary.ContaminatedWaterSuppressionInputCellCount);
        Assert.Equal(0, summary.NativeDecontaminationAttemptCount);
        Assert.Contains("badwater_water_like_map_cells=1", summary.ToLogToken());
        Assert.Contains("badwater_suppression_inputs=0", summary.ToLogToken());
        Assert.Contains("native_decontamination_attempts=0", summary.ToLogToken());
    }

    [Fact]
    public void CreateMappedCellsMapsMultiCellVerticalFootprints()
    {
        FireGrid grid = new(3, 3, 3);
        TimberbornFireCellMapper mapper = new();
        TimberbornBuildingAdapter buildingAdapter = new();

        IReadOnlyList<TimberbornMappedCell> cells = mapper.CreateMappedCells(
            grid,
            buildingAdapter.CreateWoodLikeFootprintSources(new TimberbornCellFootprint(
                X: 0,
                Y: 1,
                Z: 1,
                Width: 2,
                Height: 1,
                Depth: 2)));

        Assert.Equal([12, 13, 21, 22], cells.Select(static cell => cell.CellIndex).ToArray());
        Assert.All(cells, static cell => Assert.Equal(
            PackedCell.Pack(fuel: 15, heat: 0, flammability: 1, water: 0, terrain: 1, burningLevel: 0),
            cell.PackedCell));
    }

    [Fact]
    public void CreateSetCellChangesEmitsSortedSetCellUpdates()
    {
        FireGrid grid = new(3, 1, 1);
        TimberbornFireCellMapper mapper = new();
        TimberbornBuildingAdapter buildingAdapter = new();
        TimberbornWaterAdapter waterAdapter = new();

        IReadOnlyList<FireSimChange> changes = mapper.CreateSetCellChanges(
            grid,
            [
                waterAdapter.CreateSource(2, 0, 0, water: 2),
                buildingAdapter.CreateSource(1, 0, 0, fuel: 20, flammability: 9 ),
            ]);

        Assert.Equal([1, 2], changes.Select(static change => change.CellIndex).ToArray());
        Assert.Equal(PackedCell.Pack(fuel: 15, heat: 0, flammability: 3, water: 0, terrain: 1, burningLevel: 0), changes[0].SetCell);
        Assert.Equal(PackedCell.Pack(fuel: 0, heat: 0, flammability: 0, water: 2, terrain: 0, burningLevel: 0), changes[1].SetCell);
        Assert.All(changes, static change =>
        {
            Assert.Null(change.AddFuel);
            Assert.Null(change.AddHeat);
            Assert.Null(change.SetWater);
            Assert.NotNull(change.SetCell);
        });
    }

    [Fact]
    public void OverlappingOccupantsSelectFuelMaterialAndTargetIndependently()
    {
        FireGrid grid = new(1, 1, 1);
        TimberbornFireCellMapper mapper = new();
        TimberbornCellSource[] sources =
        [
            new(default, Building: new(7, 1), MaterialClass: WildfireMaterialClass.Building, CompanionTargetId: 3),
            new(default, Building: new(5, 3), MaterialClass: WildfireMaterialClass.Unknown, CompanionTargetId: 8),
            new(default, Building: new(7, 2), MaterialClass: WildfireMaterialClass.Storage, CompanionTargetId: 8),
            new(default, Terrain: new(false, Wetness: 2, SoilContamination: 3), CompanionTargetId: 10),
        ];

        // Fuel ties use flammability. The material uses the largest ID (stable on ties),
        // while damage keeps the first identifiable occupant at that priority.
        Assert.Equal(PackedCell.Pack(7, 0, 2, 2, 1, 0), Assert.Single(mapper.CreateInitialCells(grid, sources)));
        var field = Assert.Single(mapper.CreateMaterialFields(grid, sources));
        Assert.Equal(WildfireMaterialClass.Unknown, field.State.MaterialClass);
        Assert.Equal(3u, field.TargetId);
        Assert.Equal(3, field.State.SoilContamination);
    }

    [Fact]
    public void SparseUpdatesKeepExplicitClearsAndDoNotStackGoodsWithoutABuilding()
    {
        FireGrid grid = new(3, 1, 1);
        TimberbornFireCellMapper mapper = new();
        TimberbornCellSource goods = new(default, Resource: new(4, 2, TimberbornResourceKind.StockpileResource),
            MaterialClass: WildfireMaterialClass.Storage);
        var updates = mapper.CreateMappedCells(grid, [new(new(2, 0, 0)), goods, goods]);

        Assert.Equal([new TimberbornMappedCell(0, PackedCell.Pack(4, 0, 2, 0, 1, 0)),
            new TimberbornMappedCell(2, 0)], updates);
    }

    [Fact]
    public void CreateMappedCellsRejectsOutOfBoundsSources()
    {
        FireGrid grid = new(1, 1, 1);
        TimberbornFireCellMapper mapper = new();
        TimberbornTerrainAdapter terrainAdapter = new();

        Assert.Throws<ArgumentOutOfRangeException>(() => mapper.CreateMappedCells(
            grid,
            [terrainAdapter.CreateSource(1, 0, 0, isSolid: true)]));
    }
}
