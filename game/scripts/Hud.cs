using System;
using System.Collections.Generic;
using FFO.Shared;
using Godot;

namespace FFO.Client;

/// <summary>
/// In-match HUD: health/armour, weapon, zone timer, alive count, kill feed,
/// minimap and the mobile touch overlay.
/// </summary>
public partial class Hud : CanvasLayer
{
    private Label _aliveLabel;
    private Label _zoneLabel;
    private Label _pingLabel;
    private Label _weaponLabel;
    private Label _killsLabel;
    private Label _centerMessage;
    private Label _hintLabel;
    private ColorRect _healthFill;
    private ColorRect _armorFill;
    private ColorRect _flash;
    private Control _crosshair;
    private Control _minimap;
    private VBoxContainer _feed;

    private readonly List<(Label Label, float Expires)> _feedEntries = new();
    private float _flashAmount;
    private int _lastHealth = 100;
    private string _zoneText = "";
    private float _messageTimer;

    public TouchControls Touch { get; private set; }
    public bool TouchEnabled { get; private set; }

    private Snapshot _snapshot;

    public override void _Ready()
    {
        Layer = 10;
        BuildUi();
    }

    private void BuildUi()
    {
        var root = new Control { Name = "HudRoot", MouseFilter = Control.MouseFilterEnum.Ignore };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(root);

        // ---- damage flash.
        _flash = new ColorRect
        {
            Color = new Color(0.7f, 0.05f, 0.05f, 0f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _flash.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(_flash);

        // ---- top bar.
        _aliveLabel = Label3("ALIVE 0", 26, new Color(1f, 1f, 1f));
        _aliveLabel.Position = new Vector2(28, 18);
        root.AddChild(_aliveLabel);

        _zoneLabel = Label3("", 20, new Color(0.95f, 0.85f, 0.55f));
        _zoneLabel.Position = new Vector2(28, 52);
        root.AddChild(_zoneLabel);

        _killsLabel = Label3("KILLS 0", 20, new Color(0.9f, 0.9f, 0.9f));
        _killsLabel.Position = new Vector2(28, 80);
        root.AddChild(_killsLabel);

        _pingLabel = Label3("", 16, new Color(0.75f, 0.85f, 0.75f));
        _pingLabel.SetAnchorsPreset(Control.LayoutPreset.TopRight);
        _pingLabel.Position = new Vector2(-140, 18);
        root.AddChild(_pingLabel);

        // ---- minimap.
        _minimap = new Control
        {
            Size = new Vector2(180, 180),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _minimap.SetAnchorsPreset(Control.LayoutPreset.TopRight);
        _minimap.Position = new Vector2(-200, 50);
        root.AddChild(_minimap);
        _minimap.Draw += DrawMinimap;

        // ---- kill feed (top centre).
        _feed = new VBoxContainer
        {
            Position = new Vector2(0, 16),
            Size = new Vector2(420, 200),
            Alignment = BoxContainer.AlignmentMode.Begin,
        };
        _feed.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        _feed.Position = new Vector2(-210, 16);
        _feed.MouseFilter = Control.MouseFilterEnum.Ignore;
        root.AddChild(_feed);

        // ---- health + armour (bottom left).
        var healthBg = new ColorRect { Color = new Color(0, 0, 0, 0.55f), Position = new Vector2(28, -96) };
        healthBg.SetAnchorsPreset(Control.LayoutPreset.BottomLeft);
        healthBg.Size = new Vector2(280, 26);
        root.AddChild(healthBg);

        _healthFill = new ColorRect { Color = new Color(0.30f, 0.78f, 0.34f), Position = new Vector2(30, -94) };
        _healthFill.SetAnchorsPreset(Control.LayoutPreset.BottomLeft);
        _healthFill.Size = new Vector2(276, 22);
        root.AddChild(_healthFill);

        var armorBg = new ColorRect { Color = new Color(0, 0, 0, 0.55f), Position = new Vector2(28, -64) };
        armorBg.SetAnchorsPreset(Control.LayoutPreset.BottomLeft);
        armorBg.Size = new Vector2(220, 18);
        root.AddChild(armorBg);

        _armorFill = new ColorRect { Color = new Color(0.35f, 0.62f, 0.95f), Position = new Vector2(30, -62) };
        _armorFill.SetAnchorsPreset(Control.LayoutPreset.BottomLeft);
        _armorFill.Size = new Vector2(216, 14);
        root.AddChild(_armorFill);

        // ---- weapon + ammo (bottom right).
        _weaponLabel = Label3("", 22, Colors.White);
        _weaponLabel.SetAnchorsPreset(Control.LayoutPreset.BottomRight);
        _weaponLabel.Position = new Vector2(-330, -100);
        root.AddChild(_weaponLabel);

        // ---- crosshair.
        _crosshair = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        _crosshair.SetAnchorsPreset(Control.LayoutPreset.Center);
        root.AddChild(_crosshair);
        var h = new ColorRect { Color = new Color(1, 1, 1, 0.8f), Size = new Vector2(18, 2), Position = new Vector2(-9, -1) };
        var v = new ColorRect { Color = new Color(1, 1, 1, 0.8f), Size = new Vector2(2, 18), Position = new Vector2(-1, -9) };
        _crosshair.AddChild(h);
        _crosshair.AddChild(v);

        // ---- centre message + hint.
        _centerMessage = Label3("", 40, new Color(1f, 0.95f, 0.8f));
        _centerMessage.SetAnchorsPreset(Control.LayoutPreset.Center);
        _centerMessage.Position = new Vector2(-260, -120);
        _centerMessage.CustomMinimumSize = new Vector2(520, 60);
        _centerMessage.HorizontalAlignment = HorizontalAlignment.Center;
        root.AddChild(_centerMessage);

        _hintLabel = Label3("", 20, new Color(0.9f, 0.9f, 0.9f));
        _hintLabel.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);
        _hintLabel.Position = new Vector2(-260, -150);
        _hintLabel.CustomMinimumSize = new Vector2(520, 30);
        _hintLabel.HorizontalAlignment = HorizontalAlignment.Center;
        root.AddChild(_hintLabel);

        // ---- touch overlay for phones and tablets.
        TouchEnabled = DisplayServer.IsTouchscreenAvailable() || OS.GetName() == "Android" || OS.GetName() == "iOS";
        Touch = new TouchControls { Name = "Touch", Visible = TouchEnabled };
        AddChild(Touch);
    }

    private static Label Label3(string text, int size, Color color)
    {
        var label = new Label { Text = text, MouseFilter = Control.MouseFilterEnum.Ignore };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        label.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.85f));
        label.AddThemeConstantOverride("outline_size", 6);
        return label;
    }

