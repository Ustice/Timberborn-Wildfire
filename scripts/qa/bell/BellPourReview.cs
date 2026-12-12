using System.IO;
using Timberborn.CameraSystem;
using Timberborn.TimeSystem;
using UnityEngine;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Research;

internal sealed class BellPourReview(bool expected, bool film)
{
    private int count;
    private Transform current;
    private bool crossed, landed, tilted;
    private BellFilm recorder;
    private bool finished;
    public bool Recording => recorder && !finished;

    public bool Film(BorrowedDutyExecutor actor, Vector3 position, CameraService camera, SpeedManager speed)
    {
        if (!film || finished) return false;
        if (!recorder)
        {
            if (actor.Phase != BorrowedDutyPhase.ApproachingFire || position.x >= 27.2f) return false;
            speed.ChangeSpeed(1);
            recorder = new GameObject("Bell camera").AddComponent<BellFilm>();
        }
        camera.RestoreState(new CameraState(new Vector3(24.55f, 4.5f, 10.5f), -6.94f, 0, 22));
        if (actor.Phase == BorrowedDutyPhase.Returning && position.z > 12)
        {
            finished = true;
            recorder.StopAllCoroutines();
            speed.ChangeSpeed(2);
        }
        return true;
    }

    public void Inspect(BorrowedDutyExecutor actor, Transform model)
    {
        var root = model.Find("Wildfire.BucketSplash");
        if (!root || !root.gameObject.activeInHierarchy) { current = null; return; }
        if (!expected || actor.Phase != BorrowedDutyPhase.Returning || actor.GetComponent<WardenEquipment>().Loaded)
            throw new InvalidDataException("Splash without an empty return");
        if (current != root)
        {
            current = root;
            if (++count > 1) throw new InvalidDataException("Repeated pour");
        }
        if (!root.GetComponent<MeshRenderer>().enabled) throw new InvalidDataException("Invisible splash");
        var mesh = root.GetComponent<MeshFilter>().sharedMesh;
        var vertices = mesh.vertices;
        var triangles = mesh.triangles;
        for (int i = 0; i < triangles.Length; i += 3)
        {
            var a = vertices[triangles[i]];
            var ab = vertices[triangles[i + 1]] - a;
            var ac = vertices[triangles[i + 2]] - a;
            // Inactive drops have collapsed faces. Their positions cannot prove impact.
            if (Vector3.Cross(ab, ac).sqrMagnitude < 1e-12f) continue;
            var point = root.TransformPoint(a);
            crossed |= point.x > 24.2f && point.x < 24.6f && point.y > 4.35f;
            landed |= Vector3.Distance(point, new Vector3(23.5f, 4.08f, 10.5f)) < .24f;
        }
        foreach (var child in model.GetComponentsInChildren<Transform>(true))
            if (child.name.StartsWith("wildfire/characters/attachments/brigadebucket.folktails", System.StringComparison.Ordinal))
                tilted |= Vector3.Dot(child.up, model.up) < .35f;
        Debug.Log($"POUR sample {Time.time:F4} tilt={tilted} arc={crossed} hit={landed}");
    }

    public void Finish(string folder)
    {
        if (current || count != (expected ? 1 : 0) || (expected && !(tilted && crossed && landed)))
            throw new InvalidDataException($"Invalid pour count={count} tilt={tilted} arc={crossed} hit={landed}");
        if (film && (!recorder || !finished)) throw new InvalidDataException("Incomplete flight recording");
        if (recorder) recorder.Save(folder);
        Debug.Log($"POUR verified count={count} cleared=True");
    }
}
