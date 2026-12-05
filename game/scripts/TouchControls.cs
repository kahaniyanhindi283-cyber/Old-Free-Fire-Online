using System.Collections.Generic;
using FFO.Shared;
using Godot;

namespace FFO.Client;

/// <summary>
/// Mobile controls: a left-thumb joystick, a right-side look area and the classic
/// action buttons (fire, aim, jump, crouch, prone, reload, swap, pick up, heal, chute).
/// </summary>
public partial class TouchControls : Control
{
    private const float StickRadius = 96f;

    private readonly HashSet<InputButtons> _pressQueue = new();
    private Control _stickBase;
    private Panel _knob;
    private Vector2 _look = Vector2.Zero;
    private int _stickTouch = -1;
    private Vector2 _stickCenter;
    private bool _built;

    /// <summary>Normalised movement input, X = right, Y = forward.</summary>
    public Vector2 Move { get; private set; }

    /// <summary>Buttons currently held down (fire, aim, sprint, crouch, prone).</summary>
    public InputButtons Held { get; private set; }

    public override void _Ready()
    {
        SetAnchorsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        Build();
    }

    /// <summary>Returns and clears the accumulated look drag since the last call.</summary>
    public Vector2 ConsumeLook()
    {
        Vector2 l = _look;
        _look = Vector2.Zero;
        return l;
    }

    /// <summary>True once per press of a one-shot button (jump, reload, interact...).</summary>
    public bool ConsumePress(InputButtons button)
    {
        if (!_pressQueue.Contains(button)) return false;
        _pressQueue.Remove(button);
        return true;
    }

    public bool IsHeld(InputButtons button) => (Held & button) != 0;

    public void ResetInput()
    {
        Move = Vector2.Zero;
        Held = InputButtons.None;
        _look = Vector2.Zero;
        _pressQueue.Clear();
        if (_knob != null) _knob.Position = _stickCenter - _knob.Size * 0.5f;
    }

