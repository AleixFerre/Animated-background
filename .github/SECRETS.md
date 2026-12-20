# Release secrets

`.github/workflows/release.yml` builds and publishes Matte Studio. It needs a few secrets. This file
lists their names and how to get them. It never contains a value, and no value goes in the repo.

## How GitHub protects them

- GitHub stores secrets encrypted. After you save one, nobody can read it back, you included.
  You can only replace or delete it.
- The workflow only receives them as environment variables. GitHub masks them in the logs (they
  show as `***`). The workflow never prints them or writes them to a file or to the release notes,
  except the Workshop's Google OAuth client: the `player` job writes it into the build on purpose (see below).
- The workflow runs only for pushes to `main`, `v*` tag pushes and manual runs, which all need
  write access to the repo. Pull requests, including pull requests from forks, never run it and
  never see the secrets.
- The secrets belong to the `release` environment. Only the jobs that need them use it: `plan`
  (it only checks that they exist), `player`, `release` and `itch`.
- Until the Unity secrets are added, every run ends as a no-op with a notice, not as a failure.

## Set up the `release` environment (once)

1. On GitHub, go to the repo's **Settings → Environments → New environment** and name it `release`.
2. Optional: tick **Required reviewers** and add yourself. Then every run waits for your
   approval before it builds and publishes. It is off by default, so a push runs to the end with
   no manual step.
3. Optional: under **Deployment branches and tags**, allow only the `main` branch and tags
   matching `v*`. Don't leave either one out, or those releases can't use the secrets.
4. Under **Environment secrets**, add the secrets below with **Add environment secret**.

## The secrets

| Name | Needed for | How to get it |
|---|---|---|
| `UNITY_EMAIL` | Building the player with Unity (job `player`). GameCI activates a Personal seat with it on the runner | The email of your Unity account. |
| `UNITY_PASSWORD` | Same job | The password of your Unity account. |
| `BUTLER_API_KEY` | Pushing the build to itch.io (job `itch`) | https://itch.io/user/settings/api-keys → **Generate new API key**. Don't reuse the key from `butler login` on your PC: generate one for CI so you can revoke it on its own. |
| `VT_API_KEY` | Optional VirusTotal scan of the release files (job `release`) | Create a free account on https://www.virustotal.com, then open your profile → **API key**. Without this secret the scan is skipped and the release still goes out. The free key has rate limits, and scans are public. |
| `WORKSHOP_GOOGLE_CLIENT_ID` | Workshop sign-in with Google in the built app (job `player`) | Google Cloud Console → APIs & Services → Credentials → the OAuth client of type **Desktop app**. The client id ends in `.apps.googleusercontent.com`. The same id goes in the API's `GOOGLE_CLIENT_IDS` on Railway. |
| `WORKSHOP_GOOGLE_CLIENT_SECRET` | Same job | The client secret of that same Desktop app client. Google treats a desktop app's secret as not confidential, because it ships inside the executable. It is still kept out of the repo: the `player` job writes both values to `Assets/Community/Resources/WorkshopOAuth.json` (gitignored) just before the build. Without these two secrets the build still goes out, with the Workshop gallery but no sign-in. |

## How releases work

Every push or merge to `main` makes a release, unless it only changes docs (`*.md`, `docs/`).
The commit message (for a merge, the merge commit) or the merged branch name chooses which kind:

| Keyword | Where | Effect |
|---|---|---|
| *(none)* | | **Beta**: `X.Y.Z-beta.N`, GitHub prerelease, itch.io channels `windows-beta`, `linux-beta` |
| `[release]` | commit message | **Stable**: `X.Y.Z`, normal GitHub Release, itch.io channel `windows` (Linux stays on `linux-beta`) |
| `release/...` | branch name, e.g. `release/new-scenes` | **Stable** |
| `[minor]` | commit message, or branch like `feature/minor-...` | Bump the minor version (1.2.3 → 1.3.0) |
| `[major]` | commit message, or branch like `release/major-...` | Bump the major version (1.2.3 → 2.0.0) |
| `[skip release]`, `[no release]`, `[skip ci]` | commit message | No release |

- Without `[minor]` or `[major]` the patch number goes up (1.2.3 → 1.2.4).
- X.Y.Z is the next version after the latest stable tag. The first release is 1.0.0.
- Betas of the same version count up: `1.2.4-beta.1`, `1.2.4-beta.2`, … until `1.2.4` ships.
- The workflow creates the tag (`v1.2.4-beta.2`, `v1.2.4`) together with the GitHub Release.
- The version is the same everywhere: installer, file names
  (`MatteStudio-1.2.4-beta.2-setup.exe`, `-portable.zip`; Linux: `MatteStudio-<version>-linux.tar.gz`), release title and
  butler's `--userversion`. For a beta, Windows shows the installed version as 1.2.4.
- Only one release runs at a time, so two quick pushes can't take the same version number.

Examples:

```sh
git commit -m "Fix the menu"                      # 1.2.4-beta.1
git commit -m "New underwater scene [minor]"      # 1.3.0-beta.1
git commit -m "Version 1.3 [release]"             # 1.3.0
git commit -m "Typo in a comment [skip release]"  # nothing
```

**itch.io:** stable builds go to `aleixferre/matte-studio:windows` and betas to `:windows-beta`.
Linux always goes to `:linux-beta` (beta until it is tested on real hardware). Each channel shows up
as an upload on the game page after its first push; itch.io detects the platform from the channel
name. To keep beta uploads out of sight, edit the game on itch.io, go to Uploads and hide them in
their options. Butler keeps updating them either way.

**Cost:** builds run on GitHub-hosted runners. In a public repo they don't use your Actions minutes;
in a private repo they do, and a Unity build takes a while. Add `[skip release]` to commits that
don't need a build.

## Make a release by hand

Pushing a tag also releases exactly that version (`-beta.N` makes it a prerelease):

```sh
git tag v1.0.1 && git push origin v1.0.1
```

Every release then:

1. compiles the virtual camera DLL from `Tools/VirtualCamera/Source` and builds the Unity players
   for Windows and Linux (macOS is ready in the workflow but off until there is an Apple Developer ID);
2. packages the Windows installer and portable zip and the Linux tar.gz, plus one `SHA256SUMS.txt`
   for all of them;
3. optionally scans the files with VirusTotal;
4. publishes a GitHub Release with the files, their SHA-256 in the notes, how to check them and
   the scan links;
5. pushes each platform's build to itch.io (skipped with a notice if `BUTLER_API_KEY` is missing).

A manual run (**Actions → Release → Run workflow**) only does steps 1 and 2. The files show up as
artifacts of that run, and nothing is published.
