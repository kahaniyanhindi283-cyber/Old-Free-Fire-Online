using System;
using System.Collections.Generic;
using FFO.Shared;
using Godot;
using NVec3 = System.Numerics.Vector3;

namespace FFO.Client;

/// <summary>
/// The live match: builds the island, spawns avatars and vehicles, drives the
/// third-person camera, samples PC + touch input and pushes snapshots into the HUD.
/// </summary>
public partial class MatchView : Node3D
{
    private const float MouseSensitivity = 0.11f;
    private const float TouchSensitivity = 0.14f;
    private const float FireInterval = 0.085f;

    public event Action Finished;

    private GameClient _client;
    private Hud _hud;
    private Camera3D _camera;
    private Node3D _world;
    private MeshInstance3D _zoneRing;
    private MeshInstance3D _nextRing;
    private Node3D _plane;
    private Node3D _vehicleRoot;

    private readonly Dictionary<int, Avatar> _avatars = new();
    private readonly Dictionary<int, Node3D> _vehicles = new();
    private readonly Dictionary<int, string> _names = new();
    private readonly HashSet<InputButtons> _queuedButtons = new();
    private readonly List<ActionKind> _queuedActions = new();

    private float _yaw;
    private float _pitch = -8f;
    private Vector3 _camPivot;
    private float _inputTimer;
    private float _fireTimer;
    private float _endTimer = -1f;
    private bool _mouseCaptured;

    public void Initialize(GameClient client)
    {
        _client = client;

        BuildEnvironment();

        _world = WorldBuilder.Build();
        AddChild(_world);

        _vehicleRoot = new Node3D { Name = "Vehicles" };
        AddChild(_vehicleRoot);

        BuildZoneRing();
        BuildPlane();
        BuildCamera();

        _hud = new Hud { Name = "Hud" };
        AddChild(_hud);
        _hud.SetVisibleForMatch(true);

        if (client.Match != null)
        {
            foreach (var player in client.Match.Players)
            {
                _names[player.Id] = player.Name;
                AddAvatar(player);
            }
        }

        client.SnapshotReceived += OnSnapshot;
        client.EventsReceived += OnEvents;
        client.MatchEnded += OnMatchEnded;

        CaptureMouse(true);

        if (client.Latest != null) OnSnapshot(client);
    }

    private void BuildEnvironment()
    {
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky,
            AmbientLightSource = Godot.Environment.AmbientSource.Sky,
            AmbientLightEnergy = 0.85f,
            FogEnabled = true,
            FogLightColor = new Color(0.72f, 0.8f, 0.88f),
            FogDensity = 0.0016f,
        };

        var sky = new Sky { SkyMaterial = new ProceduralSkyMaterial { SkyTopColor = new Color(0.32f, 0.55f, 0.82f), SkyHorizonColor = new Color(0.78f, 0.87f, 0.94f), GroundBottomColor = new Color(0.3f, 0.36f, 0.3f) } };
        env.Sky = sky;

        var worldEnv = new WorldEnvironment { Environment = env };
        AddChild(worldEnv);

