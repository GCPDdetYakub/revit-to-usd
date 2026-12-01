# SPDX-FileCopyrightText: Copyright (c) 2026 GCPD
# SPDX-License-Identifier: Apache-2.0
#
# Shared helpers for the Revit to USD verification scripts: read [RTU_MIRROR] lines written by a
# diagnostic build (RTU_DEBUG_MIRROR=1) and world bounding boxes of exported elements from a USD file.

import io
import re

NUM = r"-?[\d.]+(?:[eE]-?\d+)?"
VEC = r"\((" + NUM + r"),(" + NUM + r"),(" + NUM + r")\)"
EXPORT_START = "========== Export Options =========="


def _vec(groups):
    return tuple(float(x) for x in groups)


def _transform(text):
    m = re.search(r"det=(" + NUM + r") refl=(\w+) O=" + VEC + r" X=" + VEC + r" Y=" + VEC + r" Z=" + VEC, text)
    if not m:
        return None
    return {"det": float(m.group(1)), "O": _vec(m.group(3, 4, 5)), "X": _vec(m.group(6, 7, 8)),
            "Y": _vec(m.group(9, 10, 11)), "Z": _vec(m.group(12, 13, 14))}


def read_exports(log_path):
    """Split the plugin log into export runs; returns a list of (start timestamp, [lines])."""
    runs = []
    with io.open(log_path, encoding="utf-8", errors="replace") as f:
        for line in f:
            if EXPORT_START in line:
                runs.append((line[1:20], []))
            elif runs:
                runs[-1][1].append(line)
    return runs


def read_elements(lines):
    """Elements of one export run, keyed by element id (string). Last line per element wins."""
    elems = {}
    for line in lines:
        if "[RTU_MIRROR]" not in line:
            continue
        m = re.search(r'elem=(\d+) "([^"]*)" nested=(\w+)', line)
        if not m:
            continue
        e = {"id": m.group(1), "name": m.group(2), "nested": m.group(3) == "True"}
        bb = re.search(r"bbox\((\w+)\) min=" + VEC + r" max=" + VEC, line)
        e["bbox_src"] = bb.group(1) if bb else None
        e["bbox"] = (_vec(bb.group(2, 3, 4)), _vec(bb.group(5, 6, 7))) if bb else None
        fl = re.search(r"hand=(\w+) facing=(\w+) mirrored=(\w+)", line)
        e["hand"], e["facing"], e["mirrored"] = (fl.groups() if fl else ("-", "-", "-"))
        sup = re.search(r"super=(\S+)", line)
        e["super"] = sup.group(1) if sup and sup.group(1) != "-" else None
        if "| node: " in line:
            e["node"] = _transform(line.split("| node: ")[1].split(" | corrected")[0])
        elems[e["id"]] = e
    return elems


def element_prims(stage):
    """Map element id -> top-most USD prim named tn__<id>_ (instance proxies included)."""
    from pxr import Usd
    found = {}
    for prim in stage.Traverse(Usd.TraverseInstanceProxies()):
        m = re.match(r"tn__(\d+)_$", prim.GetName())
        if m and m.group(1) not in found:
            found[m.group(1)] = prim
    return found


def make_bbox(stage):
    """Returns a function prim -> world box in Revit feet ((min), (max)) or None."""
    from pxr import Usd, UsdGeom
    ft = 0.3048 / UsdGeom.GetStageMetersPerUnit(stage)
    cache = UsdGeom.BBoxCache(Usd.TimeCode.Default(), [UsdGeom.Tokens.default_, UsdGeom.Tokens.render], useExtentsHint=False)

    def bbox(prim):
        r = cache.ComputeWorldBound(prim).ComputeAlignedRange()
        if r.IsEmpty():
            return None
        return (tuple(v / ft for v in r.GetMin()), tuple(v / ft for v in r.GetMax()))
    return bbox


def center(b):
    return tuple((b[0][i] + b[1][i]) / 2 for i in range(3))


def fmt_box(b):
    if b is None:
        return "-"
    return "(%.3f,%.3f,%.3f)-(%.3f,%.3f,%.3f)" % (b[0] + b[1])
