"""Layouts for kit.py: footprint, tiers, streams, pools, trees and preview cameras of each island."""
import numpy as np
import sdf as S
from island import Outline
from kit import Region

# A stream leaves its pool this far below the pool's surface. Where the two overlap they must
# not be (nearly) coplanar: at 70-120 m from the camera two opaque water sheets a centimetre
# apart fight in the depth buffer and flicker as the island bobs. The pool hides the step.
DROP = 0.07


def walk_to_rim(region, start, direction, inset=0.45, step=0.05):
    p = np.asarray(start, float); d = np.asarray(direction, float); d = d / np.linalg.norm(d)
    for _ in range(4000):
        if region.d(p[0], p[1]) > -inset:
            return p
        p = p + d * step
    raise RuntimeError("rim not found")


def bumps(seed, amp, scale=6.0):
    return lambda x, y: amp * S.fbm2(np.asarray(x) / scale, np.asarray(y) / scale, 2, seed)


def big():
    O0 = Outline(0, 0, 11.0, 9.6, n=2.7, rot=6, wob=0.07, seed=11)
    L = Outline(8.6, -7.6, 6.8, 5.0, n=2.2, rot=35, wob=0.1, seed=12)
    U = Outline(-3.2, 7.4, 9.5, 5.6, n=2.2, rot=-14, wob=0.12, seed=13)
    upper = Region(lambda x, y: np.maximum(U.d(x, y), O0.d(x, y) + 1.4), (-3.4, 6.6))
    main = Region(lambda x, y: np.maximum(O0.d(x, y), -L.d(x, y)), (-1.5, 0.5))
    # the low terrace only in the notch L cuts out of the main level, plus 1.5 m that stays buried
    # in the main level's core: spread under the whole island, its overhanging grass lip poked
    # out of the main cliff as thin green blades
    lower = Region(lambda x, y: np.maximum(O0.d(x, y), L.d(x, y) - 1.5), (6.0, -5.2))
    foot = Region(lambda x, y: O0.d(x, y) + 0.6, (0.0, 0.0))
    tiers = [
        dict(region=upper, ztop=3.8, cap=0.42, core_bottom=-1.2, bump=bumps(3, 0.35), cell=(1.8, 2.8)),
        dict(region=main, ztop=0.0, cap=0.42, core_bottom=-4.6, bump=bumps(4, 0.22)),
        dict(region=lower, ztop=-1.3, cap=0.42, core_bottom=-4.6, bump=bumps(5, 0.15)),
    ]
    # upper stream: spring at the back of the plateau -> its front rim
    lvl_up = 3.45; w_up = 1.2
    up_pts = [(-5.5, 6.0), (-4.8, 4.5), (-4.3, 3.4)]
    up_dir = np.subtract(up_pts[-1], up_pts[-2]); up_dir = up_dir / np.linalg.norm(up_dir)
    up_lip = walk_to_rim(upper, up_pts[-1], up_dir, inset=0.4)
    # pool at the foot of the plateau
    lvl_pool = -0.32
    pool_c = up_lip + up_dir * 2.7
    # river: pool -> front-left rim
    w_riv = 2.0; lvl_lip = -0.48
    riv_pts = [tuple(pool_c), (pool_c[0] - 1.6, pool_c[1] - 2.6), (-5.6, -6.3)]
    riv_dir = np.subtract(riv_pts[-1], riv_pts[-2]); riv_dir = riv_dir / np.linalg.norm(riv_dir)
    riv_lip = walk_to_rim(main, riv_pts[-1], riv_dir, inset=0.4)
    return dict(
        name="Island_Big", seed=7, tiers=tiers, foot=foot, under_z=-4.4, tip_z=-15.5, tip_off=(0.8, 0.6), layers=6,
        hanging=[(5.2, -2.8, 1.8, -6.5, -10.0), (-5.6, 2.8, 1.5, -6.0, -9.2), (1.0, 5.6, 1.3, -7.0, -9.5)],
        cuts=[
            dict(kind="pool", c=up_pts[0], r=0.95, bed=lvl_up - 0.45, ztop=5.5, seed=43, flare=0.35),
            dict(kind="channel", pts=up_pts + [tuple(up_lip)], width=w_up, bed=lvl_up - 0.4, ztop=5.5, extend=0.9),
            dict(kind="pool", c=pool_c, r=2.2, bed=lvl_pool - 0.55, ztop=1.5, seed=41, flare=0.35),
            dict(kind="channel", pts=riv_pts + [tuple(riv_lip)], width=w_riv, bed=(lvl_pool - 0.5, lvl_lip - 0.45), ztop=1.5, extend=2.2),
        ],
        water=[
            dict(kind="disk", c=up_pts[0], r=1.25, level=lvl_up, land=up_pts[0], speed=0.15),
            dict(kind="ribbon", pts=up_pts, width=w_up, level=(lvl_up - DROP, lvl_up - DROP), pre=0.0, speed=1.0, to_lip="Small"),
            dict(kind="disk", c=pool_c, r=2.75, level=lvl_pool, land=up_lip + up_dir * 0.6, speed=0.25),
            dict(kind="ribbon", pts=riv_pts, width=w_riv, level=(lvl_pool - DROP, lvl_lip), speed=1.0, to_lip="Big"),
        ],
        lips={
            "Big": (riv_lip, riv_dir, w_riv, lvl_lip, lvl_lip - 0.45),
            "Small": (up_lip, up_dir, w_up, lvl_up - DROP, lvl_up - 0.4),
        },
        markers={"Small_Base": np.array([*(up_lip + up_dir * 0.6), lvl_pool])},
        boulders=[(-6.4, 6.6, 0.9), (-4.6, 6.9, 0.7), (-7.4, 5.2, 0.75), (-0.9, -0.3, 0.95), (-5.8, -1.2, 0.8),
                  (-2.6, -4.6, 0.7), (-7.2, -4.0, 0.65), (7.6, -5.6, 1.0), (5.2, 0.4, 0.7), (-1.2, 3.6, 0.8), (3.0, -2.0, 0.55)],
        trees=[(-9.0, 6.0, 1.15), (-2.4, 7.6, 1.0), (-9.2, 2.6, 0.9), (-0.6, 5.2, 0.85), (-5.2, 8.8, 0.95), (3.6, 6.4, 1.1),
               (6.9, 4.1, 1.0), (8.8, 0.9, 0.85), (4.7, 2.6, 0.8), (9.2, -4.6, 0.8), (-8.6, -2.6, 0.8)],
        bushes=[(1.8, -3.2, 0.9), (2.5, 6.0, 0.8), (-0.8, -4.4, 0.7), (6.2, -2.0, 0.8), (-7.8, -0.8, 0.7), (1.0, 2.0, 0.7)],
        previews=[(20, 24, 55), (20, 24, 30), (-35, 30, 48), (10, 2, 60)],
    )


