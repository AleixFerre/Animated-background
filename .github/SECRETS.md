# Release secrets

`.github/workflows/release.yml` builds and publishes Vivistage. It needs a few secrets. This file
lists their names and how to get them. It never contains a value, and no value goes in the repo.

## How GitHub protects them

- GitHub stores secrets encrypted. After you save one, nobody can read it back, you included.
  You can only replace or delete it.
- The workflow only receives them as environment variables. GitHub masks them in the logs (they
  show as `***`). The workflow never prints them or writes them to a file or to the release notes.
- The workflow runs only for `v*` tag pushes and manual runs, which both need write access to the
  repo. Pull requests, including pull requests from forks, never run it and never see the secrets.
- The secrets belong to the `release` environment. Only the jobs that need them (`player`,
  `release` and `itch`) use that environment.

## Set up the `release` environment (once)

1. On GitHub, go to the repo's **Settings → Environments → New environment** and name it `release`.
2. Optional: tick **Required reviewers** and add yourself. Then every release waits for your
   approval before it builds and publishes. It is off by default, so a tag push runs to the end
   with no manual step.
3. Optional: under **Deployment branches and tags**, allow only tags matching `v*`.
4. Under **Environment secrets**, add the secrets below with **Add environment secret**.

## The secrets

| Name | Needed for | How to get it |
|---|---|---|
| `UNITY_LICENSE` | Building the player with Unity (job `player`) | The full contents of your Unity license file. Activate Unity on your PC with Unity Hub (sign in, then Preferences → Licenses). On Windows the file is `C:\ProgramData\Unity\Unity_lic.ulf`. Paste the whole file, XML included. See the GameCI activation guide: https://game.ci/docs/github/activation |
| `UNITY_EMAIL` | Same job | The email of your Unity account. |
| `UNITY_PASSWORD` | Same job | The password of your Unity account. |
| `BUTLER_API_KEY` | Pushing the build to itch.io (job `itch`) | https://itch.io/user/settings/api-keys → **Generate new API key**. Don't reuse the key from `butler login` on your PC: generate one for CI so you can revoke it on its own. |
| `VT_API_KEY` | Optional VirusTotal scan of the release files (job `release`) | Create a free account on https://www.virustotal.com, then open your profile → **API key**. Without this secret the scan is skipped and the release still goes out. The free key has rate limits, and scans are public. |

## Make a release

```sh
git tag v1.0.1 && git push origin v1.0.1
```

The version comes from the tag (`v1.0.1` → `1.0.1`). It sets the installer version, the file names
(`Vivistage-1.0.1-setup.exe`, `Vivistage-1.0.1-portable.zip`) and butler's `--userversion`.
The workflow then:

1. compiles the virtual camera DLL from `Tools/VirtualCamera/Source` and builds the Unity player;
2. packages the installer, the portable zip and `SHA256SUMS.txt`;
3. optionally scans the files with VirusTotal;
4. publishes a GitHub Release with the files, their SHA-256 in the notes, how to check them and
   the scan links;
5. pushes the portable build to itch.io (`aleixferre/vivistage:windows`).

A manual run (**Actions → Release → Run workflow**) only does steps 1 and 2. The files show up as
artifacts of that run, and nothing is published.
