#if FAN_TRIAL
using System;
using System.IO;
using System.Linq;
using Timberborn.Automation;
using Timberborn.AutomationBuildings;
using Timberborn.EnterableSystem;
using Timberborn.MechanicalSystem;
using UnityEngine;
using Wildfire.Timberborn.Automation;

namespace Wildfire.Research;

public sealed partial class FanWatch
{
    private AirQualitySensor sensor;
    private bool Continuous => mode is "fixed-wide" or "fixed-fire";
    private int SensorThreshold => mode switch { "taint-wide" => 1, "high-fire" => 7, _ => 3 };

    private void ConnectSensor()
    {
        var input = fan.GetComponent<Automatable>();
        if (mode == "wire")
        {
            district.ClearPlot("Kohlrabi", 71, 59, 1, 1);
            sensor = district.AddBlock("Wildfire.AirQualitySensor.IronTeeth", new Vector3Int(71, 59, 16))
                .GetComponent<AirQualitySensor>();
            input.SetInput(sensor.GetComponent<Automator>());
            return;
        }
        sensor = entities.Entities.Select(e => e.GetComponent<AirQualitySensor>()).Single(s => s);
        if (!input.IsAutomated || input.Input != sensor.GetComponent<Automator>())
            throw new InvalidDataException("Lost fan wiring on load");
        if (Continuous) input.SetInput(null);
        if (mode == "taint-wide") sensor.SelectMetric(AirMetric.Contamination);
        if (mode is "taint-wide" or "high-fire")
            sensor.Configure(NumericComparisonMode.GreaterOrEqual, SensorThreshold);
    }

    private void WaitForDelivery(MechanicalNode node, Action<string> checkpoint, Action quit)
    {
        if (drive.GetComponent<Enterable>().EnterersInside.Count() != 4 || load.Actuals.PowerInput != 500)
        {
            steady = 0;
            return;
        }
        if (++steady < 8) return;
        if (sensor.Measurement != 0 || sensor.GetComponent<Automator>().State != AutomatorState.Off || fan.Power != 0 ||
            node.Actuals.PowerInput != 0 || node.Graph.PowerDemand != 500)
            throw new InvalidDataException($"Fan failed to idle in clean air: {sensor.Measurement}, {node.Actuals.PowerInput} HP");
        if (!dam) PrepareDelivery();
        if (!carriers.Any(Approaching)) return;
        TraceOutlet();
        checkpoint("ready");
        quit();
    }

    private void RecordCircuit(MechanicalNode node)
    {
        var graph = node.Graph;
        if (graph == null || graph != drive.GetComponent<MechanicalNode>().Graph || graph != load.Graph ||
            load.Actuals.PowerInput != 500 || drive.GetComponent<Enterable>().EnterersInside.Count() != 4)
            throw new InvalidDataException("Lost the shared wheel, its crew or the Numbercruncher load");
        var output = sensor.GetComponent<Automator>();
        var input = fan.GetComponent<Automatable>();
        bool taint = mode == "taint-wide";
        if (sensor.Metric != (taint ? AirMetric.Contamination : AirMetric.Smoke) ||
            sensor.Threshold != SensorThreshold || sensor.Mode != NumericComparisonMode.GreaterOrEqual ||
            sensor.Readings is not { } readings ||
            output.State != (sensor.Measurement >= sensor.Threshold ? AutomatorState.On : AutomatorState.Off) ||
            (Continuous ? input.IsAutomated : input.Input != output))
            throw new InvalidDataException("Unexpected circuit configuration or signal");
        Debug.Log($"FAN circuit={sample} smoke={readings.Smoke} taint={readings.Contamination} signal={(output.State == AutomatorState.On ? 1 : 0)} " +
            $"supply={graph.PowerSupply} demand={graph.PowerDemand} input={node.Actuals.PowerInput} credit={fan.Draft.Remainder}");
    }
}
#endif
