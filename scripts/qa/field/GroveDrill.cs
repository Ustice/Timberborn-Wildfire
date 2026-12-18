#if FOREST_DRILL
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Bindito.Core;
using Timberborn.GameSaveRepositorySystem;
using Timberborn.GameSceneLoading;
using Timberborn.SingletonSystem;
using UnityEngine;

namespace Wildfire.Research;

// Compiled only for the single disposable copy selected by the local launcher.
// Never pick the latest save. Returning to the menu must not restart the drill.
[Context("MainMenu")]
public sealed class GroveDrillConfiguration : Configurator
{
    protected override void Configure() => Bind<GroveDrill>().AsSingleton();
}

public sealed class GroveDrill(GameSceneLoader scene,GameSaveRepository files) : IUpdatableSingleton
{
    internal static readonly string Directory=typeof(GroveDrill).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>().Single(a=>a.Key=="ForestDrill").Value;
    internal static readonly string Name=Path.GetFileName(Directory);
    private static bool attempted;
    private int frames;

#if SEASON_WATCH
    private static bool ValidTrial() => File.Exists(Path.Combine(Directory, "season"));
#elif SENSOR_DRILL
    private static bool ValidTrial() => File.ReadAllText(Path.Combine(Directory, "faction")) is "Folktails" or "IronTeeth";
#elif BURN_DRILL
    private static bool ValidTrial() => File.ReadAllText(Path.Combine(Directory, "burn")) is "allow" or "corner" or "clear" or "resume" or "stand";
#elif WARDEN_DRILL
    private static bool ValidTrial() => File.ReadAllText(Path.Combine(Directory, "warden")) is "pause" or "observe" or "recall" or "empty";
#elif BELL_DRILL
    private static bool ValidTrial() => File.ReadAllText(Path.Combine(Directory, "bell")) is "pause" or "observe" or "resume" or "salvage" or "remove" or "held";
#else
    private static bool ValidTrial() => GroveTrial.HasOneDrillMode(Directory);
#endif

    public void UpdateSingleton()
    {
        if (attempted || ++frames!=90) return;
        attempted=true;
        const string prefix="QA-Wildfire-";
        if (!Name.StartsWith(prefix,StringComparison.Ordinal) || !Guid.TryParseExact(Name.Substring(prefix.Length),"N",out _) ||
            !Path.IsPathRooted(Directory) || !ValidTrial())
            throw new InvalidDataException("Missing disposable drill folder");
        var save=files.GetAllSaves().SingleOrDefault(s=>s.SaveName==Name);
        if (save==null) throw new InvalidDataException("Missing disposable drill save");
#if SEASON_WATCH
        Debug.Log("SEASON opening disposable settlement");
#elif SENSOR_DRILL
        Debug.Log("SENSOR opening disposable settlement");
#elif BURN_DRILL
        Debug.Log("BURN opening disposable settlement");
#elif WARDEN_DRILL
        Debug.Log("WARDEN opening disposable settlement");
#elif BELL_DRILL
        Debug.Log("BELL opening disposable settlement");
#else
        Debug.Log("GROVE starting forest drill");
#endif
        scene.StartSaveGame(save);
    }
}
#endif
