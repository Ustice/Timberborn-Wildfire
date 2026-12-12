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
    private bool marked,carried,cleared;
    private int cuts;
    private readonly Vector3Int[] before;
    private readonly Cuttable[] earlier;

    internal void MarkEarly()
    {
        foreach (var pine in earlier) pine.WasCut+=Done;
        area.AddCoordinates(before);
        Debug.Log($"RUNNER early timber marked {before.Length}");
    }

    private void Done(object sender,EventArgs args) => Debug.Log("RUNNER early timber cut");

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
        Vector3Int first=new(23,11,4);
        before=trial.Busy ? new Vector3Int[] {first,new(23,10,4)} : new[]{first};
        after=trial.Pair ? new Vector3Int[] {new(22,10,4),new(25,4,4)} : new[]{first};
        pines=after.Select(Pine).ToArray();
        foreach (var pine in pines) pine.WasCut+=OnCut;
        earlier=trial.Pair && !trial.Backup ? before.Select(Pine).ToArray() : Array.Empty<Cuttable>();
    }

    private void OnCut(object sender,EventArgs args)
    {
        cuts++;
    }

    internal Vector3? WaterHaul { get; private set; }

    internal void AfterReturn(RunnerDuty duty,RunnerTrip worker)
    {
        if (!marked)
        {
            marked=true;
            if (earlier.Length!=0)
            {
                foreach (var pine in earlier) if (pine) pine.WasCut-=Done;
                area.RemoveCoordinates(before);
            }
            area.AddCoordinates(after);
            Debug.Log($"RUNNER mark {duty.Step}");
        }
        if (!cleared && carried && cuts==pines.Length)
        {
            foreach (var pine in pines) if (pine) pine.WasCut-=OnCut;
            area.RemoveCoordinates(after);
            cleared=true;
        }
        WaterHaul=null;
        if (carried) return;
        var hands=worker.GetComponent<GoodCarrier>();
        duty.Activity="Fire duty ended";
        if (!hands.IsCarrying) return;
        if (hands.CarriedGood.GoodAmount.GoodId=="Water")
        {
            WaterHaul=worker.Transform.position;
            duty.Activity="Off fire duty   /   hauling water";
            return;
        }
        if (hands.CarriedGood.GoodAmount.GoodId!="Log") return;
        if (cuts<1 || hands.CarriedGood.GoodAmount.Amount!=2)
            throw new InvalidDataException("Unmatched lumberjack pickup");
        carried=true;
        duty.Activity="Back to logging";
        Debug.Log($"RUNNER resumed {duty.Step} logs=2");
    }
}
#endif
