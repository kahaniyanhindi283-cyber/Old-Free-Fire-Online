# Publishing Island Royale to Google Play

Everything the repository can do is automated. This page covers what is already wired up,
what only you can do (Play Console account, keys, screenshots), and the exact answers for the
Console forms.

> **Read this first — naming.** Google Play rejects or removes listings that use another
> publisher's trademark. *Free Fire* is a Garena trademark, so the app is branded
> **Island Royale** (`com.islandroyale.lastdrop`). Keep that name in the listing title,
> screenshots, feature graphic and description. The repository folder name is historical
> only and never appears in the store.

---

## 1. What is already in the repository

| Piece | Path | Notes |
| --- | --- | --- |
| Play release preset | `game/export_presets.cfg` → `[preset.2]` `Android (Play)` | App Bundle, minSdk 24, targetSdk 35, arm64-v8a + armeabi-v7a |
| Signing injection | `scripts/play/prepare_preset.mjs` | Writes keystore path/alias/versionCode at build time; passwords go to `game/.godot/export_credentials.cfg` (git-ignored) |
| Upload-key helper | `scripts/play/make-upload-key.sh` | Creates the upload key, its base64 and the exact `gh secret set` commands (§2) |
| CI pipeline | `.github/workflows/build.yml` → job `play` | Builds + verifies `IslandRoyale.aab`, uploads it as artifact `ffo-play-aab`, and pushes to Play when a service account is configured |
| Store icon 512×512 | `play/assets/icon-512.png` | Generated from project art |
| Feature graphic 1024×500 | `play/assets/feature-graphic-1024x500.png` | Generated from project art |
| Fastlane image layout | `fastlane/metadata/android/en-US/images/` | `icon.png` + `featureGraphic.png` (byte-identical copies of the two files above) so `fastlane supply` uploads the graphics; add 2–8 screenshots to `images/phoneScreenshots/` |
| Launcher / adaptive icons | `game/play/icon-*.png` | Generated, wired into the preset |
| Listing text | `fastlane/metadata/android/en-US/*.txt` | title, short description, full description |
| Release notes | `play/changelog.txt` | Paste into “What’s new” |
| Privacy policy URL | https://osimzckxuz.dev.ap-jt.com/privacy | Deployed from `web/`; landing page at `/` |

Regenerate the images after changing the art:

```bash
./scripts/make-store-assets.sh
```

## 2. What only you can do

1. **Play Console account** — $25 one-time, identity verification. A **new personal developer
   account** must run a closed test with **at least 12 testers for 14 days** before it can apply
   for production; start that clock as soon as the first AAB is uploaded.
2. **Upload key** — generated once, kept out of the repository. One command:

   ```bash
   ./scripts/play/make-upload-key.sh                 # writes ~/island-royale-upload-key
   ./scripts/play/make-upload-key.sh /safe/location  # or an explicit directory
   ```

   It creates a 2048-bit RSA keypair valid for 10000 days, writes `upload-keystore.jks`
   plus `keystore.b64`, re-opens the keystore with `keytool -list` to prove the alias works,
   and prints the `gh secret set` commands for §3. It generates a strong store password if
   you do not supply `ANDROID_KEYSTORE_PASSWORD`, refuses to overwrite an existing keystore
   (an upload key cannot be regenerated for a live listing) and refuses to write inside the
   git working tree.

   Manual equivalent, if you prefer typing it yourself:

   ```bash
   keytool -genkeypair -v -keystore upload-keystore.jks -alias upload \
     -keyalg RSA -keysize 2048 -validity 10000 -storetype PKCS12 \
     -dname "CN=Island Royale, O=Your Name, C=Your Country"
   base64 -w0 upload-keystore.jks > keystore.b64
   ```

   Enrol in **Play App Signing** on the first upload (Google then holds the app-signing key and
   this file becomes the upload key). Back the file up: losing it means a support ticket to rotate.

3. **Screenshots** — 2 to 8 phone screenshots (min 1080 px on the short side, 16:9 or 9:16).
   These must come from the running game on a device or emulator; this sandbox has no Godot
   runtime, so they cannot be produced here. Capture: lobby, character collection, parachute drop,
   combat with the zone wall, final circle, results screen.

## 3. Repository secrets (Settings → Secrets and variables → Actions)

| Secret | Required | Value |
| --- | --- | --- |
| `ANDROID_KEYSTORE_BASE64` | yes | contents of `keystore.b64` |
| `ANDROID_KEYSTORE_PASSWORD` | yes | store password |
| `ANDROID_KEY_ALIAS` | yes | `upload` |
| `ANDROID_KEY_PASSWORD` | optional | key password, defaults to the store password |
| `GOOGLE_PLAY_SERVICE_ACCOUNT_JSON` | optional | service-account JSON from Play Console → Setup → API access, with release permission |

Without the first four, the `play` job **fails loudly** instead of producing an unsigned bundle.
Without the service account it still builds and verifies the AAB and uploads it as an artifact —
you then upload it by hand (fine for the first release, and required anyway to trigger the
Play App Signing prompt).

## 4. Build the AAB

CI (recommended, matches what Play receives):

```bash
gh workflow run build --ref appjet          # or push to appjet
gh run watch
gh run download -n ffo-play-aab            # IslandRoyale.aab + mapping.txt
```

Locally, with a Godot 4.4 .NET build, the Android SDK, JDK 17 and the .NET Android workload:

```bash
export ANDROID_KEYSTORE_PATH=$PWD/upload-keystore.jks
export ANDROID_KEY_ALIAS=upload
export ANDROID_KEYSTORE_PASSWORD=...        # your keystore password
export PLAY_VERSION_CODE=1
export PLAY_VERSION_NAME=1.0.0
./scripts/export.sh play
```