    public void SetVisibleForMatch(bool visible)
    {
        Visible = visible;
        if (Touch != null) Touch.Visible = visible && TouchEnabled;
    }

    public void UpdateSnapshot(Snapshot snapshot, string weaponName, int pingMs)
    {
        _snapshot = snapshot;
        if (snapshot?.Self == null) return;

        var self = snapshot.Self;

        _aliveLabel.Text = $"ALIVE {AliveCount()}/{TotalPlayers()}";
        _killsLabel.Text = $"KILLS {self.Kills}";
        _pingLabel.Text = pingMs > 0 ? $"{pingMs} ms" : "";
        _weaponLabel.Text = weaponName;

        _healthFill.Size = new Vector2(276f * Mathf.Clamp(self.Health / 100f, 0f, 1f), 22);
        _healthFill.Color = self.Health > 60
            ? new Color(0.30f, 0.78f, 0.34f)
            : self.Health > 30
                ? new Color(0.9f, 0.72f, 0.2f)
                : new Color(0.88f, 0.24f, 0.2f);
        _armorFill.Size = new Vector2(216f * Mathf.Clamp(self.Armor / 100f, 0f, 1f), 14);

        if (self.Health < _lastHealth) _flashAmount = Mathf.Min(0.45f, _flashAmount + (_lastHealth - self.Health) / 120f);
        _lastHealth = self.Health;

        var zone = snapshot.Zone;
        if (zone != null)
        {
            int seconds = Mathf.RoundToInt(Mathf.Max(0, zone.SecondsLeft));
            _zoneText = zone.Shrinking
                ? $"ZONE CLOSING  {seconds / 60:0}:{seconds % 60:00}"
                : $"ZONE SHRINKS IN  {seconds / 60:0}:{seconds % 60:00}";
            _zoneLabel.Text = $"PHASE {zone.Phase + 1}   {_zoneText}";
        }

        var state = (PlayerState)self.State;
        _hintLabel.Text = state switch
        {
            PlayerState.InPlane => "Press SPACE (or JUMP) to jump out of the plane",
            PlayerState.Freefall => "Press SPACE (or CHUTE) to open your parachute",
            PlayerState.Parachute => "Steer with WASD / joystick to land",
            PlayerState.Downed => "You are down. Wait for a teammate revive.",
            _ => "",
        };
    }

