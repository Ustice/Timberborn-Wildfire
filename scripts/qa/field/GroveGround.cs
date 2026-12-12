using System;
using System.IO;
using Wildfire.Core;

namespace Wildfire.Research;

// Ground stays at its old position even after a
// lumberjack removes the original tree. Only settled material belongs here.
internal sealed class GroveGround
{
    private static int Size(int tiles) => checked(1+tiles*2*sizeof(double));
    private readonly AshDeposit[] cells;
    internal bool TestTag { get; }
    internal AshDeposit this[int tile] => cells[tile];

    internal GroveGround(bool testTag,int tiles=GroveFuel.Count)
    {
        TestTag=testTag;
        cells=new AshDeposit[tiles];
    }

    internal void Add(int tile,AshDeposit deposit) => cells[tile]=cells[tile].Combine(deposit);

    internal AshDeposit Collect(int tile,double capacity)
    {
        var (batch,left)=cells[tile].Collect(capacity);
        cells[tile]=left;
        return batch;
    }

    internal AshDeposit Total()
    {
        AshDeposit sum=default;
        foreach (var deposit in cells) sum=sum.Combine(deposit);
        return sum;
    }

    internal string Encode()
    {
        using var buffer=new MemoryStream(Size(cells.Length));
        using var writer=new BinaryWriter(buffer);
        writer.Write(TestTag);
        foreach (var deposit in cells)
        {
            writer.Write(deposit.Mass);
            writer.Write(deposit.Tagged);
        }
        return Convert.ToBase64String(buffer.ToArray());
    }

    internal static GroveGround Read(string text,int tiles=GroveFuel.Count)
    {
        int size=Size(tiles);
        if (text.Length!=4*((size+2)/3)) throw new InvalidDataException("Wrong ground size");
        using var buffer=new MemoryStream(Convert.FromBase64String(text),false);
        using var reader=new BinaryReader(buffer);
        if (buffer.Length!=size) throw new InvalidDataException("Truncated ground");
        byte mode=reader.ReadByte();
        if (mode>1) throw new InvalidDataException("Invalid source");
        var ground=new GroveGround(mode==1,tiles);
        for (int i=0;i<tiles;i++)
            ground.cells[i]=new AshDeposit(reader.ReadDouble(),reader.ReadDouble());
        return ground;
    }
}
