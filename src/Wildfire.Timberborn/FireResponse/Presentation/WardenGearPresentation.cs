using Timberborn.BaseComponentSystem;
using Timberborn.BehaviorSystem;
using Timberborn.CharacterModelSystem;
using Timberborn.Characters;
using Timberborn.EntitySystem;
using Timberborn.MortalSystem;
using Timberborn.TemplateAttachmentSystem;
using Timberborn.AssetSystem;
using Timberborn.TimeSystem;
using Timberborn.Carrying;
using UnityEngine;
using Wildfire.Timberborn.FireBell;

namespace Wildfire.Timberborn.FireResponse.Presentation;

/// <summary>Warden equipment follows the animated adult head and backpack sockets.</summary>
public sealed class WardenGearPresentation : BaseComponent, IAwakableComponent,
    IPostInitializableEntity, ILateUpdatableComponent, IDeletableEntity
{
    private WardenGearVisibility? _visibility;
    private TemplateAttachments _attachments = null!;
    private CharacterModel _model = null!;
    private BehaviorManager _manager = null!;
    private WardenExecutor _warden = null!;
    private BorrowedDutyExecutor _duty = null!;
    private Mortal _mortal = null!;
    private Character? _character;
    private Guid _entityId;
    private bool _settled;
    private bool _exited;
    private bool _failed;

    private WardenSprayer? _sprayer;
    private readonly SpeedManager _speed;
    private readonly IAssetLoader _assets;

    private readonly Audio.FireAudio _audio;

    public WardenGearPresentation(SpeedManager speed, IAssetLoader assets, Audio.FireAudio audio)
    {
        _audio = audio;
        _speed = speed;
        _assets = assets;
    }

    public void Awake()
    {
        try
        {
            _entityId = GetComponent<EntityComponent>().EntityId;
            _attachments = GetComponent<TemplateAttachments>();
            _model = GetComponent<CharacterModel>();
            _manager = GetComponent<BehaviorManager>();
            _warden = GetComponent<WardenExecutor>();
            _duty = GetComponent<BorrowedDutyExecutor>();
            _mortal = GetComponent<Mortal>();
            _character = GetComponent<Character>();
            if (!_attachments || !_model || !_manager || !_warden || !_mortal || !_character)
                throw new InvalidOperationException("Required native adult presentation components are absent.");
            _visibility = new WardenGearVisibility(CreateGear, ReportFailure);
            _character.Died += OnDied;
        }
        catch (Exception error) { ReportFailure(error); }
    }

    public void PostInitializeEntity() => _settled = true;

    public void LateUpdate()
    {
        if (!_settled || _failed || _exited) return;
        // Frame updates also run in a paused loaded world. An interrupted Warden need
        // not Tick or call Finish again, so phase alone cannot keep equipment visible.
        try
        {
            bool alive = _manager && _warden && _mortal && !_mortal.Dead && !_mortal.ShouldDie;
            bool carryingTank = alive && _duty.CarriesTank && _duty.NativeExecutionOwned;
            bool onDuty = alive && _manager.IsRunningExecutor<WardenExecutor>();
            var phase = carryingTank ? WardenPhase.Returning : onDuty ? _warden.Phase : WardenPhase.Idle;
            _visibility?.Observe(onDuty || carryingTank, phase, alive);
            if (_visibility?.Visible == true) _sprayer?.Update(_warden, _speed.CurrentSpeed, _audio);
            else _sprayer?.Reset();
        }
        catch (Exception error)
        {
            HideForExit();
            ReportFailure(error);
        }
    }

    private TemplateAttachmentVisibilityToggle[] CreateGear()
    {
        ResponseAttachment Part(string name, string parent) =>
            ResponseAttachment.Acquire(GameObject, _model, _attachments, $"Wildfire.Warden{name}.IronTeeth", parent);
        var helmet = Part("Helmet", "#Head");
        var tank = Part("Tank", "#Backpack");
        var hose = Part("Hose", "#Backpack");
        var wand = Part("Wand", "#Backpack");
        _sprayer = new WardenSprayer(_model, GetComponent<CharacterAnimator>(), GetComponent<GoodCarrier>(),
            _assets, hose.Transform, wand.Transform);
        return new[] { helmet.Visibility, tank.Visibility, hose.Visibility, wand.Visibility };
    }

    private void OnDied(object sender, EventArgs args) => HideForExit();

    public void DeleteEntity()
    {
        if (_character is not null) _character.Died -= OnDied;
        HideForExit();
    }

    private void HideForExit()
    {
        _exited = true;
        _sprayer?.Release();
        _visibility?.Observe(false, WardenPhase.Idle, false);
    }

    private void ReportFailure(Exception error)
    {
        if (_failed) return;
        _failed = true;
        Debug.LogWarning($"wildfire_warden_gear status=unavailable beaver={_entityId} error={error}");
    }
}
