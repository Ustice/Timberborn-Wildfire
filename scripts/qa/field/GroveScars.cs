using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Research;

// Disposable living stand only. Each record contains the entity identity and
// two fuel amounts. Never use coordinates to attribute a previous fire.
internal static class GroveScars
{
    private const int Size=16+8+8;

    internal static string Capture(GroveFuel fuel, Guid[] owners)
    {
        using var stream=new MemoryStream();
        using var writer=new BinaryWriter(stream);
        double spent=0;
        for (int i=0;i<GroveFuel.Count;i++)
        {
            var tree=fuel[i];
            if (tree==null) continue;
            if (tree.Rate!=0) throw new InvalidOperationException("Cannot summarize an active fire");
            if (tree.Damage==PineDamage.Intact) continue;
            var scar=new PineScar(tree.Initial,tree.Remaining);
            writer.Write(owners[i].ToByteArray());
            writer.Write(scar.Initial);
            writer.Write(scar.Remaining);
            spent+=tree.Spent;
        }
        Debug.Log(FormattableString.Invariant($"GROVE scars saved {stream.Length/Size} spent={spent:F6} bytes={stream.Length}"));
        return Convert.ToBase64String(stream.ToArray());
    }

    internal static Dictionary<Guid,PineScar> Read(string encoded)
    {
        if (encoded.Length>4*((GroveFuel.Count*Size+2)/3))
            throw new InvalidDataException("Too many scar records");
        using var stream=new MemoryStream(Convert.FromBase64String(encoded),false);
        if (stream.Length%Size!=0) throw new InvalidDataException("Truncated scar record");
        using var reader=new BinaryReader(stream);
        var scars=new Dictionary<Guid,PineScar>();
        while (stream.Position<stream.Length)
        {
            var id=new Guid(reader.ReadBytes(16));
            var scar=new PineScar(reader.ReadDouble(),reader.ReadDouble());
            if (id==Guid.Empty || !scars.TryAdd(id,scar))
                throw new InvalidDataException("Invalid scar identity");
        }
        return scars;
    }
}
