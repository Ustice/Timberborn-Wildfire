using UnityEngine;

namespace Wildfire.Timberborn.FireResponse.Presentation;

internal sealed class BucketRig
{
    private readonly Transform _model;
    private readonly Transform _hands;
    private readonly Vector3 _grip;
    private readonly ResponseAttachment _pail, _water;

    private static readonly Vector3 ThrowGrip = new(0, .365f, .235f);
    private bool _splashUnavailable;
    private ResponseSplash? _splash;
    private float _elapsed;

    internal BucketRig(Transform model, ResponseAttachment pail, ResponseAttachment water)
    {
        _model = model;
        _pail = pail;
        _water = water;
        // Use the socket for tracking only. Native animation may rotate it
        // again between our late update and rendering, especially on stairs.
        _hands = model.GetComponentsInChildren<Transform>(true).Single(t => t.name == "#CarriedInHands");
        _grip = pail.Transform.localPosition;
    }

    internal void Show(BucketView view)
    {
        _pail.Visibility.Show();
        if (view == BucketView.Full) _water.Visibility.Show();
        else _water.Visibility.Hide();
    }

    internal void Hide()
    {
        try { StopPour(); }
        finally
        {
            try { _water.Visibility.Hide(); }
            finally { _pail.Visibility.Hide(); }
        }
    }

    internal void Pour(Vector3 target)
    {
        StopPour();
        if (_splashUnavailable) return;
        try
        {
            var origin = _model.TransformPoint(ThrowGrip + Vector3.forward * .11f - Vector3.up * .03f);
            _splash = ResponseSplash.Bucket(_model, _water.Transform, origin, target);
            _elapsed = 0;
        }
        catch (Exception failure) { DisableSplash(failure); }
    }

    private void DisableSplash(Exception failure)
    {
        _splashUnavailable = true;
        StopPour();
        Debug.LogWarning($"wildfire_brigade_splash status=unavailable error={failure}");
    }

    private void StopPour()
    {
        if (_splash is null) return;
        _splash.Dispose();
        _splash = null;
        _pail.Transform.localRotation = Quaternion.identity;
    }

    // In the native standing animation the hand socket folds into the torso.
    // Lower the pail onto the ground in front until the worker lifts it again.
    internal void FollowHands(float speed)
    {
        var anchor = _model.InverseTransformPoint(_hands.position);
        float lift = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.17f, .32f, anchor.y));
        var resting = new Vector3(0, -_grip.y, .32f);
        // On a step up the hands swing above the muzzle. Keep the rim below it.
        var raised = new Vector3(Mathf.Clamp(anchor.x, -.04f, .04f),
            Mathf.Min(anchor.y, .335f), Mathf.Clamp(anchor.z, .195f, .225f));
        var grip = Vector3.Lerp(resting, raised, lift);
        if (_splash is not null)
        {
            try { grip = AnimatePour(grip, speed); }
            catch (Exception failure) { DisableSplash(failure); }
        }
        _pail.Transform.localPosition = grip + _pail.Transform.localRotation * _grip;
        _water.Transform.localPosition = grip + _grip;
    }

    private Vector3 AnimatePour(Vector3 grip, float speed)
    {
        _elapsed = WaterPulse.Advance(_elapsed, Time.deltaTime, speed);
        if (_elapsed >= WaterPulse.Bucket.Duration)
        {
            StopPour();
            return grip;
        }
        var tilt = BucketPour.Tilt(_elapsed);
        _pail.Transform.localRotation = Quaternion.AngleAxis(tilt * 92, Vector3.right);
        _splash!.Draw(_elapsed);
        return Vector3.Lerp(grip, ThrowGrip, tilt);
    }
}
