"""Stylised floating island built from signed distance fields.

Coordinates: metres, Blender space (x right, y away from the camera, z up). The front of an
island (towards the camera) is -y. Grass level of the main tier is z = 0.

An island is a set of tiers (extruded 2D outlines with faceted column cliffs and a rounded
grass cap), an underside (the base tier tapering down to a point, with hanging chunks),
water carved into it (channels and pools, with straight lips where water pours off) and
decorations (boulders, tree spots) placed on the final surface."""
import numpy as np
from sdf import (vnoise2, vnoise3, fbm2, fbm3, voronoi2, idf, hash_u32, smin, smax, smoothstep,
                 polyline_dist, polyline_point, polyline_length)


# ---------------- 2D outlines ----------------

class Outline:
    """Rounded superellipse with a wobbly rim. d(x, y) ~ signed distance (negative inside)."""

    def __init__(self, cx, cy, ax, ay, n=2.6, rot=0.0, wob=0.06, seed=0):
        self.c = np.array([cx, cy], float); self.ax = ax; self.ay = ay; self.n = n
        self.rot = np.radians(rot); self.wob = wob; self.seed = seed

    def d(self, x, y, scale=1.0):
        cs, sn = np.cos(self.rot), np.sin(self.rot)
        u = (x - self.c[0]) * cs + (y - self.c[1]) * sn
        v = -(x - self.c[0]) * sn + (y - self.c[1]) * cs
        ax = self.ax * scale; ay = self.ay * scale
        rho = (np.abs(u / ax) ** self.n + np.abs(v / ay) ** self.n) ** (1.0 / self.n)
        th = np.arctan2(v / ay, u / ax)
        w = 1 + self.wob * (vnoise2(np.cos(th) * 1.6 + 7, np.sin(th) * 1.6, self.seed)
                            + 0.5 * vnoise2(np.cos(th) * 3.4, np.sin(th) * 3.4 + 3, self.seed + 1))
        return (rho - w) * np.minimum(ax, ay)


class Disk:
    def __init__(self, cx, cy, r, wob=0.0, seed=0):
        self.c = np.array([cx, cy], float); self.r = r; self.wob = wob; self.seed = seed

    def d(self, x, y, scale=1.0):
        dx = x - self.c[0]; dy = y - self.c[1]
        th = np.arctan2(dy, dx)
        r = self.r * scale * (1 + self.wob * vnoise2(np.cos(th) * 1.5, np.sin(th) * 1.5, self.seed))
        return np.hypot(dx, dy) - r


# ---------------- column cliffs ----------------

