# Ash Simulation Model

Ash amount and contamination belong to simulator transport state. Timberborn gameplay and rendering consume that state and queue changes back to the simulator.

[Burn source reports](../src/Wildfire.Timberborn/Ash/TimberbornAshFieldSink.cs) describe the fuel lost in one step. A contaminated building burning over contaminated ground contributes to both contamination counts and one tainted source event. Smoke can carry ash to another tile. Gatherers and growers read the [settled deposits](../src/Wildfire.Timberborn/Ash/TimberbornAshFieldService.cs) after transport.

## Decisions

- Ash amount uses 0–3 units per cell. Contamination uses 0–7 and travels with ash.
- Ash produced from smoke retains the smoke's contamination, including when that newly produced ash falls from an upper cell. Source contamination follows the existing maximum-contamination rule for ash; deposition does not cleanse toxic smoke.
- The existing soil sweep checks the exact surface beneath settled fertile ash. A positive native contamination grade transfers to the pile once, even if the ground was already contaminated when ash arrived. It changes only the grade, preserving the amount and age. Recovery does not reverse it. The sweep skips submerged piles, active sources, plots with fertilizer mixed in, and cells with pending ash edits. A dispatch can convert up to 256 piles. Subsequent sweeps pick up the rest.
- Uncontaminated ash is fertile for gameplay. `FertileAsh` is the collected Timberborn good, not a second simulated ash species; one harvested unit corresponds to one good.
- Rendered airborne or settled ash is a presentation of the field. A renderer does not own deposition or an independent ash ledger.
- Collection, application and washout enter the ordered GPU step as acknowledged inputs; paired native quantities follow confirmed receipts. Day decay uses queued changes. Callers do not write GPU buffers directly.
- Fire and washing do not cleanse contamination. Water-taint effects belong at the Timberborn API boundary and require evidence for that native operation.

## Native growth and washout

Clean ash at a live plant's native soil base adds up to 10% to elapsed growth (three units); contaminated ash adds no bonus. The native late tick applies this only while Wildfire is enabled. Loading grants no catch-up growth. Liquid washout uses the settled native water map: irrigation moisture alone does not wash ash away. Contaminated ash removal now uses a confirmed GPU receipt paired with native column contamination, capped at full contamination without adding water. It competes for ordinary resource dispatch and defers while native water is busy. See the [paired washout implementation and proof](qa/native-ash-water-pairing.md) for its current verification boundary. See [native growth and washout evidence](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/ash-growth-water-live.md) for verified behavior and remaining boundaries.

Tainted ash contributes a transient source to native soil contamination at its exact terrain ceiling, respecting contamination barriers and preserving stronger native contamination. Native soil owns spread, level equalization, persistence, plant dying timers and rendering. Removing ash or disabling Wildfire stops further contributions; existing soil contamination decays through the native simulation. Re-enabling resumes contributions from retained ash. The version-bound adapter leaves unsupported native versions or conflicting scheduler layouts unavailable. See [native soil source and live plant recovery](qa/native-ash-soil-source.md) for dose, lifecycle and verification limits.

## Aging and saving ash

A pile loses one unit every 15 days for fertile ash or 30 days for contaminated ash. The deposit index tracks the earliest day any pile can lose a unit. Until then, a fire step can skip the decay scan. When several piles age together, the game queues one change per affected cell and logs one count for the batch.

The simulator can save the removal in its queue before the pile shrinks. When loading, the [ash service](../src/Wildfire.Timberborn/Ash/TimberbornAshFieldService.cs) matches a standalone removal to the amount due from the saved history. It keeps the original pile and any worked dose intact until the next fire step. That step advances the decay date by the elapsed intervals, so the surviving units keep their remaining time. No extra removal is queued on load.

## Fertilizer orders

Gatherers collect loose ash one unit per trip into a dedicated 20-unit public output. A flag without a priority accepts either grade. Fertile ash beneath a living plant stays in its soil. Both selection and pickup check for a living plant. A harvested tile can supply loose ash until replanted. Their ordinary fruit output keeps its native nearby-yield restrictions. The ash output supplies district consumers without inventing a native plant yielder. See [native collection and carried reload evidence](qa/ash-harvest-native-live.md).

The fertilizer tool marks a planting area or plant on its exact soil layer. Each mark maintains one unit. A clean deposit already meets that target. Timberborn selects the next planting spot, including crop priority. A farmer or forester can bring a unit of `FertileAsh` from district storage to that plot and continue directly into native planting. Unavailable ash leaves normal planting available. A worker can also deliver to a growing plant. Native planted-tree destinations remain in use. Older saves keep their pending one-time applications unless the player repaints.

The accepted simulator receipt consumes one carried good. A clean surviving dose sets `WorkedSoil` in the existing ash history. This protects one unit across harvest, replanting, cancellation of fertilizer orders and reload. If both the native planting area and plant are gone, the next fire step removes the applied unit and its brown overlay. Loose fallout keeps its age. A dose already due to decay is removed only once. The transport field owns the amount. Clean fallout above the dose is loose on a vacant plot. Decay, washout and contamination can remove protection. A mark remains available for the next growing cycle. Erasing a mark invalidates its outstanding claim without refunding applied material. The [earlier in-game trips](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/fertilizer-native-application-live.md) cover delivery to existing plants and cargo recovery. Recheck the new combined trip and harvest gap in a settlement.

## Implementation anchors

[WildfireTransportFieldState](../src/Wildfire.Core/WildfireTransportFieldState.cs) defines the packed ash lanes. [FireSim.compute](../src/Wildfire.Unity/FireSim.compute) implements ash production and transport. [TimberbornAshFieldService](../src/Wildfire.Timberborn/Ash/TimberbornAshFieldService.cs) maintains the derived read model used by gameplay consumers.

The shader still has material ash metadata and historical `Atmospheric`/`Companion` names. Those names do not change the authority boundary. `CellDelta` alone cannot represent transport-only changes. [TimberbornAshFieldSynchronizer](../src/Wildfire.Timberborn/Ash/TimberbornAshFieldSynchronizer.cs) reads the current transport buffer once per observed tick through a dedicated observation contract. It does not capture packed cells or build a persistence snapshot; save/load retains its separate snapshot path.

The [May design discussion preserved in the September archive](history/2026-09-04/ash-simulation-model.md) includes earlier mismatches, naming alternatives, and intended follow-ups. Consult source and current issue evidence before treating any of those follow-ups as implemented. [BASELINE.md](BASELINE.md) owns the current field layout.
