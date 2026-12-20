"""Builds the Chinese (Simplified) fallback font of the interface from Noto Sans SC.

Inter, the interface font, has no Chinese characters, so Unity falls back to this font for them
(Inter-Regular and Inter-SemiBold list it under Fallback Font References). The full Noto Sans SC is
about 8 MB; this keeps only what the app can show:
  - the 3,755 common characters of GB 2312 level 1, which cover almost all everyday text, so device
    names and new strings usually need no rebuild;
  - every character used in the translation tables (Assets/Localization/Tables/*.asset);
  - ASCII, CJK punctuation and full-width forms.

Run it again after adding Chinese text with a rare character (a character missing from the font is
left blank in the menu):

    pip install fonttools
    python Tools/Fonts/subset_noto_sc.py path/to/NotoSansSC-Regular.otf

Source font: https://github.com/notofonts/noto-cjk/raw/main/Sans/SubsetOTF/SC/NotoSansSC-Regular.otf
(SIL Open Font License 1.1, no Reserved Font Name; see NotoSansSC-LICENSE.txt). The subset is a
Modified Version under the same license.
"""
import glob
import os
import re
import sys

from fontTools import subset

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUTPUT = os.path.join(ROOT, "Assets", "Shared", "Resources", "Fonts", "NotoSansSC-Subset.otf")


def gb2312_level1():
    chars = set()
    for high in range(0xB0, 0xD8):
        for low in range(0xA1, 0xFF):
            try:
                chars.add(bytes([high, low]).decode("gb2312"))
            except UnicodeDecodeError:
                pass  # the last row (0xD7) ends at 0xF9
    return chars


def table_characters():
    chars = set()
    for path in glob.glob(os.path.join(ROOT, "Assets", "Localization", "**", "*.asset"), recursive=True):
        with open(path, encoding="utf-8") as f:
            text = f.read()
        # Unity writes non-ASCII text in YAML as \uXXXX escapes.
        text = re.sub(r"\\u([0-9A-Fa-f]{4})", lambda m: chr(int(m.group(1), 16)), text)
        chars.update(c for c in text if ord(c) > 0x7F)
    return chars


def main():
    if len(sys.argv) != 2:
        sys.exit(__doc__)
    chars = gb2312_level1() | table_characters()
    chars |= {chr(c) for c in range(0x20, 0x7F)}           # ASCII
    chars |= {chr(c) for c in range(0x3000, 0x3040)}       # CJK symbols and punctuation
    chars |= {chr(c) for c in range(0xFF01, 0xFF5F)}       # full-width forms
    chars |= set("“”‘’…—·•")

    options = subset.Options()
    options.name_IDs = ["*"]       # keep the copyright and license records
    options.name_languages = ["*"]
    options.hinting = False        # Unity rasterizes without the CFF hints
    options.notdef_outline = True
    font = subset.load_font(sys.argv[1], options)
    subsetter = subset.Subsetter(options)
    subsetter.populate(text="".join(sorted(chars)))
    subsetter.subset(font)
    subset.save_font(font, OUTPUT, options)
    print(f"{len(chars)} characters -> {OUTPUT} ({os.path.getsize(OUTPUT) / 1024:.0f} KB)")


if __name__ == "__main__":
    main()
