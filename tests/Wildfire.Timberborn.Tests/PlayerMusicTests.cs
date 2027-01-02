using Wildfire.Timberborn.Audio;

namespace Wildfire.Timberborn.Tests;

public sealed class PlayerMusicTests
{
    [Fact]
    public void PlayerPackLoadsAndRendersFireResponseAndRelief()
    {
        var folder = Path.Combine(PlayerData(), "Music");
        string[] expected = ["bank.wav", "building.wav", "crisis.wav", "cues.tsv", "dry.wav",
            "entry.wav", "exhale.wav", "relief.wav", "spark.wav", "spread.wav", "taint.wav", "wardens.wav"];
        Assert.Equal(expected, Directory.EnumerateFileSystemEntries(folder)
            .Select(Path.GetFileName).Order(StringComparer.Ordinal));
        var files = ScoreFiles.Read(folder);
        Assert.Null(files.Accident);
        Assert.NotNull(files.Layers);
        Assert.Equal(14, File.ReadLines(Path.Combine(folder, "cues.tsv"))
            .Select(row => row.Split('\t')[0]).Distinct().Count());

        var mixer = new IncidentMixer(files);
        var bar = new float[ScoreTransport.Bar * ScoreFiles.Channels];
        mixer.Request(Passage.Building, ScoreColor.Crew | ScoreColor.Drought, 0);
        mixer.Render(bar);
        Assert.Contains(bar, sample => Math.Abs(sample) > .01f);
        mixer.Request(Passage.Relief, ScoreColor.Clear, 0);
        for (int i = 0; i < 6; i++) mixer.Render(bar);
        Assert.True(mixer.Finished);
    }

    private static string PlayerData()
    {
        if (Environment.GetEnvironmentVariable("WILDFIRE_QA_PACKAGE") is { Length: > 0 } package)
            return package;
        for (var root = new DirectoryInfo(AppContext.BaseDirectory); root != null; root = root.Parent)
        {
            var data = Path.Combine(root.FullName, "src/Wildfire.Timberborn/Data");
            if (Directory.Exists(data)) return data;
        }
        throw new DirectoryNotFoundException("Missing Wildfire player data.");
    }
}
