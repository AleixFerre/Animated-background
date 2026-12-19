"""Stylised floating islands built from chunky convex rock blocks (headless Blender).

blender -b --python kit.py -- <fbx_out_dir> <preview_dir> [names...]

Each island: grass cap slabs (rounded, overhanging lip) on rock cores, a ring of bevelled
convex rock columns stacked in strata around every tier rim, a tapering underside of chunks,
stream / pool channels cut with exact booleans, water surfaces, stones, and the empties the
Unity builder reads (Lip_<name>_L/R/F, <name>_Base, TreeSpot_i, BushSpot_i).
Output contract with Editor/FloatingIslandsSceneBuilder.cs: objects Rock, Grass, Stones, Water;
materials Rock, Grass, Stone, Water; sRGB corner colours with AO in alpha.
"""
import bpy, bmesh, sys, os, math, time
import numpy as np
from mathutils import Vector, geometry
from mathutils.bvhtree import BVHTree

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import sdf as S  # noqa: E402  (hash / noise / polyline helpers)
from island import Outline  # noqa: E402

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = argv[0] if argv else os.path.join(HERE, "out")
PREV = argv[1] if len(argv) > 1 else os.path.join(HERE, "prev")
NAMES = argv[2:] if len(argv) > 2 else ["Island_Big", "Island_Right", "Island_Top", "IslandDebris"]
os.makedirs(OUT, exist_ok=True); os.makedirs(PREV, exist_ok=True)


def hexc(h):
    h = h.lstrip("#")
    return np.array([int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)])


def mix(a, b, t):
    t = np.asarray(t, float)
    if t.ndim:
        t = t[..., None]
    return a + (b - a) * t


PAL = dict(
    rock_sand=hexc("#ecbd8c"), rock_dust=hexc("#bf7a72"),
    rock=[hexc("#d98a52"), hexc("#e29a5e"), hexc("#c4703f"), hexc("#e8ab70"), hexc("#d4905c"), hexc("#bb6a45")],
    rock_top=hexc("#f2c189"), rock_edge=hexc("#fcd9a6"), rock_crack=hexc("#8c5458"),
    rock_low=hexc("#b4705e"), rock_bottom=hexc("#80546a"),
    moss=hexc("#8cc45c"),
    grass_a=hexc("#6aae55"), grass_b=hexc("#93c463"), grass_dark=hexc("#4f9449"), grass_lip=hexc("#b2d475"), grass_side=hexc("#578f4a"),
    earth=hexc("#a8694c"), bed=hexc("#7c8f8a"),
    stone=[hexc("#7a8db3"), hexc("#8798bc"), hexc("#6f82a8")], stone_top=hexc("#a3b4d2"),
)


# ============================================================ 2D outlines

class Region:
    """Signed distance in the plane (negative inside) built from Outlines."""

    def __init__(self, fn, center):
        self.fn = fn; self.center = np.asarray(center, float)

    def d(self, x, y):
        return self.fn(np.asarray(x, float), np.asarray(y, float))


def rim(region, spacing=0.55, rmax=30.0, nang=720):
    """Closed CCW polygon of the region's boundary (ray-marched from its centre)."""
    ang = np.linspace(0, 2 * np.pi, nang, endpoint=False)
    r = np.arange(0.02, rmax, 0.03)
    X = region.center[0] + r[:, None] * np.cos(ang)[None]
    Y = region.center[1] + r[:, None] * np.sin(ang)[None]
    D = region.d(X, Y)
    out = D > 0
    first = np.where(out.any(0), out.argmax(0), len(r) - 1)
    rr = r[np.maximum(first - 1, 0)] + 0.015
    P = region.center + np.stack([rr * np.cos(ang), rr * np.sin(ang)], 1)
    # light smoothing of the ray-march staircase, then even resampling
    for _ in range(2):
        P = 0.25 * np.roll(P, 1, 0) + 0.5 * P + 0.25 * np.roll(P, -1, 0)
    seg = np.linalg.norm(np.roll(P, -1, 0) - P, axis=1)
    s = np.concatenate([[0], np.cumsum(seg)])
    L = s[-1]
    n = max(12, int(round(L / spacing)))
    t = np.linspace(0, L, n, endpoint=False)
    Pc = np.vstack([P, P[:1]])
    x = np.interp(t, s, Pc[:, 0]); y = np.interp(t, s, Pc[:, 1])
    return np.stack([x, y], 1)


def rings_at(region, offsets, nang=None, rmax=30.0):
    """Boundaries of the region grown by each offset (d - off = 0), sampled on the same rays
    from the region's centre, so ring i of one offset matches ring i of another (no
    self-intersection where a normal offset would fold in concave parts)."""
    if nang is None:
        nang = max(48, int(2 * np.pi * 9.0 / 0.5))
    ang = np.linspace(0, 2 * np.pi, nang, endpoint=False)
    r = np.arange(0.02, rmax, 0.02)
    X = region.center[0] + r[:, None] * np.cos(ang)[None]
    Y = region.center[1] + r[:, None] * np.sin(ang)[None]
    D = region.d(X, Y)
    out = []
    for off in offsets:
        o = (D - off) > 0
        first = np.where(o.any(0), o.argmax(0), len(r) - 1)
        i0 = np.maximum(first - 1, 0)
        d0 = D[i0, np.arange(nang)] - off; d1 = D[first, np.arange(nang)] - off
        t = np.clip(d0 / np.where(np.abs(d0 - d1) < 1e-9, -1e-9, d0 - d1), 0, 1)
        rr = r[i0] + t * (r[first] - r[i0])
        for _ in range(2):
            rr = 0.25 * np.roll(rr, 1) + 0.5 * rr + 0.25 * np.roll(rr, -1)
        out.append(region.center + np.stack([rr * np.cos(ang), rr * np.sin(ang)], 1))
    return out


def tri_fill(P, z, flip=False):
    pts = [Vector((float(x), float(y))) for x, y in P]
    n = len(P)
    res = geometry.delaunay_2d_cdt(pts, [(i, (i + 1) % n) for i in range(n)], [list(range(n))], 1, 1e-6, True)
    vmap = {}
    for oi, origs in enumerate(res[3]):
        for o in origs:
            vmap[oi] = o
    faces = []
    for f in res[2]:
        if all(i in vmap for i in f):
            ff = [vmap[i] for i in f]
            faces.append(ff[::-1] if flip else ff)
    return faces


