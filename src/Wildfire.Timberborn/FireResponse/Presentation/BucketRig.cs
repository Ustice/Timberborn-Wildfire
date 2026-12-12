using UnityEngine;

namespace Wildfire.Timberborn.FireResponse.Presentation;

internal sealed class BucketRig
{
    private readonly Transform _model;
    private readonly Transform _hands;
    private readonly Vector3 _grip;
    private readonly ResponseAttachment _pail, _water;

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
        try { _water.Visibility.Hide(); }
        finally { _pail.Visibility.Hide(); }
    }

    // In the native standing animation the hand socket folds into the torso.
    // Lower the pail onto the ground in front until the worker lifts it again.
    internal void FollowHands()
    {
        var anchor = _model.InverseTransformPoint(_hands.position);
        float lift = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.17f, .32f, anchor.y));
        var resting = new Vector3(0, -_grip.y, .32f);
        // On a step up the hands swing above the muzzle. Keep the rim below it.
        var raised = new Vector3(Mathf.Clamp(anchor.x, -.04f, .04f),
            Mathf.Min(anchor.y, .335f), Mathf.Clamp(anchor.z, .195f, .225f));
        var grip = Vector3.Lerp(resting, raised, lift);
        _pail.Transform.localPosition = grip + _grip;
        _water.Transform.localPosition = grip + _grip;
    }
}
