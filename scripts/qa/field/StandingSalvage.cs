#if STANDING_SALVAGE
using System;
using System.IO;
using Timberborn.Cutting;
using Timberborn.EntitySystem;
using Timberborn.GoodStackSystem;
using Timberborn.Growing;
using Timberborn.NaturalResourcesLifecycle;
using Timberborn.TemplateSystem;
using UnityEngine;
using Wildfire.Timberborn.Compatibility;

namespace Wildfire.Research;

// Only the transition of an original living pine to exhausted can call this.
// A prototype balance rule leaves one log in a mature, dead, standing tree.
internal static class StandingSalvage
{
    internal static void Damage(EntityComponent pine,int tile)
    {
        if (pine.GetComponent<TemplateSpec>().TemplateName!="Pine" ||
            !pine.GetComponent<LivingNaturalResource>().IsDead)
            throw new InvalidDataException("Expected the original dead pine");
        if (!pine.GetComponent<Growable>().IsGrown) return;
        var cut=pine.GetComponent<Cuttable>();
        var yielder=cut.Yielder;
        var pile=pine.GetComponent<GoodStack>().Inventory;
        if (!ReferenceEquals(yielder.YielderSpec,cut.YielderSpec) ||
            yielder.Yield.GoodId!="Log" || yielder.Yield.Amount!=2 || pile.TotalAmountInStock!=0)
            throw new InvalidDataException($"Unexpected standing wood at {tile}");
        int events=0;
        void Count(object sender,EventArgs args) => events++;
        cut.WasCut+=Count;
        yielder.YieldDecreased+=Count;
        try
        {
            var result=TimberbornPartialYieldLoss.Apply(yielder,cut.YielderSpec.YielderComponentName,"Log",1);
            // Don't rewrite an existing worker's reservation. The disposable
            // trial protects committed work and never retries it on a new tree.
            if (result.Status==TimberbornPartialYieldLossStatus.DeferredReserved)
            {
                if (events!=0 || yielder.Yield.Amount!=2 || result.Removed!=0)
                    throw new InvalidDataException("Committed work changed");
                Debug.Log($"GROVE standing {tile} already reserved");
                return;
            }
            if (result.Status!=TimberbornPartialYieldLossStatus.Applied || result.Removed!=1 ||
                events!=0 || pile.TotalAmountInStock!=0 || yielder.Yield.Amount!=1)
                throw new InvalidDataException($"Standing salvage {tile}: {result.Status}, events={events}");
            Debug.Log($"GROVE standing {tile} logs={yielder.Yield.Amount} events={events} loose={pile.TotalAmountInStock}");
        }
        finally
        {
            cut.WasCut-=Count;
            yielder.YieldDecreased-=Count;
        }
    }
}
#endif
