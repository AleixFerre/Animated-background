# Release secrets

`.github/workflows/release.yml` builds and publishes Vivistage. It needs a few secrets. This file
lists their names and how to get them. It never contains a value, and no value goes in the repo.

## How GitHub protects them

- GitHub stores secrets encrypted. After you save one, nobody can read it back, you included.
  You can only replace or delete it.
- The workflow only receives them as environment variables. GitHub masks them in the logs (they
  show as `***`). The workflow never prints them or writes them to a file or to the release notes.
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
| `UNITY_LICENSE` | Building the player with Unity (job `player`) | The full contents of your Unity license file. Activate Unity on your PC with Unity Hub (sign in, then Preferences → Licenses). On Windows the file is `C:\ProgramData\Unity\Unity_lic.ulf`. Paste the whole file, XML included. See the GameCI activation guide: https://game.ci/docs/github/activation |
| `UNITY_EMAIL` | Same job | The email of your Unity account. |
| `UNITY_PASSWORD` | Same job | The password of your Unity account. |
| `BUTLER_API_KEY` | Pushing the build to itch.io (job `itch`) | https://itch.io/user/settings/api-keys → **Generate new API key**. Don't reuse the key from `butler login` on your PC: generate one for CI so you can revoke it on its own. |
| `VT_API_KEY` | Optional VirusTotal scan of the release files (job `release`) | Create a free account on https://www.virustotal.com, then open your profile → **API key**. Without this secret the scan is skipped and the release still goes out. The free key has rate limits, and scans are public. |

## How releases work

Every push or merge to `main` makes a release, unless it only changes docs (`*.md`, `docs/`).
The commit message (for a merge, the merge commit) or the merged branch name chooses which kind:

| Keyword | Where | Effect |
|---|---|---|
| *(none)* | | **Beta**: `X.Y.Z-beta.N`, GitHub prerelease, itch.io channel `windows-beta` |
| `[release]` | commit message | **Stable**: `X.Y.Z`, normal GitHub Release, itch.io channel `windows` |
| `release/...` | branch name, e.g. `release/new-scenes` | **Stable** |
| `[minor]` | commit message, or branch like `feature/minor-...` | Bump the minor version (1.2.3 → 1.3.0) |
| `[major]` | commit message, or branch like `release/major-...` | Bump the major version (1.2.3 → 2.0.0) |
| `[skip release]`, `[no release]`, `[skip ci]` | commit message | No release |

- Without `[minor]` or `[major]` the patch number goes up (1.2.3 → 1.2.4).
- X.Y.Z is the next version after the latest stable tag. The first release is 1.0.0.
- Betas of the same version count up: `1.2.4-beta.1`, `1.2.4-beta.2`, … until `1.2.4` ships.
- The workflow creates the tag (`v1.2.4-beta.2`, `v1.2.4`) together with the GitHub Release.
- The version is the same everywhere: installer, file names
  (`Vivistage-1.2.4-beta.2-setup.exe`, `Vivistage-1.2.4-beta.2-portable.zip`), release title and
  butler's `--userversion`. For a beta, Windows shows the installed version as 1.2.4.
- Only one release runs at a time, so two quick pushes can't take the same version number.

Examples:

```sh
git commit -m "Fix the menu"                      # 1.2.4-beta.1
git commit -m "New underwater scene [minor]"      # 1.3.0-beta.1
git commit -m "Version 1.3 [release]"             # 1.3.0
git commit -m "Typo in a comment [skip release]"  # nothing
```

**itch.io:** stable builds go to `aleixferre/vivistage:windows` and betas to
`aleixferre/vivistage:windows-beta`. The beta channel shows up as a second upload on the game page
after the first beta push. To keep it out of sight, edit the game on itch.io, go to Uploads and
hide that upload in its options. Butler keeps updating it either way.

**Cost:** builds run on GitHub-hosted runners. In a public repo they don't use your Actions minutes;
in a private repo they do, and a Unity build takes a while. Add `[skip release]` to commits that
don't need a build.

## Make a release by hand

Pushing a tag also releases exactly that version (`-beta.N` makes it a prerelease):

```sh
git tag v1.0.1 && git push origin v1.0.1
```

Every release then:

1. compiles the virtual camera DLL from `Tools/VirtualCamera/Source` and builds the Unity player;
2. packages the installer, the portable zip and `SHA256SUMS.txt`;
3. optionally scans the files with VirusTotal;
4. publishes a GitHub Release with the files, their SHA-256 in the notes, how to check them and
   the scan links;
5. pushes the portable build to itch.io (skipped with a notice if `BUTLER_API_KEY` is missing).

A manual run (**Actions → Release → Run workflow**) only does steps 1 and 2. The files show up as
artifacts of that run, and nothing is published.