def normals2(P):
    t = np.roll(P, -1, 0) - np.roll(P, 1, 0)
    t /= np.linalg.norm(t, axis=1)[:, None]
    return np.stack([t[:, 1], -t[:, 0]], 1)  # outward for CCW


# ============================================================ mesh accumulation

class Acc:
    """Accumulates polygons for one object; per-face tags for painting."""

    def __init__(self):
        self.V = []; self.F = []; self.tag = []

    def add(self, verts, faces, tag):
        off = len(self.V)
        self.V.extend([tuple(map(float, v)) for v in verts])
        for f in faces:
            self.F.append([i + off for i in f]); self.tag.append(tag)


def bm_from(verts, faces):
    bm = bmesh.new()
    vs = [bm.verts.new(v) for v in verts]
    for f in faces:
        try:
            bm.faces.new([vs[i] for i in f])
        except ValueError:
            pass
    return bm


def hull_chunk(points, bevel=0.09, dissolve=6.0):
    """Convex hull of points -> clean planar facets with a small bevel on every edge.
    Returns (verts, faces, bevel_face_flags)."""
    bm = bmesh.new()
    for p in points:
        bm.verts.new(p)
    res = bmesh.ops.convex_hull(bm, input=bm.verts)
    for g in res.get("geom_interior", []):
        if isinstance(g, bmesh.types.BMVert):
            bm.verts.remove(g)
    bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(dissolve), verts=list(bm.verts), edges=list(bm.edges))
    for f in bm.faces:
        f.tag = False
    bevel_faces = set()
    if bevel > 0:
        r = bmesh.ops.bevel(bm, geom=list(bm.edges) + list(bm.verts), offset=bevel, offset_type='OFFSET',
                            segments=1, profile=0.5, affect='EDGES', clamp_overlap=True)
        bevel_faces = set(r["faces"])
    bm.verts.ensure_lookup_table()
    verts = [v.co.copy() for v in bm.verts]
    faces = []; flags = []
    for f in bm.faces:
        faces.append([v.index for v in f.verts]); flags.append(f in bevel_faces)
    bm.free()
    return verts, faces, flags


# ============================================================ caps (grass slabs)

def cap_solid(region, ztop, bump, thick=0.45, overhang=0.24, spacing=1.1, seed=0, nang=None):
    """Grass slab over a region: flat-ish top with gentle swells, a rounded lip that overhangs
    the rim. Returns (verts, faces, kinds) with kinds 'top'|'lip'|'bottom'."""
    offs = [-0.32, overhang * 0.55, overhang, overhang * 0.75, -0.4]
    dz = [0.0, -0.05, -0.16, -0.3, -thick]
    R = rings_at(region, offs, nang=nang)
    inner = R[0]; n_ring = len(inner)
    lo = inner.min(0); hi = inner.max(0)
    gx, gy = np.meshgrid(np.arange(lo[0], hi[0], spacing), np.arange(lo[1], hi[1], spacing))
    G = np.stack([gx.ravel(), gy.ravel()], 1)
    idx = np.arange(len(G))
    G = G + (np.stack([S.hash_f(idx, None, None, seed), S.hash_f(idx, None, None, seed + 1)], 1) - 0.5) * spacing * 0.6
    G = G[region.d(G[:, 0], G[:, 1]) < -0.32 - 0.6]
    pts2 = [Vector((float(x), float(y))) for x, y in np.vstack([inner, G])]
    edges = [(i, (i + 1) % n_ring) for i in range(n_ring)]
    out = geometry.delaunay_2d_cdt(pts2, edges, [list(range(n_ring))], 1, 1e-5, True)
    cv, cf, orig_v = out[0], out[2], out[3]
    ring_out = {}
    for oi, origs in enumerate(orig_v):
        for o in origs:
            if o < n_ring:
                ring_out[o] = oi
    CV = np.array([[v.x, v.y] for v in cv])
    dist_in = np.clip(-(region.d(CV[:, 0], CV[:, 1]) + 0.32) / 2.5, 0, 1)
    ZT = ztop + bump(CV[:, 0], CV[:, 1]) * dist_in
    verts = [(CV[i, 0], CV[i, 1], ZT[i]) for i in range(len(CV))]
    faces = [list(f) for f in cf]
    kinds = ["top"] * len(faces)
    ring_idx = [[ring_out[i] for i in range(n_ring)]]
    for Rk, z in zip(R[1:], dz[1:]):
        base = len(verts)
        verts.extend([(q[0], q[1], ztop + z) for q in Rk])
        ring_idx.append(list(range(base, base + n_ring)))
    for a, b in zip(ring_idx[:-1], ring_idx[1:]):
        for i in range(n_ring):
            j = (i + 1) % n_ring
            faces.append([a[i], b[i], b[j], a[j]]); kinds.append("lip")
    last = ring_idx[-1]
    for f in tri_fill(R[-1], 0, flip=True):
        faces.append([last[i] for i in f]); kinds.append("bottom")
    return verts, faces, kinds


def prism_solid(P, ztop, zbot):
    """Extruded polygon (hidden core that the channels cut into)."""
    n = len(P)
    verts = [(p[0], p[1], ztop) for p in P] + [(p[0], p[1], zbot) for p in P]
    faces = [f for f in tri_fill(P, 0)] + [[n + i for i in f] for f in tri_fill(P, 0, flip=True)]
    for i in range(n):
        j = (i + 1) % n
        faces.append([i, n + i, n + j, j][::-1])
    return verts, faces


# ============================================================ rock columns

