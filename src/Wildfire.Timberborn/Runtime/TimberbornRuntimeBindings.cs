namespace Wildfire.Timberborn.Runtime;

// Native APIs stay attached for the life of the world. Damage membership
// can change after a step or save and belongs to the active session.
internal sealed record TimberbornRuntimeBindings(
    ITimberbornNativeBlastRadiusApi BlastRadius,
    ITimberbornExplosiveInfrastructureTargetApi ExplosiveInfrastructure,
    ITimberbornDetonatorFireSafetyTargetApi DetonatorSafety,
    ITimberbornTunnelFireTargetApi TunnelFire,
    ITimberbornPathInfrastructureFireTargetApi PathFire,
    ITimberbornPowerInfrastructureFireTargetApi PowerFire,
    ITimberbornWaterInfrastructureFireTargetApi WaterFire);

// Only worlds imported from legacy cells still apply body changes from deltas.
// An owned delivery arrives with those changes already made.
internal sealed record TimberbornLegacyBindings(
    ITimberbornBuildingBurnoutConsequenceApi BuildingBurnout,
    ITimberbornTreeBurnConsequenceApi TreeBurn,
    ITimberbornCropBurnConsequenceApi CropBurn,
    ITimberbornStructureBurnDamageRollbackTargetApi StructureRollback,
    ITimberbornStoredGoodBurnInventoryApi StoredInventory,
    TimberbornRuntimeBindings Shared);
