# SPDX-FileCopyrightText: Copyright (c) 2026 GCPD
# SPDX-License-Identifier: Apache-2.0
#
# Mirroring/flip check for any family: compares instances of one family type with each other in
# their own coordinate frame. Catches errors that bounding boxes in world space miss, e.g. an
# instance reflected in place (left/right swapped) or flipped through its insertion point.
#
#   hython check_mirror.py <plugin log> <file.usd[c]> [--export N] [--family TEXT] [--tol FEET]
#                          [--include-nested] [--min 2]
#
# For every family type (log name "Family:Type") with at least --min top-level instances:
#   1. every mesh of every instance is transformed into the instance frame (the InstanceNode
#      transform from the log: origin + hand/facing/up axes) and its box is computed from the points;
#   2. non-mirrored instances (FamilyInstance.Mirrored = False) must all match each other, whatever
#      their rotation, wall direction or flip arrows; the reference is the instance that matches
#      most others, the rest are reported;
#   3. mirrored instances (Mirrored = True) must all match each other as well;
#   4. the two groups are compared: for an asymmetric family they must differ (otherwise the
#      reflection was lost or added twice); the script reports which local axis the reflection
#      looks like (X = hand, Y = facing, Z = up; a reflection may come with an offset when the
#      insertion point is not on the mirror plane).
#
# --family TEXT     only types whose name contains TEXT (default: all types)
# --tol FEET        tolerance (default 0.02 ft, about 6 mm)
# --include-nested  also check shared nested families (super=<id>) as separate types
# Exit code 1 if an instance differs from its group, 0 otherwise. A group comparison that shows
# no difference is reported as a warning (it is expected for symmetric families).

import sys
import os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import rtu_log


def opt(argv, name, default):
    return argv[argv.index(name) + 1] if name in argv else default


