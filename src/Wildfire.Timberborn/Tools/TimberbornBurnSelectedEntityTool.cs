using Timberborn.AreaSelectionSystem;
using Timberborn.AreaSelectionSystemUI;
using Timberborn.BlockSystem;
using Timberborn.InputSystem;
using Timberborn.Localization;
using Timberborn.SingletonSystem;
using Timberborn.ToolSystem;
using Timberborn.ToolSystemUI;
using System.Reflection;
using UnityEngine;


namespace Wildfire.Timberborn.Tools;

public sealed class TimberbornBurnSelectedEntityTool : ITool, IToolDescriptor, IInputProcessor, ILoadableSingleton
{
    private const string CursorKey = "DemolishResourcesCursor";
    private const string LargeCursorResourceName = "Wildfire.Timberborn.Assets.WildfireIgniteToolCursorLarge.png";
    private const string SmallCursorResourceName = "Wildfire.Timberborn.Assets.WildfireIgniteToolCursorSmall.png";

    private readonly PlannedBurnService _burns;
    private readonly BurnPreviewOverlay _preview;
    private readonly InputService _inputService;
    private readonly CursorService _cursorService;
    private readonly AreaBlockObjectPickerFactory _areaBlockObjectPickerFactory;
    private readonly BlockObjectSelectionDrawerFactory _blockObjectSelectionDrawerFactory;
    private readonly ILoc _loc;
    private static Texture2D? _largeCursorTexture;
    private static Texture2D? _smallCursorTexture;
    private AreaBlockObjectPicker? _areaBlockObjectPicker;
    private BlockObjectSelectionDrawer? _blockObjectSelectionDrawer;

    public TimberbornBurnSelectedEntityTool(
        PlannedBurnService burns,
        InputService inputService,
        CursorService cursorService,
        AreaBlockObjectPickerFactory areaBlockObjectPickerFactory,
        BlockObjectSelectionDrawerFactory blockObjectSelectionDrawerFactory,
        ILoc loc)
    {
        _burns = burns ?? throw new ArgumentNullException(nameof(burns));
        _preview = new BurnPreviewOverlay(_burns);
        _inputService = inputService ?? throw new ArgumentNullException(nameof(inputService));
        _cursorService = cursorService ?? throw new ArgumentNullException(nameof(cursorService));
        _areaBlockObjectPickerFactory = areaBlockObjectPickerFactory ??
            throw new ArgumentNullException(nameof(areaBlockObjectPickerFactory));
        _blockObjectSelectionDrawerFactory = blockObjectSelectionDrawerFactory ??
            throw new ArgumentNullException(nameof(blockObjectSelectionDrawerFactory));
        _loc = loc ??
            throw new ArgumentNullException(nameof(loc));
    }

    public void Load()
    {
        _areaBlockObjectPicker = _areaBlockObjectPickerFactory.CreatePickingUpwards();
        _blockObjectSelectionDrawer = _blockObjectSelectionDrawerFactory.Create(
            new Color(0.95f, 0.48f, 0.16f, 0.85f),
            new Color(0.95f, 0.32f, 0.10f, 0.28f),
            new Color(0.95f, 0.32f, 0.10f, 0.55f));
    }

    public void Enter()
    {
        _inputService.AddInputProcessor(this);
        _cursorService.SetCursor(CursorKey);
        UnityEngine.Cursor.SetCursor(GetCursorTexture(), Vector2.zero, CursorMode.Auto);
    }

    public void Exit()
    {
        ShowNoneCallback();
        _areaBlockObjectPicker?.Reset();
        _inputService.RemoveInputProcessor(this);
        _cursorService.ResetCursor();
    }

    public bool ProcessInput()
    {
        return GetAreaBlockObjectPicker().PickBlockObjects<BlockObject>(
            PreviewCallback,
            ActionCallback,
            ShowNoneCallback,
            static _ => true);
    }

    internal string Title => _loc.T("Wildfire.Burn.Title");

    public ToolDescription DescribeTool()
    {
        var description = new ToolDescription.Builder(Title).AddSection(_loc.T("Wildfire.Burn.Help"));
        _preview.AddLegend(description, _loc);
        return description.Build();
    }

    private void PreviewCallback(
        IEnumerable<BlockObject> blockObjects,
        Vector3Int start,
        Vector3Int end,
        bool selectionStarted,
        bool selectingArea)
    {
        GetBlockObjectSelectionDrawer().Draw(_preview.Update(blockObjects), start, end, selectingArea);
    }

    private void ActionCallback(
        IEnumerable<BlockObject> blockObjects,
        Vector3Int start,
        Vector3Int end,
        bool selectionStarted,
        bool selectingArea)
    {
        try
        {
            _burns.Review(blockObjects);
        }
        finally
        {
            ShowNoneCallback();
            _areaBlockObjectPicker?.Reset();
        }
    }

    private void ShowNoneCallback()
    {
        _preview.Clear();
        _blockObjectSelectionDrawer?.StopDrawing();
    }

    private AreaBlockObjectPicker GetAreaBlockObjectPicker()
    {
        return _areaBlockObjectPicker ??
            throw new InvalidOperationException("Wildfire ignite tool picker is not initialized.");
    }

    private BlockObjectSelectionDrawer GetBlockObjectSelectionDrawer()
    {
        return _blockObjectSelectionDrawer ??
            throw new InvalidOperationException("Wildfire ignite tool selection drawer is not initialized.");
    }

    private static Texture2D GetCursorTexture()
    {
        bool useSmallCursor = Application.platform is RuntimePlatform.OSXPlayer or RuntimePlatform.OSXEditor;
        if (useSmallCursor)
        {
            return _smallCursorTexture ??= LoadCursorTexture(SmallCursorResourceName, 48, 48, "WildfireIgniteToolCursorSmall");
        }

        return _largeCursorTexture ??= LoadCursorTexture(LargeCursorResourceName, 64, 64, "WildfireIgniteToolCursorLarge");
    }

    private static Texture2D LoadCursorTexture(string resourceName, int width, int height, string textureName)
    {
        using Stream stream = Assembly.GetExecutingAssembly()
            .GetManifestResourceStream(resourceName) ??
            throw new InvalidOperationException($"Could not load embedded Wildfire ignite tool cursor {resourceName}.");
        using MemoryStream memoryStream = new();
        stream.CopyTo(memoryStream);

        Texture2D texture = new(width, height, TextureFormat.RGBA32, mipChain: false)
        {
            name = textureName,
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        if (!texture.LoadImage(memoryStream.ToArray(), markNonReadable: false))
        {
            throw new InvalidOperationException($"Could not decode embedded Wildfire ignite tool cursor {resourceName}.");
        }

        return texture;
    }
}
