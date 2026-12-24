namespace Wildfire.Timberborn.Simulation;

public interface ITimberbornTransportFieldReader
{
    // Returns a synchronous snapshot of the current GPU transport field in grid index order.
    IReadOnlyList<uint> ReadTransportFields();
}

// Independent, validated inspection of a single packed word. The backend
// keeps ownership of all capture buffers.
internal interface ITimberbornTransportCellInspector
{
    uint InspectTransportCell(int cellIndex);
}
