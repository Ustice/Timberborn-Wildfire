using Timberborn.SingletonSystem;
using UnityEngine;

namespace Wildfire.Timberborn.Qa;

// Legacy local transport. All game commands run through the settlement host.
public sealed class TimberbornQaCommandFileBridge : ILoadableSingleton, IUnloadableSingleton, IUpdatableSingleton
{
    private readonly TimberbornQaCommandHost _host;
    private readonly QaCommandMailbox _mailbox;

    internal TimberbornQaCommandFileBridge(TimberbornQaCommandHost host, ITimberbornQaCommandLogSink log)
    {
        _host = host;
        _mailbox = new QaCommandMailbox(Path.Combine(Application.persistentDataPath, "WildfireQA"),
            log, host.KnownCommands, host.Dispatch);
    }

    public void Load() => _mailbox.Load(_host.AccessMode);

    public void Unload() => _host.Unload();

    public void UpdateSingleton()
    {
        _host.Update();
        _mailbox.Poll();
    }
}
