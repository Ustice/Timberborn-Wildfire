using System;
using System.IO;
using System.Linq;
using Timberborn.CameraSystem;
using Timberborn.EnterableSystem;
using Timberborn.TimeSystem;
using UnityEngine;
using Wildfire.Timberborn.Soap;

namespace Wildfire.Research;

// A real one-bar dish, two autonomous visitors. Inspect the actual renderers
// through the first wash and ensure no lather follows the next visitor.
internal sealed class ShowerSequence(CameraService camera)
{
    private bool occupied, saved;
    private int visit, samples, bursts;
    private float entered, next;

    // The colony is still paused. A late delivery must not turn a plain
    // wash into a soapy one, even for a single frame before the first tick.
    internal static void CheckRestored(ShowerVisit shower, bool paid)
    {
        if (!shower.GetComponent<Enterable>().EnterersInside.Any() ||
            shower.Soapy != paid || (Bubbles().Length > 0) != paid)
            throw new InvalidDataException($"Restored Shower presentation disagrees with payment (paid={paid})");
    }

    private static SpriteRenderer[] Bubbles()
    {
        var root = GameObject.Find("Wildfire soap bubbles");
        return root ? root.GetComponentsInChildren<SpriteRenderer>().Where(r => r.enabled).ToArray()
            : Array.Empty<SpriteRenderer>();
    }

    public bool Observe(ShowerVisit shower, Action<string> checkpoint, SpeedManager speed, Action quit)
    {
        if (!shower.GetComponent<Enterable>().EnterersInside.Any())
        {
            if (!occupied) return false;
            if (!saved || samples < 4 || visit == 1 && bursts == 0)
                throw new InvalidDataException($"Incomplete wash {visit} samples={samples} bursts={bursts}");
            Debug.Log($"SUDS exit={visit} samples={samples} bursts={bursts}");
            occupied = false;
            if (visit == 2)
            {
                Debug.Log("SUDS complete");
                quit();
                return true;
            }
            speed.ChangeSpeed(3);
            return false;
        }
        if (!occupied)
        {
            occupied = true;
            visit++;
            saved = false;
            samples = bursts = 0;
            entered = Time.unscaledTime;
            next = entered + .12f;
            speed.ChangeSpeed(1);
        }
        // Native Wet fur can rise a frame before the late tick charges the dish.
        if (!saved && (visit == 1 ? shower.Soapy : shower.Progress >= .1f))
        {
            checkpoint($"shower-{visit}");
            saved = true;
            speed.ChangeSpeed(1);
        }
        float now = Time.unscaledTime;
        if (now < next) return false;
        next = now + .095f;
        var bubbles = Bubbles();
        bool soapy = bubbles.Length > 0;
        if (soapy != (visit == 1)) throw new InvalidDataException($"Unexpected bubbles visit={visit} t={now-entered} count={bubbles.Length}");
        if (bubbles.Select(r => r.sprite).Distinct().Count() > 1) bursts++;
        samples++;
        Debug.Log($"SUDS visit={visit} time={now-entered:R} count={bubbles.Length} paid={shower.Soapy}");
        if (samples == 4)
        {
            Debug.Log($"SHOWER picture={visit} bubbles={soapy}");
            FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, $"wash-{visit}.png"));
        }
        else if (visit == 1 && samples < 85)
            FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, $"lather-{samples:D2}.png"));
        else if (visit == 1 && samples == 86)
            camera.RestoreState(new CameraState(new Vector3(20.5f, 3.68f, 22.5f), .4f, -58, 45));
        else if (visit == 1 && samples is 96 or 103 or 110)
            FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, $"wide-{samples}.png"));
        return false;
    }
}
