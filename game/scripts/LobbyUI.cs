using System;
using System.Collections.Generic;
using FFO.Shared;
using Godot;

namespace FFO.Client;

/// <summary>
/// Account login plus the full meta-game lobby: play/queue, characters, bundles,
/// store, collection, friends, party and custom rooms. Every button talks to the
/// authoritative server; nothing here is a local placeholder.
/// </summary>
public partial class LobbyUI : CanvasLayer
{
    public event Action<GameClient> MatchBegin;
    public event Action<GameClient> MatchOver;

    public GameClient Client { get; private set; }

    private Control _root;
    private PanelContainer _loginPanel;
    private PanelContainer _lobbyPanel;
    private PanelContainer _resultPanel;
    private PanelContainer _toastPanel;

    private Label _toastLabel;
    private Label _loginStatus;
    private Label _header;
    private Label _statusLine;
    private Label _queueLine;
    private Label _resultTitle;
    private Label _resultBody;

    private LineEdit _hostEdit;
    private LineEdit _portEdit;
    private LineEdit _nameEdit;
    private LineEdit _passEdit;
    private LineEdit _friendEdit;
    private LineEdit _roomEdit;

    private TabContainer _tabs;
    private VBoxContainer _playList;
    private VBoxContainer _charList;
    private VBoxContainer _bundleList;
    private VBoxContainer _storeList;
    private VBoxContainer _collectionList;
    private VBoxContainer _friendList;
    private VBoxContainer _roomList;
    private OptionButton _modeSelect;

    private string _pendingAuth;
    private float _toastTimer;
    private bool _searching;
    private bool _socketOpen;

    public override void _Ready()
    {
        Layer = 5;

        Client = new GameClient();
        Client.Welcome += OnWelcome;
        Client.ProfileUpdated += OnProfileUpdated;
        Client.LobbyMessage += OnLobbyMessage;
        Client.MatchStarted += OnMatchStarted;
        Client.MatchEnded += OnMatchEnded;
        Client.Failed += OnFailed;
        Client.SocketLost += OnSocketLost;

        BuildUi();
        ShowLogin();
    }

    // ------------------------------------------------------------------ ui build

    private void BuildUi()
    {
        _root = new Control { Name = "LobbyRoot", MouseFilter = Control.MouseFilterEnum.Stop };
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);

        _loginPanel = BuildLoginPanel();
        _root.AddChild(_loginPanel);

        _lobbyPanel = BuildLobbyPanel();
        _root.AddChild(_lobbyPanel);

        _resultPanel = BuildResultPanel();
        _root.AddChild(_resultPanel);

