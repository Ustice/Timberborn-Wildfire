namespace Wildfire.Timberborn.Tests;

// The installed GameSaver and SaveWriter own the archive. Only the entries are supplied here.
internal static class NativeQaGameSaver
{
    internal static object Create(params Action<Stream>[] writers)
    {
        var native = NativeManagedTestContext.ProxyContracts;
        var saveSystem = native.LoadNative("Timberborn.SaveSystem");
        var entries = Array.CreateInstance(saveSystem.GetType("Timberborn.SaveSystem.ISaveEntryWriter")!, writers.Length);
        for (int i = 0; i < writers.Length; i++)
        {
            int index = i;
            entries.SetValue(NativePersistenceProxy.Create(entries.GetType().GetElementType()!, (method, args) =>
            {
                if (method.Name == "get_EntryName") return "native-" + index;
                if (method.Name != "WriteToSaveEntryStream") throw new NotSupportedException(method.Name);
                writers[index]((Stream)args[0]!);
                return null;
            }), i);
        }
        var writer = Activator.CreateInstance(saveSystem.GetType("Timberborn.SaveSystem.SaveWriter")!, [entries]);
        var saver = native.LoadNative("Timberborn.GameSaveRuntimeSystem").GetType("Timberborn.GameSaveRuntimeSystem.GameSaver")!;
        return Activator.CreateInstance(saver, [null, null, writer])!;
    }
}
