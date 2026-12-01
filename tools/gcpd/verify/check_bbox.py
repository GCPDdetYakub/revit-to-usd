# SPDX-FileCopyrightText: Copyright (c) 2026 GCPD
# SPDX-License-Identifier: Apache-2.0
#
# Compare every exported family instance in a USD file with its Revit bounding box from the
# diagnostic log. Works for any family (windows, doors, furniture, face-based families, ...).
#
#   hython check_bbox.py <plugin log> <file.usd[c]> [--export N] [--tol FEET] [--all]
#
# --export N   export run in the log to use (1 = first, -1 = last; default -1). The Revit model must be
#              the same as for the USD file; the USD file itself may come from any build.
# --tol FEET   tolerance in feet (default 0.03, about 9 mm)
# --all        print OK elements too (default: only problems and a summary)
#
# Checks per element (Revit feet, Internal Origin export):
#   top-level instance      USD box must lie inside the Revit box (Revit boxes of hosted families also
#                           include openings and nested shared families, so they are larger).
#   shared nested instance  (super=<id>) USD box must equal the Revit box.
# Exit code 1 if any element fails.

import sys
import os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import rtu_log


def main(argv):
    args = [a for i, a in enumerate(argv) if not a.startswith("--") and (i == 0 or argv[i - 1] not in ("--export", "--tol"))]
    opts = argv
    if len(args) < 2:
        print(__doc__ if __doc__ else "usage: check_bbox.py <log> <usd> [--export N] [--tol FEET] [--all]")
        return 2
    log_path, usd_path = args[0], args[1]
    export_idx = int(opts[opts.index("--export") + 1]) if "--export" in opts else -1
    tol = float(opts[opts.index("--tol") + 1]) if "--tol" in opts else 0.03
    show_all = "--all" in opts

    from pxr import Usd
    runs = rtu_log.read_exports(log_path)
    if not runs:
        print("no export runs in log"); return 2
    start, lines = runs[export_idx if export_idx < 0 else export_idx - 1]
    elems = rtu_log.read_elements(lines)
    stage = Usd.Stage.Open(usd_path)
    prims = rtu_log.element_prims(stage)
    bbox = rtu_log.make_bbox(stage)

    print("log export: %s (%d of %d), elements in log: %d" % (start, (len(runs) + export_idx + 1) if export_idx < 0 else export_idx, len(runs), len(elems)))
    print("usd: %s" % usd_path)
    print("%-8s %-4s %-8s %-6s %-5s %-6s %-9s %s" % ("elem", "kind", "super", "facing", "hand", "mirr", "result", "name / detail"))
    fails = checked = skipped = 0
    for eid in sorted(elems, key=lambda k: (elems[k]["super"] or k, elems[k]["super"] is not None, k)):
        e = elems[eid]
        rb = e["bbox"]
        prim = prims.get(eid)
        ub = bbox(prim) if prim is not None else None
        if rb is None or ub is None:
            skipped += 1
            if show_all:
                print("%-8s %-4s %-8s %-6s %-5s %-6s %-9s %s" % (eid, "-", e["super"] or "-", e["facing"], e["hand"], e["mirrored"], "SKIP", "no Revit box" if rb is None else "not found in USD"))
            continue
        checked += 1
        nested = e["super"] is not None
        if nested:
            dev = max(abs(ub[k][i] - rb[k][i]) for k in (0, 1) for i in range(3))
        else:
            dev = max(max(rb[0][i] - ub[0][i], ub[1][i] - rb[1][i], 0.0) for i in range(3))
        ok = dev <= tol
        if not ok:
            fails += 1
        if not ok or show_all:
            detail = e["name"]
            if not ok:
                detail += "  dev=%.3f ft  revit=%s usd=%s" % (dev, rtu_log.fmt_box(rb), rtu_log.fmt_box(ub))
            print("%-8s %-4s %-8s %-6s %-5s %-6s %-9s %s" % (eid, "nest" if nested else "top", e["super"] or "-", e["facing"], e["hand"], e["mirrored"], "OK" if ok else "SHIFTED", detail))
    print("checked: %d, shifted: %d, skipped: %d" % (checked, fails, skipped))
    return 1 if fails else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
