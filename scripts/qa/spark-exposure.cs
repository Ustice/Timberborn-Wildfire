#:property PublishAot=false
#:project ../../src/Wildfire.Core/Wildfire.Core.csproj
using System.Text.Json;
using Wildfire.Core;

// Selection of at least one spark under controlled conditions. No pending
// inputs, GPU combustion, spread or crew response. No save or game process.
if (args.Length != 1) throw new ArgumentException("Pass the NewGameModes blueprint directory.");
const int day = 768;
const uint seeds = 65536;
var settings = NaturalIgnitionParameters.Default;
// The player build advances three fire steps in five native ticks.
int interval = checked((int)settings.IntervalTicks * 5 / 3);
if (interval * 3 != settings.IntervalTicks * 5) throw new InvalidOperationException("Check clock alignment");
if (interval <= 0) throw new InvalidOperationException("Expected a positive ignition interval");
int phases = 1;
while (phases * day % interval != 0) phases++;
var dry = new NaturalIgnitionCandidate(1, NaturalIgnitionKind.DeadVegetation,
    PackedCell.Pack(8, 0, 3, 0, 1, 0), 0, true);
var wet = dry with { SoilMoisture = 1 };
Console.WriteLine($"{seeds} synthetic seeds x {phases} dawns, one check per {interval} native ticks");
Console.WriteLine("Mode     days   dry throughout   dry after day 4   irrigated   one dry plant");
foreach (string mode in new[] { "Easy", "Normal", "Hard" })
{
    string file = Path.Combine(args[0], $"GameMode.{mode}.blueprint.json");
    using var json = JsonDocument.Parse(File.ReadAllText(file));
    var range = json.RootElement.GetProperty("GameModeSpec").GetProperty("DroughtDuration");
    foreach (string key in new[] { "Min", "Max" })
        Measure(mode, range.GetProperty(key).GetInt32());
}

void Measure(string mode, int days)
{
    const int plants = 2011, workshops = 8; // Registry sizes from the day 452 midgame trial.
    long exposed = 0, delayed = 0, irrigated = 0, sparse = 0;
    for (int phase = 0; phase < phases; phase++)
    {
        // Apply the full duration to successive synthetic dawns. Assign
        // each opportunity to the interval (start, end] that contains it.
        int start = (500 + phase) * day;
        int first = start / interval + 1;
        int last = (start + days * day) / interval;
        var positions = new HashSet<int>();
        var dryHit = new bool[seeds];
        var delayedHit = new bool[seeds];
        var wetHit = new bool[seeds];
        for (int index = first; index <= last; index++)
        {
            uint tick = (uint)index * settings.IntervalTicks;
            var window = NaturalIgnitionSample.At((uint)index, workshops, plants).Vegetation;
            // Up to 30 days, no plant appears twice. Thus each passing roll
            // covers distinct possible positions of a single isolated hazard.
            for (int i = 0; i < window.Count; i++)
                if (!positions.Add((window.Start + i) % plants))
                    throw new InvalidOperationException("Revisited plant, cannot add coverage");

            for (uint seed = 1; seed <= seeds; seed++)
            {
                bool Selected(NaturalIgnitionCandidate source) =>
                    NaturalIgnition.Evaluate([source], tick, seed, true, settings).CellIndex.HasValue;
                wetHit[seed - 1] |= Selected(wet);
                if (!Selected(dry)) continue;
                sparse += window.Count;
                dryHit[seed - 1] = true;
                if (index * interval > start + 4 * day) delayedHit[seed - 1] = true;
            }
        }
        exposed += dryHit.Count(hit => hit);
        delayed += delayedHit.Count(hit => hit);
        irrigated += wetHit.Count(hit => hit);
    }
    if (irrigated != 0) throw new InvalidOperationException("Irrigated source selected");
    double total = seeds * phases;
    Console.WriteLine($"{mode,-7} {days,4} {exposed / total,16:P2} {delayed / total,17:P2} {irrigated / total,11:P2} {sparse / total / plants,15:P2}");
}
