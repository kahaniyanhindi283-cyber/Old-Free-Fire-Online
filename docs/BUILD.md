# Building and shipping

Two artifacts matter: the **dedicated server** (Linux/Windows, headless) and the **game client**
(Android APK + Windows PC executable).

## Prerequisites

| Tool | Version | Needed for |
| --- | --- | --- |
| .NET SDK | 8.0 | server, shared library, tests, Godot C# build |
| Godot | 4.4 **.NET/mono** build | running and exporting the client |
| Export templates | matching 4.4 | any export |
| Android SDK + platform-tools | API 33+ | APK |
| JDK | 17 | APK (C# projects require Gradle builds) |

> Godot's standard (non-.NET) build cannot open this project — the C# build is required.
> Godot 4 does **not** support exporting C# projects to the web, so this game is a native
> Android/PC title and is not hostable as a browser app.

---

## 0. Automated builds (no local Godot needed)

Two ways to produce the packages without opening the editor:

**GitHub Actions** — [`.github/workflows/build.yml`](../.github/workflows/build.yml) runs on every
push to `appjet`/`main`, or manually via *Actions → build → Run workflow*. It uploads three
artifacts:

| Artifact | Contents |
| --- | --- |
| `ffo-server-linux-x64` | published dedicated server (`Server.dll`, framework-dependent) |
| `ffo-client-windows` | `OldFreeFireOnline.exe` + `OldFreeFireOnline.pck` |
| `ffo-client-android` | `OldFreeFireOnline.apk` (arm64-v8a) |

The same workflow runs the integration suite — a real 50-client UDP match — so a red run means the
networking layer broke, not just the packaging. The CI APK is **debug-signed** with a throwaway
keystore: `adb install -r` it directly, and re-sign with your own keystore for store distribution.

**Local one-liner** — with a Godot 4.4 .NET build and matching export templates installed:

```bash
GODOT=/path/to/Godot_v4.4.1-stable_mono_linux.x86_64 ./scripts/export.sh all
./scripts/export.sh windows     # build/windows/OldFreeFireOnline.exe
./scripts/export.sh android     # build/android/OldFreeFireOnline.apk
```

The script compiles the C# scripts, imports assets headlessly and exports with the presets already
committed in `game/export_presets.cfg`.

---

## 1. Server

### Run locally

```bash
dotnet run --project server/Server.csproj
```

### Publish a release build

```bash
dotnet publish server/Server.csproj -c Release -r linux-x64 --self-contained false -o out/server
FFO_DATA_DIR=/var/lib/ffo ./out/server/Server.dll
```

Configuration is read from the environment (`FFO_PORT`, `FFO_DATA_DIR`, capacity overrides — see
`server/ServerConfig.cs`).

### Run it as a service (Linux)

```ini
# /etc/systemd/system/ffo-server.service
[Unit]
Description=Old Free Fire Online dedicated server
After=network.target

[Service]
WorkingDirectory=/opt/ffo
Environment=FFO_PORT=27015
Environment=FFO_DATA_DIR=/var/lib/ffo
ExecStart=/usr/bin/dotnet /opt/ffo/Server.dll
Restart=always
User=ffo

[Install]
WantedBy=multi-user.target
```

```bash
sudo systemctl enable --now ffo-server
sudo ufw allow 27015/udp          # the protocol is UDP, not TCP
```

One server process hosts many concurrent matches; each match is capped at 50 humans.

---

## 2. Windows PC build

1. Open `game/` in the Godot 4.4 .NET editor once so it generates the C# solution and imports assets.
2. **Editor → Manage Export Templates → Download and Install**.
3. `Project → Export…` → the **Windows Desktop** preset already exists (`game/export_presets.cfg`).
4. Export to `build/windows/OldFreeFireOnline.exe`.
5. Ship the `.exe` together with the `.pck` (or enable *Embed PCK* in the preset for a single file).

Tested flow on a machine without Godot:

```bash
dotnet build game/FreeFireOnline.csproj     # verifies the C# scripts compile
```

---

## 3. Android APK

1. Install **JDK 17** and the **Android SDK** (command-line tools are enough), then set
   *Editor Settings → Export → Android → Android SDK Path* and *Java SDK Path*.
2. Install the 4.4 export templates and the Android build template
   (`Project → Install Android Build Template…`). C# projects **must** use a Gradle build.
3. Create a debug keystore (or use `~/.android/debug.keystore`) and fill the *Keystore* fields of the
   **Android** preset for release exports.
4. The preset in `game/export_presets.cfg` targets `arm64-v8a` (all modern phones), enables
   `INTERNET`/`ACCESS_NETWORK_STATE`, immersive fullscreen and landscape orientation.
5. `Project → Export… → Android → Export Project` produces `build/android/OldFreeFireOnline.apk`.

Install and test on a device:

```bash
adb install -r build/android/OldFreeFireOnline.apk
adb logcat | grep -i godot        # runtime logs
```

Low-end tuning already applied in `game/project.godot`: mobile renderer, MSAA off, 1024 px shadow
map, ETC2/ASTC texture import, 20 Hz physics.

---

## 4. Connecting players

The client asks for **host** and **port** on the login screen.

* LAN: use the server machine's LAN IP, e.g. `192.168.1.20:27015`.
* Internet: port-forward **UDP 27015** to the server host, then use its public IP or DNS name.
* The client and server must run the same `GameConstants.ProtocolVersion`; a mismatch is rejected
  during the handshake with a clear error.

## 5. Troubleshooting

| Symptom | Cause |
| --- | --- |
| `Cannot open socket` on login | client socket failure — check host string/port |
| Stuck on “Connecting to server…” | UDP 27015 blocked by firewall/NAT, or server not running |
| `Protocol mismatch` | client and server built from different revisions |
| Login fails for a fresh username | registration requires 3–16 chars, password 6+ chars |
| `players.db` is read-only | `FFO_DATA_DIR` must be writable by the server user |
| Queue does not start | fewer than 2 humans queued, or you are still inside the 60 s fill window |
