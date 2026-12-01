# SPDX-FileCopyrightText: Copyright (c) 2026 GCPD
# SPDX-License-Identifier: Apache-2.0
#
# Window check (B2B_Okno_2stvorki and similar families with a shared nested sill and drip):
# position of frame, sill and drip in USD, and the handle side (detects lost or extra mirroring).
#
#   hython check_windows.py <plugin log> <file.usd[c]> [--export N] [--family NAME]
#                           [--frame-mesh Mesh_9572] [--handle-mesh Mesh_9578]
#
# For every window (top-level instance whose name contains --family, default "Окно"):
#   sill/drip   USD box of each shared nested part must equal its Revit box (0.03 ft)
#   depth t     frame centre between sill (0) and drip (1), measured in USD; a correct window
#               gives the same value for all windows of the family (0.64 for B2B_Okno_2stvorki)
#   handle      handle offset along the wall from the sill centre (ft): the sign is the opening side;
#               mirrored windows (mirr=True) must have the opposite sign to non-mirrored ones
# Exit code 1 if a sill/drip is shifted, depth t differs from the family median, or the handle side
# does not follow the mirror flag.

import sys
import os
import math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import rtu_log


def opt(argv, name, default):
    return argv[argv.index(name) + 1] if name in argv else default


def main(argv):
    args = [a for i, a in enumerate(argv) if not a.startswith("--") and (i == 0 or not argv[i - 1].startswith("--"))]
    if len(args) < 2:
        print("usage: check_windows.py <log> <usd> [--export N] [--family NAME] [--frame-mesh M] [--handle-mesh M]")
        return 2
    log_path, usd_path = args[0], args[1]
    export_idx = int(opt(argv, "--export", "-1"))
    family = opt(argv, "--family", "Окно")
    frame_mesh = opt(argv, "--frame-mesh", "Mesh_9572")
    handle_mesh = opt(argv, "--handle-mesh", "Mesh_9578")
    tol = 0.03

    from pxr import Usd, UsdGeom
    runs = rtu_log.read_exports(log_path)
    start, lines = runs[export_idx if export_idx < 0 else export_idx - 1]
    elems = rtu_log.read_elements(lines)
    stage = Usd.Stage.Open(usd_path)
    prims = rtu_log.element_prims(stage)
    bbox = rtu_log.make_bbox(stage)

    def mesh_box(prim, name):
        for d in Usd.PrimRange(prim, Usd.TraverseInstanceProxies()):
            if d.GetName() == name and d.IsA(UsdGeom.Mesh):
                return bbox(d)
        return None

    windows = [e for e in elems.values() if e["super"] is None and family in e["name"]]
    rows = []
    for w in windows:
        parts = {}
        for e in elems.values():
            if e["super"] == w["id"]:
                kind = "sill" if "Подоконник" in e["name"] else ("drip" if "Отлив" in e["name"] else None)
                if kind:
                    parts[kind] = e
        prim = prims.get(w["id"])
        if prim is None or "sill" not in parts or "drip" not in parts:
            rows.append((w, None)); continue
        res = {}
        for kind in ("sill", "drip"):
            p = parts[kind]
            ub = bbox(prims[p["id"]]) if p["id"] in prims else None
            res[kind + "_ok"] = ub is not None and max(abs(ub[k][i] - p["bbox"][k][i]) for k in (0, 1) for i in range(3)) <= tol
            res[kind] = ub
        fb, hb = mesh_box(prim, frame_mesh), mesh_box(prim, handle_mesh)
        if not (res["sill"] and res["drip"] and fb):
            rows.append((w, None)); continue
        s, d, f = rtu_log.center(res["sill"]), rtu_log.center(res["drip"]), rtu_log.center(fb)
        dx, dy = d[0] - s[0], d[1] - s[1]
        L = math.hypot(dx, dy)
        ux, uy = dx / L, dy / L
        res["t"] = ((f[0] - s[0]) * ux + (f[1] - s[1]) * uy) / L
        res["handle"] = None
        if hb:
            h = rtu_log.center(hb)
            res["handle"] = (h[0] - s[0]) * (-uy) + (h[1] - s[1]) * ux
        rows.append((w, res))

    ts = sorted(r["t"] for w, r in rows if r)
    median_t = ts[len(ts) // 2] if ts else 0
    normal_side = [math.copysign(1, r["handle"]) for w, r in rows if r and r["handle"] and w["mirrored"] == "False"]
    side = max(set(normal_side), key=normal_side.count) if normal_side else 1

    print("log export: %s; usd: %s" % (start, usd_path))
    print("windows: %d, family depth t (median): %.2f" % (len(rows), median_t))
    print("%-8s %-6s %-5s %-6s %-7s %-7s %-7s %-7s %s" % ("elem", "facing", "hand", "mirr", "sill", "drip", "depth t", "handle", "result"))
    fails = 0
    for w, r in sorted(rows, key=lambda x: x[0]["id"]):
        if r is None:
            print("%-8s %-6s %-5s %-6s %s" % (w["id"], w["facing"], w["hand"], w["mirrored"], "SKIP (parts or meshes not found)"))
            continue
        problems = []
        if not r["sill_ok"]: problems.append("sill shifted")
        if not r["drip_ok"]: problems.append("drip shifted")
        if abs(r["t"] - median_t) > 0.05: problems.append("frame shifted")
        if r["handle"] is not None:
            expected = side * (-1 if w["mirrored"] == "True" else 1)
            if math.copysign(1, r["handle"]) != expected:
                problems.append("handle on wrong side (mirroring lost/extra)")
        fails += 1 if problems else 0
        print("%-8s %-6s %-5s %-6s %-7s %-7s %-7.2f %-7s %s" % (w["id"], w["facing"], w["hand"], w["mirrored"],
              "OK" if r["sill_ok"] else "SHIFT", "OK" if r["drip_ok"] else "SHIFT", r["t"],
              "%.2f" % r["handle"] if r["handle"] is not None else "-", "OK" if not problems else "; ".join(problems)))
    print("windows with problems: %d" % fails)
    return 1 if fails else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
