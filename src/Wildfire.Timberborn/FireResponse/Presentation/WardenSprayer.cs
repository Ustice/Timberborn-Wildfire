using Timberborn.AssetSystem;
using Timberborn.Carrying;
using Timberborn.CharacterModelSystem;
using UnityEngine;
using Wildfire.Timberborn.Visuals;

namespace Wildfire.Timberborn.FireResponse.Presentation;

// Animate only the stowed attachment transforms. Never move the worker, change
// the route, spend water or let rendering authorize an application.
internal sealed class WardenSprayer
{
    // Exported wand vertices are in the original pack's coordinate system.
    private static readonly Vector3 Grip = new(-.48f, .42f, .465f);
    private static readonly Vector3 Tip = new(-.48f, .64f, .80f);
    private static readonly Vector3 Inlet = new(-.48f, .45f, .42f);
    private static readonly Vector3 Barrel = new(0, .19f, .38f);
    private readonly CharacterModel _model;
    private readonly CharacterAnimator _animator;
    private readonly GoodCarrier _carrier;
    private readonly IAssetLoader _assets;
    private readonly Transform _wand, _hose;
    private readonly Vector3 _stowedPosition, _stowedScale;
    private readonly Quaternion _stowedRotation;
    private FlexibleHose? _line;
    private ResponseSplash? _spray;
    private float _elapsed;
    private Vector3 _position;
    private bool _deployed, _failed;
    private uint _lastSpray;
    private Vector3? _foamTarget;
    private BubbleCloud? _bubbles;

    internal WardenSprayer(CharacterModel model, CharacterAnimator animator, GoodCarrier carrier,
        IAssetLoader assets, Transform hose, Transform wand)
    {
        _model = model;
        _animator = animator;
        _carrier = carrier;
        _assets = assets;
        _wand = wand;
        _hose = hose;
        _stowedPosition = wand.localPosition;
        _stowedRotation = wand.localRotation;
        _stowedScale = wand.localScale;
    }

    internal void Update(WardenExecutor owner, float speed, Audio.FireAudio audio)
    {
        if (_failed) return;
        try
        {
            if (owner.AppliedAt is { } target && owner.SprayNumber != _lastSpray)
            {
                Reset();
                _lastSpray = owner.SprayNumber;
                Aim(target);
                // Iron Teeth do not register the Folktails water material in their
                // timbermesh collection. Load the game's material directly instead.
                var water = _assets.Load<Material>("Materials/Goods/Water");
                _position = _model.Position;
                _elapsed = 0;
                var origin = _wand.TransformPoint(Tip - Barrel.normalized * .022f);
                // Start foam at the near surface, so most of the impact
                // does not disappear inside the tree or building.
                if (owner.AppliedFoam)
                    _foamTarget = target + Vector3.ClampMagnitude(origin - target, .37f);
                _spray = ResponseSplash.Sprayer(_model.Model, water, _wand.gameObject.layer, origin, target);
                audio.Spray(origin);
            }
            if (_spray is null)
            {
                if (owner.AimPoint is { } point) Aim(point);
                else Stow();
                return;
            }
            _elapsed = WaterPulse.Advance(_elapsed, Time.deltaTime, speed);
            if (_elapsed >= WaterPulse.Sprayer.Duration) { Reset(); return; }
            if (_elapsed > WaterPulse.Sprayer.Release || (_position - _model.Position).sqrMagnitude > .01f)
                Stow();
            _spray.Draw(_elapsed);
            if (_foamTarget is { } impact && _elapsed >= WaterPulse.Sprayer.Impact && Camera.main is { } camera)
            {
                var pulse = WaterPulse.Sprayer;
                float t = (_elapsed - pulse.Impact) / (pulse.Duration - pulse.Impact);
                (_bubbles ??= new BubbleCloud("Wildfire.WardenFoam")).Impact(impact, t, camera.transform.rotation);
            }
        }
        catch (Exception error)
        {
            _failed = true;
            Reset();
            Debug.LogWarning($"wildfire_warden_spray status=unavailable error={error}");
        }
    }

    private void Aim(Vector3 target)
    {
        if (!_deployed)
        {
            _deployed = true;
            _animator.SetBool("Wildfire.HoldBucket", true);
            _animator.SetBool("CarryInHands", true);
            _line = new FlexibleHose(_hose);
        }
        _model.LookToward(target);
        var grip = _model.Model.TransformPoint(new Vector3(-.119f, .278f, .169f));
        var direction = target + Vector3.up * .08f - grip;
        var rotation = Quaternion.LookRotation(direction) * Quaternion.FromToRotation(Barrel, Vector3.forward);
        _wand.localScale = Vector3.one * .64f;
        _wand.SetPositionAndRotation(grip - rotation * (.64f * Grip), rotation);
        _line!.Connect(_wand.TransformPoint(Inlet));
    }

    private void Stow()
    {
        if (!_deployed) return;
        _deployed = false;
        _line?.Dispose();
        _line = null;
        if (_wand)
        {
            _wand.localScale = _stowedScale;
            _wand.localPosition = _stowedPosition;
            _wand.localRotation = _stowedRotation;
        }
        if (!_animator) return;
        _animator.SetBool("Wildfire.HoldBucket", false);
        if (_carrier && !_carrier.IsCarrying) _animator.SetBool("CarryInHands", false);
    }

    internal void Release()
    {
        Reset();
        _bubbles?.Destroy();
        _bubbles = null;
    }

    internal void Reset()
    {
        _foamTarget = null;
        _bubbles?.Hide();
        _spray?.Dispose();
        _spray = null;
        Stow();
    }
}
