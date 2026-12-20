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
