using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.Ash;

internal sealed class TimberbornAshGrowthObservation
{
    internal FireGrid Grid { get; }
    internal IReadOnlyList<TimberbornAshGrowthBonusRequest> Requests { get; }

    internal TimberbornAshGrowthObservation(FireGrid grid, IEnumerable<TimberbornAshGrowthBonusRequest> requests) =>
        (Grid, Requests) = (grid, Array.AsReadOnly(requests.ToArray()));

    internal static TimberbornAshGrowthObservation Capture(FireFieldObservation field)
    {
        var grid = new FireGrid(field.Width, field.Height, field.Depth);
        long count = checked((long)grid.Width * grid.Height * grid.Depth);
        if (grid.Width <= 0 || grid.Height <= 0 || grid.Depth <= 0 || count > int.MaxValue ||
            field.Cells.Count != count || field.TransportFields.Count != count)
            throw new InvalidOperationException("Ash growth requires complete current-world field observations.");

        var requests = new List<TimberbornAshGrowthBonusRequest>();
        // Use the same ash mask as the deposit index, but read the current
        // transport plane directly. A restored index can describe older soil.
        if (field.TransportFields is PublishedPages<uint> pages)
        {
            int offset = 0;
            while (WildfireTransportFieldState.NextAshPage(pages, ref offset) is { IsEmpty: false } page)
            {
                Scan(page, offset);
                offset += page.Length;
            }
        }
        else if (field.TransportFields is PublishedPlane<uint> plane) Scan(plane.Span, 0);
        else
        {
            for (int i = 0; i < count; i++) Include(i, field.TransportFields[i]);
        }
        return new(grid, requests);

        void Scan(ReadOnlySpan<uint> words, int offset)
        {
            for (int i = WildfireTransportFieldState.FindAsh(words); i >= 0;
                 i = WildfireTransportFieldState.FindAsh(words, i + 1))
                Include(offset + i, words[i]);
        }

        void Include(int cell, uint packed)
        {
            if (packed == 0) return;
            var state = WildfireTransportFieldState.Unpack(packed);
            if (state.Ash > TimberbornAshFieldService.MaxStrength)
                throw new InvalidOperationException("Current ash strength exceeds the simulator application range.");
            if (state.Ash == 0 || state.AshContamination != 0) return;
            requests.Add(new(cell, TimberbornAshFieldEntry.CleanGrowthMultiplier(state.Ash),
                WildfireAshQuality.Fertile, state.Ash));
        }
    }
}
