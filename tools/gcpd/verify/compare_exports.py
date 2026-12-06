# SPDX-FileCopyrightText: Copyright (c) 2026 GCPD
# SPDX-License-Identifier: Apache-2.0
#
# Compare exports of one Revit model, e.g. made by different Revit versions or builds.
#   hython compare_exports.py <file.usd[c]> <file.usd[c]> ... [--details N] [--tol MM]
# The first file is the reference. For every file:
#   summary    meshes and points (instance proxies included), instances, lights, materials, world box, creator;
#   meshes     meshes missing on either side, or with another number of points / faces / another material
#              (the root prim is left out of the paths, it carries the file name);
#   materials  material names found in only one of the files;
#   mirrored   reflected prims (negative determinant of the world transform, the topmost one of each
#              reflected branch): missing on either side, or with a world box that differs by more than --tol;
#   placement  meshes with the same number of points in both files whose world box or world centroid of the
#              points differs by more than --tol. The plugin can also bake a reflection into the points of an
#              instance, then there are no reflected prims; a lost or extra reflection still moves the centroid
#              of an asymmetric part (a handle, a sash) and is found here.
# Replaces check_mirror.py where no log of a diagnostic build is available: it shows whether all versions
# place and mirror the same elements the same way, not whether a single export mirrors them right.
# Exit code: 0 - no differences, 1 - differences found, 2 - usage error.

import argparse
import sys

from pxr import Usd, UsdGeom, UsdLux, UsdShade


def rel(path):
    return "/".join(str(path).split("/")[2:])


def read(file):
    stage = Usd.Stage.Open(file)
    if not stage:
        raise RuntimeError(f"cannot open {file}")
    mpu = UsdGeom.GetStageMetersPerUnit(stage) or 1.0
    cache = UsdGeom.XformCache(Usd.TimeCode.Default())
    boxes = UsdGeom.BBoxCache(Usd.TimeCode.Default(), ["default", "render"])
    info = {"meshes": {}, "points": 0, "instances": 0, "lights": 0, "mirrored": {}, "placed": {}, "mpu": mpu}
    for prim in stage.Traverse(Usd.TraverseInstanceProxies()):
        if prim.IsInstance():
            info["instances"] += 1
        if prim.HasAPI(UsdLux.LightAPI):
            info["lights"] += 1
        if prim.IsA(UsdGeom.Mesh):
            mesh = UsdGeom.Mesh(prim)
            points = len(mesh.GetPointsAttr().Get() or [])
            faces = len(mesh.GetFaceVertexCountsAttr().Get() or [])
            material = UsdShade.MaterialBindingAPI(prim).ComputeBoundMaterial()[0]
            name = (material.GetPrim().GetDisplayName() or material.GetPath().name) if material else ""
            info["meshes"][rel(prim.GetPath())] = (points, faces, name)
            world = cache.GetLocalToWorldTransform(prim)
            pts = [world.Transform(p) for p in (mesh.GetPointsAttr().Get() or [])]
            if pts:
                centroid = tuple(sum(p[i] for p in pts) / len(pts) for i in range(3))
                box = boxes.ComputeWorldBound(prim).ComputeAlignedRange()
                info["placed"][rel(prim.GetPath())] = (tuple(box.GetMin()), tuple(box.GetMax()), centroid)
            info["points"] += points
        if prim.IsA(UsdGeom.Xformable):
            det = cache.GetLocalToWorldTransform(prim).ExtractRotationMatrix().GetDeterminant()
            parent = prim.GetParent()
            parent_det = cache.GetLocalToWorldTransform(parent).ExtractRotationMatrix().GetDeterminant() \
                if parent and parent.IsA(UsdGeom.Xformable) else 1.0
            if det < 0 and parent_det >= 0:
                box = boxes.ComputeWorldBound(prim).ComputeAlignedRange()
                info["mirrored"][rel(prim.GetPath())] = (box.GetMin(), box.GetMax())
    info["materials"] = {m.GetDisplayName() or m.GetName() for m in stage.Traverse() if m.IsA(UsdShade.Material)}
    world = boxes.ComputeWorldBound(stage.GetPseudoRoot()).ComputeAlignedRange()
    info["box"] = tuple(round(v, 3) for v in list(world.GetMin()) + list(world.GetMax()))
    info["creator"] = stage.GetRootLayer().customLayerData.get("creator", "")
    return info


def main(argv):
    parser = argparse.ArgumentParser(description="Compare exports of one Revit model.")
    parser.add_argument("files", nargs="+")
    parser.add_argument("--details", type=int, default=20, help="differences listed per kind (default 20)")
    parser.add_argument("--tol", type=float, default=1.0, help="box tolerance of mirrored prims, mm (default 1)")
    args = parser.parse_args(argv)
    if len(args.files) < 2:
        parser.error("give at least two files")

    data = [read(f) for f in args.files]
    for f, d in zip(args.files, data):
        print(f"{f}\n  meshes {len(d['meshes'])}, points {d['points']}, instances {d['instances']}, "
              f"lights {d['lights']}, materials {len(d['materials'])}, mirrored {len(d['mirrored'])}\n"
              f"  box {d['box']}\n  creator {d['creator']}")

    ref = data[0]
    found = False
    for f, d in zip(args.files[1:], data[1:]):
        print(f"\n== {f} against the first file")
        diffs = [(k, ref["meshes"].get(k), d["meshes"].get(k))
                 for k in sorted(set(ref["meshes"]) | set(d["meshes"])) if ref["meshes"].get(k) != d["meshes"].get(k)]
        print(f"meshes: {len(diffs)} differ (points, faces, material: first -> this)")
        for k, a, b in diffs[:args.details]:
            print(f"  {a} -> {b}  {k}")
        only = (ref["materials"] - d["materials"], d["materials"] - ref["materials"])
        print(f"materials only in the first: {sorted(only[0])}; only in this: {sorted(only[1])}")
        tol = args.tol / 1000.0 / d["mpu"]
        missing = sorted(set(ref["mirrored"]) ^ set(d["mirrored"]))
        moved = [k for k in set(ref["mirrored"]) & set(d["mirrored"])
                 if any(abs(x - y) > tol for a, b in zip(ref["mirrored"][k], d["mirrored"][k]) for x, y in zip(a, b))]
        print(f"mirrored: {len(missing)} in one file only, {len(moved)} with another box")
        for k in (missing + sorted(moved))[:args.details]:
            print(f"  {k}")
        placed = [k for k in set(ref["placed"]) & set(d["placed"])
                  if ref["meshes"][k][0] == d["meshes"][k][0]
                  and any(abs(x - y) > tol for a, b in zip(ref["placed"][k], d["placed"][k]) for x, y in zip(a, b))]
        print(f"placement: {len(placed)} meshes with the same points moved or reflected")
        for k in sorted(placed)[:args.details]:
            print(f"  {k}")
        found = found or bool(diffs or only[0] or only[1] or missing or moved or placed)
    return 1 if found else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
