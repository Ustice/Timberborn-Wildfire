using Bindito.Core;
using Timberborn.CoreUI;
using UnityEngine.UIElements;

namespace Wildfire.Timberborn.Compatibility;

internal static class TimberbornSettingsPanelAccess
{
    // SettingsBox is internal; its panel contract and the container lookup are public.
    private static readonly Type SettingsBoxType = Type.GetType(
        "Timberborn.SettingsSystemUI.SettingsBox, Timberborn.SettingsSystemUI", throwOnError: true)!;

    internal static ScrollView GetContent(IContainer container)
    {
        var panel = (IPanelController)container.GetInstance(SettingsBoxType);
        return panel.GetPanel().Q<ScrollView>("Content") ??
            throw new InvalidOperationException("Timberborn settings content is unavailable.");
    }
}
