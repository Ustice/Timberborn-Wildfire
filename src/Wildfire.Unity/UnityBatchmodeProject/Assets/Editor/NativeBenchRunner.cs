using System;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace Wildfire.Playground
{
    public static class NativeBenchRunner
    {
        public static void Run()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Batch mode only");
            string managed = Environment.GetEnvironmentVariable("TIMBERBORN_MANAGED");
            string probe = Environment.GetEnvironmentVariable("NATIVE_BENCH");
            Assembly Resolve(object _, ResolveEventArgs args)
            {
                string name = new AssemblyName(args.Name).Name;
                if (name == "Wildfire.Timberborn" || name == "Wildfire.Core")
                    return Assembly.LoadFrom(Path.Combine(Path.GetDirectoryName(probe), name + ".dll"));
                if (name != "System.Collections.Immutable" && !name.StartsWith("Timberborn.", StringComparison.Ordinal) && name != "Bindito.Core")
                    return null;
                return Assembly.LoadFrom(Path.Combine(managed, name + ".dll"));
            }
            AppDomain.CurrentDomain.AssemblyResolve += Resolve;
            try
            {
                Assembly.LoadFrom(probe).GetType("Wildfire.Research.NativeBench", true)
                    .GetMethod("Run", BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
            }
            finally { AppDomain.CurrentDomain.AssemblyResolve -= Resolve; }
        }
    }
}
