using System;
using System.IO;
using Timberborn.Cutting;
using Timberborn.EntitySystem;
using Timberborn.Goods;
using Timberborn.GoodStackSystem;
using Timberborn.NaturalResourcesLifecycle;
using Timberborn.TemplateSystem;

namespace Wildfire.Research;

// Trial option for a newly exhausted pine. This is a native cut, not an
// inventory credit. The host moves the remaining log to the on-site stack.
internal static class FallenPine
{
    internal static bool TryFell(EntityComponent tree)
    {
        if (tree.GetComponent<TemplateSpec>().TemplateName!="Pine" ||
            !tree.GetComponent<LivingNaturalResource>().IsDead)
            throw new InvalidDataException("Expected a dead pine");
        var cut=tree.GetComponent<Cuttable>();
        var yielder=cut.Yielder;
        var offer=yielder.Yield;
        if (offer.Amount==0 || yielder.Reservable.Reserved) return false;
        var pile=tree.GetComponent<GoodStack>().Inventory;
        if (offer.GoodId!="Log" || offer.Amount!=2 || pile.TotalAmountInStock!=0)
            throw new InvalidDataException("Expected two standing logs and no loose goods");
        int cuts=0;
        void Count(object sender,EventArgs args) => cuts++;
        cut.WasCut+=Count;
        try { yielder.DecreaseYield(new GoodAmount("Log",1)); }
        finally { cut.WasCut-=Count; }
        if (cuts!=1 || !yielder.IsYieldRemoved || pile.AmountInStock("Log")!=1)
            throw new InvalidDataException("Expected one cut and one loose log");
        return true;
    }
}