class Columns:
    """Inset (>= 0, metres) that breaks a wall into faceted blocks: 2D voronoi cells around
    the outline, each cut into stacked bands of its own height, every block pushed in by
    its own amount and tilted a little, with grooves along the cracks."""

    def __init__(self, cell=1.8, band=(1.4, 2.4), amp=0.5, tilt=0.18, crack=0.12, seed=0,
                 soft=0.22):
        self.cell = cell; self.band = band; self.amp = amp; self.tilt = tilt
        self.crack = crack; self.seed = seed; self.soft = soft

    # Every block is an exact plane: the tangent plane of the smooth island shape (`base`,
    # a signed lateral distance) at the block's centre, pushed in by the block's own amount
    # and tilted a little. Neighbouring blocks meet in a narrow soft crease.
    def _plane(self, base, ids, b, bh, ph, cx, cy, x, y, z, amp_fn):
        key = hash_u32(ids.astype(np.int64), b.astype(np.int64), None, self.seed + 5)
        zb = (b + 0.5) * bh - ph
        uk, first, inv = np.unique(key, return_index=True, return_inverse=True)
        X = cx[first]; Y = cy[first]; Z = zb[first]
        e = 0.05
        L0 = base(X, Y, Z)
        gx = (base(X + e, Y, Z) - base(X - e, Y, Z)) / (2 * e)
        gy = (base(X, Y + e, Z) - base(X, Y - e, Z)) / (2 * e)
        gz = (base(X, Y, Z + e) - base(X, Y, Z - e)) / (2 * e)
        amp = self.amp * (amp_fn(Z) if amp_fn is not None else 1.0)
        o = amp * idf(uk, 3)
        gx = gx + (idf(uk, 4) - 0.5) * 2 * self.tilt
        gy = gy + (idf(uk, 5) - 0.5) * 2 * self.tilt
        gz = gz + (idf(uk, 6) - 0.5) * 2 * self.tilt
        inv = inv.ravel()
        return (L0 + o)[inv] + gx[inv] * (x - cx) + gy[inv] * (y - cy) + gz[inv] * (z - zb), key

    def _cell(self, base, ids, cx, cy, x, y, z, amp_fn):
        bh = self.band[0] + (self.band[1] - self.band[0]) * idf(ids, 2)
        ph = idf(ids, 1) * bh * 3
        t = (z + ph) / bh
        b = np.floor(t); fr = t - b
        la, key = self._plane(base, ids, b, bh, ph, cx, cy, x, y, z, amp_fn)
        lb, _ = self._plane(base, ids, b + 1, bh, ph, cx, cy, x, y, z, amp_fn)
        w = smoothstep(1 - np.minimum(0.35, self.soft / bh), 1.0, fr)
        return la * (1 - w) + lb * w, key

    def field(self, base, x, y, z, amp_fn=None):
        f1, f2, id1, c1x, c1y, id2, c2x, c2y = voronoi2(x, y, self.cell, self.seed)
        l1, key = self._cell(base, id1, c1x, c1y, x, y, z, amp_fn)
        l2, _ = self._cell(base, id2, c2x, c2y, x, y, z, amp_fn)
        edge = f2 - f1
        w2 = 0.5 * (1 - smoothstep(0, self.soft, edge))
        lat = l1 * (1 - w2) + l2 * w2 + self.crack * (1 - smoothstep(0, self.soft * 0.8, edge))
        # Keep the blocks in a shell around the smooth shape: never hollow deep inside, never
        # sticking out more than a little.
        b0 = base(x, y, z)
        k = self.amp * (amp_fn(z) if amp_fn is not None else 1.0) * 1.3 + 0.6
        lat = np.clip(lat, b0 - 0.6, b0 + k)
        return lat, key


# ---------------- water ----------------

class Channel:
    """River carved along a polyline. Water level runs from level[0] to level[1] along the
    path; the floor sits `depth` below it, rising to `lip_depth` at the end. The path goes
    on past the lip so the channel opens out through the rim."""

    def __init__(self, pts, width, level, depth=0.5, lip_s=None, lip_depth=0.12, bank=0.9,
                 top=None, start_round=True):
        self.pts = np.asarray(pts, float); self.width = width; self.level = level
        self.depth = depth; self.length = polyline_length(self.pts)
        self.lip_s = self.length if lip_s is None else lip_s
        self.lip_depth = lip_depth; self.bank = bank
        self.top = top if top is not None else max(level) + 1.2

    def water(self, s):
        k = np.clip(s / self.lip_s, 0, 1)
        return self.level[0] + (self.level[1] - self.level[0]) * k

    def carve(self, x, y, z):
        d, s = polyline_dist(x, y, self.pts)
        lvl = self.water(s)
        k = np.clip((s - (self.lip_s - 2.5)) / 2.5, 0, 1)
        floor = lvl - (self.depth + (self.lip_depth - self.depth) * smoothstep(0, 1, k))
        half = self.width * 0.5 + np.maximum(z - floor, 0) * self.bank
        c = np.maximum(d - half, floor - z)
        return np.maximum(c, z - self.top)


class Pool:
    def __init__(self, cx, cy, r, level, depth=0.7, bank=1.0, wob=0.08, seed=0, top=None):
        self.disk = Disk(cx, cy, r, wob, seed); self.level = level; self.depth = depth
        self.bank = bank; self.top = top if top is not None else level + 1.2

    def carve(self, x, y, z):
        floor = self.level - self.depth
        d = self.disk.d(x, y) - np.maximum(z - floor, 0) * self.bank * 0.6
        # Bowl-shaped floor.
        rr = np.clip(-self.disk.d(x, y) / self.disk.r, 0, 1)
        floor = floor - 0.25 * rr
        c = np.maximum(d, floor - z)
        return np.maximum(c, z - self.top)


