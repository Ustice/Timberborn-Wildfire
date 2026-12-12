using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using UnityEngine;

namespace Wildfire.Playground
{
    public static class WindCheck
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static void Set(object o, string name, object value) =>
            o.GetType().GetField(name, Private).SetValue(o, value);

        public static void Verify()
        {
            var managed = Environment.GetEnvironmentVariable("TIMBERBORN_MANAGED");
            Assembly Load(string name) => Assembly.LoadFrom(Path.Combine(managed, name + ".dll"));
            Assembly Resolve(object sender, ResolveEventArgs args)
            {
                var name = new AssemblyName(args.Name).Name;
                if (name.StartsWith("Unity") || !File.Exists(Path.Combine(managed, name + ".dll"))) return null;
                return Load(name);
            }
            AppDomain.CurrentDomain.AssemblyResolve += Resolve;
            var go = new GameObject("Wind observation");
            try
            {
                var particles = go.AddComponent<ParticleSystem>();
                var types = Load("Timberborn.Particles");
                var po = types.GetType("Timberborn.Particles.ParticlesObject", true);
                var array = Array.CreateInstance(po, 1);
                array.SetValue(Activator.CreateInstance(po, Private | BindingFlags.Public, null, new object[] { particles, 1f }, null), 0);
                var runner = Activator.CreateInstance(types.GetType("Timberborn.Particles.ParticlesRunner", true), Private | BindingFlags.Public, null, new object[] { null, array }, null);
                var wind = Load("Timberborn.WindSystem");
                object Empty(string type) => FormatterServices.GetUninitializedObject(wind.GetType("Timberborn.WindSystem." + type, true));
                var service = Empty("WindService");
                var controller = Empty("WindParticleController");
                Set(controller, "_windService", service);
                Set(controller, "_particlesRunner", runner);
                var update = controller.GetType().GetMethod("UpdateParticles", Private);
                var lines = File.ReadAllLines(Environment.GetEnvironmentVariable("WILDFIRE_CHANNEL_TRACE"));
                var replay = new ChannelReplay(lines);
                foreach (var frame in replay.Frames)
                {
                    var raw = lines[frame.Tick - 1].Split(',');
                    float Read(int i) => float.Parse(raw[i], CultureInfo.InvariantCulture);
                    Set(service, "<WindDirection>k__BackingField", new Vector2(Read(18), Read(19)));
                    Set(service, "<WindStrength>k__BackingField", Read(20));
                    update.Invoke(controller, null);
                    var force = particles.forceOverLifetime;
                    if (force.xMultiplier != frame.WindX || force.yMultiplier != 1 || force.zMultiplier != frame.WindZ)
                        throw new Exception($"Wind mismatch at tick {frame.Tick}: {force.xMultiplier}, {force.yMultiplier}, {force.zMultiplier}");
                }
                Debug.Log($"Particle force matched {replay.Frames.Length} samples");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
                AppDomain.CurrentDomain.AssemblyResolve -= Resolve;
            }
        }
    }
}
