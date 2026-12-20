# .matte test corpus

Good and bad `.matte` files (scenes from the scene editor) that every implementation of the format must judge the
same way: the app (C#, `Assets/SceneEditor/Scripts/MattePackage.cs`) and the Workshop API (Bun/TypeScript, in the
MatteStudio-API repository). If the two disagree about a file, one of them is wrong.

## The contract

For every entry of [`expected.json`](expected.json) whose `pending` is not `true`, loading `file` must give exactly
`expect` (or one of `alsoAccepted`, when listed):

| Code | Meaning | C# |
|---|---|---|
| `ok` | Accepted. If the entry has `facts`, the loaded scene must match them. | no exception |
| `invalid` | Not a .matte, or broken or tampered with. | `MattePackage.Problem.Invalid` |
| `too_big` | Over a size limit. | `MattePackage.Problem.TooBig` |
| `newer` | Made with a newer version: unknown format, piece, animation, parameter or environment. | `MattePackage.Problem.Newer` |

The codes are the `MattePackage.Problem` values in snake_case. A crash, a hang, or any other exception is a failure.
Every bad file has exactly one thing wrong, so the expected code doesn't depend on the order of the checks.

Each entry also has a `reason` (a short id such as `path_traversal`, `zip_bomb`, `nan`, `unknown_piece`: for test
names and logs, not part of the contract) and a one-line `description`. `facts` of a good file:

| Fact | What it is |
|---|---|
| `title` | The title after `MattePackage.CleanTitle`, or `null` when the manifest has none (or an empty one). |
| `pieces` | Number of pieces. |
| `anims` | Number of animations, all pieces together. |
| `environment` | The environment id. |
| `cameraFov` | The camera's vertical field of view after reading (clamped to 15–90 and rounded to 0.1). |
| `sceneFormat` | The `format` written in scene.json. Informative: the app's `SceneDoc` doesn't keep it. |

## Layout

| Folder | What | Checked today |
|---|---|---|
| `good/` | Valid files: minimal, typical, animated, every limit at its exact maximum (300 pieces, 3 animations a piece, scene.json 65536 bytes, manifest.json 4096, thumbnail 524288 bytes and 1920×1080, package 1048576 bytes), remix, titles to clean, JSON forms. | yes |
| `bad/` | One fault each: not a zip, truncated, too big, wrong number of entries, repeated entry, `../` and absolute paths, zip bombs (honest and lying sizes), unsupported compression, manifest and hash problems, fake or giant thumbnails, JSON syntax (NaN, Infinity, 1e400, duplicate keys, depth, BOM, invalid UTF-8...) and every scene rule. | yes |
| `quirks/` | What the C# code does today where that looks debatable (see [Known quirks](#known-quirks)). Implementations must match them until the rule changes, here and in both implementations at once. | yes |
| `signed/` | Workshop signatures, from the design: not implemented yet. | no (`pending`) |

`generate.py` writes every file and `expected.json`; the `.matte` files are committed so other repositories can pin
the corpus to a commit. Two files are 1 MiB (the package size limit and one byte over it); they are almost all zeros
and compress to nothing in git.

## Running it

**Unity:** *Tools › Animated Background › Check matte corpus* (`Assets/SceneEditor/Editor/MatteCorpusCheck.cs`)
loads every file with `MattePackage.Load` and the real piece catalog, and logs one line per failure and a summary.
From the command line, exit code 0 if everything matches:

```
Unity -batchmode -quit -projectPath . -executeMethod MatteCorpusCheck.RunFromCommandLine -logFile log.txt
```

**API:** `bun test` reads `expected.json` from a copy of this folder pinned to a commit of this repository, loads each
file through the same validation as `POST /scenes`, maps the error to one of the codes above and compares. Piece,
animation and environment ids come from [`catalog/catalog.json`](../../catalog/catalog.json).

## Regenerating

```
python tests/matte-corpus/generate.py          # rewrite the files (stdlib only, Python 3.8+)
python tests/matte-corpus/generate.py --check  # exit 1 if a committed file differs
```

The output is byte-for-byte deterministic: fixed timestamps (2026-01-01), entries in a fixed order and a built-in
deflate encoder, so the bytes don't depend on the zlib build (only `bad/unsupported-compression.matte` uses the
system's bzip2, whose output has been stable for decades).

When a format rule changes, change it in the same pull request in `MattePackage.cs`/`SceneDoc.cs`/`StrictJson.cs`,
in `generate.py` (a case for it, and its expected code) and, right after, in the API.

## The rules, in short

From `MattePackage.Unpack` and `SceneDoc.Read(json, strict: true, ...)`:

- Package at most 1 MiB. A zip with exactly three entries, named exactly `manifest.json`, `scene.json` and
  `thumbnail.png` (no folders, no other names, no repeats). Stored or deflate only.
- Each part read counting real bytes, not trusting the sizes the zip declares: manifest ≤ 4096, scene ≤ 65536,
  thumbnail ≤ 524288 bytes (`too_big`).
