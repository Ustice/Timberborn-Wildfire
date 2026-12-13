using System;
using System.IO;
using System.Linq;
using Timberborn.Automation;
using Timberborn.AutomationBuildings;
using Timberborn.BlockSystem;
using Timberborn.Coordinates;
using Timberborn.EntitySystem;
using Timberborn.SelectionSystem;
using Timberborn.WaterBuildings;
using UnityEngine;
using Wildfire.Timberborn.Automation;

namespace Wildfire.Research;

// The only connection between the two air instruments is the player's layout.
// Density and available depth drive the gate. Contamination lights a separate indicator.
internal sealed class GroveAirCircuit
{
    private readonly AirQualitySensor _smoke, _taint;
    private readonly DepthSensor _depth;
    private readonly Indicator _lamp;
    private readonly Relay _relay;
    private readonly Floodgate _gate;

    public GroveAirCircuit(GroveFloodgate site, Floodgate gate, EntityRegistry entities, bool resumed, string choice)
    {
        _gate = gate;
        T Instrument<T>(string name, Vector3Int at, Orientation orientation = Orientation.Cw0)
            where T : global::Timberborn.BaseComponentSystem.BaseComponent
        {
            if (!resumed) return site.Build(name, at, orientation).GetComponent<T>();
            return entities.Entities.Select(e => e.GetComponent<T>()).Single(c => c && c.GetComponent<BlockObject>().Coordinates == at);
        }
        _smoke = Instrument<AirQualitySensor>("Wildfire.AirQualitySensor", new(22, 8, 4));
        _taint = Instrument<AirQualitySensor>("Wildfire.AirQualitySensor", new(23, 8, 4));
        _relay = Instrument<Relay>("Relay", new(24, 8, 4));
        _lamp = Instrument<Indicator>("Indicator", new(25, 8, 4));
        _depth = Instrument<DepthSensor>("DepthSensor", new(25, 11, 5), Orientation.Cw180);
        if (_depth.SensorCoordinates != new Vector3Int(25, 10, 5))
            throw new InvalidDataException($"Depth probe missed pond: {_depth.SensorCoordinates}");
        if (resumed) return;
        _taint.SelectMetric(AirMetric.Contamination);
        _taint.Configure(NumericComparisonMode.Greater, 0);
        _lamp.GetComponent<Automatable>().SetInput(_taint.GetComponent<Automator>());
        _depth.SetMode(NumericComparisonMode.Greater);
        var (minimumDepth, gateHeight) = choice switch
        {
            "air-high" => (1f, 0f),
            "air-low" => (.5f, 0f),
            "air-sill" => (.5f, .5f),
            "air-notch" => (.5f, .85f),
            "air-early" => (.8f, .85f),
            _ => throw new InvalidDataException("Unknown air circuit")
        };
        _depth.SetThreshold(4f + minimumDepth);
        _relay.SetMode(RelayMode.And);
        _relay.SetInput(_smoke.GetComponent<Automator>(), 0);
        _relay.SetInput(_depth.GetComponent<Automator>(), 1);
        _gate.SetAutomationHeightAndSynchronize(gateHeight);
        _gate.GetComponent<Automatable>().SetInput(_relay.GetComponent<Automator>());
    }

    public void Observe(long step, EntitySelectionService selection)
    {
        if (step == 0) selection.Select(_smoke);
        if (step == 8) selection.Select(_relay);
        if (step == 17) selection.Select(_taint);
        if (step == 29) selection.Select(_depth);
        if (step == 38) selection.Unselect();
        if (step == 52) selection.Select(_taint);
        if (step == 63) selection.Select(_lamp);
        if (step == 75) selection.Unselect();
        if (step is 2 or 3) ScreenCapture.CaptureScreenshot(Path.Combine(GroveDrill.Directory, $"signal-{step}.png"));
        if (step == 35) ScreenCapture.CaptureScreenshot(Path.Combine(GroveDrill.Directory, "depth.png"));
        var density = _smoke.Readings;
        var air = _taint.Readings;
        Debug.Log(FormattableString.Invariant($"BURN air={step} smoke={density?.Smoke}/{density?.Contamination} taint={air?.Smoke}/{air?.Contamination} depth={_depth.DepthFromFloor:R} threshold={_depth.ThresholdFromFloor:R} available={_depth.GetComponent<Automator>().State} relay={_relay.GetComponent<Automator>().State} input={_gate.IsInputOn} lamp={_lamp.State}"));
    }
}
