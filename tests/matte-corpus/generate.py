#!/usr/bin/env python3
"""Writes the .matte test corpus and expected.json next to this script.

    python tests/matte-corpus/generate.py           (re)write every file
    python tests/matte-corpus/generate.py --check   exit 1 if a committed file differs from what this writes

Python 3.8+, standard library only. The output is byte-for-byte deterministic: fixed zip timestamps,
entries in a fixed order and a small built-in deflate encoder (fixed Huffman codes) instead of zlib's,
so the bytes don't depend on the zlib build. Every deflate stream is checked against zlib after encoding.

The rules come from the app's C# code (Assets/SceneEditor/Scripts/MattePackage.cs, SceneDoc.cs,
StrictJson.cs, PieceAnimations.cs). See README.md for the layout and the contract.
"""

import argparse
import bisect
import bz2
import hashlib
import json
import os
import struct
import sys
import zlib

HERE = os.path.dirname(os.path.abspath(__file__))

# ---------- limits (MattePackage.cs, SceneDoc.cs) ----------

MAX_PACKAGE = 1024 * 1024
MAX_MANIFEST = 4 * 1024
MAX_SCENE = 64 * 1024
MAX_THUMBNAIL = 512 * 1024
MAX_PIECES = 300
MAX_ANIMS = 3

# A few ids of PieceCatalog.asset (all of them are in catalog/catalog.json).
PIECES = [
    "islands/large", "islands/medium", "islands/small", "trees/pine-1", "trees/pine-2", "trees/pine-3",
    "trees/bush-round", "trees/bush-flowers", "trees/fir-a", "trees/fir-b", "trees/fir-c", "trees/dead",
    "plants/fern", "plants/mushrooms", "plants/stump", "plants/log", "rocks/mossy", "rocks/boulder",
    "rocks/rock", "sky/cloud-long", "sky/cloud-puffy", "sky/sun", "sky/moon", "city/tower-pointed",
    "city/tower-spire", "city/tower-round", "city/tower-block", "city/hover-car", "city/neon-24h",
    "sea/tube-coral", "sea/branch-coral", "sea/anemone", "sea/seaweed", "sea/starfish", "sea/kelp",
    "sea/jellyfish", "home/plant", "home/books", "home/teacup", "home/lamp",
]

# ---------- deflate (RFC 1951), fixed Huffman codes only ----------

LEN_BASE = [3, 4, 5, 6, 7, 8, 9, 10, 11, 13, 15, 17, 19, 23, 27, 31, 35, 43, 51, 59, 67, 83, 99, 115,
            131, 163, 195, 227, 258]
LEN_EXTRA = [0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4, 5, 5, 5, 5, 0]
DIST_BASE = [1, 2, 3, 4, 5, 7, 9, 13, 17, 25, 33, 49, 65, 97, 129, 193, 257, 385, 513, 769, 1025, 1537,
             2049, 3073, 4097, 6145, 8193, 12289, 16385, 24577]
DIST_EXTRA = [0, 0, 0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6, 7, 7, 8, 8, 9, 9, 10, 10, 11, 11, 12, 12, 13, 13]


class Bits:
    def __init__(self):
        self.out = bytearray()
        self.acc = 0
        self.count = 0

    def put(self, value, count):
        """Plain bits, least significant first."""
        self.acc |= value << self.count
        self.count += count
        while self.count >= 8:
            self.out.append(self.acc & 0xFF)
            self.acc >>= 8
            self.count -= 8

    def code(self, value, length):
        """A Huffman code, most significant bit first."""
        self.put(int(format(value, "0%db" % length)[::-1], 2), length)

    def finish(self):
        if self.count:
            self.out.append(self.acc & 0xFF)
        return bytes(self.out)


def _literal(bits, symbol):
    if symbol < 144:
        bits.code(0x30 + symbol, 8)
    elif symbol < 256:
        bits.code(0x190 + symbol - 144, 9)
    elif symbol < 280:
        bits.code(symbol - 256, 7)
    else:
        bits.code(0xC0 + symbol - 280, 8)


def _match_length(data, i, distance, limit):
    if data[i:i + limit] == data[i - distance:i - distance + limit]:
        return limit
    low, high = 0, limit  # data[i:i+low] matches, data[i:i+high] doesn't
    while high - low > 1:
        middle = (low + high) // 2
        if data[i:i + middle] == data[i - distance:i - distance + middle]:
            low = middle
        else:
            high = middle
    return low


def deflate(data, distances=(1, 2, 3, 4)):
    """Raw deflate, one fixed-Huffman block; matches only at the given distances (enough for runs)."""
    bits = Bits()
    bits.put(1, 1)  # last block
    bits.put(1, 2)  # fixed Huffman
    i, n = 0, len(data)
    while i < n:
        best, best_distance = 0, 0
        limit = min(258, n - i)
        if limit >= 3:
            for distance in distances:
                if distance <= i:
                    length = _match_length(data, i, distance, limit)
                    if length > best:
                        best, best_distance = length, distance
        if best >= 3:
            k = bisect.bisect_right(LEN_BASE, best) - 1
            _literal(bits, 257 + k)
            bits.put(best - LEN_BASE[k], LEN_EXTRA[k])
            j = bisect.bisect_right(DIST_BASE, best_distance) - 1
            bits.code(j, 5)
            bits.put(best_distance - DIST_BASE[j], DIST_EXTRA[j])
            i += best
        else:
            _literal(bits, data[i])
            i += 1
    _literal(bits, 256)
    out = bits.finish()
    if zlib.decompress(out, -15) != data:
        raise AssertionError("deflate encoder produced a wrong stream")
    return out


# ---------- zip ----------

STORED, DEFLATED, BZIP2 = 0, 8, 12
DOS_TIME = 0  # 00:00:00
DOS_DATE = ((2026 - 1980) << 9) | (1 << 5) | 1  # 2026-01-01


class Entry:
    def __init__(self, name, data, method=DEFLATED, declared_size=None):
        self.name = name.encode("ascii") if isinstance(name, str) else name
        self.data = data
        self.method = method
        self.declared_size = len(data) if declared_size is None else declared_size
        if method == STORED:
            self.compressed = data
        elif method == DEFLATED:
            self.compressed = deflate(data)
        elif method == BZIP2:
            self.compressed = bz2.compress(data, 9)
        else:
            raise ValueError(method)


def build_zip(entries, gap=0):
    """A zip with exactly these entries, in this order. gap: zero bytes between the last entry and the
    central directory (offsets stay right, so the zip is valid and only its total size changes)."""
    out = bytearray()
    central = bytearray()
    for e in entries:
        crc = zlib.crc32(e.data) & 0xFFFFFFFF
        needed = 46 if e.method == BZIP2 else 20
        offset = len(out)
        out += struct.pack("<IHHHHHIIIHH", 0x04034B50, needed, 0, e.method, DOS_TIME, DOS_DATE, crc,
                           len(e.compressed), e.declared_size, len(e.name), 0)
        out += e.name + e.compressed
        central += struct.pack("<IHHHHHHIIIHHHHHII", 0x02014B50, 20, needed, 0, e.method, DOS_TIME, DOS_DATE,
                               crc, len(e.compressed), e.declared_size, len(e.name), 0, 0, 0, 0, 0, offset)
        central += e.name
    out += bytes(gap)
    start = len(out)
    out += central
    out += struct.pack("<IHHHHIIH", 0x06054B50, 0, 0, len(entries), len(entries), len(central), start, 0)
    return bytes(out)


