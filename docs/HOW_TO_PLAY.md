# How to play Island Royale

Island Royale is a **Godot 4.4 (C#/.NET)** game. It runs on **Windows** and **Android**.
There is no browser build: Godot 4.4 does not support HTML5 export for C# projects, and the
deployed website (`web/`) is only the store/legal page, not the game.

Two ways to play: use the prebuilt CI artifacts (nothing to install), or run from source.

---

## Option A — prebuilt artifacts (fastest, nothing to install)

1. Open **Actions → Build → Run workflow**, pick the `appjet` branch, run it.
2. When it is green, download the artifacts you need:
   * `ffo-server-linux-x64` — the dedicated server
   * `ffo-client-windows` — the Windows client
   * `ffo-client-android` — a test APK for Android
3. Start the server **first**:

   ```bash
   cd ffo-server-linux-x64
   ./FreeFireOnline.Server
   ```

   ```
   Listening on UDP 0.0.0.0:27015
   Accounts database: .../data/players.db
   Match capacity: 50 humans (no bots)
   ```

4. Launch the client: `FreeFireOnline.exe`, or install the Android APK (allow
   "install unknown apps" for your file manager).
5. In the lobby, leave **Server host** at `127.0.0.1` if the server runs on the same PC,
   then press **Play**.

## Option B — from source

```bash
dotnet run --project server/Server.csproj      # dedicated server
dotnet run --project tests/Tests.csproj        # 89 protocol/gameplay checks
```

Then open the project in **Godot 4.4.1 mono** (with the 4.4.1 mono export templates
installed) and press Play, or export with `./scripts/export.sh`.

---

## Settings that matter

| Setting | Default | Notes |
|---|---|---|
| Protocol | UDP | custom binary protocol, not HTTP |
| Port | `27015` | server: `FFO_PORT`; client: lobby port field |
| Server host | `127.0.0.1` | lobby field — set to the server's reachable IP |
| Accounts DB | `data/players.db` | change the folder with `FFO_DATA_DIR` |
| Match capacity | 50 humans | no bots, by design |

## A match will not start alone

The server refuses to fill a match with bots, so a normal queue needs enough **real**
players. To play with one or two friends right now, open a **Custom Room** instead of
matchmaking — that is the intended way to test small groups.

## Playing over the internet

1. Run the server on a machine with a public IP (any small VPS works).
2. Allow **UDP 27015** through its firewall.
3. On every device, put that public IP in the lobby **Server host** field.

`127.0.0.1` only ever works when the client and server share a machine.

## Troubleshooting

* **Stuck on "Connecting"** — the host field is not reachable, or UDP 27015 is blocked.
* **Server says a port is in use** — start it with `FFO_PORT=27016 ./FreeFireOnline.Server`
  and type `27016` in the lobby.
* **Client and server disagree** — they must be built from the same commit; the protocol
  version is checked at handshake.

## Store build vs test build

The Android APK from CI is a debug-signed client for testing. The Play Store upload uses a
separate signed bundle (`ffo-play-aab`); see [`PLAY_STORE.md`](PLAY_STORE.md).

## Getting the APK as a direct download

Every push to `appjet`/`main` builds the APK and stores it as the **`ffo-client-android`**
workflow artifact (Actions → *build* → latest run → Artifacts). That download is a `.zip`.

For a plain `.apk` link you can tap on a phone, push a version tag — the `release` job then
publishes the APK as a GitHub Release asset:

```bash
git tag v1.0.0
git push origin v1.0.0
```

When the run finishes, open **Releases** on the repository: `IslandRoyale-v1.0.0.apk` is
attached there (plus a `.zip` of the same file) and the link is permanent.

The APK is arm64-v8a and debug-signed, so it installs on real phones after allowing
"install unknown apps". It is **not** the Play Store upload — that is the signed `.aab`.
