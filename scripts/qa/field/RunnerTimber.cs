#if RUNNER_DRILL
using Timberborn.BlockSystem;
using Timberborn.Carrying;
using Timberborn.Cutting;
using Timberborn.EntitySystem;
using Timberborn.Forestry;
using Timberborn.TemplateSystem;
using UnityEngine;

namespace Wildfire.Research;

// Real jobs outside the fire volume. Only designate trees. Both flags
// can choose work, so follow the actual responder, not the first log.
internal sealed class RunnerTimber
{
    private readonly TreeCuttingArea area;
    private readonly Vector3Int[] after;
    private readonly Cuttable[] pines;
    private bool marked,carried;
    private int cuts;
    private static readonly Vector3Int[] First={new(23,11,4)};
    private Cuttable early;
    internal void MarkEarly()
    {
        early.WasCut+=Done;
        area.AddCoordinates(First);
        Debug.Log("RUNNER early timber marked");
    }

    private void Done(object sender,EventArgs args)
    {
        early.WasCut-=Done;
        Debug.Log("RUNNER early timber cut");
    }

    internal RunnerTimber(EntityRegistry registry,TreeCuttingArea area,GroveTrial trial)
    {
        this.area=area;
        if (area.CuttingArea.Any()) throw new InvalidDataException("Expected unmarked pines");
        Cuttable Pine(Vector3Int at)
        {
            var tree=registry.Entities.Single(e=>e.TryGetComponent(out BlockObject b) && b.Positioned &&
                !b.IsPreview && b.Coordinates==at && e.GetComponent<TemplateSpec>().TemplateName=="Pine")
                .GetComponent<Cuttable>();
            if (tree.Yielder.Yield.Amount!=2) throw new InvalidDataException("Expected two logs");
            return tree;
        }
        after=trial.Pair ? new Vector3Int[] {new(22,10,4),new(23,10,4)} : First;
        pines=after.Select(Pine).ToArray();
        foreach (var pine in pines) pine.WasCut+=OnCut;
        if (!trial.Pair) return;
        early=Pine(First[0]);
        if (!trial.Busy) MarkEarly();
    }

    private void OnCut(object sender,EventArgs args)
    {
        cuts++;
    }

    internal void AfterReturn(RunnerDuty duty,RunnerTrip worker)
    {
        if (!marked)
        {
            marked=true;
            area.AddCoordinates(after);
            Debug.Log($"RUNNER mark {duty.Step}");
        }
        var hands=worker.GetComponent<GoodCarrier>();
        if (carried || !hands.IsCarrying || hands.CarriedGood.GoodAmount.GoodId!="Log") return;
        if (cuts<1 || hands.CarriedGood.GoodAmount.Amount!=2)
            throw new InvalidDataException("Unmatched lumberjack pickup");
        carried=true;
        duty.Activity="Back to logging";
        Debug.Log($"RUNNER resumed {duty.Step} logs=2");
        foreach (var pine in pines) pine.WasCut-=OnCut;
        area.RemoveCoordinates(after);
    }
}
#endif
