# SPDX-FileCopyrightText: Copyright (c) 2026 GCPD
# SPDX-License-Identifier: Apache-2.0
#
# Texture size check: size of one texture tile on the geometry (mm) in both material networks.
#
#   hython check_texture.py <file.usd[c]> [--material TEXT] [--expect MM_X,MM_Y] [--tol MM]
#
# For every material with a UsdUVTexture (or a texture_scale on the MDL shader):
#   st units   how many st units one metre of geometry takes (measured on the meshes bound to the material:
#              st length of each triangle edge / its length in space, median); Revit writes st in feet
#   MDL        tile size = 1 / texture_scale st units (OmniPBR/OmniGlass multiply st by texture_scale),
#              also texture_translate and texture_rotate
#   preview    tile size from the UsdTransform2d between PrimST and the UsdUVTexture (none = 1 st unit)
# --expect     tile size from Revit (Appearance -> Image -> Sample size), compared with both networks
# Exit code 1 if the two networks differ, or differ from --expect, by more than --tol (default 1 mm).

import sys
import math
from pxr import Usd, UsdGeom, UsdShade


def opt(argv, name, default):
    return argv[argv.index(name) + 1] if name in argv else default


def st_per_metre(stage, meshes):
    mpu = UsdGeom.GetStageMetersPerUnit(stage)
    ratios = []
    for m in meshes[:20]:
        mesh = UsdGeom.Mesh(m)
        pv = UsdGeom.PrimvarsAPI(m).GetPrimvar("st")
        pts, counts, idx = mesh.GetPointsAttr().Get(), mesh.GetFaceVertexCountsAttr().Get(), mesh.GetFaceVertexIndicesAttr().Get()
        if not pv or not pts or not counts:
            continue
        st = pv.ComputeFlattened()
        interp = pv.GetInterpolation()
        xf = UsdGeom.XformCache().GetLocalToWorldTransform(m)
        k = 0
        for c in counts[:200]:
            for j in range(c):
                a, b = k + j, k + (j + 1) % c
                pa, pb = xf.Transform(pts[idx[a]]), xf.Transform(pts[idx[b]])
                if interp == "faceVarying":
                    sa, sb = st[a], st[b]
                elif interp in ("vertex", "varying"):
                    sa, sb = st[idx[a]], st[idx[b]]
                else:
                    continue
                d = (pb - pa).GetLength() * mpu
                if d > 0.05:
                    ratios.append(math.hypot(sb[0] - sa[0], sb[1] - sa[1]) / d)
            k += c
    ratios.sort()
    return ratios[len(ratios) // 2] if ratios else None


def main(argv):
    args = [a for i, a in enumerate(argv) if not a.startswith("--") and (i == 0 or not argv[i - 1].startswith("--"))]
    if not args:
        print("usage: check_texture.py <usd> [--material TEXT] [--expect MM_X,MM_Y] [--tol MM]")
        return 2
    stage = Usd.Stage.Open(args[0])
    flt = opt(argv, "--material", "")
    expect = [float(v) for v in opt(argv, "--expect", "").split(",")] if "--expect" in argv else None
    tol = float(opt(argv, "--tol", "1"))

    bound = {}
    for p in stage.Traverse(Usd.TraverseInstanceProxies()):
        if p.IsA(UsdGeom.Mesh):
            mat = UsdShade.MaterialBindingAPI(p).ComputeBoundMaterial()[0]
            if mat:
                bound.setdefault(mat.GetPath(), []).append(p)

    fails = 0
    for prim in stage.Traverse():
        if not prim.IsA(UsdShade.Material):
            continue
        name = prim.GetMetadata("displayName") or None
        if flt not in prim.GetName() and flt not in (name or ""):
            continue
        shaders = {c.GetName(): UsdShade.Shader(c) for c in prim.GetChildren() if UsdShade.Shader(c)}
        mdl = shaders.get("MDLShader")
        get = lambda s, n: s.GetInput(n).Get() if s and s.GetInput(n) else None
        sc, tr, rot = get(mdl, "texture_scale"), get(mdl, "texture_translate"), get(mdl, "texture_rotate")
        tex = [s for s in shaders.values() if s.GetShaderId() == "UsdUVTexture"]
        if not tex and sc is None:
            continue
        # the maps have their own transforms; MDL uses the one of the color map, otherwise of the first map
        names = ["%s%s" % (n, "Transform") for n in ["DiffuseColorTex"] + [t.GetPrim().GetName() for t in tex]]
        t2d = next((shaders[n] for n in names + ["StTransform"] if n in shaders), None)
        turn = shaders.get(t2d.GetPrim().GetName().replace("Transform", "Rotation")) if t2d else None
        prot = (get(turn, "rotation") or 0) + (get(t2d, "rotation") or 0)
        psc = get(t2d, "scale")
        k = st_per_metre(stage, bound.get(prim.GetPath(), []))
        print("\n%s%s" % (prim.GetName(), " (%s)" % name if name else ""))
        print("  meshes: %d, st units per metre: %s" % (len(bound.get(prim.GetPath(), [])), "%.4f (feet = 3.2808)" % k if k else "-"))
        sizes = {}
        for label, s in (("MDL", sc), ("preview", psc if t2d else (1.0, 1.0) if tex else None)):
            if s is None:
                print("  %-8s -" % label)
                continue
            mm = tuple(1000.0 / (s[i] * k) if k and s[i] else float("nan") for i in (0, 1))
            sizes[label] = mm
            print("  %-8s scale=(%.5f, %.5f) tile=%.1f x %.1f mm" % (label, s[0], s[1], mm[0], mm[1]))
        print("  MDL translate=%s rotate=%s | preview translation=%s rotation=%s" % (tr, rot, get(t2d, "translation"), prot))
        problems = []
        if "MDL" in sizes and "preview" in sizes and max(abs(sizes["MDL"][i] - sizes["preview"][i]) for i in (0, 1)) > tol:
            problems.append("MDL and preview differ")
        if expect:
            for label, mm in sizes.items():
                if max(abs(mm[i] - expect[i]) for i in (0, 1)) > tol:
                    problems.append("%s differs from Revit %s" % (label, expect))
        if t2d and tr is not None and get(t2d, "translation") is not None and tuple(tr) != tuple(get(t2d, "translation")):
            problems.append("translation differs")
        # the directions are opposite: MDL turns the image counter-clockwise, UsdTransform2d clockwise
        if t2d and (rot or 0) != -prot:
            problems.append("rotation differs")
        fails += 1 if problems else 0
        print("  result: %s" % ("OK" if not problems else "; ".join(problems)))
    print("\nmaterials with problems: %d" % fails)
    return 1 if fails else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
