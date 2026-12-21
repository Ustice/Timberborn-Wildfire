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
            CheckNozzle(model, root.position, Target);
        }

        var target = Target;
        var path = target - root.position;
        foreach (var point in WaterReview.Surface(root))
        {
            float along = Vector3.Dot(point - root.position, path) / path.sqrMagnitude;
            crossed |= along > .35f && along < .65f && Vector3.Distance(point, root.position + path * along) < .2f;
            landed |= Vector3.Distance(point, target) < .22f;
        }
        Debug.Log($"JET sample {Time.time:F4} pass={count} crossed={crossed} hit={landed}");
    }

    // The refill route can bring the Warden to a different side of the pine.
    private Vector3 Target => new(27.5f, 4.08f + count - 1, 10.5f);

    private static void CheckNozzle(Transform model, Vector3 origin, Vector3 target)
    {
        var wand = model.GetComponentsInChildren<MeshRenderer>().Single(r => r.enabled &&
            r.transform.parent.name.StartsWith("wildfire/characters/attachments/wardenwand", StringComparison.Ordinal));
        float distance = wand.GetComponent<MeshFilter>().sharedMesh.vertices.Min(vertex =>
            Vector3.Distance(wand.transform.TransformPoint(vertex), origin));
        var facing = Vector3.ProjectOnPlane(target - model.position, Vector3.up).normalized;
        if (distance > .065f || Vector3.Dot(model.forward, facing) < .95f)
            throw new InvalidDataException($"Nozzle miss distance={distance:F4} facing={model.forward}");
        Debug.Log($"JET start distance={distance:F4} facing={model.forward}");
    }

    public void Finish(int expected)
    {
        if (current is not null || count != expected) throw new InvalidDataException("Unexpected spray count");
        Debug.Log($"JET verified count={count} cleared=True");
    }
}
