using Bindito.Core;
using Wildfire.Timberborn.FireBell;

namespace Wildfire.Timberborn.Qa;

// Installed once by the game configurator. Volunteer status also works
// for a restored trip when the opt-in trial cannot make new offers.
internal sealed class QaCommandBindings : Configurator
{
    protected override void Configure()
    {
        Bind<BorrowedDutyFixture>().AsSingleton();
        Bind<ITimberbornQaBorrowedDuty>().To<BorrowedDutyQaApi>().AsSingleton();
#if WILDFIRE_DEVELOPMENT_QA
        Bind<TimberbornOwnedImportDiagnostics>().AsSingleton();
        Bind<TimberbornNativeWaterTaintDiagnostics>().AsSingleton();
#endif
        Bind<TimberbornQaSession>().AsSingleton();
        Bind<TimberbornQaRuntimeCommands>().AsSingleton();
        Bind<ITimberbornQaSoilMoistureMapProbe>().To<TimberbornQaSoilMoistureMapProbe>().AsSingleton();
        Bind<ITimberbornQaCommandLogSink>().To<UnityTimberbornQaCommandLogSink>().AsSingleton();
        Bind<TimberbornQaCommandHost>().AsSingleton();
        Bind<TimberbornQaCommandFileBridge>().AsSingleton();
    }
}
