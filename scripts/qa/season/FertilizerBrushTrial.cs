using System;
using System.IO;
using System.Reflection;
using Timberborn.BlockSystem;
using UnityEngine;
using System.Linq;
using Wildfire.Timberborn.Tools;

namespace Wildfire.Research;

// Supply a mixed native selection to the real tool while the game is paused.
// The repeated block mimics a duplicate hit in an area selection.
internal sealed class FertilizerBrushTrial(TimberbornFertilizeTool tool,
    TimberbornFertilizeDesignationService orders, Func<string, int, int, BlockObject> find)
{
    private readonly BlockObject[] plants =
    {
        find("Kohlrabi", 67, 52), find("Kohlrabi", 68, 52), find("Kohlrabi", 68, 53),
        find("Kohlrabi", 67, 52), find("GathererFlag.IronTeeth", 59, 65)
    };
    private static MethodInfo Method(string name) =>
        typeof(TimberbornFertilizeTool).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new MissingMethodException(name);

    public void Observe(int frame, Action<string> checkpoint, Action quit)
    {
        if (frame is 15 or 75 or 30 or 90)
        {
            bool preview = frame is 15 or 75;
            Method(preview ? "Preview" : "ApplyDesignations").Invoke(tool, new object[] {
                plants.Select(b => b.CoordinatesAtBaseZ), false });
            if (preview) return;
            if (orders.FertilizeDesignationCount != 3) throw new InvalidDataException("Wrong mixed selection");
            checkpoint(frame == 30 ? "painted" : "again");
        }
        if (frame is 22 or 50 or 82 or 110)
            FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, $"brush-{frame}.png"));
        if (frame != 135) return;
        int Erase() => (int)Method("ApplyDesignations").Invoke(tool, new object[] {
            plants.Select(b => b.CoordinatesAtBaseZ), true });
        if (Erase() != 3 || Erase() != 0 || orders.FertilizeDesignationCount != 0)
            throw new InvalidDataException("Wrong cancellation count");
        checkpoint("erased");
        Debug.Log("BRUSH ripe plot marked and erased");
        quit();
    }
}
