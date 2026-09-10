# Native workshop ignition and recovery

The `36abce5` Development QA build passed the native Grill ignition controls: an empty staffed workshop and a paused fueled workshop remained ineligible; a working fueled workshop ignited through the ordinary simulator input and GPU combustion path. **32 evidence assertions passed**: 21 ignition/control checks and 11 repair/reload/reignition checks. This is source eligibility and consequence evidence, not default-rate balance or complete release acceptance.

## Scenario and controls

Timberborn `1.1.2.4-52e959e-xsm` on Apple M2 Pro, copied Folktails colony with 13 beavers. The finished Grill and perimeter paths were authored in a disposable save, using the installed native blueprint and save schema. All vegetation sources were removed to isolate one potential natural source. A missing connecting path was placed through the native UI, the Grilled potatoes recipe was selected there, and Timberborn assigned the worker. The source root `(16,14,4)` had zero native soil moisture and zero packed wetness.

| Case | Observed result |
| --- | --- |
| Empty, staffed, connected Grill | No fuel or ingredients; opportunities at ticks 8, 16 and 24 each reported `inactive=1 selected=none`. No heat or fire anywhere. |
| Supplied copy | Only five logs and thirty potatoes added to the native Manufactory inventory. By tick 50, ordinary production had consumed one log and two potatoes, produced eight grilled potatoes, and retained 80% fuel. No fire or heat before the test. |
| Active production | At tick 56, the one registered source was eligible and selected at cell 21416. The GPU result reported `FireUsingBuilding started=true`. |
| Burning reload | Every packed fire cell and transport byte, all inventory components, all entity IDs, and the complete Grill entity matched after reload at tick 56. |
| Native player pause | Starting from production tick 50, pausing the Grill through its native button prevented ignition at ticks 56, 64 and 72. Logs, raw potatoes and Manufactory state remained unchanged. Grilled output decreased from eight to seven during ordinary colony activity; inventory equality across elapsed gameplay is not claimed. |
| Native player resume | Resuming the same Grill admitted it at tick 80. The native cause banner explained the workshop source and advised wet ground and response water. The screenshot shows actual flames and the damaged structure. |

Each ignition control used `natural-ignition-test`: guaranteed opportunities every eight fire ticks, retaining native eligibility, moisture, material and GPU combustion checks. The default preset was restored after each successful fire. No direct heat, fire, readiness or working-hours override was used. The copied starting stocks are fixture inputs, not a claim of an independently built production economy.

## Consequences and limits

The first tick-56 spark consumed no material; the separate tick-80 spark consumed one fuel band. At tick 80, the existing consequence system immediately replaced the finished Grill with an unfinished native Grill at the same coordinates. The native log records one material unit lost, one worker interrupted, runtime settings restored and recovered-goods suppression. The new entity had no Manufactory inventory. This is an observed consequence, not proof of proportional inventory loss or a refined repair policy.

By tick 140, all 115,000 simulator cells were free of heat and fire. The replacement remained unfinished; the native UI showed construction at 75%, waiting for all 25 logs. Colony water fell from 299 to 289 across the elapsed run; these endpoints do not attribute the change to firefighting. The original Grill ID is `a1a88f97-9e99-4c35-8b2e-311f605df5bf`; the native replacement is `d4852f14-fbec-4f38-b380-08100f767e1d`.

The first authored saves exposed missing required native Manufactory and WorkshopProductivityCounter fields. Those fixtures failed to load and were corrected from the installed assembly schema before these controls. No product code was changed for those fixture errors. A later capture helper assumed the old Grill ID and failed to summarize the successfully saved replacement; the complete native save was retained and the replacement was captured explicitly.

## Native repair and repeat incident

A further copy added exactly 25 logs to the existing district center's SimpleOutputInventory. No construction progress or staffing was forced. Native builders hauled four logs by tick 170, sixteen by tick 261, and twenty by tick 381. By tick 450, the same replacement entity was finished and staffed, its appearance restored, and all 25 supplied logs resided in its native construction inventory. The district center had no logs; the preexisting ten construction logs at the Fire Bell remained separate. Construction inventory retention is native building material, not an assertion that the goods disappeared from the save. The lost production inventory was not restored.

After reload at tick 450, the full fire/transport line, every inventory component, the entire Grill entity and all entity IDs matched exactly. A restocked copy then added five logs and thirty potatoes to Manufactory only. The repaired Grill qualified and ignited at tick 456 from cell 21417. This confirms that repair did not make the whole workshop immune to future ignition. The originally burned root cell 21416 remained at zero fuel before and after repair/reload; other footprint cells still had fuel. Replenishment of spent simulator material from paid repair remains a separate lifecycle question, not a proved inability to reignite.

The repeat incident also replaced this genuinely rebuilt Grill with another unfinished entity, `6c2b0c31-419f-4b26-99ee-363b5096f16a`. At the saved tick 472, that entity again had neither construction nor Manufactory goods. Immediate conversion and wholesale inventory loss therefore remain a material recovery-design concern beyond the initial authored fixture. The run proves the current native rebuild route works; it does not approve that loss policy or establish proportional repair costs.

## Evidence

Local evidence is in `qa-evidence/natural-ignition-reload-2026-09-10/`: `compare-workshop.py`, `workshop-comparison.json`, `workshop-reload-comparison.json`, `compare-repair.py`, `workshop-repair-comparison.json`, native save receipts and hashes, opportunity logs, native-schema probes, `workshop-resumed80.png`, `workshop-repair140.png` and `workshop-repaired450.png`. Saves are under the copied `QA Generated Folktails 2026-09-10` experimental settlement. Source validation for this installed build remains 1,884 native tests passing; the unchanged shader bundles previously passed all 50 licensed Unity shader tests. The complete successful workshop-session Player log contains zero exceptions, dispatch failures or mobilization failures; the two earlier invalid-fixture logs are retained separately. These are distinct evidence layers.

Default long-run frequency, native drought balance, ordinary irrigation construction, other workshop templates, representative populated-map performance and clean packaged installation remain acceptance gates. The [native vegetation prevention report](natural-ignition-prevention-live.md) covers the separate soil-moisture controls.
