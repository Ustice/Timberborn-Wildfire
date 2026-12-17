# Ash Simulation Model

Ash amount and contamination belong to simulator transport state. Timberborn gameplay and rendering consume that state and queue changes back to the simulator.

## Decisions

- Ash amount uses 0–3 units per cell. Contamination uses 0–7 and travels with ash.
- Ash produced from smoke retains the smoke's contamination, including when that newly produced ash falls from an upper cell. Source contamination follows the existing maximum-contamination rule for ash; deposition does not cleanse toxic smoke.
- Uncontaminated ash is fertile for gameplay. `FertileAsh` is the collected Timberborn good, not a second simulated ash species; one harvested unit corresponds to one good.
- Rendered airborne or settled ash is a presentation of the field. A renderer does not own deposition or an independent ash ledger.
- Collection, application and washout enter the ordered GPU step as acknowledged inputs; paired native quantities follow confirmed receipts. Day decay uses queued changes. Callers do not write GPU buffers directly.
- Fire and washing do not cleanse contamination. Water-taint effects belong at the Timberborn API boundary and require evidence for that native operation.

## Native growth and washout

Clean ash at a live plant's native soil base adds up to 10% to elapsed growth (three units); contaminated ash adds no bonus. The native late tick applies this only while Wildfire is enabled. Loading grants no catch-up growth. Liquid washout uses the settled native water map: irrigation moisture alone does not wash ash away. Contaminated ash removal now uses a confirmed GPU receipt paired with native column contamination, capped at full contamination without adding water. It competes for ordinary resource dispatch and defers while native water is busy. See the [paired washout implementation and proof](qa/native-ash-water-pairing.md) for its current verification boundary. See [native growth and washout evidence](qa/ash-growth-water-live.md) for verified behavior and remaining boundaries.

Tainted ash contributes a transient source to native soil contamination at its exact terrain ceiling, respecting contamination barriers and preserving stronger native contamination. Native soil owns spread, level equalization, persistence, plant dying timers and rendering. Removing ash or disabling Wildfire stops further contributions; existing soil contamination decays through the native simulation. Re-enabling resumes contributions from retained ash. The version-bound adapter leaves unsupported native versions or conflicting scheduler layouts unavailable. See [native soil source and live plant recovery](qa/native-ash-soil-source.md) for dose, lifecycle and verification limits.

## Fertilizer orders

Gatherers collect loose ash one unit per trip into a dedicated 20-unit public output. A flag without a priority accepts either grade. Fertile ash beneath a living plant stays in its soil. Both selection and pickup check for a living plant. A harvested tile can become eligible until replanted. Their ordinary fruit output keeps its native nearby-yield restrictions. The ash output supplies district consumers without inventing a native plant yielder. See [native collection and carried reload evidence](qa/ash-harvest-native-live.md).

The fertilizer tool marks existing growing plants for one physical application per marked soil cell. A farmer or forester in range claims one order, fetches one `FertileAsh` from valid district output storage, and travels to the plant. The accepted simulator receipt consumes the carried good and completes the order. Repainting a pending order does not multiply it; completing and repainting can add another unit up to the three-unit field limit. Interrupted or canceled trips retain their native cargo for return, and reload restores pending cells without restoring application intent. The old recurring nearby-inventory consumption loop has been removed. Normal forester and farmer trips, continuing growth effects, explicit cancellation, idempotent repainting, and recovery with missing/full storage are [verified in game](qa/fertilizer-native-application-live.md). A selected plant exposes its pending order and cancellation button; a selected worker shows its private satchel and delivery/return status. Ordinary hauling is recorded in the collection evidence.

## Implementation anchors

[WildfireTransportFieldState](../src/Wildfire.Core/WildfireTransportFieldState.cs) defines the packed ash lanes. [FireSim.compute](../src/Wildfire.Unity/FireSim.compute) implements ash production and transport. [TimberbornAshFieldService](../src/Wildfire.Timberborn/Ash/TimberbornAshFieldService.cs) maintains the derived read model used by gameplay consumers.

The shader still has material ash metadata and historical `Atmospheric`/`Companion` names. Those names do not change the authority boundary. `CellDelta` alone cannot represent transport-only changes. [TimberbornAshFieldSynchronizer](../src/Wildfire.Timberborn/Ash/TimberbornAshFieldSynchronizer.cs) reads the current transport buffer once per observed tick through a dedicated observation contract. It does not capture packed cells or build a persistence snapshot; save/load retains its separate snapshot path.

The [May design discussion preserved in the September archive](history/2026-09-04/ash-simulation-model.md) includes earlier mismatches, naming alternatives, and intended follow-ups. Consult source and current issue evidence before treating any of those follow-ups as implemented. [BASELINE.md](BASELINE.md) owns the current field layout.
