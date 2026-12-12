using System.IO;
using Timberborn.CameraSystem;
using Timberborn.TimeSystem;
using UnityEngine;
using Wildfire.Timberborn.FireBell;

namespace Wildfire.Research;

// Read the actual imported pivots. The camera never writes a bell rotation.
internal sealed class AlarmReview
{
    private readonly FireBellStation bell;
    private readonly bool delivery;
    private readonly Transform yoke, striker, pull;
    private ResponseFilm recorder;
    private bool positive, negative, struck, tugged, continued, extinguished;
    private int settled;

    internal AlarmReview(FireBellStation bell, bool delivery)
    {
        this.bell = bell;
        this.delivery = delivery;
        yoke = bell.Transform.Find("#Finished/Scene Collection/#AlarmYoke");
        striker = yoke.Find("#AlarmStriker");
        pull = yoke.Find("#AlarmPull");
        foreach (var part in new[] { yoke, striker, pull })
            if (!part.gameObject.activeInHierarchy || !part.GetComponent<MeshFilter>().sharedMesh)
                throw new InvalidDataException("Missing alarm part");
    }

    internal void Inspect(long step, bool burning, CameraService camera, SpeedManager speed)
    {
        var center = bell.Transform.TransformPoint(new Vector3(.72f, 1.45f, .36f));
        camera.RestoreState(new CameraState(center, -6.04f, 119, 12));
        if (step >= 8 && delivery && !recorder)
        {
            speed.ChangeSpeed(1);
            recorder = new GameObject("Bell tower camera").AddComponent<ResponseFilm>();
            recorder.Segment = "TOWER";
            recorder.FramePeriod = 1f / 24;
        }
        if (step == 14 && speed.CurrentSpeed == 1) speed.ChangeSpeed(2);
        float angle = Mathf.DeltaAngle(0, yoke.localEulerAngles.x);
        float hammer = Mathf.DeltaAngle(0, striker.localEulerAngles.x);
        float rope = Mathf.DeltaAngle(0, pull.localEulerAngles.x);
        if (Vector3.Distance(yoke.localPosition, new Vector3(1, 1.72f, 1)) > .001f)
            throw new InvalidDataException("Axle moved");
        if (burning)
        {
            positive |= angle > 22;
            negative |= angle < -22;
            struck |= Mathf.Abs(hammer) > 31;
            tugged |= Mathf.Abs(rope) > 18;
            continued |= step >= 18 && Mathf.Abs(angle) > 20;
        }
        else
        {
            if (!extinguished) Debug.Log($"ALARM out {Time.time:F4} step={step}");
            extinguished = true;
            settled = Mathf.Abs(angle) + Mathf.Abs(hammer) + Mathf.Abs(rope) < .001f ? settled + 1 : 0;
            if (settled == 6) Debug.Log($"ALARM still {Time.time:F4} step={step}");
        }
    }

    internal void Finish(string folder)
    {
        if (!(positive && negative && struck && tugged) || extinguished != delivery ||
            (delivery ? !recorder || settled < 6 : !continued))
            throw new InvalidDataException($"Alarm failed both={positive && negative} hammer={struck} rope={tugged} " +
                $"settled={settled} continued={continued}");
        if (recorder) recorder.Save(folder);
        Debug.Log($"ALARM verified settled={delivery} continued={continued}");
    }
}
