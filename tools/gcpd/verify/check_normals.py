# SPDX-FileCopyrightText: Copyright (c) 2026 GCPD
# SPDX-License-Identifier: Apache-2.0
#
# Normals check: for every triangle of every Mesh the vertex normals must point the way of the triangle
# itself (cross product of its edges in the order of its vertices, with the mesh orientation).
# Catches normals left in the frame of a rotated part while its points were moved (1.1.0 and earlier).
#
#   hython check_normals.py <file.usd[c]> [--angle 60] [--show 5]
#
# A triangle is wrong if the angle between its own direction and the mean of its vertex normals is
# more than --angle degrees. Degenerate triangles (zero area) are skipped. Meshes without normals are
# counted apart. References, payloads and links are loaded. Results by category (BIM:Instance:Category
# of the nearest ancestor that has it), then the total.
# Exit code: 0 - no wrong triangles, 1 - wrong triangles found, 2 - usage error.

import argparse
import math
import sys
from collections import defaultdict

from pxr import Usd, UsdGeom


def category(prim):
    p = prim
    while p and p.IsValid() and not p.IsPseudoRoot():
        for a in p.GetAttributes():
            n = a.GetName()
            if n.startswith("BIM:Instance:") and n.endswith(":Category") or n == "BIM:Instance:Category":
                v = a.Get()
                if v:
                    return str(v)
        p = p.GetParent()
    return "(no category)"


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("file")
    ap.add_argument("--angle", type=float, default=60.0)
    ap.add_argument("--show", type=int, default=5)
    a = ap.parse_args()
    stage = Usd.Stage.Open(a.file, Usd.Stage.LoadAll)
    if not stage:
        print("cannot open", a.file)
        return 2
    cos_lim = math.cos(math.radians(a.angle))
    tot = defaultdict(int)
    bad = defaultdict(int)
    nonorm = 0
    examples = []
    for prim in Usd.PrimRange(stage.GetPseudoRoot(), Usd.TraverseInstanceProxies()):
        if not prim.IsA(UsdGeom.Mesh):
            continue
        m = UsdGeom.Mesh(prim)
        pts = m.GetPointsAttr().Get()
        idx = m.GetFaceVertexIndicesAttr().Get()
        cnt = m.GetFaceVertexCountsAttr().Get()
        if not pts or not idx or not cnt:
            continue
        # The core writes normals as an indexed primvar (primvars:normals + indices); plain normals also accepted.
        pv = UsdGeom.PrimvarsAPI(prim).GetPrimvar("normals")
        if pv and pv.HasValue():
            nrm = pv.ComputeFlattened()
            interp = pv.GetInterpolation()
        else:
            nrm = m.GetNormalsAttr().Get()
            interp = m.GetNormalsInterpolation()
        if not nrm or len(nrm) != len(pts) or interp != UsdGeom.Tokens.vertex:
            nonorm += 1
            continue
        sign = -1.0 if m.GetOrientationAttr().Get() == UsdGeom.Tokens.leftHanded else 1.0
        cat = category(prim)
        k = 0
        nbad = 0
        for c in cnt:
            if c != 3:
                k += c
                continue
            i0, i1, i2 = idx[k], idx[k + 1], idx[k + 2]
            k += 3
            p0, p1, p2 = pts[i0], pts[i1], pts[i2]
            e1 = (p1[0] - p0[0], p1[1] - p0[1], p1[2] - p0[2])
            e2 = (p2[0] - p0[0], p2[1] - p0[1], p2[2] - p0[2])
            f = (e1[1] * e2[2] - e1[2] * e2[1], e1[2] * e2[0] - e1[0] * e2[2], e1[0] * e2[1] - e1[1] * e2[0])
            fl = math.sqrt(f[0] ** 2 + f[1] ** 2 + f[2] ** 2)
            if fl < 1e-12:
                continue
            n = [nrm[i0][j] + nrm[i1][j] + nrm[i2][j] for j in range(3)]
            nl = math.sqrt(n[0] ** 2 + n[1] ** 2 + n[2] ** 2)
            if nl < 1e-9:
                continue
            tot[cat] += 1
            if sign * (f[0] * n[0] + f[1] * n[1] + f[2] * n[2]) / (fl * nl) < cos_lim:
                bad[cat] += 1
                nbad += 1
        if nbad and len(examples) < a.show:
            examples.append((str(prim.GetPath()), nbad))
    print(f"{'category':40} {'wrong':>8} {'triangles':>10}")
    for c in sorted(tot, key=lambda c: (-bad[c], c)):
        print(f"{c[:40]:40} {bad[c]:8} {tot[c]:10}")
    print(f"TOTAL wrong {sum(bad.values())} of {sum(tot.values())} triangles; meshes without vertex normals: {nonorm}")
    for p, n in examples:
        print("  e.g.", n, p)
    return 1 if sum(bad.values()) else 0


if __name__ == "__main__":
    sys.exit(main())
