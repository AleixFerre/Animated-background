# Contributing

Thanks for helping! Issues and pull requests are welcome.

- **Bugs and ideas**: open an issue. Say your operating system, GPU and webcam.
  Never attach images or video of a real person, only the built-in "Test person".
- **Security issues**: don't open an issue, see [SECURITY.md](SECURITY.md).
- **Pull requests**: keep them small and focused, one change per PR.

## Setup

Unity 6000.7.0f1 and Git LFS; see [Building from source](README.md#building-from-source).
In the Editor, Play starts with the test person, so you don't need a camera.

## Rules

- **Assets**: only CC0, CC-BY, SIL OFL, MIT or Apache 2.0 assets (models included) that may be
  redistributed in a repository.
  Add each one to [CREDITS.md](CREDITS.md) (author, source link, license) in the same PR.
- **Fonts**: only fonts whose license allows putting the font file in a public repository.
- **Privacy**: no network calls (the person is cut out on the user's computer), no analytics,
  and update [SECURITY.md](SECURITY.md) if the app starts touching anything new on the system.
- Before you commit, the Unity console should show no errors or warnings, and `git status`
  should only list files you meant to change.

## Translations

The interface texts live in the **UI** string table of Unity's Localization package
(`Assets/Localization`), one column per language: English (`en`, the source), Spanish (`es`),
Portuguese - Brazil (`pt-BR`) and Simplified Chinese (`zh-Hans`). Code reads them by key through
`UiText` (`Assets/Shared/Scripts/UiText.cs`); there is no hard-coded English in the UI.

- **Edit a translation**: Window > Asset Management > Localization Tables, pick the **UI** table and
  change the cell. Each key has a comment saying where the text appears. Keep `{0}` (filled in by the
  code, e.g. a camera name). You can also export the table to CSV or XLIFF from that window, edit it
  outside Unity and import it back.
- **Add a text**: add a key (lowercase, dotted, e.g. `camera.ready`) with all four languages, then
  use `UiText.Get("camera.ready")` in the code. Scene names use the key `scene.<scene file name>`.
- **Add a language**: Edit > Project Settings > Localization > Locale Generator, add the locale,
  give it a column in the **UI** table and fill every key, including `language.name` (the language's
  name in that language, shown in the menu's language selector). Map the system language to it in
  `MatteStudioLocaleSelector.cs`. If its script isn't covered by Inter (Latin, Greek, Cyrillic), add an
  OFL font for it as a fallback of Inter (font import settings > Fallback Font References).
- **Don't translate**: the name Matte Studio, the virtual camera name "Matte Studio Camera" (users have to
  find that exact name in their call app) and key names such as Tab, Esc or P.
- **Chinese characters**: the Chinese font is a subset of Noto Sans SC (about 4,000 common
  characters). If a new Chinese text shows a blank where a character should be, rebuild the subset
  with `python Tools/Fonts/subset_noto_sc.py <NotoSansSC-Regular.otf>` (see the script).
- Check the menu in every language in Play mode: longer texts (Spanish, Portuguese) must still fit.

By contributing you agree your code is released under the [MIT License](LICENSE).

## Releases & versioning

Every merge to `main` is released automatically by
[`.github/workflows/release.yml`](.github/workflows/release.yml).

| In the commit message or branch | Result |
|---|---|
| nothing | **Beta**: pre-release, itch.io channels `windows-beta`, `linux-beta` |
| `[release]`, or a branch starting with `release/` | **Stable**: itch.io channels `windows`, `linux` |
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