def right():
    O0 = Outline(0, 0, 9.4, 8.0, n=2.6, rot=-8, wob=0.08, seed=51)
    U = Outline(-1.4, 4.8, 6.4, 3.3, n=2.2, rot=10, wob=0.12, seed=52)
    upper = Region(lambda x, y: np.maximum(U.d(x, y), O0.d(x, y) + 1.2), (-1.4, 4.6))
    main = Region(lambda x, y: O0.d(x, y), (0.0, 0.0))
    foot = Region(lambda x, y: O0.d(x, y) + 0.6, (0.0, 0.0))
    tiers = [
        dict(region=upper, ztop=2.6, cap=0.4, core_bottom=-1.0, bump=bumps(13, 0.3), cell=(1.7, 2.6)),
        dict(region=main, ztop=0.0, cap=0.4, core_bottom=-4.0, bump=bumps(14, 0.2)),
    ]
    lvl = -0.34; w = 1.6
    spring = np.array([2.2, 0.9])
    pts = [tuple(spring), (3.4, -1.6), (4.6, -4.0)]
    fdir = np.subtract(pts[-1], pts[-2]); fdir = fdir / np.linalg.norm(fdir)
    lip = walk_to_rim(main, pts[-1], fdir, inset=0.4)
    lvl_lip = -0.46
    return dict(
        name="Island_Right", seed=17, tiers=tiers, foot=foot, under_z=-3.8, tip_z=-12.5, tip_off=(-0.6, 0.5), layers=5,
        hanging=[(-3.0, -2.0, 1.6, -5.2, -8.6), (3.5, 2.5, 1.3, -5.0, -8.0)],
        cuts=[
            dict(kind="pool", c=spring, r=1.35, bed=lvl - 0.5, ztop=1.5, seed=81, flare=0.35),
            dict(kind="channel", pts=pts + [tuple(lip)], width=w, bed=(lvl - 0.45, lvl_lip - 0.45), ztop=1.5, extend=2.2),
        ],
        water=[
            dict(kind="disk", c=spring, r=1.8, level=lvl, land=spring, speed=0.2),
            dict(kind="ribbon", pts=pts, width=w, level=(lvl - DROP, lvl_lip), speed=1.0, to_lip="Big"),
        ],
        lips={"Big": (lip, fdir, w, lvl_lip, lvl_lip - 0.45)},
        boulders=[(1.0, 2.0, 0.9), (3.3, 1.9, 0.7), (-3.5, -3.5, 0.8), (5.5, 1.0, 0.6), (-2.0, 6.0, 0.7), (-4.4, 4.0, 0.6)],
        trees=[(-4.5, 5.6, 1.1), (1.4, 5.8, 0.95), (-6.8, 2.5, 0.9), (6.2, 3.8, 0.85), (-6.0, -2.8, 0.8), (-2.0, 3.6, 0.9)],
        bushes=[(-2.6, -0.8, 0.8), (6.0, -1.2, 0.7), (-0.5, -5.2, 0.7), (0.4, 1.4, 0.6)],
        previews=[(20, 24, 45), (-30, 28, 40), (10, 2, 50)],
    )