        _toastPanel = BuildToast();
        _root.AddChild(_toastPanel);
    }

    private PanelContainer BuildLoginPanel()
    {
        var panel = new PanelContainer();
        panel.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = new Color(0.06f, 0.09f, 0.12f, 0.96f) });

        var center = new CenterContainer();
        panel.AddChild(center);

        var card = new PanelContainer { CustomMinimumSize = new Vector2(460, 0) };
        card.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.11f, 0.15f, 0.19f),
            CornerRadiusTopLeft = 10,
            CornerRadiusTopRight = 10,
            CornerRadiusBottomLeft = 10,
            CornerRadiusBottomRight = 10,
            ContentMarginLeft = 26,
            ContentMarginRight = 26,
            ContentMarginTop = 22,
            ContentMarginBottom = 22,
        });
        center.AddChild(card);

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 12);
        card.AddChild(box);

        var title = new Label { Text = "OLD FIRE 2018", HorizontalAlignment = HorizontalAlignment.Center };
        title.AddThemeFontSizeOverride("font_size", 34);
        title.AddThemeColorOverride("font_color", new Color(1f, 0.78f, 0.28f));
        box.AddChild(title);

        var sub = new Label
        {
            Text = "50 player online battle royale  •  fan inspired, original assets",
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        sub.AddThemeFontSizeOverride("font_size", 13);
        sub.AddThemeColorOverride("font_color", new Color(0.7f, 0.78f, 0.85f));
        box.AddChild(sub);

        box.AddChild(new HSeparator());

        _hostEdit = new LineEdit { Text = "127.0.0.1", PlaceholderText = "Server host" };
        _portEdit = new LineEdit { Text = "27015", PlaceholderText = "Port" };
        box.AddChild(Field("Server", _hostEdit, _portEdit));

        _nameEdit = new LineEdit { PlaceholderText = "Player name" };
        _passEdit = new LineEdit { PlaceholderText = "Password", Secret = true };
        box.AddChild(Field("Account", _nameEdit, _passEdit));

        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", 10);
        box.AddChild(buttons);

        var login = new Button { Text = "Login", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 40) };
        login.Pressed += () => BeginAuth(false);
        buttons.AddChild(login);

        var register = new Button { Text = "Create account", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 40) };
        register.Pressed += () => BeginAuth(true);
        buttons.AddChild(register);

        _loginStatus = new Label { Text = "", HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _loginStatus.AddThemeFontSizeOverride("font_size", 13);
        _loginStatus.AddThemeColorOverride("font_color", new Color(1f, 0.55f, 0.45f));
        box.AddChild(_loginStatus);

        return panel;
    }

    private PanelContainer BuildLobbyPanel()
    {
        var panel = new PanelContainer();
        panel.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = new Color(0.05f, 0.08f, 0.11f, 0.82f) });

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 24);
        margin.AddThemeConstantOverride("margin_right", 24);
        margin.AddThemeConstantOverride("margin_top", 16);
        margin.AddThemeConstantOverride("margin_bottom", 16);
        panel.AddChild(margin);

        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 10);
        margin.AddChild(column);

        var top = new HBoxContainer();
        top.AddThemeConstantOverride("separation", 18);
        column.AddChild(top);

        _header = new Label { Text = "Lobby", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _header.AddThemeFontSizeOverride("font_size", 22);
        _header.AddThemeColorOverride("font_color", new Color(1f, 0.82f, 0.35f));
        top.AddChild(_header);

        var refresh = new Button { Text = "Refresh" };
        refresh.Pressed += () => { Client.RequestProfile(); Toast("Profile refreshed"); };
        top.AddChild(refresh);

        var signOut = new Button { Text = "Sign out" };
        signOut.Pressed += () =>
        {
            Client.Disconnect();
            _socketOpen = false;
            ShowLogin();
        };
        top.AddChild(signOut);

        _tabs = new TabContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        column.AddChild(_tabs);

        _tabs.AddChild(Tab("Play", out _playList));
        _tabs.AddChild(Tab("Characters", out _charList));
        _tabs.AddChild(Tab("Bundles", out _bundleList));
        _tabs.AddChild(Tab("Store", out _storeList));
        _tabs.AddChild(Tab("Collection", out _collectionList));
        _tabs.AddChild(Tab("Friends", out _friendList));
        _tabs.AddChild(Tab("Custom room", out _roomList));

        _statusLine = new Label { Text = "" };
        _statusLine.AddThemeFontSizeOverride("font_size", 12);
        _statusLine.AddThemeColorOverride("font_color", new Color(0.66f, 0.74f, 0.8f));
        column.AddChild(_statusLine);

        return panel;
    }

    private static Control Tab(string name, out VBoxContainer list)
    {
        var scroll = new ScrollContainer { Name = name, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        var box = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 6);
        scroll.AddChild(box);
        list = box;
        return scroll;
    }

    private PanelContainer BuildResultPanel()
    {
        var panel = new PanelContainer { Visible = false };
        panel.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = new Color(0.03f, 0.05f, 0.07f, 0.92f) });

        var center = new CenterContainer();
        panel.AddChild(center);

        var card = new PanelContainer { CustomMinimumSize = new Vector2(420, 0) };
        card.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.1f, 0.14f, 0.18f),
            ContentMarginLeft = 24,
            ContentMarginRight = 24,
            ContentMarginTop = 20,
            ContentMarginBottom = 20,
        });
        center.AddChild(card);

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 12);
        card.AddChild(box);

        _resultTitle = new Label { Text = "MATCH OVER", HorizontalAlignment = HorizontalAlignment.Center };
        _resultTitle.AddThemeFontSizeOverride("font_size", 30);
        box.AddChild(_resultTitle);

        _resultBody = new Label { Text = "", HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        box.AddChild(_resultBody);

        var back = new Button { Text = "Back to lobby", CustomMinimumSize = new Vector2(0, 40) };
        back.Pressed += () => { _resultPanel.Visible = false; ShowLobby(); };
        box.AddChild(back);

        return panel;
    }

    private PanelContainer BuildToast()
    {
        var panel = new PanelContainer { Visible = false };
        panel.SetAnchorsPreset(Control.LayoutPreset.TopWide);
        panel.OffsetTop = 12;
        panel.OffsetLeft = 220;
        panel.OffsetRight = -220;
        panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.1f, 0.13f, 0.17f, 0.94f),
            ContentMarginLeft = 14,
            ContentMarginRight = 14,
            ContentMarginTop = 8,
            ContentMarginBottom = 8,
        });

        _toastLabel = new Label { Text = "", HorizontalAlignment = HorizontalAlignment.Center };
        panel.AddChild(_toastLabel);
        return panel;
    }

    private static HBoxContainer Field(string label, LineEdit a, LineEdit b)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);

        var text = new Label { Text = label, CustomMinimumSize = new Vector2(70, 0) };
        row.AddChild(text);

        a.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        b.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(a);
        row.AddChild(b);
        return row;
    }

    // ------------------------------------------------------------------ screens

    private void ShowLogin()
    {
        _loginPanel.Visible = true;
        _lobbyPanel.Visible = false;
        _resultPanel.Visible = false;
        _loginStatus.Text = "";
    }

    private void ShowLobby()
    {
        _loginPanel.Visible = false;
        _lobbyPanel.Visible = true;
        RefreshAll();
    }

    private void ShowResult(MatchResultDto result)
    {
        if (result == null) return;

        _resultTitle.Text = result.Victory ? "VICTORY ROYALE" : $"#{result.Placement} OF {result.TotalPlayers}";
        _resultTitle.AddThemeColorOverride("font_color", result.Victory ? new Color(1f, 0.85f, 0.3f) : new Color(0.9f, 0.94f, 1f));
        _resultBody.Text =
            $"{result.Mode}  •  {result.Kills} eliminations  •  {result.Damage} damage\n" +
            $"Survived {result.SurvivedSeconds}s  •  rank {result.PointsDelta:+#;-#;0}  •  +{result.CoinsEarned} coins\n" +
            (string.IsNullOrEmpty(result.WinnerName) ? "" : $"Winner: {result.WinnerName}");
        _resultPanel.Visible = true;
    }

    // ------------------------------------------------------------------ client events

    private void BeginAuth(bool register)
    {
        if (string.IsNullOrWhiteSpace(_nameEdit.Text) || _passEdit.Text.Length < 4)
        {
            _loginStatus.Text = "Enter a name and a password of at least 4 characters.";
            return;
        }

        _pendingAuth = register ? "register" : "login";
        _loginStatus.Text = "Connecting to server...";

        if (!_socketOpen)
        {
            int port = int.TryParse(_portEdit.Text.Trim(), out int parsed) ? parsed : 27015;
            Error err = Client.Connect(_hostEdit.Text.Trim(), port);
            if (err != Error.Ok)
            {
                _loginStatus.Text = $"Cannot open socket: {err}";
                _pendingAuth = null;
            }
            else
            {
                _socketOpen = true;
            }
        }
        else
        {
            SendAuth();
        }
    }

    private void SendAuth()
    {
        _loginStatus.Text = _pendingAuth == "register" ? "Creating account..." : "Signing in...";
        if (_pendingAuth == "register") Client.Register(_nameEdit.Text.Trim(), _passEdit.Text);
        else Client.Login(_nameEdit.Text.Trim(), _passEdit.Text);
    }

    private void OnWelcome(GameClient client)
    {
        if (_pendingAuth != null) SendAuth();
    }

    private void OnProfileUpdated(GameClient client)
    {
        if (!_lobbyPanel.Visible) ShowLobby();
        else RefreshAll();
    }

    private void OnMatchStarted(GameClient client)
    {
        _searching = false;
        MatchBegin?.Invoke(client);
    }

    private void OnMatchEnded(GameClient client)
    {
        _searching = false;
        MatchOver?.Invoke(client);
        ShowResult(client.Result);
        Client.RequestProfile();
    }

    private void OnFailed(string message)
    {
        if (_loginPanel.Visible) _loginStatus.Text = message;
        Toast(message);
        _pendingAuth = null;
    }

    private void OnSocketLost(GameClient client)
    {
        _socketOpen = false;
        _pendingAuth = null;
        Toast("Disconnected from the server");
        ShowLogin();
        _loginStatus.Text = "Connection lost. Sign in again.";
    }

    private void OnLobbyMessage(string type, LobbyEnvelope env)
    {
        if (!env.Ok)
        {
            Toast(string.IsNullOrEmpty(env.Message) ? "Request failed" : env.Message);
            if (type == "queue") _searching = false;
            return;
        }

        switch (type)
        {
            case "queue":
                _searching = env.Message.Contains("Search", StringComparison.OrdinalIgnoreCase);
                if (_queueLine != null) _queueLine.Text = env.Message;
                Toast(env.Message);
                break;
            case "room":
                Toast(env.Message);
                RefreshRoom(env.Message);
                break;
            case "party":
            case "friend":
                Toast(env.Message);
                Client.RequestProfile();
                break;
            case "buy":
            case "openbox":
            case "loadout":
                Toast(env.Message);
                Client.RequestProfile();
                break;
            default:
                if (!string.IsNullOrEmpty(env.Message)) Toast(env.Message);
                break;
        }
    }

    // ------------------------------------------------------------------ refresh

    private void RefreshAll()
    {
        var profile = Client.Profile;
        if (profile == null) return;

        _header.Text = $"{profile.Name}   •   {profile.RankName} ({profile.RankPoints})   •   {profile.Coins} coins   •   {profile.Diamonds} diamonds";
        _statusLine.Text =
            $"Server: {Client.ServerName} v{Client.ServerVersion}  •  {Client.PingMs} ms  •  " +
            $"{profile.Matches} matches / {profile.Wins} wins / {profile.Kills} kills";

        RefreshPlay(profile);
        RefreshCharacters(profile);
        RefreshBundles(profile);
        RefreshStore(profile);
        RefreshCollection(profile);
        RefreshFriends(profile);
        RefreshRoom(null);
    }

    private void RefreshPlay(ProfileDto profile)
    {
        Clear(_playList);

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);

        _modeSelect = new OptionButton { CustomMinimumSize = new Vector2(160, 36) };
        _modeSelect.AddItem("Solo", 0);
        _modeSelect.AddItem("Duo", 1);
        _modeSelect.AddItem("Squad", 2);
        row.AddChild(_modeSelect);

        var queue = new Button { Text = "Start matchmaking", CustomMinimumSize = new Vector2(190, 36) };
        queue.Pressed += () =>
        {
            string mode = _modeSelect.GetItemText(_modeSelect.Selected);
            Client.Queue(mode);
            _searching = true;
            Toast($"Searching for a {mode} match...");
        };
        row.AddChild(queue);

        var cancel = new Button { Text = "Cancel", CustomMinimumSize = new Vector2(110, 36) };
        cancel.Pressed += () =>
        {
            Client.Unqueue();
            _searching = false;
            Toast("Search cancelled");
        };
        row.AddChild(cancel);

        _playList.AddChild(row);

        _queueLine = new Label
        {
            Text = _searching ? "Searching for players..." : "Idle — pick a mode and start matchmaking.",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        _queueLine.AddThemeColorOverride("font_color", new Color(0.75f, 0.85f, 0.95f));
        _playList.AddChild(_queueLine);

        _playList.AddChild(new HSeparator());
        _playList.AddChild(SectionTitle("Rank progress"));
        _playList.AddChild(new ProgressBar
        {
            MinValue = 0,
            MaxValue = 1,
            Value = profile.RankProgress,
            CustomMinimumSize = new Vector2(0, 18),
            ShowPercentage = false,
        });
        _playList.AddChild(Info($"{profile.RankName} — {profile.RankPoints} points. Win matches and place high to climb."));

        _playList.AddChild(new HSeparator());
        _playList.AddChild(SectionTitle("Match history"));

        if (profile.History == null || profile.History.Count == 0)
        {
            _playList.AddChild(Info("No matches played yet."));
        }
        else
        {
            int shown = 0;
            foreach (var entry in profile.History)
            {
                if (shown++ >= 8) break;
                _playList.AddChild(Info($"{entry.Mode}  •  #{entry.Placement}  •  {entry.Kills} kills  •  {entry.Points:+#;-#;0} points"));
            }
        }

        _playList.AddChild(new HSeparator());
        _playList.AddChild(SectionTitle("Chat"));
        var chatRow = new HBoxContainer();
        chatRow.AddThemeConstantOverride("separation", 8);
        var chatEdit = new LineEdit { PlaceholderText = "Say something to the lobby", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        chatRow.AddChild(chatEdit);
        var send = new Button { Text = "Send" };
        send.Pressed += () =>
        {
            if (string.IsNullOrWhiteSpace(chatEdit.Text)) return;
            Client.Chat(chatEdit.Text.Trim());
            chatEdit.Text = "";
        };
        chatEdit.TextSubmitted += text =>
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            Client.Chat(text.Trim());
            chatEdit.Text = "";
        };
        chatRow.AddChild(send);
        _playList.AddChild(chatRow);
    }

    private void RefreshCharacters(ProfileDto profile)
    {
        Clear(_charList);
        _charList.AddChild(SectionTitle("Characters"));

        foreach (var character in Catalog.Characters)
        {
            bool owned = Owns(profile, character.Id);
            bool equipped = profile.Loadout != null && profile.Loadout.Character == character.Id;
            string label = $"{character.Name}  •  {RarityInfo.Label(character.Rarity)}  •  {character.AbilityName}: {character.AbilityDesc}";
            string action = equipped ? "Equipped" : owned ? "Equip" : $"Buy {character.Price} {character.Currency}";

            _charList.AddChild(ItemRow(label, action, RarityInfo.Color(character.Rarity), equipped, () =>
            {
                if (equipped) return;
                if (owned) EquipLoadout(l => l.Character = character.Id);
                else Client.Buy(character.Id);
            }));
        }
    }

    private void RefreshBundles(ProfileDto profile)
    {
        Clear(_bundleList);
        _bundleList.AddChild(SectionTitle("Outfit bundles"));

        foreach (var bundle in Catalog.Bundles)
        {
            bool owned = Owns(profile, bundle.Id);
            bool equipped = profile.Loadout != null && profile.Loadout.Bundle == bundle.Id;
            string label = $"{bundle.Name}  •  {RarityInfo.Label(bundle.Rarity)}";
            string action = equipped ? "Equipped" : owned ? "Equip" : $"Buy {bundle.Price} {bundle.Currency}";

            _bundleList.AddChild(ItemRow(label, action, RarityInfo.Color(bundle.Rarity), equipped, () =>
            {
                if (equipped) return;
                if (owned) EquipLoadout(l => l.Bundle = bundle.Id);
                else Client.Buy(bundle.Id);
            }));
        }
    }

    private void RefreshStore(ProfileDto profile)
    {
        Clear(_storeList);
        _storeList.AddChild(SectionTitle("Store"));

        foreach (var entry in Catalog.StoreEntries())
        {
            bool owned = Owns(profile, entry.Id);
            string label = $"{entry.Name}  •  {entry.Category}  •  {entry.Description}";
            string action = owned ? "Owned" : $"Buy {entry.Price} {entry.Currency}";

            _storeList.AddChild(ItemRow(label, action, entry.Color, owned, () =>
            {
                if (owned) return;
                Client.Buy(entry.Id);
            }));
        }

        _storeList.AddChild(new HSeparator());
        _storeList.AddChild(SectionTitle("Loot crates"));
        _storeList.AddChild(ItemRow("Classic crate  •  random collection item", "Open 200 coins", 0xF0B429FF, false, () => Client.OpenBox("crate_classic")));
    }

    private void RefreshCollection(ProfileDto profile)
    {
        Clear(_collectionList);
        _collectionList.AddChild(SectionTitle("Owned collection"));

        if (profile.Owned == null || profile.Owned.Count == 0)
        {
            _collectionList.AddChild(Info("Nothing collected yet — visit the store."));
            return;
        }

        foreach (var id in profile.Owned)
        {
            _collectionList.AddChild(Info($"•  {id.Replace('_', ' ')}"));
        }
    }

    private void RefreshFriends(ProfileDto profile)
    {
        Clear(_friendList);
        _friendList.AddChild(SectionTitle("Friends"));

        if (profile.Friends == null || profile.Friends.Count == 0)
        {
            _friendList.AddChild(Info("No friends added yet."));
        }
        else
        {
            foreach (var friend in profile.Friends)
            {
                var row = new HBoxContainer();
                row.AddThemeConstantOverride("separation", 8);

                var label = new Label
                {
                    Text = $"{friend.Name}  •  {friend.Status}  •  {friend.RankPoints} pts",
                    SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                };
                label.AddThemeColorOverride("font_color", friend.Online ? new Color(0.55f, 0.9f, 0.6f) : new Color(0.7f, 0.74f, 0.78f));
                row.AddChild(label);

                var invite = new Button { Text = "Invite" };
                invite.Pressed += () => Client.PartyInvite(friend.Name);
                row.AddChild(invite);

                _friendList.AddChild(row);
            }
        }

        var addRow = new HBoxContainer();
        addRow.AddThemeConstantOverride("separation", 8);
        _friendEdit = new LineEdit { PlaceholderText = "Player name", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        addRow.AddChild(_friendEdit);
        var add = new Button { Text = "Add friend" };
        add.Pressed += () =>
        {
            if (string.IsNullOrWhiteSpace(_friendEdit.Text)) return;
            Client.FriendAdd(_friendEdit.Text.Trim());
            _friendEdit.Text = "";
        };
        addRow.AddChild(add);
        _friendList.AddChild(addRow);

        _friendList.AddChild(new HSeparator());
        _friendList.AddChild(SectionTitle("Party"));
        var partyRow = new HBoxContainer();
        partyRow.AddThemeConstantOverride("separation", 8);

        var create = new Button { Text = "Create party" };
        create.Pressed += () => Client.PartyCreate();
        partyRow.AddChild(create);

        var leave = new Button { Text = "Leave party" };
        leave.Pressed += () => Client.PartyLeave();
        partyRow.AddChild(leave);

        _friendList.AddChild(partyRow);
    }

    private void RefreshRoom(string message)
    {
        Clear(_roomList);
        _roomList.AddChild(SectionTitle("Custom room"));
        _roomList.AddChild(Info(message ?? "Create a private room, share the code, then start when everyone is in."));

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);

        var create = new Button { Text = "Create room" };
        create.Pressed += () =>
        {
            string mode = _modeSelect != null ? _modeSelect.GetItemText(_modeSelect.Selected) : "Solo";
            Client.RoomCreate(mode);
        };
        row.AddChild(create);

        _roomEdit = new LineEdit { PlaceholderText = "Room code", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        row.AddChild(_roomEdit);

        var join = new Button { Text = "Join" };
        join.Pressed += () =>
        {
            if (string.IsNullOrWhiteSpace(_roomEdit.Text)) return;
            Client.RoomJoin(_roomEdit.Text.Trim().ToUpperInvariant());
        };
        row.AddChild(join);

        _roomList.AddChild(row);

        var actions = new HBoxContainer();
        actions.AddThemeConstantOverride("separation", 8);

        var start = new Button { Text = "Start room match" };
        start.Pressed += () => Client.RoomStart();
        actions.AddChild(start);

        var leave = new Button { Text = "Leave room" };
        leave.Pressed += () => Client.RoomLeave();
        actions.AddChild(leave);

        _roomList.AddChild(actions);
    }

    // ------------------------------------------------------------------ helpers

    private void EquipLoadout(Action<LoadoutDto> mutate)
    {
        var source = Client.Profile?.Loadout ?? new LoadoutDto();
        var copy = new LoadoutDto
        {
            Character = source.Character,
            Bundle = source.Bundle,
            Pet = source.Pet,
            WeaponSkin = source.WeaponSkin,
            VehicleSkin = source.VehicleSkin,
            Backpack = source.Backpack,
            Parachute = source.Parachute,
            Emote = source.Emote,
        };
        mutate(copy);
        Client.SaveLoadout(copy);
    }

    private static bool Owns(ProfileDto profile, string id) =>
        profile?.Owned != null && profile.Owned.Contains(id);

    private static void Clear(Node parent)
    {
        foreach (var child in parent.GetChildren())
        {
            parent.RemoveChild(child);
            child.QueueFree();
        }
    }

    private static Label SectionTitle(string text)
    {
        var label = new Label { Text = text };
        label.AddThemeFontSizeOverride("font_size", 17);
        label.AddThemeColorOverride("font_color", new Color(1f, 0.82f, 0.35f));
        return label;
    }

    private static Label Info(string text)
    {
        var label = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        label.AddThemeFontSizeOverride("font_size", 13);
        label.AddThemeColorOverride("font_color", new Color(0.76f, 0.82f, 0.88f));
        return label;
    }

    private static Color FromRgba(uint value) => new(
        ((value >> 24) & 0xFF) / 255f,
        ((value >> 16) & 0xFF) / 255f,
        ((value >> 8) & 0xFF) / 255f,
        (value & 0xFF) / 255f);

    private static HBoxContainer ItemRow(string text, string actionText, uint accent, bool disabled, Action onPress)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);

        var stripe = new ColorRect
        {
            Color = FromRgba(accent),
            CustomMinimumSize = new Vector2(4, 0),
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        row.AddChild(stripe);

        var label = new Label
        {
            Text = text,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        label.AddThemeFontSizeOverride("font_size", 13);
        row.AddChild(label);

        var button = new Button { Text = actionText, Disabled = disabled, CustomMinimumSize = new Vector2(160, 34) };
        if (!disabled && onPress != null) button.Pressed += onPress;
        row.AddChild(button);

        return row;
    }

    public void Toast(string message)
    {
        if (string.IsNullOrWhiteSpace(message) || _toastLabel == null) return;
        _toastLabel.Text = message;
        _toastPanel.Visible = true;
        _toastTimer = 3.4f;
    }

    public override void _Process(double delta)
    {
        if (_toastTimer > 0f)
        {
            _toastTimer -= (float)delta;
            if (_toastTimer <= 0f) _toastPanel.Visible = false;
        }

        if (_lobbyPanel.Visible && Client.LoggedIn)
        {
            _statusLine.Text =
                $"Server: {Client.ServerName} v{Client.ServerVersion}  •  {Client.PingMs} ms  •  " +
                (Client.InMatch ? "in match" : "in lobby");
        }
    }

    public void ShowLobbyFromMatch()
    {
        _resultPanel.Visible = false;
        ShowLobby();
    }

    public override void _ExitTree()
    {
        if (Client != null)
        {
            Client.Welcome -= OnWelcome;
            Client.ProfileUpdated -= OnProfileUpdated;
            Client.LobbyMessage -= OnLobbyMessage;
            Client.MatchStarted -= OnMatchStarted;
            Client.MatchEnded -= OnMatchEnded;
            Client.Failed -= OnFailed;
            Client.SocketLost -= OnSocketLost;
            Client.Dispose();
        }
    }
}
