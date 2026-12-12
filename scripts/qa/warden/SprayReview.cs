using System;
using System.IO;
using System.Linq;
using UnityEngine;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Research;

internal sealed class SprayReview
{
    private Transform current;
    private int count;
    private bool crossed, landed;

    public void Inspect(WardenExecutor actor, Transform model)
    {
        var root = model.Find("Wildfire.WardenSpray");
        if (!root || !root.gameObject.activeInHierarchy)
        {
            if (current is not null && !(crossed && landed))
                throw new InvalidDataException($"Incomplete jet {count} crossed={crossed} landed={landed}");
            current = null;
            return;
        }
        if (actor.Phase != WardenPhase.Returning || actor.GetComponent<WardenEquipment>().Loaded)
            throw new InvalidDataException("Spray without an empty return");
        if (current != root)
        {
            if (current is not null || ++count > 2) throw new InvalidDataException("Unexpected jet");
            current = root;
            crossed = landed = false;
            CheckNozzle(model, root.position);
        }

        var target = new Vector3(27.5f, 4.08f + count - 1, 10.5f);
        foreach (var point in WaterReview.Surface(root))
        {
            crossed |= point.x > 26.4f && point.x < 26.9f;
            landed |= Vector3.Distance(point, target) < .22f;
        }
        Debug.Log($"JET sample {Time.time:F4} pass={count} crossed={crossed} hit={landed}");
    }

    private static void CheckNozzle(Transform model, Vector3 origin)
    {
        var wand = model.GetComponentsInChildren<MeshRenderer>().Single(r => r.enabled &&
            r.transform.parent.name.StartsWith("wildfire/characters/attachments/wardenwand", StringComparison.Ordinal));
        float distance = wand.GetComponent<MeshFilter>().sharedMesh.vertices.Min(vertex =>
            Vector3.Distance(wand.transform.TransformPoint(vertex), origin));
        if (distance > .065f || model.forward.x < .95f)
            throw new InvalidDataException($"Nozzle miss distance={distance:F4} facing={model.forward}");
        Debug.Log($"JET start distance={distance:F4} facing={model.forward}");
    }

    public void Finish(bool paused)
    {
        if (current is not null || count != (paused ? 0 : 2)) throw new InvalidDataException("Unexpected spray count");
        Debug.Log($"JET verified count={count} cleared=True");
    }
}