class Lip:
    """Straight edge where a channel pours off: everything past the vertical plane through
    `point` (normal = flow), within `half` of the channel axis and below `z_floor`, is cut
    away down to `z_low`, so the water drops clear of the rock."""

    def __init__(self, point, flow, half, z_floor, z_low, back=0.0):
        self.p = np.asarray(point, float); f = np.asarray(flow, float)
        self.f = f / np.linalg.norm(f); self.across = np.array([-self.f[1], self.f[0]])
        self.half = half; self.z_floor = z_floor; self.z_low = z_low; self.back = back

    def carve(self, x, y, z):
        dx = x - self.p[0]; dy = y - self.p[1]
        along = dx * self.f[0] + dy * self.f[1]
        side = np.abs(dx * self.across[0] + dy * self.across[1])
        # Below the lip the slot widens a little downwards and is set back a little.
        c = np.maximum(-(along + self.back * np.clip((self.z_floor - z) / 1.0, 0, 1)), side - self.half)
        c = np.maximum(c, z - self.z_floor)
        return np.maximum(c, self.z_low - z)


# ---------------- island ----------------

class Tier:
    def __init__(self, outline, top, bottom, columns, cap=0.45, overhang=0.28, exclude=None,
                 cap_bump=0.12, seed=0, under=None, top_amp=0.35, clip=None):
        self.o = outline; self.top = top; self.bottom = bottom; self.col = columns
        self.cap = cap; self.overhang = overhang; self.exclude = exclude
        self.cap_bump = cap_bump; self.seed = seed; self.under = under; self.top_amp = top_amp
        self.clip = clip

    def lat2(self, x, y, scale=1.0):
        d = self.o.d(x, y, scale)
        if self.exclude is not None:
            d = np.maximum(d, -self.exclude.d(x, y))
        if self.clip is not None:
            d = np.maximum(d, self.clip.d(x, y))
        return d

    def base(self, x, y, z):
        """Smooth lateral distance (negative inside), before the blocks."""
        if self.under is None:
            return self.lat2(x, y)
        zc, zb, power, lean = self.under
        t = np.clip((zc - z) / (zc - zb), 0, 1)
        f = np.maximum((1 - t) ** power, 0.02)
        d = self.o.d(x - lean[0] * t, y - lean[1] * t, f)
        if self.exclude is not None:
            d = np.maximum(d, -self.exclude.d(x, y))
        return d + fbm3(x / 9, y / 9, z / 9, 1, self.seed + 9) * 0.6 * t

    def amp_fn(self, z):
        if self.under is None:
            return 1.0
        zc, zb = self.under[0], self.under[1]
        return 1 + 0.9 * np.clip((zc - z) / (zc - zb), 0, 1)

    def rock(self, x, y, z):
        """Returns (sdf, block id)."""
        col = self.col[0] if isinstance(self.col, (list, tuple)) else self.col
        lat, bid = col.field(self.base, x, y, z, self.amp_fn)
        bottom = self.under[1] if self.under is not None else self.bottom
        v = np.maximum(lat, z - (self.top - 0.15))
        return np.maximum(v, bottom - z), bid

    def grass(self, x, y, z):
        d = self.lat2(x, y) - self.overhang
        d = d + fbm2(x / 1.3, y / 1.3, 2, self.seed + 3) * 0.14
        bump = fbm2(x / 3.5, y / 3.5, 2, self.seed + 4) * self.cap_bump
        zt = self.top + bump
        zc = zt - self.cap * 0.5
        r = 0.13
        a = d + r; b = np.abs(z - zc) - self.cap * 0.5 + r
        return np.hypot(np.maximum(a, 0), np.maximum(b, 0)) + np.minimum(np.maximum(a, b), 0) - r


