# Security

## Reporting a problem

Please report security issues privately through GitHub:
**Security > Report a vulnerability** on this repository (private vulnerability reporting).
Don't open a public issue for them. Include what you found, how to reproduce it and the Matte Studio
version. You'll get an answer as soon as possible; fixes ship as a new release.

Only the latest release is supported.

## What Matte Studio does on your system

### Installs

- **Virtual camera**: registers `UnityCaptureFilter64.dll` (a DirectShow filter from
  [Unity Capture](https://github.com/schellingb/UnityCapture), MIT) with `regsvr32` as a webcam named
  "Matte Studio Camera". This writes COM registration entries and needs administrator rights once.
  The installer does it for you; in the portable zip it's `VirtualCamera\Install.bat`.
  Uninstalling (or `VirtualCamera\Uninstall.bat`) unregisters it.
- The app files, in the install folder you choose (or wherever you unzip the portable version).

### While running

| What | Where |
|---|---|
| Reads video | Only from the webcam you pick in the menu. Frames stay in memory (on the graphics card); the person is cut out on your computer. |
| Sends video | Only to the "Matte Studio Camera" virtual camera, through local shared memory, while an app has it open. |
| Network | Only for the Workshop, and only when you use it: opening the **Community** tab or the Workshop page, installing, publishing, reporting or signing in (see [Workshop](#workshop)). Otherwise none. |
| Starts | Nothing. |
| Writes files | Unity's `Player.log` and your scenes, in `%USERPROFILE%\AppData\LocalLow\YuukoGames\Matte Studio` (`Scenes\` for yours, `Community\` for the ones installed from the Workshop, `Workshop\session.bin` while you're signed in). Exported `.matte` files go where you choose. |
| Settings | Last scene and camera choice, in Unity's PlayerPrefs (`HKEY_CURRENT_USER\Software\YuukoGames\Matte Studio`). |

No ads, no update checks and no analytics code. An account is only needed to publish or report in the Workshop. You can check all of this in the source:
the camera is opened in `Assets/Shared/Scripts/PersonCompositor.cs` and the person is cut out in
`PersonSegmenter.cs`, with a model that ships with the app (`RVM.onnx`).

### Workshop

The Workshop is the gallery of scenes made by other people (`Assets/Community/`). It talks to the Workshop API
(`https://mattestudio-api-production.up.railway.app`, `Assets/Shared/Scripts/MatteStudioApi.cs`) over HTTPS.

- **What is sent.** Browsing and installing send nothing about you: the search text, the page, and the id of the
  scene to download. Publishing sends the scene's `.matte` (scene, thumbnail, title and the description you write)
  and your session. Reporting sends the scene id, your reason and your session. Nothing about your camera or video
  is ever sent.
- **Sign-in with Google** (`GoogleSignIn.cs`): the app opens Google's page in your normal browser (it never sees your
  password) with PKCE and a random `state`, asks only for `openid profile` (your Google account id and name, not
  your email), and receives the answer on `127.0.0.1` on a random port, open only during sign-in. It sends Google's
  ID token once to the API (`POST /auth/google`) and forgets it; no Google tokens are stored. Your name in the
  Workshop is the one from your Google profile.
- **The session** the API gives back lasts one hour. On Windows it's stored encrypted for your Windows user
  (DPAPI) in `Workshop\session.bin`; on other systems it's kept in memory only. Tokens are never written to the log.
  **Sign out** deletes it; **Delete account** deletes your Workshop account (`DELETE /me`): scenes waiting for review
  are deleted and published ones stay without your name.
- **Signed downloads.** Every published scene is signed by the Workshop (Ed25519, RFC 8032, over its manifest, which
  holds the SHA-256 of the scene and thumbnail), and the list of published and withdrawn scenes (`GET /index`) is
  signed too. The app checks both with the public keys built into it (`Assets/Community/Scripts/WorkshopKeys.cs`,
  verification code in `Ed25519.cs`) and installs a download only if its size and hash are the ones in the signed
  list. A signed `.matte` whose signature doesn't check out is rejected, whether it comes from the Workshop or from
  a file. When the list says a scene was withdrawn, the app deletes its copy.
- Installed scenes are data, not code: the same strict loader as for any `.matte` (only pieces, animations and
  settings the app already has).

### The Unity engine

Unity Analytics, Cloud Diagnostics (crash reporting) and Performance Reporting are disabled in
`ProjectSettings/UnityConnectSettings.asset`, and the "hardware statistics" option
(`submitAnalytics` in `ProjectSettings/ProjectSettings.asset`) is off. With a Unity Personal license
that last option may not be honoured, so the engine may still send Unity anonymous hardware
statistics (no video, no personal files). If that matters to you, block the app in your firewall:
it doesn't need the network.

## Release integrity

Releases are built by GitHub Actions from tagged commits
([`.github/workflows/release.yml`](.github/workflows/release.yml)), never on a personal PC. Each release
lists SHA-256 hashes in its notes and in `SHA256SUMS.txt`; see
[Verify your download](README.md#verify-your-download). Deploy credentials are GitHub encrypted
secrets, never stored in the repository ([`.github/SECRETS.md`](.github/SECRETS.md)).