def top():
    O0 = Outline(0, 0, 5.6, 4.8, n=2.5, rot=20, wob=0.1, seed=91)
    main = Region(lambda x, y: O0.d(x, y), (0.0, 0.0))
    foot = Region(lambda x, y: O0.d(x, y) + 0.4, (0.0, 0.0))
    return dict(
        name="Island_Top", seed=27, tiers=[dict(region=main, ztop=0.0, cap=0.36, core_bottom=-2.6, bump=bumps(23, 0.25), cell=(1.5, 2.3), nang=72)],
        foot=foot, under_z=-2.4, tip_z=-9.0, tip_off=(0.4, 0.3), layers=4,
        boulders=[(1.8, -1.2, 0.7)], trees=[(-1.6, 1.2, 1.0), (1.4, 1.9, 0.8)], bushes=[(-0.6, -2.2, 0.8)],
        previews=[(20, 24, 28), (10, 2, 30)],
    )


def debris():
    out = []
    for i, (r, depth, seed) in enumerate([(1.6, 3.2, 101), (1.2, 2.6, 111), (1.0, 2.2, 121)]):
        O = Outline(0, 0, r, r * 0.85, n=2.3, rot=30 * i, wob=0.12, seed=seed)
        reg = Region(lambda x, y, O=O: O.d(x, y), (0.0, 0.0))
        out.append(dict(
            name=f"Debris_{i}", seed=seed, bevel=0.05,
            tiers=[dict(region=reg, ztop=0.0, cap=0.22, core_bottom=-0.7, overhang=0.12, cell=(0.7, 1.1), nang=28, spacing=0.6)],
            foot=Region(lambda x, y, O=O: O.d(x, y) + 0.1, (0.0, 0.0)), under_z=-0.6, tip_z=-depth, layers=3,
            previews=[(20, 24, 9)], preview_target=(0, 0, -1.0),
        ))
    return out


DESIGNS = {"Island_Big": big, "Island_Right": right, "Island_Top": top, "IslandDebris": debris}
