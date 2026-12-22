using Wildfire.Core;

namespace Wildfire.Timberborn.Runtime;

internal interface ITimberbornFireChangeQueue
{
    int RegisteredChangeCountSinceLastDispatch { get; }
    void RegisterChange(FireSimChange change, string source, bool shouldLog = true);
    void LogRegisteredChanges(string source, int count);
}