# ---------- png ----------

def png_chunk(kind, data):
    return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data) & 0xFFFFFFFF)


def png(width, height, header=None, padding=0):
    """A real RGB PNG with a sky-like vertical gradient. header: (w, h) written in IHDR instead of the real
    size (the pixel data stays width x height). padding: bytes of a private ancillary chunk, to set the size."""
    rows = []
    for y in range(height):
        t = y / max(1, height - 1)
        r, g, b = int(70 + 180 * t), int(110 + 60 * t), int(190 - 70 * t)
        rows.append(b"\x00" + bytes((r, g, b)) * width)
    raw = b"".join(rows)
    idat = b"\x78\x01" + deflate(raw, (3,)) + struct.pack(">I", zlib.adler32(raw) & 0xFFFFFFFF)
    w, h = header or (width, height)
    data = b"\x89PNG\r\n\x1a\n" + png_chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 2, 0, 0, 0))
    data += png_chunk(b"IDAT", idat)
    if padding:
        data += png_chunk(b"paDd", bytes(padding))
    return data + png_chunk(b"IEND", b"")


def png_of_size(size):
    """The standard thumbnail padded to exactly `size` bytes."""
    base = len(THUMB)
    return png(480, 270, padding=size - base - 12)


THUMB = png(480, 270)

# ---------- json ----------


class Raw:
    """A token written as is (NaN, 1e400, 01...)."""

    def __init__(self, text):
        self.text = text


def number(value):
    if isinstance(value, bool):
        raise TypeError(value)
    if isinstance(value, int):
        return str(value)
    if value.is_integer() and abs(value) < 1e15:
        return str(int(value))
    return repr(value)


def string(text):
    """Like StrictJson.WriteString."""
    out = ['"']
    for c in text:
        if c == '"':
            out.append('\\"')
        elif c == "\\":
            out.append("\\\\")
        elif c == "\n":
            out.append("\\n")
        elif c == "\r":
            out.append("\\r")
        elif c == "\t":
            out.append("\\t")
        elif ord(c) < 0x20:
            out.append("\\u%04x" % ord(c))
        else:
            out.append(c)
    out.append('"')
    return "".join(out)


def compact(value):
    """Compact JSON, like SceneDoc.ToJson."""
    if isinstance(value, Raw):
        return value.text
    if value is None:
        return "null"
    if value is True:
        return "true"
    if value is False:
        return "false"
    if isinstance(value, (int, float)):
        return number(value)
    if isinstance(value, str):
        return string(value)
    if isinstance(value, (list, tuple)):
        return "[" + ",".join(compact(v) for v in value) + "]"
    if isinstance(value, dict):
        return "{" + ",".join(string(k) + ":" + compact(v) for k, v in value.items()) + "}"
    raise TypeError(value)


def pretty(value, indent=0):
    """Like JsonUtility.ToJson(manifest, true): four spaces, no trailing newline."""
    pad, inner = " " * indent, " " * (indent + 4)
    if isinstance(value, dict):
        if not value:
            return "{}"
        items = [inner + string(k) + ": " + pretty(v, indent + 4) for k, v in value.items()]
        return "{\n" + ",\n".join(items) + "\n" + pad + "}"
    if isinstance(value, list):
        if not value:
            return "[]"
        return "[\n" + ",\n".join(inner + pretty(v, indent + 4) for v in value) + "\n" + pad + "]"
    return compact(value)


# ---------- scenes ----------

def camera(position=(0, 0, 0), rotation=(0, 0, 0), fov=40):
    return {"position": list(position), "rotation": list(rotation), "fov": fov}


def piece(pid="islands/large", position=(-20, -4, 70), rotation=(0, 15, 0), scale=1, anims=None):
    p = {"piece": pid, "position": list(position), "rotation": list(rotation), "scale": scale}
    if anims is not None:
        p["anims"] = anims
    return p


def anim(aid, **params):
    return {"id": aid, "params": params}


def scene(pieces=(), fmt=None, environment="env/sunset", cam=None):
    pieces = list(pieces)
    if fmt is None:
        fmt = 2 if any(p.get("anims") for p in pieces if isinstance(p, dict)) else 1
    return {"format": fmt, "environment": environment, "camera": cam or camera(), "pieces": pieces}


def typical_pieces():
    return [
        piece("islands/large", (-20, -4, 70), (0, 15, 0), 1),
        piece("trees/pine-1", (5.5, -2.25, 40), (0, 90, 0), 6.8),
        piece("sky/cloud-long", (0, 40, 360), (0, 0, 0), 1),
        piece("sky/sun", (100, 120, 650), (0, 0, 0), 1.5),
    ]


TYPICAL = scene(typical_pieces(), cam=camera((1.5, 2, -3), (5, 350, 0), 48))


def encode_scene(value):
    return value if isinstance(value, bytes) else compact(value).encode("utf-8")


def manifest(scene_bytes, thumb_bytes, title="Corpus scene", **extra):
    m = {"format": 1, "app": "Matte Studio", "appVersion": "1.0.0", "created": "2026-12-20T00:00:00Z"}
    if title is not None:
        m["title"] = title
    m["files"] = [file_entry("scene.json", scene_bytes), file_entry("thumbnail.png", thumb_bytes)]
    m.update(extra)
    return m


def file_entry(name, data):
    return {"name": name, "size": len(data), "sha256": hashlib.sha256(data).hexdigest()}


def matte(scene_value=None, thumb=None, title="Corpus scene", man=None, edit=None, order=None, methods=None,
          gap=0, extra_entries=(), names=None, declared=None):
    """A .matte the way MattePackage.Pack writes it (manifest and scene deflated, thumbnail stored),
    with hooks to break exactly one thing.
      man:     the manifest (dict or bytes) instead of the one that matches the parts
      edit:    function(manifest dict) that changes it before it is written
      order:   entry order, as indexes into [manifest, scene, thumbnail, *extra]
      methods: compression per part, e.g. {"scene.json": STORED}
      names:   entry names to write instead, e.g. {"scene.json": "../scene.json"}
      declared: declared uncompressed size per part (a lie)"""
    scene_bytes = encode_scene(TYPICAL if scene_value is None else scene_value)
    thumb = THUMB if thumb is None else thumb
    if man is None:
        man = manifest(scene_bytes, thumb, title)
        if edit:
            edit(man)
    man_bytes = man if isinstance(man, bytes) else pretty(man).encode("utf-8")
    parts = [("manifest.json", man_bytes, DEFLATED), ("scene.json", scene_bytes, DEFLATED),
             ("thumbnail.png", thumb, STORED)] + list(extra_entries)
    methods, names, declared = methods or {}, names or {}, declared or {}
    entries = [Entry(names.get(n, n), d, methods.get(n, m), declared.get(n)) for n, d, m in parts]
    if order is not None:
        entries = [entries[i] for i in order]
    return build_zip(entries, gap)