def columns_for(tier, others, rng, under_z, cell=(1.9, 3.1)):
    """Bevelled convex columns around a tier's rim, stacked in strata down to the ground below
    (a lower tier's surface) or to `under_z` (where the underside begins)."""
    P = tier["rim"]; N = normals2(P)
    seg = np.linalg.norm(np.roll(P, -1, 0) - P, axis=1)
    s = np.concatenate([[0], np.cumsum(seg)]); L = s[-1]
    chunks = []
    pos = rng.uniform(0, 1.0)
    while pos < L - 0.3:
        w = rng.uniform(*cell)
        a, b = pos, min(pos + w, L)
        pos = b - rng.uniform(0.15, 0.35)  # slight overlap
        mid = 0.5 * (a + b)
        i_mid = int(np.searchsorted(s, mid)) % len(P)
        pm = P[i_mid]; nm = N[i_mid]
        # hidden under a higher tier? skip
        hidden = False
        p_in = pm - nm * 0.8
        for o in others:
            if o["ztop"] > tier["ztop"] and o["region"].d(p_in[0], p_in[1]) < -0.3:
                hidden = True
        if hidden:
            continue
        # bottom: the surface of a lower tier just outside, else the underside start
        zb = under_z - rng.uniform(0.4, 1.2)
        q = pm + nm * 1.0
        for o in others:
            if o["ztop"] < tier["ztop"] and o["region"].d(q[0], q[1]) < -0.2:
                zb = max(zb, o["ztop"] - 0.9)
        ztop = tier["ztop"] - tier["cap"] + 0.05
        ledge = rng.uniform() < 0.28
        out0 = rng.uniform(-0.05, 0.35)
        if ledge:
            ztop = tier["ztop"] - rng.uniform(0.7, 1.6)
            out0 = rng.uniform(0.45, 0.95)
        # stack strata from top to bottom
        z = ztop
        k = 0
        while z > zb + 0.3:
            h = rng.uniform(1.2, 3.4) if k else rng.uniform(1.5, 4.0)
            z1 = max(zb, z - h)
            if z - z1 < 0.8 and k:
                break
            out = out0 + (rng.uniform(-0.45, 0.35) if k else 0.0) - 0.08 * k
            lean = rng.uniform(-0.45, 0.3)
            depth = rng.uniform(1.6, 2.6)
            idx = [int(np.searchsorted(s, t)) % len(P) for t in np.linspace(a, b, 4)]
            pts = []
            for jj, ii in enumerate(idx):
                p = P[ii]; n = N[ii]
                bulge = (0.28 if jj in (1, 2) else 0.0) * rng.uniform(0.2, 1.4)
                for zz, extra in ((z + 0.02, lean), (z1, 0.0)):
                    o = out + bulge + extra + rng.uniform(-0.08, 0.08)
                    q2 = p + n * o
                    pts.append((q2[0], q2[1], zz + rng.uniform(-0.12, 0.12) * (zz != z + 0.02)))
                inner = p - n * depth
                pts.append((inner[0], inner[1], z)); pts.append((inner[0], inner[1], z1))
            chunks.append(dict(pts=pts, zmid=0.5 * (z + z1), ledge=ledge and k == 0, top=z))
            z = z1 + rng.uniform(0.0, 0.25)
            k += 1
    return chunks


def underside_chunks(region_rim, z0, ztip, rng, tip_off=(0.0, 0.0), layers=5):
    """Tapering inverted mass of chunks under the island: rings shrinking to a tip."""
    P = region_rim; c = P.mean(0)
    chunks = []
    R = P - c
    for k in range(layers):
        t0 = k / layers; t1 = (k + 1) / layers
        za = z0 + (ztip - z0) * t0 ** 1.15; zb = z0 + (ztip - z0) * t1 ** 1.15
        fa = (1 - t0) ** 0.85 * 1.0; fb = max((1 - t1) ** 0.85 * 1.0, 0.05)
        ca = c + np.array(tip_off) * t0; cb = c + np.array(tip_off) * t1
        nseg = max(3, int(len(P) * fa / 5))
        starts = np.sort(rng.uniform(0, len(P), nseg)).astype(int)
        for i in range(nseg):
            i0 = starts[i]; i1 = starts[(i + 1) % nseg] + (len(P) if i == nseg - 1 else 0)
            idx = [int(x) % len(P) for x in np.linspace(i0, i1 + 2, 4)]
            pts = []
            for ii in idx:
                ra = ca + R[ii] * fa * rng.uniform(0.95, 1.06)
                rb = cb + R[ii] * fb * rng.uniform(0.85, 1.1)
                pts.append((ra[0], ra[1], za + 0.25))
                pts.append((rb[0], rb[1], zb - rng.uniform(0.1, 0.5)))
            mid = ca + (R[idx[1]] + R[idx[2]]) * 0.5 * fa * 0.25
            pts.append((mid[0], mid[1], za + 0.25)); pts.append((cb[0], cb[1], zb))
            chunks.append(dict(pts=pts, zmid=0.5 * (za + zb), ledge=False, top=za))
    # tip
    cb = c + np.array(tip_off)
    tip = [(cb[0] + rng.uniform(-0.6, 0.6), cb[1] + rng.uniform(-0.6, 0.6), ztip - 1.2)]
    zb = z0 + (ztip - z0) * ((layers - 1) / layers) ** 1.15
    for a in np.linspace(0, 2 * np.pi, 6, endpoint=False):
        rr = 1.4 * rng.uniform(0.7, 1.2)
        tip.append((cb[0] + rr * np.cos(a), cb[1] + rr * np.sin(a), zb + 0.4))
    chunks.append(dict(pts=tip, zmid=ztip, ledge=False, top=zb))
    return chunks


def hanging_chunk(cx, cy, r, ztop, zbot, rng):
    pts = []
    for a in np.linspace(0, 2 * np.pi, 6, endpoint=False):
        rr = r * rng.uniform(0.8, 1.15)
        pts.append((cx + rr * np.cos(a), cy + rr * np.sin(a), ztop))
        rb = rr * rng.uniform(0.25, 0.45)
        pts.append((cx + rb * np.cos(a + 0.4), cy + rb * np.sin(a + 0.4), zbot + 0.5 * (zbot - ztop) * 0.1))
    pts.append((cx + rng.uniform(-0.3, 0.3), cy + rng.uniform(-0.3, 0.3), zbot))
    return dict(pts=pts, zmid=0.5 * (ztop + zbot), ledge=False, top=ztop)


