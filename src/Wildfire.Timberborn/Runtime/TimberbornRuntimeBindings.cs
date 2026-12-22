namespace Wildfire.Timberborn.Runtime;

// Native APIs stay attached for the life of the world. Damage membership
// can change after a step or save and belongs to the active session.
internal sealed record TimberbornRuntimeBindings(
    ITimberbornBuildingBurnoutConsequenceApi BuildingBurnout,
    ITimberbornTreeBurnConsequenceApi TreeBurn,
    ITimberbornCropBurnConsequenceApi CropBurn,
    ITimberbornStructureBurnDamageRollbackTargetApi StructureRollback,
    ITimberbornStoredGoodBurnInventoryApi StoredInventory,
    ITimberbornNativeBlastRadiusApi BlastRadius,
    ITimberbornExplosiveInfrastructureTargetApi ExplosiveInfrastructure,
    ITimberbornDetonatorFireSafetyTargetApi DetonatorSafety,
    ITimberbornTunnelFireTargetApi TunnelFire,
    ITimberbornPathInfrastructureFireTargetApi PathFire,
    ITimberbornPowerInfrastructureFireTargetApi PowerFire,
    ITimberbornWaterInfrastructureFireTargetApi WaterFire);