def main(argv):
    valued = ("--export", "--family", "--tol", "--min")
    args = [a for i, a in enumerate(argv) if not a.startswith("--") and (i == 0 or argv[i - 1] not in valued)]
    if len(args) < 2:
        print("usage: check_mirror.py <log> <usd> [--export N] [--family TEXT] [--tol FEET] [--include-nested] [--min 2]")
        return 2
    log_path, usd_path = args[0], args[1]
    export_idx = int(opt(argv, "--export", "-1"))
    family = opt(argv, "--family", "")
    tol = float(opt(argv, "--tol", "0.02"))
    min_count = int(opt(argv, "--min", "2"))
    include_nested = "--include-nested" in argv

    from pxr import Usd, UsdGeom, Gf
    runs = rtu_log.read_exports(log_path)
    start, lines = runs[export_idx if export_idx < 0 else export_idx - 1]
    elems = rtu_log.read_elements(lines)
    stage = Usd.Stage.Open(usd_path)
    ft = 0.3048 / UsdGeom.GetStageMetersPerUnit(stage)
    prims = rtu_log.element_prims(stage)
    xcache = UsdGeom.XformCache()

    def local_boxes(e):
        t = e["node"]
        O, X, Y, Z = t["O"], t["X"], t["Y"], t["Z"]
        out = {}
        for d in Usd.PrimRange(prims[e["id"]], Usd.TraverseInstanceProxies()):
            if not d.IsA(UsdGeom.Mesh):
                continue
            pts = UsdGeom.Mesh(d).GetPointsAttr().Get()
            if not pts:
                continue
            m = xcache.GetLocalToWorldTransform(d)
            mn = [1e18] * 3
            mx = [-1e18] * 3
            for p in pts:
                w = m.Transform(Gf.Vec3d(p))
                v = (w[0] / ft - O[0], w[1] / ft - O[1], w[2] / ft - O[2])
                loc = (v[0] * X[0] + v[1] * X[1] + v[2] * X[2],
                       v[0] * Y[0] + v[1] * Y[1] + v[2] * Y[2],
                       v[0] * Z[0] + v[1] * Z[1] + v[2] * Z[2])
                for i in range(3):
                    if loc[i] < mn[i]: mn[i] = loc[i]
                    if loc[i] > mx[i]: mx[i] = loc[i]
            name = d.GetName()
            if name in out:  # same mesh name twice: merge boxes
                a = out[name]
                mn = [min(a[0][i], mn[i]) for i in range(3)]
                mx = [max(a[1][i], mx[i]) for i in range(3)]
            out[name] = (tuple(mn), tuple(mx))
        return out

    def dev(a, b):
        if set(a) != set(b):
            return float("inf")
        return max(abs(a[n][k][i] - b[n][k][i]) for n in a for k in (0, 1) for i in range(3))

    def reflect(boxes, axis):
        out = {}
        for n, (mn, mx) in boxes.items():
            lo, hi = list(mn), list(mx)
            lo[axis], hi[axis] = -mx[axis], -mn[axis]
            out[n] = (tuple(lo), tuple(hi))
        return out

    def size_dev(a, b):
        # compare extents only (reflection with an offset keeps sizes, changes positions)
        if set(a) != set(b):
            return float("inf")
        return max(abs((a[n][1][i] - a[n][0][i]) - (b[n][1][i] - b[n][0][i])) for n in a for i in range(3))

    types = {}
    for e in elems.values():
        if e.get("node") is None or e["id"] not in prims:
            continue
        if e["super"] is not None and not include_nested:
            continue
        if family and family not in e["name"]:
            continue
        types.setdefault(e["name"], []).append(e)

    print("log export: %s; usd: %s" % (start, usd_path))
    failures = warnings = 0
    for tname in sorted(types):
        inst = sorted(types[tname], key=lambda e: e["id"])
        if len(inst) < min_count:
            continue
        boxes = {e["id"]: local_boxes(e) for e in inst}
        print("\n%s: %d instances" % (tname, len(inst)))
        refs = {}
        for flag in ("False", "True"):
            grp = [e for e in inst if e["mirrored"] == flag]
            if not grp:
                continue
            # reference = the instance that matches most others (a wrong first instance must not
            # make the whole group look wrong)
            ref = max(grp, key=lambda r: (sum(1 for e in grp if dev(boxes[e["id"]], boxes[r["id"]]) <= tol), -int(r["id"])))
            refs[flag] = boxes[ref["id"]]
            bad = []
            for e in grp:
                d = dev(boxes[e["id"]], refs[flag])
                if d > tol:
                    other = "True" if flag == "False" else "False"
                    hint = ""
                    if other in refs and dev(boxes[e["id"]], refs[other]) <= tol:
                        hint = " (matches the mirrored=%s group: reflection %s)" % (other, "lost" if flag == "True" else "added")
                    bad.append("%s dev=%.3f ft%s" % (e["id"], d, hint))
            failures += len(bad)
            print("  mirrored=%-5s %2d instances, reference %s: %s" % (flag, len(grp), ref["id"], "all match" if not bad else "DIFFER: " + "; ".join(bad)))
        if "False" in refs and "True" in refs:
            n, m = refs["False"], refs["True"]
            if dev(n, m) <= tol:
                warnings += 1
                print("  WARNING: mirrored and non-mirrored instances are identical (symmetric family, or reflection lost)")
            else:
                exact = [name for name, a in (("X", 0), ("Y", 1), ("Z", 2)) if dev(reflect(n, a), m) <= tol]
                if exact:
                    print("  mirrored group = non-mirrored reflected across local %s" % "/".join(exact))
                elif size_dev(n, m) <= tol:
                    print("  mirrored group differs from non-mirrored (reflection across a plane offset from the insertion point)")
                else:
                    print("  mirrored group differs from non-mirrored in mesh sizes too (check the family)")
    print("\ninstances that differ from their group: %d, warnings: %d" % (failures, warnings))
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
