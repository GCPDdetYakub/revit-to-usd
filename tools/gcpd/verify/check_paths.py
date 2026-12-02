# SPDX-FileCopyrightText: Copyright (c) 2026 GCPD
# SPDX-License-Identifier: Apache-2.0
#
# Path check: an export must not depend on files outside its own folder.
#
#   hython check_paths.py <folder of the export>
#
# Reads every USD layer in the folder. Each reference, payload and file asset must be relative ("./..."),
# stay inside the folder and exist. OmniPBR.mdl and OmniGlass.mdl come from Omniverse and are skipped.
# Exit code: 0 - no problems, 1 - problems found, 2 - usage error or no USD layers.

import os
import sys
from pxr import Sdf

SKIP = ("OmniPBR.mdl", "OmniGlass.mdl")


def asset_paths(value):
    if isinstance(value, Sdf.AssetPath):
        return [value.path]
    if isinstance(value, Sdf.AssetPathArray):
        return [v.path for v in value]
    return []


def main(argv):
    if len(argv) != 1 or not os.path.isdir(argv[0]):
        print("usage: check_paths.py <folder of the export>")
        return 2
    root = os.path.realpath(argv[0])
    layers = checked = 0
    problems = []
    for folder, _, files in os.walk(root):
        for name in sorted(files):
            if os.path.splitext(name)[1].lower() not in (".usd", ".usdc", ".usda"):
                continue
            path = os.path.join(folder, name)
            layers += 1
            layer = Sdf.Layer.FindOrOpen(path)
            if layer is None:
                problems.append("%s: cannot open" % path)
                continue
            found = {p for p in layer.GetCompositionAssetDependencies() if p}

            def visit(spec_path):
                if spec_path.IsPropertyPath():
                    spec = layer.GetAttributeAtPath(spec_path)
                    if spec is not None:
                        found.update(p for p in asset_paths(spec.default) if p)

            layer.Traverse(Sdf.Path.absoluteRootPath, visit)
            for p in sorted(found):
                if p in SKIP:
                    continue
                checked += 1
                target = os.path.realpath(os.path.join(folder, p))
                inside = os.path.normcase(target).startswith(os.path.normcase(root + os.sep))
                what = None
                if not p.startswith("./"):
                    what = "not relative"
                elif not inside:
                    what = "outside the export folder"
                elif not os.path.isfile(target):
                    what = "file not found"
                if what:
                    problems.append("%s: %s: %s" % (os.path.relpath(path, root), what, p))
    print("layers: %d, paths checked: %d, problems: %d" % (layers, checked, len(problems)))
    for p in problems:
        print("  " + p)
    if layers == 0:
        return 2
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