# ============================================================ channel cutters

def channel_cutter(pts, width, bed, ztop_cut, extend=3.0, bank=0.55, step=0.35, grow=0.0):
    """Closed swept trapezoid along a polyline (+ `extend` m past its end), `grow` m wider and deeper."""
    pts = np.asarray(pts, float)
    d_end = pts[-1] - pts[-2]; d_end /= np.linalg.norm(d_end)
    d0 = pts[1] - pts[0]; d0 /= np.linalg.norm(d0)
    P = np.vstack([pts[0] - d0 * 0.6, pts, pts[-1] + d_end * extend])
    L = S.polyline_length(P)
    ss = np.append(np.arange(0, L, step), L)
    bedz = np.interp(ss, [0, L], [bed[0], bed[1]]) if isinstance(bed, tuple) else np.full(len(ss), bed)
    hw = width * 0.5 + grow
    bedz = bedz - grow
    rings = []
    for s, bz in zip(ss, bedz):
        p, t = S.polyline_point(P, s)
        n = np.array([-t[1], t[0]])
        sec = [(-hw - bank * 2.2, ztop_cut), (-hw, bz + 0.25), (-hw + 0.35, bz), (hw - 0.35, bz), (hw, bz + 0.25), (hw + bank * 2.2, ztop_cut)]
        rings.append([(p[0] + n[0] * a, p[1] + n[1] * a, z) for a, z in sec])
    verts = [v for r in rings for v in r]
    m = len(rings[0]); faces = []
    for i in range(len(rings) - 1):
        for j in range(m):
            a = i * m + j; b = i * m + (j + 1) % m
            faces.append([a, a + m, b + m, b])
    faces.append(list(range(m))[::-1]); faces.append([len(rings) * m - m + j for j in range(m)])
    return verts, faces


def pool_cutter(c, r, bed, ztop_cut, seed, n=28, flare=0.9, grow=0.0):
    verts = []
    r = r + grow; bed = bed - grow
    for k, (rad, z) in enumerate(((r * 0.7, bed), (r, bed + 0.3), (r + flare, ztop_cut))):
        for i in range(n):
            a = 2 * np.pi * i / n
            w = 1 + 0.1 * S.vnoise2(np.array(np.cos(a) * 1.5), np.array(np.sin(a) * 1.5), seed)
            verts.append((c[0] + rad * w * np.cos(a), c[1] + rad * w * np.sin(a), z))
    faces = [list(range(n))[::-1]]
    for k in range(2):
        for i in range(n):
            j = (i + 1) % n
            faces.append([k * n + i, k * n + j, (k + 1) * n + j, (k + 1) * n + i])
    faces.append([2 * n + i for i in range(n)])
    return verts, faces


# ============================================================ blender objects

def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def material(name, rgb):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.diffuse_color = (*rgb, 1)
    return m


def obj_from(name, verts, faces, mat=None, solid=True):
    me = bpy.data.meshes.new(name)
    me.from_pydata([tuple(v) for v in verts], [], [list(f) for f in faces])
    me.validate(clean_customdata=False)
    if solid:
        bm = bmesh.new(); bm.from_mesh(me)
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-4)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    if mat:
        me.materials.append(mat)
    return o


def apply_boolean(target, cutter, op='DIFFERENCE'):
    before = len(target.data.polygons)
    for solver in ('EXACT', 'FLOAT'):
        mod = target.modifiers.new("b", 'BOOLEAN')
        mod.operation = op; mod.solver = solver; mod.object = cutter
        dg = bpy.context.evaluated_depsgraph_get()
        ev = target.evaluated_get(dg)
        me = bpy.data.meshes.new_from_object(ev)
        target.modifiers.remove(mod)
        if len(me.polygons) and len(me.polygons) != before:
            old = target.data; target.data = me; bpy.data.meshes.remove(old)
            return True
        bpy.data.meshes.remove(me)
    print("  boolean changed nothing:", target.name)
    return False


def bbox_overlap(o, cutter_bb):
    vs = np.array([v.co[:] for v in o.data.vertices])
    lo = vs.min(0); hi = vs.max(0)
    return np.all(lo <= cutter_bb[1]) and np.all(hi >= cutter_bb[0])


def empty(name, loc, scale=1.0, parent=None):
    e = bpy.data.objects.new(name, None)
    e.location = tuple(float(v) for v in loc)
    e.scale = (scale, scale, scale)
    e.empty_display_size = 0.3
    bpy.context.scene.collection.objects.link(e)
    if parent is not None:
        e.parent = parent
    return e


def join(objs, name):
    objs = [o for o in objs if o is not None]
    bm = bmesh.new()
    for o in objs:
        bm.from_mesh(o.data)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me); bm.free()
    mats = objs[0].data.materials[:] if objs else []
    for o in objs:
        bpy.data.objects.remove(o)
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    for m in mats:
        me.materials.append(m)
    return ob


def set_shading(o, angle=48.0):
    bm = bmesh.new(); bm.from_mesh(o.data)
    for f in bm.faces:
        f.smooth = True
    for e in bm.edges:
        if len(e.link_faces) == 2:
            e.smooth = e.calc_face_angle(0) < math.radians(angle)
        else:
            e.smooth = False
    bm.to_mesh(o.data); bm.free()


# ============================================================ painting

def ao_per_vertex(o, bvh, rays=14, dist=2.6, seed=0):
    me = o.data
    n = len(me.vertices)
    co = np.zeros(n * 3); me.vertices.foreach_get("co", co); co = co.reshape(-1, 3)
    nr = np.zeros(n * 3); me.vertices.foreach_get("normal", nr); nr = nr.reshape(-1, 3)
    rng = np.random.default_rng(seed)
    D = rng.normal(size=(rays, 3)); D /= np.linalg.norm(D, axis=1)[:, None]
    ao = np.ones(n)
    for i in range(n):
        nn = nr[i]; p = Vector(co[i] + nn * 0.04)
        hit = 0.0; tot = 0.0
        for d in D:
            if d @ nn < 0:
                d = -d
            w = d @ nn
            r = bvh.ray_cast(p, Vector(d), dist)
            tot += w
            if r[0] is not None:
                hit += w * (1 - r[3] / dist) ** 0.5
        ao[i] = 1 - hit / max(tot, 1e-6)
    return ao


