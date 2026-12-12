using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using Wildfire.Core;

namespace Wildfire.Research;

// Disposable recorded-wind trial. A checkpoint without the identities
// could transfer a burning trunk to a different pine after replacement.
internal sealed class GroveIncident
{
    private readonly byte[] wind;
    private readonly int offset;
    private readonly bool forest;
    private const int ForestVersion=-1;
    private int Tiles => forest ? GroveTrial.ForestExtent.Count : GroveFuel.Count;
    private readonly int ownerThread=Environment.CurrentManagedThreadId;

    public GroveIncident(string path,int offset,bool forest=false)
    {
        this.forest=forest;
        using var hash=SHA256.Create();
        using var stream=File.OpenRead(path);
        wind=hash.ComputeHash(stream);
        this.offset=offset;
    }

    public string Capture(ReadOnlySpan<Guid> owners,Func<byte[],byte[]> capture,ReadOnlySpan<bool> prior=default)
    {
        if (Environment.CurrentManagedThreadId!=ownerThread)
            throw new InvalidOperationException("Cannot capture GPU state outside the simulation thread");
        Validate(owners,prior);
        using var stream=new MemoryStream();
        using var writer=new BinaryWriter(stream);
        if (forest) writer.Write(ForestVersion);
        writer.Write(offset);
        writer.Write(wind);
        foreach (var id in owners) writer.Write(id.ToByteArray());
        if (forest) foreach (bool dead in prior) writer.Write(dead);
        // Only the identity envelope passes through this stream. The volume
        // writes its field data directly after the envelope in one allocation.
        var prefix=stream.ToArray();
        byte[] payload=capture(prefix);
        if (payload.Length<=prefix.Length || !payload.AsSpan(0,prefix.Length).SequenceEqual(prefix))
            throw new InvalidDataException("Missing volume or damaged envelope");
        return Convert.ToBase64String(payload);
    }

    public (Guid[] Owners,bool[] PriorDead,ArraySegment<byte> Volume) Read(string text)
    {
        if (text.Length>(forest ? 20 : 4)*1024*1024) throw new InvalidDataException("Oversized incident");
        var payload=Convert.FromBase64String(text);
        using var stream=new MemoryStream(payload,false);
        using var reader=new BinaryReader(stream);
        if (forest && reader.ReadInt32()!=ForestVersion) throw new InvalidDataException("Expected a forest incident");
        if (reader.ReadInt32()!=offset || !wind.AsSpan().SequenceEqual(reader.ReadBytes(wind.Length)))
            throw new InvalidDataException("Different wind recording or offset");
        if (stream.Length-stream.Position<=Tiles*(forest ? 17 : 16))
            throw new InvalidDataException("Missing incident data");
        var ids=new Guid[Tiles];
        for (int i=0;i<ids.Length;i++) ids[i]=new Guid(reader.ReadBytes(16));
        var prior=new bool[Tiles];
        if (forest)
        {
            for (int i=0;i<prior.Length;i++)
            {
                byte value=reader.ReadByte();
                if (value>1) throw new InvalidDataException("Invalid prior death flag");
                prior[i]=value==1;
            }
        }
        Validate(ids,prior);
        return (ids,prior,new ArraySegment<byte>(payload,(int)stream.Position,(int)(stream.Length-stream.Position)));
    }

    private void Validate(ReadOnlySpan<Guid> ids,ReadOnlySpan<bool> prior)
    {
        if (ids.Length!=Tiles || ((forest || !prior.IsEmpty) && prior.Length!=Tiles))
            throw new InvalidDataException("Invalid map dimensions");
        var occupied=new HashSet<Guid>();
        int dead=0;
        for (int i=0;i<ids.Length;i++)
        {
            var id=ids[i];
            if (id!=Guid.Empty && !occupied.Add(id)) throw new InvalidDataException("Duplicate pine");
            if (prior.IsEmpty || !prior[i]) continue;
            if (id==Guid.Empty) throw new InvalidDataException("Dangling death flag");
            dead++;
        }
        if (occupied.Count!=(forest ? 140 : 59) || dead!=(forest ? 20 : 0))
            throw new InvalidDataException("Unexpected original stand");
    }
}
