"""Numpy toolkit for the stylised floating islands: hashing, value noise, 2D voronoi,
SDF helpers, surface nets extraction, projection onto the surface and SDF ambient occlusion.
All functions take flat float64 arrays (N,) unless noted."""
import numpy as np

M1 = np.uint32(0x85EBCA6B)
M2 = np.uint32(0xC2B2AE35)


def _u32(a):
    return np.asarray(a).astype(np.int64).astype(np.uint32)


def hash_u32(a, b=None, c=None, seed=0):
    with np.errstate(over="ignore"):
        h = _u32(a) * np.uint32(73856093)
        if b is not None:
            h ^= _u32(b) * np.uint32(19349663)
        if c is not None:
            h ^= _u32(c) * np.uint32(83492791)
        h ^= np.uint32((seed * 2654435761) & 0xFFFFFFFF)
        h ^= h >> np.uint32(16)
        h *= M1
        h ^= h >> np.uint32(13)
        h *= M2
        h ^= h >> np.uint32(16)
    return h


def hash_f(a, b=None, c=None, seed=0):
    return hash_u32(a, b, c, seed).astype(np.float64) / 4294967296.0


def _fade(t):
    return t * t * t * (t * (t * 6 - 15) + 10)


def vnoise2(x, y, seed=0):
    xi = np.floor(x); yi = np.floor(y)
    fx = _fade(x - xi); fy = _fade(y - yi)
    ix = xi.astype(np.int64); iy = yi.astype(np.int64)
    a = hash_f(ix, iy, None, seed); b = hash_f(ix + 1, iy, None, seed)
    c = hash_f(ix, iy + 1, None, seed); d = hash_f(ix + 1, iy + 1, None, seed)
    return (a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy) * 2 - 1


def vnoise3(x, y, z, seed=0):
    xi = np.floor(x); yi = np.floor(y); zi = np.floor(z)
    fx = _fade(x - xi); fy = _fade(y - yi); fz = _fade(z - zi)
    ix = xi.astype(np.int64); iy = yi.astype(np.int64); iz = zi.astype(np.int64)

    def h(dx, dy, dz):
        return hash_f(ix + dx, iy + dy, iz + dz, seed)

    x00 = h(0, 0, 0) + (h(1, 0, 0) - h(0, 0, 0)) * fx
    x10 = h(0, 1, 0) + (h(1, 1, 0) - h(0, 1, 0)) * fx
    x01 = h(0, 0, 1) + (h(1, 0, 1) - h(0, 0, 1)) * fx
    x11 = h(0, 1, 1) + (h(1, 1, 1) - h(0, 1, 1)) * fx
    y0 = x00 + (x10 - x00) * fy
    y1 = x01 + (x11 - x01) * fy
    return (y0 + (y1 - y0) * fz) * 2 - 1


def fbm2(x, y, octaves=3, seed=0, lac=2.0, gain=0.5):
    s = 0.0; a = 1.0; f = 1.0; norm = 0.0
    for o in range(octaves):
        s = s + a * vnoise2(x * f, y * f, seed + o * 31)
        norm += a; a *= gain; f *= lac
    return s / norm


def fbm3(x, y, z, octaves=3, seed=0, lac=2.0, gain=0.5):
    s = 0.0; a = 1.0; f = 1.0; norm = 0.0
    for o in range(octaves):
        s = s + a * vnoise3(x * f, y * f, z * f, seed + o * 31)
        norm += a; a *= gain; f *= lac
    return s / norm


def voronoi2(x, y, cell, seed=0, jitter=0.9):
    """F1, F2 (metres), id of nearest cell (uint32), its centre (cx, cy), id of the second."""
    gx = x / cell; gy = y / cell
    ix = np.floor(gx).astype(np.int64); iy = np.floor(gy).astype(np.int64)
    f1 = np.full(x.shape, 1e9); f2 = np.full(x.shape, 1e9)
    id1 = np.zeros(x.shape, np.uint32); id2 = np.zeros(x.shape, np.uint32)
    c1x = np.zeros(x.shape); c1y = np.zeros(x.shape); c2x = np.zeros(x.shape); c2y = np.zeros(x.shape)
    for dx in (-1, 0, 1):
        for dy in (-1, 0, 1):
            cx = ix + dx; cy = iy + dy
            px = cx + 0.5 + (hash_f(cx, cy, None, seed) - 0.5) * jitter
            py = cy + 0.5 + (hash_f(cx, cy, None, seed + 1) - 0.5) * jitter
            d = np.hypot(px - gx, py - gy)
            cid = hash_u32(cx, cy, None, seed + 7)
            closer = d < f1
            second = (~closer) & (d < f2)
            f2 = np.where(closer, f1, np.where(second, d, f2))
            id2 = np.where(closer, id1, np.where(second, cid, id2))
            c2x = np.where(closer, c1x, np.where(second, px, c2x)); c2y = np.where(closer, c1y, np.where(second, py, c2y))
            f1 = np.where(closer, d, f1)
            id1 = np.where(closer, cid, id1)
            c1x = np.where(closer, px, c1x); c1y = np.where(closer, py, c1y)
    return f1 * cell, f2 * cell, id1, c1x * cell, c1y * cell, id2, c2x * cell, c2y * cell


