using Wildfire.Core;
using Wildfire.Research;

namespace Wildfire.Timberborn.Tests;

public sealed class GroveIncidentTests : IDisposable
{
    private readonly string recording=Path.GetTempFileName();
    private readonly Guid[] owners=new Guid[GroveFuel.Count];

    public GroveIncidentTests()
    {
        for (int i=0; i<59; i++) owners[i]=Guid.NewGuid();
        File.WriteAllText(recording,"first weather");
    }

    public void Dispose() => File.Delete(recording);

    [Fact]
    public void RestoreOnlyUnderMatchingWeather()
    {
        var incident=new GroveIncident(recording,500);
        byte[] checkpoint=[3,1,4];
        string payload=incident.Capture(owners,header=>[..header,..checkpoint]);
        var restored=incident.Read(payload);
        Assert.Equal(owners,restored.Owners);
        Assert.Equal(checkpoint,restored.Volume.ToArray());
        Assert.Throws<InvalidDataException>(()=>new GroveIncident(recording,550).Read(payload));
        File.WriteAllText(recording,"second weather");
        Assert.Throws<InvalidDataException>(()=>new GroveIncident(recording,500).Read(payload));
    }

    [Fact]
    public void ForestEnvelopeSeparatesEarlierDeathsAndChecksTheWholeRoster()
    {
        var ids=new Guid[512];
        var prior=new bool[512];
        for (int i=0;i<140;i++) ids[i]=Guid.NewGuid();
        for (int i=0;i<20;i++) prior[i]=true;
        var forest=new GroveIncident(recording,400,true);
        byte[] bytes=[3,2,1];
        string text=forest.Capture(ids,header=>[..header,..bytes],prior);
        var restored=forest.Read(text);
        Assert.Equal(ids,restored.Owners);
        Assert.Equal(prior,restored.PriorDead);
        Assert.Equal(bytes,restored.Volume.ToArray());
        Assert.Equal(40+512*17,restored.Volume.Offset);
        Assert.Throws<InvalidDataException>(()=>forest.Capture(ids,header=>header,prior));
        Assert.Throws<InvalidDataException>(()=>forest.Capture(ids,header=>new byte[header.Length+1],prior));
        var small=new GroveIncident(recording,400);
        Assert.Throws<InvalidDataException>(()=>small.Read(text));
        Assert.Throws<InvalidDataException>(()=>forest.Read(small.Capture(owners,header=>[..header,..bytes])));
        Assert.Throws<InvalidDataException>(()=>forest.Capture(ids,header=>[..header,..bytes]));
        prior[1]=false;
        Assert.Throws<InvalidDataException>(()=>forest.Capture(ids,header=>[..header,..bytes],prior));
        prior[300]=true;
        Assert.Throws<InvalidDataException>(()=>forest.Capture(ids,header=>[..header,..bytes],prior));
        var raw=Convert.FromBase64String(text);
        raw[40+16*512]=2;
        Assert.Throws<InvalidDataException>(()=>forest.Read(Convert.ToBase64String(raw)));
        Assert.Throws<InvalidDataException>(()=>forest.Read(Convert.ToBase64String(raw[..100])));
    }

    [Fact]
    public void RejectMissingAndDuplicateOwnersBeforeGpuRead()
    {
        var incident=new GroveIncident(recording,500);
        byte[] Fail(byte[] _) => throw new Exception("Should not capture");
        owners[0]=Guid.Empty;
        Assert.Throws<InvalidDataException>(()=>incident.Capture(owners,Fail));
        owners[0]=owners[1];
        Assert.Throws<InvalidDataException>(()=>incident.Capture(owners,Fail));
    }

    [Fact]
    public async Task RejectCaptureFromAnotherThreadBeforeGpuRead()
    {
        var incident=new GroveIncident(recording,500);
        var failure=new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
        new Thread(()=>failure.SetResult(Record.Exception(()=>
            incident.Capture(owners,_=>throw new Exception("Should not capture"))))).Start();
        Assert.IsType<InvalidOperationException>(await failure.Task.WaitAsync(TimeSpan.FromSeconds(5)));
    }
}
