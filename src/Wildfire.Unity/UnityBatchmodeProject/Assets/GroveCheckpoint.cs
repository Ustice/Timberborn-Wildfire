using System;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Playground
{
    public sealed partial class GroveVolume
    {
        // Local research format. Only the gameplay resolution at completed exchanges.
        // The next exchange overwrites uptake. Budget is diagnostic only.
        // On Metal, many small uploads cost substantially more than reads.
        // These bounds limit temporary arrays without changing field layout.
        private const int ReadbackBlock = 32768;
        private const int UploadBlock = 131072;
        private const int UniformFormat = 0x01465247;
        private const int Format = 0x02465247;

        // Previous formats always use the fixed positive-wind boundaries.
        private const int DirectionalFormat = 0x03465247;
        private const int FalloutFormat = 0x04465247;
        private const int TerrainFormat = 0x05465247;
        private const int TerrainFalloutFormat = 0x06465247;
        private const int ForestFormat = 0x07465247;
        private const int ForestFalloutFormat = 0x08465247;
        public bool Directional => air.Directional;

        public byte[] Capture() => Capture(Array.Empty<byte>());

        // Leave space for the caller's identity envelope in the same array.
        // The payload retains the original on-disk layout, including float bits.
        public byte[] Capture(byte[] prefix)
        {
            if (Tick == 0 || Tick % Interval != 0 || period != Interval ||
                pressure != Iterations || air.Width != Extent.Columns * Scale || air.Depth != Extent.Rows * Scale)
                throw new InvalidOperationException("Expected a completed gameplay exchange");
            CollectTransfer();
            var bytes=new byte[checked(prefix.Length+CheckpointLength())];
            using var stream=new MemoryStream(bytes,true);
            using var writer=new BinaryWriter(stream);
            writer.Write(prefix);
            int format=Fallout!=null ? FalloutFormat : Directional ? DirectionalFormat : Format;
            if (air.Floors!=null) format=Fallout!=null ? TerrainFalloutFormat : TerrainFormat;
            bool forest = Extent.Columns != GroveFuel.Width || Extent.Rows != GroveFuel.Depth;
            if (forest) format = Fallout!=null ? ForestFalloutFormat : ForestFormat;
            writer.Write(format);
            writer.Write(Tick);
            if (forest)
            {
                writer.Write(checked((ushort)Extent.Columns));
                writer.Write(checked((ushort)Extent.Rows));
            }
            if (air.Floors!=null)
            {
                writer.Write((byte)(air.Height/Scale-12));
                stream.Write(air.Elevations);
            }
            for (int i = 0; i < Extent.Count; i++)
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
                if (Fallout.TracksTags) Write<float>(Fallout.TagBuffer);
                else stream.Position+=Fallout.AirCellCount*sizeof(float); // Fresh output is zeroed.
                Write<Vector4>(Fallout.Columns);
            }
            if (stream.Position!=bytes.Length) throw new InvalidDataException("Unexpected capture length");
            return bytes;

            void Write<T>(ComputeBuffer buffer) where T : unmanaged
            {
                // Bound temporary CPU storage even when the plume is large.
                // Unity offsets count typed elements, not bytes.
                var data = new T[Math.Min(buffer.count,ReadbackBlock)];
                for (int start=0;start<buffer.count;start+=ReadbackBlock)
                {
                    int length=Math.Min(data.Length,buffer.count-start);
                    buffer.GetData(data,0,start,length);
                    stream.Write(MemoryMarshal.AsBytes(data.AsSpan(0,length)));
                }
            }
        }

        private int CheckpointLength()
        {
            checked
            {
                int length=2*sizeof(int);
                if (Extent.Columns!=GroveFuel.Width || Extent.Rows!=GroveFuel.Depth) length+=2*sizeof(ushort);
                if (air.Floors!=null) length+=1+Extent.Count;
                length+=Extent.Count*(sizeof(float)+1);
                for (int i=0;i<Extent.Count;i++)
                    if (Fuel[i]!=null) length+=5*sizeof(double);
                length+=Gas.count*Gas.stride+air.Velocity.count*air.Velocity.stride+air.Pressure.count*air.Pressure.stride;
                if (Fallout!=null)
                    length+=(Extent.Count+Fallout.AirCellCount)*sizeof(float)+Fallout.Columns.count*Fallout.Columns.stride;
                return length;
            }
        }

        public static GroveVolume Resume(ComputeShader atmosphere, ComputeShader transfer, ArraySegment<byte> bytes,
            ComputeShader settling = null)
        {
            using var stream = new MemoryStream(bytes.Array, bytes.Offset, bytes.Count, false);
            using var reader = new BinaryReader(stream);
            int version = reader.ReadInt32();
            bool forest = version == ForestFormat || version == ForestFalloutFormat;
            bool terrain = forest || version == TerrainFormat || version == TerrainFalloutFormat;
            bool tagged = version == ForestFalloutFormat || version == FalloutFormat || version == TerrainFalloutFormat;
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
                for (int i = 0; i < grove.Extent.Count; i++)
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
                    grove.Fuel.Restore(i % grove.Extent.Columns, i / grove.Extent.Columns, fuel);
                }
                // Finish the initialization dispatch before uploading saved buffers.
                grove.Gas.GetData(new Vector2[1], 0, 0, 1);
                // Tagged smoke is a subset of gas, checked after its field
                // arrives. Other volumes need only a single block at a time.
                Vector2[] gas=null;
                if (tagged) gas=Read<Vector2>(grove.Gas);
                else Upload<Vector2>(grove.Gas);
                Upload<Vector3>(grove.air.Velocity);
                Upload<float>(grove.air.Pressure);
                if (tagged)
                {
                    var fractions = new float[grove.Extent.Count];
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
                grove.Fuel.SealSetup();
                grove.air.ResumeAt(tick);
                return grove;
            }
            catch { grove.Dispose(); throw; }

            GroveVolume ReadTerrain()
            {
                int width=forest ? reader.ReadUInt16() : GroveFuel.Width;
                int depth=forest ? reader.ReadUInt16() : GroveFuel.Depth;
                int datum=reader.ReadByte();
                // Do not trust dimensions from an archive to size GPU buffers.
                // Minimum includes all empty fuel records and no tree payloads.
                long cells=Scale*Scale*Scale*(12+datum);
                long bytesPerTile=1+5+cells*24+(tagged ? 4+cells*4+Scale*Scale*16 : 0);
                if (width<4 || depth<4 || width%4!=0 || depth%4!=0 ||
                    bytesPerTile*width*depth>stream.Length-stream.Position)
                    throw new InvalidDataException("Invalid forest dimensions or truncated payload");
                var extent=new GroveExtent(width,depth);
                var heights=new int[extent.Count];
                for (int i=0;i<heights.Length;i++) heights[i]=reader.ReadByte();
                if (datum>AirVolume.MaxElevation || Array.Exists(heights,h=>h>AirVolume.MaxElevation))
                    throw new InvalidDataException("Invalid terrain elevation");
                return WithTerrain(atmosphere,transfer,extent,heights,datum);
            }

            static void Check(float total, float part)
            {
                if (total < 0 || part < 0 || part > total + .00001f)
                    throw new InvalidDataException("Invalid tagged smoke or ash");
            }

            void Upload<T>(ComputeBuffer buffer) where T : unmanaged
            {
                var data = new T[Math.Min(buffer.count,UploadBlock)];
                for (int start=0;start<buffer.count;start+=UploadBlock)
                {
                    int length=Math.Min(data.Length,buffer.count-start);
                    ReadFloats(MemoryMarshal.AsBytes(data.AsSpan(0,length)));
                    buffer.SetData(data,0,start,length);
                }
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
                ReadFloats(MemoryMarshal.AsBytes(data.AsSpan()));
                return data;
            }

            void ReadFloats(Span<byte> raw)
            {
                if (stream.Read(raw) != raw.Length) throw new EndOfStreamException();
                foreach (float value in MemoryMarshal.Cast<byte,float>(raw))
                    if (!float.IsFinite(value)) throw new InvalidDataException("Nonfinite field");
            }
        }
    }
}
