using System.Runtime.Serialization;
using Timberborn.CameraSystem;
using Timberborn.Coordinates;
using Timberborn.MapStateSystem;
using Timberborn.QuickNotificationSystem;
using Timberborn.UILayoutSystem;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Core;
using Wildfire.Timberborn.Alerts;
using Wildfire.Timberborn.Beavers;
using Wildfire.Timberborn.Runtime;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

internal static class AlertBench
{
    internal static void Run()
    {
        var host = new GameObject("Warning bench");
        var settings = ScriptableObject.CreateInstance<PanelSettings>();
        try
        {
            var document = host.AddComponent<UIDocument>();
            document.panelSettings = settings;
            CheckWarnings(document.rootVisualElement);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(host);
            UnityEngine.Object.DestroyImmediate(settings);
        }
    }

    private static void CheckWarnings(VisualElement panel)
    {
        // Stand in for the presenter's single reusable label. The notification
        // service, layout container, camera service and grid conversion are native.
        var label = new Label { name = "Alert", pickingMode = PickingMode.Ignore };
        panel.Add(label);
        var layout = Empty<UILayout>();
        Set(layout, "_absoluteItems", panel);
        var notifications = new QuickNotificationService();
        notifications.AlertSent += (_, args) => label.text = args.Text;

        var map = Empty<MapSize>();
        Set(map, "<TerrainSize>k__BackingField", new Vector3Int(12, 12, 4));
        var camera = Empty<CameraService>();
        Set(camera, "_mapSize", map);
        Set(camera, "_cameraServiceSpec", FormatterServices.GetUninitializedObject(
            typeof(CameraService).Assembly.GetType("Timberborn.CameraSystem.CameraServiceSpec", true)));
        var focus = new TimberbornPlayerFireAlertCameraFocus(layout, camera, notifications);
        var sink = new TimberbornPlayerFireAlertSink(focus, new UnityTimberbornFireLogSink());
        var grid = new FireGrid(12, 12, 4);
        focus.Load();
        try
        {
            focus.ConfigureGrid(grid);
            sink.ConfigureGrid(grid);
            sink.PublishSmokeWarning(40, grid, new(1, 4, 1, false, RespiratoryHazard.Smoke, 2), "Coughing");
            sink.PublishSmokeWarning(41, grid, new(2, 4, 1, false, RespiratoryHazard.Smoke, 1), "Another cough");
            CheckTarget("Coughing", new(1, 4, 1));
            sink.PublishSmokeWarning(42, grid, new(5, 2, 2, true, RespiratoryHazard.ContaminatedSmoke, 1), "Choking");
            CheckTarget("Choking", new(5, 2, 2));
            notifications.SendWarningNotification("Choking");
            Require(label.pickingMode == PickingMode.Ignore, "Replacement retained stale focus");
            Debug.Log("BENCH smoke warnings focused both floors and released the shared alert");
        }
        finally { focus.Unload(); }

        void CheckTarget(string text, Vector3Int position)
        {
            Require(label.text == text && label.pickingMode == PickingMode.Position, "Wrong warning label");
            using var click = ClickEvent.GetPooled();
            Require(label.panel != null, "Missing UI panel");
            typeof(ClickEvent).GetProperty("button").SetValue(click, 0);
            click.target = label;
            label.SendEvent(click);
            Require(camera.Target == CoordinateSystem.GridToWorldCentered(position), $"Wrong warning location {camera.Target} for {position}");
        }
    }
}