def idf(ids, k):
    """Deterministic float in [0,1) from a uint32 id and a salt."""
    return hash_f(ids.astype(np.int64), None, None, 1000 + k)


# ---------------- SDF helpers ----------------

def smin(a, b, k):
    if k <= 0:
        return np.minimum(a, b)
    h = np.clip(0.5 + 0.5 * (b - a) / k, 0, 1)
    return b + (a - b) * h - k * h * (1 - h)


def smax(a, b, k):
    return -smin(-a, -b, k)


def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


def polyline_dist(x, y, pts):
    """Distance to a 2D polyline and the arc length s of the closest point."""
    pts = np.asarray(pts, float)
    best = np.full(x.shape, 1e9); bs = np.zeros(x.shape)
    acc = 0.0
    for i in range(len(pts) - 1):
        a = pts[i]; b = pts[i + 1]; ab = b - a; L = np.hypot(*ab)
        t = np.clip(((x - a[0]) * ab[0] + (y - a[1]) * ab[1]) / (L * L), 0, 1)
        d = np.hypot(x - (a[0] + ab[0] * t), y - (a[1] + ab[1] * t))
        m = d < best
        best = np.where(m, d, best); bs = np.where(m, acc + t * L, bs)
        acc += L
    return best, bs


def polyline_length(pts):
    pts = np.asarray(pts, float)
    return float(np.sum(np.hypot(*(pts[1:] - pts[:-1]).T)))


def polyline_point(pts, s):
    """Point and unit tangent at arc length s."""
    pts = np.asarray(pts, float); acc = 0.0
    for i in range(len(pts) - 1):
        a = pts[i]; b = pts[i + 1]; L = float(np.hypot(*(b - a)))
        if s <= acc + L or i == len(pts) - 2:
            t = (s - acc) / L
            return a + (b - a) * t, (b - a) / L
        acc += L


# ---------------- surface nets ----------------

