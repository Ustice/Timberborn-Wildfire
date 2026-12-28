using System.Reflection;
using System.Runtime.Serialization;
using Timberborn.BlockingSystem;
using Timberborn.BlockSystem;
using Timberborn.StatusSystem;
using UnityEngine;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Resources;
using Wildfire.Timberborn.Runtime;
using Wildfire.Timberborn.Settings;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

internal static class ConstructionSafetyBench
{
    internal static void Run()
    {
        var host = new GameObject("Unfinished site");
        try
        {
            var resources = new NativeResourceCoordinator();
            var board = new ResponseBoard();
            var runtime = board.Runtime(resources);
            var persistence = new TimberbornRuntimePersistence();
            persistence.Load(() => "unreadable");
            var ashSites = new HashSet<BlockObject>();
            Set(runtime, "_persistence", persistence);
            Set(runtime, "_fireSystem", null);
            Set(runtime, "_ashSites", ashSites);
            var safety = new ConstructionFireSafety(runtime, new WildfireReleaseSettings(board), resources);
            var sites = (HashSet<FireConstructionSite>)typeof(ConstructionFireSafety)
                .GetField("_sites", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(safety);

            var block = Empty<BlockObject>();
            var state = FormatterServices.GetUninitializedObject(
                typeof(BlockObject).Assembly.GetType("Timberborn.BlockSystem.BlockObjectState", true));
            Set(block, "_blockObjectState", state);
            Set(block, "<PositionedBlocks>k__BackingField", Empty<PositionedBlocks>());
            var blocker = new BlockableObject();
            var site = new FireConstructionSite(safety);
            Bind(host, block, blocker, site);
            site.Awake();
            Set(site, "_closure", new ConstructionFireBlock(blocker));
            Set(site, "_offline", StatusToggle.CreatePriorityStatus("Offline", "Offline"));
            Set(site, "_status", StatusToggle.CreatePriorityStatus("Hot", "Hot"));
            int changes = 0;
            site.ValidationStateChanged += (_, _) => changes++;

            SetState(state, "_state", "Unfinished");
            site.OnEnterUnfinishedState();
            Require(!site.IsValid && ashSites.Contains(block), "Missed the initial hold or ash clearance");
            safety.UpdateSingleton();
            Require(sites.Contains(site) && !blocker.IsUnblocked && changes == 1, "No construction hold");

            var other = new object();
            blocker.Block(other);
            site.OnExitUnfinishedState();
            SetState(state, "_state", "Finished");
            safety.UpdateSingleton();
            Require(site.IsValid && !blocker.IsUnblocked && changes == 2, "Finished site lost another block");
            blocker.Unblock(other);
            Require(blocker.IsUnblocked && sites.Count == 0, "Finished site retained a block or monitoring");

            SetState(state, "_state", "Unfinished");
            site.OnEnterUnfinishedState();
            safety.UpdateSingleton();
            Require(!blocker.IsUnblocked && changes == 3, "Unfinished site did not rejoin safety checks");
            site.DeleteEntity();
            Require(sites.Count == 0, "Deleted site retained monitoring");
            Debug.Log("BENCH construction hold, completion, independent blocker, reactivation and deletion");
        }
        finally { UnityEngine.Object.DestroyImmediate(host); }
    }
}
