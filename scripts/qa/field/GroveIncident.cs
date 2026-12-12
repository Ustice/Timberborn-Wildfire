using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using Wildfire.Core;

namespace Wildfire.Research;

// Disposable, dry, recorded-wind trial. A checkpoint without the identities
// could transfer a burning trunk to a different pine after replacement.
internal sealed class GroveIncident
{
    private readonly byte[] wind;
    private readonly int offset;
    private readonly int ownerThread=Environment.CurrentManagedThreadId;

    public GroveIncident(string path,int offset)
    {
        using var hash=SHA256.Create();
        using var stream=File.OpenRead(path);
        wind=hash.ComputeHash(stream);
        this.offset=offset;
    }

    public string Capture(ReadOnlySpan<Guid> owners,Func<byte[]> capture)
    {
        if (Environment.CurrentManagedThreadId!=ownerThread)
            throw new InvalidOperationException("Cannot capture GPU state outside the simulation thread");
        Validate(owners);
        using var stream=new MemoryStream();
        using var writer=new BinaryWriter(stream);
        writer.Write(offset);
        writer.Write(wind);
        foreach (var id in owners) writer.Write(id.ToByteArray());
        writer.Write(capture());
        return Convert.ToBase64String(stream.GetBuffer(),0,(int)stream.Length);
    }

    public (Guid[] Owners,byte[] Volume) Read(string text)
    {
        if (text.Length>4*1024*1024) throw new InvalidDataException("Oversized incident");
        using var stream=new MemoryStream(Convert.FromBase64String(text),false);
        using var reader=new BinaryReader(stream);
        if (reader.ReadInt32()!=offset || !wind.AsSpan().SequenceEqual(reader.ReadBytes(wind.Length)))
            throw new InvalidDataException("Different wind recording or offset");
        var ids=new Guid[GroveFuel.Count];
        for (int i=0;i<ids.Length;i++) ids[i]=new Guid(reader.ReadBytes(16));
        Validate(ids);
        return (ids,reader.ReadBytes((int)(stream.Length-stream.Position)));
    }

    private static void Validate(ReadOnlySpan<Guid> ids)
    {
        if (ids.Length!=GroveFuel.Count) throw new InvalidDataException("Invalid map dimensions");
        var occupied=new HashSet<Guid>();
        foreach (var id in ids)
            if (id!=Guid.Empty && !occupied.Add(id)) throw new InvalidDataException("Duplicate pine");
        if (occupied.Count!=59) throw new InvalidDataException("Expected 59 pines");
    }
}
