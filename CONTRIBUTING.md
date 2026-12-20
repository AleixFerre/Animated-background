# Contributing

Thanks for helping! Issues and pull requests are welcome.

- **Bugs and ideas**: open an issue. Say your Windows version, GPU and NVIDIA Broadcast version.
  Never attach images or video of a real person, only the built-in "Test person".
- **Security issues**: don't open an issue, see [SECURITY.md](SECURITY.md).
- **Pull requests**: keep them small and focused, one change per PR.

## Setup

Unity 6000.7.0f1 and Git LFS; see [Building from source](README.md#building-from-source).
In the Editor, Play starts with the test person, so you don't need a camera.

## Rules

- **Assets**: only CC0, CC-BY, SIL OFL or MIT assets that may be redistributed in a repository.
  Add each one to [CREDITS.md](CREDITS.md) (author, source link, license) in the same PR.
- **Fonts**: only fonts whose license allows putting the font file in a public repository.
- **Privacy**: no new network calls besides NVIDIA Broadcast on `127.0.0.1`, no analytics,
  and update [SECURITY.md](SECURITY.md) if the app starts touching anything new on the system.
- Before you commit, the Unity console should show no errors or warnings, and `git status`
  should only list files you meant to change.

By contributing you agree your code is released under the [MIT License](LICENSE).

## Releases & versioning

Every merge to `main` is released automatically by
[`.github/workflows/release.yml`](.github/workflows/release.yml).

| In the commit message or branch | Result |
|---|---|
| nothing | **Beta**: pre-release, itch.io channel `windows-beta` |
| `[release]`, or a branch starting with `release/` | **Stable**: itch.io channel `windows` |
| `[minor]` / `[major]` | Bump size (default: patch) |
| `[skip release]` | No release |

Which to use:

- **Beta**: anything not yet tested with a real camera in a real call.
- **Stable**: promotes an already-tested beta, with no new code. First check: tested in a call,
  Unity console clean, release notes say what changed.
- **Patch**: fixes and small tweaks users barely notice.
- **Minor**: something new and visible that breaks nothing, e.g. a new scene or menu option.
- **Major**: users must set something up again, e.g. the virtual camera is renamed, new
  requirements, settings reset, a scene removed, or a big redesign.

Release secrets setup: [`.github/SECRETS.md`](.github/SECRETS.md).
