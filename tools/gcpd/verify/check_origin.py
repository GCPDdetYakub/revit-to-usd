# SPDX-FileCopyrightText: Copyright (c) 2026 GCPD
# SPDX-License-Identifier: Apache-2.0
#
# Element origin check: two exports of the same view, one without and one with Exporter.ElementOrigin.
# Every point of every Mesh must be in the same place in the scene (world space, double precision);
# only the split between the points and the Xform of the element may differ.
#
#   hython check_origin.py <without.usd[c]> <with.usd[c]> [--tol-mm 1.0] [--show 10]
#
# Meshes are matched by prim path. Reported: meshes in one file only, meshes with another number of points,
# the largest distance per mesh, how many elements got a new Xform (local points changed), and the total.
# --tol-mm is the allowed distance: without the origin points are rounded to float in scene coordinates,
# so far from the origin they move by up to about 1 mm (10 km); with it, much less.
# Exit code: 0 - all within tolerance, 1 - not, 2 - usage error.

import argparse
import math
import sys

from pxr import Usd, UsdGeom


def meshes(stage):
    out = {}
    cache = UsdGeom.XformCache()
    mpu = UsdGeom.GetStageMetersPerUnit(stage) or 1.0
    for prim in Usd.PrimRange(stage.GetPseudoRoot(), Usd.TraverseInstanceProxies()):
        if prim.IsA(UsdGeom.Mesh):
            pts = UsdGeom.Mesh(prim).GetPointsAttr().Get() or []
            m = cache.GetLocalToWorldTransform(prim)
            out[str(prim.GetPath())] = ([m.Transform(p) for p in pts], list(pts), mpu)
    return out


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("without")
    ap.add_argument("withorigin")
    ap.add_argument("--tol-mm", type=float, default=1.0)
    ap.add_argument("--show", type=int, default=10)
    a = ap.parse_args()
    sa = Usd.Stage.Open(a.without, Usd.Stage.LoadAll)
    sb = Usd.Stage.Open(a.withorigin, Usd.Stage.LoadAll)
    if not sa or not sb:
        print("cannot open the files")
        return 2
    ma, mb = meshes(sa), meshes(sb)
    only_a = sorted(set(ma) - set(mb))
    only_b = sorted(set(mb) - set(ma))
    worst = []
    moved = 0
    count_diff = 0
    for path in sorted(set(ma) & set(mb)):
        wa, la, mpu = ma[path]
        wb, lb, _ = mb[path]
        if len(wa) != len(wb):
            count_diff += 1
            continue
        if any(x != y for x, y in zip(la, lb)):
            moved += 1
        d = max((math.dist(p, q) for p, q in zip(wa, wb)), default=0.0) * mpu * 1000.0
        worst.append((d, path))
    worst.sort(reverse=True)
    over = [w for w in worst if w[0] > a.tol_mm]
    print(f"meshes: {len(worst)} compared, {len(only_a)} only without, {len(only_b)} only with, {count_diff} other point count")
    print(f"meshes with points in a new frame: {moved}")
    print(f"largest distance in the scene: {worst[0][0] if worst else 0:.6f} mm; over {a.tol_mm} mm: {len(over)}")
    for d, p in worst[:a.show]:
        print(f"  {d:.6f} mm  {p}")
    for p in (only_a + only_b)[:a.show]:
        print("  unmatched", p)
    ok = not over and not only_a and not only_b and not count_diff
    print("RESULT OK" if ok else "RESULT FAIL")
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main())
