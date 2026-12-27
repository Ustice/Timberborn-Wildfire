using System.Reflection;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Runtime;

// Unity's Mac player compiles managed methods on first use. Request the
// entry points for the main dispatch path while the settlement is loading.
// Never call through an address or retain it beyond the lookup.
internal static class FireDispatchWarmup
{
    private static int _attempted;

    internal static void DuringLoad(ITimberbornFireLogSink log)
    {
        if (Application.platform != RuntimePlatform.OSXPlayer || Type.GetType("Mono.Runtime") is null ||
            Interlocked.Exchange(ref _attempted, 1) != 0) return;
        try
        {
            // PrepareMethod alone did not compile the methods on this Mono player.
            foreach (var method in Candidates())
                _ = method.MethodHandle.GetFunctionPointer();
        }
        catch (Exception exception)
        {
            // A missing or unsupported entry point leaves normal first-use compilation in charge.
            log.Warning($"wildfire_dispatch_warmup_skipped reason={exception.GetType().Name}");
        }
    }

    // Explicit Wildfire types only. Avoid scanning Unity, game or other mod assemblies.
    internal static IEnumerable<MethodInfo> Candidates()
    {
        const BindingFlags declared = BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static |
            BindingFlags.NonPublic | BindingFlags.Public;
        foreach (var type in DispatchTypes())
        {
            foreach (var method in type.GetMethods(declared))
            {
                if (method.IsSpecialName || method.IsAbstract || method.ContainsGenericParameters ||
                    method.GetMethodBody() is null) continue;
                yield return method;
            }
        }
    }

    private static Type[] DispatchTypes() => new[]
    {
        typeof(TimberbornInitialWorldProjectionProvider), typeof(TimberbornInitialEnvironmentCapture),
        typeof(TimberbornOwnedLifecycleObservation), typeof(TimberbornOwnedRestoreObservation),
        typeof(TimberbornOwnedWorldSession<TimberbornComputeFireSimulator>), typeof(TimberbornNativeMaterialRegistry),
        typeof(TimberbornDesiredMaterialReconciliation), typeof(TimberbornFloodContact),
        typeof(TimberbornFireRuntime), typeof(TimberbornFireSystem), typeof(TimberbornFixedCadenceFireDispatcher),
        typeof(TimberbornComputeFireSimulator), typeof(FireSimStepCoordinator), typeof(NativeResourceCoordinator),
        typeof(TimberbornFireDeltaConsumer), typeof(TimberbornFireDeltaConsumerSummary), typeof(TimberbornOwnedDeltaConsumer),
        typeof(FireDeltaCounts), typeof(FireStepConsequences), typeof(FireDeltaHistory), typeof(FireDeltaHistory.RollbackObservation),
        typeof(TimberbornOwnedBurnOrigins), typeof(TimberbornAshFieldService),
        typeof(TimberbornBeaverFieldExposureTelemetry), typeof(TimberbornBeaverFieldBehaviorDispatcher)
    };
}