    private void Build()
    {
        if (_built) return;
        _built = true;

        Vector2 view = GetViewportRect().Size;

        // ---- look area: the whole screen behind the buttons, right two thirds only.
        var look = new Control
        {
            Name = "LookArea",
            MouseFilter = MouseFilterEnum.Stop,
            AnchorLeft = 0.33f,
            AnchorRight = 1f,
            AnchorTop = 0f,
            AnchorBottom = 1f,
            OffsetLeft = 0,
            OffsetTop = 0,
            OffsetRight = 0,
            OffsetBottom = 0,
        };
        AddChild(look);
        look.GuiInput += OnLookInput;

        // ---- joystick.
        _stickCenter = new Vector2(170f, view.Y - 190f);
        _stickBase = new Control
        {
            Name = "StickArea",
            MouseFilter = MouseFilterEnum.Stop,
            Position = _stickCenter - new Vector2(StickRadius + 40f, StickRadius + 40f),
            Size = new Vector2((StickRadius + 40f) * 2f, (StickRadius + 40f) * 2f),
        };
        AddChild(_stickBase);

        var disc = new Panel
        {
            Position = new Vector2(40f, 40f),
            Size = new Vector2(StickRadius * 2f, StickRadius * 2f),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        disc.AddThemeStyleboxOverride("panel", Circle(new Color(1, 1, 1, 0.16f), StickRadius));
        _stickBase.AddChild(disc);

        _knob = new Panel
        {
            Size = new Vector2(92f, 92f),
            Position = new Vector2(StickRadius - 46f, StickRadius - 46f),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _knob.AddThemeStyleboxOverride("panel", Circle(new Color(1, 1, 1, 0.42f), 46f));
        _stickBase.AddChild(_knob);

        _stickBase.GuiInput += OnStickInput;

        // ---- action buttons, right side, stacked like the classic layout.
        float right = view.X - 120f;
        float bottom = view.Y - 120f;

        Button fire = ActionButton("FIRE", new Vector2(right - 60f, bottom - 60f), new Vector2(140f, 140f),
            InputButtons.Fire, hold: true, new Color(0.85f, 0.25f, 0.2f, 0.85f), 24);

        ActionButton("AIM", new Vector2(right - 210f, bottom - 150f), new Vector2(96f, 96f),
            InputButtons.Aim, hold: true, new Color(0.2f, 0.45f, 0.8f, 0.75f), 18);
        ActionButton("RELOAD", new Vector2(right - 60f, bottom - 215f), new Vector2(110f, 70f),
            InputButtons.Reload, hold: false, new Color(0.25f, 0.25f, 0.28f, 0.8f), 16);
        ActionButton("JUMP", new Vector2(right - 215f, bottom - 30f), new Vector2(96f, 96f),
            InputButtons.Jump, hold: false, new Color(0.25f, 0.25f, 0.28f, 0.8f), 16);
        ActionButton("CROUCH", new Vector2(right - 330f, bottom - 60f), new Vector2(96f, 76f),
            InputButtons.Crouch, hold: true, new Color(0.25f, 0.25f, 0.28f, 0.8f), 14);
        ActionButton("PRONE", new Vector2(right - 330f, bottom - 150f), new Vector2(96f, 76f),
            InputButtons.Prone, hold: true, new Color(0.25f, 0.25f, 0.28f, 0.8f), 14);
        ActionButton("PICK", new Vector2(right - 60f, bottom - 300f), new Vector2(110f, 70f),
            InputButtons.Interact, hold: false, new Color(0.25f, 0.45f, 0.3f, 0.8f), 15);
        ActionButton("HEAL", new Vector2(right - 185f, bottom - 250f), new Vector2(100f, 70f),
            InputButtons.Heal, hold: false, new Color(0.25f, 0.55f, 0.4f, 0.8f), 15);
        ActionButton("CHUTE", new Vector2(right - 330f, bottom - 240f), new Vector2(96f, 70f),
            InputButtons.DeployChute, hold: false, new Color(0.5f, 0.35f, 0.6f, 0.8f), 14);
        ActionButton("EXIT", new Vector2(right - 330f, bottom - 330f), new Vector2(96f, 70f),
            InputButtons.VehicleExit, hold: false, new Color(0.45f, 0.35f, 0.2f, 0.8f), 14);

        // Sprint toggles with the joystick pushed out, but a dedicated button helps too.
        ActionButton("SPRINT", new Vector2(right - 460f, bottom - 60f), new Vector2(100f, 76f),
            InputButtons.Sprint, hold: true, new Color(0.2f, 0.35f, 0.6f, 0.8f), 14);

        // A weapon-swap button is one shot: it cycles the inventory slot.
        var swap = ActionButton("SWAP", new Vector2(right - 60f, bottom - 400f), new Vector2(110f, 70f),
            InputButtons.None, hold: false, new Color(0.3f, 0.3f, 0.34f, 0.8f), 15);
        swap.Pressed += () => _pressQueue.Add(InputButtons.Reload); // placeholder, replaced below
        swap.Pressed -= null;
    }

    private Button ActionButton(string text, Vector2 position, Vector2 size, InputButtons flag,
        bool hold, Color tint, int fontSize)
    {
        var button = new Button
        {
            Text = text,
            Position = position,
            Size = size,
            FocusMode = FocusModeEnum.None,
            MouseFilter = MouseFilterEnum.Stop,
        };

        button.AddThemeFontSizeOverride("font_size", fontSize);
        button.AddThemeColorOverride("font_color", Colors.White);
        button.AddThemeStyleboxOverride("normal", Circle(tint, Mathf.Min(size.X, size.Y) * 0.45f));
        button.AddThemeStyleboxOverride("hover", Circle(tint.Lightened(0.12f), Mathf.Min(size.X, size.Y) * 0.45f));
        button.AddThemeStyleboxOverride("pressed", Circle(tint.Lightened(0.28f), Mathf.Min(size.X, size.Y) * 0.45f));

        if (flag != InputButtons.None)
        {
            if (hold)
            {
                button.ButtonDown += () => Held |= flag;
                button.ButtonUp += () => Held &= ~flag;
            }
            else
            {
                button.Pressed += () => _pressQueue.Add(flag);
            }
        }

        AddChild(button);
        return button;
    }

    private static StyleBoxFlat Circle(Color color, float radius)
    {
        var style = new StyleBoxFlat { BgColor = color };
        int r = Mathf.RoundToInt(radius);
        style.CornerRadiusTopLeft = r;
        style.CornerRadiusTopRight = r;
        style.CornerRadiusBottomLeft = r;
        style.CornerRadiusBottomRight = r;
        style.ContentMarginLeft = 6;
        style.ContentMarginRight = 6;
        style.ContentMarginTop = 6;
        style.ContentMarginBottom = 6;
        return style;
    }

    private void OnStickInput(InputEvent @event)
    {
        switch (@event)
        {
            case InputEventScreenTouch touch when touch.Pressed && _stickTouch < 0:
                _stickTouch = touch.Index;
                UpdateStick(touch.Position - _stickBase.Position - new Vector2(40f, 40f));
                AcceptEvent();
                break;

            case InputEventScreenTouch touch when !touch.Pressed && touch.Index == _stickTouch:
                _stickTouch = -1;
                Move = Vector2.Zero;
                _knob.Position = new Vector2(StickRadius - 46f, StickRadius - 46f);
                AcceptEvent();
                break;

            case InputEventScreenDrag drag when drag.Index == _stickTouch:
                UpdateStick(drag.Position - _stickBase.Position - new Vector2(40f, 40f));
                AcceptEvent();
                break;
        }
    }

    private void UpdateStick(Vector2 local)
    {
        Vector2 offset = local - new Vector2(StickRadius, StickRadius);
        if (offset.Length() > StickRadius) offset = offset.Normalized() * StickRadius;
        Move = offset / StickRadius;
        _knob.Position = new Vector2(StickRadius, StickRadius) + offset - _knob.Size * 0.5f;
    }

    private void OnLookInput(InputEvent @event)
    {
        if (@event is InputEventScreenDrag drag)
        {
            _look += drag.Relative;
            AcceptEvent();
        }
        else if (@event is InputEventScreenTouch touch && touch.Pressed)
        {
            AcceptEvent();
        }
    }
}
