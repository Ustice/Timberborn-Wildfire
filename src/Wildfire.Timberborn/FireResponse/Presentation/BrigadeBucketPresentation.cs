using Timberborn.BaseComponentSystem;
using Timberborn.Carrying;
using Timberborn.CharacterModelSystem;
using Timberborn.Characters;
using Timberborn.EntitySystem;
using Timberborn.MortalSystem;
using Timberborn.TemplateAttachmentSystem;
using Timberborn.WalkingSystem;
using Timberborn.TimeSystem;
using UnityEngine;
using Wildfire.Timberborn.FireBell;

namespace Wildfire.Timberborn.FireResponse.Presentation;

// The equipment inventory owns the water. These two attachments never create
// goods or start a second carrying job. A native needs break has its own pose.
public sealed class BrigadeBucketPresentation : BaseComponent, IAwakableComponent,
    IPostInitializableEntity, ILateUpdatableComponent, IDeletableEntity
{
    private const string Hold = "Wildfire.HoldBucket";
    private const string Carry = "CarryInHands";
    private BorrowedDutyExecutor _duty = null!;
    private CharacterAnimator _animator = null!;
    private Mortal _mortal = null!;
    private GoodCarrier _carrier = null!;
    private Character _character = null!;
    private WalkingEnforcerToggle? _walking;
    private BucketRig? _rig;
    private bool _ready, _failed, _posing;
    private BucketView _shown;

    private readonly SpeedManager _speed;

    private readonly Audio.FireAudio _audio;

    public BrigadeBucketPresentation(SpeedManager speed, Audio.FireAudio audio)
    {
        _speed = speed;
        _audio = audio;
    }

    public void Awake()
    {
        _duty = GetComponent<BorrowedDutyExecutor>();
        _animator = GetComponent<CharacterAnimator>();
        _mortal = GetComponent<Mortal>();
        _carrier = GetComponent<GoodCarrier>();
        _character = GetComponent<Character>();
        if (_character) _character.Died += OnDied;
    }

    public void PostInitializeEntity() => _ready = true;

    public void LateUpdate()
    {
        if (!_ready || _failed) return;
        try
        {
            if (_duty.Phase == BorrowedDutyPhase.Idle && _shown == BucketView.Hidden) return;
            if (_duty.NativeExecutionOwned && BorrowedDutyProgress.IsDeliveryPhase(_duty.Phase)) _audio.Responding();
            var view = BucketDisplay.For(_duty.Phase, _duty.NativeExecutionOwned && _duty.CarriesBucket,
                !_mortal.Dead && !_mortal.ShouldDie, _carrier.IsCarrying, _duty.WaterStock == 1);
            var previous = _shown;
            if (view != previous) Show(view);
            if (!_posing) return;
            // Losing a hauling job removes its backpack and resets the native
            // hand pose even when the same volunteer still owes a water return.
            _animator.SetBool(Carry, true);
            var target = _duty.AppliedAt;
            if (BucketPour.Starts(previous, view, target.HasValue))
            {
                var aim = target.GetValueOrDefault();
                GetComponent<CharacterModel>().LookToward(aim);
                _rig!.Pour(aim);
            }
            _rig!.FollowHands(_speed.CurrentSpeed);
        }
        catch (Exception failure) { Disable(failure); }
    }

    private void Show(BucketView view)
    {
        if (view == BucketView.Hidden) { Hide(); return; }
        if (_rig is null)
        {
            var model = GetComponent<CharacterModel>();
            var attachments = GetComponent<TemplateAttachments>();
            _rig = new BucketRig(model.Model,
                ResponseAttachment.Acquire(GameObject, model, attachments, "Wildfire.BrigadeBucket.Folktails", model.Model.name),
                ResponseAttachment.Acquire(GameObject, model, attachments, "Wildfire.BrigadeWater.Folktails", model.Model.name));
        }
        if (!_posing)
        {
            if (!_animator.HasParameter(Carry)) throw new InvalidOperationException("Missing native carry pose.");
            // Use our own native toggle so an upright carry never clears another job's restriction.
            _walking ??= GetComponent<WalkingEnforcer>().GetWalkingEnforcerToggle();
            _posing = true;
            _walking.EnableForcedWalking();
            if (_animator.HasParameter(Hold)) _animator.SetBool(Hold, true);
        }
        _rig.Show(view);
        _shown = view;
    }

    private void Hide()
    {
        try { _rig?.Hide(); }
        finally
        {
            if (_posing) _walking?.DisableForcedWalking();
            if (_posing && _animator && _animator.HasParameter(Hold)) _animator.SetBool(Hold, false);
            // GoodCarrierAnimator takes over immediately when a real good is picked up.
            if (_posing && _animator && _carrier && !_carrier.IsCarrying) _animator.SetBool(Carry, false);
            _posing = false;
            _shown = BucketView.Hidden;
        }
    }

    private void Disable(Exception failure)
    {
        _failed = true;
        try { Hide(); } catch { /* Preserve the original visual failure. */ }
        Debug.LogWarning($"wildfire_brigade_bucket status=unavailable error={failure}");
    }

    private void OnDied(object sender, EventArgs args) => Exit();
    private void Exit()
    {
        _ready = false;
        if (!_posing) return;
        try { Hide(); } catch (Exception failure) { Disable(failure); }
    }

    public void DeleteEntity()
    {
        if (_character is not null) _character.Died -= OnDied;
        Exit();
    }
}
