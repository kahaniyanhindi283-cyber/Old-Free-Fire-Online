using FFO.Shared;
using Godot;

namespace FFO.Client;

/// <summary>
/// A low-poly, blocky character in the 2018 style: coloured body parts from the
/// shared catalog, a name tag, a pet companion and a parachute canopy.
/// </summary>
public partial class Avatar : Node3D
{
    public int PlayerId { get; private set; }
    public byte Team { get; private set; }
    public bool IsSelf { get; private set; }

    private Node3D _body;
    private Node3D _canopy;
    private Label3D _tag;
    private MeshInstance3D _pet;
    private MeshInstance3D _backpack;

    private Vector3 _targetPosition;
    private float _targetYaw;
    private bool _spawned;

    public void Setup(MatchPlayerDto dto, bool isSelf)
    {
        PlayerId = dto.Id;
        Team = dto.Team;
        IsSelf = isSelf;
        Name = $"Player_{dto.Id}";

        Color skin = new(0.78f, 0.60f, 0.44f);
        Color shirt = new(0.28f, 0.36f, 0.55f);
        Color pants = new(0.20f, 0.22f, 0.28f);
        Color hair = new(0.16f, 0.12f, 0.10f);

        var character = Catalog.Character(dto.Character);
        if (character != null)
        {
            skin = Conv.Col(character.SkinColor);
            shirt = Conv.Col(character.ShirtColor);
            pants = Conv.Col(character.PantsColor);
            hair = Conv.Col(character.HairColor);
        }

        var bundle = Catalog.Bundle(dto.Bundle);
        if (bundle != null)
        {
            shirt = Conv.Col(bundle.ShirtColor);
            pants = Conv.Col(bundle.PantsColor);
        }

        _body = new Node3D { Name = "Body" };
        AddChild(_body);

        // Legs, torso, arms and head as simple blocks.
        Part(_body, "LegL", new Vector3(-0.17f, 0.42f, 0), new Vector3(0.26f, 0.84f, 0.28f), pants);
        Part(_body, "LegR", new Vector3(0.17f, 0.42f, 0), new Vector3(0.26f, 0.84f, 0.28f), pants);
        Part(_body, "Torso", new Vector3(0, 1.16f, 0), new Vector3(0.62f, 0.72f, 0.36f), shirt);
        Part(_body, "ArmL", new Vector3(-0.40f, 1.16f, 0), new Vector3(0.20f, 0.70f, 0.22f), skin);
        Part(_body, "ArmR", new Vector3(0.40f, 1.16f, 0), new Vector3(0.20f, 0.70f, 0.22f), skin);
        Part(_body, "Head", new Vector3(0, 1.68f, 0), new Vector3(0.42f, 0.40f, 0.40f), skin);
        Part(_body, "Hair", new Vector3(0, 1.88f, 0), new Vector3(0.46f, 0.16f, 0.44f), hair);

        // A weapon block in the hands so the player always reads as armed.
        Part(_body, "Gun", new Vector3(0.30f, 1.10f, -0.36f), new Vector3(0.10f, 0.12f, 0.72f),
            new Color(0.14f, 0.14f, 0.16f));

        if (!string.IsNullOrEmpty(dto.Backpack))
        {
            _backpack = Part(_body, "Backpack", new Vector3(0, 1.20f, 0.26f),
                new Vector3(0.46f, 0.52f, 0.24f), new Color(0.30f, 0.26f, 0.18f));
        }

        var pet = Catalog.Pet(dto.Pet);
        if (pet != null)
        {
            _pet = Part(this, "Pet", new Vector3(0.75f, 0.35f, 0.2f),
                new Vector3(0.42f, 0.42f, 0.42f), Conv.Col(pet.BodyColor));
        }

        _canopy = new Node3D { Name = "Canopy", Visible = false };
        AddChild(_canopy);
        Part(_canopy, "Chute", new Vector3(0, 4.4f, 0), new Vector3(3.2f, 0.24f, 3.2f),
            new Color(0.85f, 0.28f, 0.24f));
        Part(_canopy, "ChuteTip", new Vector3(0, 4.9f, 0), new Vector3(2.2f, 0.22f, 2.2f),
            new Color(0.95f, 0.95f, 0.92f));
        Part(_canopy, "LineL", new Vector3(-1.1f, 3.2f, 0), new Vector3(0.06f, 2.2f, 0.06f),
            new Color(0.2f, 0.2f, 0.2f));
        Part(_canopy, "LineR", new Vector3(1.1f, 3.2f, 0), new Vector3(0.06f, 2.2f, 0.06f),
            new Color(0.2f, 0.2f, 0.2f));

        _tag = new Label3D
        {
            Text = dto.Name,
            FontSize = 48,
            PixelSize = 0.006f,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = false,
            OutlineSize = 8,
            Modulate = isSelf ? new Color(0.65f, 0.95f, 0.65f) : Colors.White,
            Position = new Vector3(0, 2.35f, 0),
        };
        AddChild(_tag);
    }

    private static MeshInstance3D Part(Node3D parent, string name, Vector3 position, Vector3 size, Color color)
    {
        var mesh = new BoxMesh { Size = size };
        var mat = new StandardMaterial3D
        {
            AlbedoColor = color,
            Roughness = 0.85f,
        };
        var instance = new MeshInstance3D
        {
            Name = name,
            Mesh = mesh,
            Position = position,
            MaterialOverride = mat,
        };
        parent.AddChild(instance);
        return instance;
    }

    /// <summary>Applies an authoritative snapshot entry, interpolating towards it.</summary>
    public void Apply(PlayerSnapshot snap, bool instant)
    {
        _targetPosition = Conv.G(snap.Position);
        _targetYaw = Mathf.DegToRad(snap.Yaw);

        if (instant || !_spawned)
        {
            Position = _targetPosition;
            Rotation = new Vector3(0, _targetYaw, 0);
            _spawned = true;
        }

        bool alive = snap.Alive && snap.State != (byte)PlayerState.Dead;
        Visible = alive || IsSelf;

        if (_body != null)
        {
            var state = (PlayerState)snap.State;
            float heightScale = 1f;
            float yOffset = 0f;

            switch (state)
            {
                case PlayerState.Crouch:
                case PlayerState.Prone:
                    heightScale = 0.62f;
                    break;
                case PlayerState.Freefall:
                    heightScale = 0.85f;
                    break;
            }

            _body.Scale = new Vector3(1f, heightScale, 1f);
            _body.Position = new Vector3(0, yOffset, 0);
            _canopy.Visible = state == PlayerState.Parachute;
        }

        if (_tag != null)
        {
            string text = IsSelf ? "YOU" : _tag.Text;
            if (!alive) text = $"{text}  KIA";
            else if (snap.Health < 40) text = $"{text}  {snap.Health}hp";
            _tag.Text = text;
        }
    }

    /// <summary>Moves the visual towards the latest snapshot (called every frame).</summary>
    public void Interpolate(float delta, float sharpness = 12f)
    {
        if (!_spawned) return;
        float t = Mathf.Clamp(delta * sharpness, 0f, 1f);
        Position = Position.Lerp(_targetPosition, t);
        Rotation = new Vector3(0, Mathf.LerpAngle(Rotation.Y, _targetYaw, t), 0);
    }
}