Either path runs `prepare_preset.mjs`, exports `build/play/IslandRoyale.aab`, then verifies it
with `bundletool` (package id, targetSdk, `base/lib/arm64-v8a`). A bundle that fails verification
never reaches the upload step.

## 5. Upload

* **First release (manual):** Play Console → *Testing → Internal testing* → *Create new release* →
  upload `IslandRoyale.aab` → accept Play App Signing → add the 12+ testers → *Start rollout*.
* **After that (automated):** with `GOOGLE_PLAY_SERVICE_ACCOUNT_JSON` set, every push to `appjet`
  that passes verification uploads to the **internal** track. Promote to closed/production in the
  Console once the testers report in. The workflow never promotes on its own.

## 6. Store listing fields

| Field | Value |
| --- | --- |
| App name | Island Royale |
| Short description | `fastlane/metadata/android/en-US/short_description.txt` |
| Full description | `fastlane/metadata/android/en-US/full_description.txt` |
| App icon | `play/assets/icon-512.png` |
| Feature graphic | `play/assets/feature-graphic-1024x500.png` |
| Category | Games → Action (or Adventure) |
| Tags | Battle royale, Multiplayer, Shooter |
| Contact email | a98567004@gmail.com — see §9 |
| Privacy policy | https://osimzckxuz.dev.ap-jt.com/privacy |
| Ads | **No** — no ad SDK is linked |
| In-app purchases | **No** — currency is earned in game only |

## 7. Data safety form — exact answers

These match the code: accounts store a username and a PBKDF2-SHA256 hash, plus profile,
inventory, rank, match history and the IP used to route UDP traffic.

| Question | Answer |
| --- | --- |
| Does your app collect or share user data? | **Yes** (collected, not shared) |
| Personal info → User IDs | Collected. Purpose: account management. Optional? **No** (required to play). Deletable: **Yes** |
| App activity → Other in-game actions | Collected (match history, rank). Purpose: app functionality. Deletable: **Yes** |
| Location, Contacts, Photos, Files, Messages, Health, Financial info, Web browsing | **Not collected** |
| Device or other IDs / advertising ID | **Not collected** — no ad or analytics SDK is linked |
| Is data encrypted in transit? | **No** — see the limitation in §10. The game protocol is custom UDP without TLS |
| Can users request data deletion? | **Yes** — in-app/email route documented in the privacy policy |
| Data shared with third parties | **None** |
| Is all data processed ephemerally? | **No** — accounts and match history persist |

## 8. Content rating questionnaire

Expect **Teen / PEGI 12** territory: the game contains *violence* (shooting other players) but
no blood, gore, language, drugs, gambling or sexual content. Answer:

* Violence → *Violent references / mild cartoon or fantasy violence against humanoid characters*:
  **Yes**; realistic gore: **No**.
* Users can interact online: **Yes** (this adds the “Users Interact” label and requires the
  child-safety declarations).
* Shares location: **No**. Digital purchases: **No**. Ads: **No**.

Also required on the *App content* page: **Target audience** 13+ (not designed for children),
**News app**: No, **COVID/health**: No, **Data safety**: as §7.

## 9. Privacy policy and contact email

The policy is live at https://osimzckxuz.dev.ap-jt.com/privacy and is served from `web/`.
The contact address is **a98567004@gmail.com**, set as the default in `web/server.js` and
overridable with the `CONTACT_EMAIL` environment variable. Enter the same address in the Play
Console listing so deletion requests reach a human. If that mailbox ever stops being monitored,
change it in both places — Play checks that the listing email and the policy contact work.

The AppJet host name is a shared dev domain (Free plan has no custom domains). That is fine for
Play — it only requires a publicly reachable policy URL — but move it to your own domain before
launch if you want a stable address.

## 10. Known limitations before a public launch

1. **Account traffic is not TLS-encrypted.** `Login`/`Register` send the password inside a custom
   UDP packet (`game/scripts/Net.cs` → `LobbyRequest.Password`), and the server hashes it on
   arrival. It is never stored in plaintext, but it crosses the network unencrypted. Fix before a
   wide launch: either wrap the lobby channel in DTLS/TLS, or switch to a challenge-response
   handshake (server returns a per-account salt, client sends the PBKDF2 proof instead of the
   password). The data-safety answer in §7 is the honest one until that changes.
2. **No screenshots yet** — they need a real device/emulator run of the game.
3. **The match server must be reachable** — the client needs a host with UDP 27015 open
   (`docs/BUILD.md` §1). A store listing whose server is unreachable fails review under
   “app doesn’t work”.
4. **targetSdk 35.** Play currently requires new submissions to target a recent API level; if the
   Console rejects the bundle, raise `package/target_sdk` in the preset (Godot 4.4 caps at 35 —
   API 36 needs a newer Godot).

## 11. Version bumps

`versionCode` must increase with every upload; it is permanent once used.

* CI: `PLAY_VERSION_CODE` uses the repository variable of the same name when set, otherwise
  `github.run_number` — so successive builds always increase. `PLAY_VERSION_NAME` behaves the
  same way and defaults to `1.0.<run_number>`.
* Local: export `PLAY_VERSION_CODE` yourself before `./scripts/export.sh play`.

`PLAY_VERSION_NAME` (for example `1.0.1`) is the user-visible version.

## 12. Common rejection reasons

* **Trademark / impersonation** — any “Free Fire” reference in the listing or screenshots.
* **Broken core functionality** — server unreachable, login fails, match never starts.
* **Data safety mismatch** — declaring encryption when traffic is plain UDP, or omitting the
  user-ID collection.
* **Unmonitored contact email** — the policy and the listing must show a mailbox you actually read
  (currently a98567004@gmail.com).
* **Permissions** — the app requests internet only; adding anything else needs justification.