def paint(o, face_rgb_fn, ao):
    """face_rgb_fn(face_index, poly) -> rgb for each corner (array (k,3)) ; alpha = AO."""
    me = o.data
    cols = np.zeros((len(me.loops), 4))
    for p in me.polygons:
        rgb = face_rgb_fn(p)
        for k, li in enumerate(p.loop_indices):
            vi = me.loops[li].vertex_index
            cols[li, :3] = rgb[k] if np.ndim(rgb) == 2 else rgb
            cols[li, 3] = ao[vi]
    ca = me.color_attributes.new("Col", 'BYTE_COLOR', 'CORNER')
    ca.data.foreach_set("color_srgb", np.clip(cols, 0, 1).astype(np.float32).ravel())


# ============================================================ water

def ribbon(pts, width, level, pre=0.0, step=0.3, extra=0.45, taper_end=0.0):
    """Water strip `extra` m wider each side (under the banks); with `taper_end` the extra
    narrows to nothing over that many metres before the end (hidden under the fall there)."""
    pts = np.asarray(pts, float)
    L = S.polyline_length(pts)
    ss = np.append(np.arange(-pre, L, step), L)
    half = width * 0.5 + extra
    acr = np.linspace(-half, half, max(3, int(round(2 * half / step)) + 1))
    V = []; UV = []
    for s in ss:
        p, t = S.polyline_point(pts, max(0.0, min(L, s)))
        if s < 0:
            p = pts[0] + (pts[1] - pts[0]) / np.linalg.norm(pts[1] - pts[0]) * s
        n = np.array([-t[1], t[0]])
        z = level[0] + (level[1] - level[0]) * np.clip(s / L, 0, 1)
        g = 1.0 - S.smoothstep(L - taper_end, L, s) if taper_end > 0 else 1.0
        k = (width * 0.5 + extra * g) / half
        for a in acr:
            q = p + n * a * k
            V.append((q[0], q[1], z)); UV.append((a * k, s))
    V = np.array(V); UV = np.array(UV)
    nr = len(ss); nc = len(acr); T = []
    for i in range(nr - 1):
        for j in range(nc - 1):
            a = i * nc + j; b = a + 1; c = a + nc; d = c + 1
            T += [(a, c, b), (b, c, d)]
    return V, np.array(T), UV, L


def disk(c, r, level, step=0.3):
    rings = np.arange(0, r + 1e-6, step)
    if rings[-1] < r:
        rings = np.append(rings, r)
    V = [(c[0], c[1], level)]; T = []; prev = [0]
    for rr in rings[1:]:
        n = max(6, int(2 * np.pi * rr / step)); ring = []
        for i in range(n):
            a = 2 * np.pi * i / n
            V.append((c[0] + rr * np.cos(a), c[1] + rr * np.sin(a), level)); ring.append(len(V) - 1)
        i = j = 0; m = len(prev)
        while i < n or j < m:
            if j >= m or (i < n and (i + 0.5) / n <= (j + 0.5) / m):
                T.append((prev[j % m], ring[i % n], ring[(i + 1) % n])); i += 1
            else:
                T.append((prev[j % m], ring[i % n], prev[(j + 1) % m])); j += 1
        prev = ring
    return np.array(V), np.array(T)


# ============================================================ island assembly