        var sun = new DirectionalLight3D
        {
            Rotation = new Vector3(Mathf.DegToRad(-52f), Mathf.DegToRad(38f), 0f),
            LightEnergy = 1.15f,
            ShadowEnabled = true,
            DirectionalShadowMaxDistance = 180f,
        };
        AddChild(sun);
    }

    private void BuildCamera()
    {
        _camera = new Camera3D
        {
            Name = "MatchCamera",
            Far = 4200f,
            Fov = 72f,
            Current = true,
        };
        AddChild(_camera);
    }

    private void BuildZoneRing()
    {
        _zoneRing = MakeRing("ZoneRing", new Color(0.35f, 0.85f, 1f, 0.30f));
        _nextRing = MakeRing("NextRing", new Color(1f, 1f, 1f, 0.16f));
    }

    private MeshInstance3D MakeRing(string name, Color color)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int segments = 96;
        const float height = 1f;
        for (int i = 0; i < segments; i++)
        {
            float a0 = Mathf.Tau * i / segments;
            float a1 = Mathf.Tau * (i + 1) / segments;
            Vector3 p0 = new(Mathf.Cos(a0), 0, Mathf.Sin(a0));
            Vector3 p1 = new(Mathf.Cos(a1), 0, Mathf.Sin(a1));

            st.SetNormal(new Vector3(-p0.X, 0, -p0.Z));
            st.AddVertex(p0);
            st.SetNormal(new Vector3(-p1.X, 0, -p1.Z));
            st.AddVertex(p1);
            st.SetNormal(new Vector3(-p0.X, 0, -p0.Z));
            st.AddVertex(p0 + Vector3.Up * height);

            st.SetNormal(new Vector3(-p1.X, 0, -p1.Z));
            st.AddVertex(p1);
            st.SetNormal(new Vector3(-p1.X, 0, -p1.Z));
            st.AddVertex(p1 + Vector3.Up * height);
            st.SetNormal(new Vector3(-p0.X, 0, -p0.Z));
            st.AddVertex(p0 + Vector3.Up * height);
        }

        var mesh = st.Commit();
        var material = new StandardMaterial3D
        {
            AlbedoColor = color,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        mesh.SurfaceSetMaterial(0, material);

        var instance = new MeshInstance3D { Name = name, Mesh = mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(instance);
        return instance;
    }

    private void BuildPlane()
    {
        _plane = new Node3D { Name = "Plane" };
        var body = new StandardMaterial3D { AlbedoColor = new Color(0.85f, 0.86f, 0.88f) };
        var accent = new StandardMaterial3D { AlbedoColor = new Color(0.55f, 0.2f, 0.18f) };

        AddPart(_plane, new BoxMesh { Size = new Vector3(5.4f, 4.2f, 26f) }, Vector3.Zero, body);
        AddPart(_plane, new BoxMesh { Size = new Vector3(34f, 0.7f, 5.2f) }, new Vector3(0, 0.4f, -1f), body);
        AddPart(_plane, new BoxMesh { Size = new Vector3(11f, 0.6f, 3.4f) }, new Vector3(0, 0.6f, -11f), accent);
        AddPart(_plane, new BoxMesh { Size = new Vector3(0.8f, 5.2f, 4.4f) }, new Vector3(0, 3.2f, 11.6f), accent);

        AddChild(_plane);
        _plane.Visible = false;
    }

    private static void AddPart(Node3D parent, Mesh mesh, Vector3 offset, Material material)
    {
        var instance = new MeshInstance3D { Mesh = mesh, Position = offset };
        if (material != null) instance.MaterialOverride = material;
        parent.AddChild(instance);
    }

    private void AddAvatar(MatchPlayerDto dto)
    {
        if (_avatars.ContainsKey(dto.Id)) return;
        var avatar = new Avatar { Name = $"P{dto.Id}" };
        avatar.Setup(dto, dto.Id == _client.PlayerId);
        AddChild(avatar);
        _avatars[dto.Id] = avatar;
    }

    // ---------------------------------------------------------------- snapshots

    private void OnSnapshot(GameClient client)
    {
        var snap = client.Latest;
        if (snap == null) return;

        if (snap.Self != null)
        {
            if (_avatars.TryGetValue(snap.Self.Id, out var me)) me.Apply(snap.Self, false);
            foreach (var other in snap.Others)
            {
                if (!_avatars.TryGetValue(other.Id, out var avatar))
                {
                    var dto = new MatchPlayerDto { Id = other.Id, Name = _names.GetValueOrDefault(other.Id, $"Player {other.Id}"), Team = other.Team };
                    AddAvatar(dto);
                    avatar = _avatars[other.Id];
                }
                avatar.Apply(other, false);
            }
        }

        UpdateVehicles(snap);
        UpdateZone(snap);
        UpdatePlane(snap);
    }

    private void UpdateVehicles(Snapshot snap)
    {
        var seen = new HashSet<int>();
        foreach (var vehicle in snap.Vehicles)
        {
            seen.Add(vehicle.Id);
            if (!_vehicles.TryGetValue(vehicle.Id, out var node))
            {
                node = BuildVehicle(vehicle);
                _vehicleRoot.AddChild(node);
                _vehicles[vehicle.Id] = node;
            }

            node.Position = Conv.G(vehicle.Position);
            node.Rotation = new Vector3(0, Mathf.DegToRad(-vehicle.Yaw), 0);
        }

        List<int> stale = null;
        foreach (var id in _vehicles.Keys)
        {
            if (!seen.Contains(id)) (stale ??= new List<int>()).Add(id);
        }

        if (stale != null)
        {
            foreach (var id in stale)
            {
                _vehicles[id].QueueFree();
                _vehicles.Remove(id);
            }
        }
    }

    private static Node3D BuildVehicle(VehicleSnapshot vehicle)
    {
        var root = new Node3D();
        var kind = (VehicleKind)vehicle.Kind;

        (Vector3 size, Vector3 cabin, Color color) = kind switch
        {
            VehicleKind.Car => (new Vector3(2.0f, 0.9f, 4.4f), new Vector3(1.8f, 0.8f, 2.0f), new Color(0.72f, 0.24f, 0.22f)),
            VehicleKind.Motorcycle => (new Vector3(0.7f, 0.8f, 2.2f), new Vector3(0.5f, 0.5f, 0.6f), new Color(0.2f, 0.2f, 0.24f)),
            VehicleKind.MonsterTruck => (new Vector3(2.6f, 1.4f, 5.0f), new Vector3(2.0f, 1.2f, 2.4f), new Color(0.35f, 0.5f, 0.25f)),
            _ => (new Vector3(2.1f, 1.0f, 4.2f), new Vector3(1.9f, 0.9f, 2.2f), new Color(0.3f, 0.42f, 0.55f)),
        };

        var bodyMaterial = new StandardMaterial3D { AlbedoColor = color };
        var glassMaterial = new StandardMaterial3D { AlbedoColor = new Color(0.2f, 0.28f, 0.35f), Metallic = 0.4f, Roughness = 0.25f };

        AddPart(root, new BoxMesh { Size = size }, new Vector3(0, size.Y * 0.5f + 0.35f, 0), bodyMaterial);
        AddPart(root, new BoxMesh { Size = cabin }, new Vector3(0, size.Y + cabin.Y * 0.5f + 0.3f, -0.2f), glassMaterial);

        var wheelMaterial = new StandardMaterial3D { AlbedoColor = new Color(0.1f, 0.1f, 0.12f) };
        float wx = size.X * 0.52f;
        float wz = size.Z * 0.32f;
        foreach (float sx in new[] { -1f, 1f })
        {
            foreach (float sz in new[] { -1f, 1f })
            {
                var wheel = new MeshInstance3D
                {
                    Mesh = new CylinderMesh { TopRadius = 0.42f, BottomRadius = 0.42f, Height = 0.32f },
                    Position = new Vector3(wx * sx, 0.42f, wz * sz),
                    Rotation = new Vector3(0, 0, Mathf.Pi * 0.5f),
                    MaterialOverride = wheelMaterial,
                };
                root.AddChild(wheel);
            }
        }

        return root;
    }

    private void UpdateZone(Snapshot snap)
    {
        if (snap.Zone == null) return;
        var zone = snap.Zone;

        _zoneRing.Visible = true;
        _zoneRing.Scale = new Vector3(zone.Radius, 26f, zone.Radius);
        _zoneRing.Position = new Vector3(zone.Center.X, WorldBuilder.GroundAt(zone.Center.X, zone.Center.Z), zone.Center.Z);

        bool hasNext = zone.NextRadius > 1f;
        _nextRing.Visible = hasNext;
        if (hasNext)
        {
            _nextRing.Scale = new Vector3(zone.NextRadius, 30f, zone.NextRadius);
            _nextRing.Position = new Vector3(zone.NextCenter.X, WorldBuilder.GroundAt(zone.NextCenter.X, zone.NextCenter.Z), zone.NextCenter.Z);
        }
    }

    private void UpdatePlane(Snapshot snap)
    {
        if (snap.Plane == null) return;
        _plane.Visible = snap.Plane.Active;
        if (!snap.Plane.Active) return;
        _plane.Position = Conv.G(snap.Plane.Position);
        _plane.Rotation = new Vector3(0, Mathf.DegToRad(-snap.Plane.Yaw), 0);
    }

    // ---------------------------------------------------------------- events

    private void OnEvents(List<GameEvent> events)
    {
        foreach (var e in events)
        {
            string actor = _names.GetValueOrDefault(e.ActorId, e.ActorId == _client.PlayerId ? "You" : $"Player {e.ActorId}");
            string target = _names.GetValueOrDefault(e.TargetId, e.TargetId == _client.PlayerId ? "You" : $"Player {e.TargetId}");

            string text = e.Kind switch
            {
                GameEventKind.Kill => $"{actor} eliminated {target}",
                GameEventKind.Knock => $"{actor} knocked down {target}",
                GameEventKind.ZoneDamage => "",
                GameEventKind.ZonePhase => "Safe zone is closing",
                _ => "",
            };

            if (!string.IsNullOrEmpty(text)) _hud?.AddFeed(text);
            if (e.ActorId == _client.PlayerId && e.Kind == GameEventKind.Kill) _hud?.ShowMessage("ELIMINATED", 1.2f);
        }
    }

    private void OnMatchEnded(GameClient client)
    {
        if (_endTimer >= 0) return;
        _endTimer = 3.2f;
        var result = client.Result;
        if (result == null)
        {
            _hud?.ShowMessage("MATCH OVER", 3f);
            return;
        }

        _hud?.ShowMessage(result.Victory ? "VICTORY!" : $"#{result.Placement} / {result.TotalPlayers}", 3.2f);
    }

    // ---------------------------------------------------------------- input

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventMouseMotion motion && _mouseCaptured)
        {
            _yaw -= motion.Relative.X * MouseSensitivity;
            _pitch = Mathf.Clamp(_pitch - motion.Relative.Y * MouseSensitivity, -80f, 80f);
            return;
        }

        if (@event is InputEventMouseButton button && button.Pressed)
        {
            if (button.ButtonIndex == MouseButton.Left && !_mouseCaptured) CaptureMouse(true);
        }

        if (@event is InputEventKey key && key.Pressed && !key.Echo)
        {
            switch (key.PhysicalKeycode)
            {
                case Key.Escape:
                    CaptureMouse(false);
                    break;
                case Key.Space:
                    QueueContextAction();
                    break;
                case Key.R:
                    _queuedActions.Add(ActionKind.Reload);
                    break;
                case Key.F:
                    _queuedActions.Add(ActionKind.Pickup);
                    break;
                case Key.H:
                    _queuedActions.Add(ActionKind.UseMedkit);
                    break;
                case Key.E:
                    _queuedActions.Add(ActionKind.EnterVehicle);
                    break;
                case Key.Q:
                    _queuedActions.Add(ActionKind.ExitVehicle);
                    break;
                case Key.G:
                    _queuedActions.Add(ActionKind.DeployChute);
                    break;
                case Key.Key1:
                    QueueWeapon(0);
                    break;
                case Key.Key2:
                    QueueWeapon(1);
                    break;
                case Key.Key3:
                    QueueWeapon(2);
                    break;
            }
        }
    }

    private void QueueWeapon(byte slot)
    {
        _queuedActions.Add(ActionKind.SwitchWeapon);
        _switchSlot = slot;
    }

    private byte _switchSlot;

    private void QueueContextAction()
    {
        var self = _client?.Latest?.Self;
        if (self == null) return;

        switch ((PlayerState)self.State)
        {
            case PlayerState.InPlane:
                _queuedActions.Add(ActionKind.JumpFromPlane);
                break;
            case PlayerState.Freefall:
                _queuedActions.Add(ActionKind.DeployChute);
                break;
            default:
                _queuedButtons.Add(InputButtons.Jump);
                break;
        }
    }

    private void CaptureMouse(bool captured)
    {
        _mouseCaptured = captured;
        Input.MouseMode = captured ? Input.MouseModeEnum.Captured : Input.MouseModeEnum.Visible;
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;

        if (_endTimer >= 0)
        {
            _endTimer -= dt;
            if (_endTimer <= 0)
            {
                _endTimer = -2f;
                Finish();
                return;
            }
        }

        var snap = _client?.Latest;

        UpdateCamera(dt, snap);
        SampleInput(dt, snap);

        foreach (var avatar in _avatars.Values) avatar.Interpolate(dt);

        if (_hud != null && snap != null)
        {
            _hud.UpdateSnapshot(snap, WeaponName(snap.Self?.WeaponId ?? 0), _client.PingMs);
        }
    }

    private static string WeaponName(byte id) =>
        Weapons.IsValid(id) ? Weapons.Get(id).Name : "";

    private void UpdateCamera(float dt, Snapshot snap)
    {
        if (_camera == null) return;

        var touch = _hud?.Touch;
        if (touch != null && touch.Visible)
        {
            Vector2 look = touch.ConsumeLook();
            _yaw -= look.X * TouchSensitivity;
            _pitch = Mathf.Clamp(_pitch - look.Y * TouchSensitivity, -80f, 80f);
        }

        Vector3 target = snap?.Self != null
            ? Conv.G(snap.Self.Position) + Vector3.Up * 1.65f
            : new Vector3(0, 40, 0);

        float yawRad = Mathf.DegToRad(_yaw);
        float pitchRad = Mathf.DegToRad(_pitch);
        Vector3 forward = new(
            Mathf.Sin(yawRad) * Mathf.Cos(pitchRad),
            Mathf.Sin(pitchRad),
            -Mathf.Cos(yawRad) * Mathf.Cos(pitchRad));

        bool aiming = Input.IsMouseButtonPressed(MouseButton.Right) || (touch != null && touch.IsHeld(InputButtons.Aim));
        float distance = aiming ? 2.3f : 4.7f;

        Vector3 desired = target - forward * distance;
        float floor = WorldBuilder.GroundAt(desired.X, desired.Z) + 0.7f;
        if (desired.Y < floor) desired.Y = floor;

        _camPivot = _camPivot == Vector3.Zero ? target : _camPivot.Lerp(target, 1f - Mathf.Exp(-16f * dt));
        _camera.GlobalPosition = _camera.GlobalPosition.Lerp(desired, 1f - Mathf.Exp(-20f * dt));
        _camera.LookAt(_camPivot + forward * 30f, Vector3.Up);
    }

    private void SampleInput(float dt, Snapshot snap)
    {
        if (snap?.Self == null || _endTimer < -1f) return;

        var touch = _hud?.Touch;
        bool touchActive = touch != null && touch.Visible;

        float moveX = 0f;
        float moveZ = 0f;
        InputButtons buttons = InputButtons.None;

        // ---- PC keyboard.
        if (Input.IsPhysicalKeyPressed(Key.W)) moveZ += 1f;
        if (Input.IsPhysicalKeyPressed(Key.S)) moveZ -= 1f;
        if (Input.IsPhysicalKeyPressed(Key.A)) moveX -= 1f;
        if (Input.IsPhysicalKeyPressed(Key.D)) moveX += 1f;
        if (Input.IsPhysicalKeyPressed(Key.Shift)) buttons |= InputButtons.Sprint;
        if (Input.IsPhysicalKeyPressed(Key.Ctrl)) buttons |= InputButtons.Crouch;
        if (Input.IsPhysicalKeyPressed(Key.Z)) buttons |= InputButtons.Prone;
        if (Input.IsMouseButtonPressed(MouseButton.Right)) buttons |= InputButtons.Aim;

        bool firing = Input.IsMouseButtonPressed(MouseButton.Left) && _mouseCaptured;

        // ---- mobile overlay.
        if (touchActive)
        {
            Vector2 stick = touch.Move;
            if (stick.Length() > 0.08f)
            {
                moveX += stick.X;
                moveZ -= stick.Y;
            }

            buttons |= touch.Held;
            firing |= touch.IsHeld(InputButtons.Fire);

            foreach (var flag in new[] { InputButtons.Jump, InputButtons.Reload, InputButtons.Interact, InputButtons.Heal, InputButtons.DeployChute, InputButtons.VehicleExit, InputButtons.Sprint, InputButtons.Crouch, InputButtons.Prone })
            {
                if (!touch.ConsumePress(flag)) continue;
                switch (flag)
                {
                    case InputButtons.Reload: _queuedActions.Add(ActionKind.Reload); break;
                    case InputButtons.Interact: _queuedActions.Add(ActionKind.Pickup); break;
                    case InputButtons.Heal: _queuedActions.Add(ActionKind.UseMedkit); break;
                    case InputButtons.DeployChute: _queuedActions.Add(ActionKind.DeployChute); break;
                    case InputButtons.VehicleExit: _queuedActions.Add(ActionKind.ExitVehicle); break;
                    default: _queuedButtons.Add(flag); break;
                }
            }
        }

        foreach (var flag in _queuedButtons) buttons |= flag;

        var state = (PlayerState)snap.Self.State;
        if (state == PlayerState.InPlane && (buttons & InputButtons.Jump) != 0)
        {
            _queuedActions.Add(ActionKind.JumpFromPlane);
            buttons &= ~InputButtons.Jump;
        }
        else if (state == PlayerState.Freefall && (buttons & InputButtons.Jump) != 0)
        {
            _queuedActions.Add(ActionKind.DeployChute);
            buttons &= ~InputButtons.Jump;
        }

        // ---- rate-limited packet send (the server tick is 20 Hz).
        _inputTimer += dt;
        if (_inputTimer >= 0.05f)
        {
            _client.SendInput(_inputTimer, moveX, moveZ, _yaw, _pitch, buttons);
            _inputTimer = 0f;
            _queuedButtons.Clear();
        }

        // ---- queued one-shot actions.
        if (_queuedActions.Count > 0)
        {
            NVec3 aim = AimDirection();
            foreach (var action in _queuedActions)
            {
                byte arg = action == ActionKind.SwitchWeapon ? _switchSlot : (byte)0;
                _client.SendAction(action, arg, aim);
            }
            _queuedActions.Clear();
        }

        // ---- shooting.
        _fireTimer -= dt;
        if (firing && _fireTimer <= 0f)
        {
            _client.SendShoot(AimDirection());
            _fireTimer = FireInterval;
        }
        else if (!firing)
        {
            _fireTimer = 0f;
        }
    }

    private NVec3 AimDirection()
    {
        float yawRad = Mathf.DegToRad(_yaw);
        float pitchRad = Mathf.DegToRad(_pitch);
        return new NVec3(
            Mathf.Sin(yawRad) * Mathf.Cos(pitchRad),
            Mathf.Sin(pitchRad),
            -Mathf.Cos(yawRad) * Mathf.Cos(pitchRad));
    }

    private void Finish()
    {
        if (_client != null)
        {
            _client.SnapshotReceived -= OnSnapshot;
            _client.EventsReceived -= OnEvents;
            _client.MatchEnded -= OnMatchEnded;
        }

        CaptureMouse(false);
        _hud?.SetVisibleForMatch(false);
        Finished?.Invoke();
    }

    public override void _ExitTree()
    {
        if (Input.MouseMode == Input.MouseModeEnum.Captured) Input.MouseMode = Input.MouseModeEnum.Visible;
    }
}
