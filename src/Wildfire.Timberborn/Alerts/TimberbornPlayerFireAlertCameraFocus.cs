using Timberborn.QuickNotificationSystem;
using Timberborn.CameraSystem;
using Timberborn.Coordinates;
using Timberborn.SingletonSystem;
using Timberborn.UILayoutSystem;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Core;

namespace Wildfire.Timberborn.Alerts;

// Timberborn reuses one Label for all quick notifications. Bind the action
// to the label itself so that wrapping, scale and visibility are native.
public sealed class TimberbornPlayerFireAlertCameraFocus : ILoadableSingleton,
    IUnloadableSingleton, ITimberbornPlayerNotificationSink
{
    private readonly UILayout _layout;
    private readonly CameraService _cameraService;
    private readonly QuickNotificationService _notifications;
    private readonly ITimberbornFireLogSink _logSink = new UnityTimberbornFireLogSink();
    private FireGrid? _grid;
    private VisualElement? _absoluteItems;
    private Label? _alert;
    private PickingMode _originalPicking;
    private int _cellIndex;

    public TimberbornPlayerFireAlertCameraFocus(UILayout layout, CameraService cameraService,
        QuickNotificationService notifications)
    {
        _layout = layout;
        _cameraService = cameraService;
        _notifications = notifications;
    }

    public void Load()
    {
        // UILayout exposes AddAbsoluteItem but no getter for its container.
        var marker = new VisualElement { pickingMode = PickingMode.Ignore };
        _layout.AddAbsoluteItem(marker);
        _absoluteItems = marker.parent;
        marker.RemoveFromHierarchy();
        _notifications.AlertSent += OnReplacement;
    }

    public void Unload()
    {
        _notifications.AlertSent -= OnReplacement;
        Clear();
        _absoluteItems = null;
        _grid = null;
    }

    public void ConfigureGrid(FireGrid grid)
    {
        Clear();
        _grid = grid;
    }

    public void SendWarning(TimberbornPlayerFireNotification notification)
    {
        _notifications.SendWarningNotification(notification.Message);
        if (notification.FocusCellIndex is not { } cellIndex) return;

        var label = _absoluteItems?.Q<Label>("Alert");
        if (label == null || label.text != notification.Message) return;
        _cellIndex = cellIndex;
        _alert = label;
        _originalPicking = label.pickingMode;
        label.pickingMode = PickingMode.Position;
        label.RegisterCallback<ClickEvent>(OnClick);
        _logSink.Info($"wildfire_timberborn_player_fire_alert_focus_ready cell_index={cellIndex}");
    }

    // The service sends AlertSent synchronously, before SendWarning returns.
    // Even a replacement with identical text must discard the old location.
    private void OnReplacement(object sender, QuickNotificationEventArgs args) => Clear();

    public void Clear()
    {
        if (_alert == null) return;
        _alert.UnregisterCallback<ClickEvent>(OnClick);
        _alert.pickingMode = _originalPicking;
        _alert = null;
    }

    private void OnClick(ClickEvent evt)
    {
        if (evt.button != 0 || evt.currentTarget != _alert) return;
        evt.StopPropagation();
        FocusCell(_cellIndex);
    }

    internal void FocusCell(int cellIndex)
    {
        if (_grid is not { } grid || (uint)cellIndex >= (uint)grid.CellCount) return;
        try
        {
            (int x, int y, int z) = grid.FromIndex(cellIndex);
            Vector3 worldPosition = CoordinateSystem.GridToWorldCentered(new Vector3Int(x, y, z));
            _cameraService.MoveTargetTo(worldPosition);
            _logSink.Info(
                "wildfire_timberborn_player_fire_alert_focused " +
                $"cell_index={cellIndex} " +
                $"x={x} y={y} z={z}");
        }
        catch (Exception exception)
        {
            _logSink.Warning(
                "wildfire_timberborn_player_fire_alert_focus_failed " +
                $"cell_index={cellIndex} " +
                $"message=\"{EscapeLogValue(exception.Message)}\"");
        }
    }

    private static string EscapeLogValue(string value)
    {
        return value.Replace('\\', '/').Replace('"', '\'');
    }
}