def build(design):
    t0 = time.time()
    rng = np.random.default_rng(design["seed"])
    m_rock = material("Rock", PAL["rock"][0]); m_grass = material("Grass", PAL["grass_a"])
    m_stone = material("Stone", PAL["stone"][0]); m_water = material("Water", (0.5, 0.85, 0.9))
    root = empty(design["name"], (0, 0, 0))
    tiers = design["tiers"]
    for t in tiers:
        t["rim"] = rim(t["region"], spacing=0.5)

    caps = []; cores = []; rock_chunks = []  # objects
    chunk_info = []
    for ti, t in enumerate(tiers):
        bump = t.get("bump", lambda x, y: 0.0 * x)
        v, f, k = cap_solid(t["region"], t["ztop"], bump, thick=t["cap"] + 0.05, overhang=t.get("overhang", 0.24), seed=ti * 7 + design["seed"],
                            nang=t.get("nang"), spacing=t.get("spacing", 1.1))
        o = obj_from(f"Cap_{ti}", v, f, m_grass); caps.append(o)
        inner = rings_at(t["region"], [-0.45], nang=t.get("nang"))[0]
        v, f = prism_solid(inner, t["ztop"] - t["cap"] + 0.1, t.get("core_bottom", t["ztop"] - 3.0))
        cores.append(obj_from(f"Core_{ti}", v, f, m_rock))
        others = [x for x in tiers if x is not t]
        for ch in columns_for(t, others, rng, design["under_z"], cell=t.get("cell", (1.9, 3.1))):
            chunk_info.append(ch)
    under_rim = rim(design["foot"], spacing=0.8)
    for ch in underside_chunks(under_rim * 0.98 + under_rim.mean(0) * 0.02, design["under_z"] + 0.4, design["tip_z"], rng,
                               tip_off=design.get("tip_off", (0, 0)), layers=design.get("layers", 5)):
        chunk_info.append(ch)
    for (cx, cy, r, zt, zb) in design.get("hanging", []):
        chunk_info.append(hanging_chunk(cx, cy, r, zt, zb, rng))
    for i, ch in enumerate(chunk_info):
        v, f, flags = hull_chunk(ch["pts"], bevel=ch.get("bevel", design.get("bevel", 0.09)))
        o = obj_from(f"Chunk_{i}", v, f, m_rock)
        zz = np.array([p[2] for p in v]); o["z0"] = float(zz.min()); o["z1"] = float(zz.max())
        o["tone"] = int(rng.integers(0, len(PAL["rock"])))
        o["ledge"] = 1 if ch["ledge"] else 0
        rock_chunks.append(o)

    # ---- cut channels and pools
    # Each solid gets its own, slightly bigger cutter: the grass slab the exact one, rock columns
    # 5-17 cm more (staggered so neighbours differ), the hidden cores 25 cm more. With one shared
    # cutter the walls of overlapping solids came out exactly coplanar and z-fought (a crawling
    # hatch on the banks and around the pools); now the inner ones sit just behind, unseen.
    grow_of = [(o, 0.0) for o in caps] + [(o, 0.25) for o in cores] + \
              [(o, 0.05 + 0.04 * (i % 4)) for i, o in enumerate(rock_chunks)]
    for cut in design.get("cuts", []):
        cutters = {}

        def cutter_for(g):
            if g not in cutters:
                if cut["kind"] == "channel":
                    v, f = channel_cutter(cut["pts"], cut["width"], cut["bed"], cut["ztop"], extend=cut.get("extend", 3.0), grow=g)
                else:
                    v, f = pool_cutter(cut["c"], cut["r"], cut["bed"], cut["ztop"], seed=cut.get("seed", 1),
                                       flare=cut.get("flare", 0.9), grow=g)
                vs = np.array(v)
                cutters[g] = (obj_from("Cutter", v, f), (vs.min(0) - 0.1, vs.max(0) + 0.1))
            return cutters[g]
        for o, g in grow_of:
            cutter, bb = cutter_for(g)
            if bbox_overlap(o, bb):
                apply_boolean(o, cutter)
        for cutter, _ in cutters.values():
            bpy.data.objects.remove(cutter)

    # ---- per-face attributes before joining (tone, bevel, kind)
    def stamp(o, values, name, dtype='INT'):
        a = o.data.attributes.new(name, dtype, 'FACE')
        a.data.foreach_set("value", values)

    for o in rock_chunks:
        n = len(o.data.polygons)
        stamp(o, [o["tone"]] * n, "tone"); stamp(o, [o["ledge"]] * n, "ledge")
        # bevel faces: after a boolean the flag list no longer matches; detect by area instead
        areas = np.array([p.area for p in o.data.polygons])
        stamp(o, [1 if a < 0.12 else 0 for a in areas], "bev")
        stamp(o, [o["z0"]] * n, "z0", 'FLOAT'); stamp(o, [o["z1"]] * n, "z1", 'FLOAT')
    for o in cores:
        n = len(o.data.polygons)
        stamp(o, [0] * n, "tone"); stamp(o, [0] * n, "ledge"); stamp(o, [0] * n, "bev")
        zz = [v.co.z for v in o.data.vertices]
        stamp(o, [min(zz)] * n, "z0", 'FLOAT'); stamp(o, [max(zz)] * n, "z1", 'FLOAT')
    rock = join(rock_chunks + cores, "Rock")
    grass = join(caps, "Grass")
    set_shading(rock, 50.0); set_shading(grass, 70.0)
    rock.parent = root; grass.parent = root

    # ---- stones
    stones = None
    sv = []; sf = []; so = []
    bvh_g = BVHTree.FromObject(grass, bpy.context.evaluated_depsgraph_get())

    def ground(x, y):
        r = bvh_g.ray_cast(Vector((x, y, 30.0)), Vector((0, 0, -1)), 60.0)
        return None if r[0] is None else r[0].z

    for i, (x, y, s) in enumerate(design.get("boulders", [])):
        z = ground(x, y)
        if z is None:
            continue
        rr = np.random.default_rng(100 + i)
        pts = rr.normal(size=(16, 3)); pts /= np.linalg.norm(pts, axis=1)[:, None]
        pts *= np.array([1.0, 0.85, 0.7]) * s
        pts += np.array([x, y, z - 0.2 * s])
        v, f, _ = hull_chunk(pts, bevel=0.05 * s, dissolve=12)
        off = len(sv); sv.extend(v); sf.extend([[j + off for j in ff] for ff in f]); so.extend([i] * len(f))
    if sv:
        stones = obj_from("Stones", sv, sf, m_stone)
        set_shading(stones, 40.0)
        stones.parent = root

    # ---- painting
    dg = bpy.context.evaluated_depsgraph_get()
    allobj = [rock, grass] + ([stones] if stones else [])
    bm_all = bmesh.new()
    for o in allobj:
        bm_all.from_mesh(o.data)
    bvh = BVHTree.FromBMesh(bm_all); bm_all.free()

    ao_r = ao_per_vertex(rock, bvh, seed=1)
    tone = np.zeros(len(rock.data.polygons), np.int32); rock.data.attributes["tone"].data.foreach_get("value", tone)
    ledge = np.zeros(len(rock.data.polygons), np.int32); rock.data.attributes["ledge"].data.foreach_get("value", ledge)
    bev = np.zeros(len(rock.data.polygons), np.int32); rock.data.attributes["bev"].data.foreach_get("value", bev)
    cz0 = np.zeros(len(rock.data.polygons)); rock.data.attributes["z0"].data.foreach_get("value", cz0)
    cz1 = np.zeros(len(rock.data.polygons)); rock.data.attributes["z1"].data.foreach_get("value", cz1)
    zlo = design["tip_z"]; ztop_all = max(t["ztop"] for t in tiers)

    # broad patches across the island: some sandier, some dustier pink-brown (per face centre,
    # so neighbouring blocks share a patch instead of every block picking its own random tone)
    fc = np.array([p.center[:] for p in rock.data.polygons])
    patch = S.fbm3(fc[:, 0] / 5.5, fc[:, 1] / 5.5, fc[:, 2] / 3.5, 2, design["seed"] + 17)
    lo, hi = np.percentile(patch, 30), np.percentile(patch, 70)

    def rock_rgb(p):
        nz = p.normal.z
        base = PAL["rock"][tone[p.index]].copy()
        pv = patch[p.index]
        base = mix(base, PAL["rock_sand"], 0.55 * S.smoothstep(hi, hi + 0.12, pv))
        base = mix(base, PAL["rock_dust"], 0.6 * S.smoothstep(lo, lo - 0.12, pv))
        up = S.smoothstep(0.45, 0.9, nz)
        base = mix(base, PAL["rock_top"], 0.55 * up)
        if bev[p.index] and nz > 0.35:
            base = mix(base, PAL["rock_edge"], 0.6)
        down = S.smoothstep(-0.2, -0.8, nz)
        base = base * (1 - 0.14 * down)
        out = []
        for li in p.loop_indices:
            z = rock.data.vertices[rock.data.loops[li].vertex_index].co.z
            # each block lighter at its top, darker and redder at its foot (painted volume)
            rel = np.clip((z - cz0[p.index]) / max(cz1[p.index] - cz0[p.index], 0.4), 0, 1)
            c = mix(base * 0.8, base * 1.06, S.smoothstep(0.0, 0.85, rel))
            c = c * (1.0 + 0.045 * np.sin(z * 2.4 + fc[p.index, 0] * 0.35))  # faint strata
            c = mix(PAL["rock_crack"], c, 0.72 + 0.28 * S.smoothstep(0.0, 0.35, rel))
            t = np.clip((design["under_z"] - z) / max(design["under_z"] - zlo, 1), 0, 1)
            c = mix(c, PAL["rock_low"], 0.55 * np.clip(t * 1.6, 0, 1))
            c = mix(c, PAL["rock_bottom"], 0.65 * np.clip(t * 1.6 - 0.6, 0, 1))
            a = ao_r[rock.data.loops[li].vertex_index]
            c = mix(PAL["rock_crack"], c, 0.3 + 0.7 * S.smoothstep(0.3, 0.85, a))
            out.append(c)
        return np.array(out)

    paint(rock, rock_rgb, ao_r)

    ao_g = ao_per_vertex(grass, bvh, seed=2)
    gco = np.array([v.co[:] for v in grass.data.vertices])
    gnoise = S.fbm2(gco[:, 0] / 6.0, gco[:, 1] / 6.0, 2, design["seed"] + 5) + 0.35 * S.fbm2(gco[:, 0] / 2.2, gco[:, 1] / 2.2, 2, design["seed"] + 9)
    rimd = np.full(len(gco), 9.0)
    for t in tiers:
        on = np.abs(gco[:, 2] - t["ztop"]) < 0.6
        dd = -t["region"].d(gco[:, 0], gco[:, 1])
        rimd = np.where(on & (dd > -0.5), np.minimum(rimd, np.maximum(dd, 0)), rimd)
    cuts = design.get("cuts", [])

    def near_cut(x, y):
        best = 1e9
        for c in cuts:
            if c["kind"] == "channel":
                best = min(best, float(S.polyline_dist(np.array([x]), np.array([y]), np.asarray(c["pts"], float))[0]) - c["width"] * 0.5)
            else:
                best = min(best, math.hypot(x - c["c"][0], y - c["c"][1]) - c["r"])
        return best

    def grass_rgb(p):
        nz = p.normal.z
        out = []
        cx, cy, cz = p.center
        wet = near_cut(cx, cy) if cuts else 9
        for li in p.loop_indices:
            vi = grass.data.loops[li].vertex_index
            c = mix(PAL["grass_dark"], PAL["grass_a"], S.smoothstep(-0.75, -0.2, gnoise[vi]))
            c = mix(c, PAL["grass_b"], S.smoothstep(0.05, 0.6, gnoise[vi]))
            c = mix(c, PAL["grass_lip"], 0.6 * (1 - S.smoothstep(0.2, 1.4, rimd[vi])))
            if nz < 0.75:
                if wet < 1.2:
                    zl = grass.data.vertices[vi].co.z
                    ztier = min((t["ztop"] for t in tiers), key=lambda zt: abs(zt - zl))
                    c = mix(PAL["earth"], PAL["grass_side"], S.smoothstep(ztier - 0.3, ztier - 0.05, zl))
                else:
                    lipt = S.smoothstep(0.75, 0.1, nz)
                    c = mix(c, PAL["grass_lip"], 0.55 * S.smoothstep(0.75, 0.35, nz))
                    c = mix(c, PAL["grass_side"], 0.85 * S.smoothstep(0.2, -0.4, nz) * lipt)
            elif wet < 0.6:
                c = mix(c, PAL["grass_lip"], 0.35)
            c = c * (0.82 + 0.18 * S.smoothstep(0.2, 0.85, ao_g[vi]))
            out.append(c)
        return np.array(out)

    paint(grass, grass_rgb, ao_g)

    if stones:
        def stone_rgb(p):
            base = PAL["stone"][p.index % 3]
            base = mix(base, PAL["stone_top"], 0.5 * S.smoothstep(0.2, 0.7, p.normal.z))
            base = mix(base, PAL["moss"], 0.9 * S.smoothstep(0.75, 0.92, p.normal.z))
            return base * (1 - 0.2 * S.smoothstep(0.0, -0.7, p.normal.z))
        paint(stones, stone_rgb, np.ones(len(stones.data.vertices)))

    # ---- markers
    bvh_r = BVHTree.FromObject(rock, bpy.context.evaluated_depsgraph_get())
    for name, lip in design.get("lips", {}).items():
        p, flow, width, level, bed = lip
        flow = np.array([flow[0], flow[1], 0.0]); flow /= np.linalg.norm(flow)
        # outermost rock under the water: cast back towards the island just below the deepest
        # cut (solids are cut up to 0.25 m deeper than the bed, see "cut channels and pools")
        far = Vector((p[0] + flow[0] * 8, p[1] + flow[1] * 8, bed - 0.35))
        r = bvh_r.ray_cast(far, Vector(tuple(-flow)), 16.0)
        edge = np.array(r[0][:]) if r[0] is not None else np.array([p[0], p[1], bed])
        c = np.array([edge[0], edge[1], level]) + flow * 0.05
        across = np.array([flow[1], -flow[0], 0.0])
        empty(f"Lip_{name}_L", c - across * width * 0.5, parent=root)
        empty(f"Lip_{name}_R", c + across * width * 0.5, parent=root)
        empty(f"Lip_{name}_F", c + flow, parent=root)
        design.setdefault("_lip_out", {})[name] = c
    # ---- water
    if design.get("water"):
        allV = []; allT = []; allC = []; allUV = []; off = 0
        for w in design["water"]:
            if w["kind"] == "ribbon":
                pts = list(w["pts"])
                if w.get("to_lip"):
                    # stop 0.3 m short of the edge, under the start of the Unity fall ribbon (it
                    # lies on the last metre of the stream): running to the lip, the sheet (0.45 m
                    # wider each side, under the banks) stuck out over the void as a flat slab
                    c = design["_lip_out"][w["to_lip"]]
                    fl = np.asarray(design["lips"][w["to_lip"]][1], float); fl = fl / np.linalg.norm(fl)
                    pts.append((c[0] - fl[0] * 0.3, c[1] - fl[1] * 0.3))
                V, T, UV, L = ribbon(pts, w["width"], w["level"], pre=w.get("pre", 0.0),
                                    taper_end=1.2 if w.get("to_lip") else 0.0)
                bank = S.smoothstep(w["width"] * 0.5 - 0.45, w["width"] * 0.5 + 0.1, np.abs(UV[:, 0]))
                foam_lip = S.smoothstep(L - 1.4, L, UV[:, 1]) * 0.7
            else:
                V, T = disk(w["c"], w["r"], w["level"])
                land = np.asarray(w["land"], float)
                d = np.hypot(V[:, 0] - land[0], V[:, 1] - land[1])
                ang = np.arctan2(V[:, 1] - land[1], V[:, 0] - land[0])
                UV = np.stack([ang * np.maximum(d, 0.5), d], 1)
                rr = np.hypot(V[:, 0] - w["c"][0], V[:, 1] - w["c"][1])
                bank = S.smoothstep(w["r"] - 0.7, w["r"] - 0.05, rr)
                foam_lip = 1 - S.smoothstep(0.5, 1.9, d)
            foam = np.clip(np.maximum(bank, foam_lip), 0, 1)
            col = np.stack([foam, np.full(len(V), w.get("speed", 1.0)), np.zeros(len(V)), np.ones(len(V))], 1)
            allV.append(V); allT.append(T + off); allC.append(col); allUV.append(UV); off += len(V)
        V = np.concatenate(allV); T = np.concatenate(allT); C = np.concatenate(allC); UV = np.concatenate(allUV)
        fn = np.cross(V[T[:, 1]] - V[T[:, 0]], V[T[:, 2]] - V[T[:, 0]])
        flip = fn[:, 2] < 0; T[flip] = T[flip][:, ::-1]
        me = bpy.data.meshes.new("Water")
        me.from_pydata([tuple(v) for v in V], [], [tuple(t) for t in T])
        me.materials.append(m_water)
        ca = me.color_attributes.new("Col", 'BYTE_COLOR', 'CORNER')
        ca.data.foreach_set("color_srgb", C[T].astype(np.float32).ravel())
        uvl = me.uv_layers.new(name="UVMap")
        uvl.data.foreach_set("uv", UV[T].astype(np.float32).ravel())
        water = bpy.data.objects.new("Water", me)
        bpy.context.scene.collection.objects.link(water); water.parent = root

    for name, p in design.get("markers", {}).items():
        empty(name, p, parent=root)
    for i, (x, y, s) in enumerate(design.get("trees", [])):
        z = ground(x, y)
        if z is not None:
            empty(f"TreeSpot_{i}", (x, y, z), s, parent=root)
    for i, (x, y, s) in enumerate(design.get("bushes", [])):
        z = ground(x, y)
        if z is not None:
            empty(f"BushSpot_{i}", (x, y, z), s, parent=root)

    def tris(o):
        return sum(len(p.vertices) - 2 for p in o.data.polygons)
    meshes = [o for o in root.children if o.type == 'MESH']
    print(design["name"], {o.name: tris(o) for o in meshes}, "total", sum(tris(o) for o in meshes), f"{time.time() - t0:.1f}s")
    return root


