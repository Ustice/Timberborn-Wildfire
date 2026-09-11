using System.Reflection;
using System.Runtime.CompilerServices;
using Wildfire.Timberborn.Persistence;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeOwnedQaCheckpointTests
{
    [Fact]
    public void FailedNativeCheckpointResumeKeepsOriginalPayloadAndBlocksSaveUntilExplicitStop()
    {
        using var native = new NativeManagedTestContext();
        var mod = native.LoadMod();
        var type = mod.GetType("Wildfire.Timberborn.Qa.TimberbornOwnedImportDiagnostics");
        if (type is null) { Assert.Null(mod.GetType("Wildfire.Timberborn.Qa.TimberbornOwnedQaSession")); return; }
        var diagnostics = RuntimeHelpers.GetUninitializedObject(type);
        var pending = type.GetField("_pendingCheckpoint", Flags)!;
        var restore = type.GetField("_restoreSession", Flags)!;
        var failure = new FailedRestore();
        var factory = typeof(FailedRestore).GetMethod(nameof(FailedRestore.Create))!.MakeGenericMethod(
            mod.GetType("Wildfire.Timberborn.Persistence.TimberbornWildfirePersistenceSnapshot")!,
            mod.GetType("Wildfire.Timberborn.Qa.TimberbornOwnedQaSession")!);
        restore.SetValue(diagnostics, factory.CreateDelegate(restore.FieldType, failure));
        string encoded = TimberbornWildfirePersistenceCodec.Encode(OwnedConsequenceHistoryCodecTests.Fixture());
        pending.SetValue(diagnostics, encoded);
        var resume = type.GetMethod("ResumeCheckpoint", Flags)!;
        for (int attempt = 1; attempt <= 2; attempt++)
        {
            var exception = Assert.Throws<TargetInvocationException>(() => resume.Invoke(diagnostics, null));
            Assert.Equal("native restore refused", Assert.IsType<InvalidOperationException>(exception.InnerException).Message);
            Assert.Equal(attempt, failure.Attempts);
            Assert.Equal(encoded, pending.GetValue(diagnostics));
            Assert.Null(type.GetField("_qaSession", Flags)!.GetValue(diagnostics));
            Assert.Equal(false, type.GetField("_persistSession", Flags)!.GetValue(diagnostics));
            Assert.IsType<InvalidOperationException>(Assert.Throws<TargetInvocationException>(() =>
                type.GetMethod("Save")!.Invoke(diagnostics, [null])).InnerException);
        }
        type.GetMethod("Unload")!.Invoke(diagnostics, null);
        Assert.Null(pending.GetValue(diagnostics));
        type.GetMethod("Save")!.Invoke(diagnostics, [null]); // Unarmed QA contributes no native singleton.
    }

    private sealed class FailedRestore
    {
        internal int Attempts;
        public TSession Create<TSnapshot, TSession>(TSnapshot snapshot)
        { Attempts++; throw new InvalidOperationException("native restore refused"); }
    }
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
}
