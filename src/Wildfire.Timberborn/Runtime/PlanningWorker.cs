namespace Wildfire.Timberborn.Runtime;

internal static class PlanningWorker
{
    // Never release the planning scope with outstanding work, even if the
    // synchronous part fails before the ordinary join.
    internal static void DrainOnFailure(Task? worker, Exception planningFailure)
    {
        try { worker?.GetAwaiter().GetResult(); }
        catch (Exception workerFailure) { throw new AggregateException(planningFailure, workerFailure); }
    }
}