def export(name):
    path = os.path.join(OUT, name + ".fbx")
    for o in bpy.context.scene.objects:
        o.select_set(o.type in ('MESH', 'EMPTY'))
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'MESH', 'EMPTY'},
                             apply_scale_options='FBX_SCALE_ALL', mesh_smooth_type='FACE',
                             use_mesh_modifiers=True, bake_anim=False, add_leaf_bones=False,
                             bake_space_transform=True, path_mode='STRIP', embed_textures=False,
                             colors_type='SRGB', use_triangles=True)
    print("EXPORTED", path)


def preview(name, azim=20, elev=24, dist=55, target=(0, 0, -3.0), res=(1280, 720)):
    scn = bpy.context.scene
    scn.render.engine = 'BLENDER_WORKBENCH'
    scn.display.shading.light = 'STUDIO'
    scn.display.shading.color_type = 'VERTEX'
    scn.display.shading.show_cavity = False
    scn.render.resolution_x, scn.render.resolution_y = res
    if scn.world is None:
        scn.world = bpy.data.worlds.new("W")
    scn.world.color = (0.75, 0.78, 0.88)
    cam = bpy.data.objects.get("Cam") or bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    if cam.name not in scn.collection.objects:
        scn.collection.objects.link(cam)
    scn.camera = cam
    cam.data.angle = math.radians(40)
    a = math.radians(azim); e = math.radians(elev)
    tg = np.array(target, float)
    pos = tg + dist * np.array([math.sin(a) * math.cos(e), -math.cos(a) * math.cos(e), math.sin(e)])
    cam.location = tuple(pos)
    cam.rotation_euler = (math.radians(90 - elev), 0, a)
    scn.render.filepath = os.path.join(PREV, f"{name}_a{azim}_e{elev}_d{dist}.png")
    bpy.ops.render.render(write_still=True)


if __name__ == "__main__":
    import kit_designs as KD
    for name in NAMES:
        reset()
        made = KD.DESIGNS[name]()
        ds = made if isinstance(made, list) else [made]
        for d in ds:
            build(d)
        export(name)
        os.makedirs(os.path.join(OUT, "blend"), exist_ok=True)
        bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "blend", name + ".blend"), copy=True)
        for (az, el, di) in ds[0].get("previews", [(20, 24, 55), (20, 24, 30)]):
            preview(name, az, el, di, target=ds[0].get("preview_target", (0, 0, -3.0)))