def pad_json(value, size):
    """value as compact JSON followed by spaces up to exactly `size` bytes (trailing whitespace is valid)."""
    data = encode_scene(value)
    if len(data) > size:
        raise AssertionError("scene already bigger than %d" % size)
    return data + b" " * (size - len(data))


def replace_once(data, old, new):
    if data.count(old) != 1:
        raise AssertionError("%r appears %d times" % (old, data.count(old)))
    return data.replace(old, new)


def padded_manifest(size):
    """The manifest of the typical scene padded with spaces before its closing brace (JsonUtility ignores
    whitespace) to exactly `size` bytes."""
    text = pretty(manifest(encode_scene(TYPICAL), THUMB)).encode("utf-8")
    return text[:-1] + b" " * (size - len(text)) + b"}"


def with_gap(total, **kwargs):
    base = len(matte(**kwargs))
    return matte(gap=total - base, **kwargs)


# ---------- ed25519 (RFC 8032), only for the signed/ group ----------

P = 2 ** 255 - 19
Q = 2 ** 252 + 27742317777372353535851937790883648493
D = -121665 * pow(121666, P - 2, P) % P
SQRT_M1 = pow(2, (P - 1) // 4, P)


def _recover_x(y, sign):
    x2 = (y * y - 1) * pow(D * y * y + 1, P - 2, P) % P
    if x2 == 0:
        return 0
    x = pow(x2, (P + 3) // 8, P)
    if (x * x - x2) % P:
        x = x * SQRT_M1 % P
    if x & 1 != sign:
        x = P - x
    return x


_GY = 4 * pow(5, P - 2, P) % P
_GX = _recover_x(_GY, 0)
G = (_GX, _GY, 1, _GX * _GY % P)


def _add(a, b):
    A = (a[1] - a[0]) * (b[1] - b[0]) % P
    B = (a[1] + a[0]) * (b[1] + b[0]) % P
    C = 2 * a[3] * b[3] * D % P
    Dd = 2 * a[2] * b[2] % P
    E, F, G2, H = B - A, Dd - C, Dd + C, B + A
    return (E * F % P, G2 * H % P, F * G2 % P, E * H % P)


def _mul(s, point):
    result = (0, 1, 1, 0)
    while s:
        if s & 1:
            result = _add(result, point)
        point = _add(point, point)
        s >>= 1
    return result


def _compress(point):
    zi = pow(point[2], P - 2, P)
    x, y = point[0] * zi % P, point[1] * zi % P
    return (y | ((x & 1) << 255)).to_bytes(32, "little")


def _expand(seed):
    h = hashlib.sha512(seed).digest()
    a = int.from_bytes(h[:32], "little")
    a &= (1 << 254) - 8
    a |= 1 << 254
    return a, h[32:]


def ed25519_public(seed):
    return _compress(_mul(_expand(seed)[0], G))


def ed25519_sign(seed, message):
    a, prefix = _expand(seed)
    public = _compress(_mul(a, G))
    r = int.from_bytes(hashlib.sha512(prefix + message).digest(), "little") % Q
    big_r = _compress(_mul(r, G))
    h = int.from_bytes(hashlib.sha512(big_r + public + message).digest(), "little") % Q
    return big_r + ((r + h * a) % Q).to_bytes(32, "little")


def _self_test_ed25519():
    # RFC 8032, section 7.1, test 1.
    seed = bytes.fromhex("9d61b19deffd5a60ba844af492ec2cc44449c5697b326919703bac031cae7f60")
    assert ed25519_public(seed).hex() == "d75a980182b10ab7d54bfed3c964073a0ee172f3daa62325af021a68f707511a"
    assert ed25519_sign(seed, b"").hex() == (
        "e5564300c360ac729086e2cc806e828a84877f1eb8e5d974d873e065224901555fb8821590a33bacc61e39701cf9b46bd25bf5f0595bbe24655141438e7a100b")


# Test keys: derived from public strings, so anyone can recompute them. NEVER trust them in a real build.
TEST_SEED = hashlib.sha256(b"Matte Studio matte-corpus TEST signing key. Not secret, never trust it.").digest()
OTHER_SEED = hashlib.sha256(b"Matte Studio matte-corpus OTHER test key, not in the trusted list.").digest()


def signed(seed=TEST_SEED, signature_edit=None, manifest_edit_after=None, scene_edit_after=None):
    scene_bytes = encode_scene(TYPICAL)
    man = manifest(scene_bytes, THUMB, "Islands at sunset", id="3f6c1e2a-8a51-4c1b-9d7e-2b0c5f1a9e44", version=1,
                   author="a_TEST0001", remixable=True)
    man_bytes = pretty(man).encode("utf-8")
    signature = ed25519_sign(seed, man_bytes)
    if signature_edit:
        signature = signature_edit(signature)
    if manifest_edit_after:
        man_bytes = manifest_edit_after(man_bytes)
    if scene_edit_after:
        scene_bytes = scene_edit_after(scene_bytes)
    entries = [Entry("manifest.json", man_bytes), Entry("scene.json", scene_bytes),
               Entry("thumbnail.png", THUMB, STORED), Entry("signature", signature, STORED)]
    return build_zip(entries)


# ---------- the cases ----------

CASES = []


def case(path, expect, reason, description, data, facts=None, note=None, also=None, pending=False, trusted_keys=None):
    entry = {"file": path, "expect": expect, "reason": reason, "description": description}
    if also:
        entry["alsoAccepted"] = also
    if pending:
        entry["pending"] = True
    if trusted_keys:
        entry["trustedKeys"] = trusted_keys
    if facts:
        entry["facts"] = facts
    if note:
        entry["note"] = note
    CASES.append((entry, data))


def facts(title="Corpus scene", pieces=0, anims=0, scene_format=1, environment="env/sunset", **more):
    f = {"title": title, "pieces": pieces, "anims": anims, "sceneFormat": scene_format, "environment": environment}
    f.update(more)
    return f


def build_cases():
    # ----- good -----
    case("good/minimal.matte", "ok", "minimal", "Smallest valid scene: format 1, no pieces, default camera.",
         matte(scene(), title="Minimal"), facts("Minimal"))
    case("good/untitled.matte", "ok", "no_title", "Manifest without a title (older files): title is null.",
         matte(scene(), title=None), facts(None))
    case("good/typical.matte", "ok", "typical", "A few pieces and a moved camera, written like the app does.",
         matte(TYPICAL, title="Islands at sunset"), facts("Islands at sunset", 4, cameraFov=48))
    animated = scene([
        piece("islands/large", anims=[anim("anim/float", height=0.5, period=6, phase=0.37)]),
        piece("islands/medium", (30, 0, 90), anims=[anim("anim/float", height=10, period=60, phase=1),
                                                    anim("anim/sway", angle=45, period=0.5, phase=0),
                                                    anim("anim/spin", speed=-180)]),
        piece("sky/cloud-long", (0, 40, 360), anims=[anim("anim/drift", x=-50, y=50, z=0, period=120, phase=0.25)]),
        piece("sea/jellyfish", (2, 1, 20), anims=[anim("anim/pulse", amount=0.5, period=60, phase=0.5)]),
        piece("city/hover-car", (-8, 6, 50), anims=[anim("anim/spin", speed=180)]),
        piece("trees/pine-1", (5, -2, 40), scale=6.8, anims=[anim("anim/sway", angle=0, period=4, phase=0.99)]),
    ])
    case("good/animated.matte", "ok", "animations",
         "Format 2: every animation kind, a piece with the maximum of 3, parameters at their min and max.",
         matte(animated, title="Animated"), facts("Animated", 6, 8, 2))
    case("good/all-stored.matte", "ok", "stored_entries", "All three parts stored without compression.",
         matte(methods={"manifest.json": STORED, "scene.json": STORED}), facts(pieces=4, cameraFov=48))
    case("good/entries-reordered.matte", "ok", "entry_order", "Parts in another order (thumbnail, scene, manifest).",
         matte(order=[2, 1, 0]), facts(pieces=4, cameraFov=48))

    many = [piece(PIECES[i % len(PIECES)], ((i % 20) * 5 - 50, (i // 20) * 3 - 20, 60 + (i % 7) * 10),
                  (0, (i * 37) % 360, 0), 1 + (i % 5) * 0.25) for i in range(MAX_PIECES)]
    case("good/max-pieces.matte", "ok", "max_pieces_and_scene_bytes",
         "300 pieces (the maximum) and a scene.json of exactly 65536 bytes (padded with trailing spaces).",
         matte(pad_json(scene(many), MAX_SCENE)), facts(pieces=300))
    animated_pieces = [piece(PIECES[i % len(PIECES)], (i % 30 - 15, i // 30, 50 + i % 11), anims=[
        anim("anim/float", height=0.5, period=6, phase=round((i % 100) / 100, 2)),
        anim("anim/sway", angle=4, period=4, phase=0.5),
        anim("anim/spin", speed=10)]) for i in range(200)]
    assert len(encode_scene(scene(animated_pieces))) < MAX_SCENE
    case("good/max-anims.matte", "ok", "max_anims", "200 pieces with 3 animations each.",
         matte(scene(animated_pieces)), facts(pieces=200, anims=600, scene_format=2))

    scene_bytes = encode_scene(TYPICAL)
    case("good/max-manifest-bytes.matte", "ok", "max_manifest_bytes", "manifest.json of exactly 4096 bytes.",
         matte(man=padded_manifest(MAX_MANIFEST)), facts(pieces=4, cameraFov=48))
    big_thumb = png_of_size(MAX_THUMBNAIL)
    assert len(big_thumb) == MAX_THUMBNAIL
    case("good/max-thumbnail-bytes.matte", "ok", "max_thumbnail_bytes",
         "thumbnail.png of exactly 524288 bytes (a private ancillary chunk pads it; deflated in the zip).",
         matte(thumb=big_thumb, methods={"thumbnail.png": DEFLATED}), facts(pieces=4, cameraFov=48))
    case("good/max-thumbnail-size.matte", "ok", "max_thumbnail_dimensions", "A real 1920x1080 thumbnail (the largest allowed).",
         matte(thumb=png(1920, 1080)), facts(pieces=4, cameraFov=48))
    case("good/max-package-bytes.matte", "ok", "max_package_bytes",
         "Exactly 1048576 bytes: a valid package with zero bytes between the last part and the zip directory.",
         with_gap(MAX_PACKAGE), facts(pieces=4, cameraFov=48))
    edges = scene([
        piece("rocks/boulder", (100000, -100000, 100000), (0, 0, 0), 1000),
        piece("rocks/rock", (-100000, 100000, -100000), (359.9, 0, 0), 0.01),
    ], cam=camera((100000, -100000, 100000), (0, 0, 0), 90))
    case("good/boundaries.matte", "ok", "range_boundaries",
         "Coordinates at +-100000, scale 1000 and 0.01, camera at the coordinate limit with fov 90.",
         matte(edges), facts(pieces=2, cameraFov=90))
    case("good/remix.matte", "ok", "remix",
         "A remix with the manifest fields of the Workshop design (id, version, author, remixOf...): unknown manifest fields are ignored today.",
         matte(title="Islands at sunset (remix)", edit=lambda m: m.update({
             "id": "9b2f4c1e-0d3a-4e5f-8a6b-7c8d9e0f1a2b", "version": 2, "description": "Two islands and more clouds.",
             "author": "a_7Hk2pQ", "remixOf": "3f6c1e2a-8a51-4c1b-9d7e-2b0c5f1a9e44", "remixable": True,
             "minApp": "1.0.0", "catalog": 1})),
         facts("Islands at sunset (remix)", 4, cameraFov=48))
    case("good/title-cleaned.matte", "ok", "title_cleaned",
         "Title with tabs, newlines and extra spaces: control characters become spaces and runs of spaces collapse.",
         matte(title="  Islands\tat\n\nsunset   "), facts("Islands at sunset", 4, cameraFov=48))
    case("good/title-truncated.matte", "ok", "title_truncated",
         "Title longer than 60 UTF-16 units with an emoji across the cut: cut to 60, then the half emoji is dropped.",
         matte(title="a" * 59 + "\U0001F600" + "bbb"), facts("a" * 59, 4, cameraFov=48))
    case("good/sha256-uppercase.matte", "ok", "sha256_uppercase", "Hashes in the manifest in upper case (compared ignoring case).",
         matte(edit=lambda m: [f.update(sha256=f["sha256"].upper()) for f in m["files"]]), facts(pieces=4, cameraFov=48))
    defaults = scene([piece("islands/large", anims=[anim("anim/float"), anim("anim/drift", x=10)])])
    case("good/anim-default-params.matte", "ok", "anim_default_params",
         "Animations with empty or partial params: missing parameters take their default value.",
         matte(defaults), facts(pieces=1, anims=2, scene_format=2))
    case("good/param-float32-min.matte", "ok", "param_float32_limit",
         "Pulse period 0.2, its minimum: parameters are compared as float32, and 0.2 as float32 is exactly the limit 0.2f.",
         matte(scene([piece(anims=[anim("anim/pulse", amount=0.08, period=0.2, phase=0)])])), facts(pieces=1, anims=1, scene_format=2))
    case("good/anim-light.matte", "ok", "anim_light",
         "A campfire with the Light animation (point light: intensity, range, warmth in kelvin, flicker).",
         matte(scene([piece("lights/campfire", anims=[anim("anim/light", intensity=3.5, range=12, temperature=1900, flicker=0.6, phase=0.25)])])),
         facts(pieces=1, anims=1, scene_format=2))
    case("good/format2-without-anims.matte", "ok", "format2_without_anims",
         "Format 2 with no animations, and a piece with an empty anims list.",
         matte(scene([piece(anims=[]), piece("islands/small", (10, 5, 120))], fmt=2)), facts(pieces=2, scene_format=2))
    pretty_scene = ("{\r\n\t\"format\": 1,\r\n\t\"environment\": \"env/sunset\",\r\n\t\"camera\": {\r\n"
                    "\t\t\"position\": [ 0, 0, 0 ],\r\n\t\t\"rotation\": [ 0, 0, 0 ],\r\n\t\t\"fov\": 40\r\n\t},\r\n"
                    "\t\"pieces\": [\r\n\t\t{ \"piece\": \"islands/large\", \"position\": [ -20, -4, 70 ], "
                    "\"rotation\": [ 0, 15, 0 ], \"scale\": 1 }\r\n\t]\r\n}\r\n")
    case("good/json-whitespace.matte", "ok", "json_whitespace", "Pretty-printed scene.json with tabs, spaces and CRLF.",
         matte(pretty_scene.encode("utf-8")), facts(pieces=1))
    escapes = ('{"format":1,"environment":"env\\/sunset","camera":{"position":[0,0,0],"rotation":[0,0,0],"fov":40},'
               '"pieces":[{"piece":"\\u0069slands\\/large","position":[-20,-4,70],"rotation":[0,15,0],"scale":1}]}')
    case("good/json-escapes.matte", "ok", "json_escapes",
         "Ids written with escapes (\\/ and \\u0069): they are compared after decoding.",
         matte(escapes.encode("utf-8")), facts(pieces=1))
    numbers = ('{"format":1,"environment":"env/sunset","camera":{"position":[-0,0.0,1e2],"rotation":[0,1E1,0],"fov":4.0e1},'
               '"pieces":[{"piece":"islands/large","position":[-2.5e1,-4,70],"rotation":[0,15,0],"scale":1.50}]}')
    case("good/json-number-forms.matte", "ok", "json_number_forms", "Valid JSON number forms: -0, 0.0, exponents, trailing zeros.",
         matte(numbers.encode("utf-8")), facts(pieces=1, cameraFov=40))

    # ----- bad: the zip -----
    case("bad/empty-file.matte", "invalid", "not_a_zip", "Empty file.", b"")
    case("bad/not-a-zip.matte", "invalid", "not_a_zip", "Plain text, not a zip.", b"This is not a .matte file, just some text.\n")
    typical = matte()
    case("bad/truncated.matte", "invalid", "truncated_zip", "A valid package cut in half (no zip directory).", typical[:len(typical) // 2])
    case("bad/package-too-big.matte", "too_big", "package_too_big",
         "1048577 bytes: one byte over the package limit, otherwise valid (zero bytes before the zip directory).",
         with_gap(MAX_PACKAGE + 1))
    case("bad/two-entries.matte", "invalid", "wrong_entry_count", "Only manifest.json and scene.json (no thumbnail).",
         build_zip([Entry("manifest.json", pretty(manifest(scene_bytes, THUMB)).encode()), Entry("scene.json", scene_bytes)]))
    case("bad/four-entries.matte", "invalid", "wrong_entry_count", "The three parts and an extra readme.txt.",
         matte(extra_entries=[("readme.txt", b"hello\n", STORED)]))
    case("bad/duplicate-entry.matte", "invalid", "duplicate_entry",
         "manifest.json and two scene.json (the second one different), no thumbnail: three entries, one repeated.",
         build_zip([Entry("manifest.json", pretty(manifest(scene_bytes, THUMB)).encode()), Entry("scene.json", scene_bytes),
                    Entry("scene.json", encode_scene(scene([piece("islands/huge")])))]))
    case("bad/path-traversal.matte", "invalid", "path_traversal", "scene.json stored as ../scene.json.",
         matte(names={"scene.json": "../scene.json"}))
    case("bad/path-traversal-backslash.matte", "invalid", "path_traversal", "scene.json stored as ..\\scene.json.",
         matte(names={"scene.json": "..\\scene.json"}))
    case("bad/path-absolute.matte", "invalid", "absolute_path", "scene.json stored as /scene.json.",
         matte(names={"scene.json": "/scene.json"}))
    case("bad/path-subfolder.matte", "invalid", "unknown_entry", "scene.json inside a folder (scenes/scene.json).",
         matte(names={"scene.json": "scenes/scene.json"}))
    case("bad/entry-name-case.matte", "invalid", "unknown_entry", "Scene.json with a capital S (names are exact).",
         matte(names={"scene.json": "Scene.json"}))
    bomb = encode_scene(TYPICAL) + b" " * (10 * 1024 * 1024)
    case("bad/zip-bomb.matte", "too_big", "zip_bomb",
         "scene.json is 10 MiB of spaces deflated to a few KB; the zip declares its real size.",
         matte(bomb))
    case("bad/zip-bomb-lying-size.matte", "too_big", "zip_bomb_lying_size",
         "Same 10 MiB scene.json, but the zip declares 1000 bytes: the reader must count the bytes it really inflates.",
         matte(bomb, declared={"scene.json": 1000}), also=["invalid"],
         note="A reader that stops at the declared size gets 1000 bytes whose hash doesn't match the manifest: invalid. "
              "Both are safe; reading past the 64 KiB limit is not.")
    case("bad/manifest-too-big.matte", "too_big", "manifest_too_big", "manifest.json of 4097 bytes (limit 4096).",
         matte(man=padded_manifest(MAX_MANIFEST + 1)))
    too_big_scene = pad_json(TYPICAL, MAX_SCENE + 1)
    case("bad/scene-too-big.matte", "too_big", "scene_too_big", "scene.json of 65537 bytes (limit 65536).", matte(too_big_scene))
    case("bad/thumbnail-too-big.matte", "too_big", "thumbnail_too_big",
         "thumbnail.png of 524289 bytes (limit 524288), deflated in the zip.",
         matte(thumb=png_of_size(MAX_THUMBNAIL + 1), methods={"thumbnail.png": DEFLATED}))
    case("bad/unsupported-compression.matte", "invalid", "unsupported_compression",
         "scene.json compressed with bzip2 (method 12): only stored and deflate are allowed.",
         matte(methods={"scene.json": BZIP2}))

    # ----- bad: the manifest -----
    case("bad/manifest-not-json.matte", "invalid", "manifest_not_json", "manifest.json is not JSON.",
         matte(man=b"this is not json"))
    case("bad/manifest-not-utf8.matte", "invalid", "not_utf8", "manifest.json has an invalid UTF-8 byte in the title.",
         matte(man=replace_once(pretty(manifest(scene_bytes, THUMB, "Bad XX title")).encode(), b"XX", b"\xff\xfe")))
    case("bad/manifest-no-format.matte", "invalid", "manifest_no_format", "manifest.json without format.",
         matte(edit=lambda m: m.pop("format")))
    case("bad/manifest-format-newer.matte", "newer", "manifest_format_newer", "manifest.json format 2 (this version reads 1).",
         matte(edit=lambda m: m.update(format=2)))
    case("bad/manifest-files-incomplete.matte", "invalid", "manifest_files", "The manifest lists scene.json but not thumbnail.png.",
         matte(edit=lambda m: m["files"].pop()))
    case("bad/scene-hash-mismatch.matte", "invalid", "hash_mismatch",
         "scene.json changed after the manifest was written (same size, different SHA-256).",
         matte(man=manifest(scene_bytes, THUMB), scene_value=replace_once(scene_bytes, b"[-20,-4,70]", b"[-21,-4,70]")))
    case("bad/scene-size-mismatch.matte", "invalid", "size_mismatch", "The manifest gives scene.json one byte more (hash right).",
         matte(edit=lambda m: m["files"][0].update(size=m["files"][0]["size"] + 1)))
    other_thumb = png(480, 270, padding=4)
    case("bad/thumbnail-hash-mismatch.matte", "invalid", "hash_mismatch", "thumbnail.png is not the one the manifest describes.",
         matte(man=manifest(scene_bytes, other_thumb), thumb=THUMB))

    # ----- bad: the thumbnail -----
    jpeg = bytes.fromhex("ffd8ffe000104a46494600010100000100010000") + bytes(64) + b"\xff\xd9"
    case("bad/thumbnail-not-png.matte", "invalid", "not_png", "thumbnail.png has JPEG bytes.", matte(thumb=jpeg))
    case("bad/thumbnail-giant.matte", "invalid", "thumbnail_giant",
         "The PNG header says 8000x8000 (the data is a small image): over 1920x1080.",
         matte(thumb=png(480, 270, header=(8000, 8000))))
    case("bad/thumbnail-too-wide.matte", "invalid", "thumbnail_dimensions", "The PNG header says 1921x1080.",
         matte(thumb=png(480, 270, header=(1921, 1080))))
    case("bad/thumbnail-zero-height.matte", "invalid", "thumbnail_dimensions", "The PNG header says 480x0.",
         matte(thumb=png(480, 270, header=(480, 0))))
    case("bad/thumbnail-truncated.matte", "invalid", "not_png", "thumbnail.png is the first 20 bytes of a PNG.",
         matte(thumb=THUMB[:20]))

    # ----- bad: scene.json syntax -----
    def broken(old, new, value=None):
        return matte(replace_once(encode_scene(TYPICAL if value is None else value), old, new))
    case("bad/scene-nan.matte", "invalid", "nan", "A scale of NaN.", broken(b'"scale":1.5', b'"scale":NaN'))
    case("bad/scene-infinity.matte", "invalid", "infinity", "A fov of Infinity.", broken(b'"fov":48', b'"fov":Infinity'))
    case("bad/scene-number-overflow.matte", "invalid", "number_overflow", "A coordinate of 1e400 (overflows a double).",
         broken(b"[0,40,360]", b"[0,1e400,360]"))
    case("bad/scene-duplicate-key.matte", "invalid", "duplicate_key", "A piece with \"scale\" twice.",
         broken(b'"scale":1.5', b'"scale":1.5,"scale":2'))
    case("bad/scene-trailing-text.matte", "invalid", "trailing_text", "Something after the closing brace.",
         matte(encode_scene(TYPICAL) + b"{}"))
    deep = scene([piece(anims=[anim("anim/float", height=Raw("[[[0.5]]]"))])])
    case("bad/scene-too-deep.matte", "invalid", "json_too_deep", "Nesting depth 9 (the limit is 8), inside an animation's params.",
         matte(deep))
    case("bad/scene-deep-nesting.matte", "invalid", "json_too_deep",
         "60000 opening brackets: must be rejected without a stack overflow.", matte(b"[" * 60000))
    case("bad/scene-bom.matte", "invalid", "bom", "scene.json starts with a UTF-8 byte order mark.",
         matte(b"\xef\xbb\xbf" + encode_scene(TYPICAL)))
    case("bad/scene-not-utf8.matte", "invalid", "not_utf8", "scene.json has an invalid UTF-8 byte.",
         broken(b'"env/sunset"', b'"env/sunset\xff"'))
    case("bad/scene-control-char.matte", "invalid", "control_char", "A raw control character (U+0001) inside a string.",
         broken(b'"sky/sun"', b'"sky/\x01sun"'))
    case("bad/scene-comment.matte", "invalid", "comment", "A // comment before the JSON.",
         matte(b"// my scene\n" + encode_scene(TYPICAL)))
    case("bad/scene-bad-escape.matte", "invalid", "bad_escape", "An unknown escape (\\x41) in a string.",
         broken(b'"sky/sun"', b'"sky/\\x41sun"'))
    case("bad/scene-not-object.matte", "invalid", "not_object", "scene.json is an empty list.", matte(b"[]"))
    case("bad/scene-empty.matte", "invalid", "empty", "scene.json is empty (0 bytes).", matte(b""))

    # ----- bad: scene.json content -----
    def edited(change, value=None):
        value = json.loads(json.dumps(TYPICAL if value is None else value))
        change(value)
        return matte(value)
    case("bad/scene-format-missing.matte", "invalid", "scene_no_format", "scene.json without format.", edited(lambda s: s.pop("format")))
    case("bad/scene-format-zero.matte", "invalid", "scene_no_format", "scene.json format 0.", edited(lambda s: s.update(format=0)))
    case("bad/scene-format-fraction.matte", "invalid", "scene_no_format", "scene.json format 1.5.", edited(lambda s: s.update(format=1.5)))
    case("bad/scene-format-string.matte", "invalid", "scene_no_format", "scene.json format \"1\" (a string).",
         edited(lambda s: s.update(format="1")))
    case("bad/scene-format-newer.matte", "newer", "scene_format_newer", "scene.json format 3 (this version reads up to 2).",
         edited(lambda s: s.update(format=3)))
    case("bad/scene-unknown-field.matte", "invalid", "unknown_field", "A top-level field this format doesn't have (\"person\").",
         edited(lambda s: s.update(person={"position": [0, 0, -3]})))
    case("bad/scene-environment-missing.matte", "invalid", "environment_missing", "No environment.",
         edited(lambda s: s.pop("environment")))
    case("bad/scene-environment-unknown.matte", "newer", "unknown_environment", "An environment this version doesn't have (env/aurora).",
         edited(lambda s: s.update(environment="env/aurora")))
    case("bad/scene-environment-too-long.matte", "invalid", "id_too_long", "An environment id of 65 characters (limit 64).",
         edited(lambda s: s.update(environment="env/" + "x" * 61)))
    case("bad/scene-camera-missing.matte", "invalid", "camera_missing", "No camera.", edited(lambda s: s.pop("camera")))
    case("bad/scene-camera-unknown-field.matte", "invalid", "unknown_field", "A camera field this format doesn't have (\"near\").",
         edited(lambda s: s["camera"].update(near=0.1)))
    case("bad/scene-camera-fov-zero.matte", "invalid", "fov_not_positive", "Camera fov 0.", edited(lambda s: s["camera"].update(fov=0)))
    case("bad/scene-camera-out-of-range.matte", "invalid", "out_of_range", "Camera at x = 100001 (limit 100000).",
         edited(lambda s: s["camera"].update(position=[100001, 0, 0])))
    case("bad/scene-camera-vector-length.matte", "invalid", "bad_vector", "Camera position with two numbers.",
         edited(lambda s: s["camera"].update(position=[0, 0])))
    case("bad/scene-pieces-not-list.matte", "invalid", "pieces_not_list", "pieces is an object.", edited(lambda s: s.update(pieces={})))
    case("bad/scene-piece-not-object.matte", "invalid", "piece_not_object", "A piece that is a number.",
         edited(lambda s: s["pieces"].append(1)))
    case("bad/scene-piece-unknown-field.matte", "invalid", "unknown_field", "A piece field this format doesn't have (\"color\").",
         edited(lambda s: s["pieces"][0].update(color="#ff0000")))
    case("bad/scene-piece-missing-scale.matte", "invalid", "piece_incomplete", "A piece without scale.",
         edited(lambda s: s["pieces"][0].pop("scale")))
    case("bad/scene-piece-scale-zero.matte", "invalid", "scale_out_of_range", "A piece with scale 0.",
         edited(lambda s: s["pieces"][0].update(scale=0)))
    case("bad/scene-piece-scale-negative.matte", "invalid", "scale_out_of_range", "A piece with scale -1.",
         edited(lambda s: s["pieces"][0].update(scale=-1)))
    case("bad/scene-piece-scale-too-big.matte", "invalid", "scale_out_of_range", "A piece with scale 1001 (limit 1000).",
         edited(lambda s: s["pieces"][0].update(scale=1001)))
    case("bad/scene-piece-out-of-range.matte", "invalid", "out_of_range", "A piece at z = 100001 (limit 100000).",
         edited(lambda s: s["pieces"][0].update(position=[0, 0, 100001])))
    case("bad/scene-piece-position-string.matte", "invalid", "bad_vector", "A coordinate written as a string (\"70\").",
         edited(lambda s: s["pieces"][0].update(position=[-20, -4, "70"])))
    case("bad/scene-piece-id-empty.matte", "invalid", "piece_incomplete", "A piece with an empty id.",
         edited(lambda s: s["pieces"][0].update(piece="")))
    case("bad/scene-piece-id-too-long.matte", "invalid", "id_too_long", "A piece id of 65 characters (limit 64).",
         edited(lambda s: s["pieces"][0].update(piece="islands/" + "x" * 57)))
    case("bad/scene-piece-unknown.matte", "newer", "unknown_piece", "A piece this version doesn't have (islands/huge).",
         edited(lambda s: s["pieces"][0].update(piece="islands/huge")))
    case("bad/scene-too-many-pieces.matte", "too_big", "too_many_pieces", "301 pieces (limit 300).",
         matte(scene(many + [piece()])))
    with_anims = scene([piece(anims=[anim("anim/spin", speed=10)])])
    case("bad/scene-anims-not-list.matte", "invalid", "anims_not_list", "anims is an object.",
         edited(lambda s: s["pieces"][0].update(anims={}), with_anims))
    case("bad/scene-too-many-anims.matte", "invalid", "too_many_anims", "A piece with 4 animations (limit 3).",
         edited(lambda s: s["pieces"][0].update(anims=[anim("anim/spin", speed=10)] * 4), with_anims))
    case("bad/scene-anim-unknown.matte", "newer", "unknown_animation", "An animation this version doesn't have (anim/bounce).",
         edited(lambda s: s["pieces"][0].update(anims=[anim("anim/bounce", height=1)]), with_anims))
    case("bad/scene-anim-param-unknown.matte", "newer", "unknown_param", "An animation parameter this version doesn't have (spin \"axis\").",
         edited(lambda s: s["pieces"][0].update(anims=[anim("anim/spin", axis=1)]), with_anims))
    case("bad/scene-anim-param-out-of-range.matte", "invalid", "param_out_of_range", "Float height 10.5 (range 0-10).",
         edited(lambda s: s["pieces"][0].update(anims=[anim("anim/float", height=10.5, period=6, phase=0)]), with_anims))
    case("bad/scene-anim-param-below-float32-min.matte", "invalid", "param_out_of_range",
         "Pulse period 0.1999: below the minimum 0.2 also as float32.",
         edited(lambda s: s["pieces"][0].update(anims=[anim("anim/pulse", amount=0.08, period=0.1999, phase=0)]), with_anims))
    case("bad/scene-anim-param-not-number.matte", "invalid", "param_not_number", "Spin speed written as a string.",
         edited(lambda s: s["pieces"][0].update(anims=[anim("anim/spin", speed="10")]), with_anims))
    case("bad/scene-anim-missing-params.matte", "invalid", "anim_incomplete", "An animation without params.",
         edited(lambda s: s["pieces"][0].update(anims=[{"id": "anim/spin"}]), with_anims))
    case("bad/scene-anim-missing-id.matte", "invalid", "anim_incomplete", "An animation without id.",
         edited(lambda s: s["pieces"][0].update(anims=[{"params": {"speed": 10}}]), with_anims))
    case("bad/scene-anim-unknown-field.matte", "invalid", "unknown_field", "An animation field this format doesn't have (\"enabled\").",
         edited(lambda s: s["pieces"][0]["anims"][0].update(enabled=True), with_anims))

    # ----- quirks: what the C# code does today, where that looks debatable (see README) -----
    q = "Current C# behaviour; may change (see README, Known quirks)."
    case("quirks/fov-above-max.matte", "ok", "fov_clamped", "Camera fov 500: accepted and clamped to 90 (no range check, only > 0).",
         edited(lambda s: s["camera"].update(fov=500)), facts(pieces=4, cameraFov=90), note=q)
    case("quirks/fov-below-min.matte", "ok", "fov_clamped", "Camera fov 1: accepted and clamped to 15.",
         edited(lambda s: s["camera"].update(fov=1)), facts(pieces=4, cameraFov=15), note=q)
    case("quirks/format1-with-anims.matte", "ok", "format1_with_anims", "Format 1 (no animations) but a piece has one: accepted.",
         matte(scene([piece(anims=[anim("anim/spin", speed=10)])], fmt=1)), facts(pieces=1, anims=1), note=q)
    case("quirks/no-pieces-field.matte", "ok", "pieces_missing", "No \"pieces\" field at all: accepted as an empty scene.",
         edited(lambda s: s.pop("pieces")), facts(), note=q)
    case("quirks/number-leading-zero.matte", "ok", "json_leading_zero", "A number written 070 (not valid JSON): accepted as 70.",
         broken(b"[-20,-4,70]", b"[-20,-4,070]"), facts(pieces=4, cameraFov=48), note=q)
    case("quirks/number-trailing-dot.matte", "ok", "json_trailing_dot", "A number written 1. (not valid JSON): accepted as 1.",
         broken(b'"scale":1.5', b'"scale":1.'), facts(pieces=4, cameraFov=48), note=q)
    case("quirks/future-format-new-field.matte", "invalid", "unknown_field_before_format",
         "Format 3 with a new top-level field: unknown fields are checked before the format, so it says invalid, not newer.",
         edited(lambda s: s.update(format=3, person={"position": [0, 0, -3]})), note=q)
    case("quirks/float32-coordinate.matte", "ok", "float32_rounding",
         "A coordinate of 100000.001: over the limit as a double, but read as float32 it is exactly 100000, so accepted.",
         edited(lambda s: s["pieces"][0].update(position=[0, 0, 100000.001])), facts(pieces=4, cameraFov=48), note=q)
    case("quirks/float32-overflow-rotation.matte", "invalid", "float32_overflow",
         "A rotation of 1e39: a finite double but infinite as float32, so invalid.",
         edited(lambda s: s["pieces"][0].update(rotation=[0, 1e39, 0])), note=q)
    case("quirks/huge-rotation.matte", "ok", "rotation_unbounded", "A rotation of 1e30 degrees: rotations have no range check.",
         edited(lambda s: s["pieces"][0].update(rotation=[0, 1e30, 0])), facts(pieces=4, cameraFov=48), note=q)
    case("quirks/scale-rounds-to-zero.matte", "ok", "scale_rounds_to_zero", "A piece with scale 0.004: > 0, so accepted, then rounded to 0.",
         edited(lambda s: s["pieces"][0].update(scale=0.004)), facts(pieces=4, cameraFov=48), note=q)
    header_only = THUMB[:33] + b"not really png data after the header"
    case("quirks/thumbnail-header-only.matte", "ok", "png_header_only",
         "A thumbnail with a valid PNG signature and IHDR (480x270) followed by garbage: only the header is checked.",
         matte(thumb=header_only), facts(pieces=4, cameraFov=48), note=q)

    # ----- signed: Workshop signatures, checked trusting only the TEST keys of signed/test-keys.json -----
    sk = "signed/test-keys.json"
    case("signed/signed.matte", "ok", "signed", "Four parts: the three of today plus signature (Ed25519 over the manifest.json bytes).",
         signed(), facts("Islands at sunset", 4, cameraFov=48), trusted_keys=sk)
    case("signed/bad-signature.matte", "invalid", "bad_signature", "The signature has one bit flipped.",
         signed(signature_edit=lambda s: s[:40] + bytes([s[40] ^ 1]) + s[41:]), trusted_keys=sk)
    case("signed/untrusted-key.matte", "invalid", "untrusted_key", "Signed with a key that is not in the trusted list.",
         signed(seed=OTHER_SEED), trusted_keys=sk)
    case("signed/manifest-changed.matte", "invalid", "signature_mismatch", "The manifest title was changed after signing.",
         signed(manifest_edit_after=lambda m: replace_once(m, b"Islands at sunset", b"Islands at sunrise")), trusted_keys=sk)
    case("signed/signature-wrong-length.matte", "invalid", "signature_length", "The signature is 63 bytes instead of 64.",
         signed(signature_edit=lambda s: s[:63]), trusted_keys=sk)
    case("signed/scene-changed.matte", "invalid", "hash_mismatch",
         "The signature and manifest are intact but scene.json was changed after signing: its hash no longer matches.",
         signed(scene_edit_after=lambda b: replace_once(b, b'"fov":48', b'"fov":49')), trusted_keys=sk)


def test_keys():
    keys = {
        "warning": "TEST KEYS FOR THE CORPUS ONLY. Derived from public strings in generate.py: anyone can sign with them. "
                   "Never put them in a real build.",
        "algorithm": "Ed25519 (RFC 8032) over the exact bytes of manifest.json; the signature is the 64-byte entry 'signature'.",
        "trusted": [{"name": "corpus-test", "seed": TEST_SEED.hex(), "publicKey": ed25519_public(TEST_SEED).hex()}],
        "untrusted": [{"name": "corpus-other", "seed": OTHER_SEED.hex(), "publicKey": ed25519_public(OTHER_SEED).hex()}],
    }
    return (json.dumps(keys, indent=2) + "\n").encode("utf-8")


def expected():
    doc = {
        "corpus": 1,
        "about": "One entry per file. expect: ok, or the error code (MattePackage.Problem in snake_case). "
                 "alsoAccepted: other codes that are also right. pending: not checked yet (feature not implemented). "
                 "trustedKeys: a signed file, loaded trusting only the 'trusted' keys of that file (TEST keys). "
                 "facts: what a good file must read as. See README.md.",
        "codes": {
            "ok": "The file is accepted.",
            "invalid": "Not a .matte, or broken or tampered with (MattePackage.Problem.Invalid).",
            "too_big": "Over a size limit (MattePackage.Problem.TooBig).",
            "newer": "Made with a newer version: format, piece, animation, parameter or environment unknown (MattePackage.Problem.Newer).",
        },
        "cases": [entry for entry, _ in CASES],
    }
    return (json.dumps(doc, indent=2, ensure_ascii=True) + "\n").encode("utf-8")


def outputs():
    _self_test_ed25519()
    CASES.clear()
    build_cases()
    files = {}
    for entry, data in CASES:
        if entry["file"] in files:
            raise AssertionError("two cases write " + entry["file"])
        if entry["expect"] == "ok" and len(data) > MAX_PACKAGE:
            raise AssertionError(entry["file"] + " is a good file over the package limit")
        files[entry["file"]] = data
    files["expected.json"] = expected()
    files["signed/test-keys.json"] = test_keys()
    return files


def main():
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("--check", action="store_true", help="compare with the files on disk instead of writing")
    args = parser.parse_args()
    files = outputs()
    groups = sorted({path.split("/")[0] for path in files if "/" in path})
    stray = []
    for group in groups:
        folder = os.path.join(HERE, group)
        if os.path.isdir(folder):
            stray += [group + "/" + name for name in sorted(os.listdir(folder))
                      if name.endswith(".matte") and group + "/" + name not in files]
    if args.check:
        different = []
        for path, data in sorted(files.items()):
            full = os.path.join(HERE, *path.split("/"))
            if not os.path.exists(full) or open(full, "rb").read() != data:
                different.append(path)
        for path in different + stray:
            print("differs: " + path)
        print("%d files, %d differ" % (len(files), len(different) + len(stray)))
        return 1 if different or stray else 0
    written = 0
    for path, data in sorted(files.items()):
        full = os.path.join(HERE, *path.split("/"))
        os.makedirs(os.path.dirname(full), exist_ok=True)
        if not os.path.exists(full) or open(full, "rb").read() != data:
            with open(full, "wb") as f:
                f.write(data)
            written += 1
    for path in stray:
        os.remove(os.path.join(HERE, *path.split("/")))
    print("%d files, %d written, %d removed" % (len(files), written, len(stray)))
    return 0


if __name__ == "__main__":
    sys.exit(main())
