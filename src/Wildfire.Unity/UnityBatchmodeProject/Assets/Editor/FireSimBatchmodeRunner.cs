using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Wildfire.UnityBatchmode
{
    public static class FireSimBatchmodeRunner
    {
        private const int ThreadGroupSizeX = 8;
        private const int ThreadGroupSizeY = 8;
        private const int ThreadGroupSizeZ = 4;
        private const string GeneratedShaderAssetPath = "Assets/WildfireGenerated/FireSim.compute";

        public static void Capture()
        {
            try
            {
                ConfigureLogging();
                HarnessArguments arguments = HarnessArguments.Parse(Environment.GetCommandLineArgs());
                LogPhase("environment", "start", "project=" + Directory.GetCurrentDirectory());
                LogPhase("device", "info", "backend=" + SystemInfo.graphicsDeviceType + " device=" + SystemInfo.graphicsDeviceName +
                    " supportedRandomWriteTargetCount=" + SystemInfo.supportedRandomWriteTargetCount +
                    " maxComputeBufferInputsCompute=" + SystemInfo.maxComputeBufferInputsCompute);
                Fixture fixture = Fixture.Load(arguments.FixturePath);
                ComputeShader shader = LoadComputeShader(arguments.ShaderPath);
                Snapshot snapshot = DispatchFixture(shader, fixture, arguments.TickCount);
                snapshot.Write(arguments.OutputPath, fixture, arguments.TickCount);
                LogPhase("readback", "ok", "output=" + arguments.OutputPath);
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogError("wildfire_shader_harness phase=failure status=error message=\"" + Escape(exception.Message) + "\"");
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        internal static ComputeShader LoadComputeShader(string shaderPath)
        {
            LogPhase("compile", "start", "shader=" + shaderPath);
            if (!File.Exists(shaderPath))
            {
                throw new FileNotFoundException("FireSim.compute source was not found.", shaderPath);
            }

            string assetDirectory = Path.Combine(Application.dataPath, "WildfireGenerated");
            Directory.CreateDirectory(assetDirectory);
            string absoluteAssetPath = Path.Combine(assetDirectory, "FireSim.compute");
            File.Copy(shaderPath, absoluteAssetPath, overwrite: true);
            AssetDatabase.ImportAsset(GeneratedShaderAssetPath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            AssetDatabase.Refresh();

            ComputeShader shader = AssetDatabase.LoadAssetAtPath<ComputeShader>(GeneratedShaderAssetPath);
            if (shader == null)
            {
                throw new InvalidOperationException("Unity imported FireSim.compute but did not load a ComputeShader asset.");
            }

            foreach (string kernelName in new[] { "ApplyExternalChanges", "SimulateFullGrid" })
            {
                int kernel = shader.FindKernel(kernelName);
                if (!shader.IsSupported(kernel))
                    throw new InvalidOperationException("Compute kernel is not executable on this device: " + kernelName);
            }
            LogPhase("compile", "ok", "asset=" + GeneratedShaderAssetPath);
            return shader;
        }

        private static Snapshot DispatchFixture(ComputeShader shader, Fixture fixture, int tickCount)
        {
            int cellCount = checked(fixture.grid.width * fixture.grid.height * fixture.grid.depth);
            uint[] initialCells = fixture.packedCellValues.values.ConvertAll(cell => (uint)cell);
            if (initialCells.Length != cellCount)
            {
                throw new InvalidOperationException("Fixture cell count " + initialCells.Length + " did not match grid cell count " + cellCount + ".");
            }

            LogPhase("buffer", "start", "cells=" + cellCount);
            ComputeBuffer currentCells = null;
            ComputeBuffer nextCells = null;
            ComputeBuffer externalChanges = null;
            ComputeBuffer deltas = null;
            ComputeBuffer visualFields = null;
            ComputeBuffer currentAtmosphericFields = null;
            ComputeBuffer nextAtmosphericFields = null;
            ComputeBuffer companionFields = null;
            ComputeBuffer deltaCounter = null;
            MaterialHandoffFixtureBuffers material = null;

            try
            {
                material = new MaterialHandoffFixtureBuffers(fixture, cellCount, tickCount);
                currentCells = new ComputeBuffer(cellCount, sizeof(uint), ComputeBufferType.Structured);
                nextCells = new ComputeBuffer(cellCount, sizeof(uint), ComputeBufferType.Structured);
                externalChanges = new ComputeBuffer(Math.Max(1, cellCount), sizeof(uint) * 4, ComputeBufferType.Structured);
                deltas = new ComputeBuffer(checked(cellCount + externalChanges.count), sizeof(uint) * 5, ComputeBufferType.Append);
                visualFields = new ComputeBuffer(cellCount, sizeof(float) * 4, ComputeBufferType.Structured);
                currentAtmosphericFields = new ComputeBuffer(cellCount, sizeof(uint), ComputeBufferType.Structured);
                nextAtmosphericFields = new ComputeBuffer(cellCount, sizeof(uint), ComputeBufferType.Structured);
                companionFields = new ComputeBuffer(cellCount, sizeof(uint), ComputeBufferType.Structured);
                deltaCounter = new ComputeBuffer(1, sizeof(uint), ComputeBufferType.Raw);
                currentCells.SetData(initialCells);
                nextCells.SetData(initialCells);
                currentAtmosphericFields.SetData(CellArrayOrZeros(fixture.initialAtmosphericFields, cellCount, "initialAtmosphericFields"));
                nextAtmosphericFields.SetData(new uint[cellCount]);
                companionFields.SetData(CellArrayOrZeros(fixture.companionFields, cellCount, "companionFields"));
                LogPhase("buffer", "ok", "allocated=current,next,external,deltas,visual,atmospheric,companion");

                bool audit = Environment.GetEnvironmentVariable("WILDFIRE_AUDIT_CHANGED_FIELDS") == "1";
                int kernel = shader.FindKernel(audit ? "SimulateChangedFields" : "SimulateFullGrid");
                int applyKernel = shader.FindKernel(audit ? "ApplyChangedFields" : "ApplyExternalChanges");
                if (audit && (!shader.HasKernel("ApplyChangedFields") || !shader.HasKernel("SimulateChangedFields") ||
                              !shader.IsSupported(kernel) || !shader.IsSupported(applyKernel)))
                    throw new InvalidOperationException("Changed-field replay requires both filtered compute kernels.");
                var replay = audit ? new ChangedFieldReplay(currentCells, currentAtmosphericFields, companionFields, material) : null;
                fixture.ValidateExternalChanges(cellCount, tickCount);
                using var resistance = BindUnmanagedField(shader, kernel, cellCount);
                TickSnapshot[] ticks = new TickSnapshot[tickCount];
                for (int tick = 1; tick <= tickCount; tick += 1)
                {
                    LogPhase("dispatch", "start", "tick=" + tick);
                    deltas.SetCounterValue(0);
                    material.Upload(tick);
                    FireSimChangeGpu[] changes = fixture.ChangesForTick(tick);
                    uint[] appliedWords = new uint[changes.Length * 4];
                    if (changes.Length > 0)
                    {
                        externalChanges.SetData(changes);
                        Bind(
                            shader, applyKernel, fixture, tick,
                            currentCells, nextCells, externalChanges, deltas, visualFields,
                            currentAtmosphericFields, nextAtmosphericFields, companionFields);
                        material.Bind(shader, applyKernel);
                        shader.SetInt("ChangeCount", changes.Length);
                        shader.Dispatch(applyKernel, 1, 1, 1);
                        var applied = new FireSimChangeGpu[changes.Length];
                        externalChanges.GetData(applied, 0, 0, applied.Length);
                        for (int c = 0; c < applied.Length; c++)
                        {
                            appliedWords[c * 4] = applied[c].CellIndex;
                            appliedWords[c * 4 + 1] = applied[c].SetMask;
                            appliedWords[c * 4 + 2] = applied[c].AddFields;
                            appliedWords[c * 4 + 3] = applied[c].SetValues;
                        }
                        LogPhase("external-changes", "ok", "tick=" + tick + " count=" + changes.Length);
                    }

                    uint[] materialHeader = material.ReadHeader();
                    uint[] materialReceipts = material.ReadReceipts();
                    Bind(
                        shader,
                        kernel,
                        fixture,
                        tick,
                        currentCells,
                        nextCells,
                        externalChanges,
                        deltas,
                        visualFields,
                        currentAtmosphericFields,
                        nextAtmosphericFields,
                        companionFields);
                    material.Bind(shader, kernel);
                    shader.Dispatch(
                        kernel,
                        Groups(fixture.grid.width, ThreadGroupSizeX),
                        Groups(fixture.grid.height, ThreadGroupSizeY),
                        Groups(fixture.grid.depth, ThreadGroupSizeZ));
                    LogPhase("dispatch", "ok", "tick=" + tick);

                    LogPhase("readback", "start", "tick=" + tick);
                    var records = ReadDeltas(deltas, deltaCounter, deltas.count);
                    replay?.Verify(tick, records, materialHeader, materialReceipts,
                        nextCells, nextAtmosphericFields, companionFields, material);
                    var tickDeltas = FireDeltas(records, audit);
                    ticks[tick - 1] = new TickSnapshot(tick, tickDeltas, appliedWords, materialHeader, materialReceipts);
                    LogPhase("readback", "ok", "tick=" + tick + " deltas=" + tickDeltas.Length);
                    Swap(ref currentCells, ref nextCells);
                    Swap(ref currentAtmosphericFields, ref nextAtmosphericFields);
                }

                uint[] finalRawCells = new uint[cellCount];
                currentCells.GetData(finalRawCells);
                uint[] finalAtmosphericFields = new uint[cellCount];
                currentAtmosphericFields.GetData(finalAtmosphericFields);
                uint[] finalCompanionFields = new uint[cellCount];
                companionFields.GetData(finalCompanionFields);
                float[] visualSamples = new float[cellCount * 4];
                visualFields.GetData(visualSamples);
                return new Snapshot(
                    finalRawCells.ConvertAll(cell => (ushort)(cell & 0xFFFFu)),
                    finalAtmosphericFields,
                    finalCompanionFields,
                    ticks,
                    VisualChecksum(visualSamples), material.ReadTargets(), material.ReadSlots());
            }
            finally
            {
                Release(currentCells);
                Release(nextCells);
                Release(externalChanges);
                Release(deltas);
                Release(visualFields);
                Release(currentAtmosphericFields);
                Release(nextAtmosphericFields);
                Release(companionFields);
                Release(deltaCounter);
                material?.Dispose();
            }
        }

        internal static ComputeBuffer BindUnmanagedField(ComputeShader shader, int kernel, int cellCount)
        {
            var words = new uint[(cellCount + 31) / 32];
            var buffer = new ComputeBuffer(words.Length, sizeof(uint), ComputeBufferType.Structured);
            try
            {
                buffer.SetData(words);
                shader.SetBuffer(kernel, "IgnitionResistance", buffer);
                return buffer;
            }
            catch
            {
                buffer.Release();
                throw;
            }
        }

        internal static void Bind(
            ComputeShader shader,
            int kernel,
            Fixture fixture,
            int tick,
            ComputeBuffer currentCells,
            ComputeBuffer nextCells,
            ComputeBuffer externalChanges,
            ComputeBuffer deltas,
            ComputeBuffer visualFields,
            ComputeBuffer currentAtmosphericFields,
            ComputeBuffer nextAtmosphericFields,
            ComputeBuffer companionFields)
        {
            int cellCount = checked(fixture.grid.width * fixture.grid.height * fixture.grid.depth);
            shader.SetInt("Width", fixture.grid.width);
            shader.SetInt("Height", fixture.grid.height);
            shader.SetInt("Depth", fixture.grid.depth);
            shader.SetInt("CellCount", cellCount);
            shader.SetInt("Tick", tick);
            shader.SetInt("Seed", unchecked((int)fixture.seed));
            shader.SetInt("ChangeCount", 0);
            FixtureWind wind = fixture.wind ?? FixtureWind.None;
            shader.SetFloat("WindDirectionX", wind.directionX);
            shader.SetFloat("WindDirectionY", wind.directionY);
            shader.SetFloat("WindStrength", wind.strength);
            BindParameters(shader, fixture.parameters);
            shader.SetBuffer(kernel, "CurrentCells", currentCells);
            shader.SetBuffer(kernel, "NextCells", nextCells);
            shader.SetBuffer(kernel, "ExternalChanges", externalChanges);
            shader.SetBuffer(kernel, "Deltas", deltas);
            shader.SetBuffer(kernel, "VisualFields", visualFields);
            shader.SetBuffer(kernel, "CurrentAtmosphericFields", currentAtmosphericFields);
            shader.SetBuffer(kernel, "NextAtmosphericFields", nextAtmosphericFields);
            shader.SetBuffer(kernel, "CompanionFields", companionFields);
        }

        private static void BindParameters(ComputeShader shader, FixtureParameters parameters)
        {
            shader.SetFloat("VisualFireBaseIntensity", parameters.visualFireBaseIntensity);
            shader.SetFloat("VisualFireHeatWeight", parameters.visualFireHeatWeight);
            shader.SetFloat("VisualSmokeBaseIntensity", parameters.visualSmokeBaseIntensity);
            shader.SetFloat("VisualSmokeFuelWeight", parameters.visualSmokeFuelWeight);
            shader.SetFloat("VisualSmokeHeatWeight", parameters.visualSmokeHeatWeight);
            shader.SetFloat("VisualAshBaseIntensity", parameters.ashPresentationBaseIntensity);
            shader.SetFloat("VisualAshFuelWeight", parameters.ashPresentationFuelWeight);
            shader.SetFloat("VisualAshHeatWeight", parameters.ashPresentationHeatWeight);
            shader.SetFloat("VisualVisibilityHeatWeight", parameters.visualVisibilityHeatWeight);
            shader.SetFloat("VisualVisibilitySmokeWeight", parameters.visualVisibilitySmokeWeight);
            shader.SetFloat("VisualVisibilityAshWeight", parameters.ashPresentationVisibilityWeight);
            shader.SetInt("FireIgnitionBaseHeat", unchecked((int)parameters.ignitionPoint));
            shader.SetInt("FireWaterIgnitionPenalty", unchecked((int)parameters.fireWaterIgnitionPenalty));
            shader.SetInt("FireWaterFuelLock", 2);
            shader.SetInt("FireWaterEvaporationHeat", 2);
            shader.SetInt("FireFlammabilityBurnPressure", 2);
            shader.SetInt("FireWaterBurnPressurePenalty", 0);
            shader.SetInt("FireBurnHeatBase", unchecked((int)parameters.fireBurnHeatBase));
            shader.SetInt("FireFuelHeatWeight", unchecked((int)parameters.fireFuelHeatWeight));
            shader.SetInt("FireCoolingBase", 0);
            shader.SetInt("FireFuelBurnDownPressureNumerator", unchecked((int)parameters.fireFuelBurnDownPressureNumerator));
            shader.SetInt("FireFuelBurnDownPressureDenominator", unchecked((int)parameters.fireFuelBurnDownPressureDenominator));
            shader.SetInt("FireFuelBurnDownRollSeed", unchecked((int)parameters.fireFuelBurnDownRollSeed));
        }

        private static uint[] CellArrayOrZeros(uint[] values, int cellCount, string fieldName)
        {
            if (values == null || values.Length == 0)
            {
                return new uint[cellCount];
            }

            if (values.Length != cellCount)
            {
                throw new InvalidOperationException(
                    "Fixture " + fieldName + " count " + values.Length + " did not match grid cell count " + cellCount + ".");
            }

            return values;
        }

        private static CellDeltaGpu[] ReadDeltas(ComputeBuffer deltas, ComputeBuffer deltaCounter, int capacity)
        {
            uint[] counter = new uint[1];
            ComputeBuffer.CopyCount(deltas, deltaCounter, 0);
            deltaCounter.GetData(counter);
            if (counter[0] > capacity)
            {
                throw new InvalidOperationException("Delta append counter returned " + counter[0] + " for capacity " + capacity + ".");
            }

            int deltaCount = checked((int)counter[0]);
            if (deltaCount == 0)
            {
                return Array.Empty<CellDeltaGpu>();
            }

            CellDeltaGpu[] raw = new CellDeltaGpu[deltaCount];
            deltas.GetData(raw, 0, 0, deltaCount);
            return raw;
        }

        private static DeltaSnapshot[] FireDeltas(CellDeltaGpu[] raw, bool audit)
        {
            var snapshots = new System.Collections.Generic.List<DeltaSnapshot>(raw.Length);
            foreach (var record in raw)
            {
                if (audit && ((record.OldCell ^ record.NewCell) & 0xffffu) == 0) continue;
                snapshots.Add(new DeltaSnapshot(checked((int)record.Index),
                    (ushort)(record.OldCell & 0xffffu), (ushort)(record.NewCell & 0xffffu),
                    record.TargetId, record.SlotId));
            }
            return snapshots.ToArray();
        }

        private static string VisualChecksum(float[] samples)
        {
            uint hash = 2166136261u;
            for (int index = 0; index < samples.Length; index += 1)
            {
                byte[] sampleBytes = BitConverter.GetBytes(samples[index]);
                for (int byteIndex = 0; byteIndex < sampleBytes.Length; byteIndex += 1)
                {
                    hash ^= sampleBytes[byteIndex];
                    hash *= 16777619u;
                }
            }

            return "visual-fnv1a32:" + hash.ToString("X8", CultureInfo.InvariantCulture);
        }

        private static int Groups(int dimension, int groupSize)
        {
            return (dimension + groupSize - 1) / groupSize;
        }

        private static void Swap(ref ComputeBuffer left, ref ComputeBuffer right)
        {
            ComputeBuffer oldLeft = left;
            left = right;
            right = oldLeft;
        }

        private static void Release(ComputeBuffer buffer)
        {
            if (buffer != null)
            {
                buffer.Release();
            }
        }

        private static void LogPhase(string phase, string status, string detail)
        {
            Debug.Log("wildfire_shader_harness phase=" + phase + " status=" + status + " " + detail);
        }

        private static void ConfigureLogging()
        {
            Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
            Application.SetStackTraceLogType(LogType.Warning, StackTraceLogType.None);
        }

        private static string Escape(string value)
        {
            return value.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }
    }

    internal sealed class HarnessArguments
    {
        public string FixturePath;
        public string ShaderPath;
        public string OutputPath;
        public int TickCount;

        public static HarnessArguments Parse(string[] args)
        {
            string fixture = ValueAfter(args, "--fixture");
            string shader = ValueAfter(args, "--shader");
            string output = ValueAfter(args, "--output");
            string tickText = ValueAfter(args, "--ticks");
            int ticks;
            if (!int.TryParse(tickText, NumberStyles.Integer, CultureInfo.InvariantCulture, out ticks) || ticks <= 0)
            {
                throw new ArgumentException("--ticks must be a positive integer.");
            }

            return new HarnessArguments
            {
                FixturePath = fixture,
                ShaderPath = shader,
                OutputPath = output,
                TickCount = ticks,
            };
        }

        private static string ValueAfter(string[] args, string name)
        {
            for (int index = 0; index < args.Length - 1; index += 1)
            {
                if (args[index] == name && !string.IsNullOrEmpty(args[index + 1]))
                {
                    return args[index + 1];
                }
            }

            throw new ArgumentException("Missing required argument " + name + ".");
        }
    }

    [Serializable]
    internal sealed class Fixture
    {
        public int formatVersion;
        public string scenario;
        public uint seed;
        public FixtureGrid grid;
        public FixtureLayer selectedLayer;
        public PackedCellValues packedCellValues;
        public uint[] initialAtmosphericFields;
        public uint[] companionFields;
        public uint[] initialTargetIds;
        public uint[] initialSlotIds;
        public FixtureMaterialHandoff[] materialHandoffs;
        public FixtureWind wind;
        public FixtureParameters parameters;
        public FixtureExternalChanges[] externalChanges;

        public void ValidateExternalChanges(int cellCount, int tickCount)
        {
            var seenTicks = new System.Collections.Generic.HashSet<int>();
            foreach (FixtureExternalChanges batch in externalChanges ?? new FixtureExternalChanges[0])
            {
                if (batch.tick <= 0 || batch.tick > tickCount || !seenTicks.Add(batch.tick))
                {
                    throw new InvalidOperationException("External changes require one batch per tick within the requested capture.");
                }

                if (batch.words == null || batch.words.Length % 4 != 0 || batch.words.Length / 4 > cellCount)
                {
                    throw new InvalidOperationException("External change words exceed upload capacity or contain a partial command.");
                }

                for (int offset = 0; offset < batch.words.Length; offset += 4)
                {
                    if (batch.words[offset] >= cellCount)
                    {
                        throw new InvalidOperationException("External change cell index is outside the fixture grid.");
                    }
                }
            }
        }

        public FireSimChangeGpu[] ChangesForTick(int tick)
        {
            foreach (FixtureExternalChanges batch in externalChanges ?? new FixtureExternalChanges[0])
            {
                if (batch.tick != tick)
                {
                    continue;
                }

                FireSimChangeGpu[] changes = new FireSimChangeGpu[batch.words.Length / 4];
                for (int index = 0; index < changes.Length; index++)
                {
                    int offset = index * 4;
                    changes[index] = new FireSimChangeGpu
                    {
                        CellIndex = batch.words[offset],
                        SetMask = batch.words[offset + 1],
                        AddFields = batch.words[offset + 2],
                        SetValues = batch.words[offset + 3],
                    };
                }

                return changes;
            }

            return new FireSimChangeGpu[0];
        }

        public static Fixture Load(string path)
        {
            if (!File.Exists(path))
            {
                throw new FileNotFoundException("Fixture JSON was not found.", path);
            }

            Fixture fixture = JsonUtility.FromJson<Fixture>(File.ReadAllText(path, Encoding.UTF8));
            if (fixture == null || fixture.formatVersion != 1 || fixture.grid == null || fixture.packedCellValues == null || fixture.parameters == null)
            {
                throw new InvalidOperationException("Fixture JSON is missing required shader snapshot fields or parameters; export it with the current fixture serializer.");
            }

            return fixture;
        }
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    internal struct FireSimChangeGpu
    {
        public uint CellIndex;
        public uint SetMask;
        public uint AddFields;
        public uint SetValues;
    }

    [Serializable]
    internal sealed class FixtureExternalChanges
    {
        public int tick;
        public uint[] words;
    }

    [Serializable]
    internal sealed class FixtureParameters
    {
        public float visualFireBaseIntensity;
        public float visualFireHeatWeight;
        public float visualSmokeBaseIntensity;
        public float visualSmokeFuelWeight;
        public float visualSmokeHeatWeight;
        public float ashPresentationBaseIntensity;
        public float ashPresentationFuelWeight;
        public float ashPresentationHeatWeight;
        public float visualVisibilityHeatWeight;
        public float visualVisibilitySmokeWeight;
        public float ashPresentationVisibilityWeight;
        public uint ignitionPoint;
        public uint fireWaterIgnitionPenalty;
        public uint fireBurnHeatBase;
        public uint fireFuelHeatWeight;
        public uint fireFuelBurnDownPressureNumerator;
        public uint fireFuelBurnDownPressureDenominator;
        public uint fireFuelBurnDownRollSeed;
    }

    [Serializable]
    internal sealed class FixtureGrid
    {
        public int width;
        public int height;
        public int depth;
    }

    [Serializable]
    internal sealed class FixtureLayer
    {
        public int index;
        public int offset;
        public int cellCount;
    }

    [Serializable]
    internal sealed class PackedCellValues
    {
        public string valueType;
        public string indexOrder;
        public ushort[] values;
    }

    [Serializable]
    internal sealed class FixtureWind
    {
        public static readonly FixtureWind None = new FixtureWind
        {
            directionX = 0f,
            directionY = 0f,
            strength = 0f,
        };

        public float directionX;
        public float directionY;
        public float strength;
    }

    internal struct CellDeltaGpu
    {
        public uint Index;
        public uint OldCell;
        public uint NewCell;
        public uint TargetId;
        public uint SlotId;
    }

    internal static class ArrayExtensions
    {
        public static TResult[] ConvertAll<TSource, TResult>(this TSource[] values, Func<TSource, TResult> convert)
        {
            TResult[] result = new TResult[values.Length];
            for (int index = 0; index < values.Length; index += 1)
            {
                result[index] = convert(values[index]);
            }

            return result;
        }
    }
}
