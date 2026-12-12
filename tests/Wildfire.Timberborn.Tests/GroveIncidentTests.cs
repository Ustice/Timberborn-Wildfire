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
        string payload=incident.Capture(owners,()=>checkpoint);
        var restored=incident.Read(payload);
        Assert.Equal(owners,restored.Owners);
        Assert.Equal(checkpoint,restored.Volume);
        Assert.Throws<InvalidDataException>(()=>new GroveIncident(recording,550).Read(payload));
        File.WriteAllText(recording,"second weather");
        Assert.Throws<InvalidDataException>(()=>new GroveIncident(recording,500).Read(payload));
    }

    [Fact]
    public void RejectMissingAndDuplicateOwnersBeforeGpuRead()
    {
        var incident=new GroveIncident(recording,500);
        byte[] Fail() => throw new Exception("Should not capture");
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
            incident.Capture(owners,()=>throw new Exception("Should not capture"))))).Start();
        Assert.IsType<InvalidOperationException>(await failure.Task.WaitAsync(TimeSpan.FromSeconds(5)));
    }
}
