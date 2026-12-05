using FFO.Shared;
using Godot;

namespace FFO.Client;

/// <summary>
/// Entry point. Owns the 3D lobby stage, the lobby UI and the live match view,
/// and pumps the client network loop every frame.
/// </summary>
public partial class Boot : Node
{
    private LobbyUI _lobby;
    private MatchView _match;
    private Node3D _stage;
    private Camera3D _stageCamera;
    private Node3D _preview;
    private float _spin;

    public override void _Ready()
    {
        BuildStage();

        _lobby = new LobbyUI { Name = "LobbyUi" };
        AddChild(_lobby);
        _lobby.MatchBegin += OnMatchBegin;

        _lobby.Client.ProfileUpdated += OnProfileChanged;
        _lobby.Client.SocketLost += _ => SetLobbyVisible(true);
    }

    // ---------------------------------------------------------------- 3D lobby stage

    private void BuildStage()
    {
        _stage = new Node3D { Name = "LobbyStage" };
        AddChild(_stage);

        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = new Color(0.06f, 0.09f, 0.13f),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.55f, 0.62f, 0.72f),
            AmbientLightEnergy = 0.9f,
        };
        _stage.AddChild(new WorldEnvironment { Environment = env });

        var key = new DirectionalLight3D
        {
            Rotation = new Vector3(Mathf.DegToRad(-45f), Mathf.DegToRad(30f), 0f),
            LightEnergy = 1.3f,
            ShadowEnabled = true,
        };
        _stage.AddChild(key);

        var rim = new DirectionalLight3D
        {
            Rotation = new Vector3(Mathf.DegToRad(-20f), Mathf.DegToRad(-140f), 0f),
            LightColor = new Color(0.55f, 0.75f, 1f),
            LightEnergy = 0.55f,
        };
        _stage.AddChild(rim);

        var platform = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 2.6f, BottomRadius = 2.8f, Height = 0.35f },
            Position = new Vector3(0, -0.18f, 0),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.14f, 0.18f, 0.23f), Metallic = 0.3f, Roughness = 0.6f },
        };
        _stage.AddChild(platform);

        var ring = new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 2.5f, OuterRadius = 2.62f, RingSegments = 48, Rings = 12 },
            Position = new Vector3(0, 0.02f, 0),
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(1f, 0.78f, 0.28f, 0.85f),
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            },
        };
        _stage.AddChild(ring);

        _preview = new Node3D { Name = "Preview" };
        _stage.AddChild(_preview);
        BuildPreviewAvatar();

        _stageCamera = new Camera3D
        {
            Name = "StageCamera",
            Position = new Vector3(0, 1.9f, 5.2f),
            Fov = 45f,
            Current = true,
        };
        _stage.AddChild(_stageCamera);
        _stageCamera.LookAt(new Vector3(0, 1.1f, 0), Vector3.Up);
    }

    private void BuildPreviewAvatar()
    {
        foreach (var child in _preview.GetChildren())
        {
            _preview.RemoveChild(child);
            child.QueueFree();
        }

        var profile = _lobby?.Client?.Profile;
        var dto = new MatchPlayerDto
        {
            Id = 0,
            Name = profile?.Name ?? "Recruit",
            Team = 1,
        };

        var avatar = new Avatar { Name = "PreviewAvatar" };
        avatar.Setup(dto, true);
        _preview.AddChild(avatar);
    }

    private void OnProfileChanged(GameClient client)
    {
        if (_match == null) BuildPreviewAvatar();
    }

    // ---------------------------------------------------------------- match lifecycle

    private void OnMatchBegin(GameClient client)
    {
        if (_match != null) return;

        SetLobbyVisible(false);

        _match = new MatchView { Name = "Match" };
        AddChild(_match);
        _match.Finished += OnMatchFinished;
        _match.Initialize(client);
    }

    private void OnMatchFinished()
    {
        if (_match == null) return;

        _match.Finished -= OnMatchFinished;
        _match.QueueFree();
        _match = null;

        if (_stageCamera != null) _stageCamera.Current = true;
        SetLobbyVisible(true);
        BuildPreviewAvatar();
        _lobby?.Client?.RequestProfile();
    }

    private void SetLobbyVisible(bool visible)
    {
        if (_lobby != null) _lobby.Visible = visible;
        if (_stage != null) _stage.Visible = visible;
    }

    public override void _Process(double delta)
    {
        _lobby?.Client?.Poll(delta);

        if (_match == null && _preview != null)
        {
            _spin += (float)delta * 0.55f;
            _preview.Rotation = new Vector3(0, _spin, 0);
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest && _lobby?.Client != null) _lobby.Client.Dispose();
    }
}
