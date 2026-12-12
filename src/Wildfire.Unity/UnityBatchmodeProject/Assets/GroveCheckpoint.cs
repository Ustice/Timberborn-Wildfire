using System;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Playground
{
    public sealed partial class GroveVolume
    {
        // Local research format. Only the fixed grid at completed exchange boundaries.
        // The next exchange overwrites uptake. Budget is diagnostic only.
        private const int UniformFormat = 0x01465247;
        private const int Format = 0x02465247;

        // Previous formats always use the fixed positive-wind boundaries.
        private const int DirectionalFormat = 0x03465247;
        private const int FalloutFormat = 0x04465247;
        private const int TerrainFormat = 0x05465247;
        private const int TerrainFalloutFormat = 0x06465247;
        public bool Directional => air.Directional;

        public byte[] Capture()
        {
            if (Tick == 0 || Tick % Interval != 0 || period != Interval ||
                pressure != Iterations || air.Width != 16 * Scale || air.Depth != 8 * Scale)
                throw new InvalidOperationException("Expected a completed fixed-grid exchange");
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            int format=Fallout!=null ? FalloutFormat : Directional ? DirectionalFormat : Format;
            if (air.Floors!=null) format=Fallout!=null ? TerrainFalloutFormat : TerrainFormat;
            writer.Write(format);
            writer.Write(Tick);
            if (air.Floors!=null)
            {
                writer.Write((byte)(air.Height/Scale-12));
                stream.Write(air.Elevations);
            }
            for (int i = 0; i < GroveFuel.Count; i++)
            {
                writer.Write(dose[i]);
                var tree = Fuel[i];
                writer.Write(tree != null);
                if (tree == null) continue;
                var fuel = tree.Capture();
                writer.Write(fuel.Remaining);
                writer.Write(fuel.Heat);
                writer.Write(fuel.Moisture);
                writer.Write(fuel.Rate);
                writer.Write(fuel.Initial);
            }
            Write<Vector2>(Gas);
            Write<Vector3>(air.Velocity);
            Write<float>(air.Pressure);
            if (Fallout!=null)
            {
                foreach (float fraction in Fallout.Fractions) writer.Write(fraction);
                var tags = new float[Fallout.AirCellCount];
                Fallout.ReadTags(tags);
                stream.Write(MemoryMarshal.AsBytes(tags.AsSpan()));
                Write<Vector4>(Fallout.Columns);
            }
            return stream.ToArray();

            void Write<T>(ComputeBuffer buffer) where T : unmanaged
            {
                var data = new T[buffer.count];
                buffer.GetData(data);
                stream.Write(MemoryMarshal.AsBytes(data.AsSpan()));
            }
        }

        public static GroveVolume Resume(ComputeShader atmosphere, ComputeShader transfer, byte[] bytes,
            ComputeShader settling = null)
        {
            using var stream = new MemoryStream(bytes, false);
            using var reader = new BinaryReader(stream);
            int version = reader.ReadInt32();
            bool terrain = version == TerrainFormat || version == TerrainFalloutFormat;
            bool tagged = version == FalloutFormat || version == TerrainFalloutFormat;
            if (tagged && !settling) throw new InvalidDataException("Missing ash shader");
            if (!terrain && !tagged && version != DirectionalFormat && version != Format && version != UniformFormat)
                throw new InvalidDataException("Unknown grove checkpoint");
            int tick = reader.ReadInt32();
            if (tick <= 0 || tick % Interval != 0) throw new InvalidDataException("Incomplete exchange");
            var grove = terrain ? ReadTerrain() : tagged || version == DirectionalFormat
                ? WithWind(atmosphere, transfer)
                : new GroveVolume(atmosphere, transfer);
            try
            {
                for (int i = 0; i < GroveFuel.Count; i++)
                {
                    float value = reader.ReadSingle();
                    if (!float.IsFinite(value) || value < 0) throw new InvalidDataException("Invalid dose");
                    grove.dose[i] = value;
                    byte flag = reader.ReadByte();
                    if (flag == 0) continue;
                    if (flag != 1) throw new InvalidDataException("Invalid tree presence flag");
                    var fuel = new TreeFuelState(reader.ReadDouble(), reader.ReadDouble(),
                        reader.ReadDouble(), reader.ReadDouble(),
                        version == UniformFormat ? TreeFuel.Capacity : reader.ReadDouble());
                    grove.Fuel.Restore(i % GroveFuel.Width, i / GroveFuel.Width, fuel);
                }
                // Finish the initialization dispatch before uploading saved buffers.
                grove.Gas.GetData(new Vector2[1], 0, 0, 1);
                var gas = Read<Vector2>(grove.Gas);
                Read<Vector3>(grove.air.Velocity);
                Read<float>(grove.air.Pressure);
                if (tagged)
                {
                    var fractions = new float[GroveFuel.Count];
                    for (int i = 0; i < fractions.Length; i++)
                    {
                        float value = reader.ReadSingle();
                        if (!(value >= 0 && value <= 1)) throw new InvalidDataException("Invalid source fraction");
                        fractions[i] = value;
                    }
                    var ash = grove.TrackFallout(settling, fractions);
                    var airborne = ReadData<float>(ash.AirCellCount);
                    for (int i = 0; i < airborne.Length; i++) Check(gas[i].x, airborne[i]);
                    ash.RestoreTags(airborne);
                    foreach (var column in Read<Vector4>(ash.Columns))
                    {
                        Check(column.x, column.y);
                        Check(column.z, column.w);
                    }
                }
                if (stream.Position != stream.Length) throw new InvalidDataException("Trailing checkpoint data");
                grove.air.ResumeAt(tick);
                return grove;
            }
            catch { grove.Dispose(); throw; }

            GroveVolume ReadTerrain()
            {
                int datum=reader.ReadByte();
                var heights=new int[GroveFuel.Count];
                for (int i=0;i<heights.Length;i++) heights[i]=reader.ReadByte();
                if (datum>AirVolume.MaxElevation || Array.Exists(heights,h=>h>AirVolume.MaxElevation))
                    throw new InvalidDataException("Invalid terrain elevation");
                return WithTerrain(atmosphere,transfer,heights,datum);
            }

            static void Check(float total, float part)
            {
                if (total < 0 || part < 0 || part > total + .00001f)
                    throw new InvalidDataException("Invalid tagged smoke or ash");
            }

            T[] Read<T>(ComputeBuffer buffer) where T : unmanaged
            {
                var data = ReadData<T>(buffer.count);
                buffer.SetData(data);
                return data;
            }

            T[] ReadData<T>(int count) where T : unmanaged
            {
                var data = new T[count];
                var raw = MemoryMarshal.AsBytes(data.AsSpan());
                if (stream.Read(raw) != raw.Length) throw new EndOfStreamException();
                foreach (float value in MemoryMarshal.Cast<byte,float>(raw))
                    if (!float.IsFinite(value)) throw new InvalidDataException("Nonfinite field");
                return data;
            }
        }
    }
}