class Chunk:
    """Rock hanging under the island: a tapered blob blended into the underside."""

    def __init__(self, cx, cy, r, ztop, zbot, columns, seed=0):
        self.c = (cx, cy); self.r = r; self.ztop = ztop; self.zbot = zbot; self.col = columns
        self.seed = seed

    def base(self, x, y, z):
        t = np.clip((self.ztop - z) / (self.ztop - self.zbot), 0, 1)
        return np.hypot(x - self.c[0], y - self.c[1]) - self.r * np.maximum((1 - t) ** 0.8, 0.03)

    def rock(self, x, y, z):
        col = self.col[0] if isinstance(self.col, (list, tuple)) else self.col
        lat, bid = col.field(self.base, x, y, z, lambda Z: 1.3)
        v = np.maximum(lat, z - self.ztop)
        return np.maximum(v, self.zbot - z), bid


class Island:
    def __init__(self, name):
        self.name = name
        self.lower = []    # tiers carved by the lower water
        self.upper = []    # tiers added after the lower carve (carved by upper water)
        self.chunks = []
        self.lower_water = []   # carve objects (Channel, Pool, Lip)
        self.upper_water = []
        self.smooth = 0.25
        self.boulders = []
        self.tree_spots = []
        self.bush_spots = []
        self.lips = {}      # name -> (point3, across2, width, flow2)
        self.water_surfaces = []  # (kind, object, extra)
        self.bounds = ((-12, -12, -16), (12, 12, 6))
        self.palette = {}
        self.block_angle = 28.0
        self.facet_angle = 20.0
        self.facet_min_area = 0.6

    # Components ------------------------------------------------------------
    def _group(self, tiers, chunks, x, y, z):
        rock = np.full(x.shape, 1e9); bid = np.zeros(x.shape, np.uint32)
        grass = np.full(x.shape, 1e9)
        for t in tiers:
            v, b = t.rock(x, y, z)
            bid = np.where(v < rock, b, bid); rock = np.minimum(rock, v)
            grass = np.minimum(grass, t.grass(x, y, z))
        for c in chunks:
            v, b = c.rock(x, y, z)
            bid = np.where(v < rock, b, bid)
            rock = smin(rock, v, 0.9)
        return rock, grass, bid

    def parts(self, P):
        """rock / grass solids (each carved by the water), their union and the block ids."""
        x, y, z = P[:, 0], P[:, 1], P[:, 2]
        rock_l, grass_l, bid = self._group(self.lower, self.chunks, x, y, z)
        carve_l = np.full(x.shape, 1e9)
        for w in self.lower_water:
            carve_l = np.minimum(carve_l, w.carve(x, y, z))
        rock = smax(rock_l, -carve_l, self.smooth)
        grass = smax(grass_l, -carve_l, self.smooth)
        if self.upper:
            rock_u, grass_u, _ = self._group(self.upper, [], x, y, z)
            carve_u = np.full(x.shape, 1e9)
            for w in self.upper_water:
                carve_u = np.minimum(carve_u, w.carve(x, y, z))
            rock = np.minimum(rock, smax(rock_u, -carve_u, self.smooth))
            grass = np.minimum(grass, smax(grass_u, -carve_u, self.smooth))
        return dict(solid=np.minimum(rock, grass), rock=rock, grass=grass, bid=bid)

    def rock_sdf(self, P):
        return self.parts(P)["rock"]

    def grass_sdf(self, P):
        return self.parts(P)["grass"]

    def sdf(self, P):
        return self.parts(P)["solid"]

    # Placement -------------------------------------------------------------
    def ground(self, x, y, ztop=8.0, zlow=-6.0):
        """Highest surface z under (x, y) (bisection on a downward march)."""
        zs = np.arange(ztop, zlow, -0.1)
        P = np.stack([np.full(len(zs), x), np.full(len(zs), y), zs], 1)
        v = self.sdf(P)
        idx = np.nonzero(v < 0)[0]
        if len(idx) == 0:
            return None
        i = idx[0]
        a, b = zs[i - 1], zs[i]
        for _ in range(20):
            m = 0.5 * (a + b)
            if self.sdf(np.array([[x, y, m]]))[0] < 0:
                b = m
            else:
                a = m
        return 0.5 * (a + b)