    private int AliveCount()
    {
        if (_snapshot?.Self == null) return 0;
        int alive = _snapshot.Self.Alive ? 1 : 0;
        foreach (var other in _snapshot.Others)
        {
            if (other.Alive) alive++;
        }
        return alive;
    }

    private int TotalPlayers()
    {
        if (_snapshot?.Self == null) return 0;
        return 1 + _snapshot.Others.Count;
    }

    public void AddFeed(string text)
    {
        var label = Label3(text, 18, new Color(1f, 1f, 1f, 0.95f));
        label.HorizontalAlignment = HorizontalAlignment.Center;
        _feed.AddChild(label);
        _feedEntries.Add((label, 6f));

        while (_feedEntries.Count > 6)
        {
            _feedEntries[0].Label.QueueFree();
            _feedEntries.RemoveAt(0);
        }
    }

    public void ShowMessage(string text, float seconds = 3f)
    {
        _centerMessage.Text = text;
        _messageTimer = seconds;
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;

        if (_messageTimer > 0)
        {
            _messageTimer -= dt;
            if (_messageTimer <= 0) _centerMessage.Text = "";
        }

        if (_flashAmount > 0)
        {
            _flashAmount = Mathf.Max(0, _flashAmount - dt * 0.9f);
            _flash.Color = new Color(0.7f, 0.05f, 0.05f, _flashAmount);
        }

        for (int i = _feedEntries.Count - 1; i >= 0; i--)
        {
            var entry = _feedEntries[i];
            entry.Expires -= dt;
            if (entry.Expires <= 0)
            {
                entry.Label.QueueFree();
                _feedEntries.RemoveAt(i);
            }
            else if (entry.Expires < 1.5f)
            {
                entry.Label.Modulate = new Color(1, 1, 1, Mathf.Max(0, entry.Expires / 1.5f));
            }
        }

        _minimap?.QueueRedraw();
    }

    private void DrawMinimap()
    {
        const float size = 180f;
        var draw = _minimap;
        draw.DrawRect(new Rect2(0, 0, size, size), new Color(0.06f, 0.12f, 0.16f, 0.75f));
        draw.DrawRect(new Rect2(0, 0, size, size), new Color(0.5f, 0.7f, 0.8f, 0.5f), filled: false, width: 1.5f);

        Vector2 Map(FFO.Shared.WorldMap _unused, float x, float z) => new(
            (x / GameConstants.MapHalfSize * 0.5f + 0.5f) * size,
            (z / GameConstants.MapHalfSize * 0.5f + 0.5f) * size);

        if (_snapshot?.Zone != null)
        {
            var zone = _snapshot.Zone;
            Vector2 c = Map(null, zone.Center.X, zone.Center.Z);
            float r = zone.Radius / (GameConstants.MapHalfSize * 2f) * size;
            draw.DrawArc(c, r, 0, Mathf.Tau, 48, new Color(0.35f, 0.85f, 1f, 0.9f), 2f);

            if (zone.NextRadius > 0)
            {
                Vector2 nc = Map(null, zone.NextCenter.X, zone.NextCenter.Z);
                float nr = zone.NextRadius / (GameConstants.MapHalfSize * 2f) * size;
                draw.DrawArc(nc, nr, 0, Mathf.Tau, 48, new Color(1f, 1f, 1f, 0.55f), 1.5f);
            }
        }

        if (_snapshot?.Self != null)
        {
            foreach (var other in _snapshot.Others)
            {
                if (!other.Alive) continue;
                Vector2 p = Map(null, other.Position.X, other.Position.Z);
                draw.DrawCircle(p, 2.2f, new Color(0.9f, 0.35f, 0.3f, 0.95f));
            }

            Vector2 me = Map(null, _snapshot.Self.Position.X, _snapshot.Self.Position.Z);
            draw.DrawCircle(me, 3.4f, new Color(0.45f, 1f, 0.45f, 1f));
        }
    }
}