- Text is strict UTF-8 (a BOM is not skipped).
- `manifest.json`: `format` 1 (higher is `newer`, missing or < 1 `invalid`), `files` with exactly two entries listing
  `scene.json` and `thumbnail.png` with their size and SHA-256 (hex, any case). Other fields are ignored today; the
  title is cleaned (control characters to spaces, spaces collapsed, at most 60 UTF-16 units without splitting an
  emoji).
- `thumbnail.png`: PNG signature, first chunk IHDR, width and height 1–1920 × 1–1080. Only the header is checked.
- `scene.json`: strict JSON (no duplicate keys, finite numbers, depth ≤ 8, nothing after the end) with no unknown
  fields; format 1 or 2 (3+ is `newer`); environment, camera (position, rotation, fov > 0) and pieces with id
  (1–64 characters), position, rotation and scale (0 < scale ≤ 1000); coordinates within ±100000; at most 3
  animations a piece, each with `id` and `params`, parameters within their range. Unknown environment, piece,
  animation or parameter: `newer`. More than 300 pieces: `too_big`.
- Numbers are read as doubles and then stored as float32 (`Vector3`, `float`). A vector with a component that is
  infinite as float32 is invalid, and the ±100000 check is done on the float32 value; scale and fov are checked as
  doubles; animation parameters compare the double with the float32 limit (`v < Math.fround(min)` in TypeScript).
- Control characters in the title are those of `char.IsControl` (U+0000–U+001F and U+007F–U+009F).

## Known quirks

The `quirks/` files pin down what the C# code does today in cases that look unintended. They are listed so that
whoever owns the format can decide; until then the API must do the same.

| File | Today | Why it is odd |
|---|---|---|
| `fov-above-max`, `fov-below-min` | `ok`, fov clamped to 90 / 15 | Strict mode only checks fov > 0; every other value has a range. |
| `format1-with-anims` | `ok` | Format 1 has no animations; the reader doesn't tie fields to the format. |
| `no-pieces-field` | `ok` | `pieces` is optional while `camera` and `environment` are required. |
| `number-leading-zero`, `number-trailing-dot` | `ok` | `StrictJson` hands numbers to `double.TryParse`, which takes `070` and `1.`; JSON doesn't. A TypeScript port must accept them too. |
| `future-format-new-field` | `invalid` | Unknown fields are checked before the format, so a format-3 file with new fields says "broken" instead of "update the app". |
| `float32-coordinate` | `ok` | 100000.001 is over the limit as a double but is exactly 100000 as float32. |
| `float32-overflow-rotation` | `invalid` | 1e39 is a finite double but infinite as float32. |
| `huge-rotation` | `ok` | Rotations have no range check (1e30 degrees). |
| `pulse-period-min` | `invalid` | **Likely a bug.** `anim/pulse` `period` has min `0.2f`; `0.2` (double) < `(double)0.2f` = 0.20000000298, so the app can export a scene (period slider at its minimum) that it then refuses to import. Every other min/max is exact in float32. |
| `scale-rounds-to-zero` | `ok`, scale 0 | 0.004 passes `> 0` and is then rounded to hundredths: 0. |
| `thumbnail-header-only` | `ok` | Only the first 33 bytes of the PNG are looked at. An API that decodes or re-encodes the thumbnail must not be stricter than this without changing the app too. |

`bad/zip-bomb-lying-size.matte` accepts two codes: a reader that inflates past the declared size counts the real bytes
and stops at the limit (`too_big`); one that stops at the declared size (as .NET's `ZipArchive` does) gets 1000 bytes
whose hash doesn't match (`invalid`). Both are safe.

## Signed files (`signed/`)

From the Workshop design: a published `.matte` carries a fourth entry, `signature`, with the 64-byte Ed25519
signature (RFC 8032) of the exact bytes of `manifest.json`, made by the API when a scene is accepted. Neither the app nor
the format code has this yet, so these cases are `pending` and today's loader rejects them all as `invalid` (four
entries). Their `expect` is what a loader that trusts the key in [`signed/test-keys.json`](signed/test-keys.json) must
say.

**`signed/test-keys.json` holds TEST keys**, derived from public strings in `generate.py`: anyone can sign with them.
They exist only so the corpus is reproducible. Never put them in a real build or in the API's configuration.

## catalog.json

[`catalog/catalog.json`](../../catalog/catalog.json) is what the API needs to validate scenes without Unity: package and
scene limits, environments, piece ids (with name and category), and every animation with its parameters
(min, max, default, decimals, unit). It is written by `Assets/SceneEditor/Editor/CatalogJsonExporter.cs`
(*Tools › Animated Background › Export catalog.json*, or `CatalogJsonExporter.Export()`) from the real `PieceCatalog`
asset and the constants of the format code, in the layout of Python's `json.dumps(indent=2)`.

- **Regenerate it whenever the piece catalog, an animation or a limit changes**, and commit it with that change. The
  piece catalog is about to grow (new pieces are being added), so it must be exported again then; ids are never
  removed or renamed, only added.
- The numbers are the app's float32 constants written shortest (`0.2`), but the app compares against the float32
  value (`0.20000000298...`): see `pulse-period-min` above. To match the app exactly, compare against
  `Math.fround(limit)`.
- The maximum thumbnail size (1920×1080) is a literal in `MattePackage.Unpack`; the exporter repeats it, so change both.
