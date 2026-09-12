using Wildfire.Core;

namespace Wildfire.Timberborn.Resources;

internal interface INativeAshWashoutProducer
{
    bool TryPrepareWashout(out FireSimAshWashoutInput input, out Action<FireSimAshWashoutReceipt> commit);
    string DescribeState();
    bool RequiresSettledWindow { get; }
}
