namespace Wildfire.Core;

public sealed partial class FireSimStepCoordinator
{
    // Reading a receipt and committing the transfer are distinct. Changed-field
    // reconstruction needs the receipt before decoding the simulation deltas.
    // Material authority and host callbacks commit only after the swap or
    // the complete in-place write to a stationary field.
    private sealed record MaterialTransfer(IFireSimMaterialHandoffBackend Backend, FireSimMaterialHandoffBatch Batch)
    {
        private FireSimMaterialHandoffReceipt? _receipt;
        public FireSimMaterialHandoffReceipt Receipt => _receipt ??= ReadReceipt();

        private FireSimMaterialHandoffReceipt ReadReceipt() =>
            Backend is IFireSimPackedMaterialHandoffBackend packed
                ? FireSimMaterialHandoffProtocol.DecodeRows(Batch, packed.ReadMaterialHandoffRows(Batch.Requests.Count))
                : FireSimMaterialHandoffProtocol.DecodeReceipt(Batch, Backend.ReadMaterialHandoffHeader(),
                    Backend.ReadMaterialHandoffReceipts(Batch.Requests.Count));

        public Action? Prepare(FireSimMaterialHandoffSession material, int commands, ColdEdit? cold)
        {
            material.BeginAttempt(Batch.Token);
            if (commands == 1 && cold is not null && Backend is IFireSimInitialMaterialWriter writer &&
                Batch.Requests.Count <= writer.InitializationLimit && IsFirstUpload(cold.Field))
                return () => Initialize(writer, cold.Field);
            Backend.PrepareMaterialHandoff(Batch, commands);
            return null;
        }

        // Session admission already checked the identities, history and
        // capacity. Require a bare baseline on every plane as well. There
        // can be no outgoing slot or ash to move. Only wetness may persist.
        private bool IsFirstUpload(FireSimSnapshot field)
        {
            foreach (var request in Batch.Requests)
            {
                int i = request.CellIndex;
                if (request.Mode != FireSimMaterialHandoffMode.Fresh || request.Expected.IsOwned ||
                    PackedCell.SetWater(field.Cells[i], 0) != 0 || field.TransportFields[i] != 0 ||
                    field.TargetIds[i] != 0 || field.SlotIds[i] != 0) return false;
                uint prior = field.CompanionFields[i];
                if (prior != FireSimBaselineDefinition.Empty.CompanionMaterial &&
                    prior != FireSimBaselineDefinition.OpenSoil.CompanionMaterial) return false;
            }
            return true;
        }

        private void Initialize(IFireSimInitialMaterialWriter writer, FireSimSnapshot field)
        {
            var plan = FireSimMaterialHandoffProtocol.PlanInitialUpload(Batch, field);
            writer.UploadInitialMaterial(plan.Cells);
            _receipt = plan;
        }
    }

    // Both receipt paths already checked the material masks, transfer sources,
    // transaction status and identities. Prior values must now match
    // the settled planes including any wetness edits earlier in this batch.
    internal static void ApplyMaterial(FireSimSnapshot field, FireSimMaterialHandoffReceipt receipt, bool stationary)
    {
        foreach (var cell in receipt.Cells)
        {
            int i = cell.CellIndex;
            if (field.Cells[i] != cell.PriorCell || field.CompanionFields[i] != cell.PriorCompanion ||
                field.TargetIds[i] != cell.Prior.TargetId || field.SlotIds[i] != cell.Prior.SlotId)
                throw new InvalidOperationException("Material receipt disagrees with the settled field.");
            ushort applied = checked((ushort)cell.AppliedCell);
            if (stationary && (PackedCell.Heat(applied) != 0 || PackedCell.BurningLevel(applied) != 0))
                throw new InvalidOperationException("Material transfer introduced heat or flames.");
            FireSimSnapshotValidation.ValidateCompanion(cell.AppliedCompanion);
            field.Cells[i] = applied;
            field.CompanionFields[i] = cell.AppliedCompanion;
            field.TargetIds[i] = cell.Applied.TargetId;
            field.SlotIds[i] = cell.Applied.SlotId;
        }
    }

    public GpuFireStepResult? TryHandoffWithInput(IFireSimMaterialHandoffBackend backend,
        FireSimMaterialHandoffBatch batch, FireSimChange input,
        Action<FireSimMaterialHandoffReceipt> commitMaterial, Action commitInput)
    {
        RejectUnacknowledgedInput(input);
        ValidateResourceInput(input, commitInput);
        return TryHandoffCore(backend, batch, commitMaterial, input, commitInput);
    }

    public GpuFireStepResult? TryHandoffWithAshCollection<TBackend>(TBackend backend,
        FireSimMaterialHandoffBatch batch, FireSimAshCollectionInput input,
        Action<FireSimMaterialHandoffReceipt> commitMaterial, Action<FireSimAshCollectionReceipt> commitCollection)
        where TBackend : IFireSimMaterialHandoffBackend, IFireSimAshCollectionBackend
    {
        var change = input.Change;
        ValidateResourceInput(change, commitCollection);
        return TryHandoffCore(backend, batch, commitMaterial, change, () => commitCollection(
            FireSimGpuProtocol.DecodeCollectionReceipt(backend.ReadAppliedChange(LastUploadedChangeCount - 1), input)));
    }

    public GpuFireStepResult? TryHandoffWithAshWashout<TBackend>(TBackend backend,
        FireSimMaterialHandoffBatch batch, FireSimAshWashoutInput input,
        Action<FireSimMaterialHandoffReceipt> commitMaterial, Action<FireSimAshWashoutReceipt> commitWashout)
        where TBackend : IFireSimMaterialHandoffBackend, IFireSimAshCollectionBackend
    {
        var change = new FireSimChange(input.CellIndex, WashOutAsh: input.Requested);
        ValidateResourceInput(change, commitWashout);
        return TryHandoffCore(backend, batch, commitMaterial, change, () => commitWashout(
            FireSimGpuProtocol.DecodeWashoutReceipt(backend.ReadAppliedChange(LastUploadedChangeCount - 1), input)));
    }

    public FireSimAshApplicationStepResult? TryHandoffWithAshApplication<TBackend>(TBackend backend,
        FireSimMaterialHandoffBatch batch, FireSimAshApplicationInput input,
        Action<FireSimMaterialHandoffReceipt> commitMaterial, Action<FireSimAshApplicationReceipt> commitApplication)
        where TBackend : IFireSimMaterialHandoffBackend, IFireSimAshCollectionBackend
    {
        var change = new FireSimChange(input.CellIndex, ApplyCleanAshLimit: input.Limit);
        ValidateResourceInput(change, commitApplication);
        FireSimAshApplicationReceipt receipt = default;
        var step = TryHandoffCore(backend, batch, commitMaterial, change, () =>
        {
            receipt = FireSimGpuProtocol.DecodeApplicationReceipt(backend.ReadAppliedChange(LastUploadedChangeCount - 1), input);
            if (receipt.Outcome == FireSimAshApplicationOutcome.Applied) commitApplication(receipt);
        });
        return step.HasValue ? new FireSimAshApplicationStepResult(step.Value, receipt) : null;
    }

    private void ValidateResourceInput(FireSimChange change, Delegate commit)
    {
        if (commit is null) throw new ArgumentNullException(nameof(commit));
        if (change.CellIndex < 0 || change.CellIndex >= _cellCount)
            throw new ArgumentOutOfRangeException(nameof(change), "Resource input must address a cell in this grid.");
        FireSimGpuProtocol.EncodeChange(change);
    }
}