def surface_nets(f, lo, hi, h, chunk=400000):
    """Extracts the zero level set of f (callable on (N,3) -> (N,), negative inside) on a
    regular grid from lo to hi with spacing h. Returns vertices (V,3) and quads (Q,4)."""
    lo = np.asarray(lo, float); hi = np.asarray(hi, float)
    n = np.ceil((hi - lo) / h).astype(int) + 1
    xs = lo[0] + np.arange(n[0]) * h; ys = lo[1] + np.arange(n[1]) * h; zs = lo[2] + np.arange(n[2]) * h
    F = np.empty((n[0], n[1], n[2]), np.float32)
    # Evaluate slab by slab along x.
    X, Y, Z = None, None, None
    YY, ZZ = np.meshgrid(ys, zs, indexing="ij")
    per = max(1, chunk // (n[1] * n[2]))
    for i0 in range(0, n[0], per):
        i1 = min(n[0], i0 + per)
        XX = np.repeat(xs[i0:i1], n[1] * n[2])
        P = np.stack([XX, np.tile(YY.ravel(), i1 - i0), np.tile(ZZ.ravel(), i1 - i0)], 1)
        F[i0:i1] = f(P).reshape(i1 - i0, n[1], n[2])
    inside = F < 0
    # Active cells.
    c = [inside[dx:n[0] - 1 + dx, dy:n[1] - 1 + dy, dz:n[2] - 1 + dz] for dz in (0, 1) for dy in (0, 1) for dx in (0, 1)]
    anyin = np.zeros_like(c[0]); allin = np.ones_like(c[0])
    for k in c:
        anyin |= k; allin &= k
    active = anyin & ~allin
    cell_idx = np.full(active.shape, -1, np.int64)
    ai = np.nonzero(active)
    cell_idx[ai] = np.arange(len(ai[0]))
    # Vertex = mean of edge crossings in the cell.
    acc = np.zeros((len(ai[0]), 3)); cnt = np.zeros(len(ai[0]))
    ci, cj, ck = ai
    corners = [(dx, dy, dz) for dz in (0, 1) for dy in (0, 1) for dx in (0, 1)]
    edges = [(0, 1), (2, 3), (4, 5), (6, 7), (0, 2), (1, 3), (4, 6), (5, 7), (0, 4), (1, 5), (2, 6), (3, 7)]
    fv = [F[ci + dx, cj + dy, ck + dz].astype(np.float64) for dx, dy, dz in corners]
    for a, b in edges:
        fa = fv[a]; fb = fv[b]
        m = (fa < 0) != (fb < 0)
        t = np.where(m, fa / np.where(m, fa - fb, 1), 0)
        pa = np.array(corners[a], float); pb = np.array(corners[b], float)
        p = pa[None] + (pb - pa)[None] * t[:, None]
        acc += np.where(m[:, None], p, 0); cnt += m
    verts = (np.stack([ci, cj, ck], 1) + acc / np.maximum(cnt, 1)[:, None]) * h + lo
    # Quads across sign-changing grid edges.
    quads = []
    # x edges: between (i,j,k) and (i+1,j,k), cells (i,j-1,k-1),(i,j,k-1),(i,j,k),(i,j-1,k)
    s0 = inside[:-1, 1:-1, 1:-1]; s1 = inside[1:, 1:-1, 1:-1]
    e = np.nonzero(s0 != s1)
    i, j, k = e[0], e[1] + 1, e[2] + 1
    q = np.stack([cell_idx[i, j - 1, k - 1], cell_idx[i, j, k - 1], cell_idx[i, j, k], cell_idx[i, j - 1, k]], 1)
    flip = s0[e]
    q[flip] = q[flip][:, ::-1]
    quads.append(q)
    # y edges: cells (i-1,j,k-1),(i,j,k-1),(i,j,k),(i-1,j,k)
    s0 = inside[1:-1, :-1, 1:-1]; s1 = inside[1:-1, 1:, 1:-1]
    e = np.nonzero(s0 != s1)
    i, j, k = e[0] + 1, e[1], e[2] + 1
    q = np.stack([cell_idx[i - 1, j, k - 1], cell_idx[i - 1, j, k], cell_idx[i, j, k], cell_idx[i, j, k - 1]], 1)
    flip = s0[e]
    q[flip] = q[flip][:, ::-1]
    quads.append(q)
    # z edges: cells (i-1,j-1,k),(i,j-1,k),(i,j,k),(i-1,j,k)
    s0 = inside[1:-1, 1:-1, :-1]; s1 = inside[1:-1, 1:-1, 1:]
    e = np.nonzero(s0 != s1)
    i, j, k = e[0] + 1, e[1] + 1, e[2]
    q = np.stack([cell_idx[i - 1, j - 1, k], cell_idx[i, j - 1, k], cell_idx[i, j, k], cell_idx[i - 1, j, k]], 1)
    flip = s0[e]
    q[flip] = q[flip][:, ::-1]
    quads.append(q)
    quads = np.concatenate(quads)
    quads = quads[(quads >= 0).all(1)]
    return verts, quads


def gradient(f, P, eps=0.03):
    g = np.zeros_like(P)
    for a in range(3):
        d = np.zeros(3); d[a] = eps
        g[:, a] = (f(P + d) - f(P - d)) / (2 * eps)
    return g


def project(f, P, iters=3, max_step=0.08):
    for _ in range(iters):
        v = f(P)
        g = gradient(f, P)
        gg = np.maximum(np.sum(g * g, 1), 1e-6)
        step = (v / gg)[:, None] * g
        n = np.linalg.norm(step, axis=1)
        step *= np.minimum(1, max_step / np.maximum(n, 1e-9))[:, None]
        P = P - step
    return P


def sdf_ao(f, P, N, steps=5, delta=0.35, k=0.9):
    """Classic SDF ambient occlusion: 1 open, 0 fully occluded."""
    occ = np.zeros(len(P)); w = 1.0
    for i in range(1, steps + 1):
        d = i * delta
        occ += w * (d - f(P + N * d)) / d
        w *= 0.5
    return np.clip(1 - k * occ / 1.5, 0, 1)


def triangulate(quads, verts):
    """Splits each quad along its shorter diagonal."""
    a, b, c, d = quads.T
    d1 = np.sum((verts[a] - verts[c]) ** 2, 1); d2 = np.sum((verts[b] - verts[d]) ** 2, 1)
    use_ac = d1 <= d2
    t1 = np.where(use_ac[:, None], np.stack([a, b, c], 1), np.stack([a, b, d], 1))
    t2 = np.where(use_ac[:, None], np.stack([a, c, d], 1), np.stack([b, c, d], 1))
    return np.concatenate([t1, t2])


def vertex_normals(verts, tris):
    n = np.zeros_like(verts)
    fn = np.cross(verts[tris[:, 1]] - verts[tris[:, 0]], verts[tris[:, 2]] - verts[tris[:, 0]])
    for k in range(3):
        np.add.at(n, tris[:, k], fn)
    return n / np.maximum(np.linalg.norm(n, axis=1), 1e-9)[:, None]
